using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace GameLingo.Core;

/// <summary>Existing GameLingo providers, independent cooldowns and a single bounded
/// fallback chain. The Edge endpoint is unofficial; no new API account or paid service.</summary>
public sealed class FallbackTranslator : IDisposable
{
    public const string Google="google-v1",Edge="microsoft-edge-v1",Memory="mymemory-v1";
    public static readonly TimeSpan RequestBudget=TimeSpan.FromSeconds(8);
    private static readonly TranslationRetryPolicy SharedEdge=new(),SharedMemory=new();
    private readonly TranslationRetryPolicy edgePolicy,memoryPolicy;
    private readonly GoogleTranslator google;
    private readonly HttpClient http;
    private readonly PersistentTranslationCache? cache;
    private string? edgeToken;
    private DateTimeOffset edgeExpires;
    public bool CanRequest=>google.CanRequest||edgePolicy.CanRequest||memoryPolicy.CanRequest;
    public FallbackTranslator(PersistentTranslationCache? cache=null,HttpMessageHandler? googleHandler=null,HttpMessageHandler? fallbackHandler=null)
    {
        this.cache=cache;
        google=new GoogleTranslator(googleHandler);
        edgePolicy=fallbackHandler==null?SharedEdge:new();
        memoryPolicy=fallbackHandler==null?SharedMemory:new();
        http=new HttpClient(fallbackHandler??new HttpClientHandler{AllowAutoRedirect=false,UseCookies=false}){Timeout=Timeout.InfiniteTimeSpan};
        http.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0");
        http.DefaultRequestHeaders.CacheControl=new CacheControlHeaderValue{NoStore=true};
    }
    public bool TryCached(string text,string source,string target,out string value)
    {
        if(source==target){value=text;return true;}
        if(cache!=null)foreach(var id in new[]{Google,Edge,Memory})
            if(cache.TryGet(id,source,target,text,out value))return true;
        value="";return false;
    }
    public async Task<string> TranslateAsync(string text,string source,string target,CancellationToken token)
    {
        if(!Profile.Sources.Contains(source)||!Profile.Targets.Contains(target)||text.Length is <1 or >500)
            throw new ArgumentException("Invalid translation request.");
        token.ThrowIfCancellationRequested();
        if(TryCached(text,source,target,out var hit))return hit;
        using var all=CancellationTokenSource.CreateLinkedTokenSource(token);
        all.CancelAfter(RequestBudget);
        string Remember(string provider,string value)
        {
            all.Token.ThrowIfCancellationRequested();
            cache?.Put(provider,source,target,text,value);
            return value;
        }
        if(google.CanRequest){
            try{return Remember(Google,await google.TranslateAsync(text,source,target,all.Token,TimeSpan.FromSeconds(3)));}
            catch(OperationCanceledException) when(all.IsCancellationRequested){throw;}
            catch(Exception e) when(ProviderFailure(e)){}
        }
        all.Token.ThrowIfCancellationRequested();
        var shield=Shield(text);
        if(edgePolicy.TryBegin()){
            try{
                using var deadline=CancellationTokenSource.CreateLinkedTokenSource(all.Token);
                deadline.CancelAfter(TimeSpan.FromSeconds(3));
                var translated=Restore(await TranslateEdge(shield.Input,source,target,deadline.Token),shield.Parts);
                edgePolicy.Succeeded();return Remember(Edge,translated);
            }catch(OperationCanceledException) when(all.IsCancellationRequested){throw;}
            catch(Exception e) when(ProviderFailure(e)){edgePolicy.Failed();}
        }
        all.Token.ThrowIfCancellationRequested();
        if(Encoding.UTF8.GetByteCount(shield.Input)<=500&&memoryPolicy.TryBegin()){
            try{
                using var deadline=CancellationTokenSource.CreateLinkedTokenSource(all.Token);
                deadline.CancelAfter(TimeSpan.FromSeconds(2));
                var translated=Restore(await TranslateMemory(shield.Input,source,target,deadline.Token),shield.Parts);
                memoryPolicy.Succeeded();return Remember(Memory,translated);
            }catch(OperationCanceledException) when(all.IsCancellationRequested){throw;}
            catch(Exception e) when(ProviderFailure(e)){memoryPolicy.Failed();}
        }
        throw new InvalidOperationException("Translation services unavailable.");
    }
    private static bool ProviderFailure(Exception e)=>e is HttpRequestException or IOException or InvalidDataException or JsonException or
        InvalidOperationException or ArgumentException or FormatException or KeyNotFoundException or OperationCanceledException;
    private static (string Input,List<string> Parts) Shield(string text)
    {
        if(text.Contains("GLZ",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Ambiguous protected text.");
        var parts=new List<string>();
        var shielded=Regex.Replace(text,@"\d+(?:[.,]\d+)*|[✕○△□↑↓←→]",m=>{
            var marker=$"GLZ{parts.Count}QZX";parts.Add(m.Value);return marker;
        });
        return(shielded,parts);
    }
    private static string Restore(string translated,List<string> parts)
    {
        for(int i=0;i<parts.Count;i++){
            var marker=$"GLZ{i}QZX";
            if(Regex.Matches(translated,marker,RegexOptions.IgnoreCase).Count!=1)throw new InvalidDataException("Translation lost a protected token.");
            translated=Regex.Replace(translated,marker,_=>parts[i],RegexOptions.IgnoreCase);
        }
        if(!PersistentTranslationCache.ValidText(translated)||translated.Contains("GLZ",StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Invalid translation text.");
        return translated.Trim();
    }
    private async Task<byte[]> Read(HttpRequestMessage request,TranslationRetryPolicy policy,int limit,CancellationToken token)
    {
        using var response=await http.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,token);
        if(response.StatusCode is HttpStatusCode.TooManyRequests or HttpStatusCode.ServiceUnavailable)
            policy.Limited(response.Headers.RetryAfter?.Delta??(response.Headers.RetryAfter?.Date-DateTimeOffset.UtcNow));
        response.EnsureSuccessStatusCode();
        if(response.Content.Headers.ContentLength>limit)throw new InvalidDataException("Oversized response.");
        await using var input=await response.Content.ReadAsStreamAsync(token);
        using var output=new MemoryStream();
        var buffer=new byte[4096];int n;
        while((n=await input.ReadAsync(buffer.AsMemory(),token))!=0){
            if(output.Length+n>limit)throw new InvalidDataException("Oversized response.");
            output.Write(buffer,0,n);
        }
        return output.ToArray();
    }
    private async Task<string> TranslateEdge(string text,string source,string target,CancellationToken token)
    {
        if(edgeToken==null||DateTimeOffset.UtcNow>=edgeExpires){
            using var auth=new HttpRequestMessage(HttpMethod.Get,"https://edge.microsoft.com/translate/auth");
            var value=Encoding.UTF8.GetString(await Read(auth,edgePolicy,16384,token)).Trim();
            if(value.Length==0||value.Any(c=>c<33||c>126))throw new InvalidDataException("Invalid Edge token.");
            edgeToken=value;edgeExpires=DateTimeOffset.UtcNow.AddMinutes(8);
        }
        using var request=new HttpRequestMessage(HttpMethod.Post,"https://api-edge.cognitive.microsofttranslator.com/translate?from="+source+"&to="+target+"&api-version=3.0");
        request.Headers.Authorization=new AuthenticationHeaderValue("Bearer",edgeToken);
        request.Content=new StringContent(JsonSerializer.Serialize(new[]{new{Text=text}}),Encoding.UTF8,"application/json");
        try{
            using var doc=JsonDocument.Parse(await Read(request,edgePolicy,65536,token));
            var root=doc.RootElement;
            if(root.GetArrayLength()!=1)throw new InvalidDataException("Invalid Edge response.");
            foreach(var item in root[0].GetProperty("translations").EnumerateArray())
                if(string.Equals(item.GetProperty("to").GetString(),target,StringComparison.OrdinalIgnoreCase))
                    return item.GetProperty("text").GetString()??"";
            throw new InvalidDataException("Wrong target language.");
        }catch(HttpRequestException e) when(e.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden){edgeToken=null;throw;}
    }
    private async Task<string> TranslateMemory(string text,string source,string target,CancellationToken token)
    {
        // MyMemory's existing GET contract exposes text in the HTTPS URL to that provider.
        using var request=new HttpRequestMessage(HttpMethod.Get,"https://api.mymemory.translated.net/get?langpair="+source+"%7C"+target+"&q="+Uri.EscapeDataString(text));
        using var doc=JsonDocument.Parse(await Read(request,memoryPolicy,65536,token));
        var root=doc.RootElement;
        var status=root.GetProperty("responseStatus");
        if(!int.TryParse(status.ToString(),out var code))throw new InvalidDataException("Invalid MyMemory status.");
        if(code is 429 or 503)memoryPolicy.Limited(null);
        if(code!=200)throw new InvalidDataException("MyMemory unavailable.");
        return WebUtility.HtmlDecode(root.GetProperty("responseData").GetProperty("translatedText").GetString()??"");
    }
    public void Dispose(){cache?.Flush();google.Dispose();http.Dispose();}
}

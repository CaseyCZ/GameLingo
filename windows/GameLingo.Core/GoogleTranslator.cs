using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
namespace GameLingo.Core;

public sealed class GoogleTranslator : IDisposable
{
    private readonly HttpClient http;
    private static readonly TranslationRetryPolicy SharedPolicy=new();
    private readonly TranslationRetryPolicy retry;
    public bool CanRequest=>retry.CanRequest;
    public long RetrySeconds=>retry.RemainingSeconds;
    public bool RateLimited=>retry.RateLimited;
    public GoogleTranslator(HttpMessageHandler? handler=null)
    {
        retry=handler==null?SharedPolicy:new TranslationRetryPolicy();
        http=new HttpClient(handler ?? new HttpClientHandler { AllowAutoRedirect=false, UseCookies=false },true)
        { Timeout=TimeSpan.FromSeconds(5) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0");
        http.DefaultRequestHeaders.CacheControl=new(){NoStore=true};
    }
    public async Task<string> TranslateAsync(string text,string source,string target,CancellationToken token,TimeSpan? budget=null)
    {
        if(!Profile.Sources.Contains(source)||!Profile.Targets.Contains(target)||text.Length is <1 or >500)
            throw new ArgumentException("Invalid translation request.");
        if(source==target)return text;
        // Shield numbers and controller symbols; reject loss rather than display corrupted output.
        var protectedParts=new List<string>();
        var shielded=Regex.Replace(text,@"\d+(?:[.,]\d+)*|[✕○△□↑↓←→]",m=>{
            var marker=$"GLZ{protectedParts.Count}QZX";
            protectedParts.Add(m.Value);return marker;
        });
        if(text.Contains("GLZ",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Ambiguous protected text.");
        if(!retry.TryBegin())throw new InvalidOperationException("Translation service cooling down.");
        var url="https://translate.googleapis.com/translate_a/single?client=gtx&dt=t&ie=UTF-8&oe=UTF-8&sl="+source+"&tl="+target;
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(budget??TimeSpan.FromSeconds(5));
        var requestToken=deadline.Token;
        try {
            using var request=new HttpRequestMessage(HttpMethod.Post,url){Content=new FormUrlEncodedContent(new[]{new KeyValuePair<string,string>("q",shielded)})};
            using var response=await http.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,requestToken);
            if(response.StatusCode==(HttpStatusCode)429||response.StatusCode==HttpStatusCode.ServiceUnavailable){
                var delay=response.Headers.RetryAfter?.Delta??(response.Headers.RetryAfter?.Date-DateTimeOffset.UtcNow);
                retry.Limited(delay);
            }
            response.EnsureSuccessStatusCode();
            await using var stream=await response.Content.ReadAsStreamAsync(requestToken);
            using var bytes=new MemoryStream();
            var buffer=new byte[4096];
            int n;
            while((n=await stream.ReadAsync(buffer.AsMemory(),requestToken))!=0){
                if(bytes.Length+n>65536)throw new InvalidDataException("Oversized response.");
                bytes.Write(buffer,0,n);
            }
            var translated=Parse(bytes.ToArray());
            for(int i=0;i<protectedParts.Count;i++){
                var marker=$"GLZ{i}QZX";
                if(Regex.Matches(translated,Regex.Escape(marker),RegexOptions.IgnoreCase).Count!=1)
                    throw new InvalidDataException("Translation lost a protected token.");
                translated=Regex.Replace(translated,Regex.Escape(marker),_=>protectedParts[i],RegexOptions.IgnoreCase);
            }
            if(translated.Contains("GLZ",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Unexpected token.");
            retry.Succeeded();
            return translated;
        } catch(OperationCanceledException) when(token.IsCancellationRequested){throw;}
        catch{retry.Failed();throw;}
    }
    public static string Parse(byte[] json)
    {
        using var doc=JsonDocument.Parse(json);
        var segments=doc.RootElement[0];
        var result=new StringBuilder();
        foreach(var segment in segments.EnumerateArray()){
            if(segment.ValueKind!=JsonValueKind.Array || segment.GetArrayLength()<1 || segment[0].ValueKind!=JsonValueKind.String)
                throw new InvalidDataException("Invalid translation response.");
            result.Append(segment[0].GetString());
        }
        var output=result.ToString().Trim();
        if(output.Length is <1 or >2000 || output.Any(c=>char.IsControl(c)&&c!='\n'&&c!='\t'))
            throw new InvalidDataException("Invalid translation text.");
        return output;
    }
    public void Dispose()=>http.Dispose();
}

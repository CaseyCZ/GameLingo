using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace GameLingo.Core;

public sealed record WindowsUpdate(Version Version,string Tag,Uri Download,long Size,string Sha256,long RunId=0,bool IsTest=true,bool NativeZip=false)
{
    public const string AssetName="GameLingo-Windows-x64-Setup.exe";
    public const string NativeAssetName="GameLingo-Windows-x64-TEST.zip";
    public string FileName=>NativeZip?NativeAssetName:AssetName;
    public const long MaxSize=512L*1024*1024;
    private const string RepoPath="/CaseyCZ/GameLingo/releases/download/";
    public bool Valid =>
        Version is { Major: >=0, Minor: >=0, Build: >=0, Revision: -1 } &&
        (RunId==0?IsTest&&Regex.IsMatch(Tag,@"^v"+Regex.Escape(Version.ToString(3))+@"-test-[a-f0-9]{8}-r[0-9]+$"):
            RunId>0&&Tag=="windows-v"+Version.ToString(3)+(IsTest?"-test-r":"-stable-r")+RunId.ToString(System.Globalization.CultureInfo.InvariantCulture)) &&
        Download.IsAbsoluteUri && Download.Scheme=="https" && Download.Host=="github.com" &&
        Download.IsDefaultPort && Download.UserInfo=="" && Download.Query=="" && Download.Fragment=="" &&
        Download.AbsolutePath==RepoPath+Tag+"/"+FileName && (!NativeZip||RunId==0&&IsTest) &&
        Size is >0 and <=MaxSize && Regex.IsMatch(Sha256,@"^[a-fA-F0-9]{64}$");
}

/// <summary>GitHub-hosted update metadata and installer, with strict endpoint and size checks.
/// SHA-256 from GitHub's API establishes asset integrity, not Authenticode publisher identity.
/// Never executes an installer.</summary>
public sealed class WindowsUpdater : IDisposable
{
    private static readonly Uri Releases=new("https://api.github.com/repos/CaseyCZ/GameLingo/releases?per_page=30");
    private readonly HttpClient http;
    public WindowsUpdater(HttpMessageHandler? handler=null)
    {
        http=new HttpClient(handler??new HttpClientHandler{AllowAutoRedirect=false,UseCookies=false}){Timeout=Timeout.InfiniteTimeSpan};
        http.DefaultRequestHeaders.UserAgent.ParseAdd("GameLingo-Windows");
        http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
    }

    public static WindowsUpdate? Select(string json,Version current)
    {
        using var doc=JsonDocument.Parse(json);
        WindowsUpdate? best=null;
        foreach(var release in doc.RootElement.EnumerateArray()){
            if(release.GetProperty("draft").GetBoolean())continue;
            var tag=release.GetProperty("tag_name").GetString()??"";
            var match=Regex.Match(tag,@"^v(0|[1-9]\d*)\.(0|[1-9]\d*)\.(0|[1-9]\d*)-test-[a-f0-9]{8}-r[0-9]+$");
            if(!match.Success||!Version.TryParse(string.Join(".",match.Groups[1].Value,match.Groups[2].Value,match.Groups[3].Value),out var version)||version<=current)continue;
            var assets=release.GetProperty("assets").EnumerateArray().Where(a=>a.GetProperty("name").GetString()==WindowsUpdate.AssetName).ToArray();
            if(assets.Length!=1)continue;
            var asset=assets[0];
            if(asset.GetProperty("state").GetString()!="uploaded"||!asset.TryGetProperty("digest",out var digestProperty)||digestProperty.ValueKind!=JsonValueKind.String)continue;
            var digest=digestProperty.GetString()??"";
            if(!digest.StartsWith("sha256:",StringComparison.Ordinal))continue;
            if(!Uri.TryCreate(asset.GetProperty("browser_download_url").GetString(),UriKind.Absolute,out var uri))continue;
            var update=new WindowsUpdate(version,tag,uri,asset.GetProperty("size").GetInt64(),digest[7..]);
            if(update.Valid&&(best==null||update.Version>best.Version))best=update;
        }
        return best;
    }
    public static WindowsUpdate? SelectWindows(string json,Version current,long currentRun,bool allowTest)
    {
        using var doc=JsonDocument.Parse(json);
        WindowsUpdate? best=null;
        foreach(var release in doc.RootElement.EnumerateArray()){
            if(release.GetProperty("draft").GetBoolean())continue;
            var tag=release.GetProperty("tag_name").GetString()??"";
            var match=Regex.Match(tag,@"^windows-v(0|[1-9]\d*)\.(0|[1-9]\d*)\.(0|[1-9]\d*)-(test|stable)-r([1-9]\d*)$");
            if(!match.Success||!Version.TryParse(string.Join(".",match.Groups[1].Value,match.Groups[2].Value,match.Groups[3].Value),out var version)
                ||!long.TryParse(match.Groups[5].Value,out var run)||version<current||run<=currentRun)continue;
            bool isTest=match.Groups[4].Value=="test";
            if((isTest&&!allowTest)||!release.TryGetProperty("prerelease",out var pre)||pre.GetBoolean()!=isTest)continue;
            var assets=release.GetProperty("assets").EnumerateArray().Where(a=>a.GetProperty("name").GetString()==WindowsUpdate.AssetName).ToArray();
            if(assets.Length!=1)continue;
            var asset=assets[0];
            if(asset.GetProperty("state").GetString()!="uploaded"||!asset.TryGetProperty("digest",out var d)||d.ValueKind!=JsonValueKind.String)continue;
            var digest=d.GetString()??"";
            if(!digest.StartsWith("sha256:",StringComparison.Ordinal)||!Uri.TryCreate(asset.GetProperty("browser_download_url").GetString(),UriKind.Absolute,out var uri))continue;
            var update=new WindowsUpdate(version,tag,uri,asset.GetProperty("size").GetInt64(),digest[7..],run,isTest);
            if(update.Valid&&(best==null||update.Version>best.Version||update.Version==best.Version&&update.RunId>best.RunId))best=update;
        }
        return best;
    }
    // Only the combined published prerelease, never an Actions artifact or legacy installer.
    public static WindowsUpdate? SelectNative(string json,Version current)=>SelectCombined(json,current,true);
    public static WindowsUpdate? SelectInstalled(string json,Version current)=>SelectCombined(json,current,false);
    private static WindowsUpdate? SelectCombined(string json,Version current,bool nativeZip)
    {
        using var doc=JsonDocument.Parse(json);
        WindowsUpdate? best=null;
        foreach(var release in doc.RootElement.EnumerateArray()){
            try{
                if(release.GetProperty("draft").GetBoolean()||!release.GetProperty("prerelease").GetBoolean())continue;
                var tag=release.GetProperty("tag_name").GetString()??"";
                var match=Regex.Match(tag,@"^v(0|[1-9]\d*)\.(0|[1-9]\d*)\.(0|[1-9]\d*)-test-[a-f0-9]{8}-r[1-9]\d*$");
                if(!match.Success||!Version.TryParse(string.Join(".",match.Groups[1].Value,match.Groups[2].Value,match.Groups[3].Value),out var version)||version<=current)continue;
                var assetName=nativeZip?WindowsUpdate.NativeAssetName:WindowsUpdate.AssetName;
                var assets=release.GetProperty("assets").EnumerateArray().Where(a=>a.GetProperty("name").GetString()==assetName).ToArray();
                if(assets.Length!=1)continue;
                var asset=assets[0];
                if(asset.GetProperty("state").GetString()!="uploaded")continue;
                var digest=asset.GetProperty("digest").GetString()??"";
                if(!digest.StartsWith("sha256:",StringComparison.Ordinal)||!Uri.TryCreate(asset.GetProperty("browser_download_url").GetString(),UriKind.Absolute,out var uri))continue;
                var update=new WindowsUpdate(version,tag,uri,asset.GetProperty("size").GetInt64(),digest[7..],NativeZip:nativeZip);
                if(update.Valid&&(best==null||update.Version>best.Version))best=update;
            }catch(KeyNotFoundException){}catch(InvalidOperationException){}catch(FormatException){}
        }
        return best;
    }
    public async Task<WindowsUpdate?> CheckInstalledAsync(Version current,CancellationToken cancellation)=>
        SelectInstalled(await ReadReleasesAsync(cancellation),current);
    public async Task<WindowsUpdate?> CheckNativeAsync(Version current,CancellationToken cancellation)=>
        SelectNative(await ReadReleasesAsync(cancellation),current);
    public async Task<WindowsUpdate?> CheckAsync(Version current,CancellationToken cancellation)=>
        Select(await ReadReleasesAsync(cancellation),current);
    public async Task<WindowsUpdate?> CheckWindowsAsync(Version current,long runId,bool allowTest,CancellationToken cancellation)=>
        SelectWindows(await ReadReleasesAsync(cancellation),current,runId,allowTest);
    private async Task<string> ReadReleasesAsync(CancellationToken cancellation)
    {
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        timeout.CancelAfter(TimeSpan.FromSeconds(20));
        using var response=await http.GetAsync(Releases,HttpCompletionOption.ResponseHeadersRead,timeout.Token);
        response.EnsureSuccessStatusCode();
        await using var body=await response.Content.ReadAsStreamAsync(timeout.Token);
        using var buffer=new MemoryStream();
        var bytes=new byte[8192];int n;
        while((n=await body.ReadAsync(bytes.AsMemory(),timeout.Token))!=0){
            if(buffer.Length+n>4*1024*1024)throw new InvalidDataException("Update metadata too large.");
            buffer.Write(bytes,0,n);
        }
        return System.Text.Encoding.UTF8.GetString(buffer.ToArray());
    }
    public static bool AllowedRedirect(Uri uri)=>uri.IsAbsoluteUri&&uri.Scheme=="https"&&uri.IsDefaultPort&&
        uri.UserInfo==""&&uri.Fragment==""&&
        (uri.Host=="release-assets.githubusercontent.com"||uri.Host=="objects.githubusercontent.com");
    public static async Task VerifyAsync(Stream input,long expectedSize,string expectedDigest,CancellationToken token)
    {
        if(expectedSize<=0||expectedSize>WindowsUpdate.MaxSize||!Regex.IsMatch(expectedDigest,@"^[a-fA-F0-9]{64}$"))
            throw new InvalidDataException("Invalid installer metadata.");
        if(!input.CanSeek||input.Length!=expectedSize)throw new InvalidDataException("Installer size mismatch.");
        input.Position=0;
        var digest=await SHA256.HashDataAsync(input,token);
        if(!CryptographicOperations.FixedTimeEquals(digest,Convert.FromHexString(expectedDigest)))
            throw new InvalidDataException("Installer SHA-256 mismatch.");
    }
    public async Task<string> DownloadAsync(WindowsUpdate update,string folder,IProgress<int>? progress,CancellationToken cancellation)
    {
        if(!update.Valid)throw new InvalidDataException("Invalid update.");
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        timeout.CancelAfter(TimeSpan.FromMinutes(10));
        var token=timeout.Token;
        // Fresh private subdirectory; never overwrite an existing executable.
        var directory=Path.Combine(folder,Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var part=Path.Combine(directory,"download.part");
        var final=Path.Combine(directory,update.FileName);
        try{
            Uri uri=update.Download;
            HttpResponseMessage? response=null;
            try{
                for(int redirect=0;redirect<=3;redirect++){
                    response=await http.GetAsync(uri,HttpCompletionOption.ResponseHeadersRead,token);
                    if((int)response.StatusCode is 301 or 302 or 303 or 307 or 308){
                        var next=response.Headers.Location;
                        response.Dispose();response=null;
                        if(next==null||!AllowedRedirect(next)||redirect==3)throw new InvalidDataException("Invalid update redirect.");
                        uri=next;continue;
                    }
                    break;
                }
                if(response==null)throw new InvalidDataException("Missing installer response.");
                response.EnsureSuccessStatusCode();
                if(response.Content.Headers.ContentLength is long size&&size!=update.Size)throw new InvalidDataException("Installer size mismatch.");
                await using var network=await response.Content.ReadAsStreamAsync(token);
                await using(var output=new FileStream(part,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None,65536,true)){
                    var bytes=new byte[65536];long total=0;int n;
                    while((n=await network.ReadAsync(bytes.AsMemory(),token))!=0){
                        total+=n;
                        if(total>update.Size)throw new InvalidDataException("Installer exceeded expected size.");
                        await output.WriteAsync(bytes.AsMemory(0,n),token);
                        progress?.Report((int)(total*100/update.Size));
                    }
                    await output.FlushAsync(token);
                    await VerifyAsync(output,update.Size,update.Sha256,token);
                }
            }finally{response?.Dispose();}
            token.ThrowIfCancellationRequested();
            File.Move(part,final,false);
            // Mark the download as Internet zone on NTFS so normal Windows warnings still apply.
            if(OperatingSystem.IsWindows())File.WriteAllText(final+":Zone.Identifier","[ZoneTransfer]\r\nZoneId=3\r\n");
            return final;
        }catch{
            try{Directory.Delete(directory,true);}catch(IOException){}catch(UnauthorizedAccessException){}
            throw;
        }
    }
    public void Dispose()=>http.Dispose();
}

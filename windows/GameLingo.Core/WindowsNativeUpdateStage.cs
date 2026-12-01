using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace GameLingo.Core;

/// <summary>Prepare a verified, separate native installation. Never modify the running
/// directory or profiles. Execution is a separate, explicitly consented Windows shell handoff.</summary>
public static class WindowsNativeUpdateStage
{
    private const long MaxExpanded=1024L*1024*1024;
    private const int MaxEntries=4096;
    private static readonly string[] Required=["GameLingo.Windows.exe","GameLingo.Windows.dll","GameLingo.Core.dll","coreclr.dll","PresentationFramework.dll","GameLingoReleaseNotes.json","WindowsNativeProvenance.json"];
    private const string Manifest="WindowsNativeProvenance.json";
    public static async Task<string> PrepareAsync(WindowsUpdate update,string zip,string versions,CancellationToken token)
    {
        if(!update.Valid||!update.NativeZip)throw new InvalidDataException("Not a native update.");
        await using var input=new FileStream(zip,FileMode.Open,FileAccess.Read,FileShare.Read,65536,true);
        await WindowsUpdater.VerifyAsync(input,update.Size,update.Sha256,token);
        input.Position=0;
        Directory.CreateDirectory(versions);
        // Random staging and destination prevent collisions; the old installation remains untouched.
        var id=Guid.NewGuid().ToString("N");
        var temp=Path.Combine(versions,".pending-"+id);
        var final=Path.Combine(versions,"GameLingo-"+update.Version.ToString(3)+"-"+id);
        Directory.CreateDirectory(temp);
        var files=new Dictionary<string,(long Bytes,string Hash)>(StringComparer.OrdinalIgnoreCase);
        var entries=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try{
            using(var archive=new ZipArchive(input,ZipArchiveMode.Read,true)){
                if(archive.Entries.Count is 0 or >MaxEntries)throw new InvalidDataException("Invalid ZIP entry count.");
                long total=0;
                foreach(var entry in archive.Entries){
                    token.ThrowIfCancellationRequested();
                    var name=entry.FullName.Replace('\\','/');
                    if(name=="GameLingo/"&&entry.Length==0)continue;
                    if(!name.StartsWith("GameLingo/",StringComparison.Ordinal))throw new InvalidDataException("Unexpected ZIP root.");
                    bool directory=name.EndsWith('/');
                    var relative=name["GameLingo/".Length..].TrimEnd('/');
                    var parts=relative.Split('/');
                    if(parts.Any(p=>!SafeSegment(p))||!entries.Add(relative))throw new InvalidDataException("Unsafe or duplicate ZIP path.");
                    int mode=(entry.ExternalAttributes>>16)&0xf000;
                    if(mode!=0&&mode!=0x8000&&mode!=0x4000 || (entry.ExternalAttributes&0x400)!=0)throw new InvalidDataException("ZIP special file.");
                    if(directory&&entry.Length!=0)throw new InvalidDataException("Invalid ZIP directory.");
                    var path=Path.Combine(temp,Path.Combine(parts));
                    if(directory){Directory.CreateDirectory(path);continue;}
                    if(entry.Length<0||entry.Length>MaxExpanded-total)throw new InvalidDataException("ZIP exceeds expanded size limit.");
                    total+=entry.Length;
                    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                    using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                    await using(var source=entry.Open())
                    await using(var dest=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None,65536,true)){
                        byte[] buffer=new byte[65536];long actual=0;int n;
                        while((n=await source.ReadAsync(buffer.AsMemory(),token))!=0){
                            actual+=n;
                            if(actual>entry.Length)throw new InvalidDataException("ZIP entry size mismatch.");
                            hash.AppendData(buffer,0,n);
                            await dest.WriteAsync(buffer.AsMemory(0,n),token);
                        }
                        if(actual!=entry.Length)throw new InvalidDataException("ZIP entry truncated.");
                    }
                    files.Add(relative,(entry.Length,Convert.ToHexString(hash.GetHashAndReset())));
                    // Preserve Windows Internet-zone warnings on the extracted binaries.
                    if(OperatingSystem.IsWindows())File.WriteAllText(path+":Zone.Identifier","[ZoneTransfer]\r\nZoneId=3\r\n");
                }
            }
            if(Required.Any(x=>!files.ContainsKey(x))||files[Manifest].Bytes>4*1024*1024)throw new InvalidDataException("Incomplete native package.");
            using(var doc=JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(temp,Manifest),token))){
                var root=doc.RootElement;
                var commit=root.GetProperty("commit").GetString()??"";
                var tagMatch=Regex.Match(update.Tag,@"-test-([a-f0-9]{8})-r([1-9]\d*)$");
                if(!tagMatch.Success||!Regex.IsMatch(commit,@"^[a-f0-9]{40}$")||!commit.StartsWith(tagMatch.Groups[1].Value,StringComparison.Ordinal)
                    ||root.GetProperty("version").GetString()!=update.Version.ToString(3)
                    ||root.GetProperty("run").GetString()!=tagMatch.Groups[2].Value
                    ||root.GetProperty("architecture").GetString()!="win-x64"
                    ||!root.GetProperty("selfContained").GetBoolean()||!root.GetProperty("developmentOnly").GetBoolean())
                    throw new InvalidDataException("Package identity mismatch.");
                var listed=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach(var item in root.GetProperty("files").EnumerateArray()){
                    var name=item.GetProperty("path").GetString()??"";
                    if(name.Equals(Manifest,StringComparison.OrdinalIgnoreCase)||!listed.Add(name)||!files.TryGetValue(name,out var actual)
                       ||item.GetProperty("bytes").GetInt64()!=actual.Bytes||!string.Equals(item.GetProperty("sha256").GetString(),actual.Hash,StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("Package file inventory mismatch.");
                }
                if(listed.Count!=files.Count-1)throw new InvalidDataException("Unlisted package files.");
            }
            token.ThrowIfCancellationRequested();
            Directory.Move(temp,final);
            return final;
        }catch{
            try{Directory.Delete(temp,true);}catch(IOException){}catch(UnauthorizedAccessException){}
            throw;
        }
    }
    private static bool SafeSegment(string part)
    {
        if(part.Length is 0 or >200||part is "." or ".."||part.EndsWith('.')||part.EndsWith(' ')||
           part.Any(c=>c<32||"<>:\"/\\|?*".Contains(c)))return false;
        var baseName=part.Split('.')[0].TrimEnd(' ');
        return !Regex.IsMatch(baseName,@"^(CON|PRN|AUX|NUL|COM[1-9¹²³]|LPT[1-9¹²³]|CONIN\$|CONOUT\$)$",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
    }
}

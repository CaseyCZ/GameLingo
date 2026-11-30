using GameLingo.Core;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;

internal static class NativeUpdateStageChecks
{
    internal static async Task Run()
    {
        var root=Path.Combine(Path.GetTempPath(),"GameLingo-test-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try{
            string zip=Path.Combine(root,"candidate.zip"),versions=Path.Combine(root,"versions");
            string old=Path.Combine(root,"old");Directory.CreateDirectory(old);
            File.WriteAllText(Path.Combine(old,"keep.txt"),"old");
            const string tag="v0.5.14-test-abcdef12-r123";
            var required=new[]{"GameLingo.Windows.exe","GameLingo.Windows.dll","GameLingo.Core.dll","coreclr.dll","PresentationFramework.dll","GameLingoReleaseNotes.json"};
            WindowsUpdate MakeZip(string? malicious=null,bool tamper=false)
            {
                if(File.Exists(zip))File.Delete(zip);
                using(var archive=ZipFile.Open(zip,ZipArchiveMode.Create)){
                    var files=new List<object>();
                    foreach(var name in required){
                        byte[] data=System.Text.Encoding.UTF8.GetBytes("test "+name);
                        using(var stream=archive.CreateEntry("GameLingo/"+name).Open())stream.Write(data);
                        files.Add(new{path=name,bytes=data.Length,sha256=tamper?new string('0',64):Convert.ToHexString(SHA256.HashData(data))});
                    }
                    var metadata=JsonSerializer.SerializeToUtf8Bytes(new{version="0.5.14",commit="abcdef12"+new string('0',32),run="123",architecture="win-x64",selfContained=true,developmentOnly=true,files});
                    using(var stream=archive.CreateEntry("GameLingo/WindowsNativeProvenance.json").Open())stream.Write(metadata);
                    if(malicious!=null){using var stream=archive.CreateEntry(malicious).Open();stream.WriteByte(1);}
                }
                return new WindowsUpdate(new Version(0,5,14),tag,new Uri("https://github.com/CaseyCZ/GameLingo/releases/download/"+tag+"/"+WindowsUpdate.NativeAssetName),new FileInfo(zip).Length,Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(zip))),NativeZip:true);
            }
            var valid=MakeZip();
            var prepared=await WindowsNativeUpdateStage.PrepareAsync(valid,zip,versions,CancellationToken.None);
            if(!File.Exists(Path.Combine(prepared,"GameLingo.Windows.exe"))||File.ReadAllText(Path.Combine(old,"keep.txt"))!="old")throw new Exception("Side-by-side preparation failed");
            int count=Directory.GetDirectories(versions).Length;
            async Task Reject(WindowsUpdate update)
            {
                try{await WindowsNativeUpdateStage.PrepareAsync(update,zip,versions,CancellationToken.None);throw new Exception("Unsafe ZIP accepted");}catch(InvalidDataException){}
                if(Directory.GetDirectories(versions).Length!=count)throw new Exception("Failed stage left a directory");
            }
            await Reject(MakeZip("GameLingo/../escape.exe"));
            await Reject(MakeZip("GameLingo/CON.txt"));
            await Reject(MakeZip("GameLingo/gamelingo.windows.exe"));
            await Reject(MakeZip("GameLingo/unlisted.exe"));
            await Reject(MakeZip(tamper:true));
            await Reject(MakeZip() with {Sha256=new string('0',64)});
            if(File.Exists(Path.Combine(root,"escape.exe")))throw new Exception("ZIP escaped staging");
        }finally{Directory.Delete(root,true);}
    }
}

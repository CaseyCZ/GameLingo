using System.Text.Json;

namespace GameLingo.Core;

// Application-wide emergency stop shortcut; independent of game profiles.
public sealed record StopShortcut(uint Modifiers,uint Key)
{
    public static StopShortcut Default { get; }=new(3,0x77);
    public bool Valid => (Modifiers is 1 or 2 or 3 or 5 or 6 or 7)
        && (Key is >= 0x70 and <= 0x7B or >= 0x41 and <= 0x5A);
    public uint NativeModifiers => Modifiers|0x4000; // MOD_NOREPEAT
    public static StopShortcut Load(string path)
    {
        try {
            if(!File.Exists(path)||new FileInfo(path).Length>4096)return Default;
            var value=JsonSerializer.Deserialize<StopShortcut>(File.ReadAllText(path));
            return value?.Valid==true?value:Default;
        }catch(IOException){}catch(UnauthorizedAccessException){}catch(JsonException){}
        return Default;
    }
    public void Save(string path)
    {
        if(!Valid)throw new InvalidDataException("Invalid stop shortcut.");
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        var temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            using(var output=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                JsonSerializer.Serialize(output,this);output.Flush(true);
            }
            File.Move(temp,path,true);
        }finally{try{File.Delete(temp);}catch(IOException){}catch(UnauthorizedAccessException){}}
    }
}

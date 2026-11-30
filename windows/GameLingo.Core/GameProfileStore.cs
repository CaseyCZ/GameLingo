using System.Text.Json;
namespace GameLingo.Core;

// Pixel-zone profiles for the currently packaged application; normalized standalone
// profiles remain untouched. No window handles, API keys, or screenshots are saved.
public sealed record GameOverlayStyle(int FontSize=15,bool Bold=true,int Ink=0xFFFFFF,int Background=0,float Opacity=.65f,int Alignment=0)
{
    public bool Valid=>FontSize is >=10 and <=200&&Ink is >=0 and <=0xFFFFFF&&Background is >=0 and <=0xFFFFFF&&
        float.IsFinite(Opacity)&&Opacity is >=0 and <=1&&Alignment is >=0 and <=3;
}
public sealed record GameProfile(string Name,TranslumoZoneOptions Options,string Source,string Target,GameOverlayStyle Style,
    string? Executable=null,bool AutoApply=false)
{
    public bool Valid=>Name is {Length:>0 and <=80}&&Name==Name.Trim()&&!Name.Any(char.IsControl)&&
        Options?.Valid==true&&Options.Mode is 1 or 2&&(Options.Mode!=2||Options.Zones.Count>0)&&
        Profile.Sources.Contains(Source)&&Profile.Targets.Contains(Target)&&Style?.Valid==true&&
        (Executable==null||(Executable.Length<=1024&&Executable.EndsWith(".exe",StringComparison.OrdinalIgnoreCase)&&
        !Executable.Any(char.IsControl)))&&(!AutoApply||Options.Mode==1&&!string.IsNullOrWhiteSpace(Executable));
    public GameProfile Portable()=>this with {Executable=null,AutoApply=false};
}
public sealed class GameProfileStore(string path)
{
    private const long MaxBytes=2*1024*1024;
    private static readonly JsonSerializerOptions Json=new(){WriteIndented=true};
    private static bool ValidList(List<GameProfile>? values)=>values is {Count:<=100}&&values.All(p=>p?.Valid==true)&&
        values.Select(p=>p.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count()==values.Count&&
        values.Where(p=>p.AutoApply).Select(p=>p.Executable).Distinct(StringComparer.OrdinalIgnoreCase).Count()==values.Count(p=>p.AutoApply);
    public List<GameProfile> Load()
    {
        if(!File.Exists(path))return [];
        if(new FileInfo(path).Length>MaxBytes)throw new InvalidDataException("Profile file too large.");
        var values=JsonSerializer.Deserialize<List<GameProfile>>(File.ReadAllText(path));
        if(!ValidList(values))throw new InvalidDataException("Invalid profiles; original file preserved.");
        return values!;
    }
    public void Save(List<GameProfile> values)
    {
        if(!ValidList(values))throw new InvalidDataException("Invalid or duplicate profiles / automatic game assignments.");
        // Never silently replace a corrupt existing store.
        _=Load();
        var data=JsonSerializer.SerializeToUtf8Bytes(values,Json);
        if(data.Length>MaxBytes)throw new InvalidDataException("Profile file too large.");
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        File.WriteAllBytes(path+".tmp",data);File.Move(path+".tmp",path,true);
    }
    public static GameProfile? Match(IEnumerable<GameProfile> values,string? executable)
    {
        if(string.IsNullOrWhiteSpace(executable))return null;
        var matches=values.Where(p=>p.Valid&&p.AutoApply&&string.Equals(p.Executable,executable,StringComparison.OrdinalIgnoreCase)).Take(2).ToArray();
        return matches.Length==1?matches[0]:null;
    }
    public static GameProfile Import(string file)
    {
        if(new FileInfo(file).Length>65536)throw new InvalidDataException("Profile import too large.");
        var p=JsonSerializer.Deserialize<GameProfile>(File.ReadAllText(file));
        if(p?.Valid!=true)throw new InvalidDataException("Invalid profile import.");
        return p.Portable();
    }
    public static void Export(string file,GameProfile profile)
    {
        if(!profile.Valid)throw new InvalidDataException("Invalid profile.");
        File.WriteAllBytes(file,JsonSerializer.SerializeToUtf8Bytes(profile.Portable(),Json));
    }
}

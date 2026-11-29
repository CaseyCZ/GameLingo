using System.Text.Json;
using System.Text.RegularExpressions;

namespace GameLingo.Core;

public record Region(double X, double Y, double W, double H)
{
    public bool Valid => double.IsFinite(X) && double.IsFinite(Y) && double.IsFinite(W) && double.IsFinite(H)
        && X >= 0 && Y >= 0 && W >= .005 && H >= .005 && X + W <= 1.000001 && Y + H <= 1.000001;
}
public record Zone(Region Input, Region Output)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public bool ReplacesOriginal => Input == Output;
}
public static class ZoneLayout
{
    // Identical input/output is intentional replacement; cross-zone collisions remain forbidden.
    public static bool HasConflicts(IReadOnlyList<Zone> zones)
    {
        for(int i=0;i<zones.Count;i++)
        for(int j=0;j<zones.Count;j++){
            if(i==j && zones[i].ReplacesOriginal)continue;
            if(SubtitleDetector.Overlap(zones[i].Input,zones[j].Output))return true;
            if(i!=j && SubtitleDetector.Overlap(zones[i].Output,zones[j].Output))return true;
        }
        return false;
    }
}
public record GlossaryRule(string Original, string Incorrect, string Correct);
public class Profile
{
    public string Name { get; set; } = "Default";
    public string Source { get; set; } = "en";
    public string Target { get; set; } = "cs";
    public string Ui { get; set; } = "cs";
    public bool GpuCapture { get; set; } = true;
    public bool Automatic { get; set; } = true;
    public bool Cache { get; set; } = true;
    public double FontSize { get; set; } = 36;
    public string Foreground { get; set; } = "#FFFFFF";
    public string Background { get; set; } = "#D9000000";
    public List<Zone> Zones { get; set; } = [new(new(.15,.72,.70,.13),new(.15,.87,.70,.12))];
    public List<GlossaryRule> Glossary { get; set; } = [];
    public static readonly string[] Sources = ["en","de","fr","es","it","pt"];
    public static readonly string[] Targets = ["cs","sk","en","de","pl","fr","es","it","pt"];
    public bool Valid => Name is { Length: > 0 and <= 80 } && Sources.Contains(Source) && Targets.Contains(Target)
        && new[]{"cs","sk","en"}.Contains(Ui) && double.IsFinite(FontSize) && FontSize is >= 12 and <= 100
        && Regex.IsMatch(Foreground ?? "", "^#[0-9A-Fa-f]{6}$") && Regex.IsMatch(Background ?? "", "^#[0-9A-Fa-f]{8}$")
        && Zones is {Count: >= 1 and <= 10} && Zones.All(z => z?.Input?.Valid == true && z.Output?.Valid == true)
        && Glossary is {Count: <= 500} && Glossary.All(r=>r is not null && r.Original is {Length: >0 and <=500}
            && r.Incorrect is {Length: >0 and <=500} && r.Correct is {Length: <=500});
    public string ApplyGlossary(string original, string translated)
    {
        foreach(var rule in Glossary)
            if(original.Contains(rule.Original, StringComparison.OrdinalIgnoreCase))
                translated = translated.Replace(rule.Incorrect,rule.Correct,StringComparison.Ordinal);
        return translated;
    }
}
public sealed class Profiles(string path)
{
    public List<Profile> Load()
    {
        if(!File.Exists(path)) return [new()];
        try {
            if(new FileInfo(path).Length>32*1024*1024)throw new InvalidDataException("Profile file too large.");
            var result = JsonSerializer.Deserialize<List<Profile>>(File.ReadAllText(path));
            if(result is {Count: >0 and <=100} && result.All(p=>p?.Valid==true)) return result;
        } catch(JsonException) { }
        throw new InvalidDataException("Invalid profile file. Original file has not been changed.");
    }
    public void Save(List<Profile> profiles)
    {
        if(profiles.Count is <1 or >100 || profiles.Any(p=>!p.Valid)) throw new InvalidDataException("Invalid profiles.");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp=path+".tmp";
        File.WriteAllText(temp,JsonSerializer.Serialize(profiles,new JsonSerializerOptions{WriteIndented=true}));
        File.Move(temp,path,true);
    }
}
public sealed class TranslationMemory(int capacity=1000)
{
    private readonly Dictionary<string,string> values=new();
    public int Count=>values.Count;
    public bool TryGet(string key,out string value)=>values.TryGetValue(key,out value!);
    public void Put(string key,string value)
    {
        if(capacity<1 || string.IsNullOrWhiteSpace(value)) return;
        if(values.Count>=capacity && !values.ContainsKey(key)) values.Remove(values.Keys.First());
        values[key]=value;
    }
    public void Clear()=>values.Clear();
}
public sealed class ZoneState
{
    public string Candidate {get;private set;}="";
    public string Displayed {get;private set;}="";
    private int repeats;
    public long Revision {get;private set;}
    public bool CanTranslate(bool automatic)=>Candidate.Length>0 && Candidate!=Displayed && repeats>=(automatic?2:1);
    public bool Matches(string source,long revision)=>Revision==revision && Candidate==source;
    public bool Observe(string value,bool automatic)
    {
        value=Regex.Replace(value.Trim(),@"\s+"," ");
        if(value.Length>500) value="";
        if(value!=Candidate){Candidate=value; repeats=1;Revision++;}else if(repeats<2)repeats++;
        return repeats >= (automatic?2:1) && Candidate!=Displayed;
    }
    public bool IsCurrent(string source)=>source==Candidate && source==Displayed && source.Length>0;
    public void InvalidateDisplay()=>Displayed="";
    public bool Accept(string source)
    {
        if(source!=Candidate)return false;
        Displayed=source;return true;
    }
}

using System.Text.Json;
using System.Text.RegularExpressions;

namespace GameLingo.Core;

public record Region(double X, double Y, double W, double H)
{
    public bool Valid => double.IsFinite(X) && double.IsFinite(Y) && double.IsFinite(W) && double.IsFinite(H)
        && X >= 0 && Y >= 0 && W >= .005 && H >= .005 && X + W <= 1.000001 && Y + H <= 1.000001;
}
public record Zone(Region Input, Region Output, bool ReplaceOriginal=false)
{
    public Region EffectiveOutput => ReplaceOriginal?Input:Output;
}
public static class RegionLayout
{
    public static bool Overlap(Region a,Region b)=>a.X<b.X+b.W-1e-9&&b.X<a.X+a.W-1e-9&&a.Y<b.Y+b.H-1e-9&&b.Y<a.Y+a.H-1e-9;
    public static bool Compatible(IReadOnlyList<Zone> zones,bool gpu)
    {
        for(int i=0;i<zones.Count;i++){
            var a=zones[i];
            if(a.ReplaceOriginal&&!gpu)return false;
            if(!a.ReplaceOriginal&&Overlap(a.Input,a.EffectiveOutput))return false;
            for(int j=0;j<zones.Count;j++){
                if(i==j)continue;
                var b=zones[j];
                if(Overlap(a.EffectiveOutput,b.Input)||Overlap(a.EffectiveOutput,b.EffectiveOutput))return false;
            }
        }
        return true;
    }
}
public sealed class CaptionHistory
{
    private readonly Queue<string> lines=new();
    public string Add(string value,bool enabled)
    {
        if(string.IsNullOrWhiteSpace(value))return "";
        if(!enabled){lines.Clear();return value;}
        if(lines.Count==0||lines.Last()!=value){
            if(lines.Count>=3)lines.Dequeue();
            lines.Enqueue(value);
        }
        return string.Join(Environment.NewLine,lines);
    }
    public void Clear()=>lines.Clear();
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
    // Separate from the legacy per-zone OCR stabilization flag.
    public bool FullScreenAutomatic { get; set; } = false;
    public AutomaticOcrStability Stability { get; set; } = AutomaticOcrStability.Balanced;
    public bool CompareSimilarText { get; set; } = true;
    public bool Cache { get; set; } = true;
    // Existing profiles keep memory-only caching until the user explicitly opts in.
    public bool PersistentCache { get; set; } = false;
    public bool History { get; set; } = false;
    public double FontSize { get; set; } = 36;
    public string Foreground { get; set; } = "#FFFFFF";
    public string Background { get; set; } = "#D9000000";
    public List<Zone> Zones { get; set; } = [new(new(.15,.72,.70,.13),new(.15,.87,.70,.12))];
    public List<GlossaryRule> Glossary { get; set; } = [];
    public static readonly string[] Sources = ["en","de","fr","es","it","pt"];
    public static readonly string[] Targets = ["cs","sk","en","de","pl","fr","es","it","pt"];
    public bool Valid => Name is { Length: > 0 and <= 80 } && !string.IsNullOrWhiteSpace(Name) && !Name.Any(char.IsControl) && Sources.Contains(Source) && Targets.Contains(Target)
        && new[]{"cs","sk","en"}.Contains(Ui) && Enum.IsDefined(Stability) && double.IsFinite(FontSize) && FontSize is >= 12 and <= 100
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
            using var input=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read);
            using var doc=JsonDocument.Parse(input);
            // Legacy pixel-zone stores require explicit conversion with original screen dimensions.
            // Never silently deserialize them as normalized default profiles.
            if(doc.RootElement.ValueKind!=JsonValueKind.Array||doc.RootElement.EnumerateArray().Any(p=>p.ValueKind!=JsonValueKind.Object||p.TryGetProperty("Options",out _)))
                throw new InvalidDataException("Invalid profile file. Original file has not been changed.");
            var result = doc.RootElement.Deserialize<List<Profile>>();
            if(result is {Count: >0 and <=100} && result.All(p=>p?.Valid==true)) return result;
        } catch(JsonException) { }
        throw new InvalidDataException("Invalid profile file. Original file has not been changed.");
    }
    public void Save(List<Profile> profiles)
    {
        if(profiles.Count is <1 or >100 || profiles.Any(p=>p?.Valid!=true) || profiles.Select(p=>p.Name.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=profiles.Count) throw new InvalidDataException("Invalid profiles.");
        // Protect the original even when called outside the UI.
        _=Load();
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        var bytes=JsonSerializer.SerializeToUtf8Bytes(profiles,new JsonSerializerOptions{WriteIndented=true});
        if(bytes.Length>32*1024*1024)throw new InvalidDataException("Profile file too large.");
        AtomicWrite(path,bytes);
    }
    public int LastIndex(IReadOnlyList<Profile> profiles)
    {
        try {
            var selection=path+".selected";
            if(!File.Exists(selection)||new FileInfo(selection).Length>1024)return 0;
            var name=File.ReadAllText(selection);
            for(int i=0;i<profiles.Count;i++)if(string.Equals(profiles[i].Name,name,StringComparison.OrdinalIgnoreCase))return i;
        }catch(IOException){}catch(UnauthorizedAccessException){}
        return 0;
    }
    public void Remember(string name)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        var selection=path+".selected";
        AtomicWrite(selection,System.Text.Encoding.UTF8.GetBytes(name));
    }
    private static void AtomicWrite(string destination,byte[] bytes)
    {
        var temp=destination+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            using(var output=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){output.Write(bytes);output.Flush(true);}
            File.Move(temp,destination,true);
        }finally{try{File.Delete(temp);}catch(IOException){}catch(UnauthorizedAccessException){}}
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
    // Keep accepted text through one uncertain OCR read, never through a confirmed change.
    public bool ShouldClearDisplay(bool automatic)=>Displayed.Length>0&&Candidate!=Displayed&&repeats>=(automatic?2:1);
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

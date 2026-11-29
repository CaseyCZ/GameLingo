namespace GameLingo.Core;

// Single-owner, session-local state. Track identity is the anchored object, not
// a value-equal record: a disappeared/recreated block cannot accept an old request.
public sealed class AutomaticTranslationBook(bool useCache)
{
    private readonly TranslationMemory memory=new(1000);
    private readonly Dictionary<PositionedText,string> active=new(ReferenceEqualityComparer.Instance);
    private HashSet<PositionedText> live=new(ReferenceEqualityComparer.Instance);
    private PositionedText[] observed=[];
    private int cursor;
    public void Update(IReadOnlyList<PositionedText> current,IReadOnlyList<PositionedText> latest)
    {
        live=new HashSet<PositionedText>(current,ReferenceEqualityComparer.Instance);
        observed=latest.Where(live.Contains).Take(40).ToArray();
        foreach(var key in active.Keys.Where(x=>!live.Contains(x)).ToArray())active.Remove(key);
        foreach(var block in observed){
            if(active.ContainsKey(block))continue;
            if(useCache&&memory.TryGet(block.Text,out var cached)){active[block]=cached;continue;}
            // Identical current blocks may share an active translation even when historical reuse is disabled.
            var existing=active.FirstOrDefault(x=>x.Key.Text==block.Text);
            if(existing.Key!=null)active[block]=existing.Value;
        }
    }
    public bool IsLive(PositionedText source)=>live.Contains(source);
    public bool TryGet(PositionedText source,out string value)=>active.TryGetValue(source,out value!);
    public PositionedText? Next()
    {
        if(observed.Length==0)return null;
        for(int i=0;i<observed.Length;i++){
            int index=(cursor+i)%observed.Length;
            var candidate=observed[index];
            if(active.ContainsKey(candidate))continue;
            cursor=(index+1)%observed.Length;
            return candidate;
        }
        return null;
    }
    public bool Complete(PositionedText requested,string? value)
    {
        if(!observed.Any(x=>ReferenceEquals(x,requested))||
            string.IsNullOrWhiteSpace(value)||value.Length>2000||
            value.Any(c=>char.IsControl(c)&&c!='\n'&&c!='\t'))return false;
        if(useCache)memory.Put(requested.Text,value);
        foreach(var item in observed.Where(x=>x.Text==requested.Text))active[item]=value;
        return true;
    }
    public void ClearLive(){active.Clear();live.Clear();observed=[];cursor=0;}
}

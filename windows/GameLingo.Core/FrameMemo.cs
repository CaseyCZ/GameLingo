namespace GameLingo.Core;

/// <summary>Small session-scoped cache of exact frame fingerprints and OCR text.
/// A changed fingerprint is never reused. No image bytes or disk writes.</summary>
public sealed class FrameMemo<TKey>(int capacity) where TKey:notnull
{
    private readonly Dictionary<TKey,(string Fingerprint,string Text)> entries=new();
    public bool TryGet(TKey key,string fingerprint,out string text)
    {
        if(entries.TryGetValue(key,out var entry)&&entry.Fingerprint==fingerprint){text=entry.Text;return true;}
        text="";return false;
    }
    public void Put(TKey key,string fingerprint,string text)
    {
        if(capacity<1||text.Length>4000)return;
        if(entries.Count>=capacity&&!entries.ContainsKey(key))entries.Remove(entries.Keys.First());
        entries[key]=(fingerprint,text);
    }
    public void Clear()=>entries.Clear();
}

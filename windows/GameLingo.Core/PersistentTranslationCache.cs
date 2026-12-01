using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace GameLingo.Core;

/// <summary>Optional local cache shared by both modes; raw provider output only.
/// Store a digest of the input, never its original text. This is not encryption.
/// All reads/writes are bounded, and replacement uses a same-directory temp file.</summary>
public sealed class PersistentTranslationCache
{
    private const int Capacity=2000;
    private const long MaxFile=32L*1024*1024;
    private readonly string path;
    private readonly object gate=new();
    private readonly Dictionary<string,string> values=new(StringComparer.Ordinal);
    private readonly LinkedList<string> order=new();
    private readonly Dictionary<string,LinkedListNode<string>> nodes=new(StringComparer.Ordinal);
    private bool loaded,dirty;
    private int writes;
    public PersistentTranslationCache(string path)=>this.path=Path.GetFullPath(path);
    public int Count { get { lock(gate)return values.Count; } }
    public bool LastWriteFailed {get;private set;}
    private sealed record Entry(string Key,string Value);
    private static string Key(string provider,string source,string target,string text)=>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(provider+"\0"+source+"\0"+target+"\0"+text)));
    internal static bool ValidText(string? value)=>!string.IsNullOrWhiteSpace(value)&&value.Length<=2000&&
        !value.Any(c=>char.IsControl(c)&&c!='\n'&&c!='\t')&&!value.StartsWith("MYMEMORY WARNING",StringComparison.OrdinalIgnoreCase);
    private void Touch(string key)
    {
        if(nodes.Remove(key,out var node))order.Remove(node);
        nodes[key]=order.AddLast(key);
    }
    private void RemoveOldest()
    {
        var key=order.First!.Value;order.RemoveFirst();nodes.Remove(key);values.Remove(key);
    }
    private void Load()
    {
        if(loaded)return;
        loaded=true;
        try{
            if(!File.Exists(path))return;
            using var input=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read);
            if(input.Length>MaxFile)throw new InvalidDataException("Cache too large.");
            var list=JsonSerializer.Deserialize<List<Entry>>(input);
            if(list==null||list.Count>Capacity)throw new InvalidDataException("Invalid cache.");
            foreach(var item in list){
                if(item==null||item.Key==null||!Regex.IsMatch(item.Key,@"^[A-F0-9]{64}$")||
                    !ValidText(item.Value)||!values.TryAdd(item.Key,item.Value))throw new InvalidDataException("Invalid cache entry.");
                Touch(item.Key);
            }
        }catch(Exception e) when(e is IOException or InvalidDataException or UnauthorizedAccessException or JsonException){
            values.Clear();nodes.Clear();order.Clear();
        }
    }
    public bool TryGet(string provider,string source,string target,string text,out string value)
    {
        lock(gate){
            Load();
            var key=Key(provider,source,target,text);
            if(!values.TryGetValue(key,out value!))return false;
            Touch(key);dirty=true;return true;
        }
    }
    public void Put(string provider,string source,string target,string text,string value)
    {
        if(text.Length is <1 or >500||!ValidText(value))return;
        lock(gate){
            Load();
            var key=Key(provider,source,target,text);
            if(values.Count>=Capacity&&!values.ContainsKey(key))RemoveOldest();
            values[key]=value;Touch(key);dirty=true;
            if(++writes>=20)Flush();
        }
    }
    public void Flush()
    {
        lock(gate){
            if(!dirty)return;
            string? temp=null;
            try{
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
                var data=JsonSerializer.SerializeToUtf8Bytes(order.Select(key=>new Entry(key,values[key])).ToList());
                if(data.Length>MaxFile)throw new InvalidDataException("Cache too large.");
                using(var output=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                    output.Write(data);output.Flush(true);
                }
                File.Move(temp,path,true);dirty=false;LastWriteFailed=false;
            }catch(Exception e) when(e is IOException or InvalidDataException or UnauthorizedAccessException){
                LastWriteFailed=true;
            }finally{
                writes=0;
                if(temp!=null)try{File.Delete(temp);}catch(IOException){}catch(UnauthorizedAccessException){}
            }
        }
    }
    public void Clear()
    {
        lock(gate){
            // Report deletion failure; do not claim the on-disk data were erased.
            try{File.Delete(path);}catch(DirectoryNotFoundException){}
            values.Clear();order.Clear();nodes.Clear();loaded=true;dirty=false;writes=0;LastWriteFailed=false;
        }
    }
}

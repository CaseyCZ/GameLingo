using System.Net;
using System.Text;
using GameLingo.Core;

static void Check(bool ok,string message){if(!ok)throw new Exception(message);}
Check(new Profile().Valid,"Default profile invalid");
Check(new Profile().GpuCapture,"Default GPU capture not enabled");
Check(System.Text.Json.JsonSerializer.Deserialize<Profile>("{}")!.GpuCapture,"Old profiles lack default capture backend");
Check(!System.Text.Json.JsonSerializer.Deserialize<Profile>("{\"GpuCapture\":false}")!.GpuCapture,"Explicit GDI mode not restored");
Check(!new Region(0,0,2,1).Valid,"Oversized region accepted");
Check(!new Region(double.NaN,0,.1,.1).Valid,"NaN accepted");
var profile=new Profile{Glossary=[new("quest","úkol","mise")]};
Check(profile.ApplyGlossary("quest","úkol")=="mise","Glossary not applied");
Check(profile.ApplyGlossary("other","úkol")=="úkol","Glossary applied out of scope");
var memory=new TranslationMemory(2);
memory.Put("1","a");memory.Put("2","b");memory.Put("3","c");
Check(memory.Count==2&&!memory.TryGet("1",out _),"Cache not bounded");
memory.Clear();Check(memory.Count==0,"Cache not cleared");
var state=new ZoneState();
Check(!state.Observe("new   text",true),"Automatic mode failed to debounce");
Check(state.Observe("new text",true),"Automatic stable text missing");
Check(!state.Accept("old text"),"Stale result accepted");
Check(state.Accept("new text"),"Current text rejected");
Check(!state.Observe("new text",true),"Duplicate text accepted");
Check(state.Observe("",false)&&state.Accept(""),"Empty subtitle not cleared");
var path=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString(),"profiles.json");
try{
    var store=new Profiles(path);
    Check(store.Load().Count==1,"Default profile not created");
    store.Save([profile]);
    Check(store.Load()[0].Glossary[0].Correct=="mise","Profile roundtrip failed");
    File.WriteAllText(path,"{bad json");
    try{store.Load();throw new Exception("Corrupt profile accepted");}catch(InvalidDataException){}
    Check(File.ReadAllText(path)=="{bad json","Corrupt file overwritten");
}finally{Directory.Delete(Path.GetDirectoryName(path)!,true);}
Check(GoogleTranslator.Parse(Encoding.UTF8.GetBytes("[[[\"A\",\"x\"],[\"B\",\"y\"]]]"))=="AB","Segment assembly failed");
try{GoogleTranslator.Parse(Encoding.UTF8.GetBytes("[[[123]]]"));throw new Exception("Invalid response accepted");}catch(InvalidDataException){}
using(var translator=new GoogleTranslator(new Stub())){
    Check(await translator.TranslateAsync("Use 15 ↑","en","cs",CancellationToken.None)=="Použij 15 ↑","Protected tokens not restored");
}
Console.WriteLine("Windows core tests passed");

sealed class Stub:HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token)
    {
        if(request.RequestUri?.Host!="translate.googleapis.com"||request.RequestUri.Scheme!="https")throw new Exception("Invalid endpoint");
        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent("[[[\"Použij GLZ0QZX GLZ1QZX\",\"original\"]]]")});
    }
}

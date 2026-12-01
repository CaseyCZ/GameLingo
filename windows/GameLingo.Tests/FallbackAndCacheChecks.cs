using System.Net;
using System.Text;
using GameLingo.Core;

internal static class FallbackAndCacheChecks
{
    internal static async Task Run()
    {
        var root=Path.Combine(Path.GetTempPath(),"GameLingo-cache-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try{
            var path=Path.Combine(root,"cache.json");
            var cache=new PersistentTranslationCache(path);
            using(var translator=new FallbackTranslator(cache,new Limited(),new Backup())){
                var result=await translator.TranslateAsync("Use 15 ↑","en","cs",CancellationToken.None);
                if(result!="Použij 15 ↑")throw new Exception("Fallback token restoration failed");
                if(!translator.TryCached("Use 15 ↑","en","cs",out var cached)||cached!=result)throw new Exception("Fallback cache miss");
                if(translator.TryCached("Use 15 ↑","en","sk",out _))throw new Exception("Cache language crossed");
            }
            var restored=new PersistentTranslationCache(path);
            if(!restored.TryGet(FallbackTranslator.Memory,"en","cs","Use 15 ↑",out var value)||value!="Použij 15 ↑")
                throw new Exception("Cache not persisted");
            if(File.ReadAllText(path).Contains("Use 15"))throw new Exception("Original text persisted");
            restored.Clear();
            if(File.Exists(path)||restored.TryGet(FallbackTranslator.Memory,"en","cs","Use 15 ↑",out _))throw new Exception("Cache not cleared");
            using(var off=new FallbackTranslator(null,new Limited(),new Backup())){
                await off.TranslateAsync("Use 15 ↑","en","cs",CancellationToken.None);
                if(off.TryCached("Use 15 ↑","en","cs",out _))throw new Exception("Cache disabled but reused");
            }
            if(File.Exists(path))throw new Exception("Cache-off write");
            File.WriteAllText(path,"{bad json");
            if(new PersistentTranslationCache(path).TryGet(FallbackTranslator.Memory,"en","cs","Use 15 ↑",out _))throw new Exception("Corrupt cache accepted");
        }finally{Directory.Delete(root,true);}
    }
    private sealed class Limited:HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token)=>
            Task.FromResult(new HttpResponseMessage((HttpStatusCode)429));
    }
    private sealed class Backup:HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token)
        {
            if(request.RequestUri!.Scheme!="https")throw new Exception("Insecure fallback");
            return Task.FromResult(request.RequestUri.Host switch{
                "edge.microsoft.com"=>new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent("test-token")},
                "api-edge.cognitive.microsofttranslator.com"=>new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent("[{\"translations\":[{\"to\":\"sk\",\"text\":\"wrong language\"}]}]")},
                "api.mymemory.translated.net"=>new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent("{\"responseStatus\":200,\"responseData\":{\"translatedText\":\"Použij GLZ0QZX GLZ1QZX\"}}")},
                _=>throw new Exception("Unexpected host")
            });
        }
    }
}

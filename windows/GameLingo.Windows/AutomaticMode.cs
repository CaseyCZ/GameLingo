using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using GameLingo.Core;
using Forms=System.Windows.Forms;

namespace GameLingo.Windows;

public partial class MainWindow
{
    private void ModeChanged(object sender,RoutedEventArgs e)
    {
        if(!ready)return;
        bool enabled=AutoTile.IsChecked==true;
        FastTile.IsEnabled=enabled;BalancedTile.IsEnabled=enabled;StableTile.IsEnabled=enabled;CompareSimilar.IsEnabled=enabled;
        FallbackOcr.IsChecked=!enabled;
        FixedDropout.IsChecked=enabled;FixedBackground.IsChecked=enabled;FixedPlacement.IsChecked=enabled;
        Automatic.IsEnabled=!enabled;History.IsEnabled=!enabled;
        ForegroundChoice.IsEnabled=!enabled;BackgroundChoice.IsEnabled=!enabled;
        SyncZoneControls();
        // Keep the stored automatic speed when temporarily using standard mode.
    }

    private static ScreenRect ScreenBounds(Rectangle r)=>new(r.X,r.Y,r.Width,r.Height);
    private static Rectangle PixelBounds(ScreenRect r)=>new(r.X,r.Y,r.Width,r.Height);

    // OCR geometry is mapped back to physical screen pixels, including negative monitor origins.
    private static IReadOnlyList<PositionedText> ReadPositioned(WindowsOcr engine,Bitmap original,ScreenRect screen)
    {
        double scale=Math.Min(1.0,(double)global::Windows.Media.Ocr.OcrEngine.MaxImageDimension/Math.Max(original.Width,original.Height));
        using var resized=scale<1?new Bitmap(original,Math.Max(1,(int)(original.Width*scale)),Math.Max(1,(int)(original.Height*scale))):null;
        var image=resized??original;
        var result=new List<PositionedText>();
        foreach(var line in engine.Read(image).Lines){
            if(line.Words.Count==0)continue;
            var text=Regex.Replace(line.Text.Trim(),@"\s+"," ");
            int left=Math.Max(0,(int)Math.Floor(line.Words.Min(w=>w.BoundingRect.X)*original.Width/image.Width)-2);
            int top=Math.Max(0,(int)Math.Floor(line.Words.Min(w=>w.BoundingRect.Y)*original.Height/image.Height)-2);
            int right=Math.Min(original.Width,(int)Math.Ceiling(line.Words.Max(w=>w.BoundingRect.X+w.BoundingRect.Width)*original.Width/image.Width)+2);
            int bottom=Math.Min(original.Height,(int)Math.Ceiling(line.Words.Max(w=>w.BoundingRect.Y+w.BoundingRect.Height)*original.Height/image.Height)+2);
            if(right-left<8||bottom-top<8)continue;
            result.Add(new(new ScreenRect(screen.X+left,screen.Y+top,right-left,bottom-top),text));
        }
        return TextPlacement.Select(result,screen);
    }

    // One capture worker and one network request at a time. No wall-clock expiry of confirmed text.
    private async Task RunAutomatic(CaptureSource source,Profile profile,AutomaticOcrStability stability,bool compare,CancellationToken token)
    {
        var engine=WindowsOcr.TryCreate(profile.Source)??throw new UiError(T("Nainstaluj jazyk Windows OCR pro automatický režim.","Install the Windows OCR language for automatic mode.","Nainštaluj jazyk Windows OCR pre automatický režim."));
        var initial=source.Bounds();
        if(!ScreenBounds(initial).ValidPositioned||!Forms.SystemInformation.VirtualScreen.Contains(initial))throw new UiError(T("Neplatný zdroj automatického snímání.","Invalid automatic capture source.","Neplatný zdroj automatického snímania."));
        using var gpu=new DesktopGpuCapture(initial);
        using var translator=new FallbackTranslator(profile.Cache&&profile.PersistentCache?diskCache:null);
        var tracker=new AutomaticPlacementTracker(stability,compare);
        var book=new AutomaticTranslationBook(profile.Cache);
        var pacing=new AutomaticRuntimePolicy(stability);
        var clock=Stopwatch.StartNew();
        var frameMemo=new ExactFrameMemo<ScreenRect,IReadOnlyList<PositionedText>>();
        var patches=new Dictionary<PositionedText,(ScreenRect Area,string Fingerprint,BackgroundPatch Patch)>(ReferenceEqualityComparer.Instance);
        long lastVersion=-1,frames=0,ocrReads=0,ocrMilliseconds=0,patchReads=0;
        string fingerprint="";
        Bitmap? retainedFrame=null;
        IReadOnlyList<PositionedText> priorStable=Array.Empty<PositionedText>();
        var visible=new Dictionary<PositionedText,(Overlay Window,string Value)>(ReferenceEqualityComparer.Instance);
        Task<string>? pending=null;
        PositionedText? requested=null;
        Rectangle previous=Rectangle.Empty;
        bool IsValid(Rectangle r)=>!r.IsEmpty&&source.Bounds()==r&&(source.Handle==0||Native.GetForegroundWindow()==source.Handle);
        void ClearVisible(){
            Dispatcher.Invoke(()=>{
                foreach(var entry in visible.Values){entry.Window.Close();overlays.Remove(entry.Window);}
                visible.Clear();
            });
        }
        void Reset(){
            ClearVisible();tracker=new(stability,compare);book.ClearLive();gpu.ResetFrame();previous=Rectangle.Empty;
            retainedFrame?.Dispose();retainedFrame=null;
            frameMemo.Clear();patches.Clear();lastVersion=-1;fingerprint="";priorStable=Array.Empty<PositionedText>();
        }
        Dispatcher.Invoke(()=>{
            CaptureState.Text="DXGI / D3D11";OcrState.Text="Windows OCR";TranslationState.Text=T("Spuštěno","Running","Spustené");
            Status.Text=T("Automatický režim běží.","Automatic mode running.","Automatický režim beží.");
            if(tray!=null)tray.Text="GameLingo · "+T("Automatický režim","Automatic mode","Automatický režim");
        });
        try{
            while(!token.IsCancellationRequested){
                long started=clock.ElapsedMilliseconds;
                var bounds=source.Bounds();
                if(bounds.IsEmpty)throw new UiError(T("Zdroj snímání není dostupný.","Capture source unavailable.","Zdroj snímania nie je dostupný."));
                if(!IsValid(bounds)||!Forms.SystemInformation.VirtualScreen.Contains(bounds)){
                    if(previous!=Rectangle.Empty)Reset();
                    await Task.Delay(250,token);continue;
                }
                if(bounds!=previous){Reset();previous=bounds;}
                var nextFrame=gpu.Read(bounds,retainedFrame==null?-1:lastVersion,out bool unchanged);
                if(!unchanged){
                    retainedFrame?.Dispose();retainedFrame=nextFrame;
                }
                var frame=retainedFrame;
                token.ThrowIfCancellationRequested();
                if(frame==null||!IsValid(bounds)){
                    Reset();await Task.Delay(250,token);continue;
                }
                var screen=ScreenBounds(bounds);frames++;
                if(lastVersion!=gpu.FrameVersion){fingerprint=Capture.Fingerprint(frame);lastVersion=gpu.FrameVersion;}
                if(!frameMemo.TryGet(screen,fingerprint,out var detected)){
                    long ocrStart=clock.ElapsedMilliseconds;
                    diagnosticOcrCalls++;
                    detected=ReadPositioned(engine,frame,screen);ocrReads++;ocrMilliseconds+=clock.ElapsedMilliseconds-ocrStart;
                    frameMemo.Put(screen,fingerprint,detected);
                }
                token.ThrowIfCancellationRequested();
                if(!IsValid(bounds)){Reset();continue;}
                diagnosticObservations++;
                // Fail closed if translated overlay text ever re-enters the OCR stream.
                if(detected.Any(line=>visible.Any(v=>v.Key.Bounds.Overlaps(line.Bounds)&&
                    string.Equals(line.Text,Regex.Replace(v.Value.Value.Trim(),@"\s+"," "),StringComparison.OrdinalIgnoreCase)&&
                    !string.Equals(line.Text,v.Key.Text,StringComparison.OrdinalIgnoreCase))))
                    throw new UiError(T("OCR zachytil vlastní překlad. Automatický režim zastaven.","OCR detected its own translation. Automatic mode stopped.","OCR zachytil vlastný preklad. Automatický režim zastavený."));
                var stable=tracker.Observe(detected,clock.ElapsedMilliseconds);
                var observed=tracker.Observed;
                book.Update(stable,observed);
                bool changed=!priorStable.SequenceEqual(stable,ReferenceEqualityComparer.Instance);
                priorStable=stable;
                if(pending is {IsCompleted:true}){
                    try{
                        var translated=await pending;
                        if(requested!=null)changed=book.Complete(requested,profile.ApplyGlossary(requested.Text,translated))||changed;
                    }catch(OperationCanceledException) when(token.IsCancellationRequested){throw;}
                    catch(Exception){diagnosticTranslationErrors++;/* Provider retry policy controls cooldown; never display an invalid result. */}
                    finally{pending=null;requested=null;}
                }
                if(pending==null&&(requested=book.Next())!=null){
                    if(translator.TryCached(requested.Text,profile.Source,profile.Target,out var cached)){
                        changed=book.Complete(requested,profile.ApplyGlossary(requested.Text,cached))||changed;requested=null;
                    }else if(translator.CanRequest)
                        pending=translator.TranslateAsync(requested.Text,profile.Source,profile.Target,token);
                    else requested=null;
                }
                var wanted=new HashSet<PositionedText>(stable.Where(x=>book.TryGet(x,out var value)&&value!=x.Text),ReferenceEqualityComparer.Instance);
                foreach(var key in patches.Keys.Where(k=>!wanted.Contains(k)).ToArray())patches.Remove(key);
                var updates=new Dictionary<PositionedText,(ScreenRect Bounds,BackgroundPatch Patch,string Value)>(ReferenceEqualityComparer.Instance);
                foreach(var key in observed){
                    if(!wanted.Contains(key)||!book.TryGet(key,out var value))continue;
                    var area=BackgroundReconstruction.Expand(key.Bounds,screen,stable.Where(x=>!ReferenceEquals(x,key)).Select(x=>x.Bounds));
                    if(!patches.TryGetValue(key,out var cachedPatch)||cachedPatch.Area!=area||cachedPatch.Fingerprint!=fingerprint){
                        var patch=BackgroundReconstruction.Build(area,key.Bounds,screen,(x,y)=>frame.GetPixel(x-screen.X,y-screen.Y).ToArgb(),true);
                        cachedPatch=(area,fingerprint,patch);patches[key]=cachedPatch;patchReads++;
                    }
                    updates[key]=(area,cachedPatch.Patch,value);
                }
                Dispatcher.Invoke(()=>{
                    if(token.IsCancellationRequested||closing)return;
                    if(!IsValid(bounds)){foreach(var entry in visible.Values)entry.Window.Render("",Rectangle.Empty);return;}
                    foreach(var key in visible.Keys.Where(k=>!wanted.Contains(k)).ToArray()){
                        var old=visible[key].Window;old.Close();overlays.Remove(old);visible.Remove(key);
                    }
                    foreach(var entry in updates){
                        if(!visible.TryGetValue(entry.Key,out var existing)){
                            var window=new Overlay(profile,true,true){Width=1,Height=1};
                            overlays.Add(window);window.Show();
                            if(!window.ExcludedFromCapture){window.Close();overlays.Remove(window);throw new UiError(T("Windows nedokáže vyloučit automatický překryv ze snímání.","Windows cannot exclude automatic overlay from capture.","Windows nedokáže vylúčiť automatický prekryv zo snímania."));}
                            existing=(window,entry.Value.Value);visible[entry.Key]=existing;
                        }
                        existing.Window.RenderAutomatic(entry.Value.Value,PixelBounds(entry.Value.Bounds),entry.Value.Patch);
                    }
                });
                await Task.Delay(pacing.DelayMs(clock.ElapsedMilliseconds-started,changed),token);
            }
        }finally{
            retainedFrame?.Dispose();
            if(pending!=null){try{await pending;}catch(Exception){}}
            ClearVisible();
            // No captured text or pixels in diagnostics. Useful for comparison on a real gaming PC.
            Trace.WriteLine($"GameLingo automatic: frames={frames}; OCR={ocrReads}; OCR ms={ocrMilliseconds}; patches={patchReads}; elapsed ms={clock.ElapsedMilliseconds}");
        }
    }
}

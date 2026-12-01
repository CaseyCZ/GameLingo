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
        OcrModule.IsEnabled=true;FallbackOcr.IsEnabled=OcrModule.SelectedIndex==0;
        FixedDropout.IsEnabled=enabled;FixedBackground.IsEnabled=enabled;FixedPlacement.IsEnabled=enabled;
        GpuCapture.IsEnabled=!enabled;Automatic.IsEnabled=!enabled;History.IsEnabled=!enabled;
        RefreshAutomaticAppearance();
        SyncZoneControls();
        // Keep the stored automatic speed when temporarily using standard mode.
    }

    private void RefreshAutomaticAppearance()
    {
        bool manualColors=AutoTile.IsChecked!=true||FixedBackground.IsChecked!=true;
        ForegroundChoice.IsEnabled=manualColors;BackgroundChoice.IsEnabled=manualColors;
    }

    private void ReconstructionChanged(object sender,RoutedEventArgs e)
    {
        if(ready)RefreshAutomaticAppearance();
    }

    private void OcrModuleChanged(object sender,RoutedEventArgs e)
    {
        if(ready)FallbackOcr.IsEnabled=OcrModule.SelectedIndex==0;
    }

    private static ScreenRect ScreenBounds(Rectangle r)=>new(r.X,r.Y,r.Width,r.Height);
    private static Rectangle PixelBounds(ScreenRect r)=>new(r.X,r.Y,r.Width,r.Height);

    // One capture worker and one network request at a time. No wall-clock expiry of confirmed text.
    private async Task RunAutomatic(CaptureSource source,Profile profile,AutomaticOcrStability stability,bool compare,CancellationToken token)
    {
        using var engine=new Capture(profile.Source,Rectangle.Empty,false,profile.PreferTesseract,profile.AllowOcrFallback);
        var initial=source.Bounds();
        if(!ScreenBounds(initial).ValidPositioned||!Forms.SystemInformation.VirtualScreen.Contains(initial))throw new UiError(T("Neplatný zdroj automatického snímání.","Invalid automatic capture source.","Neplatný zdroj automatického snímania."));
        DesktopGpuCapture OpenGpu(){
            try{return new DesktopGpuCapture(initial);}
            catch(Exception ex){throw new CaptureStartupException("DXGI",ex);}
        }
        using var gpu=OpenGpu();
        using var translator=new FallbackTranslator(profile.Cache&&profile.PersistentCache?diskCache:null);
        var tracker=new AutomaticPlacementTracker(stability,compare,profile.ProtectDropout);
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
        bool cleanFallback=false;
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
            ClearVisible();tracker=new(stability,compare,profile.ProtectDropout);book.ClearLive();gpu.ResetFrame();previous=Rectangle.Empty;
            retainedFrame?.Dispose();retainedFrame=null;
            frameMemo.Clear();patches.Clear();lastVersion=-1;fingerprint="";priorStable=Array.Empty<PositionedText>();
        }
        Dispatcher.Invoke(()=>{
            CaptureState.Text="DXGI / D3D11";OcrState.Text=engine.Backend.Split('·')[1].Trim();TranslationState.Text=T("Spuštěno","Running","Spustené");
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
                // Once any HWND cannot be excluded, stay on the clean snapshot
                // path for this session; never reuse an old DXGI frame containing it.
                bool needsClean=Dispatcher.Invoke(()=>overlays.Any(o=>!o.ExcludedFromCapture));
                if(needsClean&&!cleanFallback){
                    cleanFallback=true;
                    retainedFrame?.Dispose();retainedFrame=null;frameMemo.Clear();
                    Dispatcher.Invoke(()=>CaptureState.Text="GDI · "+T("čistý snímek","clean capture","čistá snímka"));
                }
                bool unchanged=false;
                var nextFrame=cleanFallback?Dispatcher.Invoke(()=>Overlay.CaptureClean(overlays,bounds)):
                    gpu.Read(bounds,retainedFrame==null?-1:lastVersion,out unchanged);
                if(!unchanged){
                    retainedFrame?.Dispose();retainedFrame=nextFrame;
                }
                var frame=retainedFrame;
                token.ThrowIfCancellationRequested();
                if(frame==null||!IsValid(bounds)){
                    Reset();await Task.Delay(250,token);continue;
                }
                var screen=ScreenBounds(bounds);frames++;
                if(cleanFallback||lastVersion!=gpu.FrameVersion){fingerprint=Capture.Fingerprint(frame);lastVersion=gpu.FrameVersion;}
                if(!frameMemo.TryGet(screen,fingerprint,out var detected)){
                    long ocrStart=clock.ElapsedMilliseconds;
                    diagnosticOcrCalls++;
                    var priorBackend=engine.Backend;
                    detected=engine.ReadPositioned(frame,screen);ocrReads++;ocrMilliseconds+=clock.ElapsedMilliseconds-ocrStart;
                    if(priorBackend!=engine.Backend)Dispatcher.Invoke(()=>{OcrState.Text=engine.Backend.Split('·')[1].Trim();});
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
                var updates=new Dictionary<PositionedText,(ScreenRect Bounds,BackgroundPatch? Patch,string Value)>(ReferenceEqualityComparer.Instance);
                foreach(var key in observed){
                    if(!wanted.Contains(key)||!book.TryGet(key,out var value))continue;
                    var geometry=profile.StabilizePlacement?key:detected.FirstOrDefault(x=>TextPlacement.SameSource(key,x))??key;
                    if(!profile.ReconstructBackground){updates[key]=(geometry.Bounds,null,value);continue;}
                    var area=BackgroundReconstruction.Expand(geometry.Bounds,screen,stable.Where(x=>!ReferenceEquals(x,key)).Select(x=>x.Bounds));
                    if(!patches.TryGetValue(key,out var cachedPatch)||cachedPatch.Area!=area||cachedPatch.Fingerprint!=fingerprint){
                        var patch=BackgroundReconstruction.Build(area,geometry.Bounds,screen,(x,y)=>frame.GetPixel(x-screen.X,y-screen.Y).ToArgb(),true);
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
                            var window=Overlay.Create(profile,profile.ReconstructBackground,true);
                            overlays.Add(window);
                            if(!window.ExcludedFromCapture)Trace.WriteLine($"Overlay affinity unavailable ({window.ExclusionError}); clean capture next frame.");
                            existing=(window,entry.Value.Value);visible[entry.Key]=existing;
                        }
                        if(entry.Value.Patch is { } patch)existing.Window.RenderAutomatic(entry.Value.Value,PixelBounds(entry.Value.Bounds),patch);
                        else existing.Window.Render(entry.Value.Value,PixelBounds(entry.Value.Bounds));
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

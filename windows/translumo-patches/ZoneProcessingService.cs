// GameLingo multi-zone coordinator using the real upstream Translumo capture and Windows OCR.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using GameLingo.Core;
using Translumo.Configuration;
using Translumo.Infrastructure.Language;
using Translumo.OCR.WindowsOCR;
using Translumo.Processing;
using Translumo.Processing.Interfaces;
using Translumo.Services;
using Translumo.Translation.Configuration;
using Windows.Media.Ocr;
using Translumo.Translation;
using Microsoft.Extensions.Logging;

namespace Translumo.GameLingo;

public sealed class ZoneProcessingService : IProcessingService
{
    private readonly ZoneSettings settings;
    private readonly ScreenCaptureConfiguration captureConfig;
    private readonly ChatWindowConfiguration appearance;
    private readonly TranslationConfiguration languages;
    private readonly LanguageService languageService;
    private readonly IChatTextMediator mediator;
    private readonly ICapturerFactory factory;
    private readonly TranslatorFactory translatorFactory;
    private CancellationTokenSource session;
    private bool consent;
    private readonly ILogger<ZoneProcessingService> logger;
    private readonly List<ZoneOverlay> overlays=new();
    public bool IsStarted=>session!=null;
    public ZoneProcessingService(ZoneSettings settings,ScreenCaptureConfiguration captureConfig,ChatWindowConfiguration appearance,
        TranslationConfiguration languages,LanguageService languageService,IChatTextMediator mediator,ICapturerFactory factory,TranslatorFactory translatorFactory,ILogger<ZoneProcessingService> logger)
    {this.settings=settings;this.captureConfig=captureConfig;this.appearance=appearance;this.languages=languages;this.languageService=languageService;this.mediator=mediator;this.factory=factory;this.translatorFactory=translatorFactory;this.logger=logger;}
    private bool AllowOnline()
    {
        if(consent)return true;
        consent=MessageBox.Show(UiText.T("Only selected OCR text and language codes are sent to Google over HTTPS. Do not capture sensitive content. Continue?","Google obdrží přes HTTPS pouze rozpoznaný text a kódy jazyků. Nesnímejte citlivý obsah. Pokračovat?"),"GameLingo",MessageBoxButton.OKCancel)==MessageBoxResult.OK;
        return consent;
    }
    private (LanguageDescriptor Descriptor,string Source,string Target) LanguagesForSession(GameProfile profile=null)
    {
        var desc=languageService.GetLanguageDescriptor(profile==null?languages.TranslateFromLang:ZoneSettings.Language(profile.Source));
        var target=languageService.GetLanguageDescriptor(profile==null?languages.TranslateToLang:ZoneSettings.Language(profile.Target)).IsoCode;
        if(!Profile.Sources.Contains(desc.IsoCode)||!Profile.Targets.Contains(target))
            throw new InvalidOperationException(UiText.T("Select a supported source and target language.","Vyberte podporovaný jazyk hry a překladu."));
        var installed=OcrEngine.AvailableRecognizerLanguages.FirstOrDefault(l=>l.LanguageTag.Split('-')[0].Equals(desc.IsoCode,StringComparison.OrdinalIgnoreCase));
        if(installed==null)throw new InvalidOperationException(UiText.T("Install the Windows OCR language in Windows Settings: ","Nainstalujte jazyk OCR v nastavení Windows: ")+desc.Code);
        // Original WindowsOCREngine uses descriptor.Code; use the installed regional variant.
        var copy=new LanguageDescriptor{Language=desc.Language,Code=installed.LanguageTag,IsoCode=desc.IsoCode,UseSpaceRemover=desc.UseSpaceRemover};
        return(copy,desc.IsoCode,target);
    }
    public void StartProcessing()
    {
        if(!Application.Current.Dispatcher.CheckAccess()){Application.Current.Dispatcher.Invoke(StartProcessing);return;}
        if(session!=null)return;
        var config=settings.SessionOptions();
        if(!config.Valid||config.Mode==2&&config.Zones.Count==0)return;
        if(!AllowOnline())return;
        try{
            var lang=LanguagesForSession(settings.SessionProfile);
            appearance.ExcludeFromCaptue=true;
            foreach(var zone in config.Mode==1?Enumerable.Empty<ScreenZone>():config.Zones){
                var overlay=new ZoneOverlay(zone,appearance);overlays.Add(overlay);overlay.Show();
                if(!overlay.Excluded)throw new InvalidOperationException(UiText.T("Windows cannot exclude the overlay from capture. Translation not started.","Windows nedokáže vyloučit překryv ze snímání. Překlad nebyl spuštěn."));
            }
            var cts=new CancellationTokenSource();session=cts;
            mediator.ClearTexts();
            _=RunSession(config,lang,cts,false);
        }catch(Exception ex){CloseOverlays();mediator.SendText(ex.Message,false);}
    }
    public void ProcessOnce(RectangleF area)
    {
        if(!Application.Current.Dispatcher.CheckAccess()){Application.Current.Dispatcher.Invoke(()=>ProcessOnce(area));return;}
        if(session!=null||!AllowOnline())return;
        var rect=new ScreenRect((int)area.X,(int)area.Y,(int)area.Width,(int)area.Height);
        if(!rect.Valid)return;
        try{
            var lang=LanguagesForSession();var cts=new CancellationTokenSource();session=cts;
            _=RunSession(new TranslumoZoneOptions(new List<ScreenZone>{new(rect,rect,true)}),lang,cts,true);
        }catch(Exception ex){mediator.SendText(ex.Message,false);}
    }
    public void StopProcessing()
    {
        if(!Application.Current.Dispatcher.CheckAccess()){Application.Current.Dispatcher.Invoke(StopProcessing);return;}
        session?.Cancel();CloseOverlays();
    }
    // All WPF window changes run on the UI thread. Cleanup is idempotent.
    private void CloseOverlay(ZoneOverlay overlay)
    {
        if(!overlays.Remove(overlay))return;
        try{overlay.Close();}catch(Exception ex){logger.LogWarning(ex,"Overlay cleanup failed");}
    }
    private void CloseOverlays(){foreach(var overlay in overlays.ToArray())CloseOverlay(overlay);}
    private async Task RunSession(TranslumoZoneOptions config,(LanguageDescriptor Descriptor,string Source,string Target) lang,CancellationTokenSource cts,bool once)
    {
        try{
            var snapshot=new TranslationConfiguration{TranslateFromLang=languages.TranslateFromLang,TranslateToLang=languages.TranslateToLang,Translator=Translators.Google};
            if(config.Mode==1&&!once){
                var source=settings.SessionTarget;
                if(source==null)throw new InvalidOperationException(UiText.T("Select and save a capture source in OCR settings.","Vyberte a uložte zdroj snímání v nastavení OCR."));
                var runAppearance=settings.SessionProfile==null?appearance:ZoneSettings.Style(settings.SessionProfile.Style);
                await Task.Run(()=>RunAutomatic(source,lang.Descriptor,lang.Source,lang.Target,config,runAppearance,cts.Token));
            }
            else{
                var originalTranslator=translatorFactory.CreateTranslator(snapshot);
                await Task.Run(()=>Run(config,lang,cts.Token,once,originalTranslator));
            }
        }catch(OperationCanceledException) when(cts.IsCancellationRequested){}
        catch(Exception ex){logger.LogWarning(ex,"GameLingo translation session ended");if(!cts.IsCancellationRequested)mediator.SendText(ex.Message,false);}
        finally{if(ReferenceEquals(session,cts)){CloseOverlays();session=null;}cts.Dispose();}
    }
    private static string Normalize(string value)=>System.Text.RegularExpressions.Regex.Replace(value.Trim(),@"\s+"," ");
    private async Task Run(TranslumoZoneOptions config,(LanguageDescriptor Descriptor,string Source,string Target) lang,CancellationToken token,bool once,ITranslator translator)
    {
        await Task.Delay(200,token);
        using IScreenCapturer capture=config.Gpu?factory.CreateCapturer(false):new BitBltScreenCapture(captureConfig);
        if(capture==null)throw new InvalidOperationException(UiText.T("Capture unavailable.","Snímání obrazovky není dostupné."));
        if(!config.Gpu)capture.Initialize();
        var engine=new WindowsOCREngine(lang.Descriptor);
        DateTime retryAfter=DateTime.MinValue;
        var memo=new TranslationMemory(1000);
        var states=config.Zones.Select(_=>new ZoneState()).ToArray();
        var histories=config.Zones.Select(_=>new CaptionHistory()).ToArray();
        var shown=new string[states.Length];Array.Fill(shown,"");
        string Read(int i)=>Normalize(string.Join(" ",engine.GetTextLines(capture.CaptureScreen(ZoneSettings.ToRectangle(config.Zones[i].Input)))));
        void Render(int i,string value)
        {
            shown[i]=value;
            Application.Current.Dispatcher.Invoke(()=>{
                if(!token.IsCancellationRequested&&i<overlays.Count)overlays[i].Render(value);
            });
        }
        if(once){
            var text=Read(0);
            if(text.Length is >0 and <=500){
                var result=await translator.TranslateTextAsync(text).WaitAsync(token);
                token.ThrowIfCancellationRequested();mediator.SendText(result,true);
            }
            return;
        }
        Task<string> pending=null;int pendingZone=0;string pendingSource="";long pendingRevision=0,requested=0;
        int cursor=0;
        bool reportedFailure=false;
        try{
            while(!token.IsCancellationRequested){
                int i=cursor;cursor=(cursor+1)%states.Length;
                var raw=Read(i);token.ThrowIfCancellationRequested();
                var state=states[i];
                // Fail closed if capture appears to include the application's own translated text.
                if(config.Zones[i].ReplaceOriginal&&shown[i].Length>0&&raw!=state.Candidate&&
                    (raw==Normalize(shown[i])||shown[i].Split('\n').Any(l=>Normalize(l)==raw)))
                    throw new InvalidOperationException(UiText.T("Overlay was detected in OCR. Use a separate output region.","OCR zachytil vlastní překlad. Použijte samostatnou výstupní oblast."));
                state.Observe(raw,true);
                if(!state.IsCurrent(state.Candidate)){Render(i,"");state.InvalidateDisplay();}
                if(state.Candidate.Length>0&&state.CanTranslate(true)&&memo.TryGet(state.Candidate,out var cached)){
                    if(state.Accept(state.Candidate))Render(i,histories[i].Add(cached,config.History));
                }
                if(pending is {IsCompleted:true}){
                    try{
                        var result=await pending;token.ThrowIfCancellationRequested();
                        if(reportedFailure){mediator.ClearTexts();reportedFailure=false;}
                        var z=pendingZone;var current=states[z];
                        if(current.Matches(pendingSource,pendingRevision)&&Stopwatch.GetElapsedTime(requested)<=TimeSpan.FromSeconds(5)){
                            var check=Read(z);token.ThrowIfCancellationRequested();
                            current.Observe(check,true);
                            if(current.Matches(pendingSource,pendingRevision)&&current.CanTranslate(true)&&current.Accept(pendingSource)){
                                memo.Put(pendingSource,result);Render(z,histories[z].Add(result,config.History));
                            }else{Render(z,"");current.InvalidateDisplay();}
                        }
                    }catch(OperationCanceledException) when(token.IsCancellationRequested){throw;}
                    catch(Exception ex){
                        retryAfter=DateTime.UtcNow.AddSeconds(5);
                        if(!reportedFailure){
                            mediator.ClearTexts();
                            mediator.SendText(UiText.T("Translation temporarily unavailable: ","Překlad dočasně nedostupný: ")+ex.Message,false);
                            reportedFailure=true;
                        }
                    }
                    finally{pending=null;}
                }
                if(pending==null&&DateTime.UtcNow>=retryAfter&&state.CanTranslate(true)){
                    pendingZone=i;pendingSource=state.Candidate;pendingRevision=state.Revision;requested=Stopwatch.GetTimestamp();
                    pending=translator.TranslateTextAsync(pendingSource);
                }
                await Task.Delay(states.Length==1?115:25,token);
            }
        }finally{if(pending!=null)try{await pending.WaitAsync(TimeSpan.FromSeconds(5));}catch(Exception){}}
    }

    // Automatic capture is separate from the original and manual modes.
    private async Task RunAutomatic(CaptureTarget source,LanguageDescriptor descriptor,string sourceLanguage,string targetLanguage,TranslumoZoneOptions config,ChatWindowConfiguration runAppearance,CancellationToken token)
    {
        GraphicsSourceCapture capture=null;
        ScreenRect screen=null;
        var health=new CaptureFrameHealth();
        bool captureWarning=false;
        IReadOnlyList<PositionedText> detected=null;
        PositionedWindowsOcr engine=null;
        var pacing=new AutomaticRuntimePolicy(config.Stability);
        long frames=0,ocrReads=0,captureFailures=0,overlayFailures=0,translationFailures=0,workMs=0;
        int delayMs=250;
        var overlayRetry=new Dictionary<PositionedText,long>(ReferenceEqualityComparer.Instance);
        using var translator=new GoogleTranslator();
        var translations=new AutomaticTranslationBook(config.UseTranslationCache);
        Task<string> pending=null;
        PositionedText requested=null;
        CancellationTokenSource requestCancellation=null;
        var visible=new Dictionary<PositionedText,ZoneOverlay>(ReferenceEqualityComparer.Instance);
        byte[] latestFrame=null;
        bool surfaceDirty=false;
        var tracker=new AutomaticPlacementTracker(config.Stability,config.CompareSimilarText);
        string lastFingerprint=null;
        bool newObservation=false;
        var clock=Stopwatch.StartNew();
        health.Start(0);
        void Publish(string phase)=>settings.PublishDiagnostics(new AutomaticDiagnostics(phase,frames,ocrReads,captureFailures,overlayFailures,translationFailures,visible.Count,delayMs,workMs,clock.ElapsedMilliseconds/1000,translator.RetrySeconds,translator.RateLimited));
        Publish("running");
        long nextOpen=0;
        bool fresh=false;
        void ClearVisible(){
            Application.Current.Dispatcher.Invoke(()=>{
                foreach(var entry in visible.Values)CloseOverlay(entry);
                visible.Clear();
            });
            tracker=new AutomaticPlacementTracker(config.Stability,config.CompareSimilarText);detected=null;lastFingerprint=null;
            translations.ClearLive();requestCancellation?.Cancel();latestFrame=null;overlayRetry.Clear();
        }
        void CloseCapture(){
            try{capture?.Dispose();}catch(Exception ex){logger.LogWarning(ex,"WGC disposal failed");}
            capture=null;fresh=false;
        }
        bool failure=false;
        try{
            while(!token.IsCancellationRequested){
                newObservation=false;surfaceDirty=false;
                var now=clock.ElapsedMilliseconds;
                var bounds=source.Bounds();
                if(bounds?.ValidPositioned!=true||!CaptureSources.Foreground(source)){
                    if(capture!=null||detected!=null){ClearVisible();CloseCapture();screen=null;}
                    Publish("paused");
                    await Task.Delay(350,token);continue;
                }
                if(screen!=bounds){ClearVisible();CloseCapture();screen=bounds;health.Start(now);nextOpen=now;}
                try{
                    if(capture==null){
                        if(now<nextOpen){Publish("recovering");await Task.Delay(150,token);continue;}
                        capture=new GraphicsSourceCapture(source);
                        health.Reopen(now);
                    }
                    using var deadline=CancellationTokenSource.CreateLinkedTokenSource(token);
                    deadline.CancelAfter(TimeSpan.FromSeconds(4));
                    var bytes=await capture.ReadAsync(screen,deadline.Token);
                    token.ThrowIfCancellationRequested();
                    if(source.Bounds()!=screen||!CaptureSources.Foreground(source)){ClearVisible();CloseCapture();screen=null;continue;}
                    if(bytes!=null){
                        frames++;
                        var fingerprint=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes));
                        if(detected==null||fingerprint!=lastFingerprint){
                            engine??=new PositionedWindowsOcr(descriptor);
                            detected=engine.Read(bytes,screen);ocrReads++;lastFingerprint=fingerprint;
                            latestFrame=config.Background==AutomaticBackground.Custom?null:bytes;
                            surfaceDirty=true;
                        }
                        newObservation=true;
                        health.Frame(clock.ElapsedMilliseconds);fresh=true;pacing.Recovered();
                        if(captureWarning){mediator.ClearTexts();captureWarning=false;}
                    }else{
                        if(!health.CanRetain(now)&&detected!=null)ClearVisible();
                        if(health.NeedsReconnect(now)){
                            CloseCapture();nextOpen=clock.ElapsedMilliseconds+500;
                            Publish("recovering");
                            await Task.Delay(150,token);continue;
                        }
                    }
                    // A newly opened session cannot confirm or translate from its predecessor's frame.
                    if(!fresh||detected==null){await Task.Delay(150,token);continue;}
                }catch(OperationCanceledException) when(token.IsCancellationRequested){throw;}
                catch(Exception ex){
                    logger.LogWarning(ex,"WGC/OCR interrupted; reconnecting selected source");
                    captureFailures++;
                    CloseCapture();ClearVisible();engine=null;
                    health.Start(clock.ElapsedMilliseconds);nextOpen=clock.ElapsedMilliseconds+pacing.FailureDelayMs();
                    Publish("recovering");
                    if(!captureWarning){
                        mediator.SendText(UiText.T("Capture interrupted; reconnecting.","Snímání přerušeno, obnovuji spojení."),false);
                        captureWarning=true;
                    }
                    await Task.Delay(250,token);continue;
                }
                token.ThrowIfCancellationRequested();
                // Avoid submitting a read-back of our own overlay.
                foreach(var line in detected)
                    foreach(var entry in visible)
                        if(line.Bounds.Overlaps(entry.Key.Bounds)&&line.Text!=entry.Key.Text&&translations.TryGet(entry.Key,out var own)&&string.Equals(Normalize(own),Normalize(line.Text),StringComparison.OrdinalIgnoreCase))
                            throw new InvalidOperationException(UiText.T("Overlay captured. Select the game window instead of the monitor.","OCR zachytil překryv. Vyberte herní okno místo monitoru."));
                // First apply the latest successful OCR observation, then evaluate provider results.
                var stable=newObservation?tracker.Observe(detected,clock.ElapsedMilliseconds):tracker.Current;
                translations.Update(stable,tracker.Observed);
                if(pending!=null&&!translations.IsLive(requested))requestCancellation?.Cancel();
                if(pending is {IsCompleted:true}){
                    try{
                        var value=await pending;token.ThrowIfCancellationRequested();
                        if(!requestCancellation.IsCancellationRequested)translations.Complete(requested,value);
                        if(failure){mediator.ClearTexts();failure=false;}
                    }catch(OperationCanceledException) when(token.IsCancellationRequested){throw;}
                    catch(OperationCanceledException) when(requestCancellation.IsCancellationRequested){}
                    catch(Exception ex){
                        translationFailures++;
                        logger.LogWarning(ex,"Automatic translation request failed; respecting provider cooldown");
                        if(!failure){
                            // Do not put provider failures into a capturable chat overlay.
                            // The dashboard and diagnostics display the live provider state.
                            failure=true;
                        }
                    }
                    finally{pending=null;requested=null;requestCancellation.Dispose();requestCancellation=null;}
                }
                var wanted=new HashSet<PositionedText>(stable.Where(x=>translations.TryGet(x,out var value)&&value!=x.Text),ReferenceEqualityComparer.Instance);
                var observed=new HashSet<PositionedText>(tracker.Observed,ReferenceEqualityComparer.Instance);
                var updates=new Dictionary<PositionedText,(ScreenRect Bounds,BackgroundPatch Patch)>(ReferenceEqualityComparer.Instance);
                // Generate small local surfaces on the capture worker, not on the WPF dispatcher.
                foreach(var key in overlayRetry.Keys.Where(k=>!wanted.Contains(k)).ToArray())overlayRetry.Remove(key);
                var needsSurface=wanted.Where(k=>observed.Contains(k)&&(!overlayRetry.TryGetValue(k,out var until)||now>=until)&&(!visible.ContainsKey(k)||surfaceDirty)).ToArray();
                if(needsSurface.Length>0){
                    using var stream=latestFrame==null?null:new System.IO.MemoryStream(latestFrame,false);
                    using var image=stream==null?null:new Bitmap(stream);
                    foreach(var key in needsSurface){
                        var boundsForOverlay=visible.TryGetValue(key,out var existing)?existing.PixelBounds:
                            config.Background==AutomaticBackground.Custom?key.Bounds:
                            BackgroundReconstruction.Expand(key.Bounds,screen,stable.Where(x=>!ReferenceEquals(x,key)).Select(x=>x.Bounds));
                        BackgroundPatch patch=null;
                        if(image!=null){
                            try{
                                patch=BackgroundReconstruction.Build(boundsForOverlay,key.Bounds,screen,
                                    (x,y)=>image.GetPixel(x-screen.X,y-screen.Y).ToArgb(),
                                    config.Background==AutomaticBackground.Natural);
                            }catch(Exception ex){
                                logger.LogDebug(ex,"Local background reconstruction unavailable; using sampled fallback");
                            }
                        }
                        updates[key]=(boundsForOverlay,patch);
                    }
                }
                bool monitorUnsafe=false;
                // Recheck after potentially expensive OCR/patch construction, before publishing on screen.
                if(source.Bounds()!=screen||!CaptureSources.Foreground(source)){ClearVisible();CloseCapture();screen=null;continue;}
                Application.Current.Dispatcher.Invoke(()=>{
                    if(token.IsCancellationRequested)return;
                    foreach(var key in visible.Keys.Where(k=>!wanted.Contains(k)).ToArray()){CloseOverlay(visible[key]);visible.Remove(key);}
                    foreach(var key in wanted){
                        if(overlayRetry.TryGetValue(key,out var until)&&now<until)continue;
                        ZoneOverlay overlay=null;
                        try{
                            if(visible.TryGetValue(key,out overlay)){
                                if(updates.TryGetValue(key,out var update)&&update.Patch!=null)overlay.UpdateBackground(update.Patch);
                                overlayRetry.Remove(key);continue;
                            }
                            if(!updates.TryGetValue(key,out var prepared)||!translations.TryGet(key,out var value))continue;
                            var zone=new ScreenZone(prepared.Bounds,prepared.Bounds,true);
                            int? fallback=config.Background==AutomaticBackground.Custom?null:key.BackgroundRgb;
                            overlay=new ZoneOverlay(zone,runAppearance,fallback,prepared.Patch,key.Bounds);
                            overlays.Add(overlay);overlay.Show();
                            // Never retry unsafe monitor capture with a visible overlay.
                            if(source.Monitor&&!overlay.Excluded){
                                monitorUnsafe=true;CloseOverlay(overlay);break;
                            }
                            overlay.Render(value);visible.Add(key,overlay);overlayRetry.Remove(key);
                        }catch(Exception ex){
                            if(overlay!=null)CloseOverlay(overlay);
                            visible.Remove(key);overlayFailures++;
                            overlayRetry[key]=clock.ElapsedMilliseconds+2000;
                            logger.LogWarning(ex,"One automatic overlay failed; retry after two seconds");
                        }
                    }
                });
                if(monitorUnsafe)throw new InvalidOperationException(UiText.T("Monitor exclusion failed. Select the game window.","Vyloučení překryvu monitoru selhalo. Vyberte herní okno."));
                if(pending==null&&translator.CanRequest){
                    requested=translations.Next();
                    if(requested!=null){
                        requestCancellation=CancellationTokenSource.CreateLinkedTokenSource(token);
                        pending=translator.TranslateAsync(requested.Text,sourceLanguage,targetLanguage,requestCancellation.Token);
                    }
                }
                workMs=clock.ElapsedMilliseconds-now;
                delayMs=pacing.DelayMs(workMs,surfaceDirty);
                Publish(translator.RateLimited?"provider-limited":failure?"provider-error":"running");
                await Task.Delay(delayMs,token);
            }
        }finally{
            CloseCapture();
            if(pending!=null){
                requestCancellation?.Cancel();
                try{await pending;}catch(Exception ex){logger.LogDebug(ex,"Pending translation ended during shutdown");}
            }
            requestCancellation?.Dispose();
            latestFrame=null;
            settings.PublishDiagnostics(new AutomaticDiagnostics("stopped",frames,ocrReads,captureFailures,overlayFailures,translationFailures,0,delayMs,workMs,clock.ElapsedMilliseconds/1000));
        }
    }
}

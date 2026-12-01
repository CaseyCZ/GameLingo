using System.Net;
using System.Text;
using GameLingo.Core;

static void Check(bool ok,string message){if(!ok)throw new Exception(message);}
Check(new Profile().Valid,"Default profile invalid");
Check(StopShortcut.Default.Valid&&StopShortcut.Default.NativeModifiers==0x4003&&StopShortcut.Default.Key==0x77,"Default stop shortcut regression");
Check(!new StopShortcut(0,0x41).Valid&&!new StopShortcut(8,0x77).Valid&&!new StopShortcut(3,0x09).Valid,"Invalid shortcut accepted");
var shortcutDir=Path.Combine(Path.GetTempPath(),"GameLingo-shortcut-"+Guid.NewGuid().ToString("N"));
try{
    var shortcutPath=Path.Combine(shortcutDir,"stop-shortcut.json");
    Check(StopShortcut.Load(shortcutPath)==StopShortcut.Default,"Missing shortcut default");
    var shortcut=new StopShortcut(6,0x4B);
    shortcut.Save(shortcutPath);
    Check(StopShortcut.Load(shortcutPath)==shortcut,"Shortcut persistence");
    File.WriteAllText(shortcutPath,"invalid");
    Check(StopShortcut.Load(shortcutPath)==StopShortcut.Default,"Corrupt shortcut fallback");
}finally{if(Directory.Exists(shortcutDir))Directory.Delete(shortcutDir,true);}
var ocrOptions=System.Text.Json.JsonSerializer.Deserialize<Profile>(System.Text.Json.JsonSerializer.Serialize(new Profile{PreferTesseract=true,AllowOcrFallback=false,ProtectDropout=false,ReconstructBackground=false,StabilizePlacement=false}))!;
Check(ocrOptions.PreferTesseract&&!ocrOptions.AllowOcrFallback&&!ocrOptions.ProtectDropout&&!ocrOptions.ReconstructBackground&&!ocrOptions.StabilizePlacement,"OCR options roundtrip");
var noDropout=new AutomaticPlacementTracker(protectDropout:false);
var sampleLine=new PositionedText(new ScreenRect(10,10,120,24),"Test game");
noDropout.Observe(new[]{sampleLine},0);
Check(noDropout.Observe(new[]{sampleLine},100).Count==1&&noDropout.Observe(Array.Empty<PositionedText>(),200).Count==0,"Disabled dropout retains missing caption");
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
Check(state.IsCurrent("new text"),"Persistent caption lost");
state.InvalidateDisplay();
Check(state.Observe("new text",true)&&state.Accept("new text"),"Expired caption cannot recover");
Check(state.Observe("",false)&&state.Accept(""),"Empty subtitle not cleared");
// Standard mode must retain accepted text through one uncertain observation.
var stableQuest=new ZoneState();
stableQuest.Observe("Collect 3 items",true);stableQuest.Observe("Collect 3 items",true);
Check(stableQuest.Accept("Collect 3 items"),"Quest initial accept");
stableQuest.Observe("",true);Check(!stableQuest.ShouldClearDisplay(true),"Single blank flickers");
stableQuest.Observe("Collect 3 items",true);Check(stableQuest.IsCurrent("Collect 3 items"),"Quest did not recover without retranslation");
stableQuest.Observe("Collect 4 items",true);Check(!stableQuest.ShouldClearDisplay(true),"Single changed OCR flickers");
stableQuest.Observe("Collect 4 items",true);Check(stableQuest.ShouldClearDisplay(true)&&stableQuest.CanTranslate(true),"Confirmed changed count not detected");
stableQuest.InvalidateDisplay();Check(stableQuest.Accept("Collect 4 items"),"Changed quest not accepted");
stableQuest.Observe("",true);stableQuest.Observe("",true);Check(stableQuest.ShouldClearDisplay(true),"Confirmed disappearance retained");
stableQuest.Observe("Other text",false);Check(stableQuest.ShouldClearDisplay(false),"Manual mode ignored immediate change");
var exactPositionMemo=new ExactFrameMemo<ScreenRect,IReadOnlyList<PositionedText>>();
var exactScreen=new ScreenRect(0,0,3840,2160);
var exactLines=new[]{new PositionedText(new ScreenRect(200,300,150,30),"Quest")};
Check(!exactPositionMemo.TryGet(exactScreen,"A",out _),"Empty positioned cache hit");
exactPositionMemo.Put(exactScreen,"A",exactLines);
Check(exactPositionMemo.TryGet(exactScreen,"A",out var cachedLines)&&ReferenceEquals(exactLines,cachedLines),"Identical frame not reused");
Check(!exactPositionMemo.TryGet(exactScreen,"B",out _),"Changed frame reused");
Check(!exactPositionMemo.TryGet(exactScreen with {X=20},"A",out _),"Moved frame reused");
exactPositionMemo.Clear();Check(!exactPositionMemo.TryGet(exactScreen,"A",out _),"Reset frame reused");
var interrupted=new ZoneState();
interrupted.Observe("Hello",false);interrupted.Accept("Hello");
interrupted.Observe("",true);interrupted.InvalidateDisplay();
Check(!interrupted.Observe("Hello",true),"Unstable caption accepted");
Check(interrupted.Observe("Hello",true)&&interrupted.Accept("Hello"),"Caption cannot reappear after blank frame");
var path=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString(),"profiles.json");
try{
    var store=new Profiles(path);
    Check(store.Load().Count==1,"Default profile not created");
    store.Save([profile]);
    Check(store.Load()[0].Glossary[0].Correct=="mise","Profile roundtrip failed");
    var originalProfileBytes=File.ReadAllText(path);
    try{store.Save([new Profile{Name="Fortnite"},new Profile{Name=" fortnite "}]);throw new Exception("Duplicate normalized name saved");}catch(InvalidDataException){}
    Check(File.ReadAllText(path)==originalProfileBytes,"Duplicate write changed original");
    File.WriteAllText(path,"[{\"Name\":\"Old\",\"Options\":{}}]");
    try{store.Save([new Profile()]);throw new Exception("Legacy pixel store overwritten");}catch(InvalidDataException){}
    Check(File.ReadAllText(path)=="[{\"Name\":\"Old\",\"Options\":{}}]","Legacy data not preserved");
    var oldPixel=new GameProfile("Old game",new TranslumoZoneOptions(
        [new ScreenZone(new ScreenRect(100,200,600,100),new ScreenRect(100,400,600,100),false)],Gpu:true,Mode:2),
        "en","cs",new GameOverlayStyle());
    var oldBytes=System.Text.Json.JsonSerializer.Serialize(new[]{oldPixel});
    File.WriteAllText(path,oldBytes);
    Check(store.CanMigrateLegacyPixels(),"Legacy pixel format not recognized");
    try{store.MigrateLegacyPixels(new ScreenRect(0,0,500,500),"cs",out _);throw new Exception("Out-of-bounds migration accepted");}catch(InvalidDataException){}
    Check(File.ReadAllText(path)==oldBytes,"Rejected migration changed old store");
    var converted=store.MigrateLegacyPixels(new ScreenRect(0,0,1000,1000),"cs",out var backup);
    Check(converted.Count==1&&converted[0].Zones[0].Input==new Region(.1,.2,.6,.1)&&
        !converted[0].PersistentCache&&File.ReadAllText(backup)==oldBytes&&store.Load().Single().Name=="Old game","Pixel migration or backup failed");
    File.WriteAllText(path,originalProfileBytes);
    Check(!System.Text.Json.JsonSerializer.Deserialize<Profile>("{}")!.PersistentCache,"Legacy profile opted into disk cache");
    store.Remember("Second");
    Check(store.LastIndex([new Profile{Name="First"},new Profile{Name="Second"}])==1,"Last selected profile not restored");
    Check(store.LastIndex([new Profile{Name="First"}])==0,"Missing selected profile did not fall back");
    // Old JSON lacks all new fields. Never silently enable whole-screen capture.
    File.WriteAllText(path,"[{\"Name\":\"Legacy\",\"Automatic\":false}]");
    var legacy=store.Load().Single();
    Check(!legacy.FullScreenAutomatic&&!legacy.Automatic&&legacy.Stability==AutomaticOcrStability.Balanced&&legacy.CompareSimilarText,"Legacy defaults changed");
    var automaticProfiles=Enum.GetValues<AutomaticOcrStability>().Select((speed,i)=>new Profile{Name="Game "+i,FullScreenAutomatic=true,Stability=speed,CompareSimilarText=i%2==0}).ToList();
    automaticProfiles.Add(new Profile{Name="Manual",FullScreenAutomatic=false,Stability=AutomaticOcrStability.Stable,CompareSimilarText=false});
    store.Save(automaticProfiles);
    var loadedProfiles=store.Load();
    Check(loadedProfiles.Count==automaticProfiles.Count&&loadedProfiles.Zip(automaticProfiles).All(pair=>pair.First.Name==pair.Second.Name&&pair.First.FullScreenAutomatic==pair.Second.FullScreenAutomatic&&pair.First.Stability==pair.Second.Stability&&pair.First.CompareSimilarText==pair.Second.CompareSimilarText),"Automatic profile roundtrip failed");
    var saved=File.ReadAllText(path);
    try{store.Save([new Profile{Stability=(AutomaticOcrStability)999}]);throw new Exception("Invalid stability saved");}catch(InvalidDataException){}
    Check(File.ReadAllText(path)==saved,"Invalid save damaged profiles");
    File.WriteAllText(path,"[{\"Stability\":999}]");
    try{store.Load();throw new Exception("Invalid stability loaded");}catch(InvalidDataException){}
    Check(File.ReadAllText(path)=="[{\"Stability\":999}]","Invalid original overwritten");
    File.WriteAllText(path,"{bad json");
    try{store.Load();throw new Exception("Corrupt profile accepted");}catch(InvalidDataException){}
    try{store.Save([new Profile()]);throw new Exception("Corrupt store replaced");}catch(InvalidDataException){}
    Check(File.ReadAllText(path)=="{bad json","Corrupt file overwritten");
}finally{Directory.Delete(Path.GetDirectoryName(path)!,true);}
Check(GoogleTranslator.Parse(Encoding.UTF8.GetBytes("[[[\"A\",\"x\"],[\"B\",\"y\"]]]"))=="AB","Segment assembly failed");
try{GoogleTranslator.Parse(Encoding.UTF8.GetBytes("[[[123]]]"));throw new Exception("Invalid response accepted");}catch(InvalidDataException){}
using(var translator=new GoogleTranslator(new Stub())){
    Check(await translator.TranslateAsync("Use 15 ↑","en","cs",CancellationToken.None)=="Použij 15 ↑","Protected tokens not restored");
}
using(var failing=new GoogleTranslator(new RateLimitedStub())){
    Check(failing.CanRequest,"New translator cooling down");
    try{await failing.TranslateAsync("Hello","en","cs",CancellationToken.None);throw new Exception("429 accepted");}catch(HttpRequestException ex) when(ex.StatusCode==(HttpStatusCode)429){}
    Check(!failing.CanRequest,"Rate limit cooldown not exposed");
    try{await failing.TranslateAsync("Hello","en","cs",CancellationToken.None);throw new Exception("Cooldown bypassed");}catch(InvalidOperationException ex) when(ex.Message=="Translation service cooling down."){}
}
await FallbackAndCacheChecks.Run();
var retryClock=new RetryTestClock();
var retryPolicy=new TranslationRetryPolicy(retryClock);
Check(retryPolicy.TryBegin()&&!retryPolicy.TryBegin(),"Request pacing not enforced");
retryPolicy.Limited(null);
Check(retryPolicy.RateLimited&&retryPolicy.RemainingSeconds==60,"Initial provider backoff wrong");
retryClock.Advance(60);
Check(retryPolicy.TryBegin(),"Provider did not reopen");
retryPolicy.Limited(null);
Check(retryPolicy.RemainingSeconds==120,"Provider backoff did not grow");
retryClock.Advance(120);
Check(retryPolicy.TryBegin(),"Second provider retry unavailable");
retryPolicy.Limited(TimeSpan.FromHours(3));
Check(retryPolicy.RemainingSeconds==10800,"Retry-After shortened");
retryClock.Advance(10800);
Check(retryPolicy.TryBegin(),"Provider retry after explicit duration unavailable");
retryPolicy.Succeeded();
Check(!retryPolicy.RateLimited,"Provider state not reset");
retryPolicy.Limited(null);
Check(retryPolicy.RemainingSeconds==60,"Backoff not reset after success");
var hud=new TextLine(new(.01,.80,.12,.035),"HEALTH 100",95);
var dialogA=new TextLine(new(.28,.73,.44,.045),"We need to leave now.",90);
var dialogB=new TextLine(new(.31,.74,.38,.045),"Come with me.",91);
var extra=new TextLine(new(.30,.785,.40,.035),"Follow the road.",88);
var detected=SubtitleDetector.Suggest(new IReadOnlyList<TextLine>[] {[hud,dialogA,extra],[hud,dialogB]});
Check(detected is {Valid:true} && detected.X<.31 && detected.Y<.74 && detected.Y+detected.H>.80,"Centered multiline subtitle missed");
Check(SubtitleDetector.Suggest(new IReadOnlyList<TextLine>[] {[hud],[hud]})==null,"Edge HUD accepted");
Check(SubtitleDetector.Suggest(new IReadOnlyList<TextLine>[] {[dialogA],[]})==null,"Single sample accepted");
Check(SubtitleDetector.Suggest(new IReadOnlyList<TextLine>[] {[dialogA with{Confidence=20}],[dialogB with{Confidence=20}]})==null,"Low confidence accepted");
var installer=Encoding.UTF8.GetBytes("test only, not executable");
var hash=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(installer)).ToLowerInvariant();
string tag="v0.5.13-test-1234abcd-r123";
string url="https://github.com/CaseyCZ/GameLingo/releases/download/"+tag+"/"+WindowsUpdate.AssetName;
string json=System.Text.Json.JsonSerializer.Serialize(new[]{new{draft=false,tag_name=tag,assets=new[]{new{name=WindowsUpdate.AssetName,state="uploaded",digest="sha256:"+hash,browser_download_url=url,size=installer.Length}}}});
var update=WindowsUpdater.Select(json,new Version(0,5,12));
Check(update is {Valid:true},"Valid new release not selected");
Check(WindowsUpdater.Select(json,new Version(0,5,13))==null,"Same version selected");
Check(WindowsUpdater.Select(json,new Version(0,5,14))==null,"Downgrade selected");
var nativeJson=json.Replace(WindowsUpdate.AssetName,WindowsUpdate.NativeAssetName).Replace("\"draft\":false","\"draft\":false,\"prerelease\":true");
var nativeUpdate=WindowsUpdater.SelectNative(nativeJson,new Version(0,5,12));
Check(nativeUpdate is {Valid:true,NativeZip:true},"Native ZIP not selected");
Check(WindowsUpdater.SelectNative(json,new Version(0,5,12))==null,"Legacy installer selected by native updater");
Check(WindowsUpdater.SelectNative(nativeJson,new Version(0,5,13))==null,"Same native version selected");
Check(WindowsUpdater.SelectNative(nativeJson.Replace("CaseyCZ/GameLingo","attacker/GameLingo"),new Version(0,5,12))==null,"Wrong native repository accepted");
Check(WindowsUpdater.SelectNative(nativeJson.Replace("\"prerelease\":true","\"prerelease\":false"),new Version(0,5,12))==null,"Unexpected release channel accepted");
var installedJson=json.Replace("\"draft\":false","\"draft\":false,\"prerelease\":true");
Check(WindowsUpdater.SelectInstalled(installedJson,new Version(0,5,12)) is {Valid:true,NativeZip:false},"Installer update not selected");
Check(WindowsUpdater.SelectInstalled(nativeJson,new Version(0,5,12))==null,"Portable ZIP offered to installed app");
Check(WindowsUpdater.SelectInstalled(installedJson,new Version(0,5,13))==null,"Same installed version selected");
Check(WindowsUpdater.SelectInstalled(installedJson,new Version(0,5,14))==null,"Installed downgrade offered");
Check(WindowsUpdater.SelectInstalled(json,new Version(0,5,12))==null,"Missing prerelease flag accepted");
Check(WindowsUpdater.SelectInstalled(installedJson.Replace("CaseyCZ/GameLingo","attacker/GameLingo"),new Version(0,5,12))==null,"Wrong installer repository accepted");
await NativeUpdateStageChecks.Run();
Check(WindowsUpdater.Select(json.Replace("CaseyCZ/GameLingo","attacker/GameLingo"),new Version(0,5,12))==null,"Wrong repository accepted");
Check(WindowsUpdater.Select(json.Replace("sha256:","md5:"),new Version(0,5,12))==null,"Invalid digest algorithm accepted");
Check(WindowsUpdater.Select(json.Replace("\"draft\":false","\"draft\":true"),new Version(0,5,12))==null,"Draft accepted");
Check(!WindowsUpdater.AllowedRedirect(new Uri("https://release-assets.githubusercontent.com.attacker.invalid/file")),"Untrusted redirect accepted");
Check(!WindowsUpdater.AllowedRedirect(new Uri("http://release-assets.githubusercontent.com/file")),"Insecure redirect accepted");
Check(WindowsUpdater.AllowedRedirect(new Uri("https://release-assets.githubusercontent.com/file?token=test")),"GitHub CDN rejected");
using(var input=new MemoryStream(installer)){
    await WindowsUpdater.VerifyAsync(input,installer.Length,hash,CancellationToken.None);
    try{await WindowsUpdater.VerifyAsync(input,installer.Length,new string('0',64),CancellationToken.None);throw new Exception("Tampered installer accepted");}catch(InvalidDataException){}
    try{await WindowsUpdater.VerifyAsync(input,installer.Length+1,hash,CancellationToken.None);throw new Exception("Invalid installer size accepted");}catch(InvalidDataException){}
}
var frameMemo=new FrameMemo<int>(2);
frameMemo.Put(1,"abc","Hello");
Check(frameMemo.TryGet(1,"abc",out var recognized)&&recognized=="Hello","Identical frame OCR not reused");
Check(!frameMemo.TryGet(1,"abd",out _),"Changed frame reused stale OCR");
frameMemo.Put(2,"abc","");Check(frameMemo.TryGet(2,"abc",out var blank)&&blank=="","Blank frame not cached");
frameMemo.Put(3,"abc","Next");Check(!frameMemo.TryGet(1,"abc",out _),"Frame memo not bounded");
frameMemo.Clear();Check(!frameMemo.TryGet(3,"abc",out _),"Frame memo reset failed");
Check(!OcrQuality.NeedsSecondPass(new("Good caption",.90f)),"Strong OCR triggered redundant pass");
Check(OcrQuality.NeedsSecondPass(new("Weak",.50f)),"Weak OCR missed second pass");
Check(OcrQuality.Choose(new("Original",.65f),new("Incorrect",.69f))=="Original","Marginal confidence replaced original");
Check(OcrQuality.Choose(new("",.10f),new("Recovered caption",.80f))=="Recovered caption","Contrast fallback not selected");
Check(OcrQuality.Choose(new("I",.60f),new("X",.95f))=="I","One-character fallback replaced original");
Check(OcrQuality.Choose(new("",.10f),new("Fake",float.NaN))=="","NaN confidence accepted");
var histogram=new int[256];histogram[80]=500;histogram[160]=500;
var lut=OcrQuality.ContrastLut(histogram);
Check(lut!=null&&lut[80]==0&&lut[160]==255&&lut[120]>=126&&lut[120]<=128,"Contrast stretch failed");
Array.Clear(histogram);histogram[100]=1000;
Check(OcrQuality.ContrastLut(histogram)==null,"Flat frame amplified");
var revisionState=new ZoneState();
revisionState.Observe("A",true);
Check(!revisionState.CanTranslate(true),"Unstable candidate allowed");
revisionState.Observe("A",true);
Check(revisionState.CanTranslate(true),"Stable candidate blocked");
long revision=revisionState.Revision;
revisionState.Observe("B",true);
revisionState.Observe("A",true);
Check(!revisionState.Matches("A",revision),"Old request accepted after A-B-A change");
Check(!revisionState.CanTranslate(true),"Changed caption bypassed stabilization");
revisionState.Observe("A",true);
Check(revisionState.CanTranslate(true)&&revisionState.Matches("A",revisionState.Revision),"New revision not accepted");
var replacement=new Zone(new(.1,.7,.8,.1),new(.1,.85,.8,.1),true);
Check(replacement.EffectiveOutput==replacement.Input,"Replacement not mapped to original");
Check(RegionLayout.Compatible([replacement],true),"GPU replacement rejected");
Check(!RegionLayout.Compatible([replacement],false),"GDI replacement permitted");
Check(!RegionLayout.Compatible([replacement,replacement],true),"Overlapping replacement zones accepted");
Check(!RegionLayout.Compatible([new Zone(replacement.Input,replacement.Input)],true),"Unintentional feedback overlap accepted");
Check(RegionLayout.Compatible([replacement,new Zone(new(.1,.1,.8,.1),new(.1,.3,.8,.1))],true),"Separate compatible zones rejected");
Check(!System.Text.Json.JsonSerializer.Deserialize<Profile>("{}")!.History,"History enabled by default");
Check(!System.Text.Json.JsonSerializer.Deserialize<Profile>("{}")!.Zones[0].ReplaceOriginal,"Old profile changed to replacement");
var history=new CaptionHistory();
Check(history.Add("One",false)=="One"&&history.Add("Two",false)=="Two","Single caption accumulated history");
history.Add("One",true);history.Add("Two",true);history.Add("Two",true);history.Add("Three",true);
Check(history.Add("Four",true)==string.Join(Environment.NewLine,new[]{"Two","Three","Four"}),"History not bounded or deduplicated");
Check(history.Add("",true)=="","Blank did not hide history");
history.Clear();Check(history.Add("New",true)=="New","History not cleared on reset");
var screen=new ScreenRect(100,100,800,100);
var separate=new ScreenRect(100,250,800,100);
var originalZone=new ScreenZone(screen,screen,true);
Check(new TranslumoZoneOptions([originalZone]).Valid,"GDI original replacement layout rejected");
Check(!new TranslumoZoneOptions([originalZone,originalZone]).Valid,"Overlapping pixel zones accepted");
Check(new TranslumoZoneOptions([new ScreenZone(screen,separate,false)]).Valid,"Separate pixel zone rejected");
Check(!new TranslumoZoneOptions([new ScreenZone(screen,screen,false)]).Valid,"Unintentional output overlap accepted");
Check(!new ScreenRect(int.MaxValue,100,800,100).Valid,"Invalid pixel position accepted");
Check(!new TranslumoZoneOptions([]).Gpu&&!new TranslumoZoneOptions([]).History,"Unsafe defaults");
Check(!new TranslumoZoneOptions(Enumerable.Repeat(originalZone,11).ToList()).Valid,"Zone limit exceeded");
Check(new TranslumoZoneOptions([]).Mode==0&&new TranslumoZoneOptions([]).OriginalHistory,"Upstream mode must be default");
Check(System.Text.Json.JsonSerializer.Deserialize<TranslumoZoneOptions>("{\"Zones\":[]}")!.Mode==0,"Legacy options must retain original mode");
var placements=TextPlacement.Select([new(new(10,10,100,30),"Quest"),new(new(10,10,100,30),"Duplicate"),new(new(200,200,100,30),"Dialog"),new(new(900,900,100,30),"Outside")],new(0,0,800,600));
Check(placements.Count==2,"Independent non-overlapping OCR positions not retained");
var placementTracker=new AutomaticPlacementTracker();
var original=new PositionedText(new ScreenRect(100,200,240,30),"I'll find him.",0x202020);
var jitter=original with {Bounds=new ScreenRect(108,201,237,31),BackgroundRgb=0x303030};
Check(placementTracker.Observe([original],0).Count==0,"Automatic text appeared before confirmation");
Check(placementTracker.Observe([jitter],250).Single()==original,"OCR jitter changed accepted geometry");
Check(placementTracker.Observe([],500).Single()==original,"One missed read hid accepted text");
Check(placementTracker.Observe([jitter],1000).Single()==original,"Recovered caption lost identity");
Check(placementTracker.Observe([original],1800000).Single()==original,"Visible text expired");
Check(placementTracker.Observe([],1800250).Single()==original,"Single missing read hid text");
Check(placementTracker.Observe([],1800750).Single()==original,"Two misses hid text");
Check(placementTracker.Observe([],1801100).Count==0,"Confirmed disappearance not cleared");
Check(placementTracker.Observe([original],1801350).Count==0,"Reappearance not confirmed");
Check(placementTracker.Observe([original],1801600).Single()==original,"Reappearance not restored");
var changed=original with {Text="I'll leave now."};
Check(placementTracker.Observe([changed],1801850).Single()==original,"One changed read replaced original");
Check(placementTracker.Observe([changed],1802100).Single()==changed,"Confirmed change not applied");
var leftDisplay=new ScreenRect(-3840,0,3840,2160);
Check(leftDisplay.ValidPositioned&&!leftDisplay.Valid,"Negative monitor coordinates invalid");
Check(TextPlacement.Select([new(new(-3700,100,200,30),"Original")],leftDisplay).Count==1,"Left monitor OCR discarded");
var health=new CaptureFrameHealth();health.Start(0);
Check(!health.NeedsReconnect(4999)&&health.NeedsReconnect(5000),"Initial capture timeout");
Check(!health.CanRetain(5000),"Never retain unobserved source");
health.Frame(6000);
Check(!health.NeedsReconnect(10999)&&health.NeedsReconnect(11000),"Static source refresh timeout");
Check(health.CanRetain(12999)&&!health.CanRetain(13000),"Capture outage grace exceeded");
health.Reopen(11500);
Check(!health.NeedsReconnect(11501)&&!health.NeedsReconnect(16499)&&health.NeedsReconnect(16500),"Reopen must allow new frames before retrying");
Check(!health.CanRetain(13000),"Reopening must not extend stale-frame grace");
health.Start(14000);
Check(!health.CanRetain(14000),"Old source retained after reset");
var defaultOcr=System.Text.Json.JsonSerializer.Deserialize<TranslumoZoneOptions>("{\"Zones\":[]}")!;
Check(defaultOcr.Stability==AutomaticOcrStability.Balanced&&defaultOcr.CompareSimilarText,"Legacy OCR settings");
var longA=new PositionedText(new ScreenRect(100,200,320,30),"Collect the ancient artifact");
var longB=longA with{Text="Collect the ancient artifacx"};
Check(TextPlacement.SimilarText(longA.Text,longB.Text),"Similar OCR read not detected");
Check(!TextPlacement.SimilarText("Collect 10 ancient artifacts","Collect 11 ancient artifacts"),"Numeric change classified as noise");
Check(!TextPlacement.SimilarText("You must collect the item","You must not collect the item"),"Negation classified as noise");
var balanced=new AutomaticPlacementTracker();
Check(balanced.Observe([longA],0).Count==0&&balanced.Current.Count==0,"Premature confirmation");
Check(balanced.Observe([longA],250).Single()==longA,"Original not confirmed");
Check(balanced.Observe([longB],500).Single()==longA,"One similar read displaced original");
Check(balanced.Observe([longB],750).Single()==longA,"Two similar reads displaced original");
Check(balanced.Observe([longB],1000).Single()==longB,"Genuine change not accepted");
var strict=new AutomaticPlacementTracker(AutomaticOcrStability.Stable);
strict.Observe([longA],0);strict.Observe([longA],250);
Check(strict.Current.Count==0,"Stable accepted two reads");
Check(strict.Observe([longA],500).Single()==longA,"Stable confirmation missing");
strict.Observe([longB],750);strict.Observe([longB],1000);strict.Observe([longB],1250);
Check(strict.Current.Single()==longA,"Stable mode accepted similar change too soon");
Check(strict.Observe([longB],1500).Single()==longB,"Stable change never accepted");
// Translation completion must be accepted only for the currently observed identity.
var book=new AutomaticTranslationBook(true);
var originalTrack=new PositionedText(new ScreenRect(100,200,240,30),"Find him.");
var otherTrack=new PositionedText(new ScreenRect(400,200,240,30),"Find him.");
var replacementTrack=originalTrack with {Text="Leave now."};
book.Update([originalTrack,otherTrack],[originalTrack,otherTrack]);
Check(ReferenceEquals(book.Next(),originalTrack),"Translation request was not tied to a track");
Check(book.Complete(originalTrack,"Najdi ho.")&&book.TryGet(otherTrack,out var sharedText)&&sharedText=="Najdi ho.","Duplicate visible translation not reused");
Check(book.Next()==null,"Already translated blocks requested again");
book.Update([originalTrack],[]);
Check(!book.Complete(originalTrack,"Stary vysledek")&&book.TryGet(originalTrack,out var retained)&&retained=="Najdi ho.","Missing block accepted late response");
book.Update([replacementTrack],[replacementTrack]);
Check(!book.Complete(originalTrack,"Stary vysledek")&&!book.TryGet(replacementTrack,out _),"Old response crossed source change");
Check(ReferenceEquals(book.Next(),replacementTrack),"New source not scheduled");
Check(book.Complete(replacementTrack,"Odejdi."),"New source translation rejected");
book.ClearLive();
var reappeared=originalTrack with {};
book.Update([reappeared],[reappeared]);
Check(book.TryGet(reappeared,out var reused)&&reused=="Najdi ho.","Exact historical cache not reused");
Check(!book.Complete(originalTrack,"Stale"),"Value-equal recreated track accepted stale result");
var noCache=new AutomaticTranslationBook(false);
noCache.Update([originalTrack],[originalTrack]);
Check(noCache.Complete(originalTrack,"Najdi ho."),"Cache-off active translation rejected");
noCache.Update([],[]);noCache.Update([reappeared],[reappeared]);
Check(!noCache.TryGet(reappeared,out _)&&ReferenceEquals(noCache.Next(),reappeared),"Cache-off historical reuse");
Check(!noCache.Complete(reappeared," ")&&!noCache.Complete(reappeared,new string('x',2001)),"Invalid translated text accepted");
var fair=new AutomaticTranslationBook(false);
fair.Update([originalTrack,replacementTrack],[originalTrack,replacementTrack]);
Check(ReferenceEquals(fair.Next(),originalTrack)&&ReferenceEquals(fair.Next(),replacementTrack),"Failed block can starve later blocks");
var backgroundScreen=new ScreenRect(-100,0,100,80);
var backgroundText=new ScreenRect(-80,20,40,20);
var expanded=BackgroundReconstruction.Expand(backgroundText,backgroundScreen,[]);
Check(expanded==new ScreenRect(-85,15,50,30),"Background margin wrong for negative screen");
Check(BackgroundReconstruction.Expand(backgroundText,backgroundScreen,[new ScreenRect(-86,20,4,10)])==backgroundText,"Background margin overlaps another block");
int SampleBackground(int x,int y)=>x>=backgroundText.X&&x<backgroundText.X+backgroundText.Width&&y>=backgroundText.Y&&y<backgroundText.Y+backgroundText.Height?0xFFFFFF:0x304860;
var surface=BackgroundReconstruction.Build(expanded,backgroundText,backgroundScreen,SampleBackground,true);
Check(surface.BackgroundRgb==0x304860&&surface.InkRgb==0xFFFFFF,"Original palette not sampled");
int center=((surface.Height/2)*surface.Width+surface.Width/2)*4;
Check(surface.Bgra[center]==0x60&&surface.Bgra[center+1]==0x48&&surface.Bgra[center+2]==0x30&&surface.Bgra[center+3]==255,"Original glyph not replaced opaquely");
Check(surface.Bgra[3]<255,"Outer margin not feathered");
var solid=BackgroundReconstruction.Build(expanded,backgroundText,backgroundScreen,SampleBackground,false);
Check(solid.Bgra.Length==0&&solid.BackgroundRgb==0x304860,"Solid mode wrong");
var large=BackgroundReconstruction.Build(new ScreenRect(0,0,1920,200),new ScreenRect(5,5,1910,190),new ScreenRect(0,0,1920,1080),(x,y)=>0x222222,true);
Check(large.Width<=256&&large.Height<=64&&large.Bgra.Length<=256*64*4,"Background memory cap exceeded");
var edge=new ScreenRect(0,0,100,20);
Check(BackgroundReconstruction.Build(edge,edge,new ScreenRect(0,0,100,80),(x,y)=>0xEEEEEE,true).BackgroundRgb==0xEEEEEE,"Screen edge reconstruction failed");
Check(System.Text.Json.JsonSerializer.Deserialize<TranslumoZoneOptions>("{\"Zones\":[]}")!.Background==AutomaticBackground.Natural,"Default appearance not natural");
var runtimePolicy=new AutomaticRuntimePolicy(AutomaticOcrStability.Balanced);
Check(runtimePolicy.DelayMs(10,true)==250,"Normal automatic pace changed");
int idleDelay=0;
for(int j=0;j<30;j++)idleDelay=runtimePolicy.DelayMs(10,false);
Check(idleDelay==600,"Idle pacing not bounded");
Check(runtimePolicy.DelayMs(10,true)==250,"Changed frame did not restore speed");
Check(runtimePolicy.DelayMs(1800,true)==900,"Expensive OCR not throttled");
Check(runtimePolicy.DelayMs(long.MaxValue,false)<=1000,"Delay overflow");
Check(runtimePolicy.FailureDelayMs()==1000&&runtimePolicy.FailureDelayMs()==2000&&runtimePolicy.FailureDelayMs()==4000&&runtimePolicy.FailureDelayMs()==8000&&runtimePolicy.FailureDelayMs()==8000,"Recovery backoff not bounded");
runtimePolicy.Recovered();
Check(runtimePolicy.FailureDelayMs()==1000,"Successful recovery did not reset backoff");
Check(new AutomaticRuntimePolicy(AutomaticOcrStability.Fast).DelayMs(0,true)==180,"Fast pace wrong");
Check(new AutomaticRuntimePolicy(AutomaticOcrStability.Stable).DelayMs(0,true)==330,"Stable pace wrong");
Check(AutomaticDiagnostics.Empty.Phase=="idle"&&AutomaticDiagnostics.Empty.Frames==0,"Initial diagnostics wrong");
var profileFolder=Path.Combine(Path.GetTempPath(),"GameLingo-tests-"+Guid.NewGuid().ToString("N"));
try{
    var profileStore=new GameProfileStore(Path.Combine(profileFolder,"profiles.json"));
    var game=new GameProfile("Fortnite",new TranslumoZoneOptions([],Mode:1),"en","cs",new GameOverlayStyle(),@"C:\Games\Fortnite.exe",true);
    Check(game.Valid&&profileStore.Load().Count==0,"Initial profile store");
    profileStore.Save([game]);
    Check(profileStore.Load().Single().Name=="Fortnite","Profile roundtrip failed");
    Check(GameProfileStore.Match(profileStore.Load(),@"c:\games\fortnite.exe")?.Name=="Fortnite","Exact executable association failed");
    Check(GameProfileStore.Match(profileStore.Load(),@"D:\Other\Fortnite.exe")==null,"Executable basename matched unsafe path");
    Check(GameProfileStore.Match([game,game with{Name="Duplicate"}],game.Executable)==null,"Ambiguous association accepted");
    Check(!(game with {Options=new TranslumoZoneOptions([],Mode:2)}).Valid,"Manual profile without zones accepted");
    Check(!(game with {Style=new GameOverlayStyle(FontSize:1000)}).Valid,"Invalid style accepted");
    var profileExport=Path.Combine(profileFolder,"export.json");GameProfileStore.Export(profileExport,game);
    var imported=GameProfileStore.Import(profileExport);
    Check(imported.Valid&&!imported.AutoApply&&imported.Executable==null&&imported.Options.Mode==1,"Portable profile carried auto association");
    try{profileStore.Save([game,game with{Name="FORTNITE",AutoApply=false}]);throw new Exception("Duplicate profile accepted");}catch(InvalidDataException){}
    Check(profileStore.Load().Count==1,"Failed save damaged profile store");
    File.WriteAllText(Path.Combine(profileFolder,"profiles.json"),"not json");
    try{profileStore.Save([game]);throw new Exception("Corrupt profile overwritten");}catch(System.Text.Json.JsonException){}
    Check(File.ReadAllText(Path.Combine(profileFolder,"profiles.json"))=="not json","Corrupt original not preserved");
}finally{if(Directory.Exists(profileFolder))Directory.Delete(profileFolder,true);}
string WindowsRelease(long run,bool isTest=true,bool draft=false,bool pre=true,string version="0.5.13"){
    string windowsTag="windows-v"+version+(isTest?"-test-r":"-stable-r")+run;
    return System.Text.Json.JsonSerializer.Serialize(new[]{new{draft,prerelease=pre,tag_name=windowsTag,assets=new[]{new{name=WindowsUpdate.AssetName,state="uploaded",digest="sha256:"+hash,browser_download_url="https://github.com/CaseyCZ/GameLingo/releases/download/"+windowsTag+"/"+WindowsUpdate.AssetName,size=installer.Length}}}});
}
Check(WindowsUpdater.SelectWindows(WindowsRelease(101),new Version(0,5,13),100,true)?.RunId==101,"Same-version Windows build update rejected");
Check(WindowsUpdater.SelectWindows(WindowsRelease(100),new Version(0,5,13),100,true)==null,"Current build offered again");
Check(WindowsUpdater.SelectWindows(WindowsRelease(101),new Version(0,5,13),100,false)==null,"Test channel leaked into stable");
Check(WindowsUpdater.SelectWindows(WindowsRelease(101,false,false,false),new Version(0,5,13),100,false)?.IsTest==false,"Stable Windows build rejected");
Check(WindowsUpdater.SelectWindows(WindowsRelease(101,false),new Version(0,5,13),100,false)==null,"Mismatched prerelease metadata accepted");
Check(WindowsUpdater.SelectWindows(WindowsRelease(101,true,true),new Version(0,5,13),100,true)==null,"Windows draft accepted");
Check(WindowsUpdater.SelectWindows(json,new Version(0,5,12),0,true)==null,"Shared release leaked into Windows channel");
Check(WindowsUpdater.SelectWindows(WindowsRelease(101,version:"0.5.12"),new Version(0,5,13),100,true)==null,"Windows semantic downgrade accepted");
Check(WindowsUpdater.SelectWindows(WindowsRelease(99,version:"0.5.14"),new Version(0,5,13),100,true)==null,"Older Windows build offered");
// Deterministic long-session simulation: no sleeping, real capture, or FPS claim.
var sessionTracker=new AutomaticPlacementTracker();
var sessionBook=new AutomaticTranslationBook(true);
var oldRequests=new Queue<PositionedText>();
for(int tick=0;tick<14400;tick++){
    long time=tick*250L;
    var lines=Enumerable.Range(0,8).Select(i=>new PositionedText(new ScreenRect(20,20+i*40,240,24),
        "Quest "+(tick/8)+" block "+i)).ToArray();
    IReadOnlyList<PositionedText> current=sessionTracker.Observe(tick%47==0?[]:lines,time);
    sessionBook.Update(current,sessionTracker.Observed);
    Check(current.Count<=80,"Long session track bound exceeded");
    var request=sessionBook.Next();
    if(request!=null)oldRequests.Enqueue(request);
    if(oldRequests.Count>6){
        var delayed=oldRequests.Dequeue();
        bool observedNow=sessionTracker.Observed.Any(x=>ReferenceEquals(x,delayed));
        Check(sessionBook.Complete(delayed,"Translated "+delayed.Text)==observedNow,"Late result accepted outside live observation");
    }
}
sessionBook.ClearLive();
Check(sessionBook.Next()==null,"Session clear left pending work");
foreach(var old in oldRequests)Check(!sessionBook.Complete(old,"Late reply"),"Cleared session accepted reply");
Console.WriteLine("Windows core tests passed");

sealed class Stub:HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token)
    {
        if(request.RequestUri?.Host!="translate.googleapis.com"||request.RequestUri.Scheme!="https"||request.Method!=HttpMethod.Post||request.Content==null||request.RequestUri.Query.Contains("&q="))throw new Exception("Invalid POST endpoint");
        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent("[[[\"Použij GLZ0QZX GLZ1QZX\",\"original\"]]]")});
    }
}

sealed class RateLimitedStub:HttpMessageHandler
{
    private int requests;
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token)
    {
        if(++requests!=1)throw new Exception("Repeated HTTP during cooldown");
        var response=new HttpResponseMessage((HttpStatusCode)429);
        response.Headers.RetryAfter=new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromSeconds(60));
        return Task.FromResult(response);
    }
}

sealed class RetryTestClock:TimeProvider
{
    private DateTimeOffset now=DateTimeOffset.UnixEpoch;
    public override DateTimeOffset GetUtcNow()=>now;
    public void Advance(int seconds)=>now=now.AddSeconds(seconds);
}

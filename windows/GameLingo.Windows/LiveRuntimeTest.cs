// Test-only Windows VM harness. Never merge into Master or the release branch.
using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using GameLingo.Core;
using Region=GameLingo.Core.Region;

namespace GameLingo.Windows;
public partial class MainWindow
{
    private bool liveRuntimeTest;
    private static readonly object LiveTraceLock=new();
    private static bool liveTraceEnabled;
    internal static void LiveTrace(string message)
    {
        if(!liveTraceEnabled)return;
        lock(LiveTraceLock)File.AppendAllText("GameLingo-live-runtime.txt",DateTime.UtcNow.ToString("HH:mm:ss.fff")+" "+message+"\n");
    }
    internal static string FixtureKind(string? value)=>value==null?"null":value.Length==0?"empty":IsLiveFixtureText(value)?value:"other ("+value.Length+" chars)";
    private const string FixtureText="Find the treasure";
    private const string SecondFixtureText="Open the door";
    private static bool IsLiveFixtureText(string text)=>string.Equals(text.Trim(),FixtureText,StringComparison.OrdinalIgnoreCase)||string.Equals(text.Trim(),SecondFixtureText,StringComparison.OrdinalIgnoreCase);
    internal async Task<int> RunLiveRuntimeTest()
    {
        liveRuntimeTest=true;liveTraceEnabled=true;
        const string report="GameLingo-live-runtime.txt";
        File.WriteAllText(report,"Live Windows VM test: actual WPF window, real capture, OCR, existing translation providers, overlay and removal. Only two exact synthetic phrases may be sent.\n");
        void Record(string line){lock(LiveTraceLock)File.AppendAllText(report,line+"\n");}
        if(!hotkey){Record("BLOCKED: stop hotkey unavailable");return 2;}
        var label=new TextBlock{Text=FixtureText,FontSize=38,FontFamily=new FontFamily("Arial"),Foreground=Brushes.Black,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Top,Margin=new Thickness(10,36,10,0)};
        var fixture=new Window{Width=640,Height=300,WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,WindowStartupLocation=WindowStartupLocation.CenterScreen,Background=Brushes.White,Topmost=true,ShowInTaskbar=false,Content=label};
        int failures=0;
        try{
            fixture.Show();fixture.Activate();await Task.Delay(350);
            var handle=new WindowInteropHelper(fixture).Handle;
            var source=new CaptureSource("Synthetic test fixture",handle,"",(uint)Environment.ProcessId);
            if(source.Bounds().IsEmpty){Record("BLOCKED: synthetic desktop window has no bounds");return 2;}
            foreach(var scenario in new[]{
                (Name:"Standard GDI / Tesseract",Gpu:false,Auto:false,Replace:false,Tess:true),
                (Name:"Standard DXGI / separate output",Gpu:true,Auto:false,Replace:false,Tess:false),
                (Name:"Standard DXGI / replacement",Gpu:true,Auto:false,Replace:true,Tess:false),
                (Name:"Automatic DXGI / Windows OCR",Gpu:true,Auto:true,Replace:false,Tess:false),
                (Name:"Automatic DXGI / Tesseract",Gpu:true,Auto:true,Replace:false,Tess:true)
            }){
                string result="FAIL";Record("BEGIN "+scenario.Name);
                try{
                    label.Text=FixtureText;
                    ApplyProfileSettings(new Profile{Name="Synthetic test",Ui="en",Source="en",Target="cs",GpuCapture=scenario.Gpu,FullScreenAutomatic=scenario.Auto,
                        PreferTesseract=scenario.Tess,AllowOcrFallback=true,Cache=false,PersistentCache=false,History=false,
                        Zones=[new Zone(new Region(.04,.04,.92,.46),new Region(.04,.58,.92,.36),scenario.Replace)]});
                    Display.ItemsSource=new[]{source};Display.SelectedIndex=0;Consent.IsChecked=true;
                    fixture.Activate();await Task.Delay(250);
                    if(Native.GetForegroundWindow()!=handle){Record(scenario.Name+": BLOCKED – VM cannot activate test fixture");failures++;continue;}
                    StartClicked(StartButton,new RoutedEventArgs());fixture.Activate();
                    var watch=Stopwatch.StartNew();
                    string visible="";
                    while(session!=null&&watch.Elapsed<TimeSpan.FromSeconds(30)){
                        visible=overlays.Select(o=>o.LiveTestVisibleText).FirstOrDefault(t=>!string.IsNullOrWhiteSpace(t))??"";
                        if(!string.IsNullOrWhiteSpace(visible)&&!IsLiveFixtureText(visible))break;
                        await Task.Delay(100);
                    }
                    if(string.IsNullOrWhiteSpace(visible)||IsLiveFixtureText(visible)){
                        Record(scenario.Name+": FAIL – no translated overlay; OCR observations="+diagnosticObservations+"; OCR calls="+diagnosticOcrCalls+"; translation errors="+diagnosticTranslationErrors+"; status="+Status.Text);
                        failures++;continue;
                    }
                    if(!visible.Contains("poklad",StringComparison.OrdinalIgnoreCase)||scenario.Tess&&OcrState.Text!="Tesseract"){
                        Record(scenario.Name+": FAIL – unexpected initial translation or OCR engine");failures++;continue;
                    }
                    Record(scenario.Name+": visible translation = "+visible+"; OCR observations="+diagnosticObservations+"; backend="+OcrState.Text);
                    // Static quest must stay visible beyond the standard stale timeout.
                    bool stable=true;watch.Restart();
                    while(watch.Elapsed<TimeSpan.FromSeconds(30)){
                        if(session==null||!overlays.Any(o=>o.LiveTestVisibleText==visible)){stable=false;break;}
                        await Task.Delay(100);
                    }
                    if(!stable){Record(scenario.Name+": FAIL – static caption vanished or changed after "+watch.ElapsedMilliseconds+" ms; session="+(session!=null)+"; focus="+(Native.GetForegroundWindow()==handle)+"; status="+Status.Text+"; observations="+diagnosticObservations+"; OCR="+diagnosticOcrCalls);failures++;continue;}
                    Record(scenario.Name+": PASS – static caption retained for 30 seconds");
                    label.Text=SecondFixtureText;watch.Restart();
                    string next="";
                    while(session!=null&&watch.Elapsed<TimeSpan.FromSeconds(30)){
                        next=overlays.Select(o=>o.LiveTestVisibleText).FirstOrDefault(t=>t.Contains("dveř",StringComparison.OrdinalIgnoreCase)||t.Contains("dvíř",StringComparison.OrdinalIgnoreCase))??"";
                        if(next.Length>0)break;
                        await Task.Delay(100);
                    }
                    if(next.Length==0){Record(scenario.Name+": FAIL – changed caption not translated; status="+Status.Text);failures++;continue;}
                    Record(scenario.Name+": changed translation = "+next);
                    label.Text="";watch.Restart();
                    while(session!=null&&watch.Elapsed<TimeSpan.FromSeconds(10)&&overlays.Any(o=>!string.IsNullOrWhiteSpace(o.LiveTestVisibleText)))await Task.Delay(100);
                    if(session==null||overlays.Any(o=>!string.IsNullOrWhiteSpace(o.LiveTestVisibleText))){
                        Record(scenario.Name+": FAIL – source disappearance / running state");failures++;continue;
                    }
                    // Reappear and alternate source text twice, requiring a fresh correct overlay each time.
                    bool cyclesOk=true;
                    for(int cycle=0;cycle<2&&cyclesOk;cycle++){
                        foreach(var expected in new[]{(Source:FixtureText,Needle:"poklad"),(Source:SecondFixtureText,Needle:"dveř")}){
                            label.Text=expected.Source;watch.Restart();
                            while(session!=null&&watch.Elapsed<TimeSpan.FromSeconds(30)&&
                                  !overlays.Any(o=>o.LiveTestVisibleText.Contains(expected.Needle,StringComparison.OrdinalIgnoreCase)))await Task.Delay(100);
                            if(session==null||!overlays.Any(o=>o.LiveTestVisibleText.Contains(expected.Needle,StringComparison.OrdinalIgnoreCase))){
                                Record(scenario.Name+": FAIL – cycle "+cycle+" did not translate "+expected.Source);cyclesOk=false;break;
                            }
                            await Task.Delay(1000);
                            if(session==null||!overlays.Any(o=>o.LiveTestVisibleText.Contains(expected.Needle,StringComparison.OrdinalIgnoreCase))){
                                Record(scenario.Name+": FAIL – cycle "+cycle+" lost translation");cyclesOk=false;break;
                            }
                            label.Text="";watch.Restart();
                            while(session!=null&&watch.Elapsed<TimeSpan.FromSeconds(10)&&overlays.Any(o=>!string.IsNullOrWhiteSpace(o.LiveTestVisibleText)))await Task.Delay(100);
                            if(session==null||overlays.Any(o=>!string.IsNullOrWhiteSpace(o.LiveTestVisibleText))){
                                Record(scenario.Name+": FAIL – cycle "+cycle+" did not clear");cyclesOk=false;break;
                            }
                            await Task.Delay(400);
                        }
                    }
                    if(!cyclesOk){failures++;continue;}
                    result="PASS";Record(scenario.Name+": "+result+" – 30s stable, change, disappearance and four reappearance cycles");
                }catch(Exception ex){Record(scenario.Name+": FAIL – "+ex.GetType().Name+" "+ex.HResult.ToString("X8"));failures++;}
                finally{
                    Stop();
                    var stop=Stopwatch.StartNew();
                    while(session!=null&&stop.Elapsed<TimeSpan.FromSeconds(12))await Task.Delay(100);
                }
                if(session!=null){Record("FAIL: session did not stop");return 1;}
            }
        }finally{fixture.Close();liveRuntimeTest=false;liveTraceEnabled=false;}
        return failures==0?0:1;
    }
}

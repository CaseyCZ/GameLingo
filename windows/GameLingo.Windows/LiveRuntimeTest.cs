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
    private const string FixtureText="Find the treasure";
    private static bool IsLiveFixtureText(string text)=>string.Equals(text.Trim(),FixtureText,StringComparison.OrdinalIgnoreCase);
    internal async Task<int> RunLiveRuntimeTest()
    {
        liveRuntimeTest=true;
        const string report="GameLingo-live-runtime.txt";
        File.WriteAllText(report,"Live Windows VM test: actual WPF window, real capture, OCR, existing translation providers, overlay and removal. Only the exact synthetic phrase may be sent.\n");
        void Record(string line)=>File.AppendAllText(report,line+"\n");
        if(!hotkey){Record("BLOCKED: stop hotkey unavailable");return 2;}
        var label=new TextBlock{Text=FixtureText,FontSize=38,FontFamily=new FontFamily("Arial"),Foreground=Brushes.Black,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Top,Margin=new Thickness(10,36,10,0)};
        var fixture=new Window{Width=640,Height=300,WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,WindowStartupLocation=WindowStartupLocation.CenterScreen,Background=Brushes.White,Topmost=true,ShowInTaskbar=false,Content=label};
        int failures=0;
        try{
            fixture.Show();fixture.Activate();await Task.Delay(350);
            var handle=new WindowInteropHelper(fixture).Handle;
            var source=new CaptureSource("Synthetic test fixture",handle,"",(uint)Environment.ProcessId);
            if(source.Bounds().IsEmpty){Record("BLOCKED: synthetic desktop window has no bounds");return 2;}
            foreach(var scenario in new[]{(Name:"Standard GDI",Gpu:false,Auto:false),(Name:"Standard DXGI",Gpu:true,Auto:false),(Name:"Automatic DXGI",Gpu:true,Auto:true)}){
                string result="FAIL";
                try{
                    label.Text=FixtureText;
                    ApplyProfileSettings(new Profile{Name="Synthetic test",Ui="en",Source="en",Target="cs",GpuCapture=scenario.Gpu,FullScreenAutomatic=scenario.Auto,
                        PreferTesseract=false,AllowOcrFallback=true,Cache=false,PersistentCache=false,History=false,
                        Zones=[new Zone(new Region(.04,.04,.92,.46),new Region(.04,.58,.92,.36))]});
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
                    Record(scenario.Name+": visible translation = "+visible+"; OCR observations="+diagnosticObservations+"; backend="+OcrState.Text);
                    label.Text="";watch.Restart();
                    while(session!=null&&watch.Elapsed<TimeSpan.FromSeconds(10)&&overlays.Any(o=>!string.IsNullOrWhiteSpace(o.LiveTestVisibleText)))await Task.Delay(100);
                    if(session==null||overlays.Any(o=>!string.IsNullOrWhiteSpace(o.LiveTestVisibleText))){
                        Record(scenario.Name+": FAIL – source disappearance / running state");failures++;continue;
                    }
                    result="PASS";Record(scenario.Name+": "+result+" – translated overlay appeared and disappeared with source");
                }catch(Exception ex){Record(scenario.Name+": FAIL – "+ex.GetType().Name+" "+ex.HResult.ToString("X8"));failures++;}
                finally{
                    Stop();
                    var stop=Stopwatch.StartNew();
                    while(session!=null&&stop.Elapsed<TimeSpan.FromSeconds(12))await Task.Delay(100);
                }
                if(session!=null){Record("FAIL: session did not stop");return 1;}
            }
        }finally{fixture.Close();liveRuntimeTest=false;}
        return failures==0?0:1;
    }
}

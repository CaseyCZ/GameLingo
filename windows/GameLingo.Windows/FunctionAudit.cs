// Isolated VM test only. Do not merge this diagnostic harness into a release.
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Runtime.InteropServices;
using GameLingo.Core;
using Forms=System.Windows.Forms;
namespace GameLingo.Windows;
public partial class MainWindow
{
    [DllImport("user32.dll")]private static extern nint GetDlgItem(nint h,int id);
    [DllImport("user32.dll")]private static extern uint GetWindowThreadProcessId(nint h,out uint pid);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]private static extern int GetClassName(nint h,System.Text.StringBuilder name,int size);
    [DllImport("user32.dll")]private static extern bool PostMessage(nint h,uint msg,nint w,nint l);
    private void AuditDialog(Action invoke,int button)
    {
        bool clicked=false, forced=false;
        var watch=System.Diagnostics.Stopwatch.StartNew();
        using var timer=new Forms.Timer{Interval=100};
        timer.Tick+=(_,_)=>{
            // MessageBox without an explicit owner may not be the foreground window.
            // Find only visible dialogs owned by this test process.
            Native.EnumWindows((h,_)=>{
                GetWindowThreadProcessId(h,out uint pid);
                if(pid!=(uint)Environment.ProcessId||!Native.IsWindowVisible(h))return true;
                var cls=new System.Text.StringBuilder(80);GetClassName(h,cls,cls.Capacity);
                if(cls.ToString()!="#32770")return true;
                var target=GetDlgItem(h,button);
                if(target!=0&&PostMessage(target,0x00F5,0,0)){clicked=true;timer.Stop();return false;}
                if(watch.ElapsedMilliseconds>5000){
                    forced=true;PostMessage(h,0x0010,0,0);
                }
                return true;
            },0);
        };
        timer.Start();
        try{invoke();}finally{timer.Stop();}
        if(!clicked||forced)throw new InvalidOperationException("Expected real confirmation dialog was not handled (button "+button+")");
    }
    internal async Task<int> RunFunctionAudit(string root)
    {
        const string report="GameLingo-function-audit.txt";
        File.WriteAllText(report,"GameLingo function audit – actual WPF events; isolated storage; no install or real user data.\n");
        int failed=0;
        void Record(string line)=>File.AppendAllText(report,line+"\n");
        void Require(bool ok,string reason){if(!ok)throw new InvalidOperationException(reason);}
        void Test(string name,Action action){Record("BEGIN "+name);try{action();Record("PASS "+name);}catch(Exception ex){failed++;Record("FAIL "+name+": "+ex.Message);}}
        void Click(Button button){Require(button.IsEnabled,"Button disabled: "+button.Name);button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));UpdateLayout();}
        void SelectPage(int n){var nav=new[]{Nav0,Nav1,Nav2,Nav3,Nav4,Nav5,Nav6,Nav7};nav[n].IsChecked=true;UpdateLayout();}
        Test("8 navigation controls and dashboard edit profile",()=>{
            var pages=new FrameworkElement[]{Page0,Page1,Page2,Page3,Page4,Page5,Page6,Page7};
            for(int i=0;i<8;i++){SelectPage(i);Require(pages.Where((x,j)=>x.Visibility!=(i==j?Visibility.Visible:Visibility.Collapsed)).Count()==0,"Wrong page "+i);}
            SelectPage(0);EditProfileClicked(this,new RoutedEventArgs());Require(Page1.Visibility==Visibility.Visible,"Edit profile did not navigate");
        });
        Test("New profile, full settings, save and disk reload",()=>{
            SelectPage(1);int count=profiles.Count;Click(NewProfile);Require(profiles.Count==count+1,"New profile absent");
            ProfileName.Text="VM audit";SelectPage(0);
            GameLanguage.SelectedItem="de";TargetLanguage.SelectedItem="sk";AutoTile.IsChecked=true;FastTile.IsChecked=true;
            OcrModule.SelectedIndex=0;FallbackOcr.IsChecked=false;CompareSimilar.IsChecked=false;
            FixedDropout.IsChecked=false;FixedBackground.IsChecked=false;FixedPlacement.IsChecked=false;
            Require(FallbackOcr.IsEnabled,"Fallback not selectable with Windows OCR");
            OcrModule.SelectedIndex=1;Require(!FallbackOcr.IsEnabled,"Fallback enabled with Tesseract");OcrModule.SelectedIndex=0;
            StableTile.IsChecked=true;Require(Current().Stability==AutomaticOcrStability.Stable,"Stable selection");
            BalancedTile.IsChecked=true;Require(Current().Stability==AutomaticOcrStability.Balanced,"Balanced selection");
            FastTile.IsChecked=true;StandardTile.IsChecked=true;Require(!FixedDropout.IsEnabled&&!CompareSimilar.IsEnabled,"Auto-only controls enabled in standard");
            SelectPage(2);GpuCapture.IsChecked=false;Automatic.IsChecked=false;History.IsChecked=true;
            SelectPage(3);Cache.IsChecked=false;Require(!PersistentCache.IsEnabled,"Disk cache not gated");
            Cache.IsChecked=true;PersistentCache.IsChecked=true;FontSizeSlider.Value=12;Require(Current().FontSize==12,"Min font");
            FontSizeSlider.Value=100;Require(Current().FontSize==100,"Max font");FontSizeSlider.Value=72;
            ForegroundChoice.SelectedItem="#FACC15";BackgroundChoice.SelectedItem="#B51E293B";Consent.IsChecked=true;
            SelectPage(4);Ui.SelectedItem="en";Glossary.Text="quest | task | mission";
            SelectPage(1);Click(SaveProfile);
            var saved=store.Load().Single(x=>x.Name=="VM audit");
            Require(saved.Source=="de"&&saved.Target=="sk"&&saved.Ui=="en"&&!saved.GpuCapture&&!saved.Automatic&&saved.History&&saved.PersistentCache&&saved.Cache,"General settings not persisted");
            Require(!saved.PreferTesseract&&!saved.AllowOcrFallback&&!saved.CompareSimilarText&&!saved.ProtectDropout&&!saved.ReconstructBackground&&!saved.StabilizePlacement&&saved.Stability==AutomaticOcrStability.Fast,"OCR settings not persisted");
            Require(saved.FontSize==72&&saved.Foreground=="#FACC15"&&saved.Background=="#B51E293B","Style not persisted");
            Require(saved.ApplyGlossary("quest","task")=="mission"&&saved.ApplyGlossary("other","task")=="task","Glossary wrong");
            ProfileList.SelectedIndex=0;ProfileList.SelectedIndex=profiles.FindIndex(x=>x.Name=="VM audit");
            Require(Current().FontSize==72&&GameLanguage.SelectedItem as string=="de"&&FastTile.IsChecked==true,"Profile restoration");
        });
        Test("Invalid and duplicate profile rejection",()=>{
            SelectPage(1);var bytes=File.ReadAllText(Path.Combine(root,"profiles.json"));
            ProfileName.Text=profiles[0].Name;Click(SaveProfile);Require(File.ReadAllText(Path.Combine(root,"profiles.json"))==bytes,"Duplicate changed disk");
            ProfileName.Text="VM audit";Glossary.Text="invalid";Click(SaveProfile);Require(File.ReadAllText(Path.Combine(root,"profiles.json"))==bytes,"Invalid glossary changed disk");
            Glossary.Text="quest | task | mission";ApplyProfileSettings(store.Load().Single(x=>x.Name=="VM audit"));
        });
        Test("Reset defaults cancel then confirm, preserve saved profile",()=>{
            SelectPage(1);var bytes=File.ReadAllText(Path.Combine(root,"profiles.json"));FontSizeSlider.Value=72;
            AuditDialog(()=>Click(ResetDefaults),7);Require(Current().FontSize==72,"Cancel modified settings");
            AuditDialog(()=>Click(ResetDefaults),6);Require(Current().FontSize==36&&Current().GpuCapture&&Current().AllowOcrFallback,"Defaults not restored");
            Require(File.ReadAllText(Path.Combine(root,"profiles.json"))==bytes,"Reset wrote without Save");
        });
        Test("Zones add/remove, bounds, replacement and auto gates",()=>{
            SelectPage(2);StandardTile.IsChecked=true;GpuCapture.IsChecked=true;int count=zones.Count;
            // Default region can legitimately leave no space before the hard limit.
            for(int attempt=0;attempt<10&&zones.Count<10;attempt++){
                int prior=zones.Count;Click(AddZone);
                if(zones.Count==prior)break;
            }
            Require(zones.Count>count&&zones.Count<=10,"No valid extra zones");
            if(zones.Count==10)Require(!AddZone.IsEnabled,"11th zone enabled");
            ReplaceOriginal.IsChecked=true;Require(zones[ZoneList.SelectedIndex].ReplaceOriginal&&!OutputRegion.IsEnabled,"Replacement output not gated");
            ReplaceOriginal.IsChecked=false;Require(OutputRegion.IsEnabled,"Separate output unavailable");
            for(int attempt=0;attempt<10&&zones.Count>count;attempt++)Click(RemoveZone);
            Require(zones.Count==1&&!RemoveZone.IsEnabled,"Last zone removable");
            var original=zones.ToArray();
            zones=Enumerable.Range(0,10).Select(n=>new Zone(new GameLingo.Core.Region(.03+(n%2)*.50,.02+(n/2)*.19,.44,.08),new GameLingo.Core.Region(.03+(n%2)*.50,.11+(n/2)*.19,.44,.08))).ToList();
            RefreshZones(0);Require(!AddZone.IsEnabled&&zones.Count==10,"Hard limit");
            zones=original.ToList();RefreshZones(0);
            AutoTile.IsChecked=true;Require(!InputRegion.IsEnabled&&!OutputRegion.IsEnabled&&!DetectRegion.IsEnabled,"Manual commands available in auto");
            StandardTile.IsChecked=true;
        });
        Test("Source refresh and missing-source guards",()=>{
            SelectPage(3);Click(RefreshSources);Require(Display.Items.Count>0,"No capture sources");
            var item=Display.SelectedItem;Display.SelectedItem=null;Require(!TryGetRegionSource(out _,out _),"Invalid source accepted");Display.SelectedItem=item;
        });
        Test("Clear cache button erases actual memory and disk",()=>{
            SelectPage(5);memory.Put("fixture","translation");diskCache.Put("fixture","en","cs","text","translation");diskCache.Flush();
            Require(memory.Count>0&&File.Exists(Path.Combine(root,"translation-cache.json")),"Cache fixture missing");
            Click(ClearCache);Require(memory.Count==0&&diskCache.Count==0&&!File.Exists(Path.Combine(root,"translation-cache.json")),"Cache not cleared");
        });
        Test("Localized languages",()=>{
            SelectPage(4);foreach(string lang in new[]{"cs","sk","en"}){Ui.SelectedItem=lang;Require(Current().Ui==lang,"UI language not selected");}
        });
        Test("Delete profile cancel then confirm, preserve final profile",()=>{
            SelectPage(1);ProfileList.SelectedIndex=profiles.FindIndex(x=>x.Name=="VM audit");int count=profiles.Count;
            AuditDialog(()=>Click(DeleteProfile),7);Require(profiles.Count==count,"Cancel deleted profile");
            AuditDialog(()=>Click(DeleteProfile),6);Require(store.Load().Count==count-1&&!store.Load().Any(x=>x.Name=="VM audit"),"Delete not persisted");
            Require(!DeleteProfile.IsEnabled,"Last profile deletion enabled");
        });
        Test("Window maximize and restore",()=>{
            MaximizeClicked(this,new RoutedEventArgs());Require(WindowState==WindowState.Maximized,"Maximize failed");
            MaximizeClicked(this,new RoutedEventArgs());Require(WindowState==WindowState.Normal,"Restore failed");
        });
        // Run modal release notes last so a dialog harness failure cannot mask other results.
        Test("Release notes dialog",()=>{
            SelectPage(6);AuditDialog(()=>Click(WhatsNew),1);
        });
        // Keep destructive/interactive update handoff, real mouse drag, hotkey/tray and migration explicitly pending.
        Record("PENDING manual region drag, detection preview, legacy migration dialog, live update download/handoff, release browser, minimize/tray and close button, runtime effects of each advanced setting.");
        Record("TOTAL failures="+failed);await Task.Delay(20);return failed==0?0:1;
    }
}

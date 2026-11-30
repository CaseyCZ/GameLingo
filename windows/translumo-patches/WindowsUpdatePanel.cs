// Windows-only update UI. No upstream update endpoint or automatic execution.
using System;
using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Diagnostics;
using GameLingo.Core;
using Translumo.Processing;

namespace Translumo.GameLingo;
internal static class WindowsUpdatePanel
{
    private sealed record BuildInfo(string version,long runId,string channel);
    private static bool startupChecked;
    private static bool busy;
    private static string Home=>Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"GameLingo","Translumo");
    private static BuildInfo Build()
    {
        var file=Path.Combine(AppContext.BaseDirectory,"WindowsBuild.json");
        if(!File.Exists(file)||new FileInfo(file).Length>4096)throw new InvalidDataException("Windows build identity unavailable.");
        var b=JsonSerializer.Deserialize<BuildInfo>(File.ReadAllText(file));
        var current=Assembly.GetExecutingAssembly().GetName().Version;
        if(b==null||!Version.TryParse(b.version,out var v)||current==null||v.ToString(3)!=current.ToString(3)||b.runId<=0||
            (b.channel!="test"&&b.channel!="stable"))throw new InvalidDataException("Invalid Windows build identity.");
        return b;
    }
    internal static void ValidateBuildIdentity()=>_ = Build();
    private static bool AllowTest(BuildInfo build)
    {
        try{
            var file=Path.Combine(Home,"update-channel.txt");
            if(File.Exists(file)&&new FileInfo(file).Length<=16)return File.ReadAllText(file).Trim()=="test";
        }catch(IOException){}catch(UnauthorizedAccessException){}
        return build.channel=="test";
    }
    internal static async Task CheckAtStartup()
    {
        if(startupChecked)return;startupChecked=true;
        try{
            var build=Build();using var updater=new WindowsUpdater();
            var result=await updater.CheckWindowsAsync(Version.Parse(build.version),build.runId,AllowTest(build),CancellationToken.None);
            if(result!=null&&Application.Current!=null&&!Application.Current.Dispatcher.HasShutdownStarted)
                MessageBox.Show(UiText.T("A newer Windows build is available. Open OCR settings to check and download it: ","Je dostupné novější sestavení Windows. Otevřete nastavení OCR pro kontrolu a stažení: ")+result.Version+" / "+result.RunId,"GameLingo");
        }catch(Exception ex){Debug.WriteLine("Windows update startup check: "+ex.GetType().Name);}
    }
    internal static FrameworkElement Create(IProcessingService service)
    {
        var panel=new StackPanel{Margin=new Thickness(0,8,0,8)};
        panel.Children.Add(new TextBlock{Text=UiText.T("Windows updates","Aktualizace Windows"),FontWeight=FontWeights.Bold});
        var status=new TextBlock{TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,4,0,4)};
        var check=new Button{Content=UiText.T("Check and download update","Zkontrolovat a stáhnout aktualizaci"),Margin=new Thickness(0,4,0,4)};
        var tests=new CheckBox{Content=UiText.T("Include test builds","Zahrnout testovací sestavení")};
        panel.Children.Add(tests);panel.Children.Add(check);panel.Children.Add(status);
        BuildInfo build;
        try{build=Build();tests.IsChecked=AllowTest(build);status.Text=build.version+" / "+build.runId+" ("+build.channel+")";}
        catch(Exception ex){status.Text=ex.Message;check.IsEnabled=false;tests.IsEnabled=false;return panel;}
        void SaveChannel(){
            try{
                Directory.CreateDirectory(Home);
                var file=Path.Combine(Home,"update-channel.txt");
                File.WriteAllText(file+".tmp",tests.IsChecked==true?"test":"stable");File.Move(file+".tmp",file,true);
            }catch(Exception ex){status.Text=ex.Message;}
        }
        tests.Checked+=(_,_)=>SaveChannel();tests.Unchecked+=(_,_)=>SaveChannel();
        check.Click+=async (_,_)=>{
            if(busy||service.IsStarted){status.Text=UiText.T("Stop translation first.","Nejprve zastavte překlad.");return;}
            busy=true;check.IsEnabled=false;tests.IsEnabled=false;
            try{
                using var updater=new WindowsUpdater();
                status.Text=UiText.T("Checking Windows releases…","Kontroluji vydání Windows…");
                var update=await updater.CheckWindowsAsync(Version.Parse(build.version),build.runId,tests.IsChecked==true,CancellationToken.None);
                if(update==null){status.Text=UiText.T("No newer Windows release in this channel.","V tomto kanálu není novější vydání Windows.");return;}
                var warning=UiText.T("Download Windows build ","Stáhnout sestavení Windows ")+update.Version+" / "+update.RunId+
                    UiText.T("? The installer may be unsigned. Portable users should download the portable ZIP from the release page.","? Instalátor může být nepodepsaný. U portable verze použijte ZIP ze stránky vydání.");
                if(MessageBox.Show(warning,"GameLingo",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;
                var progress=new Progress<int>(p=>status.Text=UiText.T("Downloading: ","Stahuji: ")+p+" %");
                var file=await updater.DownloadAsync(update,Path.Combine(Home,"Updates"),progress,CancellationToken.None);
                status.Text=UiText.T("SHA-256 verified. Installer saved: ","SHA-256 ověřeno. Instalátor uložen: ")+file;
                if(MessageBox.Show(UiText.T("The installer was verified against GitHub SHA-256. Open its folder? Close GameLingo before running the installer.","Instalátor byl ověřen podle SHA-256 z GitHubu. Otevřít složku? Před spuštěním instalátoru ukončete GameLingo."),"GameLingo",MessageBoxButton.YesNo)==MessageBoxResult.Yes)
                    Process.Start(new ProcessStartInfo(Path.GetDirectoryName(file)){UseShellExecute=true});
            }catch(Exception ex){status.Text=UiText.T("Update failed: ","Aktualizace selhala: ")+ex.Message;}
            finally{busy=false;check.IsEnabled=true;tests.IsEnabled=true;}
        };
        return panel;
    }
}

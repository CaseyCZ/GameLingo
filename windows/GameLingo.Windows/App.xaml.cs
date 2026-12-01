using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Threading;
using System.Threading.Tasks;
namespace GameLingo.Windows;
public partial class App : Application
{
    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        bool smoke=e.Args.Contains("--ui-smoke-test");
        if(e.Args.Length==1&&e.Args[0]=="--ocr-startup-smoke-test"){
            ShutdownMode=ShutdownMode.OnExplicitShutdown;
            try{await Task.Run(Capture.RunOcrStartupSmoke);Shutdown(0);}
            catch(Exception ex){File.WriteAllText("GameLingo-OCR-error.txt",ex.ToString());Shutdown(1);}
            return;
        }
        try{
            var window=new MainWindow(smoke);
            MainWindow=window;
            if(smoke){
                ShutdownMode=ShutdownMode.OnExplicitShutdown;
                window.ShowActivated=false;
                window.Show();
                Dispatcher.InvokeAsync(()=>{
                    try{window.RunUiSmoke(Path.GetFullPath("GameLingo-UI.png"));window.Close();Shutdown(0);}
                    catch(Exception ex){File.WriteAllText("GameLingo-UI-error.txt",ex.ToString());Shutdown(1);}
                },DispatcherPriority.ApplicationIdle);
            }else window.Show();
        }catch(Exception ex){
            if(smoke)File.WriteAllText("GameLingo-UI-error.txt",ex.ToString());
            else MessageBox.Show(ex.Message,"GameLingo");
            Shutdown(1);
        }
    }
}
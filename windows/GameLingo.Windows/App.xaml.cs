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
        bool candidate=e.Args.Contains("--update-handoff");
        if(e.Args.Length==1&&e.Args[0]=="--ocr-startup-smoke-test"){
            ShutdownMode=ShutdownMode.OnExplicitShutdown;
            try{await Task.Run(Capture.RunOcrStartupSmoke);Shutdown(0);}
            catch(Exception ex){File.WriteAllText("GameLingo-OCR-error.txt",ex.ToString());Shutdown(1);}
            return;
        }
        if(e.Args.Length==1&&e.Args[0]=="--function-audit"){
            ShutdownMode=ShutdownMode.OnExplicitShutdown;
            try{
                var root=Path.Combine(Path.GetTempPath(),"GameLingo-audit-"+Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(root);
                var audit=new MainWindow(false,true,root);
                MainWindow=audit;audit.Show();
                await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
                int result=await audit.RunFunctionAudit(root);
                audit.Close();Shutdown(result);
            }catch(Exception ex){File.AppendAllText("GameLingo-function-audit.txt","FATAL: "+ex+"\n");Shutdown(1);}
            return;
        }
        if(e.Args.Length==1&&e.Args[0]=="--live-runtime-test"){
            ShutdownMode=ShutdownMode.OnExplicitShutdown;
            try{
                var live=new MainWindow(false,true);
                MainWindow=live;live.Show();
                await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
                var result=await live.RunLiveRuntimeTest();
                live.Close();Shutdown(result);
            }catch(Exception ex){File.AppendAllText("GameLingo-live-runtime.txt","HARNESS FAIL: "+ex+"\n");Shutdown(1);}
            return;
        }
        try{
            if(candidate&&(smoke||e.Args.Length!=2||e.Args[0]!="--update-handoff")){Shutdown(1);return;}
            using var handoff=candidate?new UpdateHandoff(e.Args[1]):null;
            var window=new MainWindow(smoke,candidate);
            MainWindow=window;
            if(smoke){
                ShutdownMode=ShutdownMode.OnExplicitShutdown;
                window.ShowActivated=false;
                window.Show();
                Dispatcher.InvokeAsync(()=>{
                    try{window.RunUiSmoke(Path.GetFullPath("GameLingo-UI.png"));window.Close();Shutdown(0);}
                    catch(Exception ex){File.WriteAllText("GameLingo-UI-error.txt",ex.ToString());Shutdown(1);}
                },DispatcherPriority.ApplicationIdle);
            }else if(handoff!=null){
                // No capture, profile edits or another update while the old process owns the transaction.
                window.IsEnabled=false;
                window.Show();
                await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
                if(!window.UpdateStartupHealthy){window.Close();return;}
                handoff.Ready();
                if(!await Task.Run(handoff.WaitForDecision)){window.Close();return;}
                window.CompleteUpdateStartup();
            }else window.Show();
        }catch(Exception ex){
            if(smoke)File.WriteAllText("GameLingo-UI-error.txt",ex.ToString());
            else if(!candidate)MessageBox.Show(ex.Message,"GameLingo");
            Shutdown(1);
        }
    }
}
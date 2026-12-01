using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace GameLingo.Windows;

// Two-phase handoff between the existing window and the explicitly approved update.
// Both versions remain installed. No elevation, script execution or SmartScreen bypass.
internal sealed class UpdateHandoff : IDisposable
{
    private readonly EventWaitHandle ready,accept,abort;
    internal string Id {get;}
    private static string Name(string id,string phase)=>@"Local\GameLingo-update-"+id+"-"+phase;
    private static EventWaitHandle Create(string id,string phase)
    {
        var handle=new EventWaitHandle(false,EventResetMode.ManualReset,Name(id,phase),out bool created);
        if(!created){handle.Dispose();throw new InvalidOperationException("Update handshake already exists.");}
        return handle;
    }
    internal UpdateHandoff()
    {
        Id=Guid.NewGuid().ToString("N");
        ready=Create(Id,"ready");
        try{
            accept=Create(Id,"accept");
            try{abort=Create(Id,"abort");}
            catch{accept.Dispose();throw;}
        }catch{ready.Dispose();throw;}
    }
    internal UpdateHandoff(string id)
    {
        if(!Guid.TryParseExact(id,"N",out var parsed)||parsed.ToString("N")!=id)
            throw new InvalidDataException("Invalid update handshake.");
        Id=id;
        ready=EventWaitHandle.OpenExisting(Name(id,"ready"));
        try{
            accept=EventWaitHandle.OpenExisting(Name(id,"accept"));
            try{abort=EventWaitHandle.OpenExisting(Name(id,"abort"));}
            catch{accept.Dispose();throw;}
        }catch{ready.Dispose();throw;}
    }
    internal void Ready()=>ready.Set();
    internal void Accept()=>accept.Set();
    internal void Abort()=>abort.Set();
    internal bool WaitForDecision()=>WaitHandle.WaitAny(new WaitHandle[]{abort,accept},TimeSpan.FromSeconds(60))==1;
    internal async Task<bool> WaitForReady(Process child,CancellationToken token)
    {
        var clock=Stopwatch.StartNew();
        while(clock.Elapsed<TimeSpan.FromSeconds(30)){
            token.ThrowIfCancellationRequested();
            if(child.HasExited)return false;
            if(ready.WaitOne(0)){
                // Do not commit if the new process exits immediately after reporting readiness.
                await Task.Delay(1500,token);
                return !child.HasExited;
            }
            await Task.Delay(100,token);
        }
        return false;
    }
    internal static void InstallShortcut(string exe)
    {
        var programs=Environment.GetFolderPath(Environment.SpecialFolder.Programs);
        if(string.IsNullOrEmpty(programs)||!Path.IsPathFullyQualified(exe)||!File.Exists(exe))
            throw new IOException("Update shortcut destination unavailable.");
        Directory.CreateDirectory(programs);
        var link=Path.Combine(programs,"GameLingo - test.lnk");
        var temp=Path.Combine(programs,".GameLingo-"+Guid.NewGuid().ToString("N")+".lnk");
        object? shell=null,shortcut=null;
        try{
            var type=Type.GetTypeFromProgID("WScript.Shell")??throw new InvalidOperationException("Windows shortcut service unavailable.");
            shell=Activator.CreateInstance(type)??throw new InvalidOperationException("Windows shortcut service unavailable.");
            shortcut=((dynamic)shell).CreateShortcut(temp);
            dynamic entry=shortcut;
            entry.TargetPath=exe;
            entry.WorkingDirectory=Path.GetDirectoryName(exe)!;
            entry.IconLocation=exe+",0";
            entry.Description="GameLingo native test build";
            entry.Save();
            if(!File.Exists(temp))throw new IOException("Update shortcut not written.");
            File.Move(temp,link,true);
        }finally{
            if(shortcut!=null&&Marshal.IsComObject(shortcut))Marshal.FinalReleaseComObject(shortcut);
            if(shell!=null&&Marshal.IsComObject(shell))Marshal.FinalReleaseComObject(shell);
            try{File.Delete(temp);}catch(IOException){}catch(UnauthorizedAccessException){}
        }
    }
    public void Dispose(){abort.Dispose();accept.Dispose();ready.Dispose();}
}

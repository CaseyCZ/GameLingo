using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Interop;
using GameLingo.Core;
using Region=GameLingo.Core.Region;
using Forms=System.Windows.Forms;

namespace GameLingo.Windows;

internal record CaptureSource(string Title, nint Handle, string Display, uint ProcessId=0)
{
    public Rectangle Bounds()
    {
        if(Handle==0){
            foreach(var screen in Forms.Screen.AllScreens)
                if(screen.DeviceName==Display)return screen.Bounds;
            return Rectangle.Empty;
        }
        if(Native.GetWindowThreadProcessId(Handle,out var currentPid)==0||currentPid!=ProcessId)return Rectangle.Empty;
        if(!Native.IsWindowVisible(Handle)||Native.IsIconic(Handle)||!Native.GetClientRect(Handle,out var r))return Rectangle.Empty;
        var p=new Native.POINT();
        if(!Native.ClientToScreen(Handle,ref p))return Rectangle.Empty;
        if(r.Right<=0||r.Bottom<=0)return Rectangle.Empty;
        return new(p.X,p.Y,r.Right,r.Bottom);
    }
    public override string ToString()=>Title;
}
internal static class Native
{
    [StructLayout(LayoutKind.Sequential)] internal struct RECT { public int Left,Top,Right,Bottom; }
    [StructLayout(LayoutKind.Sequential)] internal struct POINT { public int X,Y; }
    internal delegate bool EnumProc(nint h,nint p);
    [DllImport("user32.dll")] internal static extern bool EnumWindows(EnumProc callback,nint p);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] internal static extern int GetWindowText(nint h,StringBuilder text,int count);
    [DllImport("user32.dll")] internal static extern bool IsWindowVisible(nint h);
    [DllImport("user32.dll")] internal static extern bool IsIconic(nint h);
    [DllImport("user32.dll")] internal static extern bool GetClientRect(nint h,out RECT r);
    [DllImport("user32.dll")] internal static extern bool ClientToScreen(nint h,ref POINT p);
    [DllImport("user32.dll")] internal static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] internal static extern uint GetWindowThreadProcessId(nint h,out uint id);
    [DllImport("user32.dll",SetLastError=true)] internal static extern bool SetWindowDisplayAffinity(nint h,uint affinity);
    [DllImport("user32.dll",SetLastError=true)] internal static extern bool GetWindowDisplayAffinity(nint h,out uint affinity);
    [DllImport("user32.dll",SetLastError=true)] internal static extern bool SetLayeredWindowAttributes(nint h,uint key,byte alpha,uint flags);
    [DllImport("dwmapi.dll")] internal static extern int DwmFlush();
    [DllImport("user32.dll",EntryPoint="GetWindowLongPtrW")] internal static extern nint GetWindowLongPtr(nint h,int index);
    [DllImport("user32.dll",EntryPoint="SetWindowLongPtrW")] internal static extern nint SetWindowLongPtr(nint h,int index,nint value);
    [DllImport("user32.dll")] internal static extern bool SetWindowPos(nint h,nint after,int x,int y,int cx,int cy,uint flags);
    [DllImport("user32.dll")] internal static extern bool RegisterHotKey(nint h,int id,uint modifiers,uint key);
    [DllImport("user32.dll")] internal static extern bool UnregisterHotKey(nint h,int id);
    internal static List<CaptureSource> Sources()
    {
        var sources=new List<CaptureSource>();
        foreach(var screen in Forms.Screen.AllScreens)
            sources.Add(new($"Monitor {screen.DeviceName} · {screen.Bounds.Width}×{screen.Bounds.Height}",0,screen.DeviceName));
        EnumWindows((h,_)=>{
            GetWindowThreadProcessId(h,out var pid);
            if(pid==Environment.ProcessId||!IsWindowVisible(h)||IsIconic(h))return true;
            var text=new StringBuilder(512);
            if(GetWindowText(h,text,text.Capacity)>0)sources.Add(new(text.ToString(),h,"",pid));
            return true;
        },0);
        return sources;
    }
    internal static Rectangle Pixels(Rectangle b,Region r)
    {
        if(b.Width<=0||b.Height<=0||!r.Valid)return Rectangle.Empty;
        var left=Math.Clamp((int)Math.Round(b.Width*r.X),0,b.Width-1);
        var top=Math.Clamp((int)Math.Round(b.Height*r.Y),0,b.Height-1);
        var right=Math.Clamp((int)Math.Round(b.Width*(r.X+r.W)),left+1,b.Width);
        var bottom=Math.Clamp((int)Math.Round(b.Height*(r.Y+r.H)),top+1,b.Height);
        return Rectangle.FromLTRB(b.Left+left,b.Top+top,b.Left+right,b.Top+bottom);
    }
    internal static Region Normalize(Rectangle b,Rectangle r)=>new((double)(r.Left-b.Left)/b.Width,
        (double)(r.Top-b.Top)/b.Height,(double)r.Width/b.Width,(double)r.Height/b.Height);
    internal static void Place(System.Windows.Window w,Rectangle r)
    {
        var h=new WindowInteropHelper(w).Handle;
        SetWindowPos(h,new nint(-1),r.X,r.Y,r.Width,r.Height,0x0010|0x0040);
    }
}

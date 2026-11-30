// Independently implemented Windows Graphics Capture using public Windows SDK APIs.
// No RSTGameTranslation or LunaTranslator source is incorporated.
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using GameLingo.Core;
using SharpDX.Direct3D;
using SharpDX.Direct3D11;
using Windows.Graphics;
using Windows.Graphics.Capture;
using Windows.Graphics.DirectX;
using Windows.Graphics.DirectX.Direct3D11;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;
using WinRT;
using Device=SharpDX.Direct3D11.Device;

namespace Translumo.GameLingo;

internal sealed record CaptureTarget(IntPtr Handle,bool Monitor,uint ProcessId,string Title)
{
    public override string ToString()=>Title;
    public ScreenRect Bounds()=>CaptureSources.Bounds(this);
}

internal static class CaptureSources
{
    [StructLayout(LayoutKind.Sequential)] private struct Rect { public int L,T,R,B; }
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)] private struct MonitorInfo {
        public int Size;public Rect Bounds,Work;public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=32)] public string Name;
    }
    private delegate bool MonitorCallback(IntPtr monitor,IntPtr dc,IntPtr rect,IntPtr data);
    private delegate bool WindowCallback(IntPtr window,IntPtr data);
    [DllImport("user32.dll")] private static extern bool EnumDisplayMonitors(IntPtr dc,IntPtr clip,MonitorCallback callback,IntPtr data);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] private static extern bool GetMonitorInfo(IntPtr monitor,ref MonitorInfo info);
    [DllImport("user32.dll")] private static extern bool EnumWindows(WindowCallback callback,IntPtr data);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr h,out uint pid);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] private static extern int GetWindowText(IntPtr h,StringBuilder text,int size);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr h,int attribute,out Rect value,int size);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    private static ScreenRect Convert(Rect r)=>new(r.L,r.T,r.R-r.L,r.B-r.T);
    internal static bool Foreground(CaptureTarget target)
    {
        var foreground=GetForegroundWindow();
        if(!target.Monitor)return foreground==target.Handle;
        // Do not OCR our own control center when the user is configuring GameLingo.
        return foreground!=IntPtr.Zero&&GetWindowThreadProcessId(foreground,out uint pid)!=0&&pid!=Environment.ProcessId;
    }
    internal static string Executable(CaptureTarget target)
    {
        if(target==null||target.Monitor||target.Bounds()==null)return null;
        try{
            using var process=System.Diagnostics.Process.GetProcessById(checked((int)target.ProcessId));
            return process.MainModule?.FileName;
        }catch(Exception){return null;}
    }
    internal static CaptureTarget ForegroundTarget()
    {
        var handle=GetForegroundWindow();
        return List().Find(x=>!x.Monitor&&x.Handle==handle);
    }
    internal static ScreenRect Bounds(CaptureTarget target)
    {
        if(target.Monitor){
            var m=new MonitorInfo{Size=Marshal.SizeOf<MonitorInfo>(),Name=""};
            return GetMonitorInfo(target.Handle,ref m)?Convert(m.Bounds):null;
        }
        if(GetWindowThreadProcessId(target.Handle,out uint pid)==0||pid!=target.ProcessId||
            !IsWindowVisible(target.Handle)||IsIconic(target.Handle))return null;
        return DwmGetWindowAttribute(target.Handle,9,out var r,Marshal.SizeOf<Rect>())==0?Convert(r):null;
    }
    internal static List<CaptureTarget> List()
    {
        var items=new List<CaptureTarget>();
        EnumDisplayMonitors(IntPtr.Zero,IntPtr.Zero,(h,dc,r,p)=>{
            var m=new MonitorInfo{Size=Marshal.SizeOf<MonitorInfo>(),Name=""};
            if(GetMonitorInfo(h,ref m)){
                var item=new CaptureTarget(h,true,0,$"Monitor {m.Name} · {m.Bounds.R-m.Bounds.L}×{m.Bounds.B-m.Bounds.T}");
                if((m.Flags&1)!=0)items.Insert(0,item);else items.Add(item);
            }
            return true;
        },IntPtr.Zero);
        EnumWindows((h,p)=>{
            if(!IsWindowVisible(h)||IsIconic(h)||GetWindowThreadProcessId(h,out uint pid)==0||pid==Environment.ProcessId)return true;
            var name=new StringBuilder(512);
            if(GetWindowText(h,name,name.Capacity)>0){
                var item=new CaptureTarget(h,false,pid,name.ToString());
                if(item.Bounds()?.ValidPositioned==true)items.Add(item);
            }
            return items.Count<200;
        },IntPtr.Zero);
        return items;
    }
}

// A capture session never reads the composited desktop as a fallback to a window.
// WGC owns the GPU surface; SoftwareBitmap performs the SDK-supported readback.
internal sealed class GraphicsSourceCapture:IDisposable
{
    private Device native;
    private IDirect3DDevice device;
    private GraphicsCaptureItem item;
    private Direct3D11CaptureFramePool pool;
    private GraphicsCaptureSession session;
    private SizeInt32 size;
    private int closed;
    internal bool Closed=>Volatile.Read(ref closed)!=0;
    [DllImport("d3d11.dll")] private static extern int CreateDirect3D11DeviceFromDXGIDevice(IntPtr dxgi,out IntPtr graphics);
    [DllImport("combase.dll")] private static extern int WindowsCreateString([MarshalAs(UnmanagedType.LPWStr)] string value,int length,out IntPtr handle);
    [DllImport("combase.dll")] private static extern int WindowsDeleteString(IntPtr handle);
    [DllImport("combase.dll")] private static extern int RoGetActivationFactory(IntPtr classId,ref Guid iid,out IntPtr factory);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int CreateItem(IntPtr self,IntPtr source,ref Guid iid,out IntPtr item);
    private static GraphicsCaptureItem CreateTarget(CaptureTarget target)
    {
        const string name="Windows.Graphics.Capture.GraphicsCaptureItem";
        Marshal.ThrowExceptionForHR(WindowsCreateString(name,name.Length,out var h));
        try{
            var interop=new Guid("3628E81B-3CAC-4C60-B7F4-23CE0E0C3356");
            Marshal.ThrowExceptionForHR(RoGetActivationFactory(h,ref interop,out var factory));
            try{
                // IGraphicsCaptureItemInterop inherits IUnknown: CreateForWindow then CreateForMonitor.
                var slot=Marshal.ReadIntPtr(Marshal.ReadIntPtr(factory),(target.Monitor?4:3)*IntPtr.Size);
                var create=Marshal.GetDelegateForFunctionPointer<CreateItem>(slot);
                var iid=new Guid("79C3F95B-31F7-4EC2-A464-632EF5D30760");
                Marshal.ThrowExceptionForHR(create(factory,target.Handle,ref iid,out var result));
                try{return MarshalInspectable<GraphicsCaptureItem>.FromAbi(result);}
                finally{Marshal.Release(result);}
            }finally{Marshal.Release(factory);}
        }finally{WindowsDeleteString(h);}
    }
    internal GraphicsSourceCapture(CaptureTarget target)
    {
        try{
            if(!GraphicsCaptureSession.IsSupported())throw new NotSupportedException("Windows Graphics Capture unavailable.");
            native=new Device(DriverType.Hardware,DeviceCreationFlags.BgraSupport);
            using(var dxgi=native.QueryInterface<SharpDX.DXGI.Device>()){
                Marshal.ThrowExceptionForHR(CreateDirect3D11DeviceFromDXGIDevice(dxgi.NativePointer,out var p));
                try{device=MarshalInterface<IDirect3DDevice>.FromAbi(p);}
                finally{Marshal.Release(p);}
            }
            item=CreateTarget(target);
            item.Closed+=OnClosed;
            size=item.Size;
            if(size.Width<8||size.Height<8||size.Width>7680||size.Height>4320)
                throw new NotSupportedException("Capture size unsupported.");
            pool=Direct3D11CaptureFramePool.CreateFreeThreaded(device,DirectXPixelFormat.B8G8R8A8UIntNormalized,2,size);
            session=pool.CreateCaptureSession(item);
            // Do not suppress the operating system's capture indicator.
            try{session.IsCursorCaptureEnabled=false;}catch(System.Runtime.InteropServices.COMException){}
            session.StartCapture();
        }catch{Dispose();throw;}
    }
    private void OnClosed(GraphicsCaptureItem sender,object args)=>Interlocked.Exchange(ref closed,1);
    internal async Task<byte[]> ReadAsync(ScreenRect bounds,CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if(Closed)throw new InvalidOperationException("Capture target closed.");
        SizeInt32 next;
        using(var frame=pool.TryGetNextFrame()){
            if(frame==null)return null; // unchanged/no new frame is not a blank OCR result
            next=frame.ContentSize;
            if(next.Width==size.Width&&next.Height==size.Height){
                // Only publish coordinates proven to match the captured surface.
                if(next.Width!=bounds.Width||next.Height!=bounds.Height)return null;
                using var bitmap=await SoftwareBitmap.CreateCopyFromSurfaceAsync(frame.Surface,BitmapAlphaMode.Ignore).AsTask(token);
                if(bitmap.PixelWidth!=bounds.Width||bitmap.PixelHeight!=bounds.Height)return null;
                using var stream=new InMemoryRandomAccessStream();
                var encoder=await BitmapEncoder.CreateAsync(BitmapEncoder.BmpEncoderId,stream).AsTask(token);
                encoder.SetSoftwareBitmap(bitmap);
                await encoder.FlushAsync().AsTask(token);
                if(stream.Size==0||stream.Size>140_000_000)return null;
                stream.Seek(0);
                using var reader=new DataReader(stream);
                uint count=checked((uint)stream.Size);
                if(await reader.LoadAsync(count).AsTask(token)!=count)return null;
                var bytes=new byte[checked((int)count)];reader.ReadBytes(bytes);return bytes;
            }
        }
        // Release the frame before recreating its pool.
        if(next.Width>=8&&next.Height>=8&&next.Width<=7680&&next.Height<=4320){
            pool.Recreate(device,DirectXPixelFormat.B8G8R8A8UIntNormalized,2,next);size=next;
        }
        return null;
    }
    public void Dispose()
    {
        if(item!=null)item.Closed-=OnClosed;
        try{session?.Dispose();}finally{
            session=null;
            try{pool?.Dispose();}finally{
                pool=null;
                try{device?.Dispose();}finally{device=null;native?.Dispose();native=null;item=null;}
            }
        }
    }
}

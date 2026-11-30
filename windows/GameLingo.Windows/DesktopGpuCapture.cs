using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Vortice.Mathematics;
using Rectangle=System.Drawing.Rectangle;
using PixelFormat=System.Drawing.Imaging.PixelFormat;

namespace GameLingo.Windows;
internal sealed class DesktopGpuCapture : IDisposable
{
    private ID3D11Device? device;
    private ID3D11DeviceContext? context;
    private IDXGIOutputDuplication? duplication;
    private ID3D11Texture2D? desktop, staging;
    private Rectangle outputBounds;
    private int stagingWidth,stagingHeight;
    private bool hasFrame;
    public long FrameVersion {get;private set;}
    private const int WaitTimeout=unchecked((int)0x887A0027);
    public DesktopGpuCapture(Rectangle bounds)
    {
        try {
            using var factory=DXGI.CreateDXGIFactory1<IDXGIFactory1>();
            for(uint ai=0;factory.EnumAdapters1(ai,out var adapter).Success;ai++){
                using(adapter)
                for(uint oi=0;adapter.EnumOutputs(oi,out var output).Success;oi++){
                    using(output){
                        var desc=output.Description;
                        var r=desc.DesktopCoordinates;
                        var candidate=Rectangle.FromLTRB(r.Left,r.Top,r.Right,r.Bottom);
                        if(!candidate.Contains(bounds))continue;
                        if(desc.Rotation!=ModeRotation.Identity)throw new NotSupportedException("Rotated display: choose GDI.");
                        using var output1=output.QueryInterface<IDXGIOutput1>();
                        D3D11.D3D11CreateDevice(adapter,DriverType.Unknown,DeviceCreationFlags.BgraSupport,
                            new[]{FeatureLevel.Level_11_0},out ID3D11Device d,out ID3D11DeviceContext ctx).CheckError();
                        device=d;context=ctx;duplication=output1.DuplicateOutput(device);outputBounds=candidate;return;
                    }
                }
            }
            throw new NotSupportedException("DXGI requires one display containing the entire source. Choose GDI if necessary.");
        }catch{Dispose();throw;}
    }
    public Bitmap? Read(Rectangle region)=>Read(region,-1,out _);
    // The automatic worker may retain its last bitmap for this exact region.
    // A DXGI wait timeout with a still-valid frame is not a lost source.
    public Bitmap? Read(Rectangle region,long knownVersion,out bool unchanged)
    {
        unchanged=false;
        if(!outputBounds.Contains(region))throw new InvalidOperationException("Source moved outside selected display.");
        var result=duplication!.AcquireNextFrame(16,out var info,out var resource);
        if(result.Success){
            try{
                using(resource){
                    MainWindow.LiveTrace($"DXGI acquire: protected={info.ProtectedContentMaskedOut}; version={FrameVersion}; region={region.Width}x{region.Height}");
                    // DXGI already masks protected pixels in the returned texture.
                    // Preserve that masking exactly; never try to recover protected pixels.
                    // The flag is desktop-wide and can also reflect our excluded overlay.
                    // Do not discard unrelated, valid visible pixels in the selected crop.
                    if(info.ProtectedContentMaskedOut)MainWindow.LiveTrace("DXGI using OS-masked frame without recovering masked pixels");
                    using var source=resource.QueryInterface<ID3D11Texture2D>();
                    var d=source.Description;
                    if(d.Format!=Format.B8G8R8A8_UNorm||d.Width!=(uint)outputBounds.Width||d.Height!=(uint)outputBounds.Height)
                        throw new NotSupportedException("Display geometry or format changed.");
                    desktop??=device!.CreateTexture2D(new Texture2DDescription(Format.B8G8R8A8_UNorm,d.Width,d.Height,mipLevels:1,bindFlags:BindFlags.None));
                    context!.CopyResource(desktop,source);hasFrame=true;FrameVersion++;
                }
            }finally{duplication.ReleaseFrame().CheckError();}
        }else if(result.Code!=WaitTimeout){ResetFrame();result.CheckError();}
        if(!hasFrame||desktop==null){MainWindow.LiveTrace("DXGI no retained frame");return null;}
        if(knownVersion==FrameVersion){unchanged=true;return null;}
        if(staging==null||stagingWidth!=region.Width||stagingHeight!=region.Height){
            staging?.Dispose();staging=null;
            staging=device!.CreateTexture2D(new Texture2DDescription(Format.B8G8R8A8_UNorm,(uint)region.Width,(uint)region.Height,
                mipLevels:1,bindFlags:BindFlags.None,usage:ResourceUsage.Staging,cpuAccessFlags:CpuAccessFlags.Read));
            stagingWidth=region.Width;stagingHeight=region.Height;
        }
        int x=region.X-outputBounds.X,y=region.Y-outputBounds.Y;
        context!.CopySubresourceRegion(staging,0,0,0,0,desktop,0,new Box(x,y,0,x+region.Width,y+region.Height,1));
        var map=context.Map(staging,0,MapMode.Read,Vortice.Direct3D11.MapFlags.None);
        try{
            var bitmap=new Bitmap(region.Width,region.Height,PixelFormat.Format32bppRgb);
            try{
                var bits=bitmap.LockBits(new Rectangle(0,0,region.Width,region.Height),ImageLockMode.WriteOnly,bitmap.PixelFormat);
                try{
                    int bytes=checked(region.Width*4);var row=System.Buffers.ArrayPool<byte>.Shared.Rent(bytes);
                    try{
                    for(int i=0;i<region.Height;i++){
                        Marshal.Copy(IntPtr.Add(map.DataPointer,checked(i*(int)map.RowPitch)),row,0,bytes);
                        Marshal.Copy(row,0,IntPtr.Add(bits.Scan0,checked(i*bits.Stride)),bytes);
                    }
                    }finally{System.Buffers.ArrayPool<byte>.Shared.Return(row,clearArray:true);}
                }finally{bitmap.UnlockBits(bits);}
                if(region.Width>20&&region.Height>20){var center=bitmap.GetPixel(region.Width/2,region.Height/2);MainWindow.LiveTrace($"DXGI crop v={FrameVersion}; center={center.R},{center.G},{center.B}");}
                return bitmap;
            }catch{bitmap.Dispose();throw;}
        }finally{context.Unmap(staging,0);}
    }
    public void ResetFrame(){hasFrame=false;FrameVersion++;}
    public void Dispose(){
        hasFrame=false;staging?.Dispose();staging=null;desktop?.Dispose();desktop=null;
        duplication?.Dispose();duplication=null;context?.Dispose();context=null;device?.Dispose();device=null;
    }
}

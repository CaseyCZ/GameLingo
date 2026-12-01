using System;
using System.Drawing;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using GameLingo.Core;
using Brush=System.Windows.Media.Brush;
namespace GameLingo.Windows;

internal sealed class Overlay : Window
{
    private readonly TextBlock text;
    private readonly Border panel;
    private Rectangle lastBounds;
    private BackgroundPatch? lastPatch;
    private readonly bool opaqueFallback;
    private const uint ExcludeAffinity=0x11;
    private const int Layered=0x80000, Transparent=0x20, ToolWindow=0x80, NoActivate=0x08000000;
    public bool ExcludedFromCapture {get;private set;}
    public int ExclusionError {get;private set;}
    private Overlay(Profile profile,bool replaceOriginal,bool automatic=false,bool opaqueFallback=false)
    {
        this.opaqueFallback=opaqueFallback;
        WindowStyle=WindowStyle.None; ResizeMode=ResizeMode.NoResize; AllowsTransparency=!opaqueFallback;
        Background=opaqueFallback?System.Windows.Media.Brushes.Black:System.Windows.Media.Brushes.Transparent;
        Topmost=true; ShowActivated=false; ShowInTaskbar=false;
        text=new TextBlock{TextWrapping=TextWrapping.Wrap,TextAlignment=TextAlignment.Center,
            VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center,
            FontWeight=FontWeights.SemiBold,FontSize=profile.FontSize,
            Foreground=(Brush)new System.Windows.Media.BrushConverter().ConvertFromString(profile.Foreground)!};
        panel=new Border{Background=(Brush)new System.Windows.Media.BrushConverter().ConvertFromString(profile.Background)!,
            CornerRadius=new CornerRadius(8),Padding=new Thickness(8),VerticalAlignment=VerticalAlignment.Center};
        if(replaceOriginal){panel.Background=new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0,0,0));panel.VerticalAlignment=VerticalAlignment.Stretch;panel.CornerRadius=new CornerRadius(0);}
        if(automatic){panel.Padding=new Thickness(0);panel.Child=new Viewbox{Stretch=Stretch.Uniform,StretchDirection=StretchDirection.DownOnly,Child=text};text.TextWrapping=TextWrapping.NoWrap;}
        else panel.Child=text;
        if(opaqueFallback){panel.VerticalAlignment=VerticalAlignment.Stretch;panel.CornerRadius=new CornerRadius(0);}
        // WPF Window rejects ClipToBounds. Clip only its content.
        panel.ClipToBounds=true;
        Content=panel;panel.Visibility=Visibility.Hidden;
        SourceInitialized+=(_,_)=>
        {
            var hwnd=new WindowInteropHelper(this).Handle;
            Native.SetWindowLongPtr(hwnd,-20,Native.GetWindowLongPtr(hwnd,-20)|Transparent|ToolWindow|NoActivate);
        };
    }
    // Per-pixel transparent WPF windows use UpdateLayeredWindow, which can
    // conflict with WDA_EXCLUDEFROMCAPTURE. Try the original look first, then
    // use a regular WPF HWND with Win32 constant-alpha layering for click-through.
    // Never mark an unverified HWND as excluded or feed it back into OCR.
    internal static Overlay Create(Profile profile,bool replaceOriginal,bool automatic=false,bool forceFallback=false)
    {
        Overlay Open(bool fallback)
        {
            var window=new Overlay(profile,replaceOriginal,automatic,fallback){Width=1,Height=1};
            try{
                window.Show();window.UpdateLayout();
                window.ConfigureExclusion();
                if(fallback)window.Hide();
                return window;
            }catch{window.Close();throw;}
        }
        var first=Open(forceFallback);
        if(forceFallback||(!replaceOriginal&&!automatic)||first.ExcludedFromCapture)return first;
        Trace.WriteLine($"GameLingo layered overlay exclusion failed: Win32 {first.ExclusionError}; trying constant-alpha HWND.");
        first.Close();
        return Open(true);
    }
    [StructLayout(LayoutKind.Sequential)] private struct StyleChange { public uint Old,New; }
    private static nint KeepClickThroughStyle(nint hwnd,int message,nint wParam,nint lParam,ref bool handled)
    {
        if(message==0x007C&&wParam==new nint(-20)&&lParam!=0){
            var style=Marshal.PtrToStructure<StyleChange>(lParam);
            style.New|=Layered|Transparent|ToolWindow|NoActivate;
            Marshal.StructureToPtr(style,lParam,false);
        }
        return 0;
    }
    private void ConfigureExclusion()
    {
        var hwnd=new WindowInteropHelper(this).Handle;
        ExcludedFromCapture=false;ExclusionError=0;
        // Set affinity while the fallback is still an ordinary WPF window.
        bool set=Native.SetWindowDisplayAffinity(hwnd,ExcludeAffinity);
        if(!set)ExclusionError=Marshal.GetLastWin32Error();
        if(opaqueFallback){
            HwndSource.FromHwnd(hwnd).AddHook(KeepClickThroughStyle);
            Native.SetWindowLongPtr(hwnd,-20,Native.GetWindowLongPtr(hwnd,-20)|Layered|Transparent|ToolWindow|NoActivate);
            if(!Native.SetLayeredWindowAttributes(hwnd,0,255,2)){
                ExclusionError=Marshal.GetLastWin32Error();return;
            }
            // WPF is not using UpdateLayeredWindow in this variant.
            if(!set){set=Native.SetWindowDisplayAffinity(hwnd,ExcludeAffinity);if(!set)ExclusionError=Marshal.GetLastWin32Error();}
        }
        if(!set)return;
        if(!Native.GetWindowDisplayAffinity(hwnd,out uint affinity)){ExclusionError=Marshal.GetLastWin32Error();return;}
        ExcludedFromCapture=affinity==ExcludeAffinity;
        if(ExcludedFromCapture)ExclusionError=0;
        Trace.WriteLine($"GameLingo overlay: fallback={opaqueFallback}; excluded={ExcludedFromCapture}; Win32={ExclusionError}");
    }
    // Real WPF regression test: instantiate every overlay variant, attach it to
    // a native window, exercise render and hide, and close it on the UI thread.
    internal static void RunOverlaySmoke()
    {
        foreach(bool automatic in new[]{false,true})
        foreach(bool replace in new[]{false,true})
        foreach(bool fallback in new[]{false,true}){
            var overlay=Create(new Profile(),replace,automatic,forceFallback:fallback);
            try{
                if((automatic||replace||fallback)&&!overlay.ExcludedFromCapture)
                    throw new InvalidOperationException($"Overlay exclusion unavailable: fallback={fallback}; Win32={overlay.ExclusionError}");
                var bounds=new Rectangle(24,24,240,64);
                if(automatic&&replace){
                    var patch=new BackgroundPatch(2,2,new byte[]{0,0,0,255,0,0,0,255,0,0,0,255,0,0,0,255},0,0xFFFFFF);
                    overlay.RenderAutomatic("Test caption",bounds,patch);
                }else overlay.Render("Test caption",bounds);
                overlay.UpdateLayout();
                if(overlay.panel.Visibility!=Visibility.Visible||overlay.text.Text!="Test caption"||!overlay.panel.ClipToBounds)
                    throw new InvalidOperationException("Overlay did not render.");
                if(automatic?overlay.panel.Child is not Viewbox view||!ReferenceEquals(view.Child,overlay.text):!ReferenceEquals(overlay.panel.Child,overlay.text))
                    throw new InvalidOperationException("Overlay content has an invalid parent.");
                overlay.Render("",Rectangle.Empty);
                if(overlay.panel.Visibility!=Visibility.Hidden)throw new InvalidOperationException("Overlay did not hide.");
            }finally{overlay.Close();}
        }
        RunCaptureExclusionSmoke();
    }
    // Real desktop pixels, not a RenderTargetBitmap of our own visual tree.
    // Two colors behind the overlay verify that DXGI sees the changing source
    // rather than the translated caption, black masking, or a stale frame.
    private static void RunCaptureExclusionSmoke()
    {
        var screen=System.Windows.Forms.Screen.PrimaryScreen?.Bounds??Rectangle.Empty;
        if(screen.Width<320||screen.Height<200)throw new InvalidOperationException("No usable display for overlay capture smoke.");
        var bounds=new Rectangle(screen.Left+32,screen.Top+32,240,96);
        var source=new Window{WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,Topmost=true,
            ShowActivated=false,ShowInTaskbar=false,Width=1,Height=1};
        var sw=System.Diagnostics.Stopwatch.StartNew();
        var report=new System.Text.StringBuilder();
        void Paint(System.Windows.Media.Color color){
            source.Background=new SolidColorBrush(color);
            source.UpdateLayout();
            source.Dispatcher.Invoke(()=>{},System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            Native.DwmFlush();
        }
        bool Matches(Bitmap frame,System.Windows.Media.Color color){
            foreach(var point in new[]{new System.Drawing.Point(12,12),new System.Drawing.Point(frame.Width/2,frame.Height/2),new System.Drawing.Point(frame.Width-12,frame.Height-12)}){
                var pixel=frame.GetPixel(point.X,point.Y);
                if(Math.Abs(pixel.R-color.R)>8||Math.Abs(pixel.G-color.G)>8||Math.Abs(pixel.B-color.B)>8)return false;
            }
            return true;
        }
        void WaitForColor(DesktopGpuCapture capture,System.Windows.Media.Color color,string stage){
            for(int attempt=0;attempt<40;attempt++){
                source.Dispatcher.Invoke(()=>{},System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                Native.DwmFlush();
                using var frame=capture.Read(bounds);
                if(frame!=null&&Matches(frame,color)){report.AppendLine("PASS "+stage);return;}
                System.Threading.Thread.Sleep(35);
            }
            throw new InvalidOperationException("DXGI did not see the original pixels: "+stage);
        }
        try{
            source.Show();Native.Place(source,bounds);
            var first=System.Windows.Media.Color.FromRgb(32,192,64);
            var second=System.Windows.Media.Color.FromRgb(48,96,224);
            Paint(first);
            DesktopGpuCapture capture;
            try{capture=new DesktopGpuCapture(bounds);}
            catch(Exception ex){
                report.AppendLine("NOT RUN: DXGI unavailable on this test host: "+ex.GetType().Name+" "+ex.Message);
                return;
            }
            using(capture){
                WaitForColor(capture,first,"baseline");
                foreach(bool fallback in new[]{false,true})
                foreach(bool automatic in new[]{false,true}){
                    var overlay=Create(new Profile(),true,automatic,forceFallback:fallback);
                    try{
                        if(!overlay.ExcludedFromCapture)throw new InvalidOperationException("Overlay affinity not established.");
                        overlay.Render("Overlay smoke",bounds);overlay.UpdateLayout();
                        overlay.Dispatcher.Invoke(()=>{},System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                        Paint(second);
                        WaitForColor(capture,second,$"changing source under overlay (automatic={automatic}, fallback={fallback})");
                        overlay.Render("",Rectangle.Empty);
                        Paint(first);
                        WaitForColor(capture,first,"overlay cleared");
                    }finally{overlay.Close();}
                }
            }
        }finally{
            source.Close();report.AppendLine($"Elapsed {sw.ElapsedMilliseconds} ms");
            System.IO.File.WriteAllText("GameLingo-Overlay-Capture.txt",report.ToString());
        }
    }
    public void RenderAutomatic(string value,Rectangle r,BackgroundPatch patch)
    {
        if(!ReferenceEquals(lastPatch,patch)&&(lastPatch==null||lastPatch.Width!=patch.Width||lastPatch.Height!=patch.Height||lastPatch.InkRgb!=patch.InkRgb||lastPatch.BackgroundRgb!=patch.BackgroundRgb||!System.Linq.Enumerable.SequenceEqual(lastPatch.Bgra,patch.Bgra))){
            var bitmap=System.Windows.Media.Imaging.BitmapSource.Create(patch.Width,patch.Height,96,96,PixelFormats.Bgra32,null,patch.Bgra,patch.Width*4);bitmap.Freeze();
            panel.Background=new ImageBrush(bitmap){Stretch=Stretch.Fill};
            int ink=patch.InkRgb;text.Foreground=new SolidColorBrush(System.Windows.Media.Color.FromRgb((byte)(ink>>16),(byte)(ink>>8),(byte)ink));
            lastPatch=patch;
        }
        Render(value,r);
    }
    public void Render(string value,Rectangle r)
    {
        if(string.IsNullOrWhiteSpace(value)){
            if(panel.Visibility!=Visibility.Hidden)panel.Visibility=Visibility.Hidden;
            if(opaqueFallback&&IsVisible)Hide();
            return;
        }
        if(text.Text!=value)text.Text=value;
        if(panel.Visibility!=Visibility.Visible)panel.Visibility=Visibility.Visible;
        bool show=opaqueFallback&&!IsVisible;
        if(show)Show();
        if(show||lastBounds!=r){Native.Place(this,r);lastBounds=r;}
        // WPF can change HWND styles when showing a previously hidden window.
        // Confirm that both exclusion and click-through survived the transition.
        if(show){
            var hwnd=new WindowInteropHelper(this).Handle;
            if(!Native.GetWindowDisplayAffinity(hwnd,out uint affinity)||affinity!=ExcludeAffinity||
                (Native.GetWindowLongPtr(hwnd,-20)&(Layered|Transparent))!=(Layered|Transparent)){
                Hide();ExcludedFromCapture=false;
                throw new InvalidOperationException("Overlay exclusion was lost when showing the window.");
            }
        }
    }
}

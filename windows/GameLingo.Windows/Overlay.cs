using System;
using System.Drawing;
using System.Linq;
using System.Collections.Generic;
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
    public bool ExcludedFromCapture {get;private set;}
    public int ExclusionError {get;private set;}
    private const uint ExcludeAffinity=0x11;
    public Overlay(Profile profile,bool replaceOriginal,bool automatic=false)
    {
        WindowStyle=WindowStyle.None; ResizeMode=ResizeMode.NoResize; AllowsTransparency=true;
        Background=System.Windows.Media.Brushes.Transparent; Topmost=true; ShowActivated=false; ShowInTaskbar=false;
        text=new TextBlock{TextWrapping=TextWrapping.Wrap,TextAlignment=TextAlignment.Center,
            VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center,
            FontWeight=FontWeights.SemiBold,FontSize=profile.FontSize,
            Foreground=(Brush)new System.Windows.Media.BrushConverter().ConvertFromString(profile.Foreground)!};
        panel=new Border{Background=(Brush)new System.Windows.Media.BrushConverter().ConvertFromString(profile.Background)!,
            CornerRadius=new CornerRadius(8),Padding=new Thickness(8),VerticalAlignment=VerticalAlignment.Center};
        if(replaceOriginal){panel.Background=new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0,0,0));panel.VerticalAlignment=VerticalAlignment.Stretch;panel.CornerRadius=new CornerRadius(0);}
        if(automatic){panel.Padding=new Thickness(0);panel.Child=new Viewbox{Stretch=Stretch.Uniform,StretchDirection=StretchDirection.DownOnly,Child=text};text.TextWrapping=TextWrapping.NoWrap;}
        else panel.Child=text;
        // WPF Window rejects ClipToBounds. Clip only its content.
        panel.ClipToBounds=true;
        Content=panel;panel.Visibility=Visibility.Hidden;
        SourceInitialized+=(_,_)=>
        {
            var hwnd=new WindowInteropHelper(this).Handle;
            Native.SetWindowLongPtr(hwnd,-20,Native.GetWindowLongPtr(hwnd,-20)|0x20|0x80|0x08000000);
            // Affinity is attempted again after Show, when the HWND is composed.
            ConfigureExclusion();
        };
    }
    internal static Overlay Create(Profile profile,bool replaceOriginal,bool automatic=false)
    {
        var window=new Overlay(profile,replaceOriginal,automatic){Width=1,Height=1};
        try{window.Show();window.UpdateLayout();window.ConfigureExclusion();return window;}
        catch{window.Close();throw;}
    }
    private void ConfigureExclusion()
    {
        var hwnd=new WindowInteropHelper(this).Handle;
        ExcludedFromCapture=false;ExclusionError=0;
        if(!Native.SetWindowDisplayAffinity(hwnd,ExcludeAffinity)){ExclusionError=Marshal.GetLastWin32Error();return;}
        if(!Native.GetWindowDisplayAffinity(hwnd,out uint affinity)){ExclusionError=Marshal.GetLastWin32Error();return;}
        ExcludedFromCapture=affinity==ExcludeAffinity;
    }
    // Called on the UI thread, only for the fallback capture path. Hide real
    // intersecting HWNDs, synchronize DWM, copy fresh desktop pixels, restore
    // the same captions and bounds before doing OCR on the worker thread.
    internal static Bitmap CaptureClean(IEnumerable<Overlay> windows,Rectangle bounds)
    {
        var hidden=new List<Overlay>();
        try{
            foreach(var window in windows){
                if(!window.IsVisible||window.panel.Visibility!=Visibility.Visible||!window.lastBounds.IntersectsWith(bounds))continue;
                hidden.Add(window);
                window.Hide();
                if(Native.IsWindowVisible(new WindowInteropHelper(window).Handle))
                    throw new InvalidOperationException("Overlay could not be hidden for capture.");
            }
            if(hidden.Count>0)Marshal.ThrowExceptionForHR(Native.DwmFlush());
            return Capture.ReadGdi(bounds);
        }finally{
            foreach(var window in hidden){
                window.Show();Native.Place(window,window.lastBounds);
            }
        }
    }
    // Real WPF regression test: instantiate every overlay variant, attach it to
    // a native window, exercise render and hide, and close it on the UI thread.
    internal static void RunOverlaySmoke()
    {
        foreach(bool automatic in new[]{false,true})
        foreach(bool replace in new[]{false,true}){
            var overlay=Create(new Profile(),replace,automatic);
            try{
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
        RunCaptureFallbackSmoke();
    }
    private static void RunCaptureFallbackSmoke()
    {
        var screen=System.Windows.Forms.Screen.PrimaryScreen?.Bounds??Rectangle.Empty;
        if(screen.Width<320||screen.Height<200)throw new InvalidOperationException("No usable display for overlay capture smoke.");
        var bounds=new Rectangle(screen.Left+32,screen.Top+32,240,96);
        var source=new Window{WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,Topmost=true,
            ShowActivated=false,ShowInTaskbar=false,Width=1,Height=1};
        var report=new System.Text.StringBuilder();
        void Paint(System.Windows.Media.Color color){
            source.Background=new SolidColorBrush(color);
            source.UpdateLayout();source.Dispatcher.Invoke(()=>{},System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            Marshal.ThrowExceptionForHR(Native.DwmFlush());
        }
        bool Matches(Bitmap frame,System.Windows.Media.Color color){
            foreach(var point in new[]{new System.Drawing.Point(12,12),new System.Drawing.Point(frame.Width/2,frame.Height/2),new System.Drawing.Point(frame.Width-12,frame.Height-12)}){
                var pixel=frame.GetPixel(point.X,point.Y);
                if(Math.Abs(pixel.R-color.R)>8||Math.Abs(pixel.G-color.G)>8||Math.Abs(pixel.B-color.B)>8)return false;
            }
            return true;
        }
        void WaitForColor(Func<Bitmap> read,System.Windows.Media.Color color,string stage){
            for(int attempt=0;attempt<20;attempt++){
                source.Dispatcher.Invoke(()=>{},System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                Marshal.ThrowExceptionForHR(Native.DwmFlush());
                using var frame=read();
                if(Matches(frame,color)){report.AppendLine("PASS "+stage);return;}
                System.Threading.Thread.Sleep(35);
            }
            throw new InvalidOperationException("Capture did not see original pixels: "+stage);
        }
        try{
            source.Show();Native.Place(source,bounds);
            var first=System.Windows.Media.Color.FromRgb(32,192,64);
            var second=System.Windows.Media.Color.FromRgb(48,96,224);
            Paint(first);WaitForColor(()=>Capture.ReadGdi(bounds),first,"baseline");
            foreach(bool automatic in new[]{false,true}){
                var overlay=Create(new Profile(),true,automatic);
                try{
                    // Force the fallback regardless of affinity support on the runner.
                    Native.SetWindowDisplayAffinity(new WindowInteropHelper(overlay).Handle,0);
                    overlay.ExcludedFromCapture=false;
                    overlay.Render("Overlay smoke",bounds);overlay.UpdateLayout();
                    Paint(second);
                    WaitForColor(()=>CaptureClean(new[]{overlay},bounds),second,$"hidden overlay fresh capture (automatic={automatic})");
                    if(!overlay.IsVisible||!Native.IsWindowVisible(new WindowInteropHelper(overlay).Handle)||overlay.panel.Visibility!=Visibility.Visible)
                        throw new InvalidOperationException("Overlay not restored after fallback capture.");
                    overlay.Render("",Rectangle.Empty);
                    Paint(first);WaitForColor(()=>Capture.ReadGdi(bounds),first,"overlay cleared");
                }finally{overlay.Close();}
            }
        }finally{source.Close();System.IO.File.WriteAllText("GameLingo-Overlay-Capture.txt",report.ToString());}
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
        if(string.IsNullOrWhiteSpace(value)){if(panel.Visibility!=Visibility.Hidden)panel.Visibility=Visibility.Hidden;return;}
        if(text.Text!=value)text.Text=value;
        if(panel.Visibility!=Visibility.Visible)panel.Visibility=Visibility.Visible;
        if(lastBounds!=r){Native.Place(this,r);lastBounds=r;}
    }
}

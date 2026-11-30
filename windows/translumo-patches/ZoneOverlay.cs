// GameLingo additions to the pinned Translumo application.
using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GameLingo.Core;
using Translumo.Configuration;

namespace Translumo.GameLingo;

internal sealed class ZoneOverlay : Window
{
    private readonly Border panel;
    private readonly TextBlock caption;
    private readonly ScreenRect bounds;
    private readonly bool automatic;
    private readonly double preferredFont;
    private readonly ScreenRect textBounds;
    public ScreenRect PixelBounds=>bounds;
    public bool Excluded {get;private set;}
    internal bool HasVisibleCaption=>panel.Visibility==Visibility.Visible&&!string.IsNullOrWhiteSpace(caption.Text);
    [DllImport("user32.dll")] private static extern bool SetWindowDisplayAffinity(IntPtr hwnd,uint affinity);
    [DllImport("user32.dll")] private static extern bool GetWindowDisplayAffinity(IntPtr hwnd,out uint affinity);
    [DllImport("user32.dll",EntryPoint="GetWindowLongPtrW")] private static extern IntPtr GetStyle(IntPtr hwnd,int index);
    [DllImport("user32.dll",EntryPoint="SetWindowLongPtrW")] private static extern IntPtr SetStyle(IntPtr hwnd,int index,IntPtr style);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hwnd,IntPtr after,int x,int y,int w,int h,uint flags);
    public ZoneOverlay(ScreenZone zone,ChatWindowConfiguration config,int? rgb=null,BackgroundPatch patch=null,ScreenRect textArea=null)
    {
        bounds=zone.EffectiveOutput;
        automatic=textArea!=null;
        textBounds=textArea??bounds;
        preferredFont=Math.Clamp(config.FontSize,10,200);
        WindowStyle=WindowStyle.None;AllowsTransparency=true;Background=Brushes.Transparent;
        Topmost=true;ShowActivated=false;ShowInTaskbar=false;ResizeMode=ResizeMode.NoResize;
        Width=1;Height=1;
        caption=new TextBlock{Foreground=new SolidColorBrush(config.FontColor),FontSize=Math.Clamp(config.FontSize,10,200),
            FontWeight=config.FontBold?FontWeights.Bold:FontWeights.Normal,TextAlignment=config.TextAlignment,
            TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center};
        var background=new SolidColorBrush(rgb.HasValue?Color.FromRgb((byte)(rgb.Value>>16),(byte)(rgb.Value>>8),(byte)rgb.Value):config.BackgroundColor){Opacity=zone.ReplaceOriginal?1:Math.Clamp(config.BackgroundOpacity,0,1)};
        if(rgb.HasValue){caption.Foreground=new SolidColorBrush((((rgb.Value>>16)&255)*.299+((rgb.Value>>8)&255)*.587+(rgb.Value&255)*.114)>140?Colors.Black:Colors.White);caption.FontSize=Math.Min(caption.FontSize,Math.Max(8,bounds.Height*.55));}
        panel=new Border{Background=background,Padding=new Thickness(rgb.HasValue?1:4),Child=caption,ClipToBounds=true,
            VerticalAlignment=zone.ReplaceOriginal?VerticalAlignment.Stretch:VerticalAlignment.Center,Visibility=Visibility.Hidden};
        Content=panel;
        if(automatic){
            caption.TextAlignment=TextAlignment.Center;
            caption.FontWeight=config.FontBold?FontWeights.Bold:FontWeights.Normal;
            if(patch!=null)UpdateBackground(patch);
        }
        SourceInitialized+=(_,_)=>{
            var h=new WindowInteropHelper(this).Handle;
            SetStyle(h,-20,new IntPtr(GetStyle(h,-20).ToInt64()|0x20|0x80|0x08000000));
            Excluded=SetWindowDisplayAffinity(h,0x11)&&GetWindowDisplayAffinity(h,out var affinity)&&affinity==0x11;
        };
    }
    private static Color Rgb(int c)=>Color.FromRgb((byte)(c>>16),(byte)(c>>8),(byte)c);
    public void UpdateBackground(BackgroundPatch patch)
    {
        if(!automatic||patch==null)return;
        caption.Foreground=new SolidColorBrush(Rgb(patch.InkRgb));
        if(patch.Width>0&&patch.Height>0){
            var image=BitmapSource.Create(patch.Width,patch.Height,96,96,PixelFormats.Bgra32,null,patch.Bgra,patch.Width*4);
            image.Freeze();
            var brush=new ImageBrush(image){Stretch=Stretch.Fill};
            brush.Freeze();panel.Background=brush;
        }else panel.Background=new SolidColorBrush(Rgb(patch.BackgroundRgb));
    }
    private void FitAutomaticText()
    {
        if(!automatic)return;
        var dpi=VisualTreeHelper.GetDpi(this);
        double width=Math.Max(1,textBounds.Width/dpi.DpiScaleX-2);
        double height=Math.Max(1,textBounds.Height/dpi.DpiScaleY-2);
        panel.Padding=new Thickness(
            Math.Max(0,(textBounds.X-bounds.X)/dpi.DpiScaleX)+1,
            Math.Max(0,(textBounds.Y-bounds.Y)/dpi.DpiScaleY)+1,
            Math.Max(0,(bounds.X+bounds.Width-textBounds.X-textBounds.Width)/dpi.DpiScaleX)+1,
            Math.Max(0,(bounds.Y+bounds.Height-textBounds.Y-textBounds.Height)/dpi.DpiScaleY)+1);
        double size=Math.Min(preferredFont,Math.Max(5,height*.8));
        caption.FontSize=size;
        while(size>5){
            caption.Measure(new Size(width,double.PositiveInfinity));
            if(caption.DesiredSize.Height<=height&&caption.DesiredSize.Width<=width+0.5)break;
            size=Math.Max(5,size-1);caption.FontSize=size;
        }
    }
    public void Render(string text)
    {
        if(string.IsNullOrWhiteSpace(text)){panel.Visibility=Visibility.Hidden;return;}
        caption.Text=text;
        if(panel.Visibility!=Visibility.Visible){
            if(!SetWindowPos(new WindowInteropHelper(this).Handle,new IntPtr(-1),bounds.X,bounds.Y,bounds.Width,bounds.Height,0x0010|0x0040))
                throw new InvalidOperationException(UiText.T("Unable to position subtitle overlay.","Nelze umístit překryv titulků."));
            panel.Visibility=Visibility.Visible;
        }
        FitAutomaticText();
    }
}

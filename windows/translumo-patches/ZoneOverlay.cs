// GameLingo additions to the pinned Translumo application.
using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using GameLingo.Core;
using Translumo.Configuration;

namespace Translumo.GameLingo;

internal sealed class ZoneOverlay : Window
{
    private readonly Border panel;
    private readonly TextBlock caption;
    private readonly ScreenRect bounds;
    public bool Excluded {get;private set;}
    [DllImport("user32.dll")] private static extern bool SetWindowDisplayAffinity(IntPtr hwnd,uint affinity);
    [DllImport("user32.dll")] private static extern bool GetWindowDisplayAffinity(IntPtr hwnd,out uint affinity);
    [DllImport("user32.dll",EntryPoint="GetWindowLongPtrW")] private static extern IntPtr GetStyle(IntPtr hwnd,int index);
    [DllImport("user32.dll",EntryPoint="SetWindowLongPtrW")] private static extern IntPtr SetStyle(IntPtr hwnd,int index,IntPtr style);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hwnd,IntPtr after,int x,int y,int w,int h,uint flags);
    public ZoneOverlay(ScreenZone zone,ChatWindowConfiguration config,int? rgb=null)
    {
        bounds=zone.EffectiveOutput;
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
        SourceInitialized+=(_,_)=>{
            var h=new WindowInteropHelper(this).Handle;
            SetStyle(h,-20,new IntPtr(GetStyle(h,-20).ToInt64()|0x20|0x80|0x08000000));
            Excluded=SetWindowDisplayAffinity(h,0x11)&&GetWindowDisplayAffinity(h,out var affinity)&&affinity==0x11;
        };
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
    }
}

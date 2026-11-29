using System;
using System.Drawing;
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
    public bool ExcludedFromCapture {get;private set;}
    public Overlay(Profile profile,bool replacesOriginal=false)
    {
        WindowStyle=WindowStyle.None; ResizeMode=ResizeMode.NoResize; AllowsTransparency=true;
        Background=System.Windows.Media.Brushes.Transparent; Topmost=true; ShowActivated=false; ShowInTaskbar=false;
        text=new TextBlock{TextWrapping=TextWrapping.Wrap,TextAlignment=TextAlignment.Center,
            VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center,
            FontWeight=FontWeights.SemiBold,FontSize=profile.FontSize,
            Foreground=(Brush)new System.Windows.Media.BrushConverter().ConvertFromString(profile.Foreground)!};
        var background=(Brush)new System.Windows.Media.BrushConverter().ConvertFromString(profile.Background)!;
        if(replacesOriginal&&background is SolidColorBrush solid)
            background=new SolidColorBrush(System.Windows.Media.Color.FromRgb(solid.Color.R,solid.Color.G,solid.Color.B));
        panel=new Border{Background=background,ClipToBounds=true,
            CornerRadius=new CornerRadius(replacesOriginal?0:8),Padding=new Thickness(replacesOriginal?2:8),Child=text,
            VerticalAlignment=replacesOriginal?VerticalAlignment.Stretch:VerticalAlignment.Center};
        Content=panel;panel.Visibility=Visibility.Hidden;
        SourceInitialized+=(_,_)=>
        {
            var hwnd=new WindowInteropHelper(this).Handle;
            Native.SetWindowLongPtr(hwnd,-20,Native.GetWindowLongPtr(hwnd,-20)|0x20|0x80|0x08000000);
            ExcludedFromCapture=OperatingSystem.IsWindowsVersionAtLeast(10,0,19041)&&Native.SetWindowDisplayAffinity(hwnd,0x11);
        };
    }
    public void Render(string value,Rectangle r)
    {
        if(string.IsNullOrWhiteSpace(value)){panel.Visibility=Visibility.Hidden;return;}
        if(text.Text!=value)text.Text=value;
        if(panel.Visibility!=Visibility.Visible)panel.Visibility=Visibility.Visible;
        if(lastBounds!=r){Native.Place(this,r);lastBounds=r;}
    }
}

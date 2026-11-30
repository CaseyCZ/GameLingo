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
    private BackgroundPatch? lastPatch;
    public bool ExcludedFromCapture {get;private set;}
    internal string LiveTestVisibleText=>panel.Visibility==Visibility.Visible?text.Text:"";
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
            ExcludedFromCapture=Native.SetWindowDisplayAffinity(hwnd,0x11)&&Native.GetWindowDisplayAffinity(hwnd,out uint affinity)&&affinity==0x11;
        };
    }
    // Real WPF regression test: instantiate every overlay variant, attach it to
    // a native window, exercise render and hide, and close it on the UI thread.
    internal static void RunOverlaySmoke()
    {
        foreach(bool automatic in new[]{false,true})
        foreach(bool replace in new[]{false,true}){
            var overlay=new Overlay(new Profile(),replace,automatic){Width=1,Height=1};
            try{
                overlay.Show();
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

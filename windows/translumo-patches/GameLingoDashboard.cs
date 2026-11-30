using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using GameLingo.Core;
using Translumo.Processing;
namespace Translumo.GameLingo;
internal static class GameLingoDashboard
{
    private static SolidColorBrush Brush(string hex)=>(SolidColorBrush)new BrushConverter().ConvertFromString(hex);
    internal static Style TextStyle(){
        var s=new Style(typeof(TextBlock));
        s.Setters.Add(new Setter(TextBlock.ForegroundProperty,Brush("#EDF2FF")));
        s.Setters.Add(new Setter(TextBlock.TextWrappingProperty,TextWrapping.Wrap));return s;
    }
    internal static Style ButtonStyle(){
        var s=new Style(typeof(Button));
        s.Setters.Add(new Setter(Control.BackgroundProperty,Brush("#37316C")));
        s.Setters.Add(new Setter(Control.ForegroundProperty,Brush("#FFFFFF")));
        s.Setters.Add(new Setter(Control.PaddingProperty,new Thickness(14,9,14,9)));
        s.Setters.Add(new Setter(Control.BorderBrushProperty,Brush("#665AD6")));
        s.Setters.Add(new Setter(Control.BorderThicknessProperty,new Thickness(1)));return s;
    }
    private static TextBlock Text(string value,double size=14,bool bold=false)=>new(){Text=value,FontSize=size,FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,Foreground=Brush("#EDF2FF"),TextWrapping=TextWrapping.Wrap};
    private static Border Card(UIElement content)=>new(){Background=Brush("#18243C"),BorderBrush=Brush("#2D3C60"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(12),Padding=new Thickness(20),Margin=new Thickness(0,0,0,12),Child=content};
    internal static FrameworkElement Create(IProcessingService service,ZoneSettings settings)
    {
        var root=new StackPanel();
        root.Resources[typeof(Button)]=ButtonStyle();
        var title=Text(UiText.T("Game translation","Překlad her"),30,true);root.Children.Add(title);
        var desc=Text(UiText.T("Live game subtitles · local OCR","Herní titulky v reálném čase · lokální OCR"));desc.Foreground=Brush("#B6C4E3");desc.Margin=new Thickness(0,6,0,22);root.Children.Add(desc);
        var controls=new StackPanel();
        controls.Children.Add(Text(UiText.T("Translation mode","Režim překladu"),18,true));
        var current=Text("");current.Margin=new Thickness(0,12,0,8);controls.Children.Add(current);
        var help=Text(UiText.T("Choose and save the mode, source and OCR regions in OCR regions. Focus the selected game and use the configured hotkey.","Vyberte a uložte režim, zdroj a oblasti v sekci Oblasti OCR. Poté aktivujte vybranou hru a použijte nastavenou klávesovou zkratku."));
        help.Foreground=Brush("#A9B7D9");controls.Children.Add(help);
        var toggle=new Button{Margin=new Thickness(0,18,0,0),Height=50,FontSize=17,FontWeight=FontWeights.SemiBold,Background=Brush("#6557DB")};
        controls.Children.Add(toggle);root.Children.Add(Card(controls));
        var state=Text("",18,true);var metrics=Text("");metrics.Margin=new Thickness(0,8,0,0);
        var status=new StackPanel();status.Children.Add(Text(UiText.T("Translation status","Stav překladu"),18,true));status.Children.Add(state);status.Children.Add(metrics);root.Children.Add(Card(status));
        var tools=new StackPanel();tools.Children.Add(Text(UiText.T("Processing","Zpracování"),18,true));
        tools.Children.Add(Text(UiText.T("Windows OCR · Google online translation","Windows OCR · online překlad Google")));
        tools.Children.Add(Text(UiText.T("No screen images are uploaded by the automatic mode.","Automatický režim neodesílá snímky obrazovky.")));
        root.Children.Add(Card(tools));
        bool starting=false;
        void Refresh(){
            var p=settings.Snapshot();
            current.Text=p.Mode switch{1=>UiText.T("Automatic · Windows Graphics Capture","Automatický · Windows Graphics Capture"),2=>UiText.T("Manual zones","Ruční zóny")+" · "+p.Zones.Count,_=>UiText.T("Original Translumo","Původní Translumo")};
            if(p.Mode==1)current.Text+=" / "+p.Stability;
            state.Text=service.IsStarted?UiText.T("Running","Aktivní"):UiText.T("Stopped","Zastaveno");
            state.Foreground=Brush(service.IsStarted?"#79E6BC":"#B6C4E3");
            toggle.Content=service.IsStarted?UiText.T("Stop translation","Zastavit překlad"):UiText.T("Start translation","Spustit překlad");
            toggle.IsEnabled=!starting;
            var d=settings.Diagnostics;
            metrics.Text=p.Mode==1?UiText.T("Visible blocks: ","Viditelné bloky: ")+d.Visible+"  ·  OCR: "+d.OcrReads+"  ·  "+d.WorkMs+" ms":"";
        }
        toggle.Click+=async (_,_)=>{
            if(starting)return;
            if(service.IsStarted){service.StopProcessing();Refresh();return;}
            var owner=Window.GetWindow(root);
            if(owner==null)return;
            starting=true;Refresh();
            owner.WindowState=WindowState.Minimized;
            try{
                // Release focus to the game first. No forced foreground or background capture.
                await System.Threading.Tasks.Task.Delay(600);
                if(!service.IsStarted)service.StartProcessing();
            }catch(Exception ex){MessageBox.Show(ex.Message,"GameLingo");}
            finally{starting=false;Refresh();}
        };
        var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(500)};
        timer.Tick+=(_,_)=>Refresh();
        root.Loaded+=(_,_)=>{Refresh();timer.Start();};root.Unloaded+=(_,_)=>timer.Stop();
        return new ScrollViewer{VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,Content=root};
    }
}

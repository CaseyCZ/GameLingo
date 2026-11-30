using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using System.Windows.Markup;
using System.Windows.Data;
using System.Globalization;
using GameLingo.Core;
using Translumo.Infrastructure.Language;
using Translumo.MVVM.Views;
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
    internal static Style ButtonStyle()=> (Style)XamlReader.Parse("""
        <Style xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="Button">
          <Setter Property="Background" Value="#242D50"/><Setter Property="Foreground" Value="#EDF2FF"/>
          <Setter Property="BorderBrush" Value="#485781"/><Setter Property="BorderThickness" Value="1"/>
          <Setter Property="Padding" Value="12,9"/><Setter Property="MinHeight" Value="36"/>
          <Setter Property="Template"><Setter.Value><ControlTemplate TargetType="Button">
            <Border x:Name="Surface" Background="{TemplateBinding Background}" BorderBrush="{TemplateBinding BorderBrush}" BorderThickness="{TemplateBinding BorderThickness}" CornerRadius="8" Padding="{TemplateBinding Padding}">
              <ContentPresenter HorizontalAlignment="{TemplateBinding HorizontalContentAlignment}" VerticalAlignment="Center" RecognizesAccessKey="True"/>
            </Border><ControlTemplate.Triggers>
              <Trigger Property="IsMouseOver" Value="True"><Setter TargetName="Surface" Property="BorderBrush" Value="#A99CFF"/><Setter TargetName="Surface" Property="Background" Value="#403675"/></Trigger>
              <Trigger Property="IsPressed" Value="True"><Setter TargetName="Surface" Property="Background" Value="#302858"/></Trigger>
              <Trigger Property="IsKeyboardFocused" Value="True"><Setter TargetName="Surface" Property="BorderBrush" Value="#C5BBFF"/><Setter TargetName="Surface" Property="BorderThickness" Value="2"/></Trigger>
              <Trigger Property="IsEnabled" Value="False"><Setter TargetName="Surface" Property="Opacity" Value="0.45"/></Trigger>
            </ControlTemplate.Triggers>
          </ControlTemplate></Setter.Value></Setter>
        </Style>
        """);
    internal static Style ComboStyle()=> (Style)XamlReader.Parse("""
        <Style xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="ComboBox">
          <Setter Property="Foreground" Value="#EDF2FF"/><Setter Property="Background" Value="#111C31"/><Setter Property="BorderBrush" Value="#384A70"/>
          <Setter Property="BorderThickness" Value="1"/><Setter Property="MinHeight" Value="38"/><Setter Property="Padding" Value="10,7"/>
          <Setter Property="ItemContainerStyle"><Setter.Value><Style TargetType="ComboBoxItem">
            <Setter Property="Foreground" Value="#EDF2FF"/><Setter Property="Padding" Value="10,8"/><Setter Property="HorizontalContentAlignment" Value="Stretch"/>
            <Setter Property="Template"><Setter.Value><ControlTemplate TargetType="ComboBoxItem">
              <Border x:Name="Item" Padding="{TemplateBinding Padding}" Background="Transparent" CornerRadius="4"><ContentPresenter/></Border>
              <ControlTemplate.Triggers><Trigger Property="IsHighlighted" Value="True"><Setter TargetName="Item" Property="Background" Value="#39356C"/></Trigger>
              <Trigger Property="IsSelected" Value="True"><Setter TargetName="Item" Property="Background" Value="#4D4291"/></Trigger></ControlTemplate.Triggers>
            </ControlTemplate></Setter.Value></Setter>
          </Style></Setter.Value></Setter>
          <Setter Property="Template"><Setter.Value><ControlTemplate TargetType="ComboBox">
            <Grid><ToggleButton x:Name="Toggle" Focusable="False" ClickMode="Press" IsChecked="{Binding IsDropDownOpen,RelativeSource={RelativeSource TemplatedParent},Mode=TwoWay}">
              <ToggleButton.Template><ControlTemplate TargetType="ToggleButton">
                <Border Background="#111C31" BorderBrush="#384A70" BorderThickness="1" CornerRadius="7"><Path Data="M 0 0 L 5 5 L 10 0" Stroke="#A9B7D9" StrokeThickness="1.5" HorizontalAlignment="Right" VerticalAlignment="Center" Margin="0,0,12,0"/></Border>
              </ControlTemplate></ToggleButton.Template>
            </ToggleButton>
            <ContentPresenter IsHitTestVisible="False" Margin="11,7,30,7" VerticalAlignment="Center" Content="{TemplateBinding SelectionBoxItem}" ContentTemplate="{TemplateBinding SelectionBoxItemTemplate}" ContentTemplateSelector="{TemplateBinding ItemTemplateSelector}"/>
            <Popup x:Name="PART_Popup" IsOpen="{TemplateBinding IsDropDownOpen}" Placement="Bottom" AllowsTransparency="True" Focusable="False">
              <Border Background="#18243C" BorderBrush="#485781" BorderThickness="1" CornerRadius="7" Padding="4" MinWidth="{Binding ActualWidth,RelativeSource={RelativeSource TemplatedParent}}" MaxHeight="{TemplateBinding MaxDropDownHeight}">
                <ScrollViewer VerticalScrollBarVisibility="Auto"><ItemsPresenter/></ScrollViewer>
              </Border>
            </Popup></Grid><ControlTemplate.Triggers>
              <Trigger Property="IsEnabled" Value="False"><Setter TargetName="Toggle" Property="Opacity" Value="0.45"/></Trigger>
              <Trigger Property="IsKeyboardFocused" Value="True"><Setter TargetName="Toggle" Property="Opacity" Value="0.8"/></Trigger>
            </ControlTemplate.Triggers>
          </ControlTemplate></Setter.Value></Setter>
        </Style>
        """);
    private sealed class LanguageCaption:IValueConverter
    {
        public object Convert(object value,Type type,object parameter,CultureInfo culture)
        {
            if(value is not Languages language)return value?.ToString()??"";
            return Translumo.Utils.LocalizationManager.GetValue("Str.Languages."+language,true)??language.ToString();
        }
        public object ConvertBack(object value,Type type,object parameter,CultureInfo culture)=>Binding.DoNothing;
    }
    private static void LocalizeLanguages(ComboBox box)
    {
        var factory=new FrameworkElementFactory(typeof(TextBlock));
        factory.SetBinding(TextBlock.TextProperty,new Binding{Converter=new LanguageCaption()});
        factory.SetValue(TextBlock.TextTrimmingProperty,TextTrimming.CharacterEllipsis);
        box.ItemTemplate=new DataTemplate{VisualTree=factory};
    }
    private static StackPanel Segments(ComboBox model,string[] labels)
    {
        // The hidden model retains the validated selection/save behavior.
        var panel=new StackPanel{Margin=new Thickness(0,8,0,16)};
        var buttons=new List<Button>();
        void Refresh(){
            for(int i=0;i<buttons.Count;i++){
                bool selected=model.SelectedIndex==i;
                buttons[i].Background=Brush(selected?"#5547AC":"#172440");
                buttons[i].BorderBrush=Brush(selected?"#A99CFF":"#34476F");
                buttons[i].IsEnabled=model.IsEnabled;
            }
        }
        for(int i=0;i<labels.Length;i++){
            int index=i;
            var button=Button(labels[i],()=>model.SelectedIndex=index);
            button.HorizontalContentAlignment=HorizontalAlignment.Left;
            button.Margin=new Thickness(0,0,0,6);buttons.Add(button);panel.Children.Add(button);
        }
        model.SelectionChanged+=(_,_)=>Refresh();
        model.IsEnabledChanged+=(_,_)=>Refresh();
        Refresh();return panel;
    }
    private static TextBlock Text(string value,double size=14,bool bold=false)=>new(){Text=value,FontSize=size,FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,Foreground=Brush("#EDF2FF"),TextWrapping=TextWrapping.Wrap};
    private static Border Card(UIElement content)=>new(){Background=Brush("#18243C"),BorderBrush=Brush("#2D3C60"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(12),Padding=new Thickness(16),Margin=new Thickness(0,0,0,12),Child=content};
    private static Button Button(string label,Action click){
        var b=new Button{Content=label,Margin=new Thickness(0,6,0,0),HorizontalContentAlignment=HorizontalAlignment.Center};
        b.Click+=(_,_)=>click();return b;
    }
    private static ComboBox Choice(object items,string label){
        var box=new ComboBox{ItemsSource=(System.Collections.IEnumerable)items,Margin=new Thickness(0,4,0,12),MaxDropDownHeight=250};
        System.Windows.Automation.AutomationProperties.SetName(box,label);return box;
    }
    internal static FrameworkElement Create(IProcessingService service,ZoneSettings settings)
    {
        var root=new StackPanel();
        root.Resources[typeof(Button)]=ButtonStyle();
        root.Resources[typeof(ComboBox)]=ComboStyle();
        var title=Text(UiText.T("Game translation","Překlad her"),30,true);root.Children.Add(title);
        var desc=Text(UiText.T("Live game subtitles · local OCR","Herní titulky v reálném čase · lokální OCR"));desc.Foreground=Brush("#B6C4E3");desc.Margin=new Thickness(0,6,0,20);root.Children.Add(desc);
        var columns=new Grid();
        var leftColumn=new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)};
        var gutter=new ColumnDefinition{Width=new GridLength(14)};
        var rightColumn=new ColumnDefinition{Width=new GridLength(316)};
        columns.ColumnDefinitions.Add(leftColumn);columns.ColumnDefinitions.Add(gutter);columns.ColumnDefinitions.Add(rightColumn);
        columns.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});columns.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
        var left=new StackPanel();var right=new StackPanel();
        columns.Children.Add(left);columns.Children.Add(right);Grid.SetColumn(right,2);root.Children.Add(columns);
        root.SizeChanged+=(_,_)=>{
            bool narrow=root.ActualWidth<700;
            gutter.Width=new GridLength(narrow?0:14);
            rightColumn.Width=new GridLength(narrow?0:316);
            Grid.SetColumn(right,narrow?0:2);Grid.SetRow(right,narrow?1:0);
        };
        void Go(int index){if(Window.GetWindow(root) is SettingsView window)window.SelectPage(index);}
        var controls=new StackPanel();
        controls.Children.Add(Text(UiText.T("Translation mode","Režim překladu"),18,true));
        var mode=Choice(new[]{UiText.T("Original Translumo","Původní Translumo"),UiText.T("Automatic","Automatický"),UiText.T("Manual zones","Ruční zóny")},UiText.T("Translation mode","Režim překladu"));
        mode.Visibility=Visibility.Collapsed;
        controls.Children.Add(mode);
        var modeTiles=Segments(mode,new[]{
            UiText.T("Original Translumo","Původní Translumo"),
            UiText.T("Automatic · full screen / window","Automatický · celý obraz / okno"),
            UiText.T("Manual zones · 1–10","Ruční zóny · 1–10")});
        controls.Children.Add(modeTiles);
        var stabilityLabel=Text(UiText.T("OCR stability","Stabilita OCR"));
        var stability=Choice(new[]{UiText.T("Fast","Rychlá"),UiText.T("Balanced","Vyvážená"),UiText.T("Stable","Stabilní")},UiText.T("OCR stability","Stabilita OCR"));
        stability.Visibility=Visibility.Collapsed;
        controls.Children.Add(stabilityLabel);controls.Children.Add(stability);
        var stabilityTiles=Segments(stability,new[]{UiText.T("Fast","Rychlá"),UiText.T("Balanced","Vyvážená"),UiText.T("Stable","Stabilní")});
        controls.Children.Add(stabilityTiles);
        var help=Text(UiText.T("Save changes first. For window capture, focus the selected game after starting. The original hotkey is still available.","Nejdříve uložte změny. Při snímání okna po spuštění aktivujte vybranou hru. Původní klávesová zkratka zůstává dostupná."));
        help.Foreground=Brush("#A9B7D9");controls.Children.Add(help);
        var toggle=new Button{Margin=new Thickness(0,16,0,0),Height=50,FontSize=17,FontWeight=FontWeights.SemiBold,Background=new LinearGradientBrush((Color)ColorConverter.ConvertFromString("#4169E8"),(Color)ColorConverter.ConvertFromString("#8452E8"),0)};
        controls.Children.Add(toggle);left.Children.Add(Card(controls));
        var state=Text("",18,true);var metrics=Text("");metrics.Margin=new Thickness(0,8,0,0);
        var status=new StackPanel();status.Children.Add(Text(UiText.T("Translation status","Stav překladu"),18,true));status.Children.Add(state);status.Children.Add(metrics);left.Children.Add(Card(status));
        var tools=new StackPanel();tools.Children.Add(Text(UiText.T("Processing","Zpracování"),18,true));
        tools.Children.Add(Text(UiText.T("Windows OCR · Google online translation","Windows OCR · online překlad Google")));
        tools.Children.Add(Text(UiText.T("Automatic mode sends OCR text, not screenshots.","Automatický režim odesílá OCR text, nikoli snímky.")));
        left.Children.Add(Card(tools));
        var quick=new StackPanel();quick.Children.Add(Text(UiText.T("Quick settings","Rychlé nastavení"),18,true));
        var sourceLabel=Text(UiText.T("Capture source","Zdroj snímání"));quick.Children.Add(sourceLabel);
        var source=Choice(Array.Empty<CaptureTarget>(),UiText.T("Capture source","Zdroj snímání"));quick.Children.Add(source);
        void RefreshSources(CaptureTarget prior){
            var available=CaptureSources.List();source.ItemsSource=available;source.SelectedItem=ZoneSettings.MatchTarget(available,prior);
        }
        var refreshSources=Button(UiText.T("Refresh sources","Obnovit zdroje"),()=>RefreshSources(source.SelectedItem as CaptureTarget));quick.Children.Add(refreshSources);
        quick.Children.Add(Text(UiText.T("Game language","Jazyk hry")));
        // Keep existing language choices available even if the optional engine supports fewer.
        var from=Choice(Enum.GetValues(typeof(Languages)),UiText.T("Game language","Jazyk hry"));quick.Children.Add(from);LocalizeLanguages(from);
        var installOcr=new Button{Content=UiText.T("Check / install Windows OCR","Zkontrolovat / nainstalovat Windows OCR"),Margin=new Thickness(0,0,0,12)};
        installOcr.Click+=async (_,_)=>{
            if(service.IsStarted||OcrLanguageInstaller.Busy||from.SelectedItem is not Languages language)return;
            await OcrLanguageInstaller.CheckOrOfferAsync(settings.Describe(language),true);
        };
        quick.Children.Add(installOcr);
        quick.Children.Add(Text(UiText.T("Translate into","Překládat do")));
        var to=Choice(Enum.GetValues(typeof(Languages)),UiText.T("Translate into","Překládat do"));quick.Children.Add(to);LocalizeLanguages(to);
        var backgroundLabel=Text(UiText.T("Overlay background","Pozadí překryvu"));quick.Children.Add(backgroundLabel);
        var background=Choice(new[]{UiText.T("Natural","Přirozené"),UiText.T("Solid","Jednobarevné"),UiText.T("Custom","Vlastní")},UiText.T("Overlay background","Pozadí překryvu"));quick.Children.Add(background);
        var message=Text("",13);message.Foreground=Brush("#B6C4E3");message.Margin=new Thickness(0,6,0,0);
        bool starting=false,loading=false,dirty=false;
        int revision=-1;
        void Load(){
            loading=true;
            try{
                var p=settings.Snapshot();mode.SelectedIndex=p.Mode;stability.SelectedIndex=(int)p.Stability;background.SelectedIndex=(int)p.Background;
                from.SelectedItem=settings.SourceLanguage;to.SelectedItem=settings.TargetLanguage;RefreshSources(settings.AutomaticTarget);
                revision=settings.Revision;dirty=false;
            }finally{loading=false;}
        }
        var save=Button(UiText.T("Save changes","Uložit změny"),()=>{
            try{
                if(revision!=settings.Revision)throw new InvalidOperationException(UiText.T("Settings changed elsewhere. Reload this page.","Nastavení bylo změněno jinde. Otevřete tuto stránku znovu."));
                if(from.SelectedItem is not Languages a||to.SelectedItem is not Languages b)throw new InvalidOperationException(UiText.T("Select languages.","Vyberte jazyky."));
                settings.SaveQuick(service,mode.SelectedIndex,(AutomaticOcrStability)stability.SelectedIndex,(AutomaticBackground)background.SelectedIndex,source.SelectedItem as CaptureTarget,a,b);
                revision=settings.Revision;dirty=false;message.Text=UiText.T("Saved.","Uloženo.");
            }catch(Exception ex){message.Text=ex.Message;}
        });
        quick.Children.Add(save);quick.Children.Add(message);right.Children.Add(Card(quick));
        var profiles=new StackPanel();profiles.Children.Add(Text(UiText.T("Game profiles and regions","Herní profily a oblasti"),18,true));
        var zones=Text("");profiles.Children.Add(zones);
        profiles.Children.Add(Button(UiText.T("Manage profiles","Spravovat profily"),()=>Go(1)));
        profiles.Children.Add(Button(UiText.T("OCR regions","Oblasti OCR"),()=>Go(2)));
        profiles.Children.Add(Button(UiText.T("Advanced appearance","Pokročilý vzhled"),()=>Go(3)));right.Children.Add(Card(profiles));
        void Changed(){if(!loading){dirty=true;message.Text=UiText.T("Unsaved changes","Neuložené změny");}}
        foreach(var box in new[]{mode,stability,source,from,to,background})box.SelectionChanged+=(_,_)=>Changed();
        void Refresh(){
            var p=settings.Snapshot();bool running=service.IsStarted;bool editable=!running&&!starting;
            if(!dirty&&revision!=settings.Revision)Load();
            state.Text=running?UiText.T("Running","Aktivní"):UiText.T("Stopped","Zastaveno");
            state.Foreground=Brush(running?"#79E6BC":"#B6C4E3");
            toggle.Content=running?UiText.T("Stop translation","Zastavit překlad"):UiText.T("Start translation","Spustit překlad");
            toggle.IsEnabled=!starting&&!OcrLanguageInstaller.Busy&&(running||!dirty);
            foreach(var box in new[]{mode,stability,source,from,to,background})box.IsEnabled=editable;
            refreshSources.IsEnabled=editable;save.IsEnabled=editable&&dirty;
            installOcr.IsEnabled=editable&&!OcrLanguageInstaller.Busy;
            var auto=mode.SelectedIndex==1?Visibility.Visible:Visibility.Collapsed;
            stabilityLabel.Visibility=stabilityTiles.Visibility=sourceLabel.Visibility=source.Visibility=refreshSources.Visibility=backgroundLabel.Visibility=background.Visibility=auto;
            var d=settings.Diagnostics;
            metrics.Text=running&&settings.SessionOptions().Mode==1?UiText.T("Visible blocks: ","Viditelné bloky: ")+d.Visible+"  ·  OCR: "+d.OcrReads+"  ·  "+d.WorkMs+" ms":"";
            if(running&&settings.SessionOptions().Mode==1){
                if(d.ProviderLimited){
                    state.Text=UiText.T("Google temporarily limited requests","Google dočasně omezil požadavky");
                    state.Foreground=Brush("#F7C56A");
                    metrics.Text+="\n"+UiText.T("Google retry in (seconds): ","Další pokus Google za (sekundy): ")+d.ProviderRetrySeconds;
                }else if(d.Phase=="provider-error"){
                    state.Text=UiText.T("Translation provider unavailable","Překladač je nedostupný");state.Foreground=Brush("#F7C56A");
                }else if(d.Phase=="paused"){
                    state.Text=UiText.T("Waiting for game","Čeká na hru");state.Foreground=Brush("#B6C4E3");
                }
            }
            zones.Text=UiText.T("Saved regions: ","Uložené oblasti: ")+p.Zones.Count+" / 10";
            if(running&&settings.SessionProfile!=null)zones.Text+="\n"+settings.SessionProfile.Name;
        }
        toggle.Click+=async (_,_)=>{
            if(starting)return;
            if(service.IsStarted){service.StopProcessing();Refresh();return;}
            if(dirty)return;
            var owner=Window.GetWindow(root);if(owner==null)return;
            var p=settings.Snapshot();
            if(p.Mode==1&&settings.AutomaticTarget==null){message.Text=UiText.T("Choose and save a source first.","Nejprve vyberte a uložte zdroj.");return;}
            starting=true;Refresh();owner.WindowState=WindowState.Minimized;
            try{
                await System.Threading.Tasks.Task.Delay(600);
                if(owner.IsLoaded&&!service.IsStarted)service.StartProcessing();
            }catch(Exception ex){MessageBox.Show(ex.Message,"GameLingo");}
            finally{starting=false;Refresh();}
        };
        var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(300)};
        timer.Tick+=(_,_)=>Refresh();
        root.Loaded+=(_,_)=>{Load();Refresh();timer.Start();};root.Unloaded+=(_,_)=>timer.Stop();
        return new ScrollViewer{VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,HorizontalContentAlignment=HorizontalAlignment.Stretch,Content=root};
    }
}

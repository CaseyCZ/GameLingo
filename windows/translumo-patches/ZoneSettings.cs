// GameLingo optional controls hosted inside the original Translumo settings.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using GameLingo.Core;
using Translumo.Configuration;
using Translumo.Processing;
namespace Translumo.GameLingo;
public sealed class ZoneSettings
{
    private readonly string path=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"GameLingo","Translumo","zones.json");
    private TranslumoZoneOptions options=new(new List<ScreenZone>());
    private bool invalid;
    private AutomaticDiagnostics diagnostics=AutomaticDiagnostics.Empty;
    internal void PublishDiagnostics(AutomaticDiagnostics value)=>System.Threading.Volatile.Write(ref diagnostics,value);
    internal AutomaticDiagnostics Diagnostics=>System.Threading.Volatile.Read(ref diagnostics);
    public ZoneSettings()
    {
        try{if(File.Exists(path)){
            if(new FileInfo(path).Length>65536)throw new InvalidDataException();
            options=JsonSerializer.Deserialize<TranslumoZoneOptions>(File.ReadAllText(path))??throw new InvalidDataException();
            if(!options.Valid)throw new InvalidDataException();
        }}catch(Exception){invalid=true;options=new(new List<ScreenZone>());}
    }
    public TranslumoZoneOptions Snapshot()=>options with{Zones=new List<ScreenZone>(options.Zones)};
    public bool OriginalHistory=>options.OriginalHistory;
    // Native handles are session-local, never persisted or silently reused across application restarts.
    internal CaptureTarget AutomaticTarget {get;private set;}
    public FrameworkElement CreateEditor(IProcessingService service,ScreenCaptureConfiguration capture)
    {
        var draft=Snapshot();
        var root=new StackPanel{Margin=new Thickness(0,8,8,8)};
        root.Children.Add(new TextBlock{Text=UiText.T("GameLingo options","Volitelné úpravy GameLingo"),FontWeight=FontWeights.Bold});
        var mode=new ComboBox{Margin=new Thickness(0,6,0,6),ItemsSource=new[]{
            UiText.T("Original Translumo","Původní Translumo"),
            UiText.T("Automatic","Automatický režim"),
            UiText.T("Manual zones","Ruční zóny")},SelectedIndex=draft.Mode};
        root.Children.Add(mode);
        var sourcePanel=new StackPanel();
        sourcePanel.Children.Add(new TextBlock{Text=UiText.T("Automatic capture source (Windows Graphics Capture)","Zdroj automatického snímání (Windows Graphics Capture)"),TextWrapping=TextWrapping.Wrap});
        var source=new ComboBox{Margin=new Thickness(0,4,0,6),MaxDropDownHeight=240};
        void RefreshSources(){
            var prior=source.SelectedItem as CaptureTarget??AutomaticTarget;
            var available=CaptureSources.List();
            source.ItemsSource=available;
            source.SelectedItem=available.FirstOrDefault(x=>prior!=null&&x.Handle==prior.Handle&&x.Monitor==prior.Monitor&&x.ProcessId==prior.ProcessId)
                ??available.FirstOrDefault(x=>x.Monitor);
        }
        RefreshSources();
        sourcePanel.Children.Add(source);
        sourcePanel.Children.Add(new TextBlock{Text=UiText.T("Choose the game window for overlap-free capture. Select the source again after restarting the app.","Pro překlad přes originál zvolte herní okno. Po restartu aplikace zdroj vyberte znovu."),TextWrapping=TextWrapping.Wrap});
        sourcePanel.Children.Add(new TextBlock{Text=UiText.T("OCR stability","Stabilita OCR")});
        var stability=new ComboBox{Margin=new Thickness(0,4,0,6),ItemsSource=new[]{
            UiText.T("Fast","Rychlá"),UiText.T("Balanced","Vyvážená"),UiText.T("Stable","Stabilní")},SelectedIndex=(int)draft.Stability};
        var similar=new CheckBox{Content=UiText.T("Compare similar OCR results","Porovnávat podobné výsledky OCR"),IsChecked=draft.CompareSimilarText};
        sourcePanel.Children.Add(stability);sourcePanel.Children.Add(similar);
        var translationCache=new CheckBox{Content=UiText.T("Reuse previous translations","Využívat překladovou cache"),IsChecked=draft.UseTranslationCache};
        sourcePanel.Children.Add(translationCache);
        sourcePanel.Children.Add(new TextBlock{Text=UiText.T("Automatic overlay appearance","Vzhled automatického překladu"),Margin=new Thickness(0,6,0,0)});
        var background=new ComboBox{Margin=new Thickness(0,4,0,6),ItemsSource=new[]{
            UiText.T("Natural (edge reconstruction)","Přirozené (rekonstrukce okolí)"),
            UiText.T("Solid (sampled color)","Jednobarevné (barva z obrazu)"),
            UiText.T("Custom (original appearance settings)","Vlastní (nastavení vzhledu)")},SelectedIndex=(int)draft.Background};
        sourcePanel.Children.Add(background);
        root.Children.Add(sourcePanel);
        var history=new CheckBox{Content=UiText.T("Keep original dialogue history","Zachovat historii původního dialogu"),IsChecked=draft.OriginalHistory,Margin=new Thickness(0,4,0,4)};
        root.Children.Add(history);
        var optional=new StackPanel();
        var gpu=new CheckBox{Content=UiText.T("DXGI (manual zones only)","DXGI (pouze ruční zóny)"),IsChecked=draft.Gpu};
        var manualHistory=new CheckBox{Content=UiText.T("Show last three translations in manual zones","Historie tří překladů v ručních zónách"),IsChecked=draft.History};
        optional.Children.Add(gpu);optional.Children.Add(manualHistory);
        var list=new ListBox{MaxHeight=100,Margin=new Thickness(0,4,0,4)};optional.Children.Add(list);
        var controls=new WrapPanel();optional.Children.Add(controls);
        var status=new TextBlock{TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,4,0,4)};
        Button AddButton(Panel parent,string title,Action action){var b=new Button{Content=title,Margin=new Thickness(0,3,6,3),Padding=new Thickness(8,4,8,4)};b.Click+=(_,_)=>action();parent.Children.Add(b);return b;}
        void Refresh(){list.ItemsSource=draft.Zones.Select((z,i)=>$"{i+1}: {z.Input.X},{z.Input.Y} · {z.Input.Width}×{z.Input.Height} · "+(z.ReplaceOriginal?UiText.T("Original","Přes originál"):UiText.T("Separate","Samostatně"))).ToArray();if(draft.Zones.Count>0)list.SelectedIndex=draft.Zones.Count-1;}
        ScreenRect Select()
        {
            var owner=Window.GetWindow(root);if(owner==null)return null;
            double old=owner.Opacity;owner.Opacity=0;
            try{var selection=new SelectionAreaWindow();if(selection.ShowDialog()!=true)return null;
                var r=selection.SelectedArea;var rect=new ScreenRect((int)r.X,(int)r.Y,(int)r.Width,(int)r.Height);return rect.Valid?rect:null;
            }finally{owner.Opacity=old;owner.Activate();}
        }
        void Add(bool replace){
            if(service.IsStarted){status.Text=UiText.T("Stop translation first.","Nejprve zastavte překlad.");return;}
            if(draft.Zones.Count>=10)return;
            var input=Select();if(input==null)return;
            var output=replace?input:Select();if(output==null)return;
            var next=draft with{Zones=draft.Zones.Append(new ScreenZone(input,output,replace)).ToList()};
            if(!next.Valid){status.Text=UiText.T("Regions overlap.","Oblasti se překrývají.");return;}draft=next;Refresh();
        }
        AddButton(sourcePanel,UiText.T("Refresh sources","Obnovit zdroje"),()=>{if(!service.IsStarted)RefreshSources();});
        AddButton(controls,UiText.T("Over original","Přes originál"),()=>Add(true));
        AddButton(controls,UiText.T("Separate output","Samostatný výstup"),()=>Add(false));
        AddButton(controls,UiText.T("Remove","Odebrat"),()=>{if(list.SelectedIndex>=0){draft.Zones.RemoveAt(list.SelectedIndex);Refresh();}});
        root.Children.Add(optional);
        var diagnosticPanel=new StackPanel{Margin=new Thickness(0,6,0,6)};
        var diagnosticText=new TextBlock{TextWrapping=TextWrapping.Wrap};
        diagnosticPanel.Children.Add(new TextBlock{Text=UiText.T("Automatic mode diagnostics (local)","Diagnostika automatického režimu (lokální)"),FontWeight=FontWeights.Bold});
        diagnosticPanel.Children.Add(diagnosticText);
        void RefreshDiagnostics(){
            var d=Diagnostics;
            string state=d.Phase switch{
                "running"=>UiText.T("Running","Aktivní"),
                "paused"=>UiText.T("Waiting for selected game window","Čeká na vybrané herní okno"),
                "recovering"=>UiText.T("Recovering capture/OCR","Obnovuje snímání/OCR"),
                "stopped"=>UiText.T("Stopped","Zastaveno"),
                _=>UiText.T("Idle","Neaktivní")
            };
            diagnosticText.Text=state+" · "+UiText.T("WGC / Windows OCR / Google","WGC / Windows OCR / Google")+
                "\n"+UiText.T("Frames / OCR reads","Snímky / OCR čtení")+": "+d.Frames+" / "+d.OcrReads+
                "\n"+UiText.T("Capture/OCR / overlay / translation failures","Chyby snímání/OCR / překryvu / překladu")+": "+d.CaptureFailures+" / "+d.OverlayFailures+" / "+d.TranslationFailures+
                "\n"+UiText.T("Visible blocks / processing / delay","Viditelné bloky / zpracování / prodleva")+": "+d.Visible+" / "+d.WorkMs+" ms / "+d.DelayMs+" ms"+
                "\n"+UiText.T("Session duration","Délka relace")+": "+d.ElapsedSeconds+" s";
        }
        AddButton(diagnosticPanel,UiText.T("Refresh diagnostics","Obnovit diagnostiku"),RefreshDiagnostics);
        AddButton(diagnosticPanel,UiText.T("Open local logs","Otevřít lokální protokoly"),()=>{
            try{
                var logs=Path.Combine(Environment.CurrentDirectory,"Logs");
                if(!Directory.Exists(logs)){status.Text=UiText.T("No local log directory yet.","Lokální protokoly zatím nejsou vytvořeny.");return;}
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(logs){UseShellExecute=true});
            }catch(Exception ex){status.Text=ex.Message;}
        });
        RefreshDiagnostics();
        root.Children.Add(diagnosticPanel);
        root.Children.Add(status);
        AddButton(root,UiText.T("Save options","Uložit úpravy"),()=>{
            if(service.IsStarted){status.Text=UiText.T("Stop translation first.","Nejprve zastavte překlad.");return;}
            try{
                if(invalid)throw new InvalidDataException(UiText.T("Invalid settings preserved: ","Neplatné nastavení zachováno: ")+path);
                var next=draft with{Mode=mode.SelectedIndex,OriginalHistory=history.IsChecked==true,Gpu=gpu.IsChecked==true,History=manualHistory.IsChecked==true,Stability=(AutomaticOcrStability)stability.SelectedIndex,CompareSimilarText=similar.IsChecked==true,UseTranslationCache=translationCache.IsChecked==true,Background=(AutomaticBackground)background.SelectedIndex};
                if(!next.Valid||next.Mode==2&&next.Zones.Count==0)throw new InvalidDataException(UiText.T("Select at least one manual zone.","Vyberte alespoň jednu ruční zónu."));
                if(next.Mode==1&&source.SelectedItem is not CaptureTarget)throw new InvalidDataException(UiText.T("Select a capture source.","Vyberte zdroj snímání."));
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllText(path+".tmp",JsonSerializer.Serialize(next,new JsonSerializerOptions{WriteIndented=true}));File.Move(path+".tmp",path,true);
                options=next;AutomaticTarget=source.SelectedItem as CaptureTarget;draft=Snapshot();status.Text=UiText.T("Saved. Start translation with the original hotkey.","Uloženo. Překlad spusťte původní klávesovou zkratkou.");
            }catch(Exception ex){status.Text=ex.Message;}
        });
        void Update(){optional.Visibility=mode.SelectedIndex==2?Visibility.Visible:Visibility.Collapsed;sourcePanel.Visibility=mode.SelectedIndex==1?Visibility.Visible:Visibility.Collapsed;history.IsEnabled=mode.SelectedIndex==0;diagnosticPanel.Visibility=mode.SelectedIndex==1?Visibility.Visible:Visibility.Collapsed;}
        mode.SelectionChanged+=(_,_)=>Update();Update();Refresh();
        return root;
    }
    internal static System.Drawing.RectangleF ToRectangle(ScreenRect r)=>new(r.X,r.Y,r.Width,r.Height);
}

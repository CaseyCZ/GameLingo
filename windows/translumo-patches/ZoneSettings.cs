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
using Translumo.Infrastructure.Language;
using Translumo.Translation.Configuration;
using System.Windows.Media;
namespace Translumo.GameLingo;
public sealed class ZoneSettings
{
    private readonly string path=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"GameLingo","Translumo","zones.json");
    private TranslumoZoneOptions options=new(new List<ScreenZone>());
    private bool invalid;
    private readonly GameProfileStore profiles=new(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"GameLingo","Translumo","profiles.json"));
    private readonly TranslationConfiguration languages;
    private readonly ChatWindowConfiguration appearance;
    private readonly LanguageService languageService;
    internal GameProfile SessionProfile {get;private set;}
    internal CaptureTarget SessionTarget {get;private set;}
    internal TranslumoZoneOptions SessionOptions()=>SessionProfile?.Options??Snapshot();
    internal void PrepareStart()
    {
        SessionProfile=null;SessionTarget=AutomaticTarget;
        // Explicit opt-in profile association and exact foreground executable path only.
        // Never start capture merely because a process launches.
        try{
            var target=CaptureSources.ForegroundTarget();
            var matched=GameProfileStore.Match(profiles.Load(),CaptureSources.Executable(target));
            if(matched!=null){SessionProfile=matched;SessionTarget=target;}
        }catch(Exception){/* A broken profile file must not overwrite settings or broaden capture. */}
    }
    internal static Languages Language(string iso)=>iso switch{
        "en"=>Languages.English,"de"=>Languages.German,"fr"=>Languages.French,"es"=>Languages.Spanish,
        "it"=>Languages.Italian,"pt"=>Languages.Portuguese,"cs"=>Languages.Czech,"sk"=>Languages.Slovak,"pl"=>Languages.Polish,
        _=>throw new InvalidDataException("Unsupported profile language.")
    };
    private static int Rgb(Color color)=>(color.R<<16)|(color.G<<8)|color.B;
    private static Color ColorFrom(int rgb)=>Color.FromRgb((byte)(rgb>>16),(byte)(rgb>>8),(byte)rgb);
    internal static ChatWindowConfiguration Style(GameOverlayStyle style)=>new(){
        FontSize=style.FontSize,FontBold=style.Bold,FontColor=ColorFrom(style.Ink),BackgroundColor=ColorFrom(style.Background),
        BackgroundOpacity=style.Opacity,TextAlignment=(TextAlignment)style.Alignment,ExcludeFromCaptue=true
    };
    private GameOverlayStyle CurrentStyle()=>new(appearance.FontSize,appearance.FontBold,Rgb(appearance.FontColor),Rgb(appearance.BackgroundColor),appearance.BackgroundOpacity,(int)appearance.TextAlignment);
    private void ApplyStyle(GameOverlayStyle style)
    {
        appearance.FontSize=style.FontSize;appearance.FontBold=style.Bold;appearance.FontColor=ColorFrom(style.Ink);
        appearance.BackgroundColor=ColorFrom(style.Background);appearance.BackgroundOpacity=style.Opacity;appearance.TextAlignment=(TextAlignment)style.Alignment;
    }
    private AutomaticDiagnostics diagnostics=AutomaticDiagnostics.Empty;
    internal void PublishDiagnostics(AutomaticDiagnostics value)=>System.Threading.Volatile.Write(ref diagnostics,value);
    internal AutomaticDiagnostics Diagnostics=>System.Threading.Volatile.Read(ref diagnostics);
    public ZoneSettings(TranslationConfiguration languages,ChatWindowConfiguration appearance,LanguageService languageService)
    {
        this.languages=languages;this.appearance=appearance;this.languageService=languageService;
        try{if(File.Exists(path)){
            if(new FileInfo(path).Length>65536)throw new InvalidDataException();
            options=JsonSerializer.Deserialize<TranslumoZoneOptions>(File.ReadAllText(path))??throw new InvalidDataException();
            if(!options.Valid)throw new InvalidDataException();
        }}catch(Exception){invalid=true;options=new(new List<ScreenZone>());}
    }
    public TranslumoZoneOptions Snapshot()=>options with{Zones=new List<ScreenZone>(options.Zones)};
    public bool OriginalHistory=>options.OriginalHistory;
    private int revision;
    internal int Revision=>revision;
    internal Languages SourceLanguage=>languages.TranslateFromLang;
    internal LanguageDescriptor Describe(Languages language)=>languageService.GetLanguageDescriptor(language);
    internal LanguageDescriptor SessionSource()=>Describe(SessionProfile==null?SourceLanguage:Language(SessionProfile.Source));
    internal Languages TargetLanguage=>languages.TranslateToLang;
    internal void SaveOptions(TranslumoZoneOptions next,CaptureTarget target)
    {
        if(invalid)throw new InvalidDataException(UiText.T("Invalid settings preserved: ","Neplatné nastavení zachováno: ")+path);
        if(!next.Valid||next.Mode==2&&next.Zones.Count==0)
            throw new InvalidDataException(UiText.T("Select at least one manual zone.","Vyberte alespoň jednu ruční zónu."));
        if(next.Mode==1&&(target==null||target.Bounds()?.ValidPositioned!=true))
            throw new InvalidDataException(UiText.T("Select an available capture source.","Vyberte dostupný zdroj snímání."));
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        File.WriteAllText(path+".tmp",JsonSerializer.Serialize(next,new JsonSerializerOptions{WriteIndented=true}));
        File.Move(path+".tmp",path,true);
        options=next with{Zones=new List<ScreenZone>(next.Zones)};
        AutomaticTarget=target;revision++;
    }
    internal void SaveQuick(IProcessingService service,int mode,AutomaticOcrStability stability,AutomaticBackground background,
        CaptureTarget target,Languages from,Languages to)
    {
        if(service.IsStarted)throw new InvalidOperationException(UiText.T("Stop translation first.","Nejprve zastavte překlad."));
        if(mode!=0&&(!Profile.Sources.Contains(languageService.GetLanguageDescriptor(from).IsoCode)||
            !Profile.Targets.Contains(languageService.GetLanguageDescriptor(to).IsoCode)))
            throw new InvalidDataException(UiText.T("Select a supported source and target language.","Vyberte podporovaný jazyk hry a překladu."));
        SaveOptions(Snapshot() with{Mode=mode,Stability=stability,Background=background},target);
        languages.TranslateFromLang=from;languages.TranslateToLang=to;
    }
    internal static CaptureTarget MatchTarget(IEnumerable<CaptureTarget> available,CaptureTarget prior)=>
        available.FirstOrDefault(x=>prior!=null&&x.Handle==prior.Handle&&x.Monitor==prior.Monitor&&x.ProcessId==prior.ProcessId);
    // Native handles are session-local, never persisted or silently reused across application restarts.
    internal CaptureTarget AutomaticTarget {get;private set;}
    public FrameworkElement CreateEditor(IProcessingService service,ScreenCaptureConfiguration capture)
    {
        var draft=Snapshot();
        int editorRevision=Revision;
        var root=new StackPanel{Margin=new Thickness(0,8,8,8)};
        root.Resources[typeof(Button)]=GameLingoDashboard.ButtonStyle();
        root.Resources[typeof(ComboBox)]=GameLingoDashboard.ComboStyle();
        root.Resources[typeof(TextBlock)]=GameLingoDashboard.TextStyle();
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
            source.SelectedItem=MatchTarget(available,prior);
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
                "provider-limited"=>UiText.T("Google temporarily limited requests","Google dočasně omezil požadavky"),
                "provider-error"=>UiText.T("Translation provider unavailable","Překladač je nedostupný"),
                "stopped"=>UiText.T("Stopped","Zastaveno"),
                _=>UiText.T("Idle","Neaktivní")
            };
            diagnosticText.Text=state+" · "+UiText.T("WGC / Windows OCR / Google","WGC / Windows OCR / Google")+
                "\n"+UiText.T("Frames / OCR reads","Snímky / OCR čtení")+": "+d.Frames+" / "+d.OcrReads+
                "\n"+UiText.T("Capture/OCR / overlay / translation failures","Chyby snímání/OCR / překryvu / překladu")+": "+d.CaptureFailures+" / "+d.OverlayFailures+" / "+d.TranslationFailures+
                "\n"+UiText.T("Visible blocks / processing / delay","Viditelné bloky / zpracování / prodleva")+": "+d.Visible+" / "+d.WorkMs+" ms / "+d.DelayMs+" ms"+
                "\n"+UiText.T("Session duration","Délka relace")+": "+d.ElapsedSeconds+" s"+
                (d.ProviderLimited?"\n"+UiText.T("Google retry in (seconds): ","Další pokus Google za (sekundy): ")+d.ProviderRetrySeconds:"");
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
        var profilePanel=new StackPanel{Margin=new Thickness(0,6,0,6)};
        profilePanel.Children.Add(new TextBlock{Text=UiText.T("Game profiles","Herní profily"),FontWeight=FontWeights.Bold});
        var profileList=new ComboBox{DisplayMemberPath="Name",Margin=new Thickness(0,4,0,4)};
        var profileName=new TextBox{MaxLength=80,Margin=new Thickness(0,4,0,4)};
        var autoProfile=new CheckBox{Content=UiText.T("Load for selected game when translation starts","Načíst pro vybranou hru při spuštění překladu")};
        profilePanel.Children.Add(profileList);profilePanel.Children.Add(profileName);profilePanel.Children.Add(autoProfile);
        List<GameProfile> availableProfiles=new();
        bool CanEdit(){if(!service.IsStarted)return true;status.Text=UiText.T("Stop translation first.","Nejprve zastavte překlad.");return false;}
        void RefreshProfiles(string selected=null){
            availableProfiles=profiles.Load();
            profileList.ItemsSource=availableProfiles;
            profileList.SelectedItem=availableProfiles.FirstOrDefault(p=>string.Equals(p.Name,selected,StringComparison.OrdinalIgnoreCase));
        }
        profileList.SelectionChanged+=(_,_)=>{
            if(profileList.SelectedItem is GameProfile selected){profileName.Text=selected.Name;autoProfile.IsChecked=selected.AutoApply;}
        };
        try{RefreshProfiles();}catch(Exception ex){status.Text=ex.Message;}
        TranslumoZoneOptions EditorOptions()=>draft with{Mode=mode.SelectedIndex,OriginalHistory=history.IsChecked==true,
            Gpu=gpu.IsChecked==true,History=manualHistory.IsChecked==true,Stability=(AutomaticOcrStability)stability.SelectedIndex,
            CompareSimilarText=similar.IsChecked==true,UseTranslationCache=translationCache.IsChecked==true,Background=(AutomaticBackground)background.SelectedIndex};
        void LoadOptions(TranslumoZoneOptions value){
            draft=value with{Zones=new List<ScreenZone>(value.Zones)};
            mode.SelectedIndex=draft.Mode;history.IsChecked=draft.OriginalHistory;gpu.IsChecked=draft.Gpu;manualHistory.IsChecked=draft.History;
            stability.SelectedIndex=(int)draft.Stability;similar.IsChecked=draft.CompareSimilarText;
            translationCache.IsChecked=draft.UseTranslationCache;background.SelectedIndex=(int)draft.Background;Refresh();
        }
        var profileButtons=new WrapPanel();profilePanel.Children.Add(profileButtons);
        AddButton(profileButtons,UiText.T("Save profile","Uložit profil"),()=>{
            if(!CanEdit())return;
            try{
                var current=profiles.Load();var next=EditorOptions();
                bool automatic=autoProfile.IsChecked==true;
                string executable=automatic?CaptureSources.Executable(source.SelectedItem as CaptureTarget):null;
                if(automatic&&string.IsNullOrEmpty(executable))throw new InvalidDataException(UiText.T("Select a running game window first.","Nejprve vyberte okno spuštěné hry."));
                var p=new GameProfile(profileName.Text.Trim(),next,
                    languageService.GetLanguageDescriptor(languages.TranslateFromLang).IsoCode,
                    languageService.GetLanguageDescriptor(languages.TranslateToLang).IsoCode,CurrentStyle(),executable,automatic);
                if(!p.Valid)throw new InvalidDataException(UiText.T("Invalid profile. Select automatic or manual zones mode and supported languages.","Neplatný profil. Vyberte automatický režim nebo ruční zóny a podporované jazyky."));
                var existing=current.FindIndex(x=>string.Equals(x.Name,p.Name,StringComparison.OrdinalIgnoreCase));
                if(existing>=0){
                    if(MessageBox.Show(UiText.T("Replace existing profile?","Přepsat stávající profil?"),"GameLingo",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;
                    current[existing]=p;
                }else current.Add(p);
                profiles.Save(current);RefreshProfiles(p.Name);status.Text=UiText.T("Profile saved.","Profil uložen.");
            }catch(Exception ex){status.Text=ex.Message;}
        });
        AddButton(profileButtons,UiText.T("Load profile","Načíst profil"),()=>{
            if(!CanEdit()||profileList.SelectedItem is not GameProfile p)return;
            try{
                LoadOptions(p.Options);languages.TranslateFromLang=Language(p.Source);languages.TranslateToLang=Language(p.Target);ApplyStyle(p.Style);
                if(p.Executable!=null){
                    RefreshSources();var matches=CaptureSources.List().Where(x=>!x.Monitor&&string.Equals(CaptureSources.Executable(x),p.Executable,StringComparison.OrdinalIgnoreCase)).ToArray();
                    source.SelectedItem=matches.Length==1?MatchTarget((IEnumerable<CaptureTarget>)source.ItemsSource,matches[0]):null;
                }
                status.Text=UiText.T("Profile loaded. Select capture source if needed and save options.","Profil načten. Podle potřeby vyberte zdroj a uložte úpravy.");
            }catch(Exception ex){status.Text=ex.Message;}
        });
        AddButton(profileButtons,UiText.T("Delete profile","Smazat profil"),()=>{
            if(!CanEdit()||profileList.SelectedItem is not GameProfile p)return;
            if(MessageBox.Show(UiText.T("Delete selected profile?","Smazat vybraný profil?"),"GameLingo",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;
            try{var current=profiles.Load();current.RemoveAll(x=>string.Equals(x.Name,p.Name,StringComparison.OrdinalIgnoreCase));profiles.Save(current);RefreshProfiles();profileName.Clear();}
            catch(Exception ex){status.Text=ex.Message;}
        });
        AddButton(profileButtons,UiText.T("Import","Importovat"),()=>{
            if(!CanEdit())return;
            try{
                var dialog=new Microsoft.Win32.OpenFileDialog{Filter="GameLingo profile (*.json)|*.json",CheckFileExists=true};
                if(dialog.ShowDialog()!=true)return;
                var p=GameProfileStore.Import(dialog.FileName);var current=profiles.Load();
                if(current.Any(x=>string.Equals(x.Name,p.Name,StringComparison.OrdinalIgnoreCase)))throw new InvalidDataException(UiText.T("Profile name already exists.","Profil s tímto názvem již existuje."));
                current.Add(p);profiles.Save(current);RefreshProfiles(p.Name);status.Text=UiText.T("Imported; automatic association disabled.","Importováno; automatické přiřazení je vypnuto.");
            }catch(Exception ex){status.Text=ex.Message;}
        });
        AddButton(profileButtons,UiText.T("Export","Exportovat"),()=>{
            if(profileList.SelectedItem is not GameProfile p)return;
            try{
                var dialog=new Microsoft.Win32.SaveFileDialog{Filter="GameLingo profile (*.json)|*.json",FileName="GameLingo-profile.json",AddExtension=true,DefaultExt=".json"};
                if(dialog.ShowDialog()==true){GameProfileStore.Export(dialog.FileName,p);status.Text=UiText.T("Exported without executable association.","Exportováno bez přiřazení spustitelného souboru.");}
            }catch(Exception ex){status.Text=ex.Message;}
        });
        AddButton(profileButtons,UiText.T("Reset draft","Obnovit výchozí"),()=>{
            if(!CanEdit())return;
            LoadOptions(new TranslumoZoneOptions(new List<ScreenZone>()));source.SelectedIndex=-1;
            status.Text=UiText.T("Default options loaded; save to apply. Profiles are preserved.","Výchozí úpravy načteny; potvrďte uložením. Profily zůstaly zachovány.");
        });
        root.Children.Add(profilePanel);
        var updatePanel=WindowsUpdatePanel.Create(service);
        root.Children.Add(updatePanel);
        root.Children.Add(status);
        AddButton(root,UiText.T("Save options","Uložit úpravy"),()=>{
            if(service.IsStarted){status.Text=UiText.T("Stop translation first.","Nejprve zastavte překlad.");return;}
            try{
                if(editorRevision!=Revision)throw new InvalidOperationException(UiText.T("Settings changed elsewhere. Reopen this section.","Nastavení bylo změněno jinde. Otevřete tuto sekci znovu."));
                SaveOptions(EditorOptions(),source.SelectedItem as CaptureTarget);
                editorRevision=Revision;draft=Snapshot();status.Text=UiText.T("Saved. Start translation from the dashboard or with the original hotkey.","Uloženo. Překlad spusťte z hlavní obrazovky nebo původní klávesovou zkratkou.");
            }catch(Exception ex){status.Text=ex.Message;}
        });
        int section=0;
        var mainControls=root.Children.Cast<UIElement>().Where(x=>x!=profilePanel&&x!=diagnosticPanel&&x!=updatePanel&&x!=status&&x!=root.Children[root.Children.Count-1]).ToArray();
        void Update(){
            foreach(var child in mainControls)child.Visibility=section==0?Visibility.Visible:Visibility.Collapsed;
            optional.Visibility=section==0&&mode.SelectedIndex==2?Visibility.Visible:Visibility.Collapsed;
            sourcePanel.Visibility=section==0&&mode.SelectedIndex==1?Visibility.Visible:Visibility.Collapsed;
            history.IsEnabled=mode.SelectedIndex==0;
            profilePanel.Visibility=section==1?Visibility.Visible:Visibility.Collapsed;
            diagnosticPanel.Visibility=section==2?Visibility.Visible:Visibility.Collapsed;
            updatePanel.Visibility=section==3?Visibility.Visible:Visibility.Collapsed;
            root.Children[root.Children.Count-1].Visibility=section<=1?Visibility.Visible:Visibility.Collapsed;
            if(section==2)RefreshDiagnostics();
        }
        root.Tag=(Action<int>)(value=>{
            if(editorRevision!=Revision){
                LoadOptions(Snapshot());
                source.ItemsSource=CaptureSources.List();
                source.SelectedItem=MatchTarget((IEnumerable<CaptureTarget>)source.ItemsSource,AutomaticTarget);
                editorRevision=Revision;
                status.Text=UiText.T("Loaded current saved options.","Načteno aktuální uložené nastavení.");
            }
            section=value;Update();
        });
        mode.SelectionChanged+=(_,_)=>Update();Update();Refresh();
        return root;
    }
    internal static void ShowEditorSection(FrameworkElement editor,int section)
    {
        if(editor.Tag is Action<int> change)change(section);
    }
    internal static System.Drawing.RectangleF ToRectangle(ScreenRect r)=>new(r.X,r.Y,r.Width,r.Height);
}

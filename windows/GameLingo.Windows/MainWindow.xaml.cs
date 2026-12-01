using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using GameLingo.Core;
using Region=GameLingo.Core.Region;
using Forms=System.Windows.Forms;
using MessageBox=System.Windows.MessageBox;
namespace GameLingo.Windows;

public partial class MainWindow : Window
{
    private readonly Profiles store=new(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"GameLingo","Windows","profiles.json"));
    private readonly TranslationMemory memory=new();
    private readonly PersistentTranslationCache diskCache;
    private List<Profile> profiles=[];
    private Profile active=new();
    private List<Zone> zones=[];
    private readonly List<Overlay> overlays=[];
    private CancellationTokenSource? session;
    private CancellationTokenSource? updateSession;
    private CancellationTokenSource? startupUpdate;
    private WindowsUpdate? availableUpdate;
    private bool startupChecked;
    private Forms.NotifyIcon? tray;
    private System.Drawing.Icon? trayIcon;
    private Forms.Form? regionDialog;
    private nint hwnd;
    private bool ready, hotkey, closing, storageOk=true, refreshingZones;
    // Last translation session only. Numeric counters, never captured text or identifiers.
    private long diagnosticObservations, diagnosticOcrCalls, diagnosticTranslationErrors, diagnosticElapsedMs;
    private bool diagnosticMeasured;
    private void RefreshSessionStatistics()
    {
        SessionStatistics.Text=diagnosticMeasured
            ? T("Poslední relace","Last session","Posledná relácia")+"\n"+
              T("Platná pozorování OCR","Valid OCR observations","Platné pozorovania OCR")+": "+diagnosticObservations+"\n"+
              T("Volání OCR","OCR calls","Volania OCR")+": "+diagnosticOcrCalls+"\n"+
              T("Chyby překladu","Translation errors","Chyby prekladu")+": "+diagnosticTranslationErrors+"\n"+
              T("Délka relace","Session duration","Dĺžka relácie")+": "+TimeSpan.FromMilliseconds(diagnosticElapsedMs).ToString(@"hh\:mm\:ss")
            : T("Zatím bez měření","No measurements yet","Zatiaľ bez merania");
    }
    private string ui="cs";
    private string T(string cs,string en,string sk)=>ui=="en"?en:ui=="sk"?sk:cs;
    private static readonly string[] fg=["#FFFFFF","#FACC15","#67E8F9","#86EFAC"];
    private static readonly string[] bg=["#D9000000","#F0000000","#B51E293B","#00000000"];
    private readonly bool previewSmoke;
    private bool updateCandidate, legacyPixels;
    public MainWindow():this(false){}
    internal MainWindow(bool previewSmoke,bool updateCandidate=false)
    {
        this.previewSmoke=previewSmoke;
        this.updateCandidate=updateCandidate;
        diskCache=new PersistentTranslationCache(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"GameLingo","Windows","translation-cache.json"));
        InitializeComponent();
        var iconPath=Path.Combine(AppContext.BaseDirectory,"GameLingo.ico");
        Icon=System.Windows.Media.Imaging.BitmapFrame.Create(new Uri(iconPath),System.Windows.Media.Imaging.BitmapCreateOptions.None,System.Windows.Media.Imaging.BitmapCacheOption.OnLoad);
        ShowInTaskbar=true;
        InitializeStopShortcut();
        VersionLabel.Text="DEV · v"+typeof(MainWindow).Assembly.GetName().Version?.ToString(3)+" · DEV";
        RefreshCacheCaption();
        try{profiles=store.Load();}catch(Exception){profiles=[new()];storageOk=false;legacyPixels=!previewSmoke&&store.CanMigrateLegacyPixels();}
        if(!File.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"GameLingo","Windows","profiles.json"))){
            var language=System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
            profiles[0].Ui=language is "cs" or "sk"?language:"en";
        }
        if(previewSmoke){profiles=[new Profile{Name="Výchozí",Ui="cs"}];}
        Ui.ItemsSource=new[]{"cs","en","sk"};
        GameLanguage.ItemsSource=Profile.Sources;TargetLanguage.ItemsSource=Profile.Targets;
        ForegroundChoice.ItemsSource=fg;BackgroundChoice.ItemsSource=bg;
        ready=true;
        ModeChanged(this,new RoutedEventArgs());
        RefreshSourcesList(); RefreshProfiles(previewSmoke||!storageOk?0:store.LastIndex(profiles));
        ApplyLanguage();ShowPage(0);
        Status.Text=T("Vyber zdroj a povol překlad v Nastavení.","Choose a source and allow translation in Settings.","Vyber zdroj a povoľ preklad v Nastaveniach.");
        if(!storageOk)Status.Text=legacyPixels?T("Nalezeny starší pixelové profily. Převod je v Herních profilech.","Legacy pixel profiles detected. Convert them in Game profiles.","Našli sa staršie pixelové profily. Prevod je v Herných profiloch."):T("Poškozený soubor profilů – ukládání blokováno.","Invalid profile file – saving blocked.","Poškodený súbor profilov – ukladanie blokované.");
        SourceInitialized+=(_,_)=>{
            if(previewSmoke)return;
            hwnd=new WindowInteropHelper(this).Handle;
            HwndSource.FromHwnd(hwnd).AddHook(WindowMessage);
            hotkey=Native.RegisterHotKey(hwnd,stopShortcutId,stopShortcut.NativeModifiers,stopShortcut.Key);
            RefreshStopShortcutStatus();
            trayIcon=new System.Drawing.Icon(iconPath,16,16);
            tray=new Forms.NotifyIcon{Icon=trayIcon,Text="GameLingo",Visible=true};
            tray.DoubleClick+=(_,_)=>Dispatcher.Invoke(()=>{Stop();Restore();});
            var menu=new Forms.ContextMenuStrip();
            menu.Items.Add("GameLingo",null,(_,_)=>Dispatcher.Invoke(()=>{Stop();Restore();}));
            menu.Items.Add(T("Zastavit","Stop","Zastaviť"),null,(_,_)=>Dispatcher.Invoke(Stop));
            menu.Items.Add(T("Ukončit","Exit","Ukončiť"),null,(_,_)=>Dispatcher.Invoke(Close));
            tray.ContextMenuStrip=menu;
        };
        // Normal minimization keeps the taskbar button; translation can still hide the window.
        Loaded+=async (_,_)=>{if(!previewSmoke&&!updateCandidate&&!startupChecked){startupChecked=true;await CheckAtStartup();}};
        Closing+=(_,_)=>{closing=true;startupUpdate?.Cancel();updateSession?.Cancel();Stop();if(hotkey)Native.UnregisterHotKey(hwnd,stopShortcutId);if(tray!=null){tray.Visible=false;tray.ContextMenuStrip?.Dispose();tray.Dispose();}trayIcon?.Dispose();};
    }
    internal bool UpdateStartupHealthy=>IsLoaded&&IsVisible&&hotkey&&storageOk&&!closing;
    internal void CompleteUpdateStartup(){updateCandidate=false;IsEnabled=true;Activate();}
    private void ShowPage(int index)
    {
        var pages=new FrameworkElement[]{Page0,Page1,Page2,Page3,Page4,Page5,Page6,Page7};
        for(int i=0;i<pages.Length;i++)pages[i].Visibility=i==index?Visibility.Visible:Visibility.Collapsed;
    }
    private void Navigate(object sender,RoutedEventArgs e)
    {
        if(!ready||sender is not RadioButton b||!int.TryParse(b.Tag?.ToString(),out var index))return;
        ShowPage(index);
    }
    private void EditProfileClicked(object s,RoutedEventArgs e)=>Nav1.IsChecked=true;
    private void MinimizeClicked(object s,RoutedEventArgs e)=>WindowState=WindowState.Minimized;
    private void MaximizeClicked(object s,RoutedEventArgs e)=>WindowState=WindowState==WindowState.Maximized?WindowState.Normal:WindowState.Maximized;
    private void CloseClicked(object s,RoutedEventArgs e)=>Close();
    private void LocalizeLanguageChoices()
    {
        foreach(var box in new[]{GameLanguage,TargetLanguage,Ui}){
            var text=new FrameworkElementFactory(typeof(TextBlock));
            text.SetBinding(TextBlock.TextProperty,new System.Windows.Data.Binding{Converter=new LanguageDisplay(this)});
            box.ItemTemplate=new DataTemplate{VisualTree=text};
        }
    }
    private sealed class LanguageDisplay(MainWindow owner):System.Windows.Data.IValueConverter
    {
        public object Convert(object value,Type type,object parameter,System.Globalization.CultureInfo culture)
        {
            string code=value?.ToString()??"";
            try{
                string name=code switch{
                    "en"=>owner.T("Angličtina","English","Angličtina"),"cs"=>owner.T("Čeština","Czech","Čeština"),"sk"=>owner.T("Slovenština","Slovak","Slovenčina"),
                    "de"=>owner.T("Němčina","German","Nemčina"),"fr"=>owner.T("Francouzština","French","Francúzština"),"es"=>owner.T("Španělština","Spanish","Španielčina"),
                    "it"=>owner.T("Italština","Italian","Taliančina"),"pt"=>owner.T("Portugalština","Portuguese","Portugalčina"),"pl"=>owner.T("Polština","Polish","Poľština"),_=>code};
                return name+" ("+(code=="cs"?"CZ":code.ToUpperInvariant())+")";
            }catch{return code;}
        }
        public object ConvertBack(object value,Type type,object parameter,System.Globalization.CultureInfo culture)=>System.Windows.Data.Binding.DoNothing;
    }
    // Test the visible control surface, not just assignments to IsChecked.
    private void AssertInteractive(System.Windows.Controls.Control control)
    {
        UpdateLayout();
        if(!control.IsVisible||!control.IsEnabled||control.ActualWidth<=0||control.ActualHeight<=0)
            throw new InvalidOperationException("Control not interactive: "+control.Name);
        var center=control.TranslatePoint(new System.Windows.Point(control.ActualWidth/2,control.ActualHeight/2),DesignSurface);
        var hit=DesignSurface.InputHitTest(center) as DependencyObject;
        if(hit==null||!(ReferenceEquals(hit,control)||control.IsAncestorOf(hit)))
            throw new InvalidOperationException("Control hit target obstructed: "+control.Name);
    }
    private void SelectSmokeRadio(RadioButton radio)
    {
        AssertInteractive(radio);
        var peer=new System.Windows.Automation.Peers.RadioButtonAutomationPeer(radio);
        ((System.Windows.Automation.Provider.ISelectionItemProvider)peer.GetPattern(System.Windows.Automation.Peers.PatternInterface.SelectionItem)!).Select();
        if(radio.IsChecked!=true)throw new InvalidOperationException("Radio selection failed: "+radio.Name);
    }
    private void ToggleSmokeCheck(CheckBox box)
    {
        AssertInteractive(box);
        bool was=box.IsChecked==true;
        var peer=new System.Windows.Automation.Peers.CheckBoxAutomationPeer(box);
        ((System.Windows.Automation.Provider.IToggleProvider)peer.GetPattern(System.Windows.Automation.Peers.PatternInterface.Toggle)!).Toggle();
        if((box.IsChecked==true)==was)throw new InvalidOperationException("Switch did not toggle: "+box.Name);
    }
    internal void RunUiSmoke(string screenshot)
    {
        if(!IsLoaded)throw new InvalidOperationException("Window not loaded");
        if(Icon==null||!ShowInTaskbar)throw new InvalidOperationException("Main window branding missing");
        using(var smallIcon=new System.Drawing.Icon(Path.Combine(AppContext.BaseDirectory,"GameLingo.ico"),16,16)){
            if(smallIcon.Width!=16||smallIcon.Height!=16)throw new InvalidOperationException("Tray icon size mismatch");
        }
        Overlay.RunOverlaySmoke();
        Nav3.IsChecked=true;ShowPage(3);UpdateLayout();
        AssertInteractive(StopShortcutModifiers);AssertInteractive(StopShortcutKey);
        StopShortcutModifiers.SelectedIndex=4;StopShortcutKey.SelectedIndex=12;
        AssertInteractive(ApplyStopShortcut);
        var applyPeer=new System.Windows.Automation.Peers.ButtonAutomationPeer(ApplyStopShortcut);
        ((System.Windows.Automation.Provider.IInvokeProvider)applyPeer.GetPattern(System.Windows.Automation.Peers.PatternInterface.Invoke)!).Invoke();
        // ButtonAutomationPeer dispatches OnClick; drain queued input before checking.
        Dispatcher.Invoke(()=>{},System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        if(stopShortcut!=new StopShortcut(6,0x41)||!StopShortcutStatus.Text.Contains("Ctrl+Shift+A"))throw new InvalidOperationException("Shortcut UI not applied");
        AssertInteractive(ResetStopShortcut);
        var resetPeer=new System.Windows.Automation.Peers.ButtonAutomationPeer(ResetStopShortcut);
        ((System.Windows.Automation.Provider.IInvokeProvider)resetPeer.GetPattern(System.Windows.Automation.Peers.PatternInterface.Invoke)!).Invoke();
        Dispatcher.Invoke(()=>{},System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        if(stopShortcut!=StopShortcut.Default)throw new InvalidOperationException("Default shortcut not restored");
        var nav=new[]{Nav0,Nav1,Nav2,Nav3,Nav4,Nav5,Nav6,Nav7};
        var pages=new FrameworkElement[]{Page0,Page1,Page2,Page3,Page4,Page5,Page6,Page7};
        for(int i=0;i<8;i++){nav[i].IsChecked=true;UpdateLayout();if(pages.Where((p,j)=>p.Visibility!=(j==i?Visibility.Visible:Visibility.Collapsed)).Any())throw new InvalidOperationException("Navigation mismatch "+i);}
        Nav0.IsChecked=true;
        ShowPage(0);
        StandardTile.IsChecked=true;BalancedTile.IsChecked=true;
        UpdateLayout();
        if(RightCard3.TranslatePoint(new System.Windows.Point(0,RightCard3.ActualHeight),DesignSurface).Y>900||RightCard3.ActualHeight<250)throw new InvalidOperationException("Right panel clipped");
        foreach(var card in new FrameworkElement[]{RightCard0,RightCard1,RightCard2,RightCard3,StatusTiles})
        {
            var origin=card.TranslatePoint(new System.Windows.Point(0,0),DesignSurface);
            var bottom=card.TranslatePoint(new System.Windows.Point(card.ActualWidth,card.ActualHeight),DesignSurface);
            if(origin.X<0||origin.Y<0||bottom.X>1648||bottom.Y>928||card.ActualWidth<=0||card.ActualHeight<=0)
                throw new InvalidOperationException("Dashboard element outside design surface: "+card.Name);
        }
        if(StatusTiles.Children.Count!=4||RightPanel.Children.Count!=4)
            throw new InvalidOperationException("Dashboard must contain four status and four settings cards");
        AutoTile.IsChecked=true;UpdateLayout();
        if(!FastTile.IsEnabled||!StableTile.IsEnabled||!CompareSimilar.IsEnabled)throw new InvalidOperationException("Automatic mode options disabled");
        StandardTile.IsChecked=true;UpdateLayout();
        if(FastTile.IsEnabled||BalancedTile.IsEnabled||StableTile.IsEnabled||CompareSimilar.IsEnabled||StandardTile.IsChecked!=true)throw new InvalidOperationException("Automatic options leaked into standard mode");
        // Isolated UI fixture: verify separate profiles restore their own values.
        var originalProfiles=profiles;
        profiles=[new Profile{Name="Výchozí",Ui="cs",FullScreenAutomatic=true,Stability=AutomaticOcrStability.Stable,CompareSimilarText=false},new Profile{Name="Ruční",Ui="cs",Stability=AutomaticOcrStability.Fast}];
        RefreshProfiles(0);UpdateLayout();
        if(!AutoTile.IsChecked.GetValueOrDefault()||!StableTile.IsChecked.GetValueOrDefault()||CompareSimilar.IsChecked!=false)throw new InvalidOperationException("Automatic profile not restored");
        var snapshot=Current();
        if(!snapshot.FullScreenAutomatic||snapshot.Stability!=AutomaticOcrStability.Stable||snapshot.CompareSimilarText)throw new InvalidOperationException("Automatic UI snapshot incorrect");
        ProfileList.SelectedIndex=1;UpdateLayout();
        if(StandardTile.IsChecked!=true||FastTile.IsChecked!=true||FastTile.IsEnabled||CompareSimilar.IsChecked!=true)throw new InvalidOperationException("Standard profile not restored");
        AutoTile.IsChecked=true;StandardTile.IsChecked=true;
        if(FastTile.IsChecked!=true)throw new InvalidOperationException("Mode switch discarded automatic speed");
        ProfileList.SelectedIndex=0;UpdateLayout();
        if(StableTile.IsChecked!=true||CompareSimilar.IsChecked!=false)throw new InvalidOperationException("Profile settings leaked");
        profiles=originalProfiles;RefreshProfiles(0);
        StandardTile.IsChecked=true;Nav2.IsChecked=true;UpdateLayout();
        int before=zones.Count;
        if(RemoveZone.IsEnabled)throw new InvalidOperationException("Last zone removable");
        AddZoneClicked(AddZone,new RoutedEventArgs());
        if(zones.Count!=before+1||!RemoveZone.IsEnabled)throw new InvalidOperationException("Add zone failed");
        ReplaceOriginal.IsChecked=true;
        if(OutputRegion.IsEnabled||!zones[ZoneList.SelectedIndex].ReplaceOriginal)throw new InvalidOperationException("Replacement mode not applied");
        ReplaceOriginal.IsChecked=false;
        if(!OutputRegion.IsEnabled)throw new InvalidOperationException("Output selection not restored");
        RemoveZoneClicked(RemoveZone,new RoutedEventArgs());
        if(zones.Count!=before)throw new InvalidOperationException("Remove zone failed");
        // Exercise controls on the visible dashboard, including hit testing and UI Automation.
        Nav0.IsChecked=true;ShowPage(0);UpdateLayout();
        SelectSmokeRadio(AutoTile);
        foreach(var speed in new[]{FastTile,BalancedTile,StableTile}){
            SelectSmokeRadio(speed);
            var expected=speed==FastTile?AutomaticOcrStability.Fast:speed==StableTile?AutomaticOcrStability.Stable:AutomaticOcrStability.Balanced;
            if(Current().Stability!=expected)throw new InvalidOperationException("Processing speed not propagated");
        }
        foreach(var box in new[]{CompareSimilar,FixedDropout,FixedBackground,FixedPlacement}){
            if(box.IsChecked!=true)ToggleSmokeCheck(box);
            ToggleSmokeCheck(box);
        }
        AssertInteractive(OcrModule);
        OcrModule.SelectedIndex=0;
        if(FallbackOcr.IsChecked==true)ToggleSmokeCheck(FallbackOcr);
        OcrModule.SelectedIndex=1;
        if(FallbackOcr.IsEnabled||GpuCapture.IsEnabled||!ForegroundChoice.IsEnabled||!BackgroundChoice.IsEnabled)
            throw new InvalidOperationException("Automatic mode dependency mismatch");
        var options=Current();
        if(!OcrModule.IsEnabled||!FixedDropout.IsEnabled||!FixedBackground.IsEnabled||!FixedPlacement.IsEnabled||
            !options.PreferTesseract||options.AllowOcrFallback||options.CompareSimilarText||options.ProtectDropout||options.ReconstructBackground||options.StabilizePlacement)
            throw new InvalidOperationException("OCR settings are not connected");
        SelectSmokeRadio(StandardTile);
        if(!GpuCapture.IsEnabled||FixedDropout.IsEnabled||FixedBackground.IsEnabled||FixedPlacement.IsEnabled||OcrModule.SelectedIndex!=1)
            throw new InvalidOperationException("Mode-specific settings regression");
        ApplyProfileSettings(originalProfiles[0]);
        // No real capture or external translation in this smoke test.
        var priorSource=Display.SelectedItem;
        Display.SelectedItem=null;
        if(TryGetRegionSource(out _,out _)||Status.Text!=T("Vyber zdroj obrazu v Nastavení.","Choose a capture source in Settings.","Vyber zdroj obrazu v Nastaveniach."))
            throw new InvalidOperationException("Missing capture source silently accepted");
        Display.SelectedItem=priorSource;
        AutoTile.IsChecked=true;
        if(TryGetRegionSource(out _,out _))throw new InvalidOperationException("Manual region command enabled in automatic mode");
        StandardTile.IsChecked=true;
        Nav2.IsChecked=true;ShowPage(2);
        Status.Text="UI smoke";UpdateLayout();
        if(PageStatus2.Text!=Status.Text)throw new InvalidOperationException("Status hidden on secondary page");
        Options.IsEnabled=false;StopButton.IsEnabled=true;UpdateLayout();
        if(Nav0.IsEnabled||HeaderStop.Visibility!=Visibility.Visible||!HeaderStop.IsEnabled)throw new InvalidOperationException("Busy controls mismatch");
        StopButton.IsEnabled=false;Options.IsEnabled=true;UpdateLayout();
        if(!Nav0.IsEnabled||HeaderStop.Visibility!=Visibility.Collapsed)throw new InvalidOperationException("Idle controls mismatch");
        Status.Text=T("Vyber zdroj a povol překlad v Nastavení.","Choose a source and allow translation in Settings.","Vyber zdroj a povoľ preklad v Nastaveniach.");
        Nav0.IsChecked=true;
        AutoTile.IsChecked=true;BalancedTile.IsChecked=true;UpdateLayout();
        if(LaunchCaption.Text!="Spustit překlad"||GameLabel.Text!="Rozpoznávat")throw new InvalidOperationException("Czech preview label regression");
        if(DesignSurface.ActualWidth!=1648||DesignSurface.ActualHeight!=928||StartButton.ActualWidth<400)
            throw new InvalidOperationException("Unexpected dashboard layout");
        foreach(var lang in new[]{"en","sk","cs"}){
            Ui.SelectedItem=lang;UpdateLayout();
            var expected=lang=="en"?"Start translation":lang=="sk"?"Spustiť preklad":"Spustit překlad";
            if(LaunchCaption.Text!=expected||!Equals(Resources["L.Translation"],T("Překlad","Translation","Preklad"))||!Equals(AutoTile.ToolTip,Resources["L.AutoHint"]))
                throw new InvalidOperationException("Localization regression: "+lang);
            foreach(var page in nav){page.IsChecked=true;UpdateLayout();}
            Nav0.IsChecked=true;UpdateLayout();
            Status.Text=T("Vyber zdroj a povol překlad v Nastavení.","Choose a source and allow translation in Settings.","Vyber zdroj a povoľ preklad v Nastaveniach.");
            UpdateLayout();
            CaptureUiScreenshot(lang=="cs"?screenshot:Path.Combine(Path.GetDirectoryName(screenshot)!,Path.GetFileNameWithoutExtension(screenshot)+"-"+lang+".png"));
        }
    }
    private void CaptureUiScreenshot(string screenshot)
    {
        var bitmap=new System.Windows.Media.Imaging.RenderTargetBitmap(1648,928,96,96,System.Windows.Media.PixelFormats.Pbgra32);
        // Render unscaled design coordinates independently of runner DPI.
        var visual=new System.Windows.Media.DrawingVisual();
        using(var dc=visual.RenderOpen())dc.DrawRectangle(new System.Windows.Media.VisualBrush(DesignSurface),null,new Rect(0,0,1648,928));
        bitmap.Render(visual);
        var encoder=new System.Windows.Media.Imaging.PngBitmapEncoder();
        encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
        using var output=File.Create(screenshot);encoder.Save(output);
    }
    private nint WindowMessage(nint h,int message,nint w,nint l,ref bool handled)
    {
        if(message==0x0312 && hotkey && w==stopShortcutId){handled=true;Stop();Restore();}
        return 0;
    }
    private void Restore(){if(closing)return;Show();WindowState=WindowState.Normal;Activate();}
    private void ApplyLanguage()
    {
        ApplyShellLanguage();
        LocalizeStopShortcut();
        RefreshSessionStatistics();
        UiLabel.Text=T("Jazyk aplikace","App language","Jazyk aplikácie");
        ProfileLabel.Text=T("Herní profily","Game profiles","Herné profily");
        ResetDefaults.Content=T("Obnovit výchozí","Restore defaults","Obnoviť predvolené");
        LegacyMigrationPanel.Visibility=legacyPixels?Visibility.Visible:Visibility.Collapsed;
        LegacyMigrationHint.Text=T("Zadej původní polohu a rozměry společného zdroje všech starších profilů v pixelech. Originál se zálohuje. Nepřeváděj profily z různých zdrojů společně.","Enter the original pixel position and dimensions of the common source for all legacy profiles. The original will be backed up. Do not convert profiles from different sources together.","Zadaj pôvodnú polohu a rozmery spoločného zdroja všetkých starších profilov v pixeloch. Originál sa zálohuje. Neprevádzaj profily z rôznych zdrojov spoločne.");
        LegacyWidthLabel.Text=T("Šířka","Width","Šírka");LegacyHeightLabel.Text=T("Výška","Height","Výška");
        MigrateLegacy.Content=T("Převést starší profily","Convert legacy profiles","Previesť staršie profily");
        NewProfile.Content=T("Nový","New","Nový");SaveProfile.Content=T("Uložit","Save","Uložiť");DeleteProfile.Content=T("Smazat","Delete","Odstrániť");
        SourceLabel.Text=T("Zdroj obrazu · monitor nebo viditelné okno","Capture source · monitor or visible window","Zdroj obrazu · monitor alebo viditeľné okno");
        RefreshSources.Content=T("Obnovit seznam","Refresh sources","Obnoviť zoznam");
        GameLabel.Text=T("Rozpoznávat","Recognize","Rozpoznávať");TargetLabel.Text=T("Překládat do","Translate into","Prekladať do");
        GpuCapture.Content=T("GPU snímání (DXGI / D3D11)","GPU capture (DXGI / D3D11)","GPU snímanie (DXGI / D3D11)");
        Automatic.Content=T("Automatický OCR (stabilizace textu)","Automatic OCR (text stabilization)","Automatické OCR (stabilizácia textu)");
        Cache.Content=T("Překladová cache v paměti","In-memory translation cache","Prekladová cache v pamäti");
        PersistentCache.Content=T("Ukládat překlady také na disk (volitelné)","Also save translations to disk (optional)","Ukladať preklady aj na disk (voliteľné)");
        History.Content=T("Historie dialogu (poslední 3 překlady)","Dialogue history (last 3 translations)","História dialógu (posledné 3 preklady)");
        ReplaceOriginal.Content=T("Překrýt původní text v této oblasti","Replace original text in this region","Prekryť pôvodný text v tejto oblasti");
        RegionsLabel.Text=T("Oblasti překladu (1–10)","Translation regions (1–10)","Oblasti prekladu (1–10)");
        AddZone.Content=T("Přidat","Add","Pridať");RemoveZone.Content=T("Odebrat","Remove","Odobrať");
        DetectRegion.Content=T("Najít oblast titulků automaticky","Find subtitle region automatically","Nájsť oblasť titulkov automaticky");
        InputRegion.Content=T("Vybrat OCR","Select OCR","Vybrať OCR");OutputRegion.Content=T("Vybrat titulky","Select subtitles","Vybrať titulky");
        StyleLabel.Text=T("Vzhled titulků","Subtitle appearance","Vzhľad titulkov");
        SizeLabel.Text=T("Velikost písma","Font size","Veľkosť písma");
        ForegroundLabel.Text=T("Barva textu","Text color","Farba textu");BackgroundLabel.Text=T("Pozadí","Background","Pozadie");
        GlossaryLabel.Text=T("Slovník: originál | chybný překlad | správný překlad","Glossary: original | wrong translation | corrected translation","Slovník: originál | chybný preklad | správny preklad");
        ConsentText.Text=T("Povolím odesílat OCR text a jazyky službám Google, Microsoft a MyMemory přes HTTPS. Nesnímej citlivý obsah.","Allow OCR text and languages to be sent to Google, Microsoft and MyMemory over HTTPS. Avoid sensitive content.","Povolím odosielať OCR text a jazyky službám Google, Microsoft a MyMemory cez HTTPS. Nesnímaj citlivý obsah.");
        CaptureState.Text=T("Zastaveno","Stopped","Zastavené");OcrState.Text=T("Neaktivní","Inactive","Neaktívne");TranslationState.Text=T("Zastaveno","Stopped","Zastavené");StatusHeading.Text=T("Stav","Status","Stav");
        LaunchCaption.Text=T("Spustit překlad","Start translation","Spustiť preklad");StopButton.Content=T("■ Zastavit","■ Stop","■ Zastaviť");HeaderStop.Content=StopButton.Content;
        ClearCache.Content=T("Vymazat cache","Clear cache","Vymazať cache");UpdateButtonCaption();
        WhatsNew.Content=T("Co je nového","What’s new","Čo je nové");
        ReleasesButton.Content=T("Historie vydání","Release history","História vydaní");
        RefreshStopShortcutHelp();
        RefreshZones(ZoneList.SelectedIndex);
    }
    private void UiChanged(object s,SelectionChangedEventArgs e){if(ready&&Ui.SelectedItem is string v&&v!=ui){ui=v;ApplyLanguage();Status.Text=storageOk?T("Jazyk změněn. Nastavení ulož v herním profilu.","Language changed. Save settings in the game profile.","Jazyk zmenený. Nastavenia ulož v hernom profile."):T("Poškozený soubor profilů – ukládání blokováno.","Invalid profile file – saving blocked.","Poškodený súbor profilov – ukladanie blokované.");}}
    private void RefreshSourcesList(){
        var previous=Display.SelectedItem as CaptureSource;
        var sources=Native.Sources();Display.ItemsSource=sources;
        Display.SelectedItem=previous==null?null:sources.FirstOrDefault(s=>s.Handle==previous.Handle&&(s.Handle==0?s.Display==previous.Display:s.ProcessId==previous.ProcessId));
        if(Display.SelectedItem==null)Status.Text=T("Vyber zdroj obrazu v Nastavení.","Choose a capture source in Settings.","Vyber zdroj obrazu v Nastaveniach.");
    }
    private void RefreshClicked(object s,RoutedEventArgs e)=>RefreshSourcesList();
    private void DisplayChanged(object s,SelectionChangedEventArgs e)
    {
        if(!ready)return;
        if(Display.SelectedItem is CaptureSource source)
            Status.Text=T("Vybraný zdroj: ","Selected source: ","Vybraný zdroj: ")+source.Title;
        else Status.Text=T("Vyber zdroj obrazu v Nastavení.","Choose a capture source in Settings.","Vyber zdroj obrazu v Nastaveniach.");
    }
    private void ReportUnavailableSource()=>Status.Text=T("Zdroj snímání není dostupný.","Capture source unavailable.","Zdroj snímania nie je dostupný.");
    private bool TryGetRegionSource(out CaptureSource source,out Rectangle bounds)
    {
        source=null!;bounds=Rectangle.Empty;
        if(session!=null||updateSession!=null||AutoTile.IsChecked==true)return false;
        if(ZoneList.SelectedIndex<0||ZoneList.SelectedIndex>=zones.Count){
            Status.Text=T("Vyber oblast OCR.","Select an OCR region.","Vyber oblasť OCR.");
            return false;
        }
        if(Display.SelectedItem is not CaptureSource selected){
            Status.Text=T("Vyber zdroj obrazu v Nastavení.","Choose a capture source in Settings.","Vyber zdroj obrazu v Nastaveniach.");
            return false;
        }
        bounds=selected.Bounds();
        if(bounds.IsEmpty||!Forms.SystemInformation.VirtualScreen.Contains(bounds)){ReportUnavailableSource();return false;}
        source=selected;return true;
    }
    private void RefreshProfiles(int index)
    {
        ProfileList.ItemsSource=null;ProfileList.ItemsSource=profiles;ProfileList.SelectedIndex=index;
        NewProfile.IsEnabled=storageOk&&profiles.Count<100;SaveProfile.IsEnabled=storageOk&&index>=0;ResetDefaults.IsEnabled=storageOk&&index>=0;DeleteProfile.IsEnabled=storageOk&&profiles.Count>1&&index>=0;
    }
    private void ProfileChanged(object s,SelectionChangedEventArgs e)
    {
        if(!ready||ProfileList.SelectedItem is not Profile p)return;
        active=p;
        ApplyProfileSettings(p);
        if(!previewSmoke&&!updateCandidate&&storageOk){try{store.Remember(p.Name);}catch(IOException){}catch(UnauthorizedAccessException){}}
    }
    private void ApplyProfileSettings(Profile p)
    {
        ProfileName.Text=p.Name;GameLanguage.SelectedItem=p.Source;TargetLanguage.SelectedItem=p.Target;
        Ui.SelectedItem=p.Ui;GpuCapture.IsChecked=p.GpuCapture;Automatic.IsChecked=p.Automatic;Cache.IsChecked=p.Cache;PersistentCache.IsChecked=p.PersistentCache;History.IsChecked=p.History;FontSizeSlider.Value=p.FontSize;
        ForegroundChoice.ItemsSource=fg.Append(p.Foreground).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        BackgroundChoice.ItemsSource=bg.Append(p.Background).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        ForegroundChoice.SelectedItem=fg.FirstOrDefault(c=>string.Equals(c,p.Foreground,StringComparison.OrdinalIgnoreCase))??p.Foreground;BackgroundChoice.SelectedItem=bg.FirstOrDefault(c=>string.Equals(c,p.Background,StringComparison.OrdinalIgnoreCase))??p.Background;
        AutoTile.IsChecked=p.FullScreenAutomatic;StandardTile.IsChecked=!p.FullScreenAutomatic;
        switch(p.Stability){case AutomaticOcrStability.Fast:FastTile.IsChecked=true;break;case AutomaticOcrStability.Stable:StableTile.IsChecked=true;break;default:BalancedTile.IsChecked=true;break;}
        OcrModule.SelectedIndex=p.PreferTesseract?1:0;FallbackOcr.IsChecked=p.AllowOcrFallback;
        FixedDropout.IsChecked=p.ProtectDropout;FixedBackground.IsChecked=p.ReconstructBackground;FixedPlacement.IsChecked=p.StabilizePlacement;
        CompareSimilar.IsChecked=p.CompareSimilarText;ModeChanged(this,new RoutedEventArgs());
        Glossary.Text=string.Join(Environment.NewLine,p.Glossary.Select(g=>$"{g.Original} | {g.Incorrect} | {g.Correct}"));
        zones=[..p.Zones];RefreshZones(0);
    }
    private Profile Current()
    {
        var rules=new List<GlossaryRule>();
        foreach(var line in Glossary.Text.Split('\n',StringSplitOptions.RemoveEmptyEntries)){
            if(string.IsNullOrWhiteSpace(line))continue;
            var parts=line.Split('|',StringSplitOptions.TrimEntries);
            if(parts.Length!=3)throw new UiError(T("Slovník: originál | chybný překlad | správný překlad","Glossary: original | incorrect | correct","Slovník: originál | chybný preklad | správny preklad"));
            rules.Add(new(parts[0],parts[1],parts[2]));
        }
        var p=new Profile{Name=ProfileName.Text.Trim(),Source=(string)GameLanguage.SelectedItem,Target=(string)TargetLanguage.SelectedItem,
            Ui=ui,GpuCapture=GpuCapture.IsChecked==true,Automatic=Automatic.IsChecked==true,Cache=Cache.IsChecked==true,PersistentCache=PersistentCache.IsChecked==true,History=History.IsChecked==true,FontSize=FontSizeSlider.Value,
            FullScreenAutomatic=AutoTile.IsChecked==true,Stability=FastTile.IsChecked==true?AutomaticOcrStability.Fast:StableTile.IsChecked==true?AutomaticOcrStability.Stable:AutomaticOcrStability.Balanced,
            PreferTesseract=OcrModule.SelectedIndex==1,AllowOcrFallback=FallbackOcr.IsChecked==true,
            ProtectDropout=FixedDropout.IsChecked==true,ReconstructBackground=FixedBackground.IsChecked==true,StabilizePlacement=FixedPlacement.IsChecked==true,
            CompareSimilarText=CompareSimilar.IsChecked==true,Foreground=(string)ForegroundChoice.SelectedItem,Background=(string)BackgroundChoice.SelectedItem,Zones=[..zones],Glossary=rules};
        if(!p.Valid)throw new UiError(T("Neplatný profil.","Invalid profile.","Neplatný profil."));
        return p;
    }
    private void ResetDefaultsClicked(object s,RoutedEventArgs e)
    {
        if(session!=null||!storageOk||ProfileList.SelectedItem is not Profile p)return;
        if(MessageBox.Show(T("Obnovit aktuální nastavení? Uložené profily zůstanou zachovány.","Reset current settings? Saved profiles will be preserved.","Obnoviť aktuálne nastavenia? Uložené profily zostanú zachované."),"GameLingo",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;
        ApplyProfileSettings(new Profile{Name=p.Name,Ui=ui,Glossary=[..p.Glossary]});
        Status.Text=T("Výchozí nastavení obnoveno. Profil uložíš tlačítkem Uložit.","Defaults restored. Use Save to update the profile.","Predvolené nastavenia obnovené. Profil uložíš tlačidlom Uložiť.");
    }
    private void MigrateLegacyClicked(object s,RoutedEventArgs e)
    {
        if(previewSmoke||updateCandidate||!legacyPixels||storageOk||session!=null||updateSession!=null)return;
        if(!int.TryParse(LegacyX.Text,out int x)||!int.TryParse(LegacyY.Text,out int y)||
           !int.TryParse(LegacyWidth.Text,out int w)||!int.TryParse(LegacyHeight.Text,out int h)||
           !new ScreenRect(x,y,w,h).ValidPositioned){
            Status.Text=T("Zadej platné původní souřadnice a rozměry.","Enter valid original source coordinates and dimensions.","Zadaj platné pôvodné súradnice a rozmery.");return;
        }
        if(MessageBox.Show(T("Potvrď, že všechny starší profily používaly tento zdroj. Nepodporované volby (automatické přiřazení EXE, styl a rozsah písma) zůstanou v záloze.",
            "Confirm that all legacy profiles used these source bounds. Unsupported options (automatic EXE association, style and font range) remain in the backup.",
            "Potvrď, že všetky staršie profily používali tento zdroj. Nepodporované voľby (automatické priradenie EXE, štýl a rozsah písma) zostanú v zálohe."),
            "GameLingo",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
        try{
            profiles=store.MigrateLegacyPixels(new ScreenRect(x,y,w,h),ui,out var backup);
            storageOk=true;legacyPixels=false;LegacyMigrationPanel.Visibility=Visibility.Collapsed;RefreshProfiles(store.LastIndex(profiles));
            Status.Text=T("Profily převedeny. Záloha: ","Profiles converted. Backup: ","Profily prevedené. Záloha: ")+Path.GetFileName(backup);
        }catch(Exception){Status.Text=T("Převod se nezdařil. Zkontroluj původní souřadnice a velikost oblastí; původní data nebyla úmyslně odstraněna.","Conversion failed. Check original coordinates and region sizes; original data was not intentionally removed.","Prevod zlyhal. Skontroluj pôvodné súradnice a veľkosť oblastí; pôvodné údaje neboli úmyselne odstránené.");}
    }
    private void NewProfileClicked(object s,RoutedEventArgs e){if(!storageOk||profiles.Count>=100)return;var n=1;var prefix=T("Profil ","Profile ","Profil ");while(profiles.Any(p=>string.Equals(p.Name,prefix+n,StringComparison.OrdinalIgnoreCase)))n++;profiles.Add(new(){Name=prefix+n,Ui=ui});RefreshProfiles(profiles.Count-1);Status.Text=T("Nový profil. Změny potvrď tlačítkem Uložit.","New profile. Confirm changes with Save.","Nový profil. Zmeny potvrď tlačidlom Uložiť.");}
    private void SaveClicked(object s,RoutedEventArgs e)
    {
        try{if(!storageOk)throw new UiError(T("Původní soubor profilů je neplatný.","Original profile file is invalid.","Pôvodný súbor profilov je neplatný."));
            var index=ProfileList.SelectedIndex;if(index<0||index>=profiles.Count)return;var p=Current();if(profiles.Where((_,i)=>i!=index).Any(x=>string.Equals(x.Name,p.Name,StringComparison.OrdinalIgnoreCase)))throw new UiError(T("Profil s tímto názvem již existuje.","A profile with this name already exists.","Profil s týmto názvom už existuje."));var next=new List<Profile>(profiles);next[index]=p;store.Save(next);profiles=next;RefreshProfiles(index);Status.Text=T("Uloženo.","Saved.","Uložené.");}
        catch(Exception ex){Status.Text=LocalError(ex);}
    }
    private void DeleteClicked(object s,RoutedEventArgs e)
    {
        if(profiles.Count<=1||ProfileList.SelectedIndex<0||!storageOk||MessageBox.Show(T("Smazat profil?","Delete profile?","Odstrániť profil?"),"GameLingo",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;
        try{var next=new List<Profile>(profiles);next.RemoveAt(ProfileList.SelectedIndex);store.Save(next);profiles=next;RefreshProfiles(0);}catch(Exception ex){Status.Text=LocalError(ex);}
    }
    private void RefreshZones(int selected)
    {
        refreshingZones=true;
        try{
            ZoneList.ItemsSource=zones.Select((z,i)=>$"{i+1:00}  ·  OCR {z.Input.X:P0}, {z.Input.Y:P0}  /  {T("Titulky","Subtitles","Titulky")} {z.EffectiveOutput.X:P0}, {z.EffectiveOutput.Y:P0}").ToList();
            ZoneList.SelectedIndex=zones.Count==0?-1:Math.Clamp(selected,0,zones.Count-1);
        }finally{refreshingZones=false;}
        SyncZoneControls();
    }
    private void SyncZoneControls()
    {
        int i=ZoneList.SelectedIndex;refreshingZones=true;
        try{
            bool manual=AutoTile.IsChecked!=true;
            bool selected=i>=0&&i<zones.Count;
            ZoneList.IsEnabled=manual;AddZone.IsEnabled=manual&&zones.Count<10;RemoveZone.IsEnabled=manual&&selected&&zones.Count>1;
            InputRegion.IsEnabled=manual&&selected;DetectRegion.IsEnabled=manual&&selected;
            ReplaceOriginal.IsEnabled=manual&&selected;
            ReplaceOriginal.IsChecked=selected&&zones[i].ReplaceOriginal;
            OutputRegion.IsEnabled=manual&&selected&&!zones[i].ReplaceOriginal;
        }finally{refreshingZones=false;}
    }
    private void ZoneChanged(object s,SelectionChangedEventArgs e){if(ready&&!refreshingZones)SyncZoneControls();}
    private void ReplaceOriginalChanged(object s,RoutedEventArgs e)
    {
        if(!ready||refreshingZones)return;
        int i=ZoneList.SelectedIndex;if(i<0||i>=zones.Count)return;
        zones[i]=zones[i] with{ReplaceOriginal=ReplaceOriginal.IsChecked==true};RefreshZones(i);
    }
    private void AddZoneClicked(object s,RoutedEventArgs e)
    {
        if(zones.Count>=10)return;
        for(int y=0;y<5;y++)for(int x=0;x<2;x++){
            var input=new Region(.03+x*.50,.02+y*.19,.44,.08);
            var output=new Region(input.X,input.Y+.09,input.W,.08);
            var next=new Zone(input,output);
            if(RegionLayout.Compatible(zones.Append(next).ToArray(),true)){
                zones.Add(next);RefreshZones(zones.Count-1);return;
            }
        }
        Status.Text=T("Není volná oblast. Uprav stávající zóny.","No free region. Adjust existing zones.","Nie je voľná oblasť. Uprav existujúce zóny.");
    }
    private void RemoveZoneClicked(object s,RoutedEventArgs e){var i=ZoneList.SelectedIndex;if(zones.Count>1&&i>=0){zones.RemoveAt(i);RefreshZones(Math.Min(i,zones.Count-1));}}
    private async void PickInput(object s,RoutedEventArgs e)=>await Pick(true);
    private async void PickOutput(object s,RoutedEventArgs e)=>await Pick(false);
    private async Task Pick(bool input)
    {
        if(!TryGetRegionSource(out var source,out var bounds))return;
        var index=ZoneList.SelectedIndex;
        using var cts=new CancellationTokenSource();session=cts;
        Options.IsEnabled=false;StartButton.IsEnabled=false;StopButton.IsEnabled=true;ClearCache.IsEnabled=false;
        Hide();try{
            await Task.Delay(180,cts.Token);
            if(source.Bounds()!=bounds){ReportUnavailableSource();return;}
            using var picker=new RegionPicker(bounds,T("Vyber oblast tažením · Esc = zrušit","Drag a region · Esc = Cancel","Vyber oblasť ťahaním · Esc = zrušiť"));regionDialog=picker;
            if(picker.ShowDialog()==Forms.DialogResult.OK && !cts.IsCancellationRequested && !closing && picker.Selected is Region region){
                if(source.Bounds()!=bounds){ReportUnavailableSource();return;}
                zones[index]=input?zones[index] with{Input=region}:zones[index] with{Output=region};RefreshZones(index);
                Status.Text=T("Oblast upravena. Ulož profil.","Region changed. Save your profile.","Oblasť upravená. Ulož profil.");
            }
        }catch(OperationCanceledException){}catch(Exception ex){if(!closing)Status.Text=LocalError(ex);}
        finally{regionDialog=null;session=null;if(!closing){Options.IsEnabled=true;StartButton.IsEnabled=true;StopButton.IsEnabled=false;ClearCache.IsEnabled=true;Restore();}}
    }
    private async void DetectClicked(object s,RoutedEventArgs e)
    {
        if(!TryGetRegionSource(out var source,out var initial))return;
        if(GameLanguage.SelectedItem is not string language){
            Status.Text=T("Vyber jazyk rozpoznávání.","Select the recognition language.","Vyber jazyk rozpoznávania.");return;
        }
        int index=ZoneList.SelectedIndex;bool useGpu=GpuCapture.IsChecked==true;
        bool preferTesseract=OcrModule.SelectedIndex==1,allowFallback=FallbackOcr.IsChecked==true;
        if(MessageBox.Show(T("Zobraz ve hře původní titulky. GameLingo během několika sekund prohledá spodní polovinu vybraného zdroje pouze lokálně. Výsledek před uložením potvrdíš.",
            "Show original subtitles in the game. GameLingo will locally scan the lower half of the selected source for a few seconds. Confirm the result before saving.",
            "Zobraz v hre pôvodné titulky. GameLingo niekoľko sekúnd lokálne preskúma spodnú polovicu zdroja. Výsledok pred uložením potvrdíš."),
            "GameLingo",MessageBoxButton.OKCancel)!=MessageBoxResult.OK)return;
        if(!hotkey){Status.Text=T("Klávesová zkratka není dostupná.","Stop hotkey unavailable.","Klávesová skratka nie je dostupná.");return;}
        using var cts=new CancellationTokenSource();session=cts;Options.IsEnabled=false;StartButton.IsEnabled=false;StopButton.IsEnabled=true;ClearCache.IsEnabled=false;Hide();
        try{
            var candidate=await Task.Run(async()=>{
                var token=cts.Token;await Task.Delay(1500,token);
                using var capture=new Capture(language,initial,useGpu,preferTesseract,allowFallback);
                var samples=new List<IReadOnlyList<TextLine>>();
                for(int i=0;i<5;i++){
                    token.ThrowIfCancellationRequested();
                    if(source.Bounds()!=initial||(source.Handle!=0&&Native.GetForegroundWindow()!=source.Handle))break;
                    var lines=capture.DetectLines(initial);
                    if(source.Bounds()!=initial||(source.Handle!=0&&Native.GetForegroundWindow()!=source.Handle))break;
                    if(lines!=null)samples.Add(lines);
                    if(i<4)await Task.Delay(700,token);
                }
                return SubtitleDetector.Suggest(samples);
            },cts.Token);
            cts.Token.ThrowIfCancellationRequested();
            if(source.Bounds()!=initial){ReportUnavailableSource();return;}
            if(candidate==null){Status.Text=T("Titulky nenalezeny. Zkus jinou scénu nebo ruční oblast.","No subtitle region found. Try another scene or select manually.","Titulky nenájdené. Skús inú scénu alebo ručnú oblasť.");return;}
            var selectedZone=zones[index];
            var output=selectedZone.Output;
            if(!selectedZone.ReplaceOriginal&&zones.Any(z=>Overlap(candidate,z.EffectiveOutput))){
                // Keep the existing output unless it conflicts with the detected input.
                var alternatives=new[]{new Region(.12,.30,.76,.12),new Region(.12,.10,.76,.12),new Region(.12,.86,.76,.12)};
                if(zones.Where((z,i)=>i!=index).Any(z=>Overlap(candidate,z.EffectiveOutput)))throw new UiError(T("Nalezená oblast překrývá výstup jiné oblasti.","Detected region overlaps another subtitle output.","Nájdená oblasť prekrýva výstup inej oblasti."));
                output=alternatives.FirstOrDefault(r=>!Overlap(candidate,r)&&zones.Where((z,i)=>i!=index).All(z=>!Overlap(z.Input,r)&&!Overlap(z.EffectiveOutput,r))) 
                    ?? throw new UiError(T("Není volná výstupní oblast titulků.","No free subtitle output region.","Nie je voľná výstupná oblasť titulkov."));
            }
            var proposed=selectedZone with{Input=candidate,Output=output};
            var proposedZones=zones.ToArray();proposedZones[index]=proposed;
            if(!RegionLayout.Compatible(proposedZones,useGpu))throw new UiError(T("Oblasti se překrývají nebo je nutné GPU snímání.","Overlapping regions or GPU capture required.","Oblasti sa prekrývajú alebo je potrebné GPU snímanie."));
            // Display the actual proposed rectangle on the selected source. The user must explicitly accept.
            using var preview=new DetectionPreview(initial,Native.Pixels(initial,candidate),Native.Pixels(initial,proposed.EffectiveOutput),
                T("Použít nalezenou oblast? Enter = ano, Esc = zrušit","Use detected region? Enter = accept, Esc = cancel","Použiť nájdenú oblasť? Enter = áno, Esc = zrušiť"));
            regionDialog=preview;
            if(preview.ShowDialog()==Forms.DialogResult.OK && !cts.IsCancellationRequested && !closing){
                if(source.Bounds()!=initial){ReportUnavailableSource();return;}
                zones[index]=proposed;RefreshZones(index);
                Status.Text=T("Oblast nalezena. Ulož profil.","Region found. Save your profile.","Oblasť nájdená. Ulož profil.");
            }
        }catch(OperationCanceledException){}catch(Exception ex){Status.Text=LocalError(ex);}
        finally{regionDialog=null;session=null;if(!closing){Options.IsEnabled=true;StartButton.IsEnabled=true;StopButton.IsEnabled=false;ClearCache.IsEnabled=true;Restore();}}
    }
    private static bool Overlap(Region a,Region b)=>RegionLayout.Overlap(a,b);
    private async void StartClicked(object s,RoutedEventArgs e)
    {
        if(previewSmoke||session!=null||updateSession!=null)return;
        bool automatic;
        if(!hotkey){ShowPage(3);Nav3.IsChecked=true;Status.Text=T("Klávesová zkratka je nedostupná. Nastav jinou v Nastavení.","Stop shortcut unavailable. Choose another in Settings.","Klávesová skratka je nedostupná. Nastav inú v Nastaveniach.");return;}
        if(Consent.IsChecked!=true){Status.Text=T("Povol online překlad v Nastavení.","Allow online translation in Settings.","Povoľ online preklad v Nastaveniach.");return;}
        if(Display.SelectedItem is not CaptureSource source){Status.Text=T("Vyber zdroj obrazu v Nastavení.","Choose a capture source in Settings.","Vyber zdroj obrazu v Nastaveniach.");return;}
        Profile p;
        try{
            p=Current();automatic=p.FullScreenAutomatic;
            if(source.Bounds().IsEmpty)throw new UiError(T("Zdroj snímání není dostupný.","Capture source unavailable.","Zdroj snímania nie je dostupný."));
            // Automatic capture always opens DXGI itself; GpuCapture belongs to standard mode.
            if(!automatic&&!RegionLayout.Compatible(p.Zones,p.GpuCapture))throw new UiError(T("Zóny se nesmí překrývat. Nahrazení originálu vyžaduje GPU snímání.","Zones must not overlap. Replacing original text requires GPU capture.","Zóny sa nesmú prekrývať. Nahradenie originálu vyžaduje GPU snímanie."));
        }catch(Exception ex){Status.Text=LocalError(ex);return;}
        if(automatic&&MessageBox.Show(T("Automatický režim čte celý vybraný zdroj. Rozpoznaný text může být odeslán Googlu, Microsoftu nebo MyMemory. Nezobrazuj citlivý obsah. Pokračovat?","Automatic mode reads the entire selected source. Recognized text may be sent to Google, Microsoft or MyMemory. Do not show sensitive content. Continue?","Automatický režim číta celý vybraný zdroj. Rozpoznaný text môže byť odoslaný Googlu, Microsoftu alebo MyMemory. Nezobrazuj citlivý obsah. Pokračovať?"),"GameLingo",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
        if(!p.Cache)memory.Clear();
        diagnosticObservations=diagnosticOcrCalls=diagnosticTranslationErrors=diagnosticElapsedMs=0;
        diagnosticMeasured=true;
        var diagnosticClock=Stopwatch.StartNew();
        CaptureState.Text=T("Spouští se","Starting","Spúšťa sa");OcrState.Text=T("Spouští se","Starting","Spúšťa sa");TranslationState.Text=T("Spouští se","Starting","Spúšťa sa");
        Status.Text=automatic?T("Spouštím automatický režim…","Starting automatic mode…","Spúšťam automatický režim…"):T("Spouštím standardní režim…","Starting standard mode…","Spúšťam štandardný režim…");
        var cts=new CancellationTokenSource();session=cts;
        Options.IsEnabled=false;StartButton.IsEnabled=false;StopButton.IsEnabled=true;ClearCache.IsEnabled=false;
        try{
            if(!automatic)foreach(var zone in p.Zones)overlays.Add(Overlay.Create(p,zone.ReplaceOriginal));
            Hide();
            await Task.Delay(200,cts.Token);
            if(automatic)await Task.Run(()=>RunAutomatic(source,p,p.Stability,p.CompareSimilarText,cts.Token),cts.Token);
            else await Task.Run(()=>Run(source,p,cts.Token),cts.Token);
            if(!closing)Status.Text=T("Překlad ukončen.","Translation ended.","Preklad ukončený.");
        }catch(OperationCanceledException){if(!closing)Status.Text=T("Překlad zastaven.","Translation stopped.","Preklad zastavený.");}catch(Exception ex){Status.Text=T("Překlad zastaven: ","Translation stopped: ","Preklad zastavený: ")+LocalError(ex);}
        finally{
            foreach(var overlay in overlays)overlay.Close();overlays.Clear();
            session=null;cts.Dispose();
            diagnosticElapsedMs=diagnosticClock.ElapsedMilliseconds;
            if(!closing){RefreshSessionStatistics();CaptureState.Text=T("Zastaveno","Stopped","Zastavené");OcrState.Text=T("Neaktivní","Inactive","Neaktívne");TranslationState.Text=T("Zastaveno","Stopped","Zastavené");RefreshCacheCaption();if(tray!=null)tray.Text="GameLingo";Options.IsEnabled=true;StartButton.IsEnabled=true;StopButton.IsEnabled=false;ClearCache.IsEnabled=true;Restore();}
        }
    }
    private async Task Run(CaptureSource source,Profile profile,CancellationToken token)
    {
        // A separate output never overlaps an OCR crop (RegionLayout.Compatible).
        // If replacement cannot be excluded natively, capture clean GDI pixels.
        bool cleanFallback=Dispatcher.Invoke(()=>profile.Zones.Any(z=>z.ReplaceOriginal)&&overlays.Any(o=>!o.ExcludedFromCapture));
        using var capture=new Capture(profile.Source,source.Bounds(),profile.GpuCapture&&!cleanFallback,profile.PreferTesseract,profile.AllowOcrFallback);
        Func<Rectangle,Bitmap>? clean=cleanFallback?r=>Dispatcher.Invoke(()=>Overlay.CaptureClean(overlays,r)):null;
        using var translator=new FallbackTranslator(profile.Cache&&profile.PersistentCache?diskCache:null);
        Dispatcher.Invoke(()=>{CaptureState.Text=capture.Backend.Split('·')[0].Trim();OcrState.Text=capture.Backend.Contains("Windows OCR")?"Windows OCR":"Tesseract";TranslationState.Text=T("Spuštěno","Running","Spustené");Status.Text=T("Snímání: ","Capture: ","Snímanie: ")+capture.Backend;if(tray!=null)tray.Text="GameLingo · "+capture.Backend;});
        var states=profile.Zones.Select(_=>new ZoneState()).ToArray();
        var text=new string[states.Length];Array.Fill(text,"");
        var history=profile.Zones.Select(_=>new CaptionHistory()).ToArray();
        var last=new long[states.Length];var zoneIndex=0;
        var previous=Rectangle.Empty;
        // A single network request can run while OCR continues. Results carry an epoch and
        // must still match the currently observed zone before any subtitle is shown.
        Task<string>? pending=null;int pendingZone=0;string pendingSource="";int epoch=0,pendingEpoch=0;
        long requestedAt=0,pendingRevision=0;
        bool SourceValid(Rectangle bounds)=>!bounds.IsEmpty&&source.Bounds()==bounds&&
            (source.Handle==0||Native.GetForegroundWindow()==source.Handle);
        void Reset()
        {
            epoch++;Array.Clear(text);Array.Clear(last);foreach(var h in history)h.Clear();
            states=profile.Zones.Select(_=>new ZoneState()).ToArray();capture.ResetFrame();
        }
        void Render(Rectangle bounds)
        {
            Dispatcher.Invoke(()=>{
                if(token.IsCancellationRequested||closing)return;
                bool valid=SourceValid(bounds);
                for(int z=0;z<overlays.Count;z++){
                    if(last[z]!=0&&Stopwatch.GetElapsedTime(last[z])>TimeSpan.FromSeconds(5)){
                        text[z]="";last[z]=0;states[z].InvalidateDisplay();
                    }
                    overlays[z].Render(valid?text[z]:"",valid?Native.Pixels(bounds,profile.Zones[z].EffectiveOutput):Rectangle.Empty);
                }
            });
        }
        try{
            while(!token.IsCancellationRequested){
                var bounds=source.Bounds();if(bounds.IsEmpty)throw new UiError(T("Zdroj snímání není dostupný.","Capture source unavailable.","Zdroj snímania nie je dostupný."));
                if(!SourceValid(bounds)){
                    if(previous!=Rectangle.Empty){Reset();previous=Rectangle.Empty;}
                    Render(Rectangle.Empty);await Task.Delay(250,token);continue;
                }
                if(bounds!=previous){Reset();previous=bounds;}
                int i=zoneIndex;zoneIndex=(zoneIndex+1)%states.Length;var zone=profile.Zones[i];
                var rect=Native.Pixels(bounds,zone.Input);
                if(!Forms.SystemInformation.VirtualScreen.Contains(rect))throw new UiError(T("Zdroj snímání není dostupný.","Capture source unavailable.","Zdroj snímania nie je dostupný."));
                diagnosticOcrCalls++;
                var priorBackend=capture.Backend;
                string? raw=capture.Read(rect,profile.Automatic,clean);
                token.ThrowIfCancellationRequested();
                if(priorBackend!=capture.Backend)Dispatcher.Invoke(()=>{OcrState.Text=capture.Backend.Split('·')[1].Trim();Status.Text=capture.Backend;});
                if(raw==null||!SourceValid(bounds)){
                    Reset();previous=Rectangle.Empty;Render(Rectangle.Empty);
                    await Task.Delay(180,token);continue;
                }
                diagnosticObservations++;
                var state=states[i];
                bool changed=state.Observe(raw,profile.Automatic);
                if(state.ShouldClearDisplay(profile.Automatic)){
                    text[i]="";last[i]=0;
                    state.InvalidateDisplay();
                }
                if(state.IsCurrent(state.Candidate))last[i]=Stopwatch.GetTimestamp();
                if(changed&&state.Candidate.Length==0){state.Accept("");text[i]="";}
                if(pending is {IsCompleted:true}){
                    try{
                        var translated=await pending;
                        var z=pendingZone;var candidate=pendingSource;
                        if(pendingEpoch==epoch&&states[z].Matches(candidate,pendingRevision)&&Stopwatch.GetElapsedTime(requestedAt)<=FallbackTranslator.RequestBudget+TimeSpan.FromSeconds(1)&&SourceValid(bounds)){
                            // Recheck the exact OCR crop after the request, not just a stale observation.
                            diagnosticOcrCalls++;
                            var confirmed=capture.Read(Native.Pixels(bounds,profile.Zones[z].Input),profile.Automatic,clean);
                            if(confirmed!=null&&SourceValid(bounds)){
                                diagnosticObservations++;
                                states[z].Observe(confirmed,profile.Automatic);
                                if(states[z].Matches(candidate,pendingRevision)&&states[z].CanTranslate(profile.Automatic)&&states[z].Accept(candidate)){
                                    if(profile.Cache)memory.Put(profile.Source+"|"+profile.Target+"|"+candidate,translated);
                                    text[z]=history[z].Add(profile.ApplyGlossary(candidate,translated),profile.History);last[z]=Stopwatch.GetTimestamp();
                                }else if(states[z].ShouldClearDisplay(profile.Automatic)){text[z]="";last[z]=0;states[z].InvalidateDisplay();}
                            }else{Reset();previous=Rectangle.Empty;}
                        }
                    }catch(OperationCanceledException) when(token.IsCancellationRequested){throw;}
                    catch(Exception){diagnosticTranslationErrors++;/* Leave accepted text intact; provider cooldown handles retries. */}
                    finally{pending=null;}
                }
                if(pending==null&&SourceValid(bounds)&&ReferenceEquals(state,states[i])&&state.CanTranslate(profile.Automatic)){
                    var candidate=state.Candidate;
                    var key=profile.Source+"|"+profile.Target+"|"+candidate;
                    if((profile.Cache&&memory.TryGet(key,out var cached))||translator.TryCached(candidate,profile.Source,profile.Target,out cached)){
                        if(state.Accept(candidate)){text[i]=history[i].Add(profile.ApplyGlossary(candidate,cached),profile.History);last[i]=Stopwatch.GetTimestamp();}
                    }else if(translator.CanRequest){
                        pendingZone=i;pendingSource=candidate;pendingEpoch=epoch;pendingRevision=state.Revision;requestedAt=Stopwatch.GetTimestamp();
                        pending=translator.TranslateAsync(candidate,profile.Source,profile.Target,token);
                    }
                }
                Render(bounds);
                await Task.Delay(profile.Automatic?100:180,token);
            }
        }finally{
            // Observe any in-flight request before disposing the HTTP client.
            if(pending!=null){try{await pending;}catch(Exception){}}
        }
    }
    private void Stop(){updateSession?.Cancel();session?.Cancel();if(regionDialog is {IsDisposed:false} dialog){dialog.DialogResult=Forms.DialogResult.Cancel;dialog.Close();}foreach(var overlay in overlays)overlay.Render("",Rectangle.Empty);}
    private void StopClicked(object s,RoutedEventArgs e)=>Stop();
    private void ClearClicked(object s,RoutedEventArgs e){if(session!=null||updateSession!=null||previewSmoke)return;try{diskCache.Clear();memory.Clear();RefreshCacheCaption();Status.Text=T("Cache vymazána.","Cache cleared.","Cache vymazaná.");}catch(IOException){Status.Text=T("Cache nelze vymazat.","Could not clear cache.","Cache nemožno vymazať.");}catch(UnauthorizedAccessException){Status.Text=T("Cache nelze vymazat.","Could not clear cache.","Cache nemožno vymazať.");}}
    private static Version CurrentVersion()
    {
        var assembly=typeof(MainWindow).Assembly.GetName().Version??new Version(0,0,0);
        return new Version(assembly.Major,assembly.Minor,Math.Max(0,assembly.Build));
    }
    private void UpdateButtonCaption()
    {
        Updates.Content=availableUpdate is { } update
            ?T("Aktualizace dostupná: ","Update available: ","Aktualizácia dostupná: ")+update.Version.ToString(3)
            :T("Zkontrolovat aktualizace","Check for updates","Skontrolovať aktualizácie");
    }
    private async Task CheckAtStartup()
    {
        using var cts=new CancellationTokenSource();
        startupUpdate=cts;
        try{
            using var updater=new WindowsUpdater();
            var update=await CheckWindowsUpdateAsync(updater,cts.Token);
            if(closing||cts.IsCancellationRequested||startupUpdate!=cts)return;
            availableUpdate=update;UpdateButtonCaption();
            if(update!=null&&session==null&&updateSession==null&&IsVisible&&IsActive){
                if(MessageBox.Show(T("Je dostupná nová testovací verze "+update.Version+". Otevřít aktualizace?",
                    "A new test version "+update.Version+" is available. Open updates?",
                    "Je dostupná nová testovacia verzia "+update.Version+". Otvoriť aktualizácie?"),
                    "GameLingo",MessageBoxButton.YesNo,MessageBoxImage.Information)==MessageBoxResult.Yes)Nav6.IsChecked=true;
            }
        }catch(Exception){/* Startup check is best effort; manual retry remains available. */}
        finally{if(startupUpdate==cts)startupUpdate=null;}
    }
    private async void UpdatesClicked(object s,RoutedEventArgs e)
    {
        if(previewSmoke||closing||!Updates.IsEnabled||session!=null||updateSession!=null)return;
        startupUpdate?.Cancel();
        using var cts=new CancellationTokenSource();updateSession=cts;
        Updates.IsEnabled=false;StartButton.IsEnabled=false;Options.IsEnabled=false;StopButton.IsEnabled=true;
        try{
            Status.Text=T("Hledám aktualizace…","Checking for updates…","Hľadám aktualizácie…");
            using var updater=new WindowsUpdater();
            var update=await CheckWindowsUpdateAsync(updater,cts.Token);
            cts.Token.ThrowIfCancellationRequested();
            availableUpdate=update;UpdateButtonCaption();
            if(update==null){
                Status.Text=T("Novější ověřitelná Windows verze není dostupná.","No newer verifiable Windows release available.","Novšia overiteľná verzia Windows nie je dostupná.");
                return;
            }
            if(!update.NativeZip){
                await DownloadInstalledUpdate(updater,update,cts.Token);
                return;
            }
            if(MessageBox.Show(T("Nová verze "+update.Version+". Stáhnout a připravit vedle stávající instalace? Testovací vydání není podepsané.",
                "New version "+update.Version+". Download and prepare alongside the current installation? This test release is unsigned.",
                "Nová verzia "+update.Version+". Stiahnuť a pripraviť vedľa súčasnej inštalácie? Testovacie vydanie nie je podpísané."),
                "GameLingo",MessageBoxButton.YesNo,MessageBoxImage.Question)!=MessageBoxResult.Yes)return;
            cts.Token.ThrowIfCancellationRequested();
            var root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"GameLingo","Windows");
            var progress=new Progress<int>(percent=>{if(!closing&&updateSession==cts)Status.Text=T("Stahuji: ","Downloading: ","Sťahujem: ")+percent+" %";});
            var file=await updater.DownloadAsync(update,Path.Combine(root,"Updates"),progress,cts.Token);
            Status.Text=T("Ověřuji a připravuji novou verzi…","Verifying and preparing new version…","Overujem a pripravujem novú verziu…");
            var folder=await Task.Run(()=>WindowsNativeUpdateStage.PrepareAsync(update,file,Path.Combine(root,"Versions"),cts.Token),cts.Token);
            cts.Token.ThrowIfCancellationRequested();
            Status.Text=T("Nová verze připravena. Původní instalace zůstala zachována.","New version prepared. Previous installation retained.","Nová verzia pripravená. Pôvodná inštalácia zostala zachovaná.");
            if(MessageBox.Show(T("SHA-256 a obsah balíčku jsou ověřené, ale testovací vydání nemá ověřený podpis vydavatele. Spustit novou verzi? Ochrana Windows zůstává aktivní. Při chybě zůstane otevřená původní verze.",
                "SHA-256 and package contents verified, but this test release has no verified publisher signature. Start the new version? Windows protection remains active. If startup fails, the original version stays open.",
                "SHA-256 a obsah balíka sú overené, ale testovacie vydanie nemá overený podpis vydavateľa. Spustiť novú verziu? Ochrana Windows zostáva aktívna. Pri chybe zostane otvorená pôvodná verzia."),
                "GameLingo",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)==MessageBoxResult.Yes)
                await ActivateUpdate(folder,cts.Token);
            else Process.Start(new ProcessStartInfo(folder){UseShellExecute=true});
        }catch(OperationCanceledException){if(!closing)Status.Text=T("Aktualizace zrušena nebo vypršel čas.","Update cancelled or timed out.","Aktualizácia zrušená alebo vypršal čas.");}
        catch(Exception ex){if(!closing)Status.Text=T("Aktualizace selhala: ","Update failed: ","Aktualizácia zlyhala: ")+ex.GetType().Name;}
        finally{updateSession=null;if(!closing){Updates.IsEnabled=true;StartButton.IsEnabled=true;Options.IsEnabled=true;StopButton.IsEnabled=false;}}
    }
    private async Task ActivateUpdate(string folder,CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        using var handoff=new UpdateHandoff();
        Process? child=null;
        bool accepted=false,hadHotkey=hotkey;
        try{
            if(hotkey){
                if(!Native.UnregisterHotKey(hwnd,stopShortcutId))throw new InvalidOperationException("Cannot release stop hotkey.");
                hotkey=false;
            }
            var exe=Path.Combine(folder,"GameLingo.Windows.exe");
            var start=new ProcessStartInfo(exe){UseShellExecute=true,WorkingDirectory=folder};
            start.ArgumentList.Add("--update-handoff");
            start.ArgumentList.Add(handoff.Id);
            // Explicit consent above; ShellExecute preserves Windows trust prompts and Mark of the Web.
            child=Process.Start(start)??throw new InvalidOperationException("Update process not started.");
            Status.Text=T("Ověřuji spuštění nové verze…","Checking new version startup…","Overujem spustenie novej verzie…");
            if(!await handoff.WaitForReady(child,token))throw new InvalidOperationException("Update startup check failed.");
            token.ThrowIfCancellationRequested();
            UpdateHandoff.InstallShortcut(exe);
            handoff.Accept();
            accepted=true;
            Close();
        }finally{
            if(!accepted){
                handoff.Abort();
                // Only the specific child we launched may be stopped. Never terminate unrelated instances.
                if(child!=null){
                    try{
                        using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(3));
                        await child.WaitForExitAsync(timeout.Token);
                    }catch(OperationCanceledException){
                        try{if(!child.HasExited){child.Kill();using var exitTimeout=new CancellationTokenSource(TimeSpan.FromSeconds(3));await child.WaitForExitAsync(exitTimeout.Token);}}catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}catch(OperationCanceledException){}
                    }catch(InvalidOperationException){}
                }
                for(int attempt=0;hadHotkey&&!closing&&!hotkey&&attempt<5;attempt++){
                    hotkey=Native.RegisterHotKey(hwnd,stopShortcutId,stopShortcut.NativeModifiers,stopShortcut.Key);
                    if(!hotkey)await Task.Delay(150);
                }
                RefreshStopShortcutStatus();
            }
            child?.Dispose();
        }
    }
    private void WhatsNewClicked(object s,RoutedEventArgs e)
    {
        try{
            var assembly=typeof(MainWindow).Assembly.GetName().Version??new Version(0,0,0);
            var version=new Version(assembly.Major,assembly.Minor,Math.Max(0,assembly.Build)).ToString(3);
            using var doc=JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"GameLingoReleaseNotes.json")));
            var entry=doc.RootElement.GetProperty(version);
            var groups=entry.TryGetProperty(ui,out var localized)?localized:entry.GetProperty("en");
            var lines=groups.GetProperty("common").EnumerateArray().Concat(groups.GetProperty("windows").EnumerateArray())
                .Select(x=>"• "+x.GetString());
            MessageBox.Show(this,string.Join(Environment.NewLine+Environment.NewLine,lines),"GameLingo "+version,MessageBoxButton.OK,MessageBoxImage.Information);
        }catch(Exception){Status.Text=T("Novinky nejsou dostupné.","Release notes unavailable.","Novinky nie sú dostupné.");}
    }
    private void ReleasesClicked(object s,RoutedEventArgs e){try{Process.Start(new ProcessStartInfo("https://github.com/CaseyCZ/GameLingo/releases"){UseShellExecute=true});}catch(Exception){Status.Text=T("Nepodařilo se otevřít historii vydání.","Could not open release history.","Nepodarilo sa otvoriť históriu vydaní.");}}
}

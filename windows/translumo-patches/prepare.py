"""Prepare the actual pinned Translumo source, with explicit GameLingo patches.
Original Windows OCR and translator are retained. Only the local upstream prediction models are staged separately.
Run from the GameLingo repository root after checking out the pinned upstream.
"""
import json
import re
import shutil
import subprocess
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
SOURCE = ROOT / "windows/translumo-source"
PATCHES = ROOT / "windows/translumo-patches"
PIN = "dc7fe322d68ec5d7d2664a0fa044770bdfe0141d"
APP = SOURCE / "src/Translumo"
VERSION = json.loads((ROOT / "shared/version.json").read_text(encoding="utf-8"))["version"]
assert re.fullmatch(r"\d+\.\d+\.\d+", VERSION)
actual = subprocess.check_output(["git", "-C", str(SOURCE), "rev-parse", "HEAD"], text=True).strip()
if actual != PIN:
    raise RuntimeError("Unexpected Translumo source revision: " + actual)
if subprocess.check_output(["git", "-C", str(SOURCE), "status", "--porcelain"], text=True).strip():
    raise RuntimeError("Expected clean upstream checkout")

def edit(path, transform):
    p = SOURCE / path
    original = p.read_text(encoding="utf-8-sig")
    changed = transform(original)
    if changed == original:
        raise RuntimeError("Patch did not change " + path)
    p.write_text("// Modified for GameLingo; see windows/translumo-patches.\n" + changed if p.suffix == ".cs" else changed, encoding="utf-8")

def replace(text, old, new):
    if text.count(old) != 1:
        raise RuntimeError("Expected exactly one patch anchor: " + old[:120])
    return text.replace(old, new, 1)

def section(text, start, end, new):
    if text.count(start) != 1:
        raise RuntimeError("Missing/ambiguous section start: " + start)
    a = text.index(start)
    b = text.index(end, a + len(start))
    return text[:a] + new + text[b:]

def project(s):
    s = replace(s, "<TargetFramework>net8.0-windows10.0.19041.0</TargetFramework>", "<TargetFramework>net10.0-windows10.0.19041.0</TargetFramework>")
    s = replace(s, '    <PackageReference Include="Extended.Wpf.Toolkit" Version="4.5.0" />\n', '')
    s = replace(s, "<PublishSingleFile>true</PublishSingleFile>", "<PublishSingleFile>false</PublishSingleFile>")
    s = replace(s, "<IncludeAllContentForSelfExtract>true</IncludeAllContentForSelfExtract>", "<IncludeAllContentForSelfExtract>false</IncludeAllContentForSelfExtract>")
    return replace(s, '<ProjectReference Include="..\\Translumo.Processing\\Translumo.Processing.csproj" />',
        '<ProjectReference Include="..\\Translumo.Processing\\Translumo.Processing.csproj" />\n    <ProjectReference Include="../../../GameLingo.Core/GameLingo.Core.csproj" />')

edit("src/Translumo/Translumo.csproj", project)
edit("src/Translumo/Translumo.csproj", lambda s: replace(s, "</Project>", '  <ItemGroup><Resource Include="Resources/Icons/GameLingo.png" /></ItemGroup>\n</Project>'))
shutil.copyfile(ROOT / "android/common/app/src/main/res/drawable-nodpi/logo.png", APP / "Resources/Icons/GameLingo.png")

def app(s):
    s = replace(s, "            CheckIfPathsIsASCII();", "            // No bundled Python runtime in GameLingo.")
    s = replace(s, "services.AddTransient<IProcessingService, TranslationProcessingService>();",
        "services.AddSingleton<Translumo.GameLingo.ZoneSettings>();\n            services.AddSingleton<TranslationProcessingService>();\n            services.AddSingleton<Translumo.GameLingo.ZoneProcessingService>();\n            services.AddSingleton<IProcessingService, Translumo.GameLingo.ProcessingRouter>();")
    s = replace(s, "            base.OnExit(e);", '            if (Environment.GetCommandLineArgs().Contains("--overlay-smoke-test")) { base.OnExit(e); return; }\n            _serviceProvider.GetService<IProcessingService>()?.StopProcessing();\n            base.OnExit(e);')
    return replace(s, "            base.OnStartup(e);", """            base.OnStartup(e);
            if (e.Args.Contains("--overlay-smoke-test"))
            {
                try
                {
                    ShutdownMode = System.Windows.ShutdownMode.OnExplicitShutdown;
                    Translumo.GameLingo.WindowsUpdatePanel.ValidateBuildIdentity();
                    Translumo.GameLingo.OverlaySmoke.Run();
                    // Reproduce the real startup path from the reported failure:
                    // resolve the original processing service with no Python folder.
                    var smokeOcr = _serviceProvider.GetRequiredService<OcrGeneralConfiguration>();
                    smokeOcr.GetConfiguration<Translumo.OCR.EasyOCR.EasyOCRConfiguration>().Enabled = false;
                    smokeOcr.GetConfiguration<Translumo.OCR.WindowsOCR.WindowsOCRConfiguration>().Enabled = true;
                    _serviceProvider.GetRequiredService<TranslationConfiguration>().Translator = Translumo.Translation.Translators.Google;
                    _serviceProvider.GetRequiredService<TtsConfiguration>().TtsSystem = TTSEngines.None;
                    _serviceProvider.GetRequiredService<TranslationProcessingService>();
                    _serviceProvider.GetRequiredService<Translumo.GameLingo.ZoneProcessingService>();
                    _serviceProvider.GetRequiredService<IProcessingService>();
                    if (Translumo.GameLingo.OcrLanguageInstaller.CapabilityTag("en-US") != "en-US" ||
                        Translumo.GameLingo.OcrLanguageInstaller.CapabilityTag("en-AU") != "en-US" ||
                        Translumo.GameLingo.OcrLanguageInstaller.CapabilityTag("xx-ZZ") != null ||
                        Translumo.GameLingo.OcrLanguageInstaller.CapabilityTag("zh-XX") != null)
                        throw new InvalidOperationException("OCR capability whitelist regression");
                    using (var scope = _serviceProvider.CreateScope())
                    {
                        var settingsVm = scope.ServiceProvider.GetRequiredService<SettingsViewModel>();
                        if (settingsVm.NavigationItems.Count < 8) throw new InvalidOperationException("Missing GameLingo navigation");
                        var shell = new Translumo.MVVM.Views.SettingsView { DataContext = settingsVm, ShowActivated = false };
                        try
                        {
                            shell.Show();
                            shell.UpdateLayout();
                            for (int page = 0; page < settingsVm.NavigationItems.Count; page++)
                            {
                                shell.SelectPage(page);
                                shell.UpdateLayout();
                            }
                            shell.SelectPage(0);
                            shell.Width = 900;
                            shell.UpdateLayout();
                            if (shell.ActualWidth < 800) throw new InvalidOperationException("Dashboard window layout failed");
                        }
                        finally { shell.Close(); }
                    }
                    LocalizationManager.ChangeAppCulture(new CultureInfo("cs-CZ"));
                    if (LocalizationManager.GetValue("Str.Navigation.Languages") != "Jazyky") throw new InvalidOperationException("Czech resources failed");
                    LocalizationManager.ChangeAppCulture(new CultureInfo("sk-SK"));
                    if (LocalizationManager.GetValue("Str.Navigation.Appearance") != "Vzhľad" || Translumo.GameLingo.UiText.T("Game translation","Překlad her") != "Preklad hier") throw new InvalidOperationException("Slovak resources failed");
                    Shutdown(0);
                }
                catch (Exception ex) { _logger.LogError(ex, "GameLingo startup smoke test failed"); Shutdown(1); }
                return;
            }""")
edit("src/Translumo/App.xaml.cs", app)

# GameLingo ships no Python runtime. The original factory used to resolve
# PythonEngineWrapper even when EasyOCR was disabled, causing native load errors.
def windows_only_factory(s):
    s = replace(s, "using Translumo.Infrastructure.Python;\n", "")
    s = replace(s, "using Translumo.OCR.EasyOCR;\n", "")
    s = replace(s, "        private readonly PythonEngineWrapper _pythonEngine;\n", "")
    s = replace(s, "LanguageService languageService, PythonEngineWrapper pythonEngine, ILogger<OcrEnginesFactory> logger", "LanguageService languageService, ILogger<OcrEnginesFactory> logger")
    s = replace(s, "            _pythonEngine = pythonEngine;\n", "")
    return section(s, "                if (confType == typeof(EasyOCRConfiguration))", "            }\n\n            bool TryRemoveIfDisabled", "")
edit("src/Translumo.OCR/OcrEnginesFactory.cs", windows_only_factory)
# Keep legacy configuration/schema and source compatibility, but do not load
# Python.dll just by resolving its wrapper. It is not used by the shipped OCR factory.
def lazy_python(s):
    s = replace(s, '        Runtime.PythonDLL = Path.Combine(Global.PythonPath, "python38.dll");\n        PythonEngine.PythonHome = Global.PythonPath;\n', "")
    return replace(s, "            PythonEngine.Initialize();", """            if (!File.Exists(Path.Combine(Global.PythonPath, "python38.dll")))
                throw new InvalidOperationException("Optional EasyOCR Python runtime is not installed.");
            PythonEngine.PythonHome = Global.PythonPath;
            PythonEngine.Initialize();""")
edit("src/Translumo.Infrastructure/Python/PythonEngineWrapper.cs", lazy_python)
edit("src/Translumo/App.xaml", lambda s: replace(s, '>Translumo</system:String>', '>GameLingo</system:String>'))
edit("src/Translumo/AssemblyInfo.cs", lambda s: s.replace('"1.1.0"', '"' + VERSION + '"').replace('AssemblyCompany("Translumo")', 'AssemblyCompany("GameLingo")').replace('AssemblyProduct("Translumo")', 'AssemblyProduct("GameLingo")').replace('AssemblyTitle("Translumo")', 'AssemblyTitle("GameLingo (based on Translumo)")'))
edit("src/Translumo/Configuration/ConfigurationStorage.cs", lambda s: replace(s, "AppDomain.CurrentDomain.FriendlyName.Split('.').First()", 'Path.Combine("GameLingo", "Translumo")'))
edit("src/Translumo.Translation/Configuration/TranslationConfiguration.cs", lambda s: replace(s, "TranslateToLang = Languages.Russian", "TranslateToLang = Languages.Czech"))

def chat_vm(s):
    return section(s, "        private async void OnLoadedCommand()", "        private void SendHelpText()", """        private async void OnLoadedCommand()
        {
            SendHelpText();
            // Only the separate GameLingo Windows channel, never upstream.
            await Translumo.GameLingo.WindowsUpdatePanel.CheckAtStartup();
        }

""")
edit("src/Translumo/MVVM/ViewModels/ChatWindowViewModel.cs", chat_vm)
def chat_surface(s):
    s = replace(s, "            this.Activate();", "            // Do not steal keyboard focus from the game.")
    s = replace(s, "            InitializeComponent();", """            InitializeComponent();
            var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
            timer.Tick += (_, _) => RefreshSurface();
            Loaded += (_, _) => { RefreshSurface(); timer.Start(); };
            Closed += (_, _) => timer.Stop();""")
    return replace(s, "        private void ModelOnChatFirstItemsRemoved", """        private void RefreshSurface()
        {
            if (DataContext is not ChatWindowViewModel vm) return;
            bool settingsOpen = System.Windows.Application.Current.Windows.OfType<SettingsView>().Any(w => w.IsVisible && w.WindowState != WindowState.Minimized);
            bool hide = settingsOpen || vm.Model.UsesGameLingoOverlay;
            // Hide only the legacy caption surface, never dispose the tray or its hotkeys.
            Opacity = hide ? 0 : 1;
            IsHitTestVisible = !hide;
            Topmost = !hide;
            if (hide && ResizeMode != ResizeMode.NoResize) ResizeMode = ResizeMode.NoResize;
            if (!hide && ResizeMode != ResizeMode.CanResizeWithGrip) ResizeMode = ResizeMode.CanResizeWithGrip;
        }

        private void ModelOnChatFirstItemsRemoved""")
edit("src/Translumo/MVVM/Views/ChatWindowView.xaml.cs", lambda s: chat_surface("using System.Linq;\n" + s))
edit("src/Translumo/MVVM/Views/ChatWindowView.xaml", lambda s: replace(s, '    Width="550"', '    Width="550"\n    Opacity="0"'))
edit("src/Translumo/MVVM/Views/AboutDialogView.xaml", lambda s: s.replace("https://github.com/ramjke/Translumo/issues/new", "https://github.com/CaseyCZ/GameLingo/issues/new").replace("https://github.com/ramjke/Translumo\"", "https://github.com/CaseyCZ/GameLingo\""))
edit("src/Translumo/SelectionAreaWindow.xaml.cs", lambda s: replace(s, "            if (_readonlyMode)\n            {\n                CloseDialog(true);\n            }", "            if (_readonlyMode || e.Key == Key.Escape)\n            {\n                CloseDialog(true);\n            }"))

def lang_vm(s):
    s = section(s, "        private async Task ChangeTargetLanguage", "        private async Task ChangeTtsSystem", """        private Task ChangeTargetLanguage(Languages language)
        {
            Model.TranslateToLang = language;
            OnPropertyChanged(nameof(TranslateToLang));
            return Task.CompletedTask;
        }

""")
    s = replace(s, "AvailableTranslationLanguages.First(lang => lang.DisplayName == oldValue)", "AvailableTranslationLanguages.FirstOrDefault(lang => lang.DisplayName == oldValue)")
    s = replace(s, "            availableLang.DisplayName = LocalizationManager.GetValue(key, false, OnLocalizedValueChanged, this);", "            if (availableLang != null) availableLang.DisplayName = LocalizationManager.GetValue(key, false, OnLocalizedValueChanged, this);")
    return s
edit("src/Translumo/MVVM/ViewModels/LanguagesSettingsViewModel.cs", lang_vm)

def lang_view(s):
    start = '            <StackPanel Orientation="Horizontal">\n                <ComboBox\n                    Width="130"'
    a = s.index(start)
    b = s.rindex("        </StackPanel>")
    return s[:a] + '            <TextBlock Text="{DynamicResource Str.GameLingo.Google}" Margin="0,8,0,0"/>\n' + s[b:]
edit("src/Translumo/MVVM/Views/LanguagesSettingsView.xaml", lang_view)
# Use the original Windows OCR control and add optional settings in the same view.
def ocr_vm(s):
    s = replace(s, "        private OcrGeneralConfiguration _ocrConfiguration;", "        public System.Windows.FrameworkElement GameLingoOptions { get; }\n\n        private OcrGeneralConfiguration _ocrConfiguration;")
    s = replace(s, "ILogger<OcrSettingsViewModel> logger)", "ILogger<OcrSettingsViewModel> logger, Translumo.GameLingo.ZoneSettings gameLingoOptions, Translumo.Processing.IProcessingService processing, Translumo.Configuration.ScreenCaptureConfiguration capture)")
    return replace(s, "            this._logger = logger;", "            this._logger = logger;\n            GameLingoOptions = gameLingoOptions.CreateEditor(processing, capture);")
edit("src/Translumo/MVVM/ViewModels/OcrSettingsViewModel.cs", ocr_vm)

def ocr_view(s):
    # EasyOCR needs the legacy Python 3.8 distribution, which is not bundled.
    s = section(s, '        <StackPanel Margin="0,19,0,0" Orientation="Horizontal">', '    </StackPanel>\n</UserControl>', '        <ContentControl Content="{Binding GameLingoOptions}" Margin="0,12,0,0"/>\n')
    s = replace(s, '    <StackPanel HorizontalAlignment="Left">', '    <ScrollViewer VerticalScrollBarVisibility="Auto" HorizontalScrollBarVisibility="Disabled"><StackPanel HorizontalAlignment="Stretch">')
    return replace(s, '    </StackPanel>\n</UserControl>', '    </StackPanel></ScrollViewer>\n</UserControl>')
edit("src/Translumo/MVVM/Views/OcrSettingsView.xaml", ocr_view)

# Default chat behavior is untouched unless the opt-in history switch is off.
def chat_model(s):
    s = replace(s, "        private int _chatItemsCount;", "        private int _chatItemsCount;\n        private readonly Translumo.GameLingo.ZoneSettings _gameLingoOptions;\n        public bool UsesGameLingoOverlay => (_translationProcessingService.IsStarted ? _gameLingoOptions.SessionOptions() : _gameLingoOptions.Snapshot()).Mode != 0;")
    s = replace(s, "IProcessingService translationProcessingService)", "IProcessingService translationProcessingService, Translumo.GameLingo.ZoneSettings gameLingoOptions)")
    s = replace(s, "            this._chatItemsCount = 0;", "            this._chatItemsCount = 0;\n            _gameLingoOptions = gameLingoOptions;")
    return replace(s, "            ChatItemAdded?.Invoke(this, new ChatItemAddedEventArgs(text, textType));", "            if (textType == TextTypes.Translation && !_gameLingoOptions.OriginalHistory) ClearAllChatItems();\n            ChatItemAdded?.Invoke(this, new ChatItemAddedEventArgs(text, textType));")
edit("src/Translumo/MVVM/Models/ChatWindowModel.cs", chat_model)

# Enable the original Windows OCR engine and Google provider by default; no paid provider or TTS.
def startup(s):
    return replace(s, "            configurationStorage.LoadConfiguration();", """            configurationStorage.LoadConfiguration();
            var ocrConfig = _serviceProvider.GetRequiredService<OcrGeneralConfiguration>();
            ocrConfig.GetConfiguration<Translumo.OCR.EasyOCR.EasyOCRConfiguration>().Enabled = false;
            ocrConfig.GetConfiguration<Translumo.OCR.WindowsOCR.WindowsOCRConfiguration>().Enabled = true;
            _serviceProvider.GetRequiredService<TranslationConfiguration>().Translator = Translumo.Translation.Translators.Google;
            _serviceProvider.GetRequiredService<TtsConfiguration>().TtsSystem = TTSEngines.None;""")
edit("src/Translumo/App.xaml.cs", startup)
edit("src/Translumo/App.xaml.cs", lambda s: replace(s, "            _serviceProvider.RegisterUIInputController();", "            _serviceProvider.RegisterUIInputController();\n            chatViewModel.ShowHideSettingsCommand.Execute(null);"))
edit("src/Translumo/Utils/ThemeManager.cs", lambda s: replace(s, "ChangeAppTheme(GetSystemTheme());", "ChangeAppTheme(AppTheme.Dark);"))
edit("src/Translumo/Themes/Dark.xaml", lambda s: s.replace("#eaf4f0","#B5C7FF").replace("#2fb98a","#7768FF").replace("#5dcaa5","#A78BFA").replace("#24272e","#10192D").replace("#3a3f48","#24314D").replace("#9fe1cb","#C4B5FD").replace("#2e333c","#273456").replace("#1b1d23","#0C1425"))
# The original settings view-model and services stay in use; replace only its shell.
edit("src/Translumo/MVVM/Views/SettingsView.xaml", lambda s: (PATCHES / "SettingsShell.xaml.template").read_text(encoding="utf-8"))
edit("src/Translumo/MVVM/Views/SettingsView.xaml.cs", lambda s: (PATCHES / "SettingsShell.cs.template").read_text(encoding="utf-8"))
def settings_vm(s):
    s = replace(s, "SystemConfiguration systemConfiguration, ILogger<SettingsViewModel> logger)", "SystemConfiguration systemConfiguration, ILogger<SettingsViewModel> logger, Translumo.Processing.IProcessingService processing, Translumo.GameLingo.ZoneSettings options)")
    a = s.index('            AddNavigationItem(LocalizationManager.GetValue("Str.Navigation.Languages"')
    b = s.index('\n        }', a)
    s = s[:a] + """            var dashboard = Translumo.GameLingo.GameLingoDashboard.Create(processing, options);
            AddNavigationItem(Translumo.GameLingo.UiText.T("Game translation", "Překlad her"), PackIconKind.GamepadVariant, dashboard);
            AddNavigationItem(Translumo.GameLingo.UiText.T("Game profiles", "Herní profily"), PackIconKind.FolderOutline, ocrVm, () => ocrVm.ShowSection(1));
            AddNavigationItem(Translumo.GameLingo.UiText.T("OCR regions", "Oblasti OCR"), PackIconKind.Ocr, ocrVm, () => ocrVm.ShowSection(0));
            AddNavigationItem(LocalizationManager.GetValue("Str.Navigation.Appearance", false, OnLocalizedValueChanged, this), PackIconKind.PaletteOutline, appearanceVm);
            AddNavigationItem(LocalizationManager.GetValue("Str.Navigation.Languages", false, OnLocalizedValueChanged, this), PackIconKind.Language, languagesVm);
            AddNavigationItem(Translumo.GameLingo.UiText.T("Diagnostics", "Diagnostika"), PackIconKind.ChartLine, ocrVm, () => ocrVm.ShowSection(2));
            AddNavigationItem(Translumo.GameLingo.UiText.T("Updates", "Aktualizace"), PackIconKind.Update, ocrVm, () => ocrVm.ShowSection(3));
            AddNavigationItem(LocalizationManager.GetValue("Str.Navigation.HotKeys", false, OnLocalizedValueChanged, this), PackIconKind.KeyboardSettingsOutline, hotkeysVm);
""" + s[b:]
    s = replace(s, "PackIconKind icon, object viewModel)", "PackIconKind icon, object viewModel, Action select = null)")
    s = replace(s, "NavigationItemSelectedCallback = item => viewModel", "NavigationItemSelectedCallback = item => { select?.Invoke(); return viewModel; }")
    return replace(s, "if (callbackResult?.GetType() != SelectedViewModel?.GetType())", "if (!ReferenceEquals(callbackResult, SelectedViewModel))")
edit("src/Translumo/MVVM/ViewModels/SettingsViewModel.cs", settings_vm)
edit("src/Translumo/MVVM/ViewModels/OcrSettingsViewModel.cs", lambda s: replace(s, "public System.Windows.FrameworkElement GameLingoOptions { get; }", """public System.Windows.FrameworkElement GameLingoOptions { get; }
        public System.Windows.Visibility OriginalControlsVisibility { get; private set; } = System.Windows.Visibility.Visible;
        public void ShowSection(int section)
        {
            OriginalControlsVisibility = section == 0 ? System.Windows.Visibility.Visible : System.Windows.Visibility.Collapsed;
            OnPropertyChanged(nameof(OriginalControlsVisibility));
            Translumo.GameLingo.ZoneSettings.ShowEditorSection(GameLingoOptions, section);
        }"""))
def ocr_sections(s):
    marker = '<ContentControl Content="{Binding GameLingoOptions}"'
    a = s.index('<StackPanel HorizontalAlignment="Stretch">') + len('<StackPanel HorizontalAlignment="Stretch">')
    b = s.index(marker, a)
    return s[:a] + '<StackPanel Visibility="{Binding OriginalControlsVisibility}">' + s[a:b] + '</StackPanel>\n        ' + s[b:]
edit("src/Translumo/MVVM/Views/OcrSettingsView.xaml", ocr_sections)

# Preserve the original processing worker, but prevent simultaneous old/new sessions on stop.
def lifecycle_safe(s):
    s = replace(s, "public bool IsStarted => !_ctSource?.IsCancellationRequested ?? false;", "public bool IsStarted => _worker != null && !_worker.IsCompleted;")
    s = replace(s, "        private CancellationTokenSource _ctSource;", "        private CancellationTokenSource _ctSource;\n        private Task _worker;")
    s = replace(s, "            Task.Factory.StartNew(() => TranslateInternal(_ctSource.Token));", "            var token = _ctSource.Token;\n            _worker = Task.Factory.StartNew(() => TranslateInternal(token));")
    return replace(s, "        public void StopProcessing()\n        {\n            _ctSource.Cancel();", "        public void StopProcessing()\n        {\n            _ctSource?.Cancel();")
edit("src/Translumo.Processing/TranslationProcessingService.cs", lifecycle_safe)

# Complete Czech dictionary, with equal key coverage across shipped languages.
import xml.etree.ElementTree as ET
locale = APP / "Resources/Localization"
shutil.copyfile(PATCHES / "lang.cs-CZ.xaml", locale / "lang.cs-CZ.xaml")
shutil.copyfile(PATCHES / "lang.sk-SK.xaml", locale / "lang.sk-SK.xaml")
for lang in ("en-US", "ru-RU", "zh-CN"):
    p = locale / ("lang." + lang + ".xaml")
    content = p.read_text(encoding="utf-8-sig")
    p.write_text(replace(content, "</ResourceDictionary>", "    <system:String x:Key=\"Str.GameLingo.Google\">Google online translation (no API key)</system:String>\n    <system:String x:Key=\"Str.GameLingo.OcrHelp\">Local recognition. Install the source OCR language in Windows Settings if needed.</system:String>\n    <system:String x:Key=\"Str.GameLingo.ZoneHelp\">Optional GameLingo modes are in OCR settings.</system:String>\n" + "</ResourceDictionary>"), encoding="utf-8")
key_attr = "{http://schemas.microsoft.com/winfx/2006/xaml}Key"
def locale_keys(path):
    keys = [child.attrib[key_attr] for child in ET.parse(path).getroot() if key_attr in child.attrib]
    assert len(keys) == len(set(keys)), "Duplicate localization key: " + str(path)
    return set(keys)
for language in ("cs-CZ", "sk-SK"):
    assert locale_keys(locale / ("lang." + language + ".xaml")) == locale_keys(locale / "lang.en-US.xaml"), language + " localization incomplete"
    strings = ET.parse(locale / ("lang." + language + ".xaml")).getroot()
    english = {node.attrib[key_attr]: node.text or "" for node in ET.parse(locale / "lang.en-US.xaml").getroot() if key_attr in node.attrib}
    for node in strings:
        if key_attr in node.attrib:
            assert sorted(re.findall(r"\{\d+\}", node.text or "")) == sorted(re.findall(r"\{\d+\}", english[node.attrib[key_attr]])), "Placeholder mismatch: " + node.attrib[key_attr]
edit("src/Translumo/Utils/LocalizationManager.cs", lambda s: replace(s, 'new CultureInfo("zh-CN")', 'new CultureInfo("zh-CN"), new CultureInfo("cs-CZ"), new CultureInfo("sk-SK")'))
edit("src/Translumo/Configuration/SystemConfiguration.cs", lambda s: replace(s, "LocalizationManager.GetSystemLocalization().Name", '"cs-CZ"'))
# Existing profiles retain their explicit UI choice, selectable in the language menu.

# Preserve upstream assets and copyright; use our per-monitor manifest.
shutil.copyfile(ROOT / "windows/GameLingo.Windows/app.manifest", APP / "app.manifest")
destination = APP / "GameLingo"
destination.mkdir(exist_ok=True)
for p in sorted(PATCHES.glob("*.cs")):
    shutil.copyfile(p, destination / p.name)
# Fail closed if a source reference to the removed toolkit remains.
for p in APP.rglob("*"):
    if p.is_file() and p.suffix in (".cs", ".xaml", ".csproj"):
        if re.search(r"\bXceed\.|schemas\.xceed\.com|Extended\.Wpf\.Toolkit", p.read_text(encoding="utf-8-sig"), re.I):
            raise RuntimeError("Unexpected Xceed dependency reference: " + str(p))
print("Prepared real Translumo source at", PIN, "for GameLingo", VERSION)

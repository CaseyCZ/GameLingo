"""Prepare the actual pinned Translumo source, with explicit GameLingo patches.
No upstream release binaries, Python runtime or OCR models are downloaded.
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
    s = replace(s, "<PublishSingleFile>true</PublishSingleFile>", "<PublishSingleFile>false</PublishSingleFile>")
    s = replace(s, "<IncludeAllContentForSelfExtract>true</IncludeAllContentForSelfExtract>", "<IncludeAllContentForSelfExtract>false</IncludeAllContentForSelfExtract>")
    return replace(s, '<ProjectReference Include="..\\Translumo.Processing\\Translumo.Processing.csproj" />',
        '<ProjectReference Include="..\\Translumo.Processing\\Translumo.Processing.csproj" />\n    <ProjectReference Include="../../../GameLingo.Core/GameLingo.Core.csproj" />')

edit("src/Translumo/Translumo.csproj", project)

def app(s):
    s = replace(s, "            CheckIfPathsIsASCII();", "            // No bundled Python runtime in GameLingo.")
    s = replace(s, "services.AddTransient<IProcessingService, TranslationProcessingService>();",
        "services.AddSingleton<Translumo.GameLingo.ZoneSettings>();\n            services.AddSingleton<IProcessingService, Translumo.GameLingo.ZoneProcessingService>();")
    s = replace(s, "            base.OnExit(e);", '            if (Environment.GetCommandLineArgs().Contains("--overlay-smoke-test")) { base.OnExit(e); return; }\n            _serviceProvider.GetService<IProcessingService>()?.StopProcessing();\n            base.OnExit(e);')
    return replace(s, "            base.OnStartup(e);", """            base.OnStartup(e);
            if (e.Args.Contains("--overlay-smoke-test"))
            {
                try
                {
                    var rect = new global::GameLingo.Core.ScreenRect(10, 10, 300, 80);
                    foreach (bool replaceOriginal in new[] { true, false })
                    {
                        var overlay = new Translumo.GameLingo.ZoneOverlay(new global::GameLingo.Core.ScreenZone(rect, rect, replaceOriginal), ChatWindowConfiguration.Default);
                        overlay.Close();
                    }
                    LocalizationManager.ChangeAppCulture(new CultureInfo("cs-CZ"));
                    if (LocalizationManager.GetValue("Str.Navigation.Languages") != "Jazyky") throw new InvalidOperationException("Czech resources failed");
                    Shutdown(0);
                }
                catch (Exception) { Shutdown(1); }
                return;
            }""")
edit("src/Translumo/App.xaml.cs", app)
edit("src/Translumo/App.xaml", lambda s: replace(s, '>Translumo</system:String>', '>GameLingo</system:String>'))
edit("src/Translumo/AssemblyInfo.cs", lambda s: s.replace('"1.1.0"', '"' + VERSION + '"').replace('AssemblyCompany("Translumo")', 'AssemblyCompany("GameLingo")').replace('AssemblyProduct("Translumo")', 'AssemblyProduct("GameLingo")').replace('AssemblyTitle("Translumo")', 'AssemblyTitle("GameLingo (based on Translumo)")'))
edit("src/Translumo/Configuration/ConfigurationStorage.cs", lambda s: replace(s, "AppDomain.CurrentDomain.FriendlyName.Split('.').First()", 'Path.Combine("GameLingo", "Translumo")'))
edit("src/Translumo.Translation/Configuration/TranslationConfiguration.cs", lambda s: replace(s, "TranslateToLang = Languages.Russian", "TranslateToLang = Languages.Czech"))

def chat_vm(s):
    s = section(s, "        private void HotKeysManagerOnSelectAreaKeyPressed", "        private void HotKeysManagerOnShowSelectionAreaKeyPressed", """        private void HotKeysManagerOnSelectAreaKeyPressed(object sender, EventArgs e)
        {
            Model.EndTranslation();
            _serviceProvider.GetRequiredService<Translumo.GameLingo.ZoneSettings>().Edit(Model.CaptureConfiguration);
        }

""")
    s = section(s, "        private void HotKeysManagerOnShowSelectionAreaKeyPressed", "        private void HotKeysManagerOnOnceTranslateKeyPressed", """        private void HotKeysManagerOnShowSelectionAreaKeyPressed(object sender, EventArgs e)
        {
            var options = _serviceProvider.GetRequiredService<Translumo.GameLingo.ZoneSettings>().Snapshot();
            if (options.Zones.Count > 0)
                _dialogService.ShowWindowDialog<SelectionAreaWindow>(out _, Translumo.GameLingo.ZoneSettings.ToRectangle(options.Zones[0].Input));
        }

""")
    return section(s, "        private async void OnLoadedCommand()", "        private void SendHelpText()", """        private void OnLoadedCommand()
        {
            SendHelpText();
            // Never check the upstream updater for this derivative build.
        }

""")
edit("src/Translumo/MVVM/ViewModels/ChatWindowViewModel.cs", chat_vm)
edit("src/Translumo/MVVM/Views/ChatWindowView.xaml.cs", lambda s: replace(s, "            this.Activate();", "            // Do not steal keyboard focus from the game."))
edit("src/Translumo/MVVM/Views/AboutDialogView.xaml", lambda s: s.replace("https://github.com/ramjke/Translumo/issues/new", "https://github.com/CaseyCZ/GameLingo/issues/new").replace("https://github.com/ramjke/Translumo\"", "https://github.com/CaseyCZ/GameLingo\""))
edit("src/Translumo/SelectionAreaWindow.xaml.cs", lambda s: replace(s, "            if (_readonlyMode)\n            {\n                CloseDialog(true);\n            }", "            if (_readonlyMode || e.Key == Key.Escape)\n            {\n                CloseDialog(true);\n            }"))

def lang_vm(s):
    s = replace(s, ".Where(lang => !lang.TranslationOnly)", ".Where(lang => global::GameLingo.Core.Profile.Sources.Contains(lang.Item2.LanguageDescriptor.IsoCode))")
    s = replace(s, "this.AvailableTranslationLanguages = languages\n                .OrderBy", "this.AvailableTranslationLanguages = languages\n                .Where(lang => global::GameLingo.Core.Profile.Targets.Contains(lang.Item2.LanguageDescriptor.IsoCode))\n                .OrderBy")
    s = section(s, "        private async Task ChangeSourceLanguage", "        private async Task ChangeTargetLanguage", """        private Task ChangeSourceLanguage(Languages language)
        {
            Model.TranslateFromLang = language;
            OnPropertyChanged(nameof(TranslateFromLang));
            return Task.CompletedTask;
        }

""")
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
edit("src/Translumo/MVVM/Views/OcrSettingsView.xaml", lambda s: section(s, '    <StackPanel HorizontalAlignment="Left">', '</UserControl>', '''    <StackPanel HorizontalAlignment="Left">
        <TextBlock Text="Windows OCR" FontWeight="Bold"/>
        <TextBlock Text="{DynamicResource Str.GameLingo.OcrHelp}" TextWrapping="Wrap"/>
        <TextBlock Text="{DynamicResource Str.GameLingo.ZoneHelp}" TextWrapping="Wrap" Margin="0,12,0,0"/>
    </StackPanel>
'''))

def gdi(s):
    return section(s, "        private byte[] MakeScreenshotInternal", "\n    }\n}", """        private byte[] MakeScreenshotInternal(RectangleF captureArea, int curAttempt)
        {
            // BitBlt/SRCCOPY, without CAPTUREBLT: capture only the explicitly selected crop.
            var rect = Rectangle.Round(captureArea);
            if (rect.X < 0 || rect.Y < 0 || rect.Width < 8 || rect.Height < 8 ||
                rect.Right > _width || rect.Bottom > _height || rect.Width > 7680 || rect.Height > 4320)
                throw new CaptureException("Selected area outside supported screen bounds");
            using var bitmap = new Bitmap(rect.Width, rect.Height, PixelFormat.Format24bppRgb);
            using (var graphics = Graphics.FromImage(bitmap))
                graphics.CopyFromScreen(rect.Location, Point.Empty, rect.Size, CopyPixelOperation.SourceCopy);
            return bitmap.ToBytes(ImageFormat.Bmp);
        }
""")
edit("src/Translumo/Services/BitBltScreenCapture.cs", gdi)

def ocr(s):
    return section(s, "        public string[] GetTextLines(byte[] image)", "        protected virtual Bitmap PreProcess", """        public string[] GetTextLines(byte[] image)
        {
            if (MsEngine == null)
                throw new InvalidOperationException("Windows OCR language unavailable");
            using var stream = new MemoryStream(image);
            using var original = new Bitmap(stream);
            var bitmap = PreProcess(original);
            try
            {
                double factor = Math.Min(1.0, (double)OcrEngine.MaxImageDimension / Math.Max(bitmap.Width, bitmap.Height));
                using var resized = factor < 1 ? new Bitmap(bitmap, Math.Max(1, (int)(bitmap.Width * factor)), Math.Max(1, (int)(bitmap.Height * factor))) : null;
                using var randStream = new InMemoryRandomAccessStream();
                (resized ?? bitmap).Save(randStream.AsStream(), ImageFormat.Bmp);
                randStream.Seek(0);
                var decoder = BitmapDecoder.CreateAsync(randStream).AsTask().GetAwaiter().GetResult();
                using var softwareBitmap = decoder.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Ignore).AsTask().GetAwaiter().GetResult();
                var result = MsEngine.RecognizeAsync(softwareBitmap).AsTask().GetAwaiter().GetResult();
                return result.Lines.Select(line => LanguageDescriptor.UseSpaceRemover ? line.Text.Replace(" ", string.Empty) : line.Text).ToArray();
            }
            finally { if (!ReferenceEquals(bitmap, original)) bitmap.Dispose(); }
        }

""")
edit("src/Translumo.OCR/WindowsOCR/WindowsOCREngine.cs", ocr)


# Complete Czech dictionary, with equal key coverage across shipped languages.
import xml.etree.ElementTree as ET
locale = APP / "Resources/Localization"
shutil.copyfile(PATCHES / "lang.cs-CZ.xaml", locale / "lang.cs-CZ.xaml")
for lang in ("en-US", "ru-RU", "zh-CN"):
    p = locale / ("lang." + lang + ".xaml")
    content = p.read_text(encoding="utf-8-sig")
    p.write_text(replace(content, "</ResourceDictionary>", "    <system:String x:Key=\"Str.GameLingo.Google\">Google online translation (no API key)</system:String>\n    <system:String x:Key=\"Str.GameLingo.OcrHelp\">Local recognition. Install the source OCR language in Windows Settings if needed.</system:String>\n    <system:String x:Key=\"Str.GameLingo.ZoneHelp\">Select-area hotkey opens the 1–10 zone editor.</system:String>\n" + "</ResourceDictionary>"), encoding="utf-8")
key_attr = "{http://schemas.microsoft.com/winfx/2006/xaml}Key"
def locale_keys(path):
    keys = [child.attrib[key_attr] for child in ET.parse(path).getroot() if key_attr in child.attrib]
    assert len(keys) == len(set(keys)), "Duplicate localization key: " + str(path)
    return set(keys)
assert locale_keys(locale / "lang.cs-CZ.xaml") == locale_keys(locale / "lang.en-US.xaml"), "Czech localization incomplete"
edit("src/Translumo/Utils/LocalizationManager.cs", lambda s: replace(s, 'new CultureInfo("zh-CN")', 'new CultureInfo("zh-CN"), new CultureInfo("cs-CZ")'))
edit("src/Translumo/Configuration/SystemConfiguration.cs", lambda s: replace(s, "LocalizationManager.GetSystemLocalization().Name", '"cs-CZ"'))
# Existing profiles retain their explicit UI choice, selectable in the language menu.

# Preserve upstream assets and copyright; use our per-monitor manifest.
shutil.copyfile(ROOT / "windows/GameLingo.Windows/app.manifest", APP / "app.manifest")
destination = APP / "GameLingo"
destination.mkdir(exist_ok=True)
for p in sorted(PATCHES.glob("*.cs")):
    shutil.copyfile(p, destination / p.name)
print("Prepared real Translumo source at", PIN, "for GameLingo", VERSION)

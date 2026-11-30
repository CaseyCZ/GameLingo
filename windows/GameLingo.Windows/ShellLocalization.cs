using System;
using System.Globalization;
using System.Windows.Markup;

namespace GameLingo.Windows;

public partial class MainWindow
{
    // Central dictionary for static WPF text, refreshed without recreating the window.
    private static readonly (string Key,string Cs,string En,string Sk)[] ShellStrings =
    [
        ("DevPreview","Vývojové rozhraní","Development UI","Vývojové rozhranie"),
        ("Stop","■ Zastavit","■ Stop","■ Zastaviť"),
        ("Minimize","Minimalizovat","Minimize","Minimalizovať"),
        ("Maximize","Maximalizovat","Maximize","Maximalizovať"),
        ("Close","Zavřít","Close","Zavrieť"),
        ("Translation","Překlad","Translation","Preklad"),
        ("Profiles","Herní profily","Game profiles","Herné profily"),
        ("Regions","Oblasti OCR","OCR regions","Oblasti OCR"),
        ("Settings","Nastavení","Settings","Nastavenia"),
        ("Languages","Jazyky","Languages","Jazyky"),
        ("Stats","Statistiky","Statistics","Štatistiky"),
        ("Updates","Aktualizace","Updates","Aktualizácie"),
        ("Help","Nápověda","Help","Pomocník"),
        ("GameTranslation","Překlad her","Game translation","Preklad hier"),
        ("Subtitle","Překládej herní texty přímo na jejich místě v reálném čase","Translate game text in place, in real time","Prekladaj herné texty priamo na ich mieste v reálnom čase"),
        ("Standard","Standardní režim","Standard mode","Štandardný režim"),
        ("ManualRegions","Ruční nastavení oblastí","Manual region setup","Ručné nastavenie oblastí"),
        ("AutoHint","OCR celého vybraného zdroje; vyžaduje GPU a Windows OCR.","OCR of the selected source; requires GPU and Windows OCR.","OCR celého vybraného zdroja; vyžaduje GPU a Windows OCR."),
        ("Auto","Automatický režim","Automatic mode","Automatický režim"),
        ("AutoDetail","Celý obraz · překlad na místě","Full image · in-place translation","Celý obraz · preklad na mieste"),
        ("Processing","Režim zpracování","Processing mode","Režim spracovania"),
        ("ProcessingHint","Rychlost a stabilita zpracování v automatickém režimu.","Processing speed and stability in automatic mode.","Rýchlosť a stabilita spracovania v automatickom režime."),
        ("SpeedHint","Nastavení automatického režimu.","Automatic mode setting.","Nastavenie automatického režimu."),
        ("Fast","Rychlá","Fast","Rýchla"),
        ("FastDetail","Méně čekání","Less waiting","Menej čakania"),
        ("Balanced","Vyvážená","Balanced","Vyvážená"),
        ("BalancedDetail","Výchozí nastavení","Default setting","Predvolené nastavenie"),
        ("Stable","Stabilní","Stable","Stabilná"),
        ("StableDetail","Více potvrzení","More confirmations","Viac potvrdení"),
        ("Launch","Spustit překlad","Start translation","Spustiť preklad"),
        ("Status","Stav","Status","Stav"),
        ("ChooseSource","Vyber zdroj a povol překlad v Nastavení.","Choose a source and allow translation in Settings.","Vyber zdroj a povoľ preklad v Nastaveniach."),
        ("Capture","Snímání","Capture","Snímanie"),
        ("Stopped","Zastaveno","Stopped","Zastavené"),
        ("Inactive","Neaktivní","Inactive","Neaktívne"),
        ("CacheZero","0 záznamů","0 entries","0 záznamov"),
        ("Profile","Herní profil","Game profile","Herný profil"),
        ("EditProfile","Upravit profil","Edit profile","Upraviť profil"),
        ("Recognition","OCR a rozpoznávání","OCR and recognition","OCR a rozpoznávanie"),
        ("OcrModule","OCR modul","OCR engine","OCR modul"),
        ("OcrHint","Windows OCR je primární modul. Ve standardním režimu lze použít záložní Tesseract.","Windows OCR is the primary engine. Standard mode can use Tesseract as a fallback.","Windows OCR je primárny modul. V štandardnom režime možno použiť záložný Tesseract."),
        ("OcrRecommended","Windows OCR (doporučeno)","Windows OCR (recommended)","Windows OCR (odporúčané)"),
        ("Fallback","Záložní OCR (Tesseract)  ⓘ","Fallback OCR (Tesseract)  ⓘ","Záložné OCR (Tesseract)  ⓘ"),
        ("FallbackHint","Záložní OCR je dostupné pouze ve standardním režimu, pokud je jazykový model nainstalován.","Fallback OCR is available in standard mode if the language model is installed.","Záložné OCR je dostupné iba v štandardnom režime, ak je jazykový model nainštalovaný."),
        ("Advanced","Pokročilé možnosti","Advanced options","Pokročilé možnosti"),
        ("Compare","Porovnávat podobnost textu  ⓘ","Compare text similarity  ⓘ","Porovnávať podobnosť textu  ⓘ"),
        ("CompareHint","Automatický režim: podobný text vyžaduje další potvrzení.","Automatic mode: similar text requires extra confirmation.","Automatický režim: podobný text vyžaduje ďalšie potvrdenie."),
        ("Dropout","Ochrana proti krátkým výpadkům  ⓘ","Protect against brief dropouts  ⓘ","Ochrana proti krátkym výpadkom  ⓘ"),
        ("FixedHint","Pevná součást automatického režimu.","Always enabled in automatic mode.","Pevná súčasť automatického režimu."),
        ("Reconstruct","Odstranit původní text (rekonstrukce pozadí)","Replace original (background reconstruction)","Odstrániť originál (rekonštrukcia pozadia)"),
        ("ReconstructHint","Automatický režim rekonstruuje okolní barvy; nejde o přesnou obnovu scény.","Automatic mode approximates nearby colors; it cannot restore the exact scene.","Automatický režim rekonštruuje okolité farby; nejde o presnú obnovu scény."),
        ("Placement","Stabilizace polohy překladu","Stabilize translation position","Stabilizácia polohy prekladu"),
        ("ProfileHint","Vyber profil na hlavní stránce. Změny ulož tlačítkem Uložit.","Select a profile on the dashboard. Use Save to keep changes.","Vyber profil na hlavnej stránke. Zmeny ulož tlačidlom Uložiť."),
        ("CacheHint","Volitelná disková cache pro oba režimy; nejvýše 2 000 překladů. Vypnutí cache soubor nemaže.","Optional disk cache for both modes; up to 2,000 translations. Disabling the cache does not delete the file.","Voliteľná disková cache pre oba režimy; najviac 2 000 prekladov. Vypnutie cache súbor nevymaže."),
        ("UpdateHint","Ověřená aktualizace se spustí po potvrzení. Původní verze zůstane při chybě funkční. Pro další spuštění použij GameLingo - test v nabídce Start.","Verified update starts after confirmation. The previous version stays available if startup fails. Use GameLingo - test in the Start menu next time.","Overená aktualizácia sa spustí po potvrdení. Pôvodná verzia zostane pri chybe funkčná. Nabudúce použi GameLingo - test v ponuke Štart."),
        ("About","GameLingo pro Windows · vlastní aplikace","GameLingo for Windows · native application","GameLingo pre Windows · vlastná aplikácia")
    ];
    private void ApplyShellLanguage()
    {
        Language=XmlLanguage.GetLanguage(ui=="en"?"en-US":ui=="sk"?"sk-SK":"cs-CZ");
        foreach(var item in ShellStrings)Resources["L."+item.Key]=T(item.Cs,item.En,item.Sk);
        LocalizeLanguageChoices();
        RefreshCacheCaption();
        if(tray?.ContextMenuStrip is { } menu&&menu.Items.Count>=3){
            menu.Items[1].Text=T("Zastavit","Stop","Zastaviť");
            menu.Items[2].Text=T("Ukončit","Exit","Ukončiť");
        }
    }
    private void RefreshCacheCaption()
    {
        int n=memory.Count;
        int persisted=diskCache.Count; // Loaded only when explicitly used; do not read disk in the UI thread.
        CacheValue.Text=n.ToString(CultureInfo.GetCultureInfo(ui))+" "+T(n==1?"záznam":n>=2&&n<=4?"záznamy":"záznamů",n==1?"entry":"entries",n==1?"záznam":n>=2&&n<=4?"záznamy":"záznamov")+T(" · disk (načtené): "," · disk (loaded): "," · disk (načítané): ")+persisted.ToString(CultureInfo.GetCultureInfo(ui));
    }
    private sealed class UiError(string message):Exception(message) {}
    private string LocalError(Exception error)
    {
        if(error is UiError)return error.Message;
        if(error is CaptureStartupException startup && startup.InnerException is { } cause)
            return T("Inicializace ","Initialization of ","Inicializácia ")+startup.Phase+": "+LocalError(cause);
        return error.Message switch
        {
            "Invalid profile." or "Invalid profiles."=>T("Neplatný profil.","Invalid profile.","Neplatný profil."),
            "Invalid profile file. Original file has not been changed."=>T("Soubor profilů je neplatný. Původní soubor nebyl změněn.","Invalid profile file. Original file has not been changed.","Súbor profilov je neplatný. Pôvodný súbor nebol zmenený."),
            "Profile file too large."=>T("Soubor profilů je příliš velký.","Profile file too large.","Súbor profilov je príliš veľký."),
            "Rotated display: choose GDI."=>T("Otočený monitor: ve standardním režimu zvol GDI.","Rotated display: choose GDI in standard mode.","Otočený monitor: v štandardnom režime zvoľ GDI."),
            "DXGI requires one display containing the entire source. Choose GDI if necessary."=>T("DXGI vyžaduje jeden monitor obsahující celý zdroj. Ve standardním režimu lze použít GDI.","DXGI requires one display containing the entire source. Standard mode can use GDI.","DXGI vyžaduje jeden monitor obsahujúci celý zdroj. V štandardnom režime možno použiť GDI."),
            "Source moved outside selected display."=>T("Zdroj se přesunul mimo vybraný monitor.","Source moved outside selected display.","Zdroj sa presunul mimo vybraného monitora."),
            "Display geometry or format changed."=>T("Rozměry nebo formát monitoru se změnily.","Display geometry or format changed.","Rozmery alebo formát monitora sa zmenili."),
            _=>T("Operace selhala","Operation failed","Operácia zlyhala")+" ("+error.GetType().Name+"). "+T("Technický detail: ","Technical detail: ","Technický detail: ")+"0x"+error.HResult.ToString("X8",CultureInfo.InvariantCulture)
        };
    }
}

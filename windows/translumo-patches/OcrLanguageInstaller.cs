using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using Translumo.Infrastructure.Language;
using Translumo.OCR.WindowsOCR;
using Windows.Media.Ocr;

namespace Translumo.GameLingo;
internal static class OcrLanguageInstaller
{
    internal static bool Busy {get;private set;}
    internal static string CapabilityTag(string requested)
    {
        if(string.IsNullOrWhiteSpace(requested))return null;
        var choices=WindowsOCRHelper.GetAllLanguageOCRCapabilities();
        var exact=choices.FirstOrDefault(x=>string.Equals(x.LanguageTag,requested,StringComparison.OrdinalIgnoreCase));
        // Use only Microsoft's capability tags from the original fixed whitelist.
        // Do not pick a different Chinese or Serbian script automatically.
        if(exact!=null)return exact.NameTag;
        var primary=requested.Split('-')[0];
        if(primary.Equals("zh",StringComparison.OrdinalIgnoreCase)||primary.Equals("sr",StringComparison.OrdinalIgnoreCase))return null;
        return choices.FirstOrDefault(x=>string.Equals(x.ShortTag,primary,StringComparison.OrdinalIgnoreCase))?.NameTag;
    }
    internal static bool Available(LanguageDescriptor descriptor)
    {
        return OcrEngine.IsLanguageSupported(new Windows.Globalization.Language(descriptor.Code));
    }
    private static void Info(string message,MessageBoxImage icon=MessageBoxImage.Information)=>
        MessageBox.Show(message,"GameLingo",MessageBoxButton.OK,icon);
    // Returns true only if OCR was already available. A successful installation
    // intentionally does not resume capture behind the system prompt.
    internal static async Task<bool> CheckOrOfferAsync(LanguageDescriptor descriptor,bool explicitCheck=false)
    {
        if(Busy)return false;
        Busy=true;
        try{
            if(Available(descriptor)){
                if(explicitCheck)Info(UiText.T("Windows OCR is ready: ","Windows OCR je připraveno: ")+descriptor.Code);
                return true;
            }
            var tag=CapabilityTag(descriptor.Code);
            if(tag==null){
                Info(UiText.T("No known Windows OCR capability for this language. Choose another game language.","Pro tento jazyk není známý balíček Windows OCR. Vyberte jiný jazyk hry."),MessageBoxImage.Warning);
                return false;
            }
            var prompt=UiText.T("Windows OCR is missing for ","Chybí Windows OCR pro ")+tag+
                UiText.T(". Install it now from Windows Update? Windows will ask for administrator permission.",". Nainstalovat jej nyní z Windows Update? Windows požádá o oprávnění správce.");
            if(MessageBox.Show(prompt,"GameLingo",MessageBoxButton.YesNo,MessageBoxImage.Question)!=MessageBoxResult.Yes)return false;
            var start=new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"dism.exe")){
                UseShellExecute=true,Verb="runas",WindowStyle=ProcessWindowStyle.Normal
            };
            start.ArgumentList.Add("/Online");start.ArgumentList.Add("/Add-Capability");
            start.ArgumentList.Add("/CapabilityName:Language.OCR~~~"+tag+"~0.0.1.0");
            start.ArgumentList.Add("/NoRestart");
            using var process=Process.Start(start)??throw new InvalidOperationException("DISM did not start.");
            await process.WaitForExitAsync();
            if(Application.Current==null||Application.Current.Dispatcher.HasShutdownStarted)return false;
            if(process.ExitCode==3010){
                Info(UiText.T("OCR installed. Restart Windows, then start GameLingo again.","OCR nainstalováno. Restartujte Windows a poté znovu spusťte GameLingo."));
            }else if(process.ExitCode!=0){
                Info(UiText.T("Windows OCR installation failed. DISM exit code: ","Instalace Windows OCR selhala. Kód DISM: ")+process.ExitCode,MessageBoxImage.Warning);
            }else if(Available(descriptor)){
                Info(UiText.T("OCR installed. Start translation again.","OCR nainstalováno. Spusťte překlad znovu."));
            }else{
                Info(UiText.T("Windows completed installation but OCR is not yet available. Restart GameLingo; if needed, restart Windows or add the language in Windows Settings.","Windows dokončil instalaci, OCR ale ještě není dostupné. Restartujte GameLingo; případně restartujte Windows nebo přidejte jazyk v nastavení Windows."),MessageBoxImage.Warning);
            }
        }catch(Win32Exception ex) when(ex.NativeErrorCode==1223){
            Info(UiText.T("OCR installation canceled.","Instalace OCR zrušena."));
        }catch(Exception ex){
            Info(UiText.T("OCR check or installation failed: ","Kontrola nebo instalace OCR selhala: ")+ex.Message,MessageBoxImage.Warning);
        }finally{Busy=false;}
        return false;
    }
}

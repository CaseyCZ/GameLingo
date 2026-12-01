using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using Microsoft.Win32;
using GameLingo.Core;

namespace GameLingo.Windows;

public partial class MainWindow
{
    // Match the actual running binary to this user's Inno registration.
    // Portable builds continue to use the old two-phase ZIP handoff.
    private static bool IsInstalledBuild()
    {
        try{
            using var key=Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall\CaseyCZ.GameLingo.Windows_is1");
            if(key?.GetValue("InstallLocation") is not string path||!Path.IsPathFullyQualified(path))return false;
            return string.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(path)),
                Path.TrimEndingDirectorySeparator(Path.GetFullPath(AppContext.BaseDirectory)),StringComparison.OrdinalIgnoreCase);
        }catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or System.Security.SecurityException or ArgumentException or NotSupportedException){return false;}
    }
    private Task<WindowsUpdate?> CheckWindowsUpdateAsync(WindowsUpdater updater,CancellationToken token)=>
        IsInstalledBuild()?updater.CheckInstalledAsync(CurrentVersion(),token):updater.CheckNativeAsync(CurrentVersion(),token);

    private async Task DownloadInstalledUpdate(WindowsUpdater updater,WindowsUpdate update,CancellationToken token)
    {
        if(update.NativeZip||!IsInstalledBuild())throw new InvalidOperationException("Installer update requires registered installation.");
        if(MessageBox.Show(this,T("Stáhnout instalátor verze "+update.Version+"? Profily a nastavení zůstanou v uživatelském adresáři.",
            "Download setup for "+update.Version+"? Profiles and settings remain in the user data directory.",
            "Stiahnuť inštalátor verzie "+update.Version+"? Profily a nastavenia zostanú v používateľskom adresári."),
            "GameLingo",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
        var root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"GameLingo","Windows","Updates");
        var progress=new Progress<int>(p=>{if(!closing)Status.Text=T("Stahuji: ","Downloading: ","Sťahujem: ")+p+" %";});
        var file=await updater.DownloadAsync(update,root,progress,token);
        token.ThrowIfCancellationRequested();
        if(MessageBox.Show(this,T("SHA-256 instalátoru souhlasí. Testovací vydání nemá ověřený podpis vydavatele. Spustit průvodce aktualizací a zavřít GameLingo? Po zrušení instalace aplikaci znovu otevři z nabídky Start.",
            "Installer SHA-256 verified. This test release has no verified publisher signature. Open setup and close GameLingo? If you cancel setup, reopen the app from Start.",
            "SHA-256 inštalátora súhlasí. Testovacie vydanie nemá overený podpis vydavateľa. Spustiť sprievodcu aktualizáciou a zavrieť GameLingo? Po zrušení inštalácie aplikáciu znova otvor z ponuky Štart."),
            "GameLingo",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
        token.ThrowIfCancellationRequested();
        // Recheck downloaded bytes immediately before the interactive shell launch.
        await using(var stream=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.Read)){
            await WindowsUpdater.VerifyAsync(stream,update.Size,update.Sha256,token);
            token.ThrowIfCancellationRequested();
            using var setup=Process.Start(new ProcessStartInfo(file){UseShellExecute=true,WorkingDirectory=Path.GetDirectoryName(file)!})
                ??throw new InvalidOperationException("Installer process not started.");
        }
        // No success claim or silent install. Inno performs the user-approved update.
        Close();
    }
}

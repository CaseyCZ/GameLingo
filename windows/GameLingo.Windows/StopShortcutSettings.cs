using System;
using System.IO;
using System.Linq;
using System.Windows;
using GameLingo.Core;

namespace GameLingo.Windows;

public partial class MainWindow
{
    private static readonly uint[] ShortcutModifiers=[3,2,1,7,6,5];
    private static readonly string[] ShortcutModifierNames=["Ctrl+Alt","Ctrl","Alt","Ctrl+Alt+Shift","Ctrl+Shift","Alt+Shift"];
    private static readonly uint[] ShortcutKeys=Enumerable.Range(0x70,12).Concat(Enumerable.Range(0x41,26)).Select(x=>(uint)x).ToArray();
    private readonly string stopShortcutPath=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"GameLingo","Windows","stop-shortcut.json");
    private StopShortcut stopShortcut=StopShortcut.Default;
    private int stopShortcutId=1;
    private static string ShortcutKeyName(uint key)=>key>=0x70?"F"+(key-0x70+1):((char)key).ToString();
    private static string ShortcutName(StopShortcut value)=>ShortcutModifierNames[Array.IndexOf(ShortcutModifiers,value.Modifiers)]+"+"+ShortcutKeyName(value.Key);
    private void InitializeStopShortcut()
    {
        stopShortcut=previewSmoke?StopShortcut.Default:StopShortcut.Load(stopShortcutPath);
        StopShortcutModifiers.ItemsSource=ShortcutModifierNames;
        StopShortcutKey.ItemsSource=ShortcutKeys.Select(ShortcutKeyName).ToArray();
        SelectStopShortcut(stopShortcut);
    }
    private void SelectStopShortcut(StopShortcut value)
    {
        StopShortcutModifiers.SelectedIndex=Array.IndexOf(ShortcutModifiers,value.Modifiers);
        StopShortcutKey.SelectedIndex=Array.IndexOf(ShortcutKeys,value.Key);
    }
    private void LocalizeStopShortcut()
    {
        StopShortcutLabel.Text=T("Klávesová zkratka pro zastavení překladu","Stop translation shortcut","Klávesová skratka na zastavenie prekladu");
        ApplyStopShortcut.Content=T("Použít","Apply","Použiť");
        ResetStopShortcut.Content=T("Výchozí","Default","Predvolená");
        RefreshStopShortcutStatus();
    }
    private void RefreshStopShortcutHelp()
    {
        Help.Text=ShortcutName(stopShortcut)+" "+T("zastaví překlad. Používej okno nebo borderless fullscreen. Samostatné zóny se nesmí překrývat. Nahrazení originálu vyžaduje GPU.","stops translation. Use windowed or borderless fullscreen. Separate regions must not overlap. Replacing original text requires GPU capture.","zastaví preklad. Použi okno alebo borderless fullscreen. Samostatné zóny sa nesmú prekrývať. Nahradenie originálu vyžaduje GPU.");
    }
    private void RefreshStopShortcutStatus()
    {
        StopShortcutStatus.Text=ShortcutName(stopShortcut)+" — "+(hotkey||previewSmoke
            ?T("Aktivní zkratka","Active shortcut","Aktívna skratka")
            :T("Zkratka není dostupná. Vyber jinou a použij ji.","Shortcut unavailable. Choose another and apply it.","Skratka nie je dostupná. Vyber inú a použi ju."));
        RefreshStopShortcutHelp();
    }
    private void ApplyStopShortcutClicked(object sender,RoutedEventArgs e)
    {
        if(StopShortcutModifiers.SelectedIndex<0||StopShortcutKey.SelectedIndex<0)return;
        ChangeStopShortcut(new(ShortcutModifiers[StopShortcutModifiers.SelectedIndex],ShortcutKeys[StopShortcutKey.SelectedIndex]));
    }
    private void ResetStopShortcutClicked(object sender,RoutedEventArgs e)
    {
        SelectStopShortcut(StopShortcut.Default);
        ChangeStopShortcut(StopShortcut.Default);
    }
    private void ChangeStopShortcut(StopShortcut next)
    {
        if(!next.Valid||session!=null||updateSession!=null||updateCandidate||closing)return;
        if(previewSmoke){stopShortcut=next;RefreshStopShortcutStatus();return;}
        if(hwnd==0)return;
        if(hotkey&&next==stopShortcut){RefreshStopShortcutStatus();return;}
        // Register under an alternate id before releasing the working shortcut.
        int candidateId=stopShortcutId==1?2:1;
        if(!Native.RegisterHotKey(hwnd,candidateId,next.NativeModifiers,next.Key)){
            StopShortcutStatus.Text=ShortcutName(next)+" — "+T("Zkratka je obsazená nebo nepovolená. Původní nastavení zůstává.","Shortcut is reserved or unavailable. Previous setting retained.","Skratka je obsadená alebo nepovolená. Pôvodné nastavenie zostáva.");
            return;
        }
        try{next.Save(stopShortcutPath);}
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){
            Native.UnregisterHotKey(hwnd,candidateId);
            StopShortcutStatus.Text=T("Zkratku nelze uložit. Původní nastavení zůstává.","Could not save shortcut. Previous setting retained.","Skratku nemožno uložiť. Pôvodné nastavenie zostáva.");
            return;
        }
        if(hotkey)Native.UnregisterHotKey(hwnd,stopShortcutId);
        stopShortcutId=candidateId;stopShortcut=next;hotkey=true;
        SelectStopShortcut(next);RefreshStopShortcutStatus();
    }
}

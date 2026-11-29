// GameLingo additions to the pinned Translumo application.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using GameLingo.Core;
using Translumo.Configuration;

namespace Translumo.GameLingo;

public sealed class ZoneSettings
{
    private readonly string path=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"GameLingo","Translumo","zones.json");
    private TranslumoZoneOptions options=new(new List<ScreenZone>());
    private bool invalid;
    public ZoneSettings()
    {
        try{
            if(File.Exists(path)){
                if(new FileInfo(path).Length>65536)throw new InvalidDataException();
                options=JsonSerializer.Deserialize<TranslumoZoneOptions>(File.ReadAllText(path))??throw new InvalidDataException();
                if(!options.Valid)throw new InvalidDataException();
            }
        }catch(Exception){invalid=true;options=new(new List<ScreenZone>());}
    }
    public TranslumoZoneOptions Snapshot()=>options with{Zones=new List<ScreenZone>(options.Zones)};
    public bool Edit(ScreenCaptureConfiguration capture)
    {
        if(invalid){MessageBox.Show(UiText.T("Invalid zone settings. Original file was preserved: ","Neplatné nastavení zón. Původní soubor byl zachován: ")+path,"GameLingo");return false;}
        var draft=Snapshot();
        var dialog=new Window{Title=UiText.T("GameLingo · Translation zones","GameLingo · Zóny překladu"),Width=560,Height=460,
            MinWidth=480,MinHeight=400,WindowStartupLocation=WindowStartupLocation.CenterScreen,Topmost=true};
        dialog.Background=new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(18,24,40));
        dialog.Foreground=System.Windows.Media.Brushes.White;
        var root=new DockPanel{Margin=new Thickness(16)};
        var bottom=new StackPanel();DockPanel.SetDock(bottom,Dock.Bottom);root.Children.Add(bottom);
        var list=new ListBox{Margin=new Thickness(0,8,0,8),Background=new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(30,41,59)),Foreground=System.Windows.Media.Brushes.White};
        var history=new CheckBox{Content=UiText.T("Show dialogue history (last 3 translations)","Zobrazit historii dialogu (poslední 3 překlady)"),IsChecked=draft.History,Margin=new Thickness(0,8,0,4)};
        var gpu=new CheckBox{Content=UiText.T("DXGI capture (optional; default is GDI)","GPU snímání DXGI (volitelné, výchozí je GDI)"),IsChecked=draft.Gpu,Margin=new Thickness(0,4,0,8)};
        history.Foreground=gpu.Foreground=System.Windows.Media.Brushes.White;
        bottom.Children.Add(history);bottom.Children.Add(gpu);
        var status=new TextBlock{TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,4,0,8),Foreground=System.Windows.Media.Brushes.White,Text=UiText.T("Add a zone to start.","Přidejte zónu překladu.")};
        bottom.Children.Add(status);
        var controls=new WrapPanel();bottom.Children.Add(controls);
        Button Action(string title,Action click){var b=new Button{Content=title,Margin=new Thickness(0,3,8,3),Padding=new Thickness(10,5,10,5)};b.Click+=(_,_)=>click();controls.Children.Add(b);return b;}
        void Refresh(){list.ItemsSource=draft.Zones.Select((z,i)=>$"{i+1:00} · {z.Input.X},{z.Input.Y} · {z.Input.Width}×{z.Input.Height} · "+(z.ReplaceOriginal?UiText.T("Replace original","Překrytí originálu"):UiText.T("Separate output","Samostatný výstup"))).ToArray();if(draft.Zones.Count>0)list.SelectedIndex=draft.Zones.Count-1;}
        ScreenRect Select()
        {
            dialog.Opacity=0;
            try{
                var selection=new SelectionAreaWindow();
                if(selection.ShowDialog()!=true)return null;
                var r=selection.SelectedArea;
                var rect=new ScreenRect((int)r.X,(int)r.Y,(int)r.Width,(int)r.Height);
                return rect.Valid?rect:null;
            }finally{dialog.Opacity=1;dialog.Activate();}
        }
        void Add(bool replace)
        {
            if(draft.Zones.Count>=10){status.Text=UiText.T("Maximum 10 zones.","Nejvýše 10 zón.");return;}
            status.Text=UiText.T("Select OCR region.","Vyberte oblast původního textu.");
            var input=Select();if(input==null)return;
            if(!replace)status.Text=UiText.T("Select translation output region.","Vyberte oblast pro zobrazení překladu.");
            var output=replace?input:Select();if(output==null)return;
            var zone=new ScreenZone(input,output,replace);
            var next=draft with{Zones=draft.Zones.Append(zone).ToList()};
            if(!next.Valid){status.Text=UiText.T("Regions overlap. Choose a free output area.","Oblasti se překrývají. Vyberte volnou výstupní oblast.");return;}
            draft=next;status.Text=UiText.T("Zone added.","Zóna přidána.");Refresh();
        }
        Action(UiText.T("Add over original","Přidat přes originál"),()=>Add(true));
        Action(UiText.T("Add separate output","Přidat samostatný výstup"),()=>Add(false));
        Action(UiText.T("Remove","Odebrat"),()=>{int i=list.SelectedIndex;if(i>=0){draft.Zones.RemoveAt(i);Refresh();}});
        Action(UiText.T("Save","Uložit"),()=>{
            try{
                var next=draft with{History=history.IsChecked==true,Gpu=gpu.IsChecked==true};
                if(!next.Valid)throw new InvalidDataException(UiText.T("Invalid zones.","Neplatné zóny."));
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllText(path+".tmp",JsonSerializer.Serialize(next,new JsonSerializerOptions{WriteIndented=true}));
                File.Move(path+".tmp",path,true);
                options=next;
                capture.CaptureArea=next.Zones.Count==0?System.Drawing.RectangleF.Empty:ToRectangle(next.Zones[0].Input);
                dialog.DialogResult=true;
            }catch(Exception ex){status.Text=ex.Message;}
        });
        Action(UiText.T("Cancel","Zrušit"),()=>dialog.DialogResult=false);
        root.Children.Add(list);dialog.Content=root;Refresh();
        return dialog.ShowDialog()==true;
    }
    internal static System.Drawing.RectangleF ToRectangle(ScreenRect r)=>new(r.X,r.Y,r.Width,r.Height);
}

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
        if(invalid){MessageBox.Show("Invalid zone settings. Original file was preserved: "+path,"GameLingo");return false;}
        var draft=Snapshot();
        var dialog=new Window{Title="GameLingo · Translation zones",Width=560,Height=460,
            MinWidth=480,MinHeight=400,WindowStartupLocation=WindowStartupLocation.CenterScreen,Topmost=true};
        var root=new DockPanel{Margin=new Thickness(16)};
        var bottom=new StackPanel();DockPanel.SetDock(bottom,Dock.Bottom);root.Children.Add(bottom);
        var list=new ListBox{Margin=new Thickness(0,8,0,8)};
        var history=new CheckBox{Content="Show dialogue history (last 3 translations)",IsChecked=draft.History,Margin=new Thickness(0,8,0,4)};
        var gpu=new CheckBox{Content="DXGI capture (optional; default is GDI)",IsChecked=draft.Gpu,Margin=new Thickness(0,4,0,8)};
        bottom.Children.Add(history);bottom.Children.Add(gpu);
        var status=new TextBlock{TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,4,0,8)};
        bottom.Children.Add(status);
        var controls=new WrapPanel();bottom.Children.Add(controls);
        Button Action(string title,Action click){var b=new Button{Content=title,Margin=new Thickness(0,3,8,3),Padding=new Thickness(10,5,10,5)};b.Click+=(_,_)=>click();controls.Children.Add(b);return b;}
        void Refresh(){list.ItemsSource=draft.Zones.Select((z,i)=>$"{i+1:00} · {z.Input.X},{z.Input.Y} · {z.Input.Width}×{z.Input.Height} · "+(z.ReplaceOriginal?"Replace original":"Separate output")).ToArray();if(draft.Zones.Count>0)list.SelectedIndex=draft.Zones.Count-1;}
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
            if(draft.Zones.Count>=10){status.Text="Maximum 10 zones.";return;}
            status.Text="Select OCR region.";
            var input=Select();if(input==null)return;
            var output=replace?input:Select();if(output==null)return;
            var zone=new ScreenZone(input,output,replace);
            var next=draft with{Zones=draft.Zones.Append(zone).ToList()};
            if(!next.Valid){status.Text="Regions overlap. Choose a free output area.";return;}
            draft=next;status.Text="Zone added.";Refresh();
        }
        Action("Add over original",()=>Add(true));
        Action("Add separate output",()=>Add(false));
        Action("Remove",()=>{int i=list.SelectedIndex;if(i>=0){draft.Zones.RemoveAt(i);Refresh();}});
        Action("Save",()=>{
            try{
                var next=draft with{History=history.IsChecked==true,Gpu=gpu.IsChecked==true};
                if(!next.Valid)throw new InvalidDataException("Invalid zones.");
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllText(path+".tmp",JsonSerializer.Serialize(next,new JsonSerializerOptions{WriteIndented=true}));
                File.Move(path+".tmp",path,true);
                options=next;
                capture.CaptureArea=next.Zones.Count==0?System.Drawing.RectangleF.Empty:ToRectangle(next.Zones[0].Input);
                dialog.DialogResult=true;
            }catch(Exception ex){status.Text=ex.Message;}
        });
        Action("Cancel",()=>dialog.DialogResult=false);
        root.Children.Add(list);dialog.Content=root;Refresh();
        return dialog.ShowDialog()==true;
    }
    internal static System.Drawing.RectangleF ToRectangle(ScreenRect r)=>new(r.X,r.Y,r.Width,r.Height);
}

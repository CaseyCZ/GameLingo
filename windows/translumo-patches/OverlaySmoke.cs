// Exercises actual WPF window show/render/hide/close without capturing a game.
using System;
using System.Windows;
using System.Windows.Interop;
using GameLingo.Core;
using Translumo.Configuration;
namespace Translumo.GameLingo;
internal static class OverlaySmoke
{
    internal static void Run()
    {
        var rect=new ScreenRect(10,10,300,80);
        var screen=new ScreenRect(0,0,800,600);
        var patch=BackgroundReconstruction.Build(rect,rect,screen,(x,y)=>0x304860,true);
        for(int i=0;i<12;i++){
            var automatic=i%3==2;
            var zone=new ScreenZone(rect,rect,i%3!=0);
            var overlay=new ZoneOverlay(zone,ChatWindowConfiguration.Default,automatic?patch.BackgroundRgb:(int?)null,automatic?patch:null,automatic?rect:null);
            try{
                overlay.Show();
                if(new WindowInteropHelper(overlay).Handle==IntPtr.Zero)throw new InvalidOperationException("Overlay handle missing");
                overlay.Render("Překlad herního textu");
                overlay.UpdateLayout();
                if(!overlay.HasVisibleCaption)throw new InvalidOperationException("Caption not visible");
                if(automatic){
                    var changed=BackgroundReconstruction.Build(rect,rect,screen,(x,y)=>0x705040,true);
                    overlay.UpdateBackground(changed);overlay.UpdateLayout();
                    if(!overlay.HasVisibleCaption)throw new InvalidOperationException("Background update hid caption");
                }
                overlay.Render("");
                if(overlay.HasVisibleCaption)throw new InvalidOperationException("Caption not cleared");
                overlay.Render("Nový text");
                overlay.UpdateLayout();
                if(!overlay.HasVisibleCaption)throw new InvalidOperationException("Caption not restored");
            }finally{overlay.Close();}
        }
    }
}

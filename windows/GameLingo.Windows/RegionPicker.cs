using System;
using System.Drawing;
using System.Windows.Forms;
using GameLingo.Core;
using Region=GameLingo.Core.Region;

namespace GameLingo.Windows;
internal sealed class RegionPicker : Form
{
    private readonly Rectangle source;
    private Point? start;
    private Rectangle selection;
    public Region? Selected {get;private set;}
    private readonly string hint;
    public RegionPicker(Rectangle bounds,string hint)
    {
        this.hint=hint;source=bounds; FormBorderStyle=FormBorderStyle.None; StartPosition=FormStartPosition.Manual;
        Bounds=bounds; TopMost=true; ShowInTaskbar=false; BackColor=Color.Black; Opacity=.35;
        Cursor=Cursors.Cross; KeyPreview=true; DoubleBuffered=true;
        MouseDown+=(_,e)=>{if(e.Button==MouseButtons.Left){start=e.Location;selection=Rectangle.Empty;}};
        MouseMove+=(_,e)=>{if(start is Point p){selection=Rectangle.FromLTRB(Math.Min(p.X,e.X),Math.Min(p.Y,e.Y),Math.Max(p.X,e.X),Math.Max(p.Y,e.Y));Invalidate();}};
        MouseUp+=(_,e)=>{
            if(e.Button!=MouseButtons.Left||start is not Point p)return;
            selection=Rectangle.FromLTRB(Math.Min(p.X,e.X),Math.Min(p.Y,e.Y),Math.Max(p.X,e.X),Math.Max(p.Y,e.Y));
            var rect=Rectangle.Intersect(new Rectangle(0,0,ClientSize.Width,ClientSize.Height),selection);
            var region=Native.Normalize(source,new Rectangle(source.X+rect.X,source.Y+rect.Y,rect.Width,rect.Height));
            if(region.Valid){Selected=region;DialogResult=DialogResult.OK;Close();}else{start=null;Invalidate();}
        };
        KeyDown+=(_,e)=>{if(e.KeyCode==Keys.Escape){DialogResult=DialogResult.Cancel;Close();}};
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        using var pen=new Pen(Color.Yellow,4); e.Graphics.DrawRectangle(pen,selection);
        e.Graphics.DrawString(hint,SystemFonts.MessageBoxFont!,Brushes.White,12,12);
    }
}

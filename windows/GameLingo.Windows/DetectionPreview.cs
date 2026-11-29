using System.Drawing;
using System.Windows.Forms;
namespace GameLingo.Windows;
internal sealed class DetectionPreview : Form
{
    private readonly Rectangle input,output;
    private readonly string hint;
    public DetectionPreview(Rectangle source,Rectangle input,Rectangle output,string hint)
    {
        this.input=new Rectangle(input.X-source.X,input.Y-source.Y,input.Width,input.Height);
        this.output=new Rectangle(output.X-source.X,output.Y-source.Y,output.Width,output.Height);
        this.hint=hint;
        FormBorderStyle=FormBorderStyle.None;StartPosition=FormStartPosition.Manual;Bounds=source;
        TopMost=true;ShowInTaskbar=false;BackColor=Color.Black;Opacity=.50;KeyPreview=true;DoubleBuffered=true;
        KeyDown+=(_,e)=>{
            if(e.KeyCode==Keys.Enter){DialogResult=DialogResult.OK;Close();}
            else if(e.KeyCode==Keys.Escape){DialogResult=DialogResult.Cancel;Close();}
        };
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        using var yellow=new Pen(Color.Yellow,5);using var green=new Pen(Color.Lime,5);
        e.Graphics.DrawRectangle(yellow,input);e.Graphics.DrawRectangle(green,output);
        e.Graphics.DrawString(hint,SystemFonts.MessageBoxFont!,Brushes.White,12,12);
    }
}

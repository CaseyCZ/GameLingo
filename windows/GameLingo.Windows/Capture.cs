using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using Tesseract;
using GameLingo.Core;

namespace GameLingo.Windows;
internal sealed class Capture : IDisposable
{
    private readonly TesseractEngine engine;
    public Capture(string source)
    {
        var language=source switch{"en"=>"eng","de"=>"deu","fr"=>"fra","es"=>"spa","it"=>"ita","pt"=>"por",_=>throw new ArgumentException()};
        engine=new TesseractEngine(Path.Combine(AppContext.BaseDirectory,"tessdata"),language,EngineMode.LstmOnly);
    }
    public string Read(Rectangle rect,bool automatic)
    {
        if(rect.Width<4||rect.Height<4||rect.Width>7680||rect.Height>4320)return "";
        using var bitmap=new Bitmap(rect.Width,rect.Height,PixelFormat.Format24bppRgb);
        using(var graphics=Graphics.FromImage(bitmap))graphics.CopyFromScreen(rect.Location,System.Drawing.Point.Empty,rect.Size,CopyPixelOperation.SourceCopy);
        // Bound work for 4K displays and scale small subtitle strips for OCR.
        var scale=Math.Min(2.0,Math.Min(1920.0/rect.Width,1080.0/rect.Height));
        using var scaled=new Bitmap(bitmap,Math.Max(1,(int)(rect.Width*scale)),Math.Max(1,(int)(rect.Height*scale)));
        using var stream=new MemoryStream();scaled.Save(stream,System.Drawing.Imaging.ImageFormat.Png);
        using var pix=Pix.LoadFromMemory(stream.ToArray());
        using var page=engine.Process(pix,automatic?PageSegMode.SparseText:PageSegMode.SingleBlock);
        if(page.GetMeanConfidence()<.40f)return "";
        return page.GetText().Trim();
    }
    public void Dispose()=>engine.Dispose();
}

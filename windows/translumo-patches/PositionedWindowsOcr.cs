// Additional geometry reader; original Translumo WindowsOCREngine is unchanged.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using GameLingo.Core;
using Translumo.Infrastructure.Language;
using Translumo.OCR.WindowsOCR;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage.Streams;
namespace Translumo.GameLingo;
internal sealed class PositionedWindowsOcr : WindowsOCREngine
{
    public PositionedWindowsOcr(LanguageDescriptor descriptor):base(descriptor){}
    public IReadOnlyList<PositionedText> Read(byte[] bytes,ScreenRect screen)
    {
        if(MsEngine==null)throw new InvalidOperationException("Windows OCR language unavailable.");
        using var input=new MemoryStream(bytes);using var image=new Bitmap(input);
        double scale=Math.Min(1.0,(double)OcrEngine.MaxImageDimension/Math.Max(image.Width,image.Height));
        using var reduced=scale<1?new Bitmap(image,Math.Max(1,(int)(image.Width*scale)),Math.Max(1,(int)(image.Height*scale))):null;
        var bitmap=reduced??image;
        using var stream=new InMemoryRandomAccessStream();
        bitmap.Save(stream.AsStream(),ImageFormat.Bmp);stream.Seek(0);
        var decoder=BitmapDecoder.CreateAsync(stream).AsTask().GetAwaiter().GetResult();
        using var software=decoder.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8,BitmapAlphaMode.Ignore).AsTask().GetAwaiter().GetResult();
        var recognized=MsEngine.RecognizeAsync(software).AsTask().GetAwaiter().GetResult();
        var lines=new List<PositionedText>();
        foreach(var line in recognized.Lines){
            if(line.Words.Count==0)continue;
            var text=System.Text.RegularExpressions.Regex.Replace(line.Text.Trim(),@"\s+"," ");
            int x=Math.Max(0,(int)Math.Floor(line.Words.Min(w=>w.BoundingRect.X)*image.Width/bitmap.Width)-2);
            int y=Math.Max(0,(int)Math.Floor(line.Words.Min(w=>w.BoundingRect.Y)*image.Height/bitmap.Height)-2);
            int right=Math.Min(image.Width,(int)Math.Ceiling(line.Words.Max(w=>w.BoundingRect.X+w.BoundingRect.Width)*image.Width/bitmap.Width)+2);
            int bottom=Math.Min(image.Height,(int)Math.Ceiling(line.Words.Max(w=>w.BoundingRect.Y+w.BoundingRect.Height)*image.Height/bitmap.Height)+2);
            if(right-x<8||bottom-y<8)continue;
            var color=image.GetPixel(Math.Max(0,x-2),Math.Max(0,y-2));
            // Quantize color to prevent slight background changes resetting text stabilization.
            int rgb=((color.R&0xE0)<<16)|((color.G&0xE0)<<8)|(color.B&0xE0);
            lines.Add(new PositionedText(new ScreenRect(screen.X+x,screen.Y+y,right-x,bottom-y),text,rgb));
        }
        return TextPlacement.Select(lines,screen);
    }
}

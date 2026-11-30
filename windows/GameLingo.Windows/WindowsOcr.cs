// Adapted from Translumo (ramjke and contributors), Apache-2.0.
// Upstream: src/Translumo.OCR/WindowsOCR/WindowsOCREngine.cs
// Commit: dc7fe322d68ec5d7d2664a0fa044770bdfe0141d
// Modified for GameLingo: language selection, deterministic disposal, BMP,
// bounded image dimensions and line geometry; synchronous use only on OCR worker.
// SPDX-License-Identifier: Apache-2.0
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage.Streams;

namespace GameLingo.Windows;
internal sealed class WindowsOcr
{
    private readonly OcrEngine engine;
    private WindowsOcr(OcrEngine engine)=>this.engine=engine;
    public static WindowsOcr? TryCreate(string source)
    {
        var language=OcrEngine.AvailableRecognizerLanguages.FirstOrDefault(l=>
            string.Equals(l.LanguageTag.Split('-')[0],source,StringComparison.OrdinalIgnoreCase));
        if(language==null)return null;
        var engine=OcrEngine.TryCreateFromLanguage(language);
        return engine==null?null:new WindowsOcr(engine);
    }
    public OcrResult Read(Bitmap bitmap)
    {
        if(bitmap.Width>OcrEngine.MaxImageDimension||bitmap.Height>OcrEngine.MaxImageDimension)
            throw new ArgumentException("OCR image exceeds Windows OCR limits.");
        using var stream=new InMemoryRandomAccessStream();
        bitmap.Save(stream.AsStream(),ImageFormat.Bmp);
        stream.Seek(0);
        var decoder=BitmapDecoder.CreateAsync(stream).AsTask().GetAwaiter().GetResult();
        using var softwareBitmap=decoder.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8,BitmapAlphaMode.Ignore).AsTask().GetAwaiter().GetResult();
        return engine.RecognizeAsync(softwareBitmap).AsTask().GetAwaiter().GetResult();
    }
}

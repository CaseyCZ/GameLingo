// Adapted from Translumo (ramjke and contributors), Apache-2.0.
// Upstream: src/Translumo.OCR/WindowsOCR/WindowsOCREngine.cs
// Commit: dc7fe322d68ec5d7d2664a0fa044770bdfe0141d
// Modified for GameLingo: language selection, deterministic disposal, direct BGRA pixels,
// bounded image dimensions and line geometry; synchronous use only on OCR worker.
// SPDX-License-Identifier: Apache-2.0
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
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
        using var converted=bitmap.PixelFormat==PixelFormat.Format32bppArgb?null:bitmap.Clone(new Rectangle(0,0,bitmap.Width,bitmap.Height),PixelFormat.Format32bppArgb);
        var source=converted??bitmap;
        using var writer=new DataWriter();
        var row=new byte[checked(source.Width*4)];
        var bits=source.LockBits(new Rectangle(0,0,source.Width,source.Height),ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
        try{
            for(int y=0;y<source.Height;y++){
                Marshal.Copy(IntPtr.Add(bits.Scan0,checked(y*bits.Stride)),row,0,row.Length);
                writer.WriteBytes(row);
            }
        }finally{source.UnlockBits(bits);Array.Clear(row);}
        var buffer=writer.DetachBuffer();
        using var softwareBitmap=SoftwareBitmap.CreateCopyFromBuffer(buffer,BitmapPixelFormat.Bgra8,source.Width,source.Height,BitmapAlphaMode.Ignore);
        return engine.RecognizeAsync(softwareBitmap).AsTask().GetAwaiter().GetResult();
    }
}

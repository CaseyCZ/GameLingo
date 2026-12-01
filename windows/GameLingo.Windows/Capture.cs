using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using Tesseract;
using GameLingo.Core;

namespace GameLingo.Windows;
internal sealed class CaptureStartupException(string phase, Exception inner) : Exception(phase, inner)
{
    internal string Phase { get; } = phase;
}
internal sealed class Capture : IDisposable
{
    private TesseractEngine? engine;
    private WindowsOcr? windowsOcr;
    private readonly string tessLanguage;
    private readonly bool allowFallback;
    private readonly DesktopGpuCapture? gpu;
    private readonly GameLingo.Core.FrameMemo<(Rectangle Region,bool Automatic)> memo=new(10);
    private readonly System.Collections.Generic.Dictionary<(Rectangle Region,bool Automatic),(long Version,string Text)> gpuMemo=new();
    // Exact pixel digest: never accept approximate similarity for subtitle characters.
    internal static string Fingerprint(Bitmap bitmap)
    {
        using var hash=System.Security.Cryptography.IncrementalHash.CreateHash(System.Security.Cryptography.HashAlgorithmName.SHA256);
        var rect=new Rectangle(0,0,bitmap.Width,bitmap.Height);
        var bits=bitmap.LockBits(rect,ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
        byte[]? row=null;
        try{
            int size=checked(bitmap.Width*4);
            row=System.Buffers.ArrayPool<byte>.Shared.Rent(size);
            for(int y=0;y<bitmap.Height;y++){
                System.Runtime.InteropServices.Marshal.Copy(IntPtr.Add(bits.Scan0,checked(y*bits.Stride)),row,0,size);
                hash.AppendData(row,0,size);
            }
            return Convert.ToHexString(hash.GetHashAndReset());
        }finally{bitmap.UnlockBits(bits);if(row!=null)System.Buffers.ArrayPool<byte>.Shared.Return(row,clearArray:true);}
    }
    public string Backend => (gpu == null ? "GDI" : "DXGI / D3D11") + (windowsOcr!=null?" · Windows OCR":" · Tesseract");
    public Capture(string source, Rectangle bounds, bool useGpu,bool preferTesseract=false,bool allowFallback=true)
        : this(source,bounds,useGpu,WindowsOcr.TryCreate,preferTesseract,allowFallback) {}
    private Capture(string source, Rectangle bounds, bool useGpu, Func<string,WindowsOcr?> createWindowsOcr,bool preferTesseract=false,bool allowFallback=true)
    {
        var language=source switch{"en"=>"eng","de"=>"deu","fr"=>"fra","es"=>"spa","it"=>"ita","pt"=>"por",_=>throw new ArgumentException()};
        tessLanguage=language;this.allowFallback=allowFallback;
        // WinRT OCR can throw during activation on unpackaged desktop systems,
        // not just return null when a recognition language is unavailable.
        try { if(!preferTesseract)windowsOcr=createWindowsOcr(source); }
        catch(Exception ex) when(ex is InvalidOperationException or System.Runtime.InteropServices.COMException
            or NotSupportedException or UnauthorizedAccessException or TypeLoadException or DllNotFoundException)
        { if(!allowFallback)throw new CaptureStartupException("Windows OCR",ex);windowsOcr=null; }
        catch(Exception ex) { throw new CaptureStartupException("Windows OCR",ex); }
        if(windowsOcr==null){
            if(!preferTesseract&&!allowFallback)throw new CaptureStartupException("Windows OCR",new NotSupportedException("OCR language unavailable."));
            OpenTesseract();
        }
        try { if(useGpu) gpu=new DesktopGpuCapture(bounds); }
        catch(Exception ex) { engine?.Dispose(); throw new CaptureStartupException("DXGI",ex); }
    }
    private void OpenTesseract()
    {
        try{engine=new TesseractEngine(Path.Combine(AppContext.BaseDirectory,"tessdata"),tessLanguage,EngineMode.LstmOnly);}
        catch(Exception ex){throw new CaptureStartupException("Tesseract",ex);}
    }
    private static bool CanRecoverOcr(Exception ex)=>ex is InvalidOperationException or System.Runtime.InteropServices.COMException
        or NotSupportedException or UnauthorizedAccessException or TypeLoadException or DllNotFoundException;
    private void RecoverOcr(Exception ex)
    {
        if(!allowFallback||!CanRecoverOcr(ex))throw new CaptureStartupException("Windows OCR",ex);
        OpenTesseract();windowsOcr=null;
    }
    private global::Windows.Media.Ocr.OcrResult? ReadWindows(Bitmap bitmap)
    {
        if(windowsOcr==null)return null;
        try{return windowsOcr.Read(bitmap);}
        catch(Exception ex){RecoverOcr(ex);return null;}
    }
    // Package smoke: test both the real activation path and injected failures
    // using synthetic local pixels, without desktop capture or online translation.
    internal static void RunOcrStartupSmoke()
    {
        using var bitmap=new Bitmap(320,100,PixelFormat.Format32bppArgb);
        using(var graphics=Graphics.FromImage(bitmap)){
            graphics.Clear(Color.White);
            using var font=new Font("Arial",28,FontStyle.Regular,GraphicsUnit.Pixel);
            graphics.DrawString("TEST GAME",font,Brushes.Black,12,24);
        }
        using(var capture=new Capture("en",Rectangle.Empty,false)){
            var read=capture.ReadWindows(bitmap);
            var value=read?.Text??capture.Recognize(bitmap,PageSegMode.SingleBlock).Text;
            if(!value.Contains("TEST",StringComparison.OrdinalIgnoreCase))throw new InvalidOperationException("Real OCR startup smoke did not recognize synthetic text.");
        }
        foreach(var factory in new Func<string,WindowsOcr?>[]{
            _=>null,
            _=>throw new InvalidOperationException("Synthetic OCR activation failure"),
            _=>throw new System.Runtime.InteropServices.COMException("Synthetic OCR activation failure")
        }){
            using var capture=new Capture("en",Rectangle.Empty,false,factory);
            if(capture.windowsOcr!=null||capture.engine==null||!capture.Backend.Contains("Tesseract"))
                throw new InvalidOperationException("Standard OCR fallback was not initialized.");
            var recognized=capture.Recognize(bitmap,PageSegMode.SingleBlock);
            if(!recognized.Text.Contains("TEST",StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Packaged fallback OCR did not recognize synthetic test text.");
            var positioned=capture.ReadPositioned(bitmap,new ScreenRect(-320,100,320,100));
            if(!System.Linq.Enumerable.Any(positioned,line=>line.Text.Contains("TEST",StringComparison.OrdinalIgnoreCase)&&line.Bounds.X>=-320&&line.Bounds.Y>=100))
                throw new InvalidOperationException("Automatic fallback OCR did not return positioned text.");
        }
    }
    // Shared OCR geometry path for full-source automatic mode, including Tesseract fallback.
    internal System.Collections.Generic.IReadOnlyList<PositionedText> ReadPositioned(Bitmap original,ScreenRect screen)
    {
        int limit=1920;
        if(windowsOcr!=null){
            try{limit=(int)global::Windows.Media.Ocr.OcrEngine.MaxImageDimension;}
            catch(Exception ex){RecoverOcr(ex);}
        }
        double scale=Math.Min(1.0,(double)limit/Math.Max(original.Width,original.Height));
        using var resized=scale<1?new Bitmap(original,Math.Max(1,(int)(original.Width*scale)),Math.Max(1,(int)(original.Height*scale))):null;
        var image=resized??original;
        var result=new System.Collections.Generic.List<PositionedText>();
        void Add(string value,double x,double y,double right,double bottom){
            int l=Math.Max(0,(int)Math.Floor(x*original.Width/image.Width)-2);
            int t=Math.Max(0,(int)Math.Floor(y*original.Height/image.Height)-2);
            int r=Math.Min(original.Width,(int)Math.Ceiling(right*original.Width/image.Width)+2);
            int b=Math.Min(original.Height,(int)Math.Ceiling(bottom*original.Height/image.Height)+2);
            if(r-l>=8&&b-t>=8)result.Add(new(new ScreenRect(screen.X+l,screen.Y+t,r-l,b-t),
                System.Text.RegularExpressions.Regex.Replace(value.Trim(),@"\s+"," ")));
        }
        var recognized=ReadWindows(image);
        if(recognized!=null){
            foreach(var line in recognized.Lines){
                if(line.Words.Count==0)continue;
                double left=image.Width,top=image.Height,right=0,bottom=0;
                foreach(var word in line.Words){var box=word.BoundingRect;left=Math.Min(left,box.X);top=Math.Min(top,box.Y);right=Math.Max(right,box.X+box.Width);bottom=Math.Max(bottom,box.Y+box.Height);}
                Add(line.Text,left,top,right,bottom);
            }
        }else{
            using var stream=new MemoryStream();image.Save(stream,System.Drawing.Imaging.ImageFormat.Png);
            using var pix=Pix.LoadFromMemory(stream.ToArray());
            using var page=engine!.Process(pix,PageSegMode.SparseText);
            using var iter=page.GetIterator();iter.Begin();
            int scanned=0;
            do{
                var value=iter.GetText(PageIteratorLevel.TextLine);
                if(!string.IsNullOrWhiteSpace(value)&&iter.TryGetBoundingBox(PageIteratorLevel.TextLine,out var box))
                    Add(value,box.X1,box.Y1,box.X1+box.Width,box.Y1+box.Height);
            }while(++scanned<200&&iter.Next(PageIteratorLevel.TextLine));
        }
        return TextPlacement.Select(result,screen);
    }
    public string? Read(Rectangle rect,bool automatic,Func<Rectangle,Bitmap>? cleanCapture=null)
    {
        if(rect.Width<4||rect.Height<4||rect.Width>7680||rect.Height>4320)return "";
        var key=(rect,automatic);
        var known=gpuMemo.TryGetValue(key,out var saved)?saved.Version:-1;
        bool unchanged=false;
        using var bitmap=cleanCapture!=null?cleanCapture(rect):gpu!=null?gpu.Read(rect,known,out unchanged):ReadGdi(rect);
        if(unchanged)return saved.Text;
        if(bitmap==null){gpuMemo.Remove(key);return null;}
        string Remember(string text){
            if(gpu!=null&&cleanCapture==null){
                if(gpuMemo.Count>=10&&!gpuMemo.ContainsKey(key))gpuMemo.Clear();
                gpuMemo[key]=(gpu.FrameVersion,text);
            }
            return text;
        }
        var scale=Math.Min(2.0,Math.Min(1920.0/rect.Width,1080.0/rect.Height));
        int width=Math.Max(1,(int)(rect.Width*scale)),height=Math.Max(1,(int)(rect.Height*scale));
        using var resized=width==bitmap.Width&&height==bitmap.Height?null:new Bitmap(bitmap,width,height);
        var scaled=resized??bitmap;
        var fingerprint=Fingerprint(scaled);
        if(memo.TryGet(key,fingerprint,out var previous))return Remember(previous);
        var read=ReadWindows(scaled);
        if(read!=null){
            var recognized=read.Text.Trim();
            memo.Put(key,fingerprint,recognized);return Remember(recognized);
        }
        var mode=automatic?PageSegMode.SparseText:PageSegMode.SingleBlock;
        var first=Recognize(scaled,mode);
        string text=first.Usable?first.Text:"";
        if(OcrQuality.NeedsSecondPass(first)){
            using var enhanced=EnhanceContrast(scaled);
            if(enhanced!=null)text=OcrQuality.Choose(first,Recognize(enhanced,mode));
        }
        memo.Put(key,fingerprint,text);
        return Remember(text);
    }
    private OcrReading Recognize(Bitmap image,PageSegMode mode)
    {
        using var stream=new MemoryStream();image.Save(stream,System.Drawing.Imaging.ImageFormat.Png);
        using var pix=Pix.LoadFromMemory(stream.ToArray());
        using var page=engine!.Process(pix,mode);
        return new OcrReading(page.GetText().Trim(),page.GetMeanConfidence());
    }
    private static Bitmap? EnhanceContrast(Bitmap image)
    {
        var result=new Bitmap(image.Width,image.Height,PixelFormat.Format32bppArgb);
        try{
            using(var graphics=Graphics.FromImage(result))graphics.DrawImageUnscaled(image,0,0);
            var bounds=new Rectangle(0,0,result.Width,result.Height);
            var bits=result.LockBits(bounds,ImageLockMode.ReadWrite,PixelFormat.Format32bppArgb);
            byte[]? row=null;bool useful=false;
            try{
                int bytes=checked(result.Width*4);
                row=System.Buffers.ArrayPool<byte>.Shared.Rent(bytes);
                var histogram=new int[256];
                for(int y=0;y<result.Height;y++){
                    System.Runtime.InteropServices.Marshal.Copy(IntPtr.Add(bits.Scan0,checked(y*bits.Stride)),row,0,bytes);
                    for(int x=0;x<bytes;x+=4)histogram[OcrQuality.Luma(row[x+2],row[x+1],row[x])]++;
                }
                var lut=OcrQuality.ContrastLut(histogram);
                if(lut!=null){
                    useful=true;
                    for(int y=0;y<result.Height;y++){
                        var ptr=IntPtr.Add(bits.Scan0,checked(y*bits.Stride));
                        System.Runtime.InteropServices.Marshal.Copy(ptr,row,0,bytes);
                        for(int x=0;x<bytes;x+=4){
                            byte v=lut[OcrQuality.Luma(row[x+2],row[x+1],row[x])];
                            row[x]=row[x+1]=row[x+2]=v;row[x+3]=255;
                        }
                        System.Runtime.InteropServices.Marshal.Copy(row,0,ptr,bytes);
                    }
                }
            }finally{result.UnlockBits(bits);if(row!=null)System.Buffers.ArrayPool<byte>.Shared.Return(row,clearArray:true);}
            if(useful)return result;
            result.Dispose();return null;
        }catch{result.Dispose();throw;}
    }
    public System.Collections.Generic.IReadOnlyList<TextLine>? DetectLines(Rectangle bounds)
    {
        // Only inspect the lower half of the explicitly selected source, never upload OCR data.
        var rect=new Rectangle(bounds.X,bounds.Y+bounds.Height/2,bounds.Width,bounds.Height-bounds.Height/2);
        using var bitmap=gpu != null ? gpu.Read(rect) : ReadGdi(rect);
        if(bitmap==null)return null;
        double scale=Math.Min(1.0,Math.Min(1920.0/rect.Width,1080.0/rect.Height));
        using var scaled=new Bitmap(bitmap,Math.Max(1,(int)(rect.Width*scale)),Math.Max(1,(int)(rect.Height*scale)));
        var recognized=ReadWindows(scaled);
        if(recognized!=null){
            var result=new System.Collections.Generic.List<TextLine>();
            foreach(var line in recognized.Lines){
                if(line.Words.Count==0||string.IsNullOrWhiteSpace(line.Text))continue;
                double left=scaled.Width,top=scaled.Height,right=0,bottom=0;
                foreach(var word in line.Words){
                    var box=word.BoundingRect;
                    left=Math.Min(left,box.X);top=Math.Min(top,box.Y);
                    right=Math.Max(right,box.X+box.Width);bottom=Math.Max(bottom,box.Y+box.Height);
                }
                var region=new GameLingo.Core.Region(left/scaled.Width,
                    (top/scaled.Height*rect.Height+rect.Y-bounds.Y)/bounds.Height,
                    (right-left)/scaled.Width,(bottom-top)/scaled.Height*rect.Height/bounds.Height);
                // Windows OCR exposes no confidence value. Neutral score for geometry heuristic only.
                if(region.Valid)result.Add(new TextLine(region,line.Text,70));
                if(result.Count>=100)break;
            }
            return result;
        }
        using var stream=new MemoryStream();scaled.Save(stream,System.Drawing.Imaging.ImageFormat.Png);
        using var pix=Pix.LoadFromMemory(stream.ToArray());
        using var page=engine!.Process(pix,PageSegMode.SparseText);
        using var iter=page.GetIterator();
        var lines=new System.Collections.Generic.List<TextLine>();
        iter.Begin();
        do {
            var text=iter.GetText(PageIteratorLevel.TextLine)?.Trim();
            if(string.IsNullOrEmpty(text)||!iter.TryGetBoundingBox(PageIteratorLevel.TextLine,out var box))continue;
            var region=new GameLingo.Core.Region((double)box.X1/scaled.Width,
                ((double)box.Y1/scaled.Height*rect.Height+rect.Y-bounds.Y)/bounds.Height,
                (double)box.Width/scaled.Width,(double)box.Height/scaled.Height*rect.Height/bounds.Height);
            lines.Add(new TextLine(region,text,iter.GetConfidence(PageIteratorLevel.TextLine)));
        }while(lines.Count<100&&iter.Next(PageIteratorLevel.TextLine));
        return lines;
    }
    internal static Bitmap ReadGdi(Rectangle rect)
    {
        var bitmap=new Bitmap(rect.Width,rect.Height,PixelFormat.Format24bppRgb);
        try{using var graphics=Graphics.FromImage(bitmap);graphics.CopyFromScreen(rect.Location,System.Drawing.Point.Empty,rect.Size,CopyPixelOperation.SourceCopy);return bitmap;}
        catch{bitmap.Dispose();throw;}
    }
    public void ResetFrame(){gpu?.ResetFrame();memo.Clear();gpuMemo.Clear();}
    public void Dispose(){gpu?.Dispose();engine?.Dispose();}
}

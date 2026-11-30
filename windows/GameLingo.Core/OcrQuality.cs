namespace GameLingo.Core;

/// <summary>Bounded second OCR pass for uncertain reads. Confidence alone is not proof
/// of correctness; a processed result must materially improve the score.</summary>
public readonly record struct OcrReading(string Text,float Confidence)
{
    public bool Usable => !string.IsNullOrWhiteSpace(Text) && float.IsFinite(Confidence) && Confidence>=.40f;
}
public static class OcrQuality
{
    public static bool NeedsSecondPass(OcrReading first)=>!first.Usable||first.Confidence<.70f;
    public static string Choose(OcrReading first,OcrReading second)
    {
        if(second.Usable && second.Confidence>=.55f &&
            second.Text.Count(char.IsLetterOrDigit)>=2 &&
            (!first.Usable||second.Confidence>=first.Confidence+.08f))
            return second.Text.Trim();
        return first.Usable?first.Text.Trim():"";
    }

    public static byte Luma(byte r,byte g,byte b)=>(byte)((77*r+150*g+29*b+128)>>8);

    // Trim a tiny fraction of extremes before stretching luminance. Flat crops
    // are not amplified into noise. This is not a binary mask or fuzzy frame cache.
    public static byte[]? ContrastLut(ReadOnlySpan<int> histogram)
    {
        if(histogram.Length!=256)throw new ArgumentException("Expected 256 bins.");
        long total=0;
        foreach(int count in histogram){if(count<0)throw new ArgumentException("Negative bin.");total+=count;}
        if(total==0)return null;
        long tail=total/200,acc=0;int low=0,high=255;
        while(low<255&&acc+histogram[low]<=tail){acc+=histogram[low];low++;}
        acc=0;
        while(high>0&&acc+histogram[high]<=tail){acc+=histogram[high];high--;}
        if(high-low<16)return null;
        var lut=new byte[256];
        for(int i=0;i<256;i++)lut[i]=(byte)Math.Clamp((i-low)*255/(high-low),0,255);
        return lut;
    }
}

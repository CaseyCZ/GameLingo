namespace GameLingo.Core;

// Bounded pacing and recovery; elapsed times are monotonic milliseconds.
public sealed class AutomaticRuntimePolicy(AutomaticOcrStability stability)
{
    private int idle,failures;
    public int IdleCount=>idle;
    public int FailureCount=>failures;
    public int DelayMs(long workMs,bool changed)
    {
        idle=changed?0:Math.Min(10,idle+1);
        int minimum=stability switch {AutomaticOcrStability.Fast=>180,AutomaticOcrStability.Stable=>330,_=>250};
        // Give the game CPU/GPU time when processing is expensive or image content is unchanged.
        int cost=(int)Math.Clamp(workMs,0,1800)/2;
        return Math.Clamp(Math.Max(minimum,cost)+Math.Min(350,idle*35),minimum,1000);
    }
    public int FailureDelayMs()
    {
        failures=Math.Min(4,failures+1);
        return 1000<<(failures-1);
    }
    public void Recovered()=>failures=0;
}
public sealed record AutomaticDiagnostics(string Phase,long Frames,long OcrReads,long CaptureFailures,long OverlayFailures,long TranslationFailures,
    int Visible,int DelayMs,long WorkMs,long ElapsedSeconds,long ProviderRetrySeconds=0,bool ProviderLimited=false)
{
    public static AutomaticDiagnostics Empty=>new("idle",0,0,0,0,0,0,0,0,0);
}

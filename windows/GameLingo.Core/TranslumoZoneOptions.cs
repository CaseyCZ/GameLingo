namespace GameLingo.Core;

// Pixel coordinates match the original Translumo selection window.
public sealed record ScreenRect(int X,int Y,int Width,int Height)
{
    public bool Valid=>X>=0&&Y>=0&&Width>=8&&Height>=8&&Width<=7680&&Height<=4320&&
        (long)X+Width<=16384&&(long)Y+Height<=16384;
    // Automatic WGC coordinates can be negative on a monitor left/above the primary display.
    public bool ValidPositioned=>X>=-32768&&Y>=-32768&&Width>=8&&Height>=8&&Width<=7680&&Height<=4320&&
        (long)X+Width<=32768&&(long)Y+Height<=32768;
    public bool Overlaps(ScreenRect other)=>X<(long)other.X+other.Width&&other.X<(long)X+Width&&
        Y<(long)other.Y+other.Height&&other.Y<(long)Y+Height;
}
public sealed record ScreenZone(ScreenRect Input,ScreenRect Output,bool ReplaceOriginal)
{
    public ScreenRect EffectiveOutput=>ReplaceOriginal?Input:Output;
}
public sealed record TranslumoZoneOptions(List<ScreenZone> Zones,bool History=false,bool Gpu=false,int Mode=0,bool OriginalHistory=true)
{
    public bool Valid=>Mode is >=0 and <=2&&Zones is {Count:<=10}&&Zones.All(z=>z is not null&&z.Input?.Valid==true&&z.Output?.Valid==true)&&
        Zones.Select((a,i)=>(a,i)).All(x=> (x.a.ReplaceOriginal||!x.a.Input.Overlaps(x.a.EffectiveOutput))&&
            Zones.Select((b,j)=>(b,j)).All(y=>x.i==y.j||
                (!x.a.EffectiveOutput.Overlaps(y.b.Input)&&!x.a.EffectiveOutput.Overlaps(y.b.EffectiveOutput))));
}

public sealed record PositionedText(ScreenRect Bounds,string Text,int BackgroundRgb=0);
public static class TextPlacement
{
    public static bool SamePosition(PositionedText a,PositionedText b)=>a.Text==b.Text&&Math.Abs(a.Bounds.X-b.Bounds.X)<=4&&Math.Abs(a.Bounds.Y-b.Bounds.Y)<=4&&Math.Abs(a.Bounds.Width-b.Bounds.Width)<=6&&Math.Abs(a.Bounds.Height-b.Bounds.Height)<=6;
    public static bool SameSource(PositionedText a,PositionedText b)
    {
        if(!string.Equals(a.Text,b.Text,StringComparison.Ordinal))return false;
        if(SamePosition(a,b))return true;
        var x=a.Bounds;var y=b.Bounds;
        long w=Math.Max(0,Math.Min((long)x.X+x.Width,(long)y.X+y.Width)-Math.Max(x.X,y.X));
        long h=Math.Max(0,Math.Min((long)x.Y+x.Height,(long)y.Y+y.Height)-Math.Max(x.Y,y.Y));
        long area=w*h;
        long union=(long)x.Width*x.Height+(long)y.Width*y.Height-area;
        return union>0 && area*100>=union*55;
    }
    public static IReadOnlyList<PositionedText> Select(IEnumerable<PositionedText> lines,ScreenRect screen)
    {
        var result=new List<PositionedText>();
        foreach(var line in lines.Where(l=>l.Bounds.ValidPositioned&&l.Text is {Length:>=2 and <=500}&&l.Text.Any(char.IsLetter)
            &&l.Bounds.X>=screen.X&&l.Bounds.Y>=screen.Y&&(long)l.Bounds.X+l.Bounds.Width<=(long)screen.X+screen.Width
            &&(long)l.Bounds.Y+l.Bounds.Height<=(long)screen.Y+screen.Height)
            .OrderBy(l=>l.Bounds.Y).ThenBy(l=>l.Bounds.X)){
            if(result.Any(x=>x.Bounds.Overlaps(line.Bounds)))continue;
            result.Add(line);
            if(result.Count==40)break;
        }
        return result;
    }
}

// Observe only successful OCR reads; no wall-clock expiry for visible source text.
// One absent or jittered reading must not destroy an already visible overlay.
public sealed class AutomaticPlacementTracker
{
    private sealed record Track(PositionedText Source,int Hits,int Misses,long MissingAt);
    private List<Track> tracks=new();
    public IReadOnlyList<PositionedText> Observe(IReadOnlyList<PositionedText> detected,long nowMs)
    {
        var previous=tracks.ToList();
        var next=new List<Track>();
        foreach(var line in detected.Take(40)){
            if(next.Any(x=>TextPlacement.SameSource(x.Source,line)))continue;
            int i=previous.FindIndex(x=>TextPlacement.SameSource(x.Source,line));
            if(i<0)next.Add(new(line,1,0,0));
            else{
                var old=previous[i];previous.RemoveAt(i);
                // Anchor the accepted geometry, palette and identity through OCR jitter.
                next.Add(old with {Hits=Math.Min(2,old.Hits+1),Misses=0,MissingAt=0});
            }
        }
        var observed=next.ToArray();
        foreach(var old in previous){
            if(old.Hits<2)continue;
            if(observed.Any(x=>x.Hits>=2 && x.Source.Bounds.Overlaps(old.Source.Bounds)))continue;
            int misses=old.Misses+1;
            long since=old.Misses==0?nowMs:old.MissingAt;
            if(misses>=3 && nowMs-since>=800)continue;
            next.Add(old with {Misses=misses,MissingAt=since});
        }
        tracks=next.Take(80).ToList();
        return tracks.Where(x=>x.Hits>=2).Select(x=>x.Source).ToArray();
    }
}

// Distinguish a static source from an unavailable source. Reconnect periodically
// if no new frame arrives; retain only a short grace while reconnecting.
public sealed class CaptureFrameHealth
{
    private long? lastFrame;
    private long started;
    public void Start(long now){started=now;lastFrame=null;}
    public void Frame(long now)=>lastFrame=now;
    public void Reopen(long now)=>started=now;
    public bool NeedsReconnect(long now)=>now-Math.Max(lastFrame??started,started)>=5000;
    public bool CanRetain(long now)=>lastFrame.HasValue&&now-lastFrame.Value<7000;
}

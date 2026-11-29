namespace GameLingo.Core;

// Pixel coordinates match the original Translumo selection window.
public sealed record ScreenRect(int X,int Y,int Width,int Height)
{
    public bool Valid=>X>=0&&Y>=0&&Width>=8&&Height>=8&&Width<=7680&&Height<=4320&&
        (long)X+Width<=16384&&(long)Y+Height<=16384;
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
    public static IReadOnlyList<PositionedText> Select(IEnumerable<PositionedText> lines,ScreenRect screen)
    {
        var result=new List<PositionedText>();
        foreach(var line in lines.Where(l=>l.Bounds.Valid&&l.Text is {Length:>=2 and <=500}&&l.Text.Any(char.IsLetter)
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

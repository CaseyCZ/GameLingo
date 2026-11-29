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
public sealed record TranslumoZoneOptions(List<ScreenZone> Zones,bool History=false,bool Gpu=false)
{
    public bool Valid=>Zones is {Count:<=10}&&Zones.All(z=>z is not null&&z.Input?.Valid==true&&z.Output?.Valid==true)&&
        Zones.Select((a,i)=>(a,i)).All(x=> (x.a.ReplaceOriginal||!x.a.Input.Overlaps(x.a.EffectiveOutput))&&
            Zones.Select((b,j)=>(b,j)).All(y=>x.i==y.j||
                (!x.a.EffectiveOutput.Overlaps(y.b.Input)&&!x.a.EffectiveOutput.Overlaps(y.b.EffectiveOutput))));
}

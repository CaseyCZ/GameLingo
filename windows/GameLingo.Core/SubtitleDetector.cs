namespace GameLingo.Core;

public record TextLine(Region Bounds,string Text,float Confidence);
public static class SubtitleDetector
{
    private static double Center(Region r)=>r.X+r.W/2;
    private static double Bottom(Region r)=>r.Y+r.H;
    private static Region Union(Region a,Region b)
    {
        double x=Math.Min(a.X,b.X),y=Math.Min(a.Y,b.Y);
        return new(x,y,Math.Max(a.X+a.W,b.X+b.W)-x,Math.Max(Bottom(a),Bottom(b))-y);
    }
    public static bool Overlap(Region a,Region b)=>a.X<b.X+b.W&&b.X<a.X+a.W&&a.Y<b.Y+b.H&&b.Y<a.Y+a.H;
    private static bool Eligible(TextLine l)=>l.Bounds.Valid && l.Confidence>=55 && l.Bounds.Y>=.48
        && Bottom(l.Bounds)<=.97 && l.Bounds.W>=.035 && l.Bounds.W<=.91 && l.Bounds.H>=.008 && l.Bounds.H<=.11
        && Math.Abs(Center(l.Bounds)-.5)<=.24 && l.Text.Length<=250 && l.Text.Count(char.IsLetter)>=3;
    private record Group(Region Box,string Text,double Score);
    private static List<Group> Groups(IEnumerable<TextLine> frame)
    {
        var groups=new List<Group>();
        foreach(var l in frame.Where(Eligible).OrderBy(l=>l.Bounds.Y)){
            var box=l.Bounds;var center=Center(box);
            var score=l.Confidence/100.0+1-Math.Abs(center-.5)*2+Math.Min(.8,box.W);
            // Merge adjacent centered lines, not side-by-side HUD entries.
            int match=groups.FindIndex(g=>box.Y>=Bottom(g.Box)-.005 && box.Y-Bottom(g.Box)<=.035
                && Math.Abs(Center(g.Box)-center)<=.13 && Bottom(box)-g.Box.Y<=.20);
            if(match>=0){
                var g=groups[match];groups[match]=new(Union(g.Box,box),g.Text+" "+l.Text,Math.Max(score,g.Score)+.15);
            }else groups.Add(new(box,l.Text.Trim(),score));
        }
        return groups;
    }
    // Require evidence across distinct capture attempts. Text changes are a bonus, not a requirement.
    public static Region? Suggest(IReadOnlyList<IReadOnlyList<TextLine>> frames)
    {
        if(frames.Count<2)return null;
        var candidates=frames.Select(Groups).ToArray();
        Region? best=null;double bestScore=double.MinValue;
        for(int i=0;i<candidates.Length;i++)
        foreach(var seed in candidates[i]){
            Region merged=seed.Box;var count=1;double score=seed.Score;var texts=new HashSet<string>{seed.Text};
            for(int j=0;j<candidates.Length;j++){
                if(i==j)continue;
                var match=candidates[j].Where(g=>Math.Abs(Bottom(g.Box)-Bottom(seed.Box))<=.065 &&
                    Math.Abs(Center(g.Box)-Center(seed.Box))<=.16).OrderByDescending(g=>g.Score).FirstOrDefault();
                if(match==null)continue;
                count++;score+=match.Score;merged=Union(merged,match.Box);texts.Add(match.Text);
            }
            if(count<2||merged.H>.24)continue;
            score=score/count+count*.4+(texts.Count>1?.35:0);
            if(score<=bestScore)continue;
            var left=Math.Max(0,merged.X-.035);var top=Math.Max(0,merged.Y-.018);
            var right=Math.Min(1,merged.X+merged.W+.035);var bottom=Math.Min(1,Bottom(merged)+.018);
            best=new(left,top,right-left,bottom-top);bestScore=score;
        }
        return best;
    }
}

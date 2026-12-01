namespace GameLingo.Core;

public sealed record BackgroundPatch(int Width,int Height,byte[] Bgra,int BackgroundRgb,int InkRgb);

// Bounded CPU reconstruction, independent of capture, OCR and WPF.
// Interpolate the colors at the edges of an expanded text rectangle.
// No external model; texture behind the text cannot be recovered exactly.
public static class BackgroundReconstruction
{
    public static ScreenRect Expand(ScreenRect text,ScreenRect screen,IEnumerable<ScreenRect> others)
    {
        int left=Math.Max(screen.X,text.X-5),top=Math.Max(screen.Y,text.Y-5);
        int right=Math.Min(screen.X+screen.Width,text.X+text.Width+5);
        int bottom=Math.Min(screen.Y+screen.Height,text.Y+text.Height+5);
        var expanded=new ScreenRect(left,top,right-left,bottom-top);
        return others.Any(o=>expanded.Overlaps(o))?text:expanded;
    }
    private static int Channel(int c,int shift)=>(c>>shift)&255;
    private static int Rgb(int r,int g,int b)=>(r<<16)|(g<<8)|b;
    private static int Median(IEnumerable<int> colors)
    {
        var c=colors.ToArray();
        int Mid(int shift)=>c.Select(x=>Channel(x,shift)).OrderBy(x=>x).ElementAt(c.Length/2);
        return Rgb(Mid(16),Mid(8),Mid(0));
    }
    private static int Blend(int a,int b,double t)
    {
        int C(int shift)=>(int)Math.Round(Channel(a,shift)*(1-t)+Channel(b,shift)*t);
        return Rgb(C(16),C(8),C(0));
    }
    private static double Luma(int c)=>.299*Channel(c,16)+.587*Channel(c,8)+.114*Channel(c,0);
    private static int Distance(int a,int b)=>Math.Abs(Channel(a,16)-Channel(b,16))+Math.Abs(Channel(a,8)-Channel(b,8))+Math.Abs(Channel(a,0)-Channel(b,0));

    public static BackgroundPatch Build(ScreenRect area,ScreenRect text,ScreenRect screen,Func<int,int,int> read,bool natural)
    {
        bool Inside(ScreenRect a,ScreenRect b)=>a.Width>0&&a.Height>0&&a.X>=b.X&&a.Y>=b.Y&&
            (long)a.X+a.Width<=(long)b.X+b.Width&&(long)a.Y+a.Height<=(long)b.Y+b.Height;
        if(!screen.ValidPositioned||!Inside(area,screen)||!Inside(text,area))
            throw new ArgumentException("Invalid reconstruction region.");
        int w=Math.Min(256,area.Width),h=Math.Min(64,area.Height);
        int X(int i)=>area.X+Math.Min(area.Width-1,(int)((i+.5)*area.Width/w));
        int Y(int i)=>area.Y+Math.Min(area.Height-1,(int)((i+.5)*area.Height/h));
        int Read(int x,int y)=>read(Math.Clamp(x,screen.X,screen.X+screen.Width-1),Math.Clamp(y,screen.Y,screen.Y+screen.Height-1))&0xFFFFFF;
        bool hasTop=area.Y>screen.Y,hasBottom=area.Y+area.Height<screen.Y+screen.Height;
        bool hasLeft=area.X>screen.X,hasRight=area.X+area.Width<screen.X+screen.Width;
        int[] top=new int[w],bottom=new int[w],left=new int[h],right=new int[h];
        var edges=new List<int>();
        int Edge(int x,int y,int dx,int dy)=>Median(new[]{Read(x,y),Read(x+dx,y+dy),Read(x+2*dx,y+2*dy)});
        for(int i=0;i<w;i++){
            if(hasTop){top[i]=Edge(X(i),area.Y-1,0,-1);edges.Add(top[i]);}
            if(hasBottom){bottom[i]=Edge(X(i),area.Y+area.Height,0,1);edges.Add(bottom[i]);}
        }
        for(int i=0;i<h;i++){
            if(hasLeft){left[i]=Edge(area.X-1,Y(i),-1,0);edges.Add(left[i]);}
            if(hasRight){right[i]=Edge(area.X+area.Width,Y(i),1,0);edges.Add(right[i]);}
        }
        // Entire-screen region is unusual; use an opaque local fallback instead of failing.
        int background=edges.Count>0?Median(edges):Read(area.X,area.Y);
        int ink=Luma(background)>140?0:0xFFFFFF;
        // Estimate the original ink from contrasting pixels sampled inside the OCR region.
        // Use a coarse histogram rather than trusting one pixel or a single bright highlight.
        var tones=new Dictionary<int,(int Count,long R,long G,long B)>();
        for(int y=text.Y;y<text.Y+text.Height;y+=Math.Max(1,text.Height/12))
            for(int x=text.X;x<text.X+text.Width;x+=Math.Max(1,text.Width/48)){
                int c=Read(x,y);
                if(Distance(c,background)<150||Math.Abs(Luma(c)-Luma(background))<65)continue;
                int key=c&0xE0E0E0;
                var v=tones.GetValueOrDefault(key);
                tones[key]=(v.Count+1,v.R+Channel(c,16),v.G+Channel(c,8),v.B+Channel(c,0));
            }
        if(tones.Count>0){
            var best=tones.Values.OrderByDescending(v=>v.Count).First();
            if(best.Count>=3)ink=Rgb((int)(best.R/best.Count),(int)(best.G/best.Count),(int)(best.B/best.Count));
        }
        if(!natural)return new(0,0,[],background,ink);
        var pixels=new byte[w*h*4];
        for(int j=0;j<h;j++)for(int i=0;i<w;i++){
            double u=(i+.5)/w,v=(j+.5)/h;
            // Weight opposing edges by distance. When one is unavailable, use its opposite.
            int vertical=hasTop&&hasBottom?Blend(top[i],bottom[i],v):hasTop?top[i]:hasBottom?bottom[i]:background;
            int horizontal=hasLeft&&hasRight?Blend(left[j],right[j],u):hasLeft?left[j]:hasRight?right[j]:background;
            double dw=hasLeft||hasRight?Math.Min(hasLeft?u:1,hasRight?1-u:1)*area.Width:double.PositiveInfinity;
            double dh=hasTop||hasBottom?Math.Min(hasTop?v:1,hasBottom?1-v:1)*area.Height:double.PositiveInfinity;
            int c=!double.IsFinite(dw)?vertical:!double.IsFinite(dh)?horizontal:Blend(vertical,horizontal,dh/(dw+dh));
            int x=X(i),y=Y(j);
            // Feather only in the added margin, never inside original text bounds.
            double alpha=1;
            if(x<text.X)alpha=Math.Min(alpha,(double)(x-area.X+1)/Math.Max(1,text.X-area.X));
            if(x>=text.X+text.Width)alpha=Math.Min(alpha,(double)(area.X+area.Width-x)/Math.Max(1,area.X+area.Width-text.X-text.Width));
            if(y<text.Y)alpha=Math.Min(alpha,(double)(y-area.Y+1)/Math.Max(1,text.Y-area.Y));
            if(y>=text.Y+text.Height)alpha=Math.Min(alpha,(double)(area.Y+area.Height-y)/Math.Max(1,area.Y+area.Height-text.Y-text.Height));
            int k=(j*w+i)*4;
            pixels[k]=(byte)c;pixels[k+1]=(byte)(c>>8);pixels[k+2]=(byte)(c>>16);pixels[k+3]=(byte)Math.Round(alpha*255);
        }
        return new(w,h,pixels,background,ink);
    }
}

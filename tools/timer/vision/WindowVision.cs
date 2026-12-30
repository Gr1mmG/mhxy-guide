using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;
using System.Collections.Generic;

public static class MhxyTimerVision {
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    delegate bool EnumProc(IntPtr hwnd, IntPtr data);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc proc,IntPtr data);
    [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr hwnd,EnumProc proc,IntPtr data);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] static extern bool IsWindow(IntPtr hwnd);
    [DllImport("user32.dll")] static extern bool IsChild(IntPtr parent,IntPtr child);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr hwnd,StringBuilder cls,int count);
    [DllImport("user32.dll",SetLastError=true)] static extern IntPtr SendMessageTimeout(IntPtr hwnd,uint message,IntPtr w,IntPtr l,uint flags,uint timeout,out IntPtr result);
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder b, int n);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr h, IntPtr dc, uint flags);
    [DllImport("user32.dll")] static extern int GetSystemMetrics(int index);
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
    public static void Init() { SetProcessDPIAware(); }
    public static string Title(IntPtr h) { var b=new StringBuilder(512); GetWindowText(h,b,b.Capacity); return b.ToString(); }
    public sealed class GameWindow {
        public IntPtr Handle, TabHandle; public string Title; public int Tab=-1, TabCount=0; public int Area,Width,Height; public bool Minimized;
    }
    public static int[] ReadTabs(IntPtr h){IntPtr tab;return ReadTabs(h,out tab);}
    static int[] ReadTabs(IntPtr h,out IntPtr tabHandle){
        int index=-1,count=0,visibleGame=-1,gameCount=0;IntPtr tab=IntPtr.Zero;
        EnumChildWindows(h,delegate(IntPtr child,IntPtr data){
            var b=new StringBuilder(128);GetClassName(child,b,b.Capacity);string cls=b.ToString();
            if(cls=="SysTabControl32"){
                IntPtr n,result;
                if(SendMessageTimeout(child,0x1304,IntPtr.Zero,IntPtr.Zero,2,80,out n)!=IntPtr.Zero&&n.ToInt64()>count&&n.ToInt64()<100){
                    count=n.ToInt32();tab=child;if(SendMessageTimeout(child,0x130B,IntPtr.Zero,IntPtr.Zero,2,80,out result)!=IntPtr.Zero)index=result.ToInt32();
                }
            }else if(cls=="WSGAME"){if(IsWindowVisible(child)&&visibleGame<0)visibleGame=gameCount;gameCount++;}return true;
        },IntPtr.Zero);
        if(count==0&&gameCount>0){count=gameCount;index=visibleGame;}tabHandle=tab;return new int[]{index,count};
    }
    public static GameWindow Describe(IntPtr h){if(h==IntPtr.Zero||!IsWindow(h)||!IsWindowVisible(h))return null;string title=Title(h);if(title.IndexOf("梦幻西游",StringComparison.OrdinalIgnoreCase)<0||title.IndexOf("聊天窗口",StringComparison.OrdinalIgnoreCase)>=0)return null;
        RECT r;GetWindowRect(h,out r);IntPtr tab;var t=ReadTabs(h,out tab);return new GameWindow{Handle=h,TabHandle=tab,Title=title,Tab=t[0],TabCount=t[1],Width=Math.Max(0,r.Right-r.Left),Height=Math.Max(0,r.Bottom-r.Top),Area=Math.Max(0,r.Right-r.Left)*Math.Max(0,r.Bottom-r.Top),Minimized=IsIconic(h)};
    }
    public static GameWindow[] FindGames(){var result=new List<GameWindow>();EnumWindows(delegate(IntPtr h,IntPtr data){var w=Describe(h);if(w!=null)result.Add(w);return true;},IntPtr.Zero);return result.ToArray();}
    public static bool InFront(IntPtr h){var foreground=GetForegroundWindow();return foreground==h||IsChild(h,foreground);}
    public static bool SameSnapshot(GameWindow a,GameWindow b){return a!=null&&b!=null&&a.Handle==b.Handle&&a.Title==b.Title&&a.Tab==b.Tab&&a.TabCount==b.TabCount&&a.Width==b.Width&&a.Height==b.Height&&!b.Minimized;}
    public static Bitmap Capture(IntPtr h) {
        RECT r; if(h==IntPtr.Zero || IsIconic(h) || !GetWindowRect(h,out r)) return null;
        int w=r.Right-r.Left, height=r.Bottom-r.Top; if(w<200 || height<150 || w>4096 || height>4096) return null;
        // Use opaque RGB; PrintWindow does not supply an alpha channel reliably.
        var bmp=new Bitmap(w,height,PixelFormat.Format24bppRgb); bool ok;
        using(var g=Graphics.FromImage(bmp)) { var dc=g.GetHdc(); try {ok=PrintWindow(h,dc,3);if(!ok)ok=PrintWindow(h,dc,2);} finally {g.ReleaseHdc(dc);} }
        if(!ok){bmp.Dispose();return null;} return bmp;
    }
    public static Bitmap CaptureForeground(IntPtr h) {
        RECT r;if(!InFront(h)||IsIconic(h)||!GetWindowRect(h,out r))return null;
        int w=r.Right-r.Left,ht=r.Bottom-r.Top;
        int x=GetSystemMetrics(76),y=GetSystemMetrics(77),right=x+GetSystemMetrics(78),bottom=y+GetSystemMetrics(79);
        if(w<200||ht<150||w>4096||ht>4096||r.Left<x||r.Top<y||r.Right>right||r.Bottom>bottom)return null;
        var b=new Bitmap(w,ht,PixelFormat.Format24bppRgb);
        try{using(var g=Graphics.FromImage(b))g.CopyFromScreen(r.Left,r.Top,0,0,b.Size,CopyPixelOperation.SourceCopy);if(InFront(h))return b;}catch{}
        b.Dispose();return null;
    }
    // The reference game content is 640x480 inside a 652x543 frame. Only
    // the content scales with game resolution; the title bar/borders do not.
    public static Rectangle MapRegion(int width,int height){
        double sx=Math.Max(1,width-12)/640.0,sy=Math.Max(1,height-63)/480.0;
        int x0=(int)Math.Round(6+(20-6)*sx),x1=(int)Math.Round(6+(460-6)*sx);
        int y0=(int)Math.Round(57+(265-57)*sy),y1=(int)Math.Round(57+(360-57)*sy);
        return Rectangle.Intersect(new Rectangle(0,0,width,height),Rectangle.FromLTRB(x0,y0,x1,y1));
    }
    public static Rectangle WideRegion(int width,int height){
        return Rectangle.FromLTRB((int)(width*.035),(int)(height*.36),(int)(width*.95),(int)(height*.82));
    }
    static Bitmap Resize(Bitmap b,Rectangle src,int w,int h){var o=new Bitmap(w,h,PixelFormat.Format24bppRgb);using(var g=Graphics.FromImage(o)){g.CompositingMode=CompositingMode.SourceCopy;g.InterpolationMode=InterpolationMode.HighQualityBilinear;g.DrawImage(b,new Rectangle(0,0,w,h),src,GraphicsUnit.Pixel);}return o;}
    static byte[] Pixels(Bitmap b){int w=b.Width,h=b.Height;var a=new byte[w*h*3];var d=b.LockBits(new Rectangle(0,0,w,h),ImageLockMode.ReadOnly,PixelFormat.Format24bppRgb);try{for(int y=0;y<h;y++)Marshal.Copy(IntPtr.Add(d.Scan0,y*d.Stride),a,y*w*3,w*3);}finally{b.UnlockBits(d);}return a;}
    sealed class PreparedTemplate {
        public int Width,Height;public float[] Centered;public double Energy;
        public PreparedTemplate(Bitmap template,int w,int h){Width=w;Height=h;byte[] p;using(var small=Resize(template,new Rectangle(0,0,template.Width,template.Height),w,h))p=Pixels(small);int n=w*h;double[] means=new double[3];for(int i=0;i<p.Length;i++)means[i%3]+=p[i];for(int i=0;i<3;i++)means[i]/=n;Centered=new float[p.Length];for(int i=0;i<p.Length;i++){float f=(float)(p[i]-means[i%3]);Centered[i]=f;Energy+=f*f;}}
    }
    static double Sum(double[] table,int stride,int x,int y,int w,int h){int p=y*stride+x,q=(y+h)*stride+x;return table[q+w]-table[q]-table[p+w]+table[p];}
    // Colour zero-mean normalized correlation; integral images avoid
    // recalculating the sample mean/variance for each candidate position.
    sealed class Peak { public double Score;public int X,Y; }
    static Peak NCC(byte[] p,int rw,int rh,PreparedTemplate t,int fromX=0,int fromY=0,int toX=Int32.MaxValue,int toY=Int32.MaxValue){
        var peak=new Peak();int tw=t.Width,th=t.Height;if(tw>rw||th>rh||t.Energy<1)return peak;int stride=rw+1,n=tw*th,len=stride*(rh+1);var b=new double[len];var g=new double[len];var r=new double[len];var q=new double[len];
        for(int y=0;y<rh;y++){double bs=0,gs=0,rs=0,qs=0;int pix=y*rw*3;for(int x=0;x<rw;x++){int i=(y+1)*stride+x+1;double bv=p[pix++],gv=p[pix++],rv=p[pix++];bs+=bv;gs+=gv;rs+=rv;qs+=bv*bv+gv*gv+rv*rv;b[i]=b[i-stride]+bs;g[i]=g[i-stride]+gs;r[i]=r[i-stride]+rs;q[i]=q[i-stride]+qs;}}
        for(int y=Math.Max(0,fromY);y<=Math.Min(rh-th,toY);y++)for(int x=Math.Max(0,fromX);x<=Math.Min(rw-tw,toX);x++){double sb=Sum(b,stride,x,y,tw,th),sg=Sum(g,stride,x,y,tw,th),sr=Sum(r,stride,x,y,tw,th);double energy=Sum(q,stride,x,y,tw,th)-(sb*sb+sg*sg+sr*sr)/n;if(energy<1)continue;double dot=0;int k=0;for(int dy=0;dy<th;dy++){int start=((y+dy)*rw+x)*3,end=start+tw*3;for(int i=start;i<end;i+=3){dot+=p[i]*t.Centered[k]+p[i+1]*t.Centered[k+1]+p[i+2]*t.Centered[k+2];k+=3;}}double score=dot/Math.Sqrt(energy*t.Energy);if(score>peak.Score){peak.Score=Math.Min(1,score);peak.X=x;peak.Y=y;}}return peak;
    }
    public sealed class MatchResult { public double Score,RoughScore; public string Mode;public bool Empty,Reused;public Rectangle Region; }
    public sealed class Matcher {
        readonly IDictionary<string,Bitmap> templates;
        readonly Dictionary<string,PreparedTemplate> prepared=new Dictionary<string,PreparedTemplate>();
        byte[] previous;string previousKey;MatchResult previousResult;
        public Matcher(IDictionary<string,Bitmap> input){templates=input;}
        public void Reset(){previous=null;previousKey=null;previousResult=null;}
        // The three source images contain different amounts of scenery to the
        // left of the text. The font itself stays close to the same pixel size.
        static Rectangle TextBounds(string key,Bitmap b){
            int x=key=="812x663"?70:key=="1036x831"?158:5;
            return new Rectangle(x,1,b.Width-x-1,Math.Min(20,b.Height-1));
        }
        PreparedTemplate Prepare(string key,int w,int h){
            string cache=key+":"+w+":"+h;PreparedTemplate t;
            if(!prepared.TryGetValue(cache,out t)){
                using(var b=templates[key].Clone(TextBounds(key,templates[key]),PixelFormat.Format24bppRgb))t=new PreparedTemplate(b,w,h);
                if(prepared.Count>90)prepared.Clear();prepared[cache]=t;
            }return t;
        }
        string Choose(int w,int h){
            string best=null;double distance=Double.MaxValue;
            foreach(string key in templates.Keys){string[] d=key.Split('x');double dx=Math.Log(w/(double)Int32.Parse(d[0])),dy=Math.Log(h/(double)Int32.Parse(d[1]));double n=dx*dx+dy*dy;if(n<distance){distance=n;best=key;}}
            return best;
        }
        public MatchResult Analyze(Bitmap frame){
            string size=frame.Width+"x"+frame.Height,key=Choose(frame.Width,frame.Height);
            Rectangle normal=MapRegion(frame.Width,frame.Height),wide=WideRegion(frame.Width,frame.Height);
            var bounds=TextBounds(key,templates[key]);var result=new MatchResult{Mode="Text-only "+key,Region=normal};
            if(normal.Width<8||normal.Height<8){result.Empty=true;return result;}
            // Cache only when the actual search area is unchanged; include the
            // wider area so a newly appearing dialogue cannot reuse a miss.
            byte[] pixels;using(var thumb=Resize(frame,wide,Math.Max(1,wide.Width/2),Math.Max(1,wide.Height/2)))pixels=Pixels(thumb);
            if(previous!=null&&previousKey==size&&previous.Length==pixels.Length){long diff=0;for(int i=0;i<pixels.Length;i++)diff+=Math.Abs(pixels[i]-previous[i]);if(diff/(double)pixels.Length<=.15){return new MatchResult{Score=previousResult.Score,RoughScore=previousResult.RoughScore,Mode=previousResult.Mode,Empty=previousResult.Empty,Region=previousResult.Region,Reused=true};}}
            int lo=255,hi=0;foreach(byte v in pixels){if(v<lo)lo=v;if(v>hi)hi=v;}
            result.Empty=hi-lo<4;
            if(!result.Empty){
                string[] reference=key.Split('x');
                double ratio=(frame.Width-12)/(double)(Int32.Parse(reference[0])-12);
                // Native pixel-size text first; the final candidate supports
                // scaling at nonstandard game resolutions and DPI settings.
                var scales=new List<double>{1,.95,1.05,.9,1.1,.85,1.15,.8,1.2};
                if(ratio>=.55&&ratio<=2&&!scales.Exists(s=>Math.Abs(s-ratio)<.025))scales.Add(ratio);
                Search(frame,normal,key,bounds,scales,result);
                // Some clients scale the entire 640x480 content, including text.
                // Keep that path as a separate fallback, not a forced normalization.
                if(result.Score<.72&&key!="652x543"&&templates.ContainsKey("652x543")){
                    double baseRatio=(frame.Width-12)/640.0;
                    Search(frame,normal,"652x543",TextBounds("652x543",templates["652x543"]),new List<double>{baseRatio,1},result);
                    if(result.Score>=.72)result.Mode="Text-only 652x543 / scaled";
                }
                if(result.Score<.72){
                    // PrintWindow sometimes places client content above the
                    // expected title-bar offset. Search a broader band too.
                    Search(frame,wide,key,bounds,new List<double>{1,.9,1.1,.8,1.2,ratio},result);
                    if(result.Score>=.72)result.Mode+=" / wide";
                }
            }
            previous=pixels;previousKey=size;previousResult=result;return result;
        }
        void Search(Bitmap frame,Rectangle region,string key,Rectangle bounds,List<double> scales,MatchResult result){
            // Downsample for position proposals, verify each proposal at
            // full pixel resolution. A low coarse score never starts a timer.
            double down=Math.Min(.5,250.0/region.Width);int cw=Math.Max(1,(int)Math.Round(region.Width*down)),ch=Math.Max(1,(int)Math.Round(region.Height*down));
            byte[] coarse,fine;using(var c=Resize(frame,region,cw,ch))coarse=Pixels(c);using(var c=frame.Clone(region,PixelFormat.Format24bppRgb))fine=Pixels(c);
            foreach(double scale in scales){
                if(scale<.5||scale>2)continue;
                int tw=(int)Math.Round(bounds.Width*scale),th=(int)Math.Round(bounds.Height*scale);
                int sw=Math.Max(2,(int)Math.Round(tw*cw/(double)region.Width)),sh=Math.Max(2,(int)Math.Round(th*ch/(double)region.Height));
                if(tw>region.Width||th>region.Height||sw>cw||sh>ch)continue;
                var rough=NCC(coarse,cw,ch,Prepare(key,sw,sh));
                result.RoughScore=Math.Max(result.RoughScore,rough.Score);
                if(rough.Score<.25)continue;
                int x=(int)Math.Round(rough.X*region.Width/(double)cw),y=(int)Math.Round(rough.Y*region.Height/(double)ch);
                int radius=Math.Max(4,(int)Math.Ceiling(2/down));
                var p=NCC(fine,region.Width,region.Height,Prepare(key,tw,th),x-radius,y-radius,x+radius,y+radius);
                if(p.Score>result.Score){result.Score=p.Score;result.Region=region;}
                if(result.Score>=.72)return;
            }
        }
    }
    public static double Match(Bitmap frame,Bitmap template){var set=new Dictionary<string,Bitmap>();set.Add("652x543",template);return new Matcher(set).Analyze(frame).Score;}
}

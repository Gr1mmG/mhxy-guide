using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;
using System.Collections.Generic;

namespace MhxyTools.Monitoring {
internal sealed class WindowCapture : IGameWindowSource {
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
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
    static string Title(IntPtr h) { var b=new StringBuilder(512); GetWindowText(h,b,b.Capacity); return b.ToString(); }
    public sealed class GameWindow {
        public IntPtr Handle, TabHandle; public string Title; public int Tab=-1, TabCount=0; public int Area,Width,Height; public bool Minimized;
    }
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
    public GameWindow Describe(IntPtr h){if(h==IntPtr.Zero||!IsWindow(h)||!IsWindowVisible(h))return null;string title=Title(h);if(title.IndexOf("梦幻西游",StringComparison.OrdinalIgnoreCase)<0||title.IndexOf("聊天窗口",StringComparison.OrdinalIgnoreCase)>=0)return null;
        RECT r;GetWindowRect(h,out r);IntPtr tab;var t=ReadTabs(h,out tab);return new GameWindow{Handle=h,TabHandle=tab,Title=title,Tab=t[0],TabCount=t[1],Width=Math.Max(0,r.Right-r.Left),Height=Math.Max(0,r.Bottom-r.Top),Area=Math.Max(0,r.Right-r.Left)*Math.Max(0,r.Bottom-r.Top),Minimized=IsIconic(h)};
    }
    public GameWindow[] FindGames(){var result=new List<GameWindow>();EnumWindows(delegate(IntPtr h,IntPtr data){var w=Describe(h);if(w!=null)result.Add(w);return true;},IntPtr.Zero);return result.ToArray();}
    public bool InFront(IntPtr h){var foreground=GetForegroundWindow();return foreground==h||IsChild(h,foreground);}
    public static bool SameSnapshot(GameWindow a, GameWindow b) {
        return a != null && b != null && a.Handle == b.Handle && a.Title == b.Title
            && a.TabHandle == b.TabHandle && a.Tab == b.Tab && a.TabCount == b.TabCount
            && a.Width == b.Width && a.Height == b.Height && !b.Minimized;
    }
    public Bitmap Capture(IntPtr h) {
        RECT r; if(h==IntPtr.Zero || IsIconic(h) || !GetWindowRect(h,out r)) return null;
        int w=r.Right-r.Left, height=r.Bottom-r.Top; if(w<200 || height<150 || w>4096 || height>4096) return null;
        // Use opaque RGB; PrintWindow does not supply an alpha channel reliably.
        var bmp=new Bitmap(w,height,PixelFormat.Format24bppRgb); bool ok;
        using(var g=Graphics.FromImage(bmp)) { var dc=g.GetHdc(); try {ok=PrintWindow(h,dc,3);if(!ok)ok=PrintWindow(h,dc,2);} finally {g.ReleaseHdc(dc);} }
        if(!ok){bmp.Dispose();return null;} return bmp;
    }
    public Bitmap CaptureForeground(IntPtr h) {
        RECT r;if(!InFront(h)||IsIconic(h)||!GetWindowRect(h,out r))return null;
        int w=r.Right-r.Left,ht=r.Bottom-r.Top;
        int x=GetSystemMetrics(76),y=GetSystemMetrics(77),right=x+GetSystemMetrics(78),bottom=y+GetSystemMetrics(79);
        if(w<200||ht<150||w>4096||ht>4096||r.Left<x||r.Top<y||r.Right>right||r.Bottom>bottom)return null;
        var b=new Bitmap(w,ht,PixelFormat.Format24bppRgb);
        try{using(var g=Graphics.FromImage(b))g.CopyFromScreen(r.Left,r.Top,0,0,b.Size,CopyPixelOperation.SourceCopy);if(InFront(h))return b;}catch{}
        b.Dispose();return null;
    }
}
}

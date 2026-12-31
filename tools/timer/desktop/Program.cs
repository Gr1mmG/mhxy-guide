using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Threading;
using System.Windows.Forms;
using MhxyTools.Monitoring;

namespace MhxyTools.Timer {
    static class Program {
        [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern IntPtr FindWindow(string cls,string title);
        [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr hwnd,int command);
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr hwnd);
        static IDictionary<string,Bitmap> Templates(){var set=new Dictionary<string,Bitmap>();foreach(string size in new[]{"652x543","812x663","1036x831"})using(var s=Assembly.GetExecutingAssembly().GetManifestResourceStream("MhxyTimer.Template."+size))using(var b=new Bitmap(s))set.Add(size,new Bitmap(b));return set;}
        [STAThread] static int Main(string[] args){
            if(args.Length>0&&args[0]=="--self-test")return SelfTest();
            // A different Windows account (including a development sandbox account)
            // must not block the user's own desktop instance.
            string user=WindowsIdentity.GetCurrent().User.Value;
            bool fresh;using(var mutex=new Mutex(true,"Local\\MhxyTools.Timer.Desktop."+user,out fresh)){
                if(!fresh){var hwnd=FindWindow(null,"灵光宝匣计时 · 梦幻工具");if(hwnd!=IntPtr.Zero){ShowWindowAsync(hwnd,9);SetForegroundWindow(hwnd);}else MessageBox.Show("计时工具正在启动，稍等后再试。","梦幻工具");return 0;}
                MonitoringEngine.InitializeDpiAwareness();Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
                string state=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"MhxyTools","Timer","state.json");
                var templates = Templates();
                try {
                    using (var engine = new MonitoringEngine())
                    using (var form = new TimerForm(new TimerCore(state), engine, templates))
                        Application.Run(form);
                } finally { foreach (var template in templates.Values) template.Dispose(); }
                return 0;
            }
        }
        static int SelfTest(){MonitoringEngine.InitializeDpiAwareness();Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);string dir=Path.Combine(Path.GetTempPath(),"mhxy-timer-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(dir);string log=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"self-test.log");var lines=new List<string>();try{
            long now=100000;var c=new TimerCore(Path.Combine(dir,"state.json"),()=>now);var a=c.Observe("game:realm:101","A",true);now+=9000;var b=c.Observe("game:realm:202","B",true);long ar=a.ReadyAt.Value,br=b.ReadyAt.Value;now+=12000;c.Observe(b.Id,"B",true);c.Observe(a.Id,"A",true);if(a.ReadyAt.Value!=ar||b.ReadyAt.Value!=br)throw new Exception("Identity regression");
            var copy=new TimerCore(Path.Combine(dir,"state.json"),()=>now);if(copy.State.Roles.Count!=2||copy.State.Roles[0].ReadyAt!=ar)throw new Exception("Persistence regression");
            lines.Add("Stable identity and state persistence: PASS");
            var ordered=new TimerCore(Path.Combine(dir,"tab-order.json"),()=>now);
            Role[] roles=new Role[5];
            for(int i=0;i<5;i++){now+=1000;roles[i]=ordered.Observe("game:realm:"+(i+1),"Role "+(i+1),true);}
            long[] deadlines=roles.Select(r=>r.ReadyAt.Value).ToArray();
            var hwnd=(IntPtr)10;
            string[] moved={"Role 3","Role 1","Role 5","Role 2","Role 4"};
            ordered.SyncTabOrder(hwnd,2,5,roles[4].Id,moved);
            if(!ordered.State.Roles.Select(r=>r.Name).SequenceEqual(moved)||!roles.Select(r=>r.ReadyAt.Value).SequenceEqual(deadlines))throw new Exception("Reorder changed identity/deadline");
            ordered.Remove(roles[0]);var restored=ordered.Observe(roles[0].Id,roles[0].Name,false);
            ordered.SyncTabOrder(hwnd,1,5,restored.Id,moved);
            if(restored.ReadyAt.HasValue||!ordered.State.Roles.Select(r=>r.Name).SequenceEqual(moved)||roles[4].ReadyAt!=deadlines[4])throw new Exception("Reidentify after deletion");
            for(int i=0;i<5;i++)ordered.SyncTabOrder((IntPtr)11,i,5,ordered.State.Roles.First(r=>r.Name==moved[i]).Id,null);
            ordered.SyncTabOrder((IntPtr)11,4,5,restored.Id,null);
            if(!ordered.State.Roles.Select(r=>r.Name).SequenceEqual(new[]{"Role 3","Role 5","Role 2","Role 4","Role 1"}))throw new Exception("Active tab drag fallback");
            lines.Add("Tab reorder, ID isolation, deletion/reidentification, fallback: PASS");
            string id,name;if(!WindowTracker.TryIdentity("梦幻西游 ONLINE - (追忆[测试区] - 测试角色[123456])",out id,out name)||id!="game:追忆[测试区]:123456"||name!="测试角色")throw new Exception("Title parsing");
            if(!WindowTracker.TryIdentity("梦幻西游 ONLINE - （某区 - 角色乙［987］）",out id,out name)||id!="game:某区:987")throw new Exception("Full-width title parsing");
            if(WindowTracker.TryIdentity("梦幻西游 登录中",out id,out name))throw new Exception("Unknown identity must be rejected");
            var one=new WindowCapture.GameWindow{Handle=(IntPtr)1,Title="梦幻西游单开",TabCount=1,Area=900000};var five=new WindowCapture.GameWindow{Handle=(IntPtr)2,Title="梦幻西游五开",TabCount=5,Area=400000};
            if(WindowTracker.ChooseWindow(new[]{one,five},one.Handle).Handle!=five.Handle)throw new Exception("Multibox prioritization");
            if(WindowCapture.SameSnapshot(one,five))throw new Exception("Window snapshot isolation");
            var gate=new DetectionGate();if(gate.Sample(true)||!gate.Sample(true)||gate.Sample(true))throw new Exception("Two frame confirmation");gate.ResetConfirmation();if(gate.Sample(true)||gate.Sample(true))throw new Exception("Tab switch must not re-trigger visible dialog");gate.Sample(false);gate.Sample(false);if(gate.Sample(true)||!gate.Sample(true))throw new Exception("New dialog edge");
            lines.Add("Title parsing, multi-window selection, snapshot isolation, confirmation/latch: PASS");
            MonitoringTests.VerifySharedSampling();
            lines.Add("Shared capture, independent sampling rates, idle and restart: PASS");
            MonitoringTests.VerifyRoleChangeAndUnsubscribe();
            lines.Add("Role change discards results and unsubscribing leaves other tasks running: PASS");
            var templates=Templates();try{
                MonitoringTests.VerifyMonitoringToggle(templates, dir);
                lines.Add("Monitoring defaults, persisted toggle, fresh two-frame confirmation and window close: PASS");
                var matcher=new TreasureBoxMatcher.Matcher(templates);
                foreach(string size in new[]{"652x543","812x663","1036x831","972x783","556x470"}){
                    string[] dims=size.Split('x');int width=Int32.Parse(dims[0]),height=Int32.Parse(dims[1]);var region=TreasureBoxMatcher.MapRegion(width,height);Bitmap template;bool exact=templates.TryGetValue(size,out template);if(!exact)template=templates["652x543"];
                    int tw=exact?template.Width:(int)Math.Round(template.Width*region.Width/440.0),th=exact?template.Height:(int)Math.Round(template.Height*region.Height/95.0);int x=region.X+region.Width/20,y=region.Y+region.Height/5;
                    using(var frame=new Bitmap(width,height,PixelFormat.Format24bppRgb)){
                        using(var g=Graphics.FromImage(frame)){g.Clear(Color.FromArgb(38,51,42));g.DrawImage(template,new Rectangle(x,y,tw,th));}
                        matcher.Reset();var watch=Stopwatch.StartNew();var score=matcher.Analyze(frame);lines.Add(size+": "+score.Score.ToString("F3")+" / "+watch.ElapsedMilliseconds+"ms / "+score.Mode);if(score.Score<.72)throw new Exception("Positive template failed: "+size);
                        var reused=matcher.Analyze(frame);if(!reused.Reused||reused.Score!=score.Score)throw new Exception("Frame reuse regression");
                    }
                }
                // The user's 815x679 window is close to 812x663, but its
                // dialogue is positioned differently. Only copy the text strip:
                // surrounding scenery is deliberately absent.
                foreach(int y in new[]{379,310}){
                    using(var frame=new Bitmap(815,679,PixelFormat.Format24bppRgb))
                    using(var text=templates["812x663"].Clone(new Rectangle(70,1,235,20),PixelFormat.Format24bppRgb)){
                        using(var g=Graphics.FromImage(frame)){g.Clear(Color.FromArgb(46,78,56));g.FillRectangle(Brushes.Bisque,73,y-13,682,210);g.DrawImageUnscaled(text,96,y);}
                        matcher.Reset();var r=matcher.Analyze(frame);
                        lines.Add("815x679 / text y="+y+": "+r.Score.ToString("F3")+" / "+r.Mode);
                        if(r.Score<.72)throw new Exception("Real-size text-only position regression: "+y);
                    }
                }
                using(var blank=new Bitmap(652,543,PixelFormat.Format24bppRgb)){matcher.Reset();var negative=matcher.Analyze(blank);if(!negative.Empty||negative.Score>=.72)throw new Exception("Blank frame regression");}
                using(var noise=new Bitmap(652,543,PixelFormat.Format24bppRgb)){var rng=new Random(8);using(var g=Graphics.FromImage(noise)){g.Clear(Color.RosyBrown);for(int i=0;i<70;i++)using(var brush=new SolidBrush(Color.FromArgb(rng.Next(256),rng.Next(256),rng.Next(256))))g.FillRectangle(brush,rng.Next(20,460),rng.Next(265,355),rng.Next(4,60),rng.Next(3,20));}matcher.Reset();var negative=matcher.Analyze(noise);lines.Add("Nonmatching scene: "+negative.Score.ToString("F3"));if(negative.Score>=.72)throw new Exception("Nonmatching frame regression");}
            }finally{foreach(var template in templates.Values)template.Dispose();}
            using(var tabHost=new Form())using(var tabs=new TabControl()){
                tabHost.Controls.Add(tabs);
                foreach(string nameText in new[]{"A","C","B"})tabs.TabPages.Add(nameText);
                var accessible=TabAccessibility.Read(tabs.Handle,3);
                if(accessible!=null&&!accessible.SequenceEqual(new[]{"A","C","B"}))throw new Exception("Native accessibility tab order");
                lines.Add("Native accessibility labels: "+(accessible==null?"Unavailable in hidden test window":"PASS"));
            }
            if(TimerForm.FrameHit(new Point(0,0),new Size(300,270),4)!=13||TimerForm.FrameHit(new Point(299,269),new Size(300,270),4)!=17||TimerForm.FrameHit(new Point(150,100),new Size(300,270),4)!=1)throw new Exception("Floating panel resize zones");
            lines.Add("Borderless panel resize hit zones: PASS");
            var layoutCore=ordered;
            using(var form=new TimerForm(layoutCore,null,new Dictionary<string,Bitmap>(),true)){
                form.ShowInTaskbar=false;form.Opacity=0;form.Location=new Point(Screen.PrimaryScreen.Bounds.Right+5000,Screen.PrimaryScreen.Bounds.Bottom+5000);form.Show();Application.DoEvents();
                lines.Add(form.VerifyFiveCardLayout());
                layoutCore.SyncTabOrder(hwnd,1,5,restored.Id,moved);
                lines.Add(form.VerifyFiveCardLayout());
                string[] sampleNames={"霁月","云舟","长风","清和","小满"};
                for(int i=0;i<layoutCore.State.Roles.Count;i++){var role=layoutCore.State.Roles[i];role.Name=sampleNames[i];if(i==0)role.ReadyAt=now-1000;if(i==3)role.ReadyAt=null;}
                form.RefreshPreview();
                using(var preview=new Bitmap(form.Width,form.Height)){
                    form.DrawToBitmap(preview,new Rectangle(Point.Empty,preview.Size));
                    preview.Save(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"layout-preview.png"),ImageFormat.Png);
                }
                
                lines.Add(form.VerifySettingsCollapse());
                lines.Add(form.VerifyShortCollapse(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"layout-preview-collapsed.png")));
                form.Size=new Size(form.Width+100,form.Height+150);Application.DoEvents();
                lines.Add("Expanded: "+form.VerifyFiveCardLayout());
                using(var preview=new Bitmap(form.Width,form.Height)){
                    form.DrawToBitmap(preview,new Rectangle(Point.Empty,preview.Size));
                    preview.Save(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"layout-preview-expanded.png"),ImageFormat.Png);
                }
                lines.Add("Card display reordered: PASS");
                lines.Add(form.VerifyDirectActions(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "layout-preview-undo.png"), elapsed => now += elapsed));
                form.Close();
            }
            lines.Add("All offline tests: PASS");File.WriteAllLines(log,lines);return 0;
        } catch(Exception e){lines.Add("FAIL: "+e.ToString());File.WriteAllLines(log,lines);return 1;}finally{Directory.Delete(dir,true);}}
    }
}

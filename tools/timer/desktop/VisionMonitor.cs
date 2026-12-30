using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Diagnostics;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Runtime.InteropServices;
using Accessibility;

namespace MhxyTools.Timer {
    public sealed class Observation {
        public string Id, Name, Status, WindowTitle, Mode; public double? Score; public double RoughScore; public bool Triggered, Background, Reused;
        public IntPtr WindowHandle; public string[] TabLabels; public int Tab=-1, TabCount, Width, Height, CandidateCount; public double Fps, CostMs;
    }
    public sealed class DetectionGate {
        int hits,misses;bool latched;
        public void ResetConfirmation(){hits=misses=0;}
        public bool Sample(bool matched){if(!matched){hits=0;if(++misses>=2)latched=false;return false;}misses=0;if(hits<2)hits++;if(hits>=2&&!latched){latched=true;return true;}return false;}
    }
    internal static class TabAccessibility {
        [DllImport("oleacc.dll")] static extern int AccessibleObjectFromWindow(IntPtr hwnd,uint objectId,ref Guid iid,[MarshalAs(UnmanagedType.Interface)] out IAccessible accessible);
        public static string[] Read(IntPtr handle,int count){
            if(handle==IntPtr.Zero||count<1||count>32)return null;
            IAccessible acc=null;
            try{
                var iid=typeof(IAccessible).GUID;
                if(AccessibleObjectFromWindow(handle,0xFFFFFFFC,ref iid,out acc)!=0||acc==null||acc.accChildCount!=count)return null;
                var names=new string[count];
                // Standard Win32 tab control has one accessible child per tab.
                // Its child order corresponds to the TCM_GETCURSEL index.
                for(int i=0;i<count;i++){
                    names[i]=(acc.get_accName(i+1)??"").Trim();
                    if(names[i].Length==0)return null;
                }
                return names;
            }catch{return null;}finally{if(acc!=null&&Marshal.IsComObject(acc))Marshal.ReleaseComObject(acc);}
        }
    }
    public sealed class VisionMonitor : IDisposable {
        readonly IDictionary<string,Bitmap> templates; readonly MhxyTimerVision.Matcher matcher;readonly Action<Observation> publish; readonly Thread thread; volatile bool stopped;
        readonly object diagnosticLock=new object(); Bitmap diagnosticFrame; Rectangle diagnosticRegion; long lastCapture;
        readonly Dictionary<string,DetectionGate> seen=new Dictionary<string,DetectionGate>();
        static readonly Regex pattern=new Regex(@"\((?<realm>.*?)\s*-\s*(?<role>[^\[\]]+?)\[(?<number>\d+)\]\s*\)?\s*$");
        public VisionMonitor(IDictionary<string,Bitmap> matchTemplates,Action<Observation> callback){templates=matchTemplates;matcher=new MhxyTimerVision.Matcher(templates);publish=callback;thread=new Thread(Run){IsBackground=true};thread.Start();}
        public static bool TryIdentity(string title,out string id,out string name){id=name=null;if(String.IsNullOrEmpty(title)||!title.Contains("梦幻西游"))return false;
            string normalized=title.Replace('（','(').Replace('）',')').Replace('［','[').Replace('］',']').Replace('【','[').Replace('】',']').Replace('—','-').Replace('–','-');var m=pattern.Match(normalized);if(!m.Success)return false;
            string realm=m.Groups["realm"].Value.Trim().Replace(':','：');name=m.Groups["role"].Value.Trim();if(realm.Length==0||name.Length==0)return false;id="game:"+realm+":"+m.Groups["number"].Value;return true;
        }
        public static MhxyTimerVision.GameWindow ChooseWindow(MhxyTimerVision.GameWindow[] choices,IntPtr current){return choices.OrderByDescending(w=>w.TabCount).ThenByDescending(w=>!w.Minimized).ThenByDescending(w=>w.Handle==current).ThenByDescending(w=>w.Area).FirstOrDefault();}
        void Run(){
            var sw=Stopwatch.StartNew();long lastSearch=-10000,lastPublished=-10000,lastLabels=-10000,stable=0,measureStart=0,cost=0;int frames=0,candidates=0,identitySamples=0;double fps=0,costMs=0;IntPtr cached=IntPtr.Zero;MhxyTimerVision.GameWindow last=null;string lastId=null;string[] tabLabels=null;IntPtr labelHandle=IntPtr.Zero;int labelCount=0;
            while(!stopped){long start=sw.ElapsedMilliseconds;int delay=100;try{
                var game=MhxyTimerVision.Describe(cached);
                if((game==null&&start-lastSearch>=300)||start-lastSearch>=2500){var found=MhxyTimerVision.FindGames();candidates=found.Length;game=ChooseWindow(found,cached);cached=game==null?IntPtr.Zero:game.Handle;lastSearch=start;}
                var o=new Observation{Status="未找到游戏窗口",CandidateCount=candidates};
                if(game==null){last=null;lastId=null;identitySamples=0;matcher.Reset();delay=500;}
                else{
                    o.WindowHandle=game.Handle;o.WindowTitle=game.Title;o.Tab=game.Tab;o.TabCount=game.TabCount;o.Width=game.Width;o.Height=game.Height;o.Background=!MhxyTimerVision.InFront(game.Handle);
                    string id,name;bool identity=TryIdentity(game.Title,out id,out name);
                    if(!MhxyTimerVision.SameSnapshot(last,game)||lastId!=id){stable=start;identitySamples=0;matcher.Reset();DetectionGate old;if(lastId!=null&&seen.TryGetValue(lastId,out old))old.ResetConfirmation();if(id!=null&&seen.TryGetValue(id,out old))old.ResetConfirmation();}
                    last=game;lastId=id;identitySamples++;
                    if(labelHandle!=game.TabHandle||labelCount!=game.TabCount){tabLabels=null;lastLabels=-10000;labelHandle=game.TabHandle;labelCount=game.TabCount;}
                    if(!game.Minimized&&start-lastLabels>=500){
                        tabLabels=TabAccessibility.Read(game.TabHandle,game.TabCount);
                        lastLabels=start;
                    }
                    o.TabLabels=tabLabels;
                    if(game.Minimized){o.Status="游戏已最小化，等待恢复";delay=500;}
                    else if(!identity){o.Status="已找到游戏，角色标题未识别";delay=100;}
                    else if(game.TabCount>1&&game.Tab<0){o.Status="已找到游戏，当前标签未确认";delay=100;}
                    else if(start-stable<220||identitySamples<6){o.Status="角色切换确认中："+name;delay=o.Background?100:30;}
                    else{
                        o.Id=id;o.Name=name;if(o.TabLabels!=null&&(game.Tab<0||game.Tab>=o.TabLabels.Length||o.TabLabels[game.Tab]!=name))o.TabLabels=null;o.Status="监控中："+name;DetectionGate d;if(!seen.TryGetValue(id,out d)){d=new DetectionGate();seen[id]=d;}
                        using(var visible=o.Background?null:MhxyTimerVision.CaptureForeground(game.Handle)) using(var printed=visible==null?MhxyTimerVision.Capture(game.Handle):null){
                            var frame=visible??printed;
                            if(frame==null){o.Status="游戏截图失败："+name;d.ResetConfirmation();matcher.Reset();delay=500;}
                            else{
                                var result=matcher.Analyze(frame);var after=MhxyTimerVision.Describe(game.Handle);
                                if(!MhxyTimerVision.SameSnapshot(game,after)){d.ResetConfirmation();matcher.Reset();last=null;o.Id=null;o.Name=null;o.Status="角色或窗口变化，已忽略本帧";delay=o.Background?100:30;}
                                else if(result.Empty){o.Status="截图区域为空："+name;d.ResetConfirmation();delay=500;}
                                else{o.Score=result.Score;o.RoughScore=result.RoughScore;o.Mode=(visible!=null?"Screen / ":"PrintWindow / ")+result.Mode;o.Reused=result.Reused;if(start-lastCapture>=750||o.Score>=.72){Remember(frame,result.Region);lastCapture=start;}bool match=result.Score>=.72;o.Triggered=d.Sample(match);delay=match&&!o.Background?30:100;}
                                frames++;cost+=sw.ElapsedMilliseconds-start;
                            }
                        }
                    }
                }
                if(start-measureStart>=2000){fps=frames*1000.0/Math.Max(1,start-measureStart);costMs=cost/(double)Math.Max(1,frames);frames=0;cost=0;measureStart=start;}
                o.Fps=fps;o.CostMs=costMs;
                if(o.Triggered||start-lastPublished>=500){lastPublished=start;publish(o);}
            }catch(Exception e){publish(new Observation{Status="识别异常："+e.Message});matcher.Reset();last=null;delay=1200;}
                int rest=delay-(int)(sw.ElapsedMilliseconds-start);if(rest>0)Thread.Sleep(rest);
            }
        }
        void Remember(Bitmap frame,Rectangle region){lock(diagnosticLock){if(diagnosticFrame!=null)diagnosticFrame.Dispose();diagnosticFrame=new Bitmap(frame);diagnosticRegion=region;}}
        public string SaveDiagnostic(){
            lock(diagnosticLock){
                if(diagnosticFrame==null)throw new InvalidOperationException("No captured game frame yet.");
                string folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"MhxyTools","Timer","diagnostics");
                Directory.CreateDirectory(folder);
                diagnosticFrame.Save(Path.Combine(folder,"frame.png"),ImageFormat.Png);
                if(diagnosticRegion.Width>0&&diagnosticRegion.Height>0)using(var cropped=diagnosticFrame.Clone(diagnosticRegion,PixelFormat.Format24bppRgb))cropped.Save(Path.Combine(folder,"region.png"),ImageFormat.Png);
                return folder;
            }
        }
        public void Dispose(){stopped=true;if(thread.Join(2000)){foreach(var template in templates.Values)template.Dispose();lock(diagnosticLock){if(diagnosticFrame!=null)diagnosticFrame.Dispose();diagnosticFrame=null;}}}
    }
}

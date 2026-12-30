using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

namespace MhxyTools.Timer {
    public sealed class Role {
        public string Id { get; set; }
        public string Name { get; set; }
        public long? StartedAt { get; set; }
        public long? ReadyAt { get; set; }
    }
    public sealed class TimerState {
        public int Duration { get; set; }
        public List<Role> Roles { get; set; }
        public int Opacity { get; set; }
        public bool Topmost { get; set; }
        public int PanelWidth { get; set; } public int PanelHeight { get; set; } public int? PanelX { get; set; } public int? PanelY { get; set; } public bool SettingsExpanded { get; set; } public int SettingsHeight { get; set; }
        public TimerState() { Duration=1500; Roles=new List<Role>(); Opacity=95; Topmost=true; SettingsExpanded=true; }
    }
    public sealed class TimerCore {
        readonly string path; readonly Func<long> clock;
        IntPtr tabWindow; string[] tabSlots=new string[0];
        public TimerState State { get; private set; }
        public string LoadWarning { get; private set; }
        public TimerCore(string file, Func<long> now=null) {
            path=file; clock=now ?? (()=>DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()); State=new TimerState();
            if(File.Exists(path)) try { var loaded=new JavaScriptSerializer().Deserialize<TimerState>(File.ReadAllText(path)); if(loaded!=null&&loaded.Roles!=null&&loaded.Duration>=60&&loaded.Duration<=86400) State=loaded; } catch(Exception e){LoadWarning="计时状态读取失败："+e.Message;}
        }
        public long Now { get {return clock();} }
        public void Save() {
            Directory.CreateDirectory(Path.GetDirectoryName(path)); var temp=path+".tmp";
            File.WriteAllText(temp,new JavaScriptSerializer().Serialize(State),new UTF8Encoding(false));
            if(File.Exists(path)) File.Replace(temp,path,path+".bak"); else File.Move(temp,path);
        }
        public Role Add(string name) {
            name=(name??"").Trim();if(name.Length==0||name.Length>48)throw new ArgumentException("请输入1～48个字符的角色名。");
            var role=State.Roles.FirstOrDefault(r=>r.Id.StartsWith("manual:")&&r.Name==name);if(role!=null)return role;
            return Insert("manual:"+Guid.NewGuid().ToString("N"),name);
        }
        Role Insert(string id,string name) {if(State.Roles.Count>=32)throw new InvalidOperationException("最多保留32个角色。");var r=new Role{Id=id,Name=name};State.Roles.Add(r);Save();return r;}
        public Role Observe(string id,string name,bool triggered) {
            var r=State.Roles.FirstOrDefault(x=>x.Id==id);
            if(r==null){r=State.Roles.FirstOrDefault(x=>x.Id.StartsWith("manual:")&&x.Name==name&&!x.StartedAt.HasValue);if(r!=null){r.Id=id;Save();}else r=Insert(id,name);}
            if(r.Name!=name){r.Name=name;Save();}
            if(triggered) Start(r,true);return r;
        }
        // Ordering is presentation only. Neither positions nor display names
        // are ever used to identify a cooldown or create a game ID.
        public bool SyncTabOrder(IntPtr window,int index,int count,string activeId,string[] labels){
            if(window==IntPtr.Zero||count<1||count>32||index<0||index>=count||String.IsNullOrEmpty(activeId))return false;
            if(tabWindow!=window||tabSlots.Length!=count){tabWindow=window;tabSlots=new string[count];}
            var active=State.Roles.FirstOrDefault(r=>r.Id==activeId);
            if(active==null)return false;
            bool full=labels!=null&&labels.Length==count&&labels[index]==active.Name;
            if(full){
                var resolved=new string[count];
                for(int i=0;i<count;i++){
                    if(i==index){resolved[i]=activeId;continue;}
                    // Duplicate names must not be guessed. Use only a unique
                    // matching, already-known game ID for another tab.
                    if(String.IsNullOrWhiteSpace(labels[i])||labels.Count(n=>n==labels[i])!=1)continue;
                    var matches=State.Roles.Where(r=>r.Id.StartsWith("game:")&&r.Name==labels[i]&&r.Id!=activeId).ToArray();
                    if(matches.Length==1)resolved[i]=matches[0].Id;
                }
                tabSlots=resolved;
            }else{
                int old=Array.IndexOf(tabSlots,activeId);
                if(old>=0&&old!=index){
                    // A known active tab was dragged. Shift its neighbours,
                    // leaving their original stable IDs and timestamps intact.
                    if(old<index)Array.Copy(tabSlots,old+1,tabSlots,old,index-old);
                    else Array.Copy(tabSlots,index,tabSlots,index+1,old-index);
                }
                tabSlots[index]=activeId;
            }
            var before=State.Roles.ToArray();
            var positions=new Role[count];
            var assigned=new HashSet<Role>();
            for(int i=0;i<count;i++){
                var role=before.FirstOrDefault(r=>r.Id==tabSlots[i]&&r.Id.StartsWith("game:"));
                if(role!=null&&assigned.Add(role))positions[i]=role;
            }
            // Until every tab can be mapped, fill unknown positions from the
            // previous order (not from invented IDs), then keep manual/other roles.
            var unknown=new Queue<Role>(before.Where(r=>r.Id.StartsWith("game:")&&!assigned.Contains(r)));
            for(int i=0;i<count;i++)if(positions[i]==null&&unknown.Count>0){positions[i]=unknown.Dequeue();assigned.Add(positions[i]);}
            var after=positions.Where(r=>r!=null).Concat(before.Where(r=>!assigned.Contains(r))).ToList();
            if(before.SequenceEqual(after))return false;
            State.Roles=after;Save();return true;
        }
        public bool Start(Role r,bool automatic=false) {
            long now=Now;if(automatic&&r.ReadyAt.GetValueOrDefault()>now)return false;
            r.StartedAt=now;r.ReadyAt=now+State.Duration*1000L;Save();return true;
        }
        public void Reset(Role r){r.StartedAt=null;r.ReadyAt=null;Save();}
        public void ResetAll(){foreach(var r in State.Roles){r.StartedAt=null;r.ReadyAt=null;}Save();}
        public void Remove(Role r){State.Roles.Remove(r);Save();}
        public void SetDuration(int seconds){if(seconds<60||seconds>86400)throw new ArgumentOutOfRangeException("seconds");State.Duration=seconds;foreach(var r in State.Roles)if(r.StartedAt.HasValue)r.ReadyAt=r.StartedAt.Value+seconds*1000L;Save();}
        public int Remaining(Role r){return r.ReadyAt.HasValue?(int)Math.Max(0,Math.Ceiling((r.ReadyAt.Value-Now)/1000.0)): -1;}
    }
}

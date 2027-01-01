using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Media;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using MhxyTools.Monitoring;
using MhxyTools.Overlay;

namespace MhxyTools.Timer {
    public sealed class TimerForm : Form {
        static readonly Color Bg=Color.FromArgb(27,34,42), Ink=Color.FromArgb(228,235,240), Accent=Color.FromArgb(105,202,196), Muted=Color.FromArgb(158,171,185), Amber=Color.FromArgb(242,188,104);
        static readonly Color RowIdle=Color.FromArgb(40,49,59),RowReady=Color.FromArgb(31,62,63),RowRunning=Color.FromArgb(58,49,39),ButtonBg=Color.FromArgb(49,61,74);
        readonly TimerCore core; readonly Panel list,listHost; readonly VScrollBar roleScroll; readonly Label status,summary; readonly TextBox input; readonly NumericUpDown duration; readonly CheckBox pass,sound,topmost; readonly OverlaySlider opacity;
        readonly Button clearAll, undoClear, monitoringToggle;
        readonly MonitoringEngine engine;
        readonly IDictionary<string, Bitmap> templates;
        int monitoringSession;
        readonly System.Windows.Forms.Timer tick; readonly float uiScale; bool sizingCards; TableLayoutPanel settingsPanel,controlsPanel; Button settingsToggle; bool settingsExpanded=true; int settingsHeight; readonly bool testing; readonly Dictionary<Role,Card> cards=new Dictionary<Role,Card>(); TreasureBoxMonitor monitor; bool hotkey,passing; Observation latest; Form passSwitch; readonly ToolTip diagnosticTip=new ToolTip();
        const int Hotkey=314; const int WM_HOTKEY=0x312,GWL_EXSTYLE=-20,WS_EX_TRANSPARENT=0x20;
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd,int attribute,ref int value,int size);
        [DllImport("user32.dll")] static extern bool ReleaseCapture();
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr hwnd,int msg,IntPtr w,IntPtr l);
        [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr hwnd,int id,uint mod,uint key);
        [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr hwnd,int id);
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr hwnd,int index);
        [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr hwnd,int index,int value);
        sealed class Card {public Panel Panel; public Label Name,Time,Detail; public Panel Marker; public int Previous=-2;}
        public TimerForm(TimerCore timer, MonitoringEngine engine, IDictionary<string,Bitmap> templates, bool testMode=false){testing=testMode;
            this.engine = engine;
            this.templates = templates;
            core=timer;Text="灵光宝匣计时 · 梦幻工具";AutoScaleMode=AutoScaleMode.None;
            ForeColor=Ink;BackColor=Bg;FormBorderStyle=FormBorderStyle.None;
            using(var g=CreateGraphics())uiScale=Math.Max(1,g.DpiY/120f);
            Font=new Font("Microsoft YaHei",13f*uiScale,FontStyle.Regular,GraphicsUnit.Pixel);Padding=new Padding(S(4));
            try{int dark=1;if(DwmSetWindowAttribute(Handle,20,ref dark,4)!=0)DwmSetWindowAttribute(Handle,19,ref dark,4);}catch{}
            MinimumSize=new Size(S(276),S(175));Size=new Size(S(294),S(274));
            StartPosition=FormStartPosition.Manual;Location=new Point(Math.Max(0,Screen.PrimaryScreen.WorkingArea.Right-Width-S(15)),S(80));
            TopMost=core.State.Topmost;Opacity=Math.Max(50,Math.Min(100,core.State.Opacity))/100.0;
            var root=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=5,Padding=new Padding(S(3)),BackColor=Bg};
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.Percent,100));
            for(int i=0;i<3;i++)root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            Controls.Add(root);
            var head=Footer(6);head.Margin=new Padding(0,0,0,S(5));head.BackColor=Color.FromArgb(22,29,36);
            head.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            for(int i=1;i<6;i++)head.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            summary=new Label{Text="宝匣计时",AutoEllipsis=true,Dock=DockStyle.Fill,Height=LineHeight(Font),ForeColor=Ink,TextAlign=ContentAlignment.MiddleLeft,Margin=new Padding(S(3),0,0,0),Cursor=Cursors.SizeAll};head.Controls.Add(summary,0,0);summary.MouseDown+=DragCaption;head.MouseDown+=DragCaption;
            monitoringToggle = Button("开启监听", 64, ToggleMonitoring);
            monitoringToggle.Name = "monitoringToggle";
            monitoringToggle.Enabled = engine != null;
            monitoringToggle.Width = S(64);
            head.Controls.Add(monitoringToggle,1,0);
            pass=new OverlayCheck{Font=Font,Text="穿透",Appearance=Appearance.Button,AutoSize=false,Width=S(37),Height=monitoringToggle.Height,Anchor=AnchorStyles.Left,Margin=new Padding(0,0,S(3),0)};pass.CheckedChanged+=(s,e)=>SetPass(pass.Checked);head.Controls.Add(pass,2,0);
            settingsToggle=Button("收起",38,ToggleSettings);head.Controls.Add(settingsToggle,3,0);
            settingsToggle.Width=S(35);
            var minimize=Button("—",22,()=>WindowState=FormWindowState.Minimized);minimize.Width=S(22);minimize.AccessibleName="最小化";head.Controls.Add(minimize,4,0);
            var close=Button("×",22,()=>Close());close.Width=S(22);close.AccessibleName="关闭计时";close.Margin=new Padding(0);head.Controls.Add(close,5,0);root.Controls.Add(head,0,0);
                        listHost=new Panel{Dock=DockStyle.Fill,Margin=new Padding(0),Padding=new Padding(0)};
            list=new Panel{AutoScroll=false,Margin=new Padding(0),Padding=new Padding(0)};
            roleScroll=new VScrollBar{Visible=false,Minimum=0,TabStop=false};
            listHost.Controls.Add(list);listHost.Controls.Add(roleScroll);root.Controls.Add(listHost,0,1);
            listHost.SizeChanged+=(s,e)=>SizeCards();roleScroll.ValueChanged+=(s,e)=>SizeCards();
            list.MouseWheel+=ScrollRoles;
            // Footer uses measured content heights and a flexible trailing column.
            var settings=Footer(5);settingsPanel=settings;
            for(int i=0;i<4;i++)settings.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            settings.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            settings.Controls.Add(new Label{Text="冷却(分)",AutoSize=true,Anchor=AnchorStyles.Left,Margin=new Padding(0,0,S(5),0)},0,0);
            duration=new NumericUpDown{Minimum=1,Maximum=1440,Value=Math.Max(1,Math.Min(1440,core.State.Duration/60)),Width=S(49),Anchor=AnchorStyles.Left,Margin=new Padding(0,0,S(4),0)};settings.Controls.Add(duration,1,0);
            settings.Controls.Add(Button("应用",40,()=>core.SetDuration((int)duration.Value*60)),2,0);
            sound=new OverlayCheck{Font=Font,Text="提醒",AutoSize=true,Checked=true,Anchor=AnchorStyles.Left,Margin=new Padding(S(4),0,0,0)};settings.Controls.Add(sound,3,0);root.Controls.Add(settings,0,2);
            var controls=Footer(5);controlsPanel=controls;
            controls.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));controls.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            controls.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,S(64)));controls.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));controls.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            topmost=new OverlayCheck{Font=Font,Text="置顶",AutoSize=true,Checked=TopMost,Anchor=AnchorStyles.Left,Margin=new Padding(0,0,S(4),0)};
            topmost.CheckedChanged+=(s,e)=>Safe(()=>{TopMost=topmost.Checked;core.State.Topmost=TopMost;core.Save();});controls.Controls.Add(topmost,0,0);
            controls.Controls.Add(new Label{Text="透明度",AutoSize=true,Anchor=AnchorStyles.Left,ForeColor=Muted,Margin=new Padding(0,0,S(2),0)},1,0);
            opacity=new OverlaySlider{Minimum=50,Maximum=100,Value=Math.Max(50,Math.Min(100,core.State.Opacity)),Height=S(24),Dock=DockStyle.Fill,Margin=new Padding(0),AccessibleName="不透明度"};
            opacity.ValueChanged+=(s,e)=>{Opacity=opacity.Value/100.0;};opacity.MouseUp+=(s,e)=>Safe(()=>{core.State.Opacity=opacity.Value;core.Save();});opacity.KeyUp+=(s,e)=>Safe(()=>{core.State.Opacity=opacity.Value;core.Save();});controls.Controls.Add(opacity,2,0);
            input=new TextBox{Anchor=AnchorStyles.Left|AnchorStyles.Right,MinimumSize=new Size(S(38),0),Margin=new Padding(S(2),0,S(3),0),BackColor=ButtonBg,ForeColor=Ink,BorderStyle=BorderStyle.FixedSingle};controls.Controls.Add(input,3,0);
            controls.Controls.Add(Button("添加",39,()=>{core.Add(input.Text);input.Clear();Rebuild();}),4,0);root.Controls.Add(controls,0,3);
            duration.BackColor=ButtonBg;duration.ForeColor=Ink;
            var footer = Footer(3);
            footer.RowStyles[0] = new RowStyle(SizeType.Absolute, LineHeight(Font) + S(2));
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            status=new Label{Name="monitoringStatus",Dock=DockStyle.Fill,AutoEllipsis=true,ForeColor=Muted,TextAlign=ContentAlignment.MiddleLeft,Margin=new Padding(0,0,S(4),0)};
            footer.Controls.Add(status, 0, 0);
            undoClear = Button("撤销清除", 64, core.UndoClear);
            undoClear.ForeColor = Accent;
            undoClear.Visible = false;
            diagnosticTip.SetToolTip(undoClear, "恢复最近一次清除的计时（10 秒内）");
            footer.Controls.Add(undoClear, 1, 0);
            clearAll = Button("全清", 42, core.ResetAll);
            clearAll.AccessibleName = "清除全部计时";
            clearAll.Margin = new Padding(0);
            diagnosticTip.SetToolTip(clearAll, "清除全部计时，保留角色");
            footer.Controls.Add(clearAll, 2, 0);
            root.Controls.Add(footer, 0, 4);
            status.Click += (s, e) => ShowDiagnostics();
            UpdateMonitoringStatus(engine != null && core.State.MonitoringEnabled);
            var tip=new ToolTip();tip.SetToolTip(pass,"穿透开启后按 Ctrl+Shift+F10 恢复交互");tip.SetToolTip(opacity,"调节面板透明度");tip.SetToolTip(input,"手动角色名");
            tick=new System.Windows.Forms.Timer{Interval=250};tick.Tick+=(s,e)=>Render();tick.Start();Rebuild();if(!testing)RestorePanel();
            Shown += (s, e) => {
                EnsureFiveRolesFit();
                SizeCards();
                if (!testing) {
                    hotkey = RegisterHotKey(Handle, Hotkey, 0x0002 | 0x0004 | 0x4000, 0x79);
                    pass.Enabled = hotkey;
                }
                if (core.State.MonitoringEnabled && engine != null) {
                    try { StartMonitoring(); }
                    catch (Exception error) { ReportStartFailure(error); }
                }
            };
            LocationChanged+=(s,e)=>PositionPassSwitch(); SizeChanged+=(s,e)=>PositionPassSwitch(); pass.LocationChanged+=(s,e)=>PositionPassSwitch();
            FormClosing += (s, e) => { if (!testing) try { SavePanel(); } catch { } };
        }
        protected override void Dispose(bool disposing) {
            if (disposing && !IsDisposed) {
                StopMonitoring();
                if (hotkey && IsHandleCreated) UnregisterHotKey(Handle, Hotkey);
                if (passSwitch != null) passSwitch.Dispose();
                if (tick != null) tick.Dispose();
                diagnosticTip.Dispose();
            }
            base.Dispose(disposing);
        }

        void ToggleMonitoring() {
            if (monitor != null) {
                core.SetMonitoringEnabled(false);
                StopMonitoring();
                UpdateMonitoringStatus(false);
                return;
            }
            try {
                StartMonitoring();
                core.SetMonitoringEnabled(true);
                UpdateMonitoringStatus(true);
            } catch (Exception error) {
                StopMonitoring();
                ReportStartFailure(error);
            }
        }

        void StartMonitoring() {
            if (engine == null || monitor != null) return;
            int session = ++monitoringSession;
            monitor = new TreasureBoxMonitor(engine, templates, observation => OnObservation(session, observation));
        }

        void StopMonitoring() {
            if (monitor == null) return;
            monitoringSession++;
            monitor.Dispose();
            monitor = null;
        }

        void ReportStartFailure(Exception error) {
            UpdateMonitoringStatus(false);
            MonitorPresentation.SetStatus(status, MonitorState.Error, error.Message, diagnosticTip);
        }

        void UpdateMonitoringStatus(bool enabled) {
            latest = null;
            MonitorPresentation.SetToggle(monitoringToggle, enabled, diagnosticTip);
            MonitorPresentation.SetStatus(status, enabled ? MonitorState.Waiting : MonitorState.Paused,
                enabled ? core.LoadWarning : null, diagnosticTip);
            status.Cursor = enabled ? Cursors.Hand : Cursors.Default;
            if (enabled) diagnosticTip.SetToolTip(status, status.Text + "。点击查看识别诊断。");
        }
        void RestorePanel(){
            var state=core.State;
            if(state.PanelWidth>0&&state.PanelHeight>0){
                var work=Screen.PrimaryScreen.WorkingArea;
                Size=new Size(Math.Min(work.Width,Math.Max(MinimumSize.Width,S(state.PanelWidth))),Math.Min(work.Height,Math.Max(MinimumSize.Height,S(state.PanelHeight))));
            }
            if(state.PanelX.HasValue&&state.PanelY.HasValue){
                var candidate=new Rectangle(state.PanelX.Value,state.PanelY.Value,Width,Height);
                if(Screen.AllScreens.Any(screen=>{var intersection=Rectangle.Intersect(screen.WorkingArea,candidate);return intersection.Width>=S(60)&&intersection.Height>=S(30);}))
                    Location=candidate.Location;
            }
            if(!state.SettingsExpanded){
                settingsExpanded=false;settingsHeight=S(state.SettingsHeight);settingsPanel.Visible=controlsPanel.Visible=clearAll.Visible=false;settingsToggle.Text="设置";
            }
            SizeCards();
        }
        void SavePanel(){
            if(WindowState!=FormWindowState.Normal)return;
            core.State.PanelWidth=(int)Math.Round(Width/uiScale);core.State.PanelHeight=(int)Math.Round(Height/uiScale);
            core.State.PanelX=Left;core.State.PanelY=Top;core.State.SettingsExpanded=settingsExpanded;
            core.State.SettingsHeight=(int)Math.Round(settingsHeight/uiScale);core.State.Opacity=opacity.Value;core.Save();
        }
        int S(int value){return Math.Max(1,(int)Math.Round(value*uiScale));}
        int LineHeight(Font font){return Math.Max(font.Height,TextRenderer.MeasureText("角色 00:00",font).Height)+S(2);}
        TableLayoutPanel Footer(int columns){
            var p=new TableLayoutPanel{Dock=DockStyle.Top,AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,ColumnCount=columns,RowCount=1,Margin=new Padding(0,S(4),0,0)};
            p.RowStyles.Add(new RowStyle(SizeType.AutoSize));return p;
        }
        sealed class OverlaySlider:Control{
            public int Minimum=50,Maximum=100;int value=95;
            public event EventHandler ValueChanged;
            public int Value{get{return value;}set{int n=Math.Max(Minimum,Math.Min(Maximum,value));if(n==this.value)return;this.value=n;Invalidate();if(ValueChanged!=null)ValueChanged(this,EventArgs.Empty);}}
            public OverlaySlider(){TabStop=true;Cursor=Cursors.Hand;SetStyle(ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.UserPaint|ControlStyles.Selectable,true);}
            void MoveValue(int x){Value=Minimum+(int)Math.Round((Maximum-Minimum)*Math.Max(0,Math.Min(1,(x-5)/(double)Math.Max(1,Width-10))));}
            protected override void OnMouseDown(MouseEventArgs e){base.OnMouseDown(e);if(e.Button==MouseButtons.Left){Focus();Capture=true;MoveValue(e.X);}}
            protected override void OnMouseMove(MouseEventArgs e){base.OnMouseMove(e);if(Capture&&(e.Button&MouseButtons.Left)!=0)MoveValue(e.X);}
            protected override void OnMouseUp(MouseEventArgs e){if(e.Button==MouseButtons.Left){MoveValue(e.X);Capture=false;}base.OnMouseUp(e);}
            protected override bool IsInputKey(Keys keyData){return keyData==Keys.Left||keyData==Keys.Right||base.IsInputKey(keyData);}
            protected override void OnKeyDown(KeyEventArgs e){if(e.KeyCode==Keys.Left||e.KeyCode==Keys.Right){Value+=e.KeyCode==Keys.Left?-1:1;e.Handled=true;}base.OnKeyDown(e);}
            protected override void OnPaint(PaintEventArgs e){
                e.Graphics.Clear(BackColor);int w=Math.Max(1,Width-10),x=5+(int)Math.Round(w*(Value-Minimum)/(double)Math.Max(1,Maximum-Minimum)),y=Height/2;
                using(var br=new SolidBrush(Color.FromArgb(72,89,105)))e.Graphics.FillRectangle(br,5,y-2,w,4);
                using(var br=new SolidBrush(Accent)){e.Graphics.FillRectangle(br,5,y-2,Math.Max(0,x-5),4);e.Graphics.FillRectangle(br,x-3,y-6,6,12);}
                if(Focused&&ShowFocusCues)ControlPaint.DrawFocusRectangle(e.Graphics,ClientRectangle,Accent,BackColor);
            }
        }
        sealed class OverlayButton:Button{
            bool hover,down;
            public OverlayButton(){SetStyle(ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.UserPaint,true);}
            protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);hover=true;Invalidate();}
            protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);hover=false;down=false;Invalidate();}
            protected override void OnMouseDown(MouseEventArgs e){base.OnMouseDown(e);down=true;Invalidate();}
            protected override void OnMouseUp(MouseEventArgs e){base.OnMouseUp(e);down=false;Invalidate();}
            protected override void OnPaint(PaintEventArgs e){
                Color fill=down?Color.FromArgb(69,89,104):hover?Color.FromArgb(60,76,91):BackColor;
                e.Graphics.Clear(fill);
                using(var p=new Pen(Color.FromArgb(72,89,105)))e.Graphics.DrawRectangle(p,0,0,Math.Max(0,Width-1),Math.Max(0,Height-1));
                TextRenderer.DrawText(e.Graphics,Text,Font,ClientRectangle,Enabled?ForeColor:Muted,TextFormatFlags.SingleLine|TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPadding|TextFormatFlags.NoPrefix);
                if(Focused&&ShowFocusCues)ControlPaint.DrawFocusRectangle(e.Graphics,Rectangle.Inflate(ClientRectangle,-2,-2),ForeColor,fill);
            }
        }
        sealed class OverlayCheck:CheckBox{
            public OverlayCheck(){SetStyle(ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.UserPaint,true);}
            protected override void OnCheckedChanged(EventArgs e){base.OnCheckedChanged(e);Invalidate();}
            protected override void OnPaint(PaintEventArgs e){
                if (Appearance == Appearance.Button) {
                    Color fill = Checked ? RowReady : ButtonBg;
                    Color textColor = Enabled ? (Checked ? Accent : Ink) : Muted;
                    e.Graphics.Clear(fill);
                    using (var border = new Pen(Color.FromArgb(72,89,105)))
                        e.Graphics.DrawRectangle(border, 0, 0, Width-1, Height-1);
                    TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, textColor,
                        TextFormatFlags.SingleLine|TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPadding);
                    if(Focused&&ShowFocusCues)ControlPaint.DrawFocusRectangle(e.Graphics,Rectangle.Inflate(ClientRectangle,-2,-2),textColor,fill);
                    return;
                }
                e.Graphics.Clear(BackColor);
                int side=Math.Max(10,Math.Min(Height-4,Font.Height-1)),y=(Height-side)/2;
                var mark=new Rectangle(1,y,side,side);
                using(var brush=new SolidBrush(Checked?Accent:ButtonBg))e.Graphics.FillRectangle(brush,mark);
                using(var pen=new Pen(Checked?Accent:Muted))e.Graphics.DrawRectangle(pen,mark);
                if(Checked){using(var pen=new Pen(Bg,1.6f))e.Graphics.DrawLines(pen,new[]{new Point(3,y+side/2),new Point(1+side/2,y+side-3),new Point(side-1,y+3)});}
                var text=new Rectangle(side+5,0,Math.Max(0,Width-side-5),Height);
                TextRenderer.DrawText(e.Graphics,Text,Font,text,Enabled?ForeColor:Muted,TextFormatFlags.SingleLine|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPadding|TextFormatFlags.NoPrefix);
                if(Focused&&ShowFocusCues)ControlPaint.DrawFocusRectangle(e.Graphics,text,ForeColor,BackColor);
            }
        }
        Button Button(string text,int width,Action action){
            var b=new OverlayButton{Font=Font,Text=text,Width=Math.Max(S(width),TextRenderer.MeasureText(text,Font,new Size(1000,1000),TextFormatFlags.NoPadding|TextFormatFlags.SingleLine).Width+S(10)),Height=LineHeight(Font)+S(2),FlatStyle=FlatStyle.Flat,Margin=new Padding(0,0,S(3),0),Anchor=AnchorStyles.Left,BackColor=ButtonBg,ForeColor=Ink,TextAlign=ContentAlignment.MiddleCenter};
            b.FlatAppearance.BorderColor=Color.FromArgb(72,89,105);b.Click+=(s,e)=>Safe(action);return b;
        }
        void Safe(Action action){try{action();if(!IsDisposed&&!Disposing)Render();}catch(Exception ex){if(!IsDisposed&&!Disposing){
            status.Text="操作失败 · "+ex.Message;status.ForeColor=MonitorPresentation.Error;diagnosticTip.SetToolTip(status,status.Text);
        }}}
        static string DiagnosticText(Observation observation) {
            if (observation == null) return "识别线程正在启动。";
            var window = observation.Window;
            return String.Format("状态：{0}\n候选游戏窗口：{1}\n标题：{2}\n标签：{3} / {4}\n窗口尺寸：{5}×{6}\n截图模式：{7}\n匹配分数：{8}\n监控：{9}\n采样帧率：{10:0.0} fps\n平均帧耗时：{11:0.0} ms\n本帧：{12}\n\n角色身份来自窗口标题中的服务器和数字ID。",
                observation.Status, window.CandidateCount, window.WindowTitle ?? "未找到",
                window.Tab < 0 ? "未知" : (window.Tab + 1).ToString(), window.TabCount,
                window.Width, window.Height, observation.Mode ?? "尚未匹配",
                observation.Score.HasValue ? observation.Score.Value.ToString("P1") : "无",
                window.Background ? "后台" : "前台", window.Fps, window.CostMs,
                observation.Reused ? "画面不变，复用匹配" : "新画面");
        }

        void OnObservation(int session, Observation observation) {
            if (IsDisposed || !IsHandleCreated) return;
            try {
                BeginInvoke(new Action(() => {
                    if (IsDisposed || Disposing || session != monitoringSession) return;
                    Safe(() => {
                        latest = observation;
                        var window = observation.Window;
                        UpdateObservationStatus(observation);
                        if (window.RoleId == null) return;
                        core.Observe(window.RoleId, window.RoleName, observation.Triggered);
                        core.SyncTabOrder(window.WindowHandle, window.Tab, window.TabCount, window.RoleId,
                            window.TabLabels == null ? null : window.TabLabels.ToArray());
                        Rebuild();
                    });
                }));
            } catch (InvalidOperationException) { }
        }

        void UpdateObservationStatus(Observation observation) {
            var window = observation.Window;
            bool active = observation.Score.HasValue;
            bool faulted = window.IsFaulted || (window.RoleId != null && !active);
            string detail = active ? window.RoleName : observation.Status;
            if (detail == "未找到游戏窗口") detail = null;
            if (passing) detail = "穿透中" + (string.IsNullOrEmpty(detail) ? "" : " · " + detail);
            MonitorPresentation.SetStatus(status, faulted ? MonitorState.Error :
                active ? MonitorState.Active : MonitorState.Waiting, detail, diagnosticTip);
            diagnosticTip.SetToolTip(status, status.Text + "。点击查看识别诊断。");
        }
        void Rebuild(){
            if(cards.Count==core.State.Roles.Count&&core.State.Roles.All(r=>cards.ContainsKey(r))){SyncCardOrder();return;}
            foreach(var old in cards.Values)old.Panel.Dispose();cards.Clear();list.Controls.Clear();
            foreach(var role in core.State.Roles){
                var p=new Panel{BackColor=RowIdle,Margin=new Padding(0,0,0,S(3)),Cursor=Cursors.Hand};
                var name=new Label{Text=role.Name,AutoEllipsis=true,TextAlign=ContentAlignment.MiddleLeft,Font=new Font(Font.FontFamily,13f*uiScale,FontStyle.Bold,GraphicsUnit.Pixel),Cursor=Cursors.Hand};
                var time=new Label{AutoEllipsis=true,TextAlign=ContentAlignment.MiddleRight,Font=new Font(Font.FontFamily,13f*uiScale,FontStyle.Bold,GraphicsUnit.Pixel),Cursor=Cursors.Hand};
                var detail=new Label{ForeColor=Muted,AutoEllipsis=true,TextAlign=ContentAlignment.MiddleLeft,Cursor=Cursors.Hand};
                var marker=new Panel{BackColor=Muted,Cursor=Cursors.Hand};
                foreach(Control surface in new Control[]{p,name,time,detail,marker}){
                    surface.MouseClick+=(sender,args)=>HandleRoleClick(role,args.Button,ModifierKeys);
                    surface.MouseWheel+=ScrollRoles;
                    diagnosticTip.SetToolTip(surface,role.Name+" · 左键记录，右键清除，Shift+右键移除");
                }
                p.Controls.AddRange(new Control[]{marker,name,detail,time});list.Controls.Add(p);
                cards[role]=new Card{Panel=p,Name=name,Time=time,Detail=detail,Marker=marker};
            }SyncCardOrder();if(Visible&&cards.Count<=5)EnsureFiveRolesFit();SizeCards();Render();
        }
        void HandleRoleClick(Role role,MouseButtons button,Keys modifiers){
            if(button==MouseButtons.Left)Safe(()=>core.Start(role));
            else if(button==MouseButtons.Right){
                if((modifiers&Keys.Shift)!=0)Safe(()=>{core.Remove(role);Rebuild();});
                else Safe(()=>core.Reset(role));
            }
        }
        void SyncCardOrder(){
            bool changed=false;
            for(int i=0;i<core.State.Roles.Count;i++){
                Card card;if(cards.TryGetValue(core.State.Roles[i],out card)&&list.Controls.GetChildIndex(card.Panel)!=i){
                    list.Controls.SetChildIndex(card.Panel,i);changed=true;
                }
            }
            if(changed)SizeCards();
        }
        void ScrollRoles(object sender,MouseEventArgs e){
            if(!roleScroll.Visible)return;
            int max=Math.Max(0,roleScroll.Maximum-roleScroll.LargeChange+1);
            roleScroll.Value=Math.Max(0,Math.Min(max,roleScroll.Value-Math.Sign(e.Delta)*roleScroll.SmallChange));
        }
        internal void RefreshPreview(){Render();}
        internal string VerifyFiveCardLayout(){
            Rebuild();PerformLayout();
            foreach(Control child in Controls){child.PerformLayout();foreach(Control section in child.Controls)section.PerformLayout();}
            SizeCards();list.PerformLayout();
            int required=cards.Values.Sum(c=>c.Panel.Height+c.Panel.Margin.Vertical)+list.Padding.Vertical;
            if(cards.Count!=5||required>list.ClientSize.Height||roleScroll.Visible)throw new InvalidOperationException("Five roles do not fit: "+required+" / "+list.ClientSize.Height);
            for(int i=0;i<core.State.Roles.Count;i++)if(list.Controls.GetChildIndex(cards[core.State.Roles[i]].Panel)!=i)throw new InvalidOperationException("Card order mismatch");
            foreach(var c in cards.Values){
                if(!list.ClientRectangle.Contains(c.Panel.Bounds))throw new InvalidOperationException("Row outside viewport");
                if(c.Name.Height<LineHeight(c.Name.Font)||c.Time.Height<LineHeight(c.Time.Font)||c.Detail.Height<LineHeight(c.Detail.Font))throw new InvalidOperationException("Text line height");
                foreach(Control control in c.Panel.Controls)if(!new Rectangle(Point.Empty,c.Panel.ClientSize).Contains(control.Bounds))throw new InvalidOperationException("Clipped row control: "+control.Text);
                if(c.Name.Right>c.Detail.Left||c.Detail.Right>c.Time.Left)throw new InvalidOperationException("Overlapping row columns");
            }
            if(summary.Bottom>summary.Parent.ClientSize.Height)throw new InvalidOperationException("Clipped header summary");
            if (summary.Width < TextRenderer.MeasureText(summary.Text, summary.Font, new Size(1000, 1000),
                TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width)
                throw new InvalidOperationException("Timer title does not fit: " + summary.Width);
            foreach (Control control in summary.Parent.Controls)
                if (!summary.Parent.ClientRectangle.Contains(control.Bounds))
                    throw new InvalidOperationException("Clipped header control: " + control.Text);
            tick.Stop();return "Five roles fit without vertical scrolling: "+required+" / "+list.ClientSize.Height+"px";
        }
        int RowLine(){
            if(cards.Count==0)return LineHeight(Font);
            var first=cards.Values.First();return Math.Max(LineHeight(first.Time.Font),Math.Max(LineHeight(first.Name.Font),LineHeight(first.Detail.Font)));
        }
        int MinimumListHeight(){return Math.Min(5,cards.Count)*(RowLine()+S(4)+S(3));}
        void EnsureFiveRolesFit(){
            if(listHost==null||cards.Count==0)return;
            PerformLayout();
            foreach(Control child in Controls)child.PerformLayout();
            int deficit=MinimumListHeight()-listHost.ClientSize.Height;
            if(deficit>0&&WindowState==FormWindowState.Normal){
                int maxHeight=Screen.FromControl(this).WorkingArea.Height;
                Height=Math.Min(maxHeight,Height+deficit);
                PerformLayout();foreach(Control child in Controls)child.PerformLayout();
            }
        }
        void SizeCards(){
            if(sizingCards||listHost==null||listHost.ClientSize.Height<=0||listHost.ClientSize.Width<=0)return;
            sizingCards=true;listHost.SuspendLayout();list.SuspendLayout();
            try{
                int available=listHost.ClientSize.Height,hostWidth=listHost.ClientSize.Width;
                int line=RowLine(),gap=S(3),minHeight=line+S(4),count=cards.Count;
                int height=Math.Max(minHeight,(available-gap*count)/Math.Max(5,count));
                int content=height*count+gap*count;
                bool scroll=content>available;
                int scrollWidth=scroll?SystemInformation.VerticalScrollBarWidth:0;
                int width=Math.Max(1,hostWidth-scrollWidth-S(1));
                list.SetBounds(0,0,hostWidth-scrollWidth,available);
                roleScroll.SetBounds(hostWidth-scrollWidth,0,scrollWidth,available);
                roleScroll.Visible=scroll;
                roleScroll.LargeChange=Math.Max(1,available);
                roleScroll.SmallChange=height+gap;
                roleScroll.Maximum=Math.Max(0,content-1);
                int max=Math.Max(0,content-available);
                int offset=scroll?Math.Min(roleScroll.Value,max):0;
                if(roleScroll.Value!=offset)roleScroll.Value=offset;
                int pad=S(7),timeWidth=Math.Min(S(65),width/3),nameWidth=Math.Min(S(116),Math.Max(S(48),width*29/100)),y=(height-line)/2;
                for(int i=0;i<core.State.Roles.Count;i++){
                    Card c;if(!cards.TryGetValue(core.State.Roles[i],out c))continue;
                    c.Panel.SetBounds(0,i*(height+gap)-offset,width,height);
                    c.Marker.SetBounds(0,S(2),S(3),Math.Max(1,height-S(4)));
                    c.Name.SetBounds(pad,y,nameWidth,line);
                    c.Detail.SetBounds(pad+nameWidth+gap,y,Math.Max(1,width-2*pad-nameWidth-timeWidth-2*gap),line);
                    c.Time.SetBounds(width-pad-timeWidth,y,timeWidth,line);
                }
            }finally{list.ResumeLayout();listHost.ResumeLayout();sizingCards=false;}
        }
        internal string VerifySettingsCollapse(){
            int expandedHeight=Height;
            ToggleSettings();PerformLayout();Application.DoEvents();
            if (!monitoringToggle.Visible) throw new InvalidOperationException("Collapsed settings hid the monitoring toggle");
            if(settingsPanel.Visible||controlsPanel.Visible||Height>=expandedHeight)throw new InvalidOperationException("Settings did not collapse");
            string result=VerifyFiveCardLayout();
            ToggleSettings();PerformLayout();Application.DoEvents();
            if(!settingsPanel.Visible||!controlsPanel.Visible)throw new InvalidOperationException("Settings did not expand");
            return "Collapsed: "+result;
        }
        internal string VerifyShortCollapse(string previewPath){
            // Simulate a previously resized small window before the user
            // collapses settings; the five rows must recover their full height.
            Size=new Size(MinimumSize.Width,Math.Max(MinimumSize.Height,S(220)));
            PerformLayout();Application.DoEvents();
            ToggleSettings();Application.DoEvents();
            if(settingsExpanded)throw new InvalidOperationException("Expected collapsed settings");
            string result=VerifyFiveCardLayout();
            using(var preview=new Bitmap(Width,Height)){
                DrawToBitmap(preview,new Rectangle(Point.Empty,preview.Size));
                preview.Save(previewPath,System.Drawing.Imaging.ImageFormat.Png);
            }
            ToggleSettings();Application.DoEvents();
            VerifyFiveCardLayout();
            return "Narrow, shortened collapse: "+result;
        }
        internal string VerifyDirectActions(string undoPreviewPath, Action<long> advanceClock) {
            var roles = core.State.Roles.ToArray();
            var role = roles[0];
            var other = roles[1];
            HandleRoleClick(role, MouseButtons.Left, Keys.None);
            long? originalStart = role.StartedAt, originalReady = role.ReadyAt;
            if (!originalReady.HasValue) throw new InvalidOperationException("Left-click did not start");
            core.Start(other);
            long? otherReady = other.ReadyAt;

            HandleRoleClick(role, MouseButtons.Right, Keys.None);
            HandleRoleClick(role, MouseButtons.Right, Keys.None);
            if (role.ReadyAt.HasValue || other.ReadyAt != otherReady || !core.State.Roles.Contains(role) || !undoClear.Visible)
                throw new InvalidOperationException("Right-click did not clear only the selected timer and offer undo");
            if (cards[role].Panel.ContextMenuStrip != null) throw new InvalidOperationException("Right-click context menu still attached");

            Size = new Size(MinimumSize.Width, S(274));
            ToggleSettings();
            VerifyFiveCardLayout();
            if (!undoClear.Visible || clearAll.Visible) throw new InvalidOperationException("Undo disappeared with the settings");
            using (var preview = new Bitmap(Width, Height)) {
                DrawToBitmap(preview, new Rectangle(Point.Empty, preview.Size));
                preview.Save(undoPreviewPath, System.Drawing.Imaging.ImageFormat.Png);
            }
            undoClear.PerformClick();
            if (role.StartedAt != originalStart || role.ReadyAt != originalReady || undoClear.Visible)
                throw new InvalidOperationException("Undo did not restore the original timer");
            ToggleSettings();
            if (settingsPanel.Contains(clearAll)) throw new InvalidOperationException("Clear-all belongs in the footer");

            clearAll.PerformClick();
            if (core.State.Roles.Any(item => item.ReadyAt.HasValue) || !undoClear.Visible)
                throw new InvalidOperationException("Clear-all did not execute immediately and offer undo");
            advanceClock(1000);
            core.Observe(role.Id, role.Name, true);
            long? newReady = role.ReadyAt;
            undoClear.PerformClick();
            if (newReady == originalReady || role.ReadyAt != newReady || other.ReadyAt != otherReady)
                throw new InvalidOperationException("Undo all overwrote a newer timer or missed a cleared timer");

            HandleRoleClick(other, MouseButtons.Right, Keys.None);
            advanceClock(10000);
            Render();
            core.UndoClear();
            if (undoClear.Visible || other.ReadyAt.HasValue) throw new InvalidOperationException("Undo did not expire");
            HandleRoleClick(role, MouseButtons.Right, Keys.Shift);
            if (core.State.Roles.Contains(role)) throw new InvalidOperationException("Shift-right did not remove");
            return "Direct record/reset/reset-all/remove and timed undo: PASS";
        }
        void ToggleSettings(){
            if(settingsPanel==null||controlsPanel==null)return;
            // Keep the actual viewport height, never use a stale footer height
            // from an earlier DPI/window size or persisted collapsed state.
            int target=Math.Max(listHost.ClientSize.Height,MinimumListHeight());
            int before=Height;
            settingsExpanded=!settingsExpanded;settingsPanel.Visible=controlsPanel.Visible=clearAll.Visible=settingsExpanded;
            settingsToggle.Text=settingsExpanded?"收起":"设置";
            PerformLayout();foreach(Control child in Controls)child.PerformLayout();
            if(WindowState==FormWindowState.Normal){
                int delta=target-listHost.ClientSize.Height;
                Height=Math.Max(MinimumSize.Height,Math.Min(Screen.FromControl(this).WorkingArea.Height,Height+delta));
                PerformLayout();foreach(Control child in Controls)child.PerformLayout();
            }
            if(!settingsExpanded)settingsHeight=Math.Max(0,before-Height);
            EnsureFiveRolesFit();SizeCards();PositionPassSwitch();
        }
        void Render(){
            undoClear.Visible = core.CanUndoClear;
            clearAll.Enabled = core.State.Roles.Any(role => role.StartedAt.HasValue || role.ReadyAt.HasValue);
            int running=0,ready=0;bool beep=false;
            foreach(var role in core.State.Roles){
                Card c;if(!cards.TryGetValue(role,out c))continue;
                int r=core.Remaining(role);if(c.Previous>0&&r==0)beep=true;c.Previous=r;if(r>0)running++;if(r==0)ready++;
                c.Name.Text=role.Name;
                c.Time.Text=r<0?"未记录":r==0?"就绪":String.Format("{0:00}:{1:00}",r/60,r%60);
                c.Time.ForeColor=r==0?Accent:r>0?Amber:Muted;
                c.Detail.Text=r<0?"":r==0?"现在可用":DateTimeOffset.FromUnixTimeMilliseconds(role.ReadyAt.Value).ToLocalTime().ToString("HH:mm:ss")+" 可用";
                c.Panel.BackColor=r<0?RowIdle:r==0?RowReady:RowRunning;
                c.Marker.BackColor=r<0?Muted:r==0?Accent:Amber;
            }
            diagnosticTip.SetToolTip(summary,String.Format("冷却时长 {0} 分钟 · 角色 {1} · 冷却中 {2} · 就绪 {3} · 拖动标题移动窗口",core.State.Duration/60,core.State.Roles.Count,running,ready));
            if(beep&&sound.Checked)SystemSounds.Asterisk.Play();
        }
        void ShowDiagnostics(){
            if (monitor == null) return;
            var answer=MessageBox.Show(DiagnosticText(latest)+"\n粗匹配："+(latest==null?"—":latest.RoughScore.ToString("P1"))+"\n标签顺序："+(latest!=null&&latest.Window.TabLabels!=null?"完整读取":"逐个确认")+"\n\n是否保存最近一次检测的游戏截图及识别区域（仅保存在本机）？","自动识别诊断",MessageBoxButtons.YesNo,MessageBoxIcon.Information);
            if(answer==DialogResult.Yes&&monitor!=null)Safe(()=>MessageBox.Show("已保存到：\n"+monitor.SaveDiagnostic(),"诊断截图"));
        }
        sealed class EscapeSwitch:Form{
            protected override bool ShowWithoutActivation{get{return true;}}
            protected override CreateParams CreateParams{get{var p=base.CreateParams;p.ExStyle|=0x08000000|0x80;return p;}}
        }
        void PositionPassSwitch(){
            if(passSwitch==null||passSwitch.IsDisposed)return;
            if(!passing||WindowState==FormWindowState.Minimized||!Visible){passSwitch.Hide();return;}
            passSwitch.Location=pass.PointToScreen(Point.Empty);
            passSwitch.Size=pass.Size;
            passSwitch.TopMost=TopMost;
            if(!passSwitch.Visible)passSwitch.Show(this);
        }
        void ShowPassSwitch(){
            if(passSwitch==null||passSwitch.IsDisposed){
                passSwitch=new EscapeSwitch{FormBorderStyle=FormBorderStyle.None,StartPosition=FormStartPosition.Manual,ShowInTaskbar=false,BackColor=Bg};
                var toggle=new OverlayCheck{Text="穿透",Appearance=Appearance.Button,Checked=true,AutoSize=false,Dock=DockStyle.Fill,BackColor=Bg,ForeColor=Ink,Font=pass.Font};
                toggle.Click+=(s,e)=>{pass.Checked=false;toggle.Checked=true;};
                passSwitch.Controls.Add(toggle);
                diagnosticTip.SetToolTip(toggle,"点击关闭鼠标穿透（其余区域仍可穿透）");
            }
            PositionPassSwitch();
        }
        void SetPass(bool enabled){if(!hotkey&&enabled){pass.Checked=false;return;}if(passing==enabled)return;passing=enabled;int s=GetWindowLong(Handle,GWL_EXSTYLE);SetWindowLong(Handle,GWL_EXSTYLE,enabled?s|WS_EX_TRANSPARENT:s&~WS_EX_TRANSPARENT);if(enabled)ShowPassSwitch();else if(passSwitch!=null)passSwitch.Hide();
            if(latest!=null)UpdateObservationStatus(latest);
            else MonitorPresentation.SetStatus(status, monitor!=null?MonitorState.Waiting:MonitorState.Paused,
                enabled?"穿透中 · Ctrl+Shift+F10 恢复":null, diagnosticTip);
        }
        void DragCaption(object sender,MouseEventArgs e){
            if(e.Button!=MouseButtons.Left||passing)return;
            ReleaseCapture();SendMessage(Handle,0x00A1,(IntPtr)2,IntPtr.Zero);
        }
        internal static int FrameHit(Point point,Size size,int border){
            bool l=point.X<border,r=point.X>=size.Width-border,t=point.Y<border,b=point.Y>=size.Height-border;
            if(t&&l)return 13;if(t&&r)return 14;if(b&&l)return 16;if(b&&r)return 17;
            if(l)return 10;if(r)return 11;if(t)return 12;if(b)return 15;return 1;
        }
        protected override bool ShowWithoutActivation{get{return testing;}}
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData) {
            if (keyData == Keys.F8 && monitoringToggle != null && monitoringToggle.Enabled && !passing) {
                if ((msg.LParam.ToInt64() & (1L << 30)) == 0) monitoringToggle.PerformClick();
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }
        protected override void WndProc(ref Message m){
            if(m.Msg==WM_HOTKEY&&m.WParam.ToInt32()==Hotkey){pass.Checked=!pass.Checked;return;}
            base.WndProc(ref m);
            if(m.Msg==0x84&&m.Result.ToInt32()==1&&!passing&&uiScale>0){
                int l=unchecked((int)m.LParam.ToInt64());var pt=PointToClient(new Point((short)(l&0xffff),(short)(l>>16)));
                m.Result=(IntPtr)FrameHit(pt,ClientSize,S(4));
            }
        }
    }
}

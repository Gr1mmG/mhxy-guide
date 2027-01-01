using System;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using MhxyTools.Monitoring;
using MhxyTools.Overlay;

namespace MhxyTools.Quiz {
    sealed class QuizForm : Form {
        internal const string Caption = "科举查题 · 梦幻工具";
        internal const int FocusSearchMessage = 0x8001;
        const int ResultLimit = 80;

        static readonly Color Background = Color.FromArgb(27, 34, 42);
        static readonly Color Header = Color.FromArgb(22, 29, 36);
        static readonly Color Ink = Color.FromArgb(228, 235, 240);
        static readonly Color Accent = Color.FromArgb(105, 202, 196);
        static readonly Color Muted = Color.FromArgb(158, 171, 185);
        static readonly Color RowIdle = Color.FromArgb(40, 49, 59);
        static readonly Color RowSelected = Color.FromArgb(31, 62, 63);
        static readonly Color ButtonBackground = Color.FromArgb(49, 61, 74);
        static readonly Color Edge = Color.FromArgb(72, 89, 105);

        readonly QuizBank bank;
        readonly MonitoringEngine engine;
        readonly TableLayoutPanel layout;
        readonly TextBox search;
        readonly ListBox results;
        readonly Panel detail;
        readonly FlowLayoutPanel detailFlow;
        readonly Label status, answer, prompt, hint;
        readonly Button copy, clear;
        readonly CheckBox listen;
        readonly ToolTip monitorTip = new ToolTip();
        readonly Timer debounce;
        readonly Font titleFont, answerFont;
        readonly float scale;
        QuizMonitor monitor;
        QuizRecognition recognized;
        int monitorGeneration;

        public QuizForm(QuizBank bank, MonitoringEngine engine) {
            this.bank = bank;
            this.engine = engine;
            Text = Caption;
            BackColor = Background;
            ForeColor = Ink;
            FormBorderStyle = FormBorderStyle.None;
            AutoScaleMode = AutoScaleMode.None;
            using (var graphics = CreateGraphics()) scale = Math.Max(1, graphics.DpiY / 96f);
            Font = new Font("Microsoft YaHei", 13f * scale, FontStyle.Regular, GraphicsUnit.Pixel);
            titleFont = new Font(Font, FontStyle.Bold);
            answerFont = new Font(Font.FontFamily, 18f * scale, FontStyle.Bold, GraphicsUnit.Pixel);
            Padding = new Padding(S(5));
            MinimumSize = new Size(S(306), S(292));
            Size = new Size(S(366), S(368));
            StartPosition = FormStartPosition.Manual;
            var work = Screen.FromPoint(Cursor.Position).WorkingArea;
            Location = new Point(Math.Max(work.Left, work.Right - Width - S(15)), Math.Max(work.Top, work.Bottom - Height - S(24)));
            TopMost = true;
            KeyPreview = true;
            DoubleBuffered = true;
            SetStyle(ControlStyles.ResizeRedraw, true);

            layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 6 };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, S(32)));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, S(44)));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, S(25)));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, S(87)));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, S(36)));
            Controls.Add(layout);

            var header = Horizontal(5);
            header.BackColor = Header;
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, S(92)));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, S(53)));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, S(33)));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, S(31)));
            var title = new Label {
                Text = "科举查题", Font = titleFont, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft,
                ForeColor = Ink, Margin = new Padding(S(8), 0, 0, 0), Cursor = Cursors.SizeAll
            };
            title.MouseDown += DragCaption;
            header.MouseDown += DragCaption;
            header.Controls.Add(title, 0, 0);
            var pin = new CheckBox {
                Text = "置顶", AccessibleName = "窗口置顶", Appearance = Appearance.Button, Checked = true,
                AutoSize = false, FlatStyle = FlatStyle.Flat, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter,
                ForeColor = Accent, BackColor = RowSelected, Margin = new Padding(0, S(2), S(4), S(2)), Cursor = Cursors.Hand
            };
            pin.FlatAppearance.BorderColor = Edge;
            pin.FlatAppearance.CheckedBackColor = RowSelected;
            pin.CheckedChanged += (sender, args) => {
                TopMost = pin.Checked;
                pin.ForeColor = pin.Checked ? Accent : Ink;
                pin.BackColor = pin.Checked ? RowSelected : ButtonBackground;
            };
            listen = new CheckBox {
                Text = "开启监听", AccessibleName = "开启科举监听", Appearance = Appearance.Button,
                AutoSize = false, FlatStyle = FlatStyle.Flat, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter,
                ForeColor = Ink, BackColor = ButtonBackground, Margin = new Padding(0, S(2), S(4), S(2)), Cursor = Cursors.Hand
            };
            listen.FlatAppearance.BorderColor = Edge;
            listen.FlatAppearance.CheckedBackColor = RowSelected;
            listen.CheckedChanged += (sender, args) => SetListening();
            MonitorPresentation.SetToggle(listen, false, monitorTip);
            header.Controls.Add(listen, 1, 0);
            header.Controls.Add(pin, 2, 0);
            header.Controls.Add(ActionButton("—", "最小化", () => WindowState = FormWindowState.Minimized), 3, 0);
            header.Controls.Add(ActionButton("×", "关闭查题", Close), 4, 0);
            layout.Controls.Add(header, 0, 0);

            var searchRow = Horizontal(2);
            searchRow.Margin = new Padding(0, S(8), 0, 0);
            searchRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            searchRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, S(53)));
            var field = new Panel {
                Dock = DockStyle.Fill, BackColor = RowIdle, Margin = new Padding(0, 0, S(5), 0),
                BorderStyle = BorderStyle.FixedSingle, Padding = new Padding(S(8), S(7), S(6), 0)
            };
            search = new TextBox {
                AccessibleName = "搜索题干或答案", Dock = DockStyle.Top, BorderStyle = BorderStyle.None,
                BackColor = RowIdle, ForeColor = Ink
            };
            search.HandleCreated += (sender, args) => SendMessage(search.Handle, 0x1501, IntPtr.Zero, "输入题干或答案");
            search.KeyDown += SearchKey;
            field.Controls.Add(search);
            searchRow.Controls.Add(field, 0, 0);
            clear = ActionButton("清空", "清空搜索", () => { search.Clear(); search.Focus(); });
            searchRow.Controls.Add(clear, 1, 0);
            layout.Controls.Add(searchRow, 0, 1);

            status = SmallLabel();
            layout.Controls.Add(status, 0, 2);
            results = new ListBox {
                AccessibleName = "查题结果", Dock = DockStyle.Fill, Margin = new Padding(0), BorderStyle = BorderStyle.None,
                BackColor = RowIdle, ForeColor = Ink, DrawMode = DrawMode.OwnerDrawFixed, ItemHeight = S(32), IntegralHeight = false
            };
            results.DrawItem += DrawResult;
            // The text positions depend on the full row width, including the right-aligned answer.
            results.ClientSizeChanged += (sender, args) => results.Invalidate();
            results.SelectedIndexChanged += (sender, args) => ShowAnswer();
            results.KeyDown += (sender, args) => {
                if (args.KeyCode != Keys.Enter) return;
                CopyAnswer();
                args.SuppressKeyPress = true;
            };
            layout.Controls.Add(results, 0, 3);

            detail = new Panel {
                AccessibleName = "选中试题的完整题干和答案", Dock = DockStyle.Fill, AutoScroll = true,
                Margin = new Padding(0, S(7), 0, 0), BackColor = Header
            };
            detailFlow = new FlowLayoutPanel {
                FlowDirection = FlowDirection.TopDown, WrapContents = false, Dock = DockStyle.Top,
                AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(S(9), S(6), S(9), S(5))
            };
            answer = new Label { AutoSize = true, Font = answerFont, ForeColor = Accent, Margin = new Padding(0, 0, 0, S(4)) };
            prompt = new Label { AutoSize = true, ForeColor = Ink, Margin = new Padding(0) };
            detailFlow.Controls.Add(answer);
            detailFlow.Controls.Add(prompt);
            detail.Controls.Add(detailFlow);
            layout.Controls.Add(detail, 0, 4);

            var footer = Horizontal(2);
            footer.Margin = new Padding(0, S(5), 0, 0);
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, S(92)));
            hint = SmallLabel();
            MonitorPresentation.SetStatus(hint, MonitorState.Paused, null, monitorTip);
            footer.Controls.Add(hint, 0, 0);
            copy = ActionButton("复制答案", "复制选中题目的答案", CopyAnswer);
            monitorTip.SetToolTip(copy, "↑↓ 选择结果，Enter 复制答案");
            footer.Controls.Add(copy, 1, 0);
            layout.Controls.Add(footer, 0, 5);

            debounce = new Timer { Interval = 120 };
            debounce.Tick += (sender, args) => { debounce.Stop(); RefreshSearch(); };
            search.TextChanged += (sender, args) => {
                debounce.Stop();
                clear.Enabled = search.TextLength > 0;
                if (search.TextLength == 0) RefreshSearch();
                else debounce.Start();
            };
            KeyDown += (sender, args) => {
                if (args.KeyCode != Keys.Escape || search.TextLength == 0) return;
                search.Clear();
                search.Focus();
                args.SuppressKeyPress = true;
            };
            Shown += (sender, args) => search.Focus();
            ClientSizeChanged += (sender, args) => AdaptToSize();
            RefreshSearch();
        }

        int S(int value) { return (int)Math.Round(value * scale); }

        static TableLayoutPanel Horizontal(int columns) {
            var row = new TableLayoutPanel { ColumnCount = columns, RowCount = 1, Dock = DockStyle.Fill, Margin = new Padding(0) };
            row.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            return row;
        }

        static Label SmallLabel() {
            return new Label {
                Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, ForeColor = Muted, Margin = new Padding(2, 0, 0, 0),
                AutoEllipsis = true
            };
        }

        Button ActionButton(string text, string accessibleName, Action click) {
            var button = new Button {
                Text = text, AccessibleName = accessibleName, FlatStyle = FlatStyle.Flat, Dock = DockStyle.Fill,
                UseVisualStyleBackColor = false, BackColor = ButtonBackground, ForeColor = Ink,
                Margin = new Padding(0, S(2), S(2), S(2)), Padding = new Padding(0), Cursor = Cursors.Hand
            };
            button.FlatAppearance.BorderColor = Edge;
            button.FlatAppearance.MouseOverBackColor = Color.FromArgb(60, 76, 91);
            button.Click += (sender, args) => click();
            return button;
        }

        void SetListening() {
            int generation = ++monitorGeneration;
            var previous = monitor;
            monitor = null;
            // A frame can still be inside OCR. Invalidate its UI updates immediately.
            if (previous != null) System.Threading.ThreadPool.QueueUserWorkItem(_ => previous.Dispose());
            recognized = null;
            MonitorPresentation.SetToggle(listen, listen.Checked, monitorTip);
            MonitorPresentation.SetStatus(hint, listen.Checked ? MonitorState.Waiting : MonitorState.Paused, null, monitorTip);
            RefreshSearch();
            if (!listen.Checked) return;
            try {
                monitor = new QuizMonitor(engine, bank, (result, state, message) => {
                    try {
                        BeginInvoke((MethodInvoker)delegate {
                            if (generation != monitorGeneration || IsDisposed) return;
                            string display = result != null && search.TextLength > 0
                                ? "已识别 · 清空搜索可查看候选" : message;
                            MonitorPresentation.SetStatus(hint, state, display, monitorTip);
                            if (Object.ReferenceEquals(recognized, result) ||
                                (recognized != null && result != null && recognized.Prompt == result.Prompt)) return;
                            recognized = result;
                            if (search.TextLength == 0) RefreshSearch();
                        });
                    } catch (InvalidOperationException) {
                        // The window handle may have been destroyed while the frame was in flight.
                    }
                });
            } catch (Exception error) {
                listen.Checked = false;
                MonitorPresentation.SetStatus(hint, MonitorState.Error, error.Message, monitorTip);
            }
        }

        void RefreshSearch() {
            bool automatic = search.TextLength == 0 && recognized != null;
            var found = automatic ? recognized.Candidates : bank.Search(search.Text);
            results.BeginUpdate();
            try {
                results.Items.Clear();
                results.Items.AddRange(found.Take(ResultLimit).ToArray());
                if (results.Items.Count > 0) results.SelectedIndex = 0;
            } finally {
                results.EndUpdate();
            }
            status.Text = automatic ? (found.Count == 0 ? "题库无匹配" : "监听候选 · " + found.Count + " 题") + " · " + recognized.Prompt :
                QuizBank.Normalize(search.Text).Length == 0
                ? "离线题库 · " + bank.Count.ToString("N0") + " 道题"
                : "匹配 " + found.Count.ToString("N0") + " 题" + (found.Count > ResultLimit ? " · 显示前 " + ResultLimit + " 题" : "");
            clear.Enabled = search.TextLength > 0;
            ShowAnswer();
        }

        void ShowAnswer() {
            var item = results.SelectedItem as Question;
            copy.Enabled = item != null;
            detail.AutoScrollPosition = Point.Empty;
            answer.Visible = item != null;
            if (item == null) {
                prompt.ForeColor = Muted;
                prompt.Text = search.TextLength > 0 ? "没有匹配的题目，试试更短的关键词。" :
                    recognized != null ? "识别题干：" + recognized.Prompt : "输入几个字即可查题。";
            } else {
                answer.Text = "答案　" + item.Answer;
                prompt.ForeColor = Ink;
                prompt.Text = item.Prompt;
            }
            AdaptToSize();
        }

        void AdaptToSize() {
            if (WindowState == FormWindowState.Minimized) return;

            int width = ClientSize.Width - Padding.Horizontal;
            int textWidth = Math.Max(S(40), width - detailFlow.Padding.Horizontal - SystemInformation.VerticalScrollBarWidth - S(2));
            var measure = new Size(textWidth, 0);
            if (prompt.MaximumSize != measure)
                answer.MaximumSize = prompt.MaximumSize = measure;

            int rowHeight = ClientSize.Height < S(340) ? S(28) : S(32);
            if (results.ItemHeight != rowHeight) results.ItemHeight = rowHeight;

            var rows = layout.RowStyles;
            int available = ClientSize.Height - Padding.Vertical - (int)(rows[0].Height + rows[1].Height + rows[2].Height + rows[5].Height);
            if (available <= 0) return;

            int detailHeight = Math.Max(S(55), detailFlow.GetPreferredSize(new Size(width, 0)).Height) + detail.Margin.Vertical;
            // Reserve two complete result rows, then give any space left by a partial row to the answer.
            int resultRows = Math.Max(2, (available - detailHeight) / rowHeight);
            int answerRowHeight = Math.Max(0, available - resultRows * rowHeight);
            if (rows[4].Height != answerRowHeight) rows[4].Height = answerRowHeight;
            layout.PerformLayout();

            int selected = results.SelectedIndex;
            int visible = Math.Max(1, results.ClientSize.Height / rowHeight);
            if (selected < 0) return;
            if (selected < results.TopIndex) results.TopIndex = selected;
            else if (selected >= results.TopIndex + visible) results.TopIndex = selected - visible + 1;
        }

        void DrawResult(object sender, DrawItemEventArgs args) {
            if (args.Index < 0 || args.Index >= results.Items.Count) return;
            var item = (Question)results.Items[args.Index];
            bool selected = (args.State & DrawItemState.Selected) != 0;
            var bounds = args.Bounds;
            using (var fill = new SolidBrush(selected ? RowSelected : RowIdle)) args.Graphics.FillRectangle(fill, bounds);
            using (var separator = new Pen(Background)) args.Graphics.DrawLine(separator, bounds.Left, bounds.Bottom - 1, bounds.Right, bounds.Bottom - 1);
            if (selected)
                using (var accent = new SolidBrush(Accent)) args.Graphics.FillRectangle(accent, bounds.Left, bounds.Top, S(3), bounds.Height - 1);
            int answerWidth = Math.Min(S(116), bounds.Width / 3);
            var questionBounds = new Rectangle(bounds.Left + S(9), bounds.Top, Math.Max(1, bounds.Width - answerWidth - S(18)), bounds.Height);
            var answerBounds = new Rectangle(bounds.Right - answerWidth - S(7), bounds.Top, answerWidth, bounds.Height);
            var flags = TextFormatFlags.EndEllipsis | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix;
            TextRenderer.DrawText(args.Graphics, item.Prompt, Font, questionBounds, Ink, flags);
            TextRenderer.DrawText(args.Graphics, item.Answer, Font, answerBounds, selected ? Ink : Muted, flags | TextFormatFlags.Right);
            if ((args.State & DrawItemState.Focus) != 0)
                ControlPaint.DrawFocusRectangle(args.Graphics, Rectangle.Inflate(bounds, -2, -2), Ink, RowSelected);
        }

        void SearchKey(object sender, KeyEventArgs args) {
            if (args.KeyCode != Keys.Up && args.KeyCode != Keys.Down && args.KeyCode != Keys.Enter) return;
            if (debounce.Enabled) { debounce.Stop(); RefreshSearch(); }
            if (args.KeyCode == Keys.Enter) CopyAnswer();
            else if (results.Items.Count > 0) {
                int offset = args.KeyCode == Keys.Down ? 1 : -1;
                results.SelectedIndex = Math.Min(results.Items.Count - 1, Math.Max(0, results.SelectedIndex + offset));
            }
            args.SuppressKeyPress = true;
        }

        void CopyAnswer() {
            if (debounce.Enabled) { debounce.Stop(); RefreshSearch(); }
            var item = results.SelectedItem as Question;
            if (item == null) return;
            try {
                Clipboard.SetText(item.Answer);
                status.Text = "已复制答案";
            } catch (ExternalException) {
                status.Text = "剪贴板正忙，请再试一次。";
            }
        }

        void DragCaption(object sender, MouseEventArgs args) {
            if (args.Button != MouseButtons.Left) return;
            ReleaseCapture();
            SendMessage(Handle, 0xA1, (IntPtr)2, IntPtr.Zero);
        }

        protected override void OnPaint(PaintEventArgs args) {
            base.OnPaint(args);
            using (var border = new Pen(Edge)) args.Graphics.DrawRectangle(border, 0, 0, ClientSize.Width - 1, ClientSize.Height - 1);
        }

        protected override void WndProc(ref Message message) {
            if (message.Msg == FocusSearchMessage && search != null) {
                if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
                Activate();
                search.Focus();
                return;
            }
            base.WndProc(ref message);
            if (message.Msg != 0x84 || message.Result.ToInt32() != 1) return;
            long coords = message.LParam.ToInt64();
            var point = PointToClient(new Point(unchecked((short)coords), unchecked((short)(coords >> 16))));
            int rim = Math.Max(4, Padding.Left);
            int row = point.Y < rim ? 0 : point.Y >= ClientSize.Height - rim ? 2 : 1;
            int column = point.X < rim ? 0 : point.X >= ClientSize.Width - rim ? 2 : 1;
            message.Result = (IntPtr)ResizeHits[row, column];
        }

        static readonly int[,] ResizeHits = { { 13, 12, 14 }, { 10, 1, 11 }, { 16, 15, 17 } };

        internal void VerifyLayout() {
            search.Text = "青铜神树";
            debounce.Stop();
            RefreshSearch();
            if (results.Items.Count == 0 || !copy.Enabled || !answer.Visible || !answer.Text.StartsWith("答案", StringComparison.Ordinal))
                throw new InvalidOperationException("开始搜索后没有显示结果和完整答案。");

            var longQuestion = results.Items.Cast<Question>().OrderByDescending(item => item.Prompt.Length).First();
            results.SelectedItem = longQuestion;
            var originalSize = Size;
            Size = new Size(MinimumSize.Width, S(480));
            Application.DoEvents();
            int tallAnswerHeight = detail.Height;
            foreach (var size in new[] { MinimumSize, new Size(S(550), MinimumSize.Height), originalSize }) {
                Size = size;
                Application.DoEvents();
                int visibleRows = results.ClientSize.Height / results.ItemHeight;
                bool selectionVisible = results.SelectedIndex >= results.TopIndex &&
                    results.SelectedIndex < results.TopIndex + visibleRows;
                var copyBounds = RectangleToClient(copy.RectangleToScreen(copy.ClientRectangle));
                if (visibleRows < 2 || detail.HorizontalScroll.Visible || results.SelectedItem != longQuestion ||
                    !selectionVisible || !ClientRectangle.Contains(layout.Bounds) || !ClientRectangle.Contains(copyBounds))
                    throw new InvalidOperationException("窗口缩放后结果、答案或底部操作没有正确排布。");
                if (size == MinimumSize && (detail.Height >= tallAnswerHeight || !detail.VerticalScroll.Visible))
                    throw new InvalidOperationException("长题干缩到最小窗口后无法正确滚动。");
            }

            Width = S(720);
            Application.DoEvents();
            ValidateRect(results.Handle, IntPtr.Zero);
            Width = originalSize.Width;
            UpdateRect dirty;
            if (!GetUpdateRect(results.Handle, out dirty, false) || dirty.Left != 0 || dirty.Top != 0 ||
                dirty.Right < results.ClientSize.Width || dirty.Bottom < results.ClientSize.Height)
                throw new InvalidOperationException("缩窄窗口后，结果列表没有整区重绘。");

            search.Text = "三星堆";
            debounce.Stop();
            RefreshSearch();
        }

        internal QuizRecognition VerifyListening() {
            search.Text = "三星堆";
            debounce.Stop();
            RefreshSearch();
            int manualCount = results.Items.Count;
            listen.Checked = true;
            if (monitor == null) throw new InvalidOperationException(hint.Text);
            var deadline = Stopwatch.StartNew();
            while (recognized == null && deadline.ElapsedMilliseconds < 8000) {
                Application.DoEvents();
                System.Threading.Thread.Sleep(20);
            }
            if (recognized == null) throw new InvalidOperationException("未收到已确认的科举题干：" + hint.Text);
            if (search.Text != "三星堆" || results.Items.Count != manualCount)
                throw new InvalidOperationException("自动监听覆盖了手动搜索。");
            var result = recognized;
            search.Clear();
            if (results.Items.Count != result.Candidates.Count ||
                (result.Candidates.Count > 0 && !Object.ReferenceEquals(results.SelectedItem, result.Candidates[0])))
                throw new InvalidOperationException("监听候选没有显示在查题列表。");
            listen.Checked = false;
            if (results.Items.Count != 0) throw new InvalidOperationException("停止监听后残留旧结果。");
            return result;
        }

        protected override void Dispose(bool disposing) {
            if (disposing) {
                monitorGeneration++;
                if (monitor != null) monitor.Dispose();
                if (debounce != null) debounce.Dispose();
                if (titleFont != null) titleFont.Dispose();
                if (answerFont != null) answerFont.Dispose();
                monitorTip.Dispose();
            }
            base.Dispose(disposing);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData) {
            if (keyData == Keys.F8 && listen != null && listen.Enabled) {
                if ((msg.LParam.ToInt64() & (1L << 30)) == 0) listen.Checked = !listen.Checked;
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        [DllImport("user32.dll")] static extern bool ReleaseCapture();
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr hwnd, int message, IntPtr wparam, IntPtr lparam);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SendMessage(IntPtr hwnd, int message, IntPtr wparam, string text);

        [StructLayout(LayoutKind.Sequential)]
        struct UpdateRect { public int Left, Top, Right, Bottom; }
        [DllImport("user32.dll")] static extern bool GetUpdateRect(IntPtr hwnd, out UpdateRect rect, bool erase);
        [DllImport("user32.dll")] static extern bool ValidateRect(IntPtr hwnd, IntPtr rect);
    }
}

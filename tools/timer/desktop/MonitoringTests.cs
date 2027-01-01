using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using MhxyTools.Monitoring;
using GameWindow = MhxyTools.Monitoring.WindowCapture.GameWindow;

namespace MhxyTools.Timer {
    internal static class MonitoringTests {
        public static void VerifySharedSampling() {
            var source = new TestWindowSource();
            using (var engine = new MonitoringEngine(source))
            using (var shared = new ManualResetEventSlim())
            using (var resumed = new ManualResetEventSlim()) {
                int fastSamples = 0, slowSamples = 0;
                bool sameFrame = false;
                MonitoringFrame firstFastFrame = null;
                using (engine.Subscribe(frame => frame.Status.RoleId, (frame, id) => {
                    if (Interlocked.Increment(ref fastSamples) == 1) firstFastFrame = frame;
                    return 40;
                }))
                using (engine.Subscribe(frame => frame.Status.RoleId, (frame, id) => {
                    if (Interlocked.Increment(ref slowSamples) == 1) {
                        sameFrame = ReferenceEquals(firstFastFrame, frame) && source.Captures == 1;
                        firstFastFrame = null;
                    }
                    if (slowSamples == 3) shared.Set();
                    return 160;
                })) {
                    source.ActiveRole = 1;
                    Wait(shared, "Both subscriptions should receive frames");
                    if (!sameFrame || fastSamples <= slowSamples)
                        throw new InvalidOperationException("Subscriptions must share the same capture and sample at their own rates");
                }

                Thread.Sleep(80);
                int idleCaptures = source.Captures;
                Thread.Sleep(200);
                if (source.Captures != idleCaptures)
                    throw new InvalidOperationException("Capture kept running without subscriptions");

                using (engine.Subscribe(frame => frame.Status.RoleId, (frame, id) => {
                    resumed.Set();
                    return 100;
                })) Wait(resumed, "Sampling should resume after the idle engine is reused");
            }
        }

        public static void VerifyRoleChangeAndUnsubscribe() {
            var source = new TestWindowSource();
            using (var engine = new MonitoringEngine(source))
            using (var validResult = new ManualResetEventSlim())
            using (var continued = new ManualResetEventSlim()) {
                int staleResults = 0, peerSamples = 0, activeSamples = 0;
                using (engine.Subscribe(frame => {
                    source.ActiveRole = 2;
                    return frame.Status.RoleId;
                }, (frame, id) => {
                    Interlocked.Increment(ref activeSamples);
                    if (id == "game:测试区:1") Interlocked.Increment(ref staleResults);
                    if (id == "game:测试区:2" && peerSamples > 0) continued.Set();
                    return 50;
                })) {
                    int oldCount;
                    using (engine.Subscribe(frame => frame.Status.RoleId, (frame, id) => {
                        if (id == "game:测试区:1") Interlocked.Increment(ref staleResults);
                        Interlocked.Increment(ref peerSamples);
                        if (id == "game:测试区:2") validResult.Set();
                        return 50;
                    })) {
                        source.ActiveRole = 1;
                        Wait(validResult, "Only the role confirmed after switching should be published");
                    }
                    oldCount = activeSamples;
                    int removedCount = peerSamples;
                    continued.Reset();
                    Wait(continued, "Removing the second subscriber should leave the first running");
                    if (staleResults != 0 || removedCount == 0 || peerSamples != removedCount || activeSamples <= oldCount)
                        throw new InvalidOperationException("Stale result or callback from a removed subscription");
                }
            }
        }

        public static void VerifyMonitoringToggle(IDictionary<string, Bitmap> templates, string directory) {
            var template = templates["652x543"];
            string stateFile = Path.Combine(directory, "automatic-timer.json");
            if (!new TimerCore(stateFile).State.MonitoringEnabled)
                throw new InvalidOperationException("Monitoring should default to enabled");
            File.WriteAllText(stateFile, "{\"Duration\":1500,\"Roles\":[]}");
            var core = new TimerCore(stateFile, () => 100000);

            using (var frame = new Bitmap(652, 543, PixelFormat.Format24bppRgb)) {
                using (var graphics = Graphics.FromImage(frame)) {
                    graphics.Clear(Color.FromArgb(38, 51, 42));
                    graphics.DrawImageUnscaled(template, 42, 284);
                }
                Func<Bitmap> capture = () => frame.Clone(new Rectangle(Point.Empty, frame.Size), PixelFormat.Format24bppRgb);
                var source = new TestWindowSource { ActiveRole = 1, CaptureImage = capture };
                using (var engine = new MonitoringEngine(source)) {
                    long deadline;
                    using (var form = new TimerForm(core, engine, templates, true)) {
                        ShowOffscreen(form);
                        var toggle = (Button)form.Controls.Find("monitoringToggle", true).Single();
                        if (toggle.Text != "暂停监听")
                            throw new InvalidOperationException("Old preferences should open with monitoring enabled");
                        WaitFor(() => core.State.Roles.Any(role => role.Id == "game:测试区:1" && role.ReadyAt.HasValue),
                            "The first window should start the timer from shared capture");
                        deadline = core.State.Roles.Single().ReadyAt.Value;
                        toggle.PerformClick();
                        if (toggle.Text != "开启监听" || new TimerCore(stateFile).State.MonitoringEnabled)
                            throw new InvalidOperationException("Turning monitoring off should persist immediately");
                        AssertIdle(source);
                        form.Close();
                    }

                    var reopened = new TimerCore(stateFile, () => 100000);
                    using (var secondCapture = new ManualResetEventSlim())
                    using (var allowCapture = new ManualResetEventSlim())
                    using (var form = new TimerForm(reopened, engine, templates, true)) {
                        source.ActiveRole = 2;
                        ShowOffscreen(form);
                        var toggle = (Button)form.Controls.Find("monitoringToggle", true).Single();
                        var status = form.Controls.Find("monitoringStatus", true).Single();
                        AssertIdle(source);
                        if (status.Text != "监听已暂停" || toggle.Text != "开启监听"
                            || reopened.State.Roles.Single().ReadyAt != deadline)
                            throw new InvalidOperationException("The reopened window should stay paused and preserve the running timer");

                        int second = source.Captures + 2;
                        source.CaptureImage = () => {
                            if (source.Captures == second) {
                                secondCapture.Set();
                                if (!allowCapture.Wait(5000)) return null;
                            }
                            return capture();
                        };
                        try {
                            toggle.PerformClick();
                            WaitFor(() => secondCapture.IsSet, "Re-enabling should take fresh samples");
                            if (reopened.State.Roles.Any(role => role.Id == "game:测试区:2" && role.ReadyAt.HasValue))
                                throw new InvalidOperationException("One new sample should not start the timer");
                            allowCapture.Set();
                            WaitFor(() => reopened.State.Roles.Any(role => role.Id == "game:测试区:2" && role.ReadyAt.HasValue),
                                "The second matching sample should start the timer");
                            if (toggle.Text != "暂停监听" || !new TimerCore(stateFile).State.MonitoringEnabled
                                || reopened.State.Roles.Single(role => role.Id == "game:测试区:1").ReadyAt != deadline)
                                throw new InvalidOperationException("Re-enabling should persist and preserve the first timer");
                        } finally { allowCapture.Set(); }
                        form.Close();
                        AssertIdle(source);
                    }
                }
            }
        }

        static void ShowOffscreen(Form form) {
            form.ShowInTaskbar = false;
            form.Opacity = 0;
            form.Location = new Point(Screen.PrimaryScreen.Bounds.Right + 5000, Screen.PrimaryScreen.Bounds.Bottom + 5000);
            form.Show();
            Application.DoEvents();
        }

        static void AssertIdle(TestWindowSource source) {
            // Allow an already-started capture to return to the engine.
            Thread.Sleep(80);
            int before = source.Captures;
            var watch = Stopwatch.StartNew();
            while (watch.ElapsedMilliseconds < 350) {
                Application.DoEvents();
                if (source.Captures != before) throw new InvalidOperationException("Capture continued after stopping");
                Thread.Sleep(10);
            }
        }

        static void WaitFor(Func<bool> condition, string message) {
            var watch = Stopwatch.StartNew();
            do {
                Application.DoEvents();
                if (condition()) return;
                Thread.Sleep(10);
            } while (watch.ElapsedMilliseconds < 5000);
            throw new TimeoutException(message);
        }

        static void Wait(ManualResetEventSlim signal, string message) {
            if (!signal.Wait(5000)) throw new TimeoutException(message);
        }

        sealed class TestWindowSource : IGameWindowSource {
            static readonly IntPtr Handle = (IntPtr)1;
            int captures;
            public volatile int ActiveRole;
            public Func<Bitmap> CaptureImage = () => new Bitmap(652, 543, PixelFormat.Format24bppRgb);
            public int Captures { get { return Volatile.Read(ref captures); } }

            public GameWindow Describe(IntPtr handle) {
                int role = ActiveRole;
                if (handle != Handle || role == 0) return null;
                return new GameWindow {
                    Handle = Handle, Title = "梦幻西游 ONLINE - (测试区 - 角色" + role + "[" + role + "])",
                    Tab = role - 1, TabCount = 2, Width = 652, Height = 543, Area = 652 * 543
                };
            }

            public GameWindow[] FindGames() {
                var game = Describe(Handle);
                return game == null ? new GameWindow[0] : new[] { game };
            }

            public bool InFront(IntPtr handle) { return true; }
            public Bitmap CaptureForeground(IntPtr handle) { return Capture(handle); }

            public Bitmap Capture(IntPtr handle) {
                Interlocked.Increment(ref captures);
                return CaptureImage();
            }
        }
    }
}

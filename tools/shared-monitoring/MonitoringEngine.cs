using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;

namespace MhxyTools.Monitoring {
    public sealed class MonitoringEngine : IDisposable {
        readonly object sync = new object();
        readonly List<Subscription> subscriptions = new List<Subscription>();
        readonly IGameWindowSource source;
        Thread worker;
        bool disposed;
        int revision, session;

        public MonitoringEngine() : this(new WindowCapture()) { }

        internal MonitoringEngine(IGameWindowSource source) { this.source = source; }

        public static void InitializeDpiAwareness() { WindowCapture.Init(); }

        // Analyze may be discarded if the role changes during recognition.
        // Publish receives only verified results and returns the next interval in milliseconds.
        // All callbacks run on the capture thread. Dispatch UI work asynchronously.
        public IDisposable Subscribe<T>(Func<MonitoringFrame, T> analyze,
            Func<MonitoringFrame, T, int> publish, Action<MonitoringStatus> status = null,
            Action reset = null) {
            if (analyze == null) throw new ArgumentNullException("analyze");
            if (publish == null) throw new ArgumentNullException("publish");
            var subscription = new Subscription(this, frame => {
                T result = analyze(frame);
                return () => publish(frame, result);
            }, status, reset);

            lock (sync) {
                if (disposed) throw new ObjectDisposedException("MonitoringEngine");
                subscriptions.Add(subscription);
                revision++;
                if (worker == null) {
                    worker = new Thread(Run) { IsBackground = true, Name = "MHXY window monitoring" };
                    worker.Start();
                }
                Monitor.PulseAll(sync);
            }
            return subscription;
        }

        void Remove(Subscription subscription) {
            lock (sync) {
                if (!subscriptions.Remove(subscription)) return;
                if (subscriptions.Count == 0) session++;
                revision++;
                Monitor.PulseAll(sync);
            }
        }

        void Run() {
            var clock = Stopwatch.StartNew();
            var tracker = new WindowTracker(source);
            var metrics = new CaptureMetrics();
            int previousSession = 0;
            while (true) {
                Subscription[] current;
                int currentRevision;
                lock (sync) {
                    while (!disposed && subscriptions.Count == 0) Monitor.Wait(sync);
                    if (disposed) return;
                    if (session != previousSession) {
                        tracker = new WindowTracker(source);
                        metrics = new CaptureMetrics();
                        previousSession = session;
                    }
                    current = subscriptions.ToArray();
                    currentRevision = revision;
                }

                long start = clock.ElapsedMilliseconds;
                int delay;
                try {
                    delay = Poll(tracker, current, metrics, clock, start);
                } catch (Exception error) {
                    tracker.Invalidate();
                    Report(current, new MonitoringStatus { Message = "监控异常：" + error.Message, IsFaulted = true }, true);
                    delay = 1200;
                }

                long remaining = start + delay - clock.ElapsedMilliseconds;
                lock (sync) {
                    if (!disposed && revision == currentRevision && remaining > 0)
                        Monitor.Wait(sync, (int)remaining);
                }
            }
        }

        int Poll(WindowTracker tracker, Subscription[] current, CaptureMetrics metrics, Stopwatch clock, long start) {
            WindowCapture.GameWindow game;
            bool changed;
            int delay;
            var status = tracker.Poll(start, out game, out changed, out delay);
            if (changed) foreach (var subscription in current) subscription.Reset(status);
            metrics.Update(status, start);
            if (status.RoleId == null) {
                Report(current, status, false);
                return delay;
            }

            var due = current.Where(subscription => subscription.IsDue(start)).ToArray();
            if (due.Length > 0) {
                using (var screen = status.Background ? null : source.CaptureForeground(game.Handle))
                using (var window = screen == null ? source.Capture(game.Handle) : null) {
                    var image = screen ?? window;
                    if (image == null) {
                        status.Message = "游戏截图失败：" + status.RoleName;
                        status.IsFaulted = true;
                        Report(current, status, true);
                        return 500;
                    }

                    var frame = new MonitoringFrame(status, image, screen != null);
                    if (!WindowCapture.SameSnapshot(game, source.Describe(game.Handle)))
                        return Discard(tracker, current, status);

                    var results = new List<Action>(due.Length);
                    foreach (var subscription in due) {
                        var publish = subscription.Prepare(frame, start);
                        if (publish != null) results.Add(publish);
                    }
                    metrics.Record(clock.ElapsedMilliseconds - start);
                    if (!WindowCapture.SameSnapshot(game, source.Describe(game.Handle)))
                        return Discard(tracker, current, status);

                    foreach (var publish in results) publish();
                }
            }

            // Keep checking window identity even when subscribers request slower sampling.
            foreach (var subscription in current) delay = Math.Min(delay, subscription.DelayAfter(start));
            return delay;
        }

        static int Discard(WindowTracker tracker, Subscription[] current, MonitoringStatus status) {
            tracker.Invalidate();
            var rejected = status.WithMessage("角色或窗口变化，已忽略本帧", false);
            rejected.RoleId = rejected.RoleName = null;
            rejected.TabLabels = null;
            Report(current, rejected, true);
            return status.Background ? 100 : 30;
        }

        static void Report(Subscription[] current, MonitoringStatus status, bool reset) {
            foreach (var subscription in current) {
                if (reset) subscription.Reset(status);
                subscription.Notify(status);
            }
        }

        public void Dispose() {
            Subscription[] current;
            lock (sync) {
                if (disposed) return;
                disposed = true;
                current = subscriptions.ToArray();
                subscriptions.Clear();
                Monitor.PulseAll(sync);
            }
            foreach (var subscription in current) subscription.Dispose();
            if (worker != null && worker != Thread.CurrentThread) worker.Join(2000);
        }

        sealed class Subscription : IDisposable {
            readonly MonitoringEngine engine;
            readonly Func<MonitoringFrame, Func<int>> analyze;
            readonly Action<MonitoringStatus> status;
            readonly Action reset;
            readonly object sync = new object();
            volatile bool removed;
            long nextSample;

            public Subscription(MonitoringEngine engine, Func<MonitoringFrame, Func<int>> analyze,
                Action<MonitoringStatus> status, Action reset) {
                this.engine = engine;
                this.analyze = analyze;
                this.status = status;
                this.reset = reset;
            }

            public bool IsDue(long now) { return !removed && now >= nextSample; }

            public int DelayAfter(long now) {
                return removed ? Int32.MaxValue : (int)Math.Max(1, nextSample - now);
            }

            public Action Prepare(MonitoringFrame frame, long now) {
                lock (sync) {
                    if (removed) return null;
                    try {
                        var publish = analyze(frame);
                        return () => Publish(publish, frame.Status, now);
                    } catch (Exception error) {
                        Fail(frame.Status, now, error);
                        return null;
                    }
                }
            }

            void Publish(Func<int> publish, MonitoringStatus latest, long now) {
                lock (sync) {
                    if (removed) return;
                    try {
                        nextSample = now + Math.Max(1, publish());
                    } catch (Exception error) {
                        Fail(latest, now, error);
                    }
                }
            }

            void Fail(MonitoringStatus latest, long now, Exception error) {
                nextSample = now + 1200;
                TryReset();
                // No result was accepted for this subscriber in the current cycle.
                var failure = latest.WithMessage("识别异常：" + error.Message, true);
                failure.RoleId = failure.RoleName = null;
                Notify(failure);
            }

            public void Reset(MonitoringStatus latest) {
                lock (sync) {
                    if (removed) return;
                    nextSample = 0;
                    var error = TryReset();
                    if (error != null) Notify(latest.WithMessage("识别重置异常：" + error.Message, true));
                }
            }

            Exception TryReset() {
                if (reset == null) return null;
                try {
                    reset();
                    return null;
                } catch (Exception error) {
                    return error;
                }
            }

            public void Notify(MonitoringStatus latest) {
                lock (sync) {
                    if (removed || status == null) return;
                    try { status(latest); }
                    catch (Exception error) { Trace.TraceError(error.ToString()); }
                }
            }

            public void Dispose() {
                lock (sync) removed = true;
                engine.Remove(this);
            }
        }

        sealed class CaptureMetrics {
            int frames;
            long cost, startedAt;
            double fps, costMs;

            public void Record(long elapsed) {
                frames++;
                cost += elapsed;
            }

            public void Update(MonitoringStatus status, long now) {
                if (now - startedAt >= 2000) {
                    fps = frames * 1000.0 / (now - startedAt);
                    costMs = cost / (double)Math.Max(1, frames);
                    frames = 0;
                    cost = 0;
                    startedAt = now;
                }
                status.Fps = fps;
                status.CostMs = costMs;
            }
        }
    }
}

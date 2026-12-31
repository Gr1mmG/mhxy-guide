using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using MhxyTools.Monitoring;

namespace MhxyTools.Timer {
    internal sealed class Observation {
        public MonitoringStatus Window;
        public string Status, Mode;
        public double? Score;
        public double RoughScore;
        public bool Triggered, Reused;
    }

    internal sealed class DetectionGate {
        int hits, misses;
        bool latched;

        public void ResetConfirmation() { hits = misses = 0; }

        public bool Sample(bool matched) {
            if (!matched) {
                hits = 0;
                if (++misses >= 2) latched = false;
                return false;
            }
            misses = 0;
            if (hits < 2) hits++;
            if (hits < 2 || latched) return false;
            latched = true;
            return true;
        }
    }

    internal sealed class TreasureBoxMonitor : IDisposable {
        readonly TreasureBoxMatcher.Matcher matcher;
        readonly Action<Observation> publish;
        readonly IDisposable subscription;
        readonly Dictionary<string, DetectionGate> gates = new Dictionary<string, DetectionGate>();
        readonly Stopwatch clock = Stopwatch.StartNew();
        readonly object diagnosticLock = new object();
        DetectionGate currentGate;
        Bitmap diagnosticFrame;
        Rectangle diagnosticRegion;
        long lastCapture = -10000, lastPublished = -10000;

        public TreasureBoxMonitor(MonitoringEngine engine, IDictionary<string, Bitmap> templates,
            Action<Observation> publish) {
            this.publish = publish;
            matcher = new TreasureBoxMatcher.Matcher(templates);
            subscription = engine.Subscribe(frame => matcher.Analyze(frame.Image), Accept, ReportStatus, Reset);
        }

        int Accept(MonitoringFrame frame, TreasureBoxMatcher.MatchResult result) {
            var window = frame.Status;
            if (!gates.TryGetValue(window.RoleId, out currentGate)) {
                currentGate = new DetectionGate();
                gates.Add(window.RoleId, currentGate);
            }
            if (result.Empty) {
                currentGate.ResetConfirmation();
                Report(new Observation { Window = window, Status = "截图区域为空：" + window.RoleName });
                return 500;
            }

            bool matched = result.Score >= .72;
            if (clock.ElapsedMilliseconds - lastCapture >= 750 || matched) {
                lock (diagnosticLock) {
                    var copy = new Bitmap(frame.Image);
                    if (diagnosticFrame != null) diagnosticFrame.Dispose();
                    diagnosticFrame = copy;
                    diagnosticRegion = result.Region;
                    lastCapture = clock.ElapsedMilliseconds;
                }
            }
            Report(new Observation {
                Window = window, Status = window.Message, Score = result.Score,
                RoughScore = result.RoughScore, Mode = frame.CaptureMode + " / " + result.Mode,
                Reused = result.Reused, Triggered = currentGate.Sample(matched)
            });
            return matched && !window.Background ? 30 : 100;
        }

        void Reset() {
            matcher.Reset();
            if (currentGate != null) currentGate.ResetConfirmation();
            currentGate = null;
        }

        void ReportStatus(MonitoringStatus window) {
            Report(new Observation { Window = window, Status = window.Message });
        }

        void Report(Observation observation) {
            long now = clock.ElapsedMilliseconds;
            if (!observation.Triggered && now - lastPublished < 500) return;
            lastPublished = now;
            publish(observation);
        }

        public string SaveDiagnostic() {
            lock (diagnosticLock) {
                if (diagnosticFrame == null) throw new InvalidOperationException("还没有可保存的游戏截图。");
                string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "MhxyTools", "Timer", "diagnostics");
                Directory.CreateDirectory(folder);
                diagnosticFrame.Save(Path.Combine(folder, "frame.png"), ImageFormat.Png);
                if (diagnosticRegion.Width > 0 && diagnosticRegion.Height > 0)
                    using (var cropped = diagnosticFrame.Clone(diagnosticRegion, PixelFormat.Format24bppRgb))
                        cropped.Save(Path.Combine(folder, "region.png"), ImageFormat.Png);
                return folder;
            }
        }

        public void Dispose() {
            subscription.Dispose();
            lock (diagnosticLock) {
                if (diagnosticFrame != null) diagnosticFrame.Dispose();
                diagnosticFrame = null;
            }
        }
    }
}

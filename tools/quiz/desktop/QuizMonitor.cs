using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using MhxyTools.Monitoring;
using MhxyTools.Ocr;
using MhxyTools.Overlay;

namespace MhxyTools.Quiz {
    sealed class QuizRecognition {
        internal readonly string Prompt;
        internal readonly List<Question> Candidates;
        internal QuizRecognition(string prompt, List<Question> candidates) {
            Prompt = prompt;
            Candidates = candidates;
        }
    }

    sealed class QuizMonitor : IDisposable {
        readonly QuizBank bank;
        readonly WindowsTextReader ocr;
        readonly IDisposable subscription;
        ulong fingerprint;
        bool haveImage;
        QuizRecognition previous;
        string pending;

        internal QuizMonitor(MonitoringEngine engine, QuizBank bank,
            Action<QuizRecognition, MonitorState, string> update) {
            this.bank = bank;
            ocr = new WindowsTextReader();
            subscription = engine.Subscribe(frame => Analyze(frame.Image), (frame, found) => {
                string key = found == null ? null : QuizBank.Normalize(found.Prompt);
                bool confirmed = key != null && key == pending;
                pending = key;
                update(confirmed ? found : null, MonitorState.Active, confirmed ? "已识别科举题干" :
                    key == null ? "等待科举题目" : "正在确认题干");
                return 600;
            }, status => update(null, status.IsFaulted ? MonitorState.Error : MonitorState.Waiting,
                status.Message == "未找到游戏窗口" ? null : status.Message), () => {
                Reset();
            });
        }

        QuizRecognition Analyze(Bitmap frame) {
            ulong current;
            using (var prompt = QuizOcr.PreparePrompt(frame, out current)) {
                if (prompt == null) {
                    haveImage = false;
                    previous = null;
                    return null;
                }
                if (haveImage && fingerprint == current) return previous;
                previous = RecognizePrompt(prompt, ocr, bank);
                fingerprint = current;
                haveImage = true;
                return previous;
            }
        }

        static QuizRecognition RecognizePrompt(Bitmap prompt, WindowsTextReader ocr, QuizBank bank) {
            string text = ocr.Read(prompt).Replace("\n", String.Empty);
            int length = QuizBank.Normalize(text).Length;
            return length < 5 || length > 128 ? null
                : new QuizRecognition(text, bank.MatchRecognizedPrompt(text));
        }

        void Reset() {
            haveImage = false;
            previous = null;
            pending = null;
        }

        public void Dispose() { subscription.Dispose(); }
    }

    sealed class QuizOcr {
        internal static Bitmap PreparePrompt(Bitmap frame, out ulong fingerprint) {
            fingerprint = 0;
            var rect = new Rectangle(Point.Empty, frame.Size);
            var data = frame.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
            try {
                int stride = Math.Abs(data.Stride);
                var image = new byte[stride * rect.Height];
                for (int y = 0; y < rect.Height; y++)
                    Marshal.Copy(IntPtr.Add(data.Scan0, y * data.Stride), image, y * stride, stride);
                Rectangle bar = FindDialogBar(image, stride, rect.Width, rect.Height);
                if (bar.IsEmpty || !HasAnswerOptions(image, stride, rect.Height, bar)) return null;

                int inset = Math.Max(8, bar.Width / 38);
                int top = bar.Bottom + Math.Max(2, bar.Width / 180);
                int height = Math.Min(rect.Height - top, Math.Max(30, bar.Width / 10));
                int width = bar.Width - 2 * inset;
                if (height < 18) return null;
                var crop = new Bitmap(width + 12, height + 12, PixelFormat.Format24bppRgb);
                bool keep = false;
                try {
                    var cropData = crop.LockBits(new Rectangle(Point.Empty, crop.Size), ImageLockMode.WriteOnly,
                        PixelFormat.Format24bppRgb);
                    try {
                        int cropStride = Math.Abs(cropData.Stride);
                        var row = new byte[cropStride];
                        ulong hash = unchecked(14695981039346656037UL ^ (uint)width);
                        int ink = 0;
                        for (int y = 0; y < crop.Height; y++) {
                            for (int i = 0; i < row.Length; i++) row[i] = 255;
                            if (y >= 6 && y < height + 6) {
                                int start = (top + y - 6) * stride + (bar.Left + inset) * 3;
                                int bright = 0;
                                for (int x = 0; x < width; x++) {
                                    int offset = start + x * 3;
                                    int light = NeutralLight(image, offset);
                                    if (light > 95) bright++;
                                    byte value = (byte)(255 - Math.Max(0, Math.Min(255, (light - 53) * 2)));
                                    int dest = (x + 6) * 3;
                                    row[dest] = row[dest + 1] = row[dest + 2] = value;
                                }
                                // The frame border can cross the crop. Ignore full-width bright rules.
                                if (bright > width / 2) {
                                    for (int i = 0; i < row.Length; i++) row[i] = 255;
                                } else {
                                    ink += bright;
                                    for (int x = 6; x < width + 6; x++)
                                        hash = unchecked((hash ^ row[x * 3]) * 1099511628211UL);
                                }
                            }
                            Marshal.Copy(row, 0, IntPtr.Add(cropData.Scan0, y * cropData.Stride), row.Length);
                        }
                        if (ink < 24) return null;
                        fingerprint = hash;
                    } finally { crop.UnlockBits(cropData); }
                    keep = true;
                    return crop;
                } finally { if (!keep) crop.Dispose(); }
            } finally { frame.UnlockBits(data); }
        }

        static int NeutralLight(byte[] pixels, int offset) {
            int red = pixels[offset + 2], green = pixels[offset + 1], blue = pixels[offset];
            int min = Math.Min(red, Math.Min(green, blue));
            int max = Math.Max(red, Math.Max(green, blue));
            // The question is pale, whereas the selectable answers in this dialog are colored.
            return max - min <= 72 ? min : 0;
        }

        static Rectangle FindDialogBar(byte[] pixels, int stride, int width, int height) {
            var best = Rectangle.Empty;
            var run = Rectangle.Empty;
            int step = Math.Max(2, width / 250);
            int minWidth = Math.Max(175, width * 38 / 100);
            for (int y = height / 3; y < height * 88 / 100; y += 2) {
                int first = -1, last = -1, rowLeft = 0, rowRight = 0;
                for (int x = 0; x < width; x += step) {
                    int offset = y * stride + x * 3;
                    int blue = pixels[offset], green = pixels[offset + 1], red = pixels[offset + 2];
                    if (blue < 58 || blue > 180 || blue - green < 18 || green < 25 || blue - red < 28) continue;
                    if (first == -1 || x - last > step * 5) first = x;
                    last = x;
                    if (last - first > rowRight - rowLeft) { rowLeft = first; rowRight = last; }
                }

                if (rowRight - rowLeft >= minWidth) {
                    if (!run.IsEmpty && y - run.Bottom <= 4 &&
                        Math.Abs(rowLeft - run.Left) < 25 && Math.Abs(rowRight - run.Right) < 25) {
                        run = Rectangle.FromLTRB(Math.Max(rowLeft, run.Left), run.Top,
                            Math.Min(rowRight, run.Right), y + 2);
                    } else {
                        run = Rectangle.FromLTRB(rowLeft, y, rowRight, y + 2);
                    }
                    if (run.Height >= 8 && run.Height <= 44 && run.Width > minWidth &&
                        (best.IsEmpty || run.Width > best.Width + 18 ||
                        (Math.Abs(run.Width - best.Width) <= 18 && run.Bottom > best.Bottom)) &&
                        DarkPanelBelow(pixels, stride, height, run)) best = run;
                }
            }
            return best;
        }

        static bool DarkPanelBelow(byte[] pixels, int stride, int height, Rectangle bar) {
            int dark = 0, samples = 0;
            int end = Math.Min(height, bar.Bottom + 41);
            for (int y = bar.Bottom + 24; y < end; y += 4) {
                for (int x = bar.Left + bar.Width / 3; x < bar.Right - 12; x += 13) {
                    int i = y * stride + x * 3;
                    if (pixels[i] < 110 && pixels[i + 1] < 90 && pixels[i + 2] < 85) dark++;
                    samples++;
                }
            }
            return samples > 0 && dark * 5 >= samples * 4;
        }

        static bool HasAnswerOptions(byte[] pixels, int stride, int height, Rectangle bar) {
            int top = bar.Bottom + Math.Max(18, bar.Width / 32);
            int end = Math.Min(height, bar.Bottom + Math.Max(75, bar.Width / 5));
            int first = -1;
            for (int y = top; y < end; y += 2) {
                int redInk = 0;
                for (int x = bar.Left + 8; x < bar.Left + bar.Width / 3; x += 2) {
                    int offset = y * stride + x * 3;
                    int red = pixels[offset + 2];
                    if (red > 140 && red - pixels[offset + 1] > 90 && red - pixels[offset] > 90) redInk++;
                }
                if (redInk < 5) continue;
                if (first < 0) first = y;
                if (y - first >= 14) return true;
            }
            return false;
        }

    }
}

using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Text;
using MhxyTools.Monitoring;
using MhxyTools.Ocr;

namespace MhxyTools.GuideTracker {
    static class Program {
        static int Main(string[] args) {
            Console.OutputEncoding = new UTF8Encoding(false);
            try {
                var reader = new WindowsTextReader();
                if (args.Length == 2 && args[0] == "--inspect") {
                    using (var bitmap = new Bitmap(args[1])) Console.WriteLine(ReadTracker(reader, bitmap));
                    return 0;
                }
                if (args.Length != 0) return 2;

                MonitoringEngine.InitializeDpiAwareness();
                using (var engine = new MonitoringEngine())
                using (engine.Subscribe(frame => ReadTracker(reader, frame.Image), (frame, text) => {
                    Send("frame", frame.Status.RoleId + "\n" + text);
                    return 900;
                }, status => Send(status.IsFaulted ? "issue" : "status", status.Message))) {
                    // The launcher owns this pipe. Closing it stops the capture worker.
                    while (Console.In.ReadLine() != null) {}
                }
                return 0;
            } catch (Exception error) {
                Send("error", error.Message);
                return 1;
            }
        }

        static string ReadTracker(WindowsTextReader reader, Bitmap frame) {
            // The reference shows a docked tracker on the right, below the party controls.
            int x = frame.Width * 74 / 100, y = frame.Height * 31 / 100;
            int right = frame.Width * 985 / 1000, bottom = frame.Height * 71 / 100;
            if (right <= x || bottom <= y) return String.Empty;
            using (var crop = new Bitmap(right - x, bottom - y, PixelFormat.Format24bppRgb)) {
                using (var graphics = Graphics.FromImage(crop))
                    graphics.DrawImage(frame, new Rectangle(Point.Empty, crop.Size),
                        Rectangle.FromLTRB(x, y, right, bottom), GraphicsUnit.Pixel);
                return reader.Read(crop);
            }
        }

        static void Send(string kind, string value) {
            Console.WriteLine(kind + "\t" + Convert.ToBase64String(Encoding.UTF8.GetBytes(value ?? String.Empty)));
        }
    }
}

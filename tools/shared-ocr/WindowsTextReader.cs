using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Threading;
using Windows.Foundation;
using Windows.Globalization;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage.Streams;

namespace MhxyTools.Ocr {
    internal sealed class WindowsTextReader {
        readonly OcrEngine engine;

        internal WindowsTextReader() {
            engine = OcrEngine.TryCreateFromLanguage(new Language("zh-Hans"));
            if (engine == null) throw new InvalidOperationException("Windows 未安装简体中文 OCR。");
        }

        internal string Read(Bitmap crop) {
            int scale = Math.Max(1, Math.Min(3, (int)OcrEngine.MaxImageDimension / Math.Max(crop.Width, crop.Height)));
            using (var scaled = new Bitmap(crop, crop.Width * scale, crop.Height * scale))
            using (var bytes = new MemoryStream())
            using (var stream = new InMemoryRandomAccessStream()) {
                scaled.Save(bytes, ImageFormat.Bmp);
                using (var writer = new DataWriter(stream)) {
                    writer.WriteBytes(bytes.ToArray());
                    Wait(writer.StoreAsync());
                    writer.DetachStream();
                }
                stream.Seek(0);
                var decoder = Wait(BitmapDecoder.CreateAsync(stream));
                using (var image = Wait(decoder.GetSoftwareBitmapAsync())) {
                    var result = Wait(engine.RecognizeAsync(image));
                    var lines = new List<string>();
                    foreach (var line in result.Lines) {
                        string text = line.Text.Replace(" ", String.Empty).Trim();
                        if (text.Length > 0) lines.Add(text);
                    }
                    return String.Join("\n", lines);
                }
            }
        }

        static T Wait<T>(IAsyncOperation<T> operation) {
            var clock = Stopwatch.StartNew();
            while (operation.Status == AsyncStatus.Started) {
                if (clock.ElapsedMilliseconds > 2500) {
                    operation.Cancel();
                    throw new TimeoutException("Windows 文字识别超时");
                }
                Thread.Sleep(5);
            }
            if (operation.Status == AsyncStatus.Error) throw operation.ErrorCode;
            return operation.GetResults();
        }
    }
}

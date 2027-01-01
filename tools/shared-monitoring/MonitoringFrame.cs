using System;
using System.Collections.ObjectModel;
using System.Drawing;

namespace MhxyTools.Monitoring {
    public sealed class MonitoringStatus {
        public string Message { get; internal set; }
        public bool IsFaulted { get; internal set; }
        public string RoleId { get; internal set; }
        public string RoleName { get; internal set; }
        public IntPtr WindowHandle { get; internal set; }
        public string WindowTitle { get; internal set; }
        public int Tab { get; internal set; }
        public int TabCount { get; internal set; }
        public ReadOnlyCollection<string> TabLabels { get; internal set; }
        public int Width { get; internal set; }
        public int Height { get; internal set; }
        public int CandidateCount { get; internal set; }
        public bool Background { get; internal set; }
        public double Fps { get; internal set; }
        public double CostMs { get; internal set; }

        internal MonitoringStatus() { Tab = -1; }

        internal MonitoringStatus WithMessage(string message, bool faulted) {
            var status = (MonitoringStatus)MemberwiseClone();
            status.Message = message;
            status.IsFaulted = faulted;
            return status;
        }
    }

    public sealed class MonitoringFrame {
        public MonitoringStatus Status { get; private set; }
        public DateTimeOffset CapturedAt { get; private set; }
        public string CaptureMode { get; private set; }

        // Borrowed by each subscriber for its synchronous callbacks.
        // Treat as read-only and clone it if a subscriber needs to keep it.
        public Bitmap Image { get; private set; }

        internal MonitoringFrame(MonitoringStatus status, Bitmap image, bool screenCapture) {
            Status = status;
            Image = image;
            CaptureMode = screenCapture ? "Screen" : "PrintWindow";
            CapturedAt = DateTimeOffset.UtcNow;
        }
    }
}

using System.Drawing;
using System.Windows.Forms;

namespace MhxyTools.Overlay {
    internal enum MonitorState { Paused, Waiting, Active, Error }

    internal static class MonitorPresentation {
        internal static readonly Color Accent = Color.FromArgb(105, 202, 196);
        internal static readonly Color Muted = Color.FromArgb(158, 171, 185);
        internal static readonly Color Warning = Color.FromArgb(242, 188, 104);
        internal static readonly Color Error = Color.FromArgb(255, 172, 153);

        internal static void SetToggle(ButtonBase button, bool enabled, ToolTip tooltip) {
            button.Text = enabled ? "暂停监听" : "开启监听";
            button.AccessibleName = button.Text;
            button.BackColor = enabled ? Color.FromArgb(31, 62, 63) : Color.FromArgb(49, 61, 74);
            button.ForeColor = enabled ? Accent : Color.FromArgb(228, 235, 240);
            tooltip.SetToolTip(button, button.Text + "（F8）");
        }

        internal static void SetStatus(Label label, MonitorState state, string detail, ToolTip tooltip) {
            string name;
            Color color;
            switch (state) {
                case MonitorState.Active: name = "监听中"; color = Accent; break;
                case MonitorState.Waiting: name = "等待游戏窗口"; color = Warning; break;
                case MonitorState.Error: name = "监听异常"; color = Error; break;
                default: name = "监听已暂停"; color = Muted; break;
            }
            string text = string.IsNullOrWhiteSpace(detail) ? name : name + " · " + detail;
            if (label.Text != text) {
                label.Text = text;
                tooltip.SetToolTip(label, text);
            }
            if (label.ForeColor != color) label.ForeColor = color;
        }
    }
}

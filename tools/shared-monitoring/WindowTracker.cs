using System;
using System.Collections.ObjectModel;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Accessibility;
using GameWindow = MhxyTools.Monitoring.WindowCapture.GameWindow;

namespace MhxyTools.Monitoring {
    internal interface IGameWindowSource {
        GameWindow Describe(IntPtr handle);
        GameWindow[] FindGames();
        bool InFront(IntPtr handle);
        Bitmap CaptureForeground(IntPtr handle);
        Bitmap Capture(IntPtr handle);
    }

    internal sealed class WindowTracker {
        static readonly Regex RolePattern = new Regex(@"\((?<realm>.*?)\s*-\s*(?<role>[^\[\]]+?)\[(?<number>\d+)\]\s*\)?\s*$");

        readonly IGameWindowSource source;
        IntPtr handle, labelHandle;
        GameWindow lastWindow;
        long lastSearch = -10000, lastLabelRead = -10000, stableSince;
        int candidateCount, labelCount, identitySamples;
        ReadOnlyCollection<string> labels;

        public WindowTracker(IGameWindowSource source) { this.source = source; }

        public MonitoringStatus Poll(long now, out GameWindow game, out bool changed, out int delay) {
            game = source.Describe(handle);
            if ((game == null && now - lastSearch >= 300) || now - lastSearch >= 2500) {
                var windows = source.FindGames();
                candidateCount = windows.Length;
                game = ChooseWindow(windows, handle);
                handle = game == null ? IntPtr.Zero : game.Handle;
                lastSearch = now;
            }

            changed = game == null ? lastWindow != null : !WindowCapture.SameSnapshot(lastWindow, game);
            if (changed) {
                stableSince = now;
                identitySamples = 0;
            }
            lastWindow = game;
            var status = new MonitoringStatus { CandidateCount = candidateCount, Message = "未找到游戏窗口" };
            delay = 500;
            if (game == null) return status;

            status.WindowHandle = game.Handle;
            status.WindowTitle = game.Title;
            status.Tab = game.Tab;
            status.TabCount = game.TabCount;
            status.Width = game.Width;
            status.Height = game.Height;
            status.Background = !source.InFront(game.Handle);
            identitySamples++;
            UpdateLabels(game, now);
            status.TabLabels = labels;
            if (game.Minimized) {
                status.Message = "游戏已最小化，等待恢复";
                return status;
            }

            delay = 100;
            string id, name;
            if (!TryIdentity(game.Title, out id, out name)) status.Message = "已找到游戏，角色标题未识别";
            else if (game.TabCount > 1 && game.Tab < 0) status.Message = "已找到游戏，当前标签未确认";
            else if (now - stableSince < 220 || identitySamples < 6) {
                status.Message = "角色切换确认中：" + name;
                if (!status.Background) delay = 30;
            } else {
                status.RoleId = id;
                status.RoleName = name;
                status.Message = "监控中：" + name;
                if (labels != null && (game.Tab < 0 || game.Tab >= labels.Count || labels[game.Tab] != name))
                    status.TabLabels = null;
            }
            return status;
        }

        public void Invalidate() { lastWindow = null; }

        void UpdateLabels(GameWindow game, long now) {
            if (labelHandle != game.TabHandle || labelCount != game.TabCount) {
                labels = null;
                lastLabelRead = -10000;
                labelHandle = game.TabHandle;
                labelCount = game.TabCount;
            }
            if (!game.Minimized && now - lastLabelRead >= 500) {
                var names = TabAccessibility.Read(game.TabHandle, game.TabCount);
                labels = names == null ? null : Array.AsReadOnly(names);
                lastLabelRead = now;
            }
        }

        internal static bool TryIdentity(string title, out string id, out string name) {
            id = name = null;
            if (String.IsNullOrEmpty(title) || !title.Contains("梦幻西游")) return false;
            string normalized = title.Replace('（', '(').Replace('）', ')').Replace('［', '[').Replace('］', ']')
                .Replace('【', '[').Replace('】', ']').Replace('—', '-').Replace('–', '-');
            var match = RolePattern.Match(normalized);
            if (!match.Success) return false;

            string realm = match.Groups["realm"].Value.Trim().Replace(':', '：');
            name = match.Groups["role"].Value.Trim();
            if (realm.Length == 0 || name.Length == 0) return false;
            id = "game:" + realm + ":" + match.Groups["number"].Value;
            return true;
        }

        internal static GameWindow ChooseWindow(GameWindow[] choices, IntPtr current) {
            return choices.OrderByDescending(w => w.TabCount)
                .ThenByDescending(w => !w.Minimized)
                .ThenByDescending(w => w.Handle == current)
                .ThenByDescending(w => w.Area).FirstOrDefault();
        }
    }

    internal static class TabAccessibility {
        [DllImport("oleacc.dll")]
        static extern int AccessibleObjectFromWindow(IntPtr hwnd, uint objectId, ref Guid iid,
            [MarshalAs(UnmanagedType.Interface)] out IAccessible accessible);

        public static string[] Read(IntPtr handle, int count) {
            if (handle == IntPtr.Zero || count < 1 || count > 32) return null;
            IAccessible accessible = null;
            try {
                var iid = typeof(IAccessible).GUID;
                if (AccessibleObjectFromWindow(handle, 0xFFFFFFFC, ref iid, out accessible) != 0
                    || accessible == null || accessible.accChildCount != count) return null;
                // Child order corresponds to the native tab control's selected index.
                var names = new string[count];
                for (int i = 0; i < count; i++) {
                    names[i] = (accessible.get_accName(i + 1) ?? "").Trim();
                    if (names[i].Length == 0) return null;
                }
                return names;
            } catch {
                return null;
            } finally {
                if (accessible != null && Marshal.IsComObject(accessible)) Marshal.ReleaseComObject(accessible);
            }
        }
    }
}

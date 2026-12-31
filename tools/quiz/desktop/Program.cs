using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Threading;
using System.Windows.Forms;

namespace MhxyTools.Quiz {
    static class Program {
        [STAThread]
        static int Main(string[] args) {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            if (args.Length > 0 && args[0] == "--self-test")
                return SelfTest(args.Length > 1 ? args[1] : null);

            try {
                string user;
                using (var identity = WindowsIdentity.GetCurrent()) user = identity.User.Value;
                bool created;
                using (var mutex = new Mutex(true, "Local\\MhxyTools.Quiz.Desktop." + user, out created)) {
                    if (!created) {
                        ActivateExisting();
                        return 0;
                    }
                    using (var window = new QuizForm(QuizBank.Load())) Application.Run(window);
                }
                return 0;
            } catch (Exception error) {
                MessageBox.Show(error.Message, QuizForm.Caption, MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 1;
            }
        }

        static void ActivateExisting() {
            for (int attempt = 0; attempt < 20; attempt++) {
                var handle = FindWindow(null, QuizForm.Caption);
                if (handle != IntPtr.Zero) {
                    ShowWindowAsync(handle, 9);
                    SetForegroundWindow(handle);
                    PostMessage(handle, QuizForm.FocusSearchMessage, IntPtr.Zero, IntPtr.Zero);
                    return;
                }
                Thread.Sleep(50);
            }
        }

        static int SelfTest(string screenshot) {
            string log = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "self-test.log");
            try {
                var bank = QuizBank.Load();
                var matches = bank.Search("三 星堆？");
                if (bank.Count == 0 || matches.Count == 0 || matches.Count != bank.Search("三星堆").Count ||
                    !matches.Any(item => item.Answer.Contains("三星堆")) || bank.Search("   ").Count != 0)
                    throw new InvalidDataException("题库或归一化搜索校验失败。");

                using (var window = new QuizForm(bank)) {
                    window.ShowInTaskbar = false;
                    window.Opacity = 0;
                    window.Show();
                    Application.DoEvents();
                    window.VerifyLayout();
                    if (!String.IsNullOrEmpty(screenshot)) {
                        using (var bitmap = new Bitmap(window.Width, window.Height)) {
                            window.DrawToBitmap(bitmap, new Rectangle(Point.Empty, window.Size));
                            bitmap.Save(screenshot, ImageFormat.Png);
                        }
                    }
                }
                File.WriteAllText(log, "题库 " + bank.Count + " 题。已验证查询、长题干滚动、窗口缩放和结果列表整区重绘。");
                return 0;
            } catch (Exception error) {
                File.WriteAllText(log, error.ToString());
                return 1;
            }
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr FindWindow(string className, string title);
        [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr window, int command);
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr window);
        [DllImport("user32.dll")] static extern bool PostMessage(IntPtr window, int message, IntPtr wparam, IntPtr lparam);
    }
}

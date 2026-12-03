// ScrollFix: drops the wrong-way "jumps" a worn mouse wheel encoder produces.
// While you scroll in one direction, a single tick the other way that arrives
// right after is thrown away. A real change of direction gets through: after a
// short pause, or once the new direction keeps coming.
using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace ScrollFix
{
    // The decision alone, kept apart from Windows so it can be tested.
    public class WheelFilter
    {
        public int WindowMs = 200;     // a reverse tick closer than this to the last tick is suspect
        public int ConfirmTicks = 2;   // this many reverse ticks in a row = a real change of direction
        int lastDir;
        long lastTime = long.MinValue / 2;
        int pending;
        public int Blocked;

        public bool ShouldBlock(int dir, long nowMs)
        {
            if (dir == 0) return false;
            bool recent = nowMs - lastTime < WindowMs;
            if (lastDir != 0 && dir != lastDir && recent)
            {
                pending++;
                if (pending < ConfirmTicks)
                {
                    lastTime = nowMs;
                    Blocked++;
                    return true;
                }
            }
            pending = 0;
            lastDir = dir;
            lastTime = nowMs;
            return false;
        }
    }

    static class Native
    {
        public const int WH_MOUSE_LL = 14;
        public const int WM_MOUSEWHEEL = 0x020A;
        public const uint LLMHF_INJECTED = 0x1;

        [StructLayout(LayoutKind.Sequential)]
        public struct MSLLHOOKSTRUCT
        {
            public int x, y;
            public uint mouseData, flags, time;
            public IntPtr extra;
        }

        public delegate IntPtr HookProc(int code, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern IntPtr SetWindowsHookEx(int id, HookProc proc, IntPtr hMod, uint threadId);
        [DllImport("user32.dll")]
        public static extern bool UnhookWindowsHookEx(IntPtr hook);
        [DllImport("user32.dll")]
        public static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr wParam, IntPtr lParam);
        [DllImport("kernel32.dll")]
        public static extern IntPtr GetModuleHandle(string name);
    }

    class Settings
    {
        public bool Enabled = true;
        public int WindowMs = 200;
        public int ConfirmTicks = 2;
        static string Dir { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ScrollFix"); } }
        static string FilePath { get { return Path.Combine(Dir, "settings.ini"); } }

        public static Settings Load()
        {
            var s = new Settings();
            try
            {
                if (!File.Exists(FilePath)) return s;
                foreach (var line in File.ReadAllLines(FilePath))
                {
                    int eq = line.IndexOf('=');
                    if (eq < 0) continue;
                    string k = line.Substring(0, eq).Trim(), v = line.Substring(eq + 1).Trim();
                    int n;
                    if (k == "Enabled") s.Enabled = v != "0";
                    else if (k == "WindowMs" && int.TryParse(v, out n)) s.WindowMs = Math.Max(30, Math.Min(1000, n));
                    else if (k == "ConfirmTicks" && int.TryParse(v, out n)) s.ConfirmTicks = Math.Max(1, Math.Min(5, n));
                }
            }
            catch { }
            return s;
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(Dir);
                File.WriteAllLines(FilePath, new[] {
                    "Enabled=" + (Enabled ? "1" : "0"),
                    "WindowMs=" + WindowMs,
                    "ConfirmTicks=" + ConfirmTicks });
            }
            catch { }
        }
    }

    class MainForm : Form
    {
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        readonly Settings settings;
        readonly WheelFilter filter = new WheelFilter();
        readonly Stopwatch clock = Stopwatch.StartNew();
        readonly Native.HookProc hookProc;
        IntPtr hook;
        readonly NotifyIcon tray = new NotifyIcon();
        readonly CheckBox chkEnabled = new CheckBox();
        readonly CheckBox chkStartup = new CheckBox();
        readonly NumericUpDown numWindow = new NumericUpDown();
        readonly NumericUpDown numConfirm = new NumericUpDown();
        readonly Label lblBlocked = new Label();
        readonly System.Windows.Forms.Timer refresh = new System.Windows.Forms.Timer();
        bool reallyExit;

        public MainForm(Settings s, bool startHidden)
        {
            settings = s;
            filter.WindowMs = s.WindowMs;
            filter.ConfirmTicks = s.ConfirmTicks;
            hookProc = HookCallback;

            Text = "ScrollFix";
            Icon = MakeIcon();
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(340, 215);
            Font = new Font("Segoe UI", 9.5f);

            chkEnabled.Text = "Filtru pornit";
            chkEnabled.Checked = s.Enabled;
            chkEnabled.SetBounds(16, 14, 300, 24);
            chkEnabled.CheckedChanged += delegate { settings.Enabled = chkEnabled.Checked; settings.Save(); UpdateTray(); };

            var l1 = new Label { Text = "Fereastră (ms):", AutoSize = true };
            l1.Location = new Point(16, 52);
            numWindow.SetBounds(220, 49, 100, 24);
            numWindow.Minimum = 30; numWindow.Maximum = 1000; numWindow.Increment = 10;
            numWindow.Value = s.WindowMs;
            numWindow.ValueChanged += delegate { settings.WindowMs = (int)numWindow.Value; filter.WindowMs = settings.WindowMs; settings.Save(); };

            var l2 = new Label { Text = "Pași inverși pt. schimbare:", AutoSize = true };
            l2.Location = new Point(16, 86);
            numConfirm.SetBounds(220, 83, 100, 24);
            numConfirm.Minimum = 1; numConfirm.Maximum = 5;
            numConfirm.Value = s.ConfirmTicks;
            numConfirm.ValueChanged += delegate { settings.ConfirmTicks = (int)numConfirm.Value; filter.ConfirmTicks = settings.ConfirmTicks; settings.Save(); };

            chkStartup.Text = "Pornește cu Windows";
            chkStartup.Checked = IsStartup();
            chkStartup.SetBounds(16, 118, 300, 24);
            chkStartup.CheckedChanged += delegate { SetStartup(chkStartup.Checked); };

            lblBlocked.SetBounds(16, 150, 310, 22);

            var hint = new Label { Text = "Închiderea ferestrei îl lasă în tray.", AutoSize = true, ForeColor = SystemColors.GrayText };
            hint.Location = new Point(16, 182);

            Controls.AddRange(new Control[] { chkEnabled, l1, numWindow, l2, numConfirm, chkStartup, lblBlocked, hint });

            var menu = new ContextMenuStrip();
            menu.Items.Add("Deschide", null, delegate { ShowWindow(); });
            menu.Items.Add("Pornit / oprit", null, delegate { chkEnabled.Checked = !chkEnabled.Checked; });
            menu.Items.Add("Ieșire", null, delegate { reallyExit = true; Close(); });
            tray.ContextMenuStrip = menu;
            tray.Icon = Icon;
            tray.Visible = true;
            tray.DoubleClick += delegate { ShowWindow(); };
            UpdateTray();

            refresh.Interval = 500;
            refresh.Tick += delegate { lblBlocked.Text = "Sărituri blocate de la pornire: " + filter.Blocked; };
            refresh.Start();

            hook = Native.SetWindowsHookEx(Native.WH_MOUSE_LL, hookProc, Native.GetModuleHandle(null), 0);
            if (hook == IntPtr.Zero)
                MessageBox.Show("Nu am putut instala filtrul de mouse (cod " + Marshal.GetLastWin32Error() + ").", "ScrollFix");

            if (startHidden)
            {
                ShowInTaskbar = false;
                WindowState = FormWindowState.Minimized;
                Load += delegate { Hide(); ShowInTaskbar = true; WindowState = FormWindowState.Normal; };
            }
        }

        IntPtr HookCallback(int code, IntPtr wParam, IntPtr lParam)
        {
            if (code >= 0 && settings.Enabled && (int)wParam == Native.WM_MOUSEWHEEL)
            {
                var info = (Native.MSLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(Native.MSLLHOOKSTRUCT));
                if ((info.flags & Native.LLMHF_INJECTED) == 0)
                {
                    short delta = (short)(info.mouseData >> 16);
                    if (filter.ShouldBlock(Math.Sign(delta), clock.ElapsedMilliseconds))
                        return (IntPtr)1;
                }
            }
            return Native.CallNextHookEx(hook, code, wParam, lParam);
        }

        void UpdateTray()
        {
            tray.Text = settings.Enabled ? "ScrollFix: pornit" : "ScrollFix: oprit";
        }

        void ShowWindow()
        {
            Show();
            WindowState = FormWindowState.Normal;
            Activate();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!reallyExit && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                Hide();
                return;
            }
            if (hook != IntPtr.Zero) Native.UnhookWindowsHookEx(hook);
            hook = IntPtr.Zero;
            tray.Visible = false;
            base.OnFormClosing(e);
        }

        static bool IsStartup()
        {
            using (var k = Registry.CurrentUser.OpenSubKey(RunKey))
                return k != null && k.GetValue("ScrollFix") != null;
        }

        static void SetStartup(bool on)
        {
            using (var k = Registry.CurrentUser.CreateSubKey(RunKey))
            {
                if (on) k.SetValue("ScrollFix", "\"" + Application.ExecutablePath + "\" --tray");
                else k.DeleteValue("ScrollFix", false);
            }
        }

        static Icon MakeIcon()
        {
            var bmp = new Bitmap(32, 32);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);
                using (var body = new SolidBrush(Color.FromArgb(40, 44, 52)))
                    g.FillEllipse(body, 6, 1, 20, 30);
                using (var wheel = new SolidBrush(Color.FromArgb(255, 140, 0)))
                    g.FillRectangle(wheel, 14, 5, 4, 10);
            }
            return Icon.FromHandle(bmp.GetHicon());
        }
    }

    static class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            if (args.Length > 0 && args[0] == "--selftest") return SelfTest();

            bool created;
            using (var mutex = new Mutex(true, "ScrollFix_SingleInstance", out created))
            {
                if (!created) return 0;
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                bool hidden = Array.IndexOf(args, "--tray") >= 0;
                Application.Run(new MainForm(Settings.Load(), hidden));
            }
            return 0;
        }

        // Checks the filter's decisions without touching the mouse.
        static int SelfTest()
        {
            int fails = 0;
            Action<string, bool, bool> check = (name, got, want) =>
            {
                Console.WriteLine((got == want ? "OK   " : "FAIL ") + name);
                if (got != want) fails++;
            };
            var f = new WheelFilter();
            // Fast scrolling down with one stray "up" tick in the middle.
            check("down 1", f.ShouldBlock(-1, 0), false);
            check("down 2", f.ShouldBlock(-1, 30), false);
            check("stray up blocked", f.ShouldBlock(1, 60), true);
            check("down 3", f.ShouldBlock(-1, 90), false);
            // Real change of direction after a pause.
            check("up after pause", f.ShouldBlock(1, 500), false);
            // Real change of direction without a pause: 2nd reverse tick goes through.
            check("down quick 1 blocked", f.ShouldBlock(-1, 530), true);
            check("down quick 2 allowed", f.ShouldBlock(-1, 560), false);
            check("down continues", f.ShouldBlock(-1, 590), false);
            check("blocked count", f.Blocked == 2, true);
            Console.WriteLine(fails == 0 ? "ALL OK" : fails + " FAILED");
            return fails;
        }
    }
}

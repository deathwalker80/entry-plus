using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using EntryPlus.Core;
using EntryPlus.UI;

namespace EntryPlus.Shots
{
    /// <summary>
    /// Without arguments: one run per screen below, each in its own process (the scale is read once per process).
    /// With "dpi width height name": the window with that scale and that room (maximized window, title bar excluded),
    /// every page drawn to shots\name-pN.png, the zoom computed by Entry Plus in shots\name.txt.
    /// </summary>
    internal static class Program
    {
        private static readonly (string name, int dpi, int w, int h)[] Screens =
        {
            // room of a maximized window: screen minus taskbar (48 points) minus title bar (32 points)
            ("14in-1920x1080-150", 144, 1920, 1080 - 72 - 48),
            ("1920x1080-125", 120, 1920, 1080 - 60 - 40),
            ("1920x1080-175", 168, 1920, 1080 - 84 - 56),
            ("1366x768-100", 96, 1366, 768 - 48 - 32),
            // not maximized: the window Entry Plus opens on a 1920x1080 screen at 100%
            ("1920x1080-100", 96, 1544, 896),
        };

        private static readonly string[] Pages = { "connect", "aa", "prefs", "diag", "maint", "upd", "bench" };

        [STAThread]
        private static int Main(string[] args)
        {
            string dir = Path.Combine(Path.GetDirectoryName(Environment.ProcessPath) ?? ".", "shots");
            Directory.CreateDirectory(dir);
            if (args.Length == 0)
            {
                foreach ((string name, int dpi, int w, int h) in Screens)
                {
                    using Process? p = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, dpi + " " + w + " " + h + " " + name) { UseShellExecute = false });
                    p?.WaitForExit(120000);
                }
                return 0;
            }
            int sdpi = int.Parse(args[0]);
            var room = new Size(int.Parse(args[1]), int.Parse(args[2]));
            string label = args[3];
            Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Theme.Init(sdpi);
            MainForm.FitClient = room;
            var f = new MainForm
            {
                StartPosition = FormStartPosition.Manual,
                WindowState = FormWindowState.Normal,
                ShowInTaskbar = false,
                FormBorderStyle = FormBorderStyle.None,
            };
            f.MinimumSize = Size.Empty;
            // out of every screen: nothing appears and nothing takes the mouse
            f.Location = new Point(SystemInformation.VirtualScreen.Right + 200, SystemInformation.VirtualScreen.Top);
            f.ClientSize = room;
            f.Show();
            Pump(12000);
            // the same lists for every screen, from the snapshot, and a log with only the line of the computation
            const BindingFlags Any = BindingFlags.Instance | BindingFlags.NonPublic;
            typeof(MainForm).GetField("_releases", Any)!.SetValue(f, GitHub.ParseReleases(Resource("aa.json")));
            typeof(MainForm).GetField("_cpReleases", Any)!.SetValue(f, GitHub.ParseReleases(Resource("cp.json")));
            typeof(MainForm).GetMethod("FillReleaseList", Any)!.Invoke(f, null);
            typeof(MainForm).GetMethod("RefreshState", Any)!.Invoke(f, null);
            ((LogView)typeof(MainForm).GetField("_log", Any)!.GetValue(f)!).ClearLines();
            Log.Write("Schermo: scala " + Math.Round(sdpi / 96f * 100) + "%, riduzione " + Math.Round(Theme.Zoom * 100) + "%, spazio " + room.Width + "x" + room.Height + " px.");
            Pump(1000);
            MethodInfo show = typeof(MainForm).GetMethod("ShowPage", Any)!;
            File.WriteAllText(Path.Combine(dir, label + ".txt"),
                "scala " + Math.Round(sdpi / 96f * 100) + "%, spazio " + room.Width + "x" + room.Height + " px, riduzione calcolata "
                + Math.Round(Theme.Zoom * 100) + "%, testo come al " + Math.Round(sdpi / 96f * Theme.Zoom * 100) + "%\r\n");
            for (int i = 0; i < Pages.Length; i++)
            {
                show.Invoke(f, new object[] { Pages[i] });
                Pump(800);
                // the window as the screen shows it (DrawToBitmap misplaces nested controls and native scroll bars)
                using var bmp = new Bitmap(f.ClientSize.Width, f.ClientSize.Height);
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    IntPtr hdc = g.GetHdc();
                    PrintWindow(f.Handle, hdc, 2);
                    g.ReleaseHdc(hdc);
                }
                bmp.Save(Path.Combine(dir, label + "-p" + (i + 1) + ".png"), ImageFormat.Png);
            }
            f.Close();
            return 0;
        }

        [DllImport("user32.dll")]
        private static extern bool PrintWindow(IntPtr hwnd, IntPtr hdc, uint flags);

        private static string Resource(string name)
        {
            using Stream s = typeof(Program).Assembly.GetManifestResourceStream(name)!;
            using var r = new StreamReader(s);
            return r.ReadToEnd();
        }

        private static void Pump(int ms)
        {
            var sw = Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < ms)
            {
                Application.DoEvents();
                Thread.Sleep(20);
            }
        }
    }
}

using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;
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
                Opacity = 0,
                FormBorderStyle = FormBorderStyle.None,
            };
            f.MinimumSize = Size.Empty;
            // out of every screen: nothing appears and nothing takes the mouse
            f.Location = new Point(SystemInformation.VirtualScreen.Right + 200, SystemInformation.VirtualScreen.Top);
            f.ClientSize = room;
            f.Show();
            Pump(15000);
            MethodInfo show = typeof(MainForm).GetMethod("ShowPage", BindingFlags.Instance | BindingFlags.NonPublic)!;
            File.WriteAllText(Path.Combine(dir, label + ".txt"),
                "scala " + Math.Round(sdpi / 96f * 100) + "%, spazio " + room.Width + "x" + room.Height + " px, riduzione calcolata "
                + Math.Round(Theme.Zoom * 100) + "%, testo come al " + Math.Round(sdpi / 96f * Theme.Zoom * 100) + "%\r\n");
            for (int i = 0; i < Pages.Length; i++)
            {
                show.Invoke(f, new object[] { Pages[i] });
                Pump(800);
                Control root = f.Controls[0];
                using var bmp = new Bitmap(root.Width, root.Height);
                root.DrawToBitmap(bmp, new Rectangle(0, 0, root.Width, root.Height));
                // drawing to a file ignores the clipping that hides the native scroll bar under the themed one on
                // screen: the themed bars are drawn again on top, as the screen shows them
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    // the native bar sticks out on the right of each field (by its own width): covered with the
                    // colour of the card, then the field's border drawn again
                    foreach (Frame fr in Find<Frame>(root))
                    {
                        Rectangle r = new Rectangle(root.PointToClient(fr.PointToScreen(Point.Empty)), fr.Size);
                        using (var b = new SolidBrush(fr.Parent?.BackColor ?? Theme.Panel))
                        {
                            g.FillRectangle(b, r.Right, r.Top, Theme.ScrollBarWidth + Theme.S(4), r.Height);
                        }
                        using var pen = new Pen(Theme.Border);
                        g.DrawRectangle(pen, r.X, r.Y, r.Width - 1, r.Height - 1);
                    }
                    foreach (ThemedVBar bar in Find<ThemedVBar>(root))
                    {
                        if (!bar.Visible || bar.Width <= 0 || bar.Height <= 0)
                        {
                            continue;
                        }
                        Point at = root.PointToClient(bar.PointToScreen(Point.Empty));
                        using var part = new Bitmap(bar.Width, bar.Height);
                        bar.DrawToBitmap(part, new Rectangle(0, 0, bar.Width, bar.Height));
                        g.DrawImage(part, at);
                    }
                }
                bmp.Save(Path.Combine(dir, label + "-p" + (i + 1) + ".png"), ImageFormat.Png);
            }
            f.Close();
            return 0;
        }

        private static System.Collections.Generic.IEnumerable<T> Find<T>(Control parent) where T : Control
        {
            foreach (Control c in parent.Controls)
            {
                if (c is T t && c.Visible)
                {
                    yield return t;
                }
                if (c.Visible)
                {
                    foreach (T inner in Find<T>(c))
                    {
                        yield return inner;
                    }
                }
            }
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

using System;
using System.Threading;
using System.Windows.Forms;
using EntryPlus.Core;
using EntryPlus.UI;

namespace EntryPlus
{
    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            using var single = new Mutex(true, "Entry-Plus-DeathWalkeR", out bool first);
            if (!first && Array.IndexOf(args, SelfUpdate.UpdatedArg) >= 0)
            {
                // started by the self-update: the previous instance is closing, wait for it
                try
                {
                    first = single.WaitOne(TimeSpan.FromSeconds(30));
                }
                catch (AbandonedMutexException)
                {
                    first = true;
                }
            }
            if (!first)
            {
                MessageBox.Show(AppInfo.Name + " " + L.T("e' gia' aperto.", "is already open."), AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            SelfUpdate.Cleanup();
            Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += (s, e) =>
            {
                Log.Write("ERRORE imprevisto (interfaccia): " + e.Exception);
                MessageBox.Show(e.Exception.Message, AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Error);
            };
            AppDomain.CurrentDomain.UnhandledException += (s, e) => Log.Write("ERRORE imprevisto: " + e.ExceptionObject);
            Application.Run(new MainForm());
        }
    }
}

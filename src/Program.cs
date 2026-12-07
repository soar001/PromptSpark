using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PromptSpark
{
    internal static class CrashLogger
    {
        private static readonly object _lock = new object();
        private static readonly string LogPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "promptspark.log");

        public static void Log(string context, Exception ex)
        {
            if (ex == null) return;
            LogMessage(context + ": " + ex.ToString());
        }

        public static void LogMessage(string message)
        {
            try
            {
                lock (_lock)
                {
                    if (File.Exists(LogPath))
                    {
                        FileInfo fi = new FileInfo(LogPath);
                        if (fi.Length > 262144) // Cap log at 256 KB
                        {
                            File.WriteAllText(LogPath, "", new UTF8Encoding(false));
                        }
                    }
                    string line = string.Format("[{0:yyyy-MM-dd HH:mm:ss.fff}] {1}{2}",
                        DateTime.Now, message, Environment.NewLine);
                    File.AppendAllText(LogPath, line, new UTF8Encoding(false));
                }
            }
            catch
            {
                // Never throw from logger
            }
        }
    }

    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            bool createdNew;
            using (Mutex mutex = new Mutex(true, "Local\\PromptSpark_SingleInstance_Mutex", out createdNew))
            {
                if (!createdNew)
                {
                    return;
                }

                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
                Application.ThreadException += delegate(object sender, ThreadExceptionEventArgs args)
                {
                    CrashLogger.Log("UIThreadException", args.Exception);
                };
                AppDomain.CurrentDomain.UnhandledException += delegate(object sender, UnhandledExceptionEventArgs args)
                {
                    CrashLogger.Log("AppDomainUnhandledException", args.ExceptionObject as Exception);
                };
                TaskScheduler.UnobservedTaskException += delegate(object sender, UnobservedTaskExceptionEventArgs args)
                {
                    CrashLogger.Log("UnobservedTaskException", args.Exception);
                    args.SetObserved();
                };

                NativeWin32.EnablePerMonitorDpiAwareness();
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);

                Application.Run(new TrayAppContext());
            }
        }
    }
}

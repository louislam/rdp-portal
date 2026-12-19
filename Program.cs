using System;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace RDP_Portal {
    static class Program {
        /// <summary>
        /// The main entry point for the application.
        /// </summary>
        [STAThread]
        static void Main() {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            // 统一兜底未处理异常，避免静默崩溃或带着半初始化状态继续运行
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += (sender, e) => ReportUnhandled("UI", e.Exception);
            AppDomain.CurrentDomain.UnhandledException += (sender, e) => ReportUnhandled("AppDomain", e.ExceptionObject as Exception);
            TaskScheduler.UnobservedTaskException += (sender, e) => {
                ReportUnhandled("Task", e.Exception);
                e.SetObserved();
            };

            Application.Run(new MainForm());
        }

        private static void ReportUnhandled(string source, Exception? ex) {
            Logger.Error($"Unhandled exception ({source})", ex);

            MessageBox.Show(
                "发生未处理的错误，详细信息已写入 rdp-portal.log。" + Environment.NewLine + Environment.NewLine +
                (ex?.Message ?? "未知错误"),
                "RDP Portal",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
        }
    }
}

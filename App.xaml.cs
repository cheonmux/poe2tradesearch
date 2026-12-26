using System;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Threading;

namespace Poe2TradeSearch
{
    /// <summary>
    /// App.xaml에 대한 상호 작용 논리
    /// </summary>
    public partial class App : Application, IDisposable
    {
        private System.Windows.Forms.NotifyIcon TrayIcon;

        // 시작 처리가 끝난 뒤의 UI 오류는 기록만 하고 계속 실행한다.
        private bool mStartupCompleted = false;

        // 같은 오류가 끝없이 반복되는 경우(예: 화면 그리기 오류)를 막는 한도
        private const int MaxErrorsInWindow = 5;
        private static readonly TimeSpan ErrorWindow = TimeSpan.FromSeconds(10);
        private readonly System.Collections.Generic.Queue<DateTime> mRecentErrors = new System.Collections.Generic.Queue<DateTime>();

        private void AppDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
        {
            WriteException("UI", e.Exception);
            e.Handled = true;

            DateTime now = DateTime.UtcNow;
            mRecentErrors.Enqueue(now);
            while (now - mRecentErrors.Peek() > ErrorWindow) mRecentErrors.Dequeue();

            if (!mStartupCompleted || e.Exception is OutOfMemoryException || mRecentErrors.Count >= MaxErrorsInWindow)
            {
                AppLog.Write("[UI] 오류로 프로그램을 종료합니다.\r\n\r\n");
                Shutdown(e.Exception.HResult);
            }
        }

        private static void WriteException(string source, Exception ex)
        {
            for (Exception cur = ex; cur != null; cur = cur.InnerException)
                AppLog.Write(String.Format("[{0}] {1}: {2}\r\n{3}\r\n\r\n", source, cur.GetType().Name, cur.Message, cur.StackTrace));
        }

        private Mutex m_Mutex = null;

        protected virtual void Dispose(bool disposing)
        {
            if (disposing && (m_Mutex != null))
            {
                m_Mutex.ReleaseMutex();
                m_Mutex.Close();
                m_Mutex = null;
            }
        }

        public void Dispose()
        {
            TrayIcon.Visible = false;
            TrayIcon.Dispose();

            Dispose(true);
            GC.SuppressFinalize(this);
        }

        [STAThread]
        protected override void OnStartup(StartupEventArgs e)
        {
            bool createdNew;
            Assembly assembly = Assembly.GetExecutingAssembly();
            String MutexName = String.Format(CultureInfo.InvariantCulture, "Local\\{{{0}}}{{{1}}}", assembly.GetType().GUID, assembly.GetName().Name);
            m_Mutex = new Mutex(true, MutexName, out createdNew);

            if (!createdNew)
            {
                MessageBox.Show("애플리케이션이 이미 시작되었습니다.", "중복 실행", MessageBoxButton.OK, MessageBoxImage.Information);
                Environment.Exit(-1);
                return;
            }

            AppLog.RotateOnStartup();

            Application.Current.DispatcherUnhandledException += AppDispatcherUnhandledException;
            // 작업 스레드 오류는 종료를 막을 수 없으므로 원인만 남긴다.
            AppDomain.CurrentDomain.UnhandledException += (s, a) => WriteException("FATAL", a.ExceptionObject as Exception);

            Uri uri = new Uri("pack://application:,,,/Poe2TradeSearch;component/Icon1.ico");
            using (Stream iconStream = Application.GetResourceStream(uri).Stream)
            {
                TrayIcon = new System.Windows.Forms.NotifyIcon
                {
                    Icon = new Icon(iconStream),
                    Visible = true
                };

                var trayMenu = new System.Windows.Forms.ContextMenuStrip();
                var menuOpen = new System.Windows.Forms.ToolStripMenuItem("창 열기");
                var menuSite = new System.Windows.Forms.ToolStripMenuItem("POE2TOOLS 열기");
                var menuSep  = new System.Windows.Forms.ToolStripSeparator();
                var menuExit = new System.Windows.Forms.ToolStripMenuItem("종료");

                menuOpen.Click += (s, a) =>
                {
                    var win = Application.Current.MainWindow;
                    if (win != null) { win.Show(); win.Activate(); }
                };
                menuSite.Click += (s, a) =>
                {
                    System.Diagnostics.Process.Start("https://poe2tools.net/");
                };
                menuExit.Click += (s, a) =>
                {
                    Application.Current.Shutdown();
                };

                trayMenu.Items.Add(menuOpen);
                trayMenu.Items.Add(menuSite);
                trayMenu.Items.Add(menuSep);
                trayMenu.Items.Add(menuExit);
                TrayIcon.ContextMenuStrip = trayMenu;

                TrayIcon.MouseClick += (sender, args) =>
                {
                    if (args.Button == System.Windows.Forms.MouseButtons.Left)
                    {
                        var win = Application.Current.MainWindow;
                        if (win != null)
                        {
                            win.Show();
                            win.Activate();
                            if (win.WindowState == System.Windows.WindowState.Minimized)
                                win.WindowState = System.Windows.WindowState.Normal;
                        }
                    }
                };
            }

            base.OnStartup(e);

            // 창 Loaded 처리(우선순위가 더 높음)가 끝난 뒤에 실행된다.
            Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() => mStartupCompleted = true));
        }

        protected override void OnExit(ExitEventArgs e)
        {
            Dispose();
            base.OnExit(e);
        }
    }
}
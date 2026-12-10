using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using Microsoft.Web.WebView2.Core;
using Screen = System.Windows.Forms.Screen;

namespace RehobothMediaPro.Helpers
{
    public interface ILiveDisplayWindow
    {
        Microsoft.Web.WebView2.Wpf.WebView2 LiveWebView { get; }
        bool IsDisposed { get; }
        int DisplaySlot { get; set; }
        bool IsDualMonitorActive { get; set; }
        void SetupMonitor(int? monitorIndex = null);
        void RefreshBrowser();
        void UpdateTanglishFont(string fontName = null);
        void NavigateToUri(string fileUri, bool forceReload = true);
        void ExecuteScript(string script);
    }

    public static class MonitorHelper
    {
        [DllImport("user32.dll")]
        private static extern IntPtr MonitorFromPoint(System.Drawing.Point pt, uint dwFlags);

        [DllImport("SHCore.dll", SetLastError = true)]
        private static extern int GetDpiForMonitor(IntPtr hmonitor, int dpiType, out uint dpiX, out uint dpiY);

        private static readonly object _envLock = new object();
        private static Task<CoreWebView2Environment> _sharedEnvTask;

        public static Task<CoreWebView2Environment> GetSharedWebViewEnvironmentAsync()
        {
            lock (_envLock)
            {
                if (_sharedEnvTask == null || _sharedEnvTask.IsFaulted || _sharedEnvTask.IsCanceled)
                {
                    string userDataDir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "RehobothMediaWebView2");
                    _sharedEnvTask = CoreWebView2Environment.CreateAsync(null, userDataDir);
                }
                return _sharedEnvTask;
            }
        }

        public static Screen ResolveTargetScreen(int displaySlot, bool isDualMonitorActive)
        {
            Screen[] allScreens = Screen.AllScreens;
            if (allScreens == null || allScreens.Length == 0) return null;
            if (allScreens.Length == 1) return allScreens[0];

            Screen primary = allScreens.FirstOrDefault(s => s.Primary) ?? allScreens[0];
            var externals = allScreens.Where(s => !s.Primary).ToList();

            if (!isDualMonitorActive)
            {
                return externals.FirstOrDefault() ?? primary;
            }

            if (externals.Count >= 2)
            {
                return displaySlot <= 1 ? externals[0] : externals[1];
            }

            if (externals.Count == 1)
            {
                return displaySlot <= 1 ? externals[0] : primary;
            }

            int idx = Math.Max(0, Math.Min(displaySlot - 1, allScreens.Length - 1));
            return allScreens[idx];
        }

        public static void PositionWindowOnSlot(Window window, int displaySlot, bool isDualMonitorActive)
        {
            if (window == null) return;

            Screen targetScreen = ResolveTargetScreen(displaySlot, isDualMonitorActive);
            if (targetScreen == null) return;

            window.WindowStartupLocation = WindowStartupLocation.Manual;
            window.WindowState = WindowState.Normal;

            double dpiScaleX = 1.0;
            double dpiScaleY = 1.0;

            try
            {
                IntPtr hMon = MonitorFromPoint(
                    new System.Drawing.Point(targetScreen.Bounds.Left + 1, targetScreen.Bounds.Top + 1),
                    2 /* MONITOR_DEFAULTTONEAREST */);

                if (hMon != IntPtr.Zero && GetDpiForMonitor(hMon, 0 /* MDT_EFFECTIVE_DPI */, out uint dpiX, out uint dpiY) == 0)
                {
                    dpiScaleX = dpiX / 96.0;
                    dpiScaleY = dpiY / 96.0;
                }
                else
                {
                    var dpi = System.Windows.Media.VisualTreeHelper.GetDpi(window);
                    if (dpi.DpiScaleX > 0) dpiScaleX = dpi.DpiScaleX;
                    if (dpi.DpiScaleY > 0) dpiScaleY = dpi.DpiScaleY;
                }
            }
            catch
            {
                try
                {
                    var dpi = System.Windows.Media.VisualTreeHelper.GetDpi(window);
                    if (dpi.DpiScaleX > 0) dpiScaleX = dpi.DpiScaleX;
                    if (dpi.DpiScaleY > 0) dpiScaleY = dpi.DpiScaleY;
                }
                catch { }
            }

            if (dpiScaleX <= 0) dpiScaleX = 1.0;
            if (dpiScaleY <= 0) dpiScaleY = 1.0;

            window.Left = targetScreen.Bounds.Left / dpiScaleX;
            window.Top = targetScreen.Bounds.Top / dpiScaleY;
            window.Width = targetScreen.Bounds.Width / dpiScaleX;
            window.Height = targetScreen.Bounds.Height / dpiScaleY;
        }
    }
}


using System;
using System.IO;
using System.Windows;

namespace RehobothMediaPro.Helpers
{
    public class ChromeHelper
    {
        private static Window _slot1Window = null;
        private static Window _slot2Window = null;

        public void AttachSlots(Window slot1, Window slot2)
        {
            _slot1Window = slot1;
            _slot2Window = slot2;
        }

        public bool IsSlotOpen(int slot)
        {
            Window w = slot == 1 ? _slot1Window : _slot2Window;
            return w is ILiveDisplayWindow live && !live.IsDisposed;
        }

        public bool IsPresentationOpen()
        {
            return (_slot1Window is PresentationWindow p1 && !p1.IsDisposed) ||
                   (_slot2Window is PresentationWindow p2 && !p2.IsDisposed);
        }

        private static string BuildTemplateUri(string htmlFileName)
        {
            string baseDir = FileHelper.GetAppFolder();
            return new Uri(Path.Combine(baseDir, $@"WebTemplate\{htmlFileName}.html")).AbsoluteUri;
        }

        private static void RunOnUiThread(Action action)
        {
            if (Application.Current != null && !Application.Current.Dispatcher.CheckAccess())
            {
                Application.Current.Dispatcher.Invoke(action);
            }
            else
            {
                action();
            }
        }

        private static void OpenOrNavigateSlot(ref Window slotWindow, bool asPresentation, int slotIndex, string fileUri, bool isDualActive, bool forceReload)
        {
            bool wrongType = slotWindow != null &&
                             ((asPresentation && !(slotWindow is PresentationWindow)) ||
                              (!asPresentation && !(slotWindow is GreenScreenWindow)));

            bool needsNew = slotWindow == null || (slotWindow is ILiveDisplayWindow l && l.IsDisposed) || wrongType;

            if (wrongType && slotWindow != null)
            {
                try { slotWindow.Close(); } catch { }
                slotWindow = null;
            }

            if (needsNew)
            {
                Window newWin = asPresentation
                    ? (Window)new PresentationWindow(fileUri, slotIndex, isDualActive)
                    : (Window)new GreenScreenWindow(fileUri, slotIndex, isDualActive);

                newWin.WindowStartupLocation = WindowStartupLocation.Manual;
                newWin.WindowState = WindowState.Normal;
                if (newWin is ILiveDisplayWindow live)
                {
                    live.DisplaySlot = slotIndex;
                    live.IsDualMonitorActive = isDualActive;
                    live.SetupMonitor(slotIndex);
                }
                newWin.Show();
                newWin.WindowState = WindowState.Maximized;
                if (newWin is GreenScreenWindow gsNew)
                {
                    gsNew.ApplyBackgroundMode(LiveStreamState.GreenScreenBgMode, LiveStreamState.GreenScreenVideoPath);
                }
                slotWindow = newWin;
            }
            else if (slotWindow is ILiveDisplayWindow existing)
            {
                existing.IsDualMonitorActive = isDualActive;
                if (!slotWindow.IsVisible) slotWindow.Show();
                if (slotWindow.WindowState == WindowState.Minimized)
                {
                    slotWindow.WindowState = WindowState.Maximized;
                    existing.SetupMonitor(slotIndex);
                }
                existing.NavigateToUri(fileUri, forceReload);
                if (slotWindow is GreenScreenWindow gsExisting)
                {
                    gsExisting.ApplyBackgroundMode(LiveStreamState.GreenScreenBgMode, LiveStreamState.GreenScreenVideoPath);
                }
            }
        }

        public void NavigateLiveDisplay(string htmlFileName)
        {
            string fileUri = BuildTemplateUri(htmlFileName);
            RunOnUiThread(() =>
            {
                OpenOrNavigateSlot(ref _slot1Window, asPresentation: false, slotIndex: 1, fileUri: fileUri, isDualActive: IsSlotOpen(2), forceReload: true);
            });
        }

        public void NavigatePresentationDisplay(string htmlFileName, bool forceReload = false)
        {
            string fileUri = BuildTemplateUri(htmlFileName);
            RunOnUiThread(() =>
            {
                OpenOrNavigateSlot(ref _slot2Window, asPresentation: true, slotIndex: 2, fileUri: fileUri, isDualActive: true, forceReload: forceReload);
            });
        }

        public void ClosePresentationDisplay()
        {
            RunOnUiThread(() =>
            {
                if (_slot2Window != null)
                {
                    try { _slot2Window.Close(); } catch { }
                    _slot2Window = null;
                }
            });
        }

        public void OpenChrome(bool useDualDisplay)
        {
            string greenUri = BuildTemplateUri("SongLive");
            string presUri = BuildTemplateUri("SongPresentation");

            RunOnUiThread(() =>
            {
                OpenOrNavigateSlot(ref _slot1Window, asPresentation: false, slotIndex: 1, fileUri: greenUri, isDualActive: useDualDisplay, forceReload: false);
                if (useDualDisplay)
                {
                    OpenOrNavigateSlot(ref _slot2Window, asPresentation: true, slotIndex: 2, fileUri: presUri, isDualActive: true, forceReload: false);
                }
            });
        }

        public void CloseChrome()
        {
            RunOnUiThread(() =>
            {
                if (_slot1Window != null)
                {
                    try { _slot1Window.Close(); } catch { }
                    _slot1Window = null;
                }
                if (_slot2Window != null)
                {
                    try { _slot2Window.Close(); } catch { }
                    _slot2Window = null;
                }
            });
        }

        public void RefreshChrome()
        {
            RunOnUiThread(() =>
            {
                if (_slot1Window is ILiveDisplayWindow s1 && !s1.IsDisposed)
                {
                    s1.RefreshBrowser();
                }
                else
                {
                    NavigateLiveDisplay("SongLive");
                }

                if (_slot2Window is ILiveDisplayWindow s2 && !s2.IsDisposed)
                {
                    s2.RefreshBrowser();
                }
            });
        }

        public void LeftMouseClick(int xpos, int ypos) { }
        public void SetCursorPosition(int xpos, int ypos) { }

        public void ToggleVideoPlayback(bool play)
        {
            string script = play ? "var v = document.querySelector('video'); if(v) v.play();" : "var v = document.querySelector('video'); if(v) v.pause();";
            ExecuteJavascriptIfOpen(script);
        }

        public void SeekVideo(double percentage)
        {
            string percentStr = percentage.ToString(System.Globalization.CultureInfo.InvariantCulture);
            string script = $"var v = document.querySelector('video'); if(v) v.currentTime = (v.duration * ({percentStr} / 100));";
            ExecuteJavascriptIfOpen(script);
        }

        // Broadcasts JavaScript to BOTH active display slots!
        public void ExecuteJavascriptOnLive(string script)
        {
            RunOnUiThread(() =>
            {
                if (!IsSlotOpen(1))
                {
                    NavigateLiveDisplay("SongLive");
                }
                ExecuteJavascriptIfOpen(script);
            });
        }

        // Targets all currently open GreenScreenWindow slots
        public void ExecuteJavascriptOnGreenScreen(string script)
        {
            RunOnUiThread(() =>
            {
                if (!IsSlotOpen(1) && !IsSlotOpen(2))
                {
                    NavigateLiveDisplay("SongLive");
                }

                bool anyExecuted = false;
                if (_slot1Window is GreenScreenWindow g1 && !g1.IsDisposed)
                {
                    g1.ExecuteScript(script);
                    anyExecuted = true;
                }
                if (_slot2Window is GreenScreenWindow g2 && !g2.IsDisposed)
                {
                    g2.ExecuteScript(script);
                    anyExecuted = true;
                }

                // Fallback for single-monitor Presentation Mode compatibility
                if (!anyExecuted && _slot1Window is ILiveDisplayWindow s1 && !s1.IsDisposed)
                {
                    s1.ExecuteScript(script);
                }
            });
        }

        // Targets all currently open PresentationWindow slots
        public void ExecuteJavascriptOnPresentation(string script)
        {
            RunOnUiThread(() =>
            {
                bool anyPresentation = false;
                if (_slot1Window is PresentationWindow p1 && !p1.IsDisposed)
                {
                    p1.ExecuteScript(script);
                    anyPresentation = true;
                }
                if (_slot2Window is PresentationWindow p2 && !p2.IsDisposed)
                {
                    p2.ExecuteScript(script);
                    anyPresentation = true;
                }

                if (!anyPresentation)
                {
                    NavigatePresentationDisplay("SongPresentation");
                    if (_slot2Window is PresentationWindow pNew && !pNew.IsDisposed)
                    {
                        pNew.ExecuteScript(script);
                    }
                }
            });
        }

        // Executes JavaScript on running live displays only if they are currently open
        public void ExecuteJavascriptIfOpen(string script)
        {
            RunOnUiThread(() =>
            {
                if (_slot1Window is ILiveDisplayWindow s1 && !s1.IsDisposed)
                {
                    s1.ExecuteScript(script);
                }

                if (_slot2Window is ILiveDisplayWindow s2 && !s2.IsDisposed)
                {
                    s2.ExecuteScript(script);
                }
            });
        }
    }
}
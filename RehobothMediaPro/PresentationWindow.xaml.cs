using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Web.WebView2.Core;
using RehobothMediaPro.Helpers;
using Point = System.Windows.Point;
using MouseButtonEventArgs = System.Windows.Input.MouseButtonEventArgs;
using MouseButton = System.Windows.Input.MouseButton;
using WindowState = System.Windows.WindowState;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using Key = System.Windows.Input.Key;
using MouseEventArgs = System.Windows.Input.MouseEventArgs;

namespace RehobothMediaPro
{
    public enum LanguageFilterMode
    {
        Both,
        TamilOnly,
        TanglishOnly
    }

    /// <summary>
    /// Interaction logic for PresentationWindow.xaml
    /// Full-Screen Presentation Display Window (Supports Dual Presentation & Split Language Mode)
    /// </summary>
    public partial class PresentationWindow : Window, ILiveDisplayWindow
    {
        private int _monitorIndex = 2;
        private bool _isDualMonitorActive = true;
        private LanguageFilterMode _languageFilterMode = LanguageFilterMode.Both;
        private string _pendingUrl;
        private string _langInitScriptId;
        private bool _isWebViewReady = false;

        public Microsoft.Web.WebView2.Wpf.WebView2 LiveWebView => webView;
        public bool IsDisposed { get; private set; }
        public bool Visible => this.IsVisible;

        public int DisplaySlot
        {
            get => _monitorIndex;
            set
            {
                _monitorIndex = value;
                UpdateTopBarTitle();
            }
        }

        public bool IsDualMonitorActive
        {
            get => _isDualMonitorActive;
            set => _isDualMonitorActive = value;
        }

        public LanguageFilterMode LanguageFilterMode
        {
            get => _languageFilterMode;
            set
            {
                if (_languageFilterMode != value)
                {
                    _languageFilterMode = value;
                    UpdateTopBarTitle();
                    ApplyLanguageFilterMode();
                }
            }
        }

        public string Text
        {
            get => this.Title;
            set => this.Title = value;
        }

        public PresentationWindow(string url = null, int monitorIndex = 2, bool isDualMonitorActive = true, LanguageFilterMode languageFilter = LanguageFilterMode.Both)
        {
            InitializeComponent();
            _monitorIndex = monitorIndex;
            _isDualMonitorActive = isDualMonitorActive;
            _languageFilterMode = languageFilter;
            _pendingUrl = url;

            this.WindowStartupLocation = WindowStartupLocation.Manual;
            this.WindowState = WindowState.Normal;

            UpdateTopBarTitle();
            InitializeAsync(url);
            SetupMonitor(_monitorIndex);

            this.Loaded += (s, e) =>
            {
                this.WindowState = WindowState.Maximized;
                ApplyLanguageFilterMode();
            };
        }

        private void UpdateTopBarTitle()
        {
            if (TxtTopBarTitle == null) return;

            string suffix = _languageFilterMode switch
            {
                LanguageFilterMode.TamilOnly => " - Tamil",
                LanguageFilterMode.TanglishOnly => " - Tanglish",
                _ => ""
            };

            string titleText = $"Live Display - Presentation (Display {_monitorIndex}{suffix})";
            TxtTopBarTitle.Text = titleText;
            this.Title = titleText;
        }

        private async void InitializeAsync(string url)
        {
            try
            {
                _pendingUrl = url;
                var env = await MonitorHelper.GetSharedWebViewEnvironmentAsync();
                await webView.EnsureCoreWebView2Async(env);
                webView.CoreWebView2.Settings.AreDefaultContextMenusEnabled = false;
                webView.CoreWebView2.Settings.AreDevToolsEnabled = false;

                await webView.CoreWebView2.AddScriptToExecuteOnDocumentCreatedAsync(BuildCoreDocumentScript());
                _langInitScriptId = await webView.CoreWebView2.AddScriptToExecuteOnDocumentCreatedAsync(BuildDocumentLanguageInitScript(_languageFilterMode));

                webView.WebMessageReceived += (s, e) =>
                {
                    try
                    {
                        string msg = e.TryGetWebMessageAsString();
                        if (msg == "toggle_maximize")
                        {
                            Dispatcher.Invoke(ToggleWindowState);
                        }
                        else if (msg == "show_top_bar")
                        {
                            Dispatcher.Invoke(() => TopControlBar.Visibility = Visibility.Visible);
                        }
                        else if (msg == "hide_top_bar")
                        {
                            Dispatcher.Invoke(() => TopControlBar.Visibility = Visibility.Collapsed);
                        }
                        else if (msg == "document_ready")
                        {
                            Dispatcher.Invoke(() =>
                            {
                                ApplyLanguageFilterMode();
                                UpdateTanglishFont();
                            });
                        }
                    }
                    catch { }
                };

                webView.CoreWebView2.NavigationCompleted += (s, e) =>
                {
                    ApplyLanguageFilterMode();
                    UpdateTanglishFont();
                };

                _isWebViewReady = true;

                if (!string.IsNullOrEmpty(_pendingUrl))
                {
                    webView.CoreWebView2.Navigate(_pendingUrl);
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[PresentationWindow Init Error] {ex.Message}");
            }
        }

        private string BuildCoreDocumentScript()
        {
            return @"
                window.addEventListener('dblclick', function(e) {
                    if (e.target && (e.target.tagName === 'BODY' || e.target.tagName === 'HTML' || e.target.id === 'liveContainer')) {
                        if (window.chrome && window.chrome.webview) {
                            window.chrome.webview.postMessage('toggle_maximize');
                        }
                    }
                });

                window.addEventListener('mousemove', function(e) {
                    if (window.chrome && window.chrome.webview) {
                        if (e.clientY <= 65) {
                            window.chrome.webview.postMessage('show_top_bar');
                        } else if (e.clientY > 75) {
                            window.chrome.webview.postMessage('hide_top_bar');
                        }
                    }
                });

                window.__applyRehobothLanguageFilter = function() {
                    const mode = window.__rehobothLangMode || 'Both';
                    const targetHead = document.head || document.documentElement;
                    if (targetHead) {
                        let styleEl = document.getElementById('rehoboth-lang-filter-style');
                        if (!styleEl) {
                            styleEl = document.createElement('style');
                            styleEl.id = 'rehoboth-lang-filter-style';
                            targetHead.appendChild(styleEl);
                        }

                        if (mode === 'TamilOnly') {
                            styleEl.textContent = `
                                .tanglish-text, .tanglish, span.tanglish, span.tanglish-text, .lang-divider, hr.lang-divider {
                                    display: none !important;
                                }
                                .tamil-text {
                                    display: inline !important;
                                }
                            `;
                        } else if (mode === 'TanglishOnly') {
                            styleEl.textContent = `
                                .tamil-text, .lang-divider, hr.lang-divider {
                                    display: none !important;
                                }
                                .tanglish-text, .tanglish, span.tanglish, span.tanglish-text {
                                    display: inline !important;
                                    color: white !important;
                                }
                            `;
                        } else {
                            styleEl.textContent = '';
                        }
                    }

                    const lyricsEl = document.getElementById('lyricsText');
                    if (lyricsEl) {
                        const hrs = lyricsEl.querySelectorAll('hr');
                        hrs.forEach(function(hr) {
                            hr.style.display = (mode === 'Both') ? '' : 'none';
                        });
                    }

                    const bbox = document.getElementById('bbox');
                    if (bbox) {
                        const blocks = Array.from(bbox.querySelectorAll('.verse-block'));
                        blocks.forEach(function(b) { b.style.display = ''; });

                        if (mode !== 'Both' && blocks.length > 1) {
                            const tamilRegex = /[\u0B80-\u0BFF]/;
                            const tamilBlocks = blocks.filter(function(b) { return tamilRegex.test(b.innerText || ''); });
                            const nonTamilBlocks = blocks.filter(function(b) { return !tamilRegex.test(b.innerText || ''); });

                            if (tamilBlocks.length > 0 && nonTamilBlocks.length > 0) {
                                if (mode === 'TamilOnly') {
                                    nonTamilBlocks.forEach(function(b) { b.style.display = 'none'; });
                                } else if (mode === 'TanglishOnly') {
                                    tamilBlocks.forEach(function(b) { b.style.display = 'none'; });
                                }
                            } else {
                                if (mode === 'TamilOnly') {
                                    blocks.slice(1).forEach(function(b) { b.style.display = 'none'; });
                                } else if (mode === 'TanglishOnly') {
                                    blocks.slice(0, 1).forEach(function(b) { b.style.display = 'none'; });
                                }
                            }
                        }

                        if (typeof applyScaling === 'function' && typeof window.__lastBibleSizeOffset === 'number') {
                            applyScaling(window.__lastBibleSizeOffset);
                        }
                    }
                };

                window.__setRehobothLanguageMode = function(mode) {
                    window.__rehobothLangMode = mode || 'Both';
                    window.__applyRehobothLanguageFilter();
                };

                window.addEventListener('DOMContentLoaded', function() {
                    window.__applyRehobothLanguageFilter();
                    if (window.chrome && window.chrome.webview) {
                        window.chrome.webview.postMessage('document_ready');
                    }
                });
            ";
        }

        private static string BuildDocumentLanguageInitScript(LanguageFilterMode mode)
        {
            string modeStr = mode.ToString();
            string immediateCss = mode switch
            {
                LanguageFilterMode.TamilOnly => ".tanglish-text, .tanglish, span.tanglish, span.tanglish-text, .lang-divider, hr.lang-divider { display: none !important; } .tamil-text { display: inline !important; }",
                LanguageFilterMode.TanglishOnly => ".tamil-text, .lang-divider, hr.lang-divider { display: none !important; } .tanglish-text, .tanglish, span.tanglish, span.tanglish-text { display: inline !important; color: white !important; }",
                _ => ""
            };

            return $@"
                window.__rehobothLangMode = '{modeStr}';
                (function() {{
                    var css = ""{immediateCss}"";
                    var attach = function() {{
                        var target = document.head || document.documentElement;
                        if (!target) return;
                        var el = document.getElementById('rehoboth-lang-filter-style');
                        if (!el) {{
                            el = document.createElement('style');
                            el.id = 'rehoboth-lang-filter-style';
                            target.appendChild(el);
                        }}
                        el.textContent = css;
                    }};
                    attach();
                    window.addEventListener('DOMContentLoaded', function() {{
                        attach();
                        if (typeof window.__applyRehobothLanguageFilter === 'function') {{
                            window.__applyRehobothLanguageFilter();
                        }}
                    }});
                }})();";
        }

        public async void ApplyLanguageFilterMode()
        {
            Dispatcher.Invoke(() =>
            {
                ApplyWpfLanguageFilter(this);
            });

            if (!_isWebViewReady || webView == null || webView.CoreWebView2 == null) return;

            try
            {
                if (!string.IsNullOrEmpty(_langInitScriptId))
                {
                    try { webView.CoreWebView2.RemoveScriptToExecuteOnDocumentCreated(_langInitScriptId); } catch { }
                }

                _langInitScriptId = await webView.CoreWebView2.AddScriptToExecuteOnDocumentCreatedAsync(BuildDocumentLanguageInitScript(_languageFilterMode));
                await webView.CoreWebView2.ExecuteScriptAsync($"if (typeof window.__setRehobothLanguageMode === 'function') {{ window.__setRehobothLanguageMode('{_languageFilterMode}'); }}");
            }
            catch { }
        }

        private void ApplyWpfLanguageFilter(DependencyObject parent)
        {
            if (parent == null || ReferenceEquals(parent, TopControlBar)) return;

            int count = VisualTreeHelper.GetChildrenCount(parent);
            for (int i = 0; i < count; i++)
            {
                var child = VisualTreeHelper.GetChild(parent, i);
                if (ReferenceEquals(child, TopControlBar)) continue;

                if (child is TextBlock tb)
                {
                    string tag = tb.Tag as string;
                    if (tag == "TamilLyric")
                    {
                        tb.Visibility = _languageFilterMode == LanguageFilterMode.TanglishOnly ? Visibility.Collapsed : Visibility.Visible;
                    }
                    else if (tag == "TanglishLyric")
                    {
                        tb.Visibility = _languageFilterMode == LanguageFilterMode.TamilOnly ? Visibility.Collapsed : Visibility.Visible;
                    }
                }
                else
                {
                    ApplyWpfLanguageFilter(child);
                }
            }
        }

        public void UpdateTanglishFont(string fontName = null)
        {
            if (string.IsNullOrWhiteSpace(fontName))
            {
                fontName = LiveStreamState.TanglishFont ?? "YouTube Sans Medium";
            }

            Dispatcher.Invoke(() =>
            {
                MainWindow.UpdateVisualTreeTanglishFont(this, fontName);

                if (webView != null && webView.CoreWebView2 != null)
                {
                    string safeFont = fontName.Replace("\"", "\\\"").Replace("'", "\\'");
                    string script = $@"(function() {{
                        const font = ""'{safeFont}', 'YouTube Sans Medium', 'Roboto', 'Helvetica', sans-serif"";
                        document.querySelectorAll('.tanglish-text, .tanglish, span.tanglish, span.tanglish-text').forEach(function(el) {{
                            el.style.setProperty('font-family', font, 'important');
                            el.style.setProperty('font-weight', '500', 'important');
                        }});
                        const liveText = document.getElementById('liveText') || document.getElementById('lyricsText');
                        if (liveText && !/[\u0B80-\u0BFF]/.test(liveText.innerText)) {{
                            liveText.style.setProperty('font-family', font, 'important');
                            liveText.style.setProperty('font-weight', '500', 'important');
                        }}
                    }})();";
                    webView.CoreWebView2.ExecuteScriptAsync(script);
                }
            });
        }

        public void NavigateToUri(string fileUri, bool forceReload = true)
        {
            if (string.IsNullOrWhiteSpace(fileUri)) return;
            _pendingUrl = fileUri;

            if (_isWebViewReady && webView != null && webView.CoreWebView2 != null)
            {
                if (forceReload || webView.Source == null || !webView.Source.AbsoluteUri.Equals(fileUri, StringComparison.OrdinalIgnoreCase))
                {
                    webView.CoreWebView2.Navigate(fileUri);
                }
            }
        }

        public void ExecuteScript(string script)
        {
            if (string.IsNullOrWhiteSpace(script)) return;
            if (_isWebViewReady && webView != null && webView.CoreWebView2 != null)
            {
                webView.CoreWebView2.ExecuteScriptAsync(script);
            }
        }

        public void SetupMonitor(int? monitorIndex = null)
        {
            int targetSlot = monitorIndex ?? _monitorIndex;
            _monitorIndex = targetSlot;
            MonitorHelper.PositionWindowOnSlot(this, targetSlot, _isDualMonitorActive);
        }

        public void RefreshBrowser()
        {
            if (webView != null && webView.CoreWebView2 != null)
            {
                webView.CoreWebView2.Reload();
            }
        }

        public void ToggleWindowState()
        {
            if (this.WindowState == WindowState.Maximized)
            {
                this.WindowState = WindowState.Normal;
            }
            else
            {
                this.WindowState = WindowState.Maximized;
            }
        }

        private void Window_PreviewMouseMove(object sender, MouseEventArgs e)
        {
            if (e.GetPosition(this).Y <= 65)
            {
                TopControlBar.Visibility = Visibility.Visible;
            }
            else
            {
                TopControlBar.Visibility = Visibility.Collapsed;
            }
        }

        private void TopControlBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ClickCount == 2)
            {
                ToggleWindowState();
                return;
            }

            if (e.ChangedButton == MouseButton.Left)
            {
                if (this.WindowState == WindowState.Maximized)
                {
                    Point mousePos = PointToScreen(e.GetPosition(this));
                    double percentHorizontal = e.GetPosition(this).X / Math.Max(1, this.ActualWidth);

                    this.WindowState = WindowState.Normal;
                    this.Left = mousePos.X - (this.ActualWidth * percentHorizontal);
                    this.Top = mousePos.Y - 15;
                }

                try
                {
                    this.DragMove();
                }
                catch
                {
                    // Catch exception if mouse button was already released
                }
            }
        }

        private void Window_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            TopControlBar_MouseLeftButtonDown(sender, e);
        }

        private void BtnMaximize_Click(object sender, RoutedEventArgs e)
        {
            ToggleWindowState();
        }

        private void BtnClose_Click(object sender, RoutedEventArgs e)
        {
            this.Close();
        }

        private void Window_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.F11)
            {
                ToggleWindowState();
                e.Handled = true;
            }
            else if (e.Key == Key.Escape)
            {
                if (this.WindowState == WindowState.Maximized)
                {
                    this.WindowState = WindowState.Normal;
                    e.Handled = true;
                }
            }
        }

        protected override void OnClosed(EventArgs e)
        {
            IsDisposed = true;
            base.OnClosed(e);
        }
    }
}

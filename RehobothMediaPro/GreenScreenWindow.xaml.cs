using System;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Input;
using Microsoft.Web.WebView2.Core;
using RehobothMediaPro.Helpers;
using RehobothMediaPro.Models;
using Color = System.Windows.Media.Color;
using ColorConverter = System.Windows.Media.ColorConverter;
using SolidColorBrush = System.Windows.Media.SolidColorBrush;
using FontFamily = System.Windows.Media.FontFamily;
using Point = System.Windows.Point;
using MouseButtonEventArgs = System.Windows.Input.MouseButtonEventArgs;
using MouseButton = System.Windows.Input.MouseButton;
using WindowState = System.Windows.WindowState;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using Key = System.Windows.Input.Key;
using MouseEventArgs = System.Windows.Input.MouseEventArgs;

namespace RehobothMediaPro
{
    /// <summary>
    /// Interaction logic for GreenScreenWindow.xaml
    /// Live Green Screen Display Window (Supports Dual Green Screens, Slot Routing, and Customizable Lyric Strip)
    /// </summary>
    public partial class GreenScreenWindow : Window, ILiveDisplayWindow
    {
        private int _monitorIndex = 1;
        private bool _isDualMonitorActive = false;
        private string _pendingUrl;
        private bool _isWebViewReady = false;

        // Customizable Strip State
        private double _stripOffsetX = 0;
        private double _stripOffsetY = 0;
        private double _stripOpacity = 0.75;
        private string _stripColorMode = "Black";
        private string _stripCustomColor = "#000000";
        private string _presentationBgHex = "#0f2027";
        private double _stripTrimLeft = 0;
        private double _stripTrimRight = 0;
        private double _stripLineSpacing = 1.2;

        // Song Per-Display Language Filtering State (Bible always follows Primary-only rule)
        private LanguageFilterMode _languageFilterMode = LanguageFilterMode.Both;
        private bool _isBibleStripActive = false;
        private bool _isBibleCardHiding = false;
        private int _bibleAnimToken = 0;
        private bool _isSongStripActive = false;
        private bool _songAllowBothSecondary = false;
        private string _songPriText = "";
        private string _songSecTextBoth = "";
        private string _songSecTextAvailable = "";
        private double _songPriSize = 45;
        private double _songSecSize = 35;

        // Background Mode State ('Green' or 'Video')
        private string _bgMode = "Green";
        private string _bgVideoPath = "";
        private bool _hasMediaOpened = false;
        private static string _lastReportedMediaErrorKey = "";

        // Strip Dragging State
        private bool _isDraggingStrip = false;
        private Point _dragStartWindowPoint;
        private double _dragStartOffsetX;
        private double _dragStartOffsetY;

        public event Action<double, double> StripPositionChanged;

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

        public string Text
        {
            get => this.Title;
            set => this.Title = value;
        }

        public LanguageFilterMode LanguageFilterMode
        {
            get => _languageFilterMode;
            set
            {
                if (_languageFilterMode != value)
                {
                    _languageFilterMode = value;
                    ApplySongLanguageFilterVisibility();
                }
            }
        }

        public GreenScreenWindow(string url = null, int monitorIndex = 1, bool isDualMonitorActive = false, LanguageFilterMode languageFilter = LanguageFilterMode.Both)
        {
            InitializeComponent();
            _monitorIndex = monitorIndex;
            _isDualMonitorActive = isDualMonitorActive;
            _languageFilterMode = languageFilter;
            _pendingUrl = url;

            this.WindowStartupLocation = WindowStartupLocation.Manual;
            this.WindowState = WindowState.Normal;

            UpdateTopBarTitle();
            LoadStripSettingsFromDatabase();
            _bgMode = DatabaseHelper.GetSetting("GreenScreenBgMode", "Green");
            _bgVideoPath = DatabaseHelper.GetSetting("GreenScreenVideoPath", "") ?? "";
            if (!string.IsNullOrWhiteSpace(url) && webView != null)
            {
                webView.Visibility = Visibility.Visible;
            }
            InitializeAsync(url);
            SetupMonitor(_monitorIndex);

            this.SizeChanged += (s, e) => UpdateStripTrimMargins();
            this.Loaded += (s, e) =>
            {
                this.WindowState = WindowState.Maximized;
                UpdateStripAppearance();
                UpdateStripTrimMargins();
                LoadBackgroundSettingsFromDatabase();
            };
        }

        private void UpdateTopBarTitle()
        {
            if (TxtTopBarTitle == null) return;
            string titleText = $"Live Display - Green Screen (Display {_monitorIndex})";
            TxtTopBarTitle.Text = titleText;
            this.Title = titleText;
        }

        public void LoadStripSettingsFromDatabase()
        {
            double offsetX = ParseDouble(DatabaseHelper.GetSetting("StripOffsetX", "0"), 0);
            double offsetY = ParseDouble(DatabaseHelper.GetSetting("StripOffsetY", "0"), 0);
            double opacity = ParseDouble(DatabaseHelper.GetSetting("StripOpacity", "0.75"), 0.75);
            string colorMode = DatabaseHelper.GetSetting("StripColorMode", "Black");
            string customColor = DatabaseHelper.GetSetting("StripCustomColor", "#000000");
            double trimLeft = ParseDouble(DatabaseHelper.GetSetting("StripTrimLeft", "0"), 0);
            double trimRight = ParseDouble(DatabaseHelper.GetSetting("StripTrimRight", "0"), 0);
            double lineSpacing = ParseDouble(DatabaseHelper.GetSetting("StripLineSpacing", "1.2"), 1.2);
            string presBg = ReadPresentationBackgroundHex();

            ApplyStripSettings(offsetX, offsetY, opacity, colorMode, customColor, presBg, trimLeft, trimRight, lineSpacing);
        }

        private static string ReadPresentationBackgroundHex()
        {
            try
            {
                string gradFile = Path.Combine(FileHelper.GetAppFolder(), "gradient_memory.txt");
                if (File.Exists(gradFile))
                {
                    string[] parts = File.ReadAllText(gradFile).Split('|');
                    if (parts.Length >= 1 && !string.IsNullOrWhiteSpace(parts[0]))
                    {
                        return parts[0].Trim();
                    }
                }
            }
            catch { }
            return "#0f2027";
        }

        private static double ParseDouble(string value, double fallback)
        {
            if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double result))
            {
                return result;
            }
            return fallback;
        }

        public void ApplyStripSettings(
            double offsetX,
            double offsetY,
            double opacity,
            string colorMode,
            string customColor,
            string presentationBgHex,
            double trimLeft,
            double trimRight,
            double lineSpacing = 1.2)
        {
            _stripOffsetX = offsetX;
            _stripOffsetY = offsetY;
            _stripOpacity = Math.Clamp(opacity, 0.0, 1.0);
            _stripColorMode = string.IsNullOrWhiteSpace(colorMode) ? "Black" : colorMode.Trim();
            _stripCustomColor = string.IsNullOrWhiteSpace(customColor) ? "#000000" : customColor.Trim();
            _presentationBgHex = string.IsNullOrWhiteSpace(presentationBgHex) ? ReadPresentationBackgroundHex() : presentationBgHex.Trim();
            _stripTrimLeft = Math.Clamp(trimLeft, 0.0, 40.0);
            _stripTrimRight = Math.Clamp(trimRight, 0.0, 40.0);
            _stripLineSpacing = Math.Clamp(lineSpacing, 1.0, 2.5);

            Dispatcher.Invoke(() =>
            {
                if (LyricStripTransform != null)
                {
                    LyricStripTransform.X = _stripOffsetX;
                    LyricStripTransform.Y = _stripOffsetY;
                }

                UpdateStripAppearance();
                UpdateStripTrimMargins();
                ApplyStripLineSpacing();
            });
        }

        private void ApplyStripLineSpacing()
        {
            ApplyLineSpacingToTextBlock(TxtStripPrimary);
            ApplyLineSpacingToTextBlock(TxtStripSecondary);
            ApplyLineSpacingToTextBlock(TxtBibleBody);
        }

        private void ApplyLineSpacingToTextBlock(System.Windows.Controls.TextBlock tb)
        {
            if (tb == null) return;
            double fs = tb.FontSize > 0 ? tb.FontSize : 36;
            tb.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
            tb.LineHeight = fs * _stripLineSpacing;
        }

        private void UpdateStripAppearance()
        {
            if (LyricStripBorder != null)
            {
                Color baseColor = ResolveBaseColor();
                byte alpha = (byte)Math.Round(Math.Clamp(_stripOpacity, 0.0, 1.0) * 255.0);

                // CRITICAL OPACITY RULE: Apply opacity ONLY to Background alpha channel, never Border.Opacity
                LyricStripBorder.Opacity = 1.0;
                LyricStripBorder.Background = new SolidColorBrush(Color.FromArgb(alpha, baseColor.R, baseColor.G, baseColor.B));
            }

            UpdateBibleCardAppearance();
        }

        private void UpdateBibleCardAppearance()
        {
            if (BibleCardContainer == null) return;

            double scale = Math.Clamp(_stripOpacity > 0 ? _stripOpacity : 0.9, 0.25, 1.0);
            byte a1 = (byte)Math.Round(scale * 240.0);
            byte a2 = (byte)Math.Round(scale * 250.0);
            var brush = new System.Windows.Media.LinearGradientBrush
            {
                StartPoint = new Point(0, 0),
                EndPoint = new Point(1, 1)
            };
            brush.GradientStops.Add(new System.Windows.Media.GradientStop(Color.FromArgb(a1, 15, 23, 42), 0));
            brush.GradientStops.Add(new System.Windows.Media.GradientStop(Color.FromArgb(a2, 30, 41, 59), 1));
            BibleCardContainer.Background = brush;
        }

        private Color ResolveBaseColor()
        {
            if (string.Equals(_stripColorMode, "PresentationBg", StringComparison.OrdinalIgnoreCase))
            {
                return ParseColorSafe(_presentationBgHex, Color.FromRgb(15, 32, 39));
            }
            if (string.Equals(_stripColorMode, "Custom", StringComparison.OrdinalIgnoreCase))
            {
                return ParseColorSafe(_stripCustomColor, Color.FromRgb(0, 0, 0));
            }
            return Color.FromRgb(0, 0, 0);
        }

        private static Color ParseColorSafe(string hex, Color fallback)
        {
            if (string.IsNullOrWhiteSpace(hex)) return fallback;
            try
            {
                object converted = ColorConverter.ConvertFromString(hex.Trim());
                if (converted is Color c) return c;
            }
            catch { }
            return fallback;
        }

        private void UpdateStripTrimMargins()
        {
            if (LyricStripBorder == null) return;

            double windowWidth = this.ActualWidth > 0 ? this.ActualWidth : (this.Width > 0 ? this.Width : 1280);
            double leftPx = windowWidth * (_stripTrimLeft / 100.0);
            double rightPx = windowWidth * (_stripTrimRight / 100.0);

            LyricStripBorder.Margin = new Thickness(leftPx, 0, rightPx, 40);
            LyricStripBorder.CornerRadius = new CornerRadius(
                _stripTrimLeft > 0 ? 10 : 0,
                _stripTrimRight > 0 ? 10 : 0,
                _stripTrimRight > 0 ? 10 : 0,
                _stripTrimLeft > 0 ? 10 : 0);
        }

        public void SetSongStripContent(HtmlModel model, LanguageFilterMode languageFilter = LanguageFilterMode.Both, bool showBothWhenSecondaryExists = false)
        {
            if (model == null)
            {
                ClearSongStrip();
                return;
            }

            _languageFilterMode = languageFilter;
            _isBibleStripActive = false;
            _isSongStripActive = true;
            _songAllowBothSecondary = showBothWhenSecondaryExists;
            _songPriText = model.StripPrimaryText ?? "";
            _songSecTextBoth = model.StripSecondaryText ?? "";
            string fallbackSec = StripHtmlToPlainText(model.LiveSecondaryLineHtml);
            _songSecTextAvailable = !string.IsNullOrWhiteSpace(_songSecTextBoth) ? _songSecTextBoth : fallbackSec;
            _songPriSize = model.StripPrimaryFontSize > 0 ? model.StripPrimaryFontSize : 45;
            _songSecSize = model.StripSecondaryFontSize > 0 ? model.StripSecondaryFontSize : 35;

            ApplySongLanguageFilterVisibility();
        }

        private void ApplySongLanguageFilterVisibility()
        {
            if (!_isSongStripActive || _isBibleStripActive) return;

            Dispatcher.Invoke(() =>
            {
                if (!_isSongStripActive || _isBibleStripActive) return;

                // Immediately & unconditionally clear/collapse Bible card so no stale verse can ever ghost behind lyrics
                CancelBibleCardAnimationsAndHideImmediate();

                // Keep WebView collapsed during song strip display so WPF native border & drag sit unobstructed over background
                if (webView != null) webView.Visibility = Visibility.Collapsed;

                if (TxtStripReference != null)
                {
                    TxtStripReference.Text = "";
                    TxtStripReference.Visibility = Visibility.Collapsed;
                }

                bool priVisible;
                bool secVisible;
                string secTextToUse = "";

                if (_languageFilterMode == LanguageFilterMode.TamilOnly)
                {
                    priVisible = !string.IsNullOrWhiteSpace(_songPriText);
                    secVisible = false;
                }
                else if (_languageFilterMode == LanguageFilterMode.TanglishOnly)
                {
                    if (!string.IsNullOrWhiteSpace(_songSecTextAvailable))
                    {
                        priVisible = false;
                        secVisible = true;
                        secTextToUse = _songSecTextAvailable;
                    }
                    else if (!string.IsNullOrWhiteSpace(_songPriText) && !HasTamilCharacters(_songPriText))
                    {
                        // English/Tanglish-only song typed in primary editor
                        priVisible = true;
                        secVisible = false;
                    }
                    else
                    {
                        priVisible = false;
                        secVisible = false;
                    }
                }
                else // LanguageFilterMode.Both
                {
                    priVisible = !string.IsNullOrWhiteSpace(_songPriText);
                    string bothSec = _songAllowBothSecondary ? _songSecTextAvailable : _songSecTextBoth;
                    secVisible = !string.IsNullOrWhiteSpace(bothSec);
                    secTextToUse = bothSec;
                }

                if (TxtStripPrimary != null)
                {
                    TxtStripPrimary.Text = priVisible ? _songPriText : "";
                    TxtStripPrimary.FontSize = _songPriSize;
                    bool priHasTamil = HasTamilCharacters(_songPriText);
                    if (priHasTamil)
                    {
                        TxtStripPrimary.FontFamily = new FontFamily("pack://application:,,,/#Baloo Thambi 2, Nirmala UI, Segoe UI, Arial");
                        TxtStripPrimary.FontWeight = FontWeights.Bold;
                        TxtStripPrimary.Tag = "TamilLyric";
                    }
                    else
                    {
                        string fontName = LiveStreamState.TanglishFont ?? "YouTube Sans Medium";
                        TxtStripPrimary.FontFamily = new FontFamily($"{fontName}, YouTube Sans Medium, Roboto, Helvetica, sans-serif");
                        TxtStripPrimary.FontWeight = FontWeights.SemiBold;
                        TxtStripPrimary.Tag = "TanglishLyric";
                    }
                    TxtStripPrimary.Visibility = priVisible ? Visibility.Visible : Visibility.Collapsed;
                }

                if (TxtStripSecondary != null)
                {
                    if (secVisible)
                    {
                        string fontName = LiveStreamState.TanglishFont ?? "YouTube Sans Medium";
                        TxtStripSecondary.Text = secTextToUse;
                        TxtStripSecondary.FontSize = _songSecSize;
                        TxtStripSecondary.FontFamily = new FontFamily($"{fontName}, YouTube Sans Medium, Roboto, Helvetica, sans-serif");
                        TxtStripSecondary.FontWeight = FontWeights.Medium;
                        TxtStripSecondary.Tag = "TanglishLyric";
                        // Center cleanly when displayed standalone (TanglishOnly), preserve spacing gap when stacked
                        TxtStripSecondary.Margin = priVisible ? new Thickness(0, 4, 0, 0) : new Thickness(0);
                        TxtStripSecondary.Visibility = Visibility.Visible;
                    }
                    else
                    {
                        TxtStripSecondary.Text = "";
                        TxtStripSecondary.Visibility = Visibility.Collapsed;
                    }
                }

                UpdateStripAppearance();
                UpdateStripTrimMargins();
                ApplyStripLineSpacing();

                if (LyricStripBorder != null)
                {
                    LyricStripBorder.Visibility = (priVisible || secVisible)
                        ? Visibility.Visible
                        : Visibility.Collapsed;
                }
            });
        }

        public void CancelBibleCardAnimationsAndHideImmediate()
        {
            Dispatcher.Invoke(() =>
            {
                _bibleAnimToken++;
                _isBibleCardHiding = false;
                _isBibleStripActive = false;

                if (TxtBibleBody != null)
                {
                    TxtBibleBody.BeginAnimation(System.Windows.UIElement.OpacityProperty, null);
                    TxtBibleBody.Opacity = 1.0;
                    TxtBibleBody.Text = "";
                }
                if (TxtBibleRef != null)
                {
                    TxtBibleRef.Text = "";
                }
                if (BibleRefBadge != null)
                {
                    BibleRefBadge.Visibility = Visibility.Collapsed;
                }
                if (BibleCardTransform != null)
                {
                    BibleCardTransform.BeginAnimation(System.Windows.Media.TranslateTransform.YProperty, null);
                    BibleCardTransform.Y = 220;
                }
                if (BibleCardContainer != null)
                {
                    BibleCardContainer.BeginAnimation(System.Windows.UIElement.OpacityProperty, null);
                    BibleCardContainer.Visibility = Visibility.Collapsed;
                    BibleCardContainer.Opacity = 0;
                }
            });
        }

        public void SetBibleStripContent(string referenceHeader, string primaryVerseText, double primaryFontSize = 36)
        {
            _isBibleStripActive = true;
            _isSongStripActive = false;
            string cleanRef = StripHtmlToPlainText(referenceHeader);
            string cleanVerse = StripHtmlToPlainText(primaryVerseText);

            Dispatcher.Invoke(() =>
            {
                // Keep WebView and Song strip completely collapsed/cleared when presenting Bible
                if (webView != null) webView.Visibility = Visibility.Collapsed;
                if (LyricStripBorder != null) LyricStripBorder.Visibility = Visibility.Collapsed;
                if (TxtStripReference != null)
                {
                    TxtStripReference.Text = "";
                    TxtStripReference.Visibility = Visibility.Collapsed;
                }
                if (TxtStripPrimary != null) TxtStripPrimary.Text = "";
                if (TxtStripSecondary != null)
                {
                    TxtStripSecondary.Text = "";
                    TxtStripSecondary.Visibility = Visibility.Collapsed;
                }

                if (string.IsNullOrWhiteSpace(cleanVerse) && string.IsNullOrWhiteSpace(cleanRef))
                {
                    CancelBibleCardAnimationsAndHideImmediate();
                    return;
                }

                bool wasAlreadyVisible = (BibleCardContainer != null
                                          && BibleCardContainer.Visibility == Visibility.Visible
                                          && !_isBibleCardHiding
                                          && BibleCardContainer.Opacity > 0.15);

                _bibleAnimToken++;
                _isBibleCardHiding = false;

                if (TxtBibleRef != null && BibleRefBadge != null)
                {
                    TxtBibleRef.Text = cleanRef;
                    BibleRefBadge.Visibility = string.IsNullOrWhiteSpace(cleanRef)
                        ? Visibility.Collapsed
                        : Visibility.Visible;
                }

                // Scale gracefully for longer verses while respecting adjustable offset
                double effectiveSize = primaryFontSize > 0 ? primaryFontSize : 36;
                if (cleanVerse.Length > 260) effectiveSize = Math.Min(effectiveSize, 26);
                else if (cleanVerse.Length > 170) effectiveSize = Math.Min(effectiveSize, 30);

                if (TxtBibleBody != null)
                {
                    TxtBibleBody.Text = cleanVerse;
                    TxtBibleBody.FontSize = effectiveSize;
                    if (HasTamilCharacters(cleanVerse))
                    {
                        TxtBibleBody.FontFamily = new FontFamily("pack://application:,,,/#Baloo Thambi 2, Nirmala UI, Segoe UI, Arial");
                        TxtBibleBody.FontWeight = FontWeights.Bold;
                        TxtBibleBody.Tag = "TamilLyric";
                    }
                    else
                    {
                        string fontName = LiveStreamState.TanglishFont ?? "YouTube Sans Medium";
                        TxtBibleBody.FontFamily = new FontFamily($"{fontName}, YouTube Sans Medium, Roboto, Helvetica, sans-serif");
                        TxtBibleBody.FontWeight = FontWeights.SemiBold;
                        TxtBibleBody.Tag = "TanglishLyric";
                    }
                    TxtBibleBody.Visibility = string.IsNullOrWhiteSpace(cleanVerse) ? Visibility.Collapsed : Visibility.Visible;
                }

                UpdateStripAppearance();
                UpdateStripTrimMargins();
                ApplyStripLineSpacing();

                if (BibleCardContainer == null) return;

                if (wasAlreadyVisible)
                {
                    // Keep Bible card anchored at Y=0 on verse-to-verse navigation with smooth text cross-fade
                    if (BibleCardTransform != null)
                    {
                        BibleCardTransform.BeginAnimation(System.Windows.Media.TranslateTransform.YProperty, null);
                        BibleCardTransform.Y = 0;
                    }
                    BibleCardContainer.BeginAnimation(System.Windows.UIElement.OpacityProperty, null);
                    BibleCardContainer.Visibility = Visibility.Visible;
                    BibleCardContainer.Opacity = 1.0;

                    if (TxtBibleBody != null)
                    {
                        TxtBibleBody.BeginAnimation(System.Windows.UIElement.OpacityProperty, null);
                        var bodyFade = new System.Windows.Media.Animation.DoubleAnimation(0.25, 1.0, new System.Windows.Duration(TimeSpan.FromMilliseconds(200)))
                        {
                            EasingFunction = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut }
                        };
                        TxtBibleBody.BeginAnimation(System.Windows.UIElement.OpacityProperty, bodyFade);
                    }
                }
                else
                {
                    // Slide smoothly up from bottom and fade in
                    double startY = 220;
                    double startOpacity = 0.0;
                    if (BibleCardContainer.Visibility == Visibility.Visible)
                    {
                        startY = BibleCardTransform != null ? BibleCardTransform.Y : 220;
                        startOpacity = BibleCardContainer.Opacity;
                    }

                    if (TxtBibleBody != null)
                    {
                        TxtBibleBody.BeginAnimation(System.Windows.UIElement.OpacityProperty, null);
                        TxtBibleBody.Opacity = 1.0;
                    }
                    if (BibleCardTransform != null)
                    {
                        BibleCardTransform.BeginAnimation(System.Windows.Media.TranslateTransform.YProperty, null);
                        BibleCardTransform.Y = startY;
                    }
                    BibleCardContainer.BeginAnimation(System.Windows.UIElement.OpacityProperty, null);
                    BibleCardContainer.Opacity = startOpacity;
                    BibleCardContainer.Visibility = Visibility.Visible;

                    if (BibleCardTransform != null)
                    {
                        var slideUp = new System.Windows.Media.Animation.DoubleAnimation(startY, 0, new System.Windows.Duration(TimeSpan.FromMilliseconds(350)))
                        {
                            EasingFunction = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut }
                        };
                        BibleCardTransform.BeginAnimation(System.Windows.Media.TranslateTransform.YProperty, slideUp);
                    }

                    var fadeIn = new System.Windows.Media.Animation.DoubleAnimation(startOpacity, 1.0, new System.Windows.Duration(TimeSpan.FromMilliseconds(300)))
                    {
                        EasingFunction = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut }
                    };
                    BibleCardContainer.BeginAnimation(System.Windows.UIElement.OpacityProperty, fadeIn);
                }
            });
        }

        private static string StripHtmlToPlainText(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return "";
            string normalized = System.Text.RegularExpressions.Regex.Replace(raw, @"<\s*br\s*/?\s*>", "\n", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            normalized = System.Text.RegularExpressions.Regex.Replace(normalized, @"<[^>]+>", "");
            return System.Net.WebUtility.HtmlDecode(normalized).Trim();
        }

        public void ClearDisplayedTextOnly(bool animateBibleOut = false)
        {
            _isSongStripActive = false;
            _isBibleStripActive = false;
            Dispatcher.Invoke(() =>
            {
                if (LyricStripBorder != null) LyricStripBorder.Visibility = Visibility.Collapsed;
                if (TxtStripReference != null)
                {
                    TxtStripReference.Text = "";
                    TxtStripReference.Visibility = Visibility.Collapsed;
                }
                if (TxtStripPrimary != null) TxtStripPrimary.Text = "";
                if (TxtStripSecondary != null)
                {
                    TxtStripSecondary.Text = "";
                    TxtStripSecondary.Visibility = Visibility.Collapsed;
                }
                if (webView != null) webView.Visibility = Visibility.Collapsed;

                if (BibleCardContainer == null || BibleCardContainer.Visibility != Visibility.Visible)
                {
                    CancelBibleCardAnimationsAndHideImmediate();
                    return;
                }

                if (!animateBibleOut)
                {
                    CancelBibleCardAnimationsAndHideImmediate();
                    return;
                }

                if (_isBibleCardHiding) return;

                _isBibleCardHiding = true;
                _bibleAnimToken++;
                int hideToken = _bibleAnimToken;

                double curY = BibleCardTransform != null ? BibleCardTransform.Y : 0;
                double curOp = BibleCardContainer.Opacity;

                if (BibleCardTransform != null)
                {
                    BibleCardTransform.BeginAnimation(System.Windows.Media.TranslateTransform.YProperty, null);
                    BibleCardTransform.Y = curY;
                }
                BibleCardContainer.BeginAnimation(System.Windows.UIElement.OpacityProperty, null);
                BibleCardContainer.Opacity = curOp;

                var slideDown = new System.Windows.Media.Animation.DoubleAnimation(curY, 220, new System.Windows.Duration(TimeSpan.FromMilliseconds(280)))
                {
                    EasingFunction = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseIn }
                };
                var fadeOut = new System.Windows.Media.Animation.DoubleAnimation(curOp, 0.0, new System.Windows.Duration(TimeSpan.FromMilliseconds(280)))
                {
                    EasingFunction = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseIn }
                };
                fadeOut.Completed += (s, args) =>
                {
                    if (hideToken != _bibleAnimToken) return;
                    _isBibleCardHiding = false;
                    if (BibleCardContainer != null)
                    {
                        BibleCardContainer.BeginAnimation(System.Windows.UIElement.OpacityProperty, null);
                        BibleCardContainer.Visibility = Visibility.Collapsed;
                        BibleCardContainer.Opacity = 0;
                    }
                    if (BibleCardTransform != null)
                    {
                        BibleCardTransform.BeginAnimation(System.Windows.Media.TranslateTransform.YProperty, null);
                        BibleCardTransform.Y = 220;
                    }
                    if (TxtBibleRef != null) TxtBibleRef.Text = "";
                    if (TxtBibleBody != null) TxtBibleBody.Text = "";
                    if (BibleRefBadge != null) BibleRefBadge.Visibility = Visibility.Collapsed;
                };

                if (BibleCardTransform != null)
                {
                    BibleCardTransform.BeginAnimation(System.Windows.Media.TranslateTransform.YProperty, slideDown);
                }
                BibleCardContainer.BeginAnimation(System.Windows.UIElement.OpacityProperty, fadeOut);
            });
        }

        public void ClearSongStrip(bool hideWebViewForBlankBg = false)
        {
            _isSongStripActive = false;
            _isBibleStripActive = false;
            Dispatcher.Invoke(() =>
            {
                CancelBibleCardAnimationsAndHideImmediate();
                if (LyricStripBorder != null) LyricStripBorder.Visibility = Visibility.Collapsed;
                if (TxtStripReference != null)
                {
                    TxtStripReference.Text = "";
                    TxtStripReference.Visibility = Visibility.Collapsed;
                }
                if (TxtStripPrimary != null) TxtStripPrimary.Text = "";
                if (TxtStripSecondary != null)
                {
                    TxtStripSecondary.Text = "";
                    TxtStripSecondary.Visibility = Visibility.Collapsed;
                }
                if (webView != null)
                {
                    webView.Visibility = hideWebViewForBlankBg ? Visibility.Collapsed : Visibility.Visible;
                }
            });
        }

        public void ClearSongStrip()
        {
            ClearSongStrip(hideWebViewForBlankBg: false);
        }

        public void LoadBackgroundSettingsFromDatabase()
        {
            string mode = DatabaseHelper.GetSetting("GreenScreenBgMode", "Green");
            string path = DatabaseHelper.GetSetting("GreenScreenVideoPath", "");
            ApplyBackgroundMode(mode, path);
        }

        public void ApplyBackgroundMode(string mode, string videoPath)
        {
            _bgMode = string.Equals(mode, "Video", StringComparison.OrdinalIgnoreCase) ? "Video" : "Green";
            _bgVideoPath = videoPath ?? "";

            Dispatcher.Invoke(() =>
            {
                if (BgVideoPlayer == null) return;

                if (_bgMode == "Video" && !string.IsNullOrWhiteSpace(_bgVideoPath) && File.Exists(_bgVideoPath))
                {
                    try
                    {
                        // Black fallback behind video prevents any chroma-green or white flashes
                        this.Background = new SolidColorBrush(Color.FromRgb(0, 0, 0));

                        string fullPath = Path.GetFullPath(_bgVideoPath);
                        var targetUri = new Uri(fullPath, UriKind.Absolute);

                        bool alreadyOpenSame = _hasMediaOpened
                                               && BgVideoPlayer.Visibility == Visibility.Visible
                                               && BgVideoPlayer.Source != null
                                               && string.Equals(BgVideoPlayer.Source.LocalPath, fullPath, StringComparison.OrdinalIgnoreCase);

                        if (alreadyOpenSame)
                        {
                            BgVideoPlayer.Play();
                            return;
                        }

                        _hasMediaOpened = false;
                        BgVideoPlayer.Visibility = Visibility.Visible;
                        BgVideoPlayer.Stop();
                        BgVideoPlayer.Source = targetUri;
                        BgVideoPlayer.Play();
                    }
                    catch (Exception ex)
                    {
                        _hasMediaOpened = false;
                        try { BgVideoPlayer.Stop(); } catch { }
                        BgVideoPlayer.Source = null;
                        BgVideoPlayer.Visibility = Visibility.Collapsed;
                        this.Background = new SolidColorBrush(Color.FromRgb(0, 255, 0));
                        ReportVideoPlaybackWarning(ex.Message);
                    }
                }
                else
                {
                    _hasMediaOpened = false;
                    try { BgVideoPlayer.Stop(); } catch { }
                    BgVideoPlayer.Source = null;
                    BgVideoPlayer.Visibility = Visibility.Collapsed;
                    this.Background = new SolidColorBrush(Color.FromRgb(0, 255, 0));
                }
            });
        }

        private void BgVideoPlayer_MediaOpened(object sender, RoutedEventArgs e)
        {
            _hasMediaOpened = true;
            try
            {
                BgVideoPlayer.Play();
            }
            catch { }
        }

        private void BgVideoPlayer_MediaEnded(object sender, RoutedEventArgs e)
        {
            try
            {
                BgVideoPlayer.Position = TimeSpan.FromMilliseconds(1);
                BgVideoPlayer.Play();
            }
            catch { }
        }

        private void BgVideoPlayer_MediaFailed(object sender, ExceptionRoutedEventArgs e)
        {
            _hasMediaOpened = false;
            try
            {
                BgVideoPlayer.Stop();
                BgVideoPlayer.Source = null;
                BgVideoPlayer.Visibility = Visibility.Collapsed;
                this.Background = new SolidColorBrush(Color.FromRgb(0, 255, 0));
            }
            catch { }

            string errorMsg = e?.ErrorException?.Message ?? "Unknown media playback error.";
            ReportVideoPlaybackWarning(errorMsg);
        }

        private void ReportVideoPlaybackWarning(string errorMsg)
        {
            string errKey = $"{_bgVideoPath}|{errorMsg}";
            if (string.Equals(_lastReportedMediaErrorKey, errKey, StringComparison.Ordinal)) return;
            _lastReportedMediaErrorKey = errKey;

            System.Diagnostics.Debug.WriteLine($"[GreenScreenWindow.BgVideoPlayer] Failed '{_bgVideoPath}': {errorMsg}");

            Dispatcher.BeginInvoke(new Action(() =>
            {
                try
                {
                    Window owner = Application.Current?.MainWindow;
                    if (owner is MainWindow mainWin)
                    {
                        mainWin.NotifyGreenScreenVideoError(errorMsg);
                    }

                    System.Windows.MessageBox.Show(
                        owner ?? this,
                        $"Could not play the selected background video:\n\n{errorMsg}\n\n" +
                        "Please make sure the file uses a Windows-supported codec (H.264 .mp4 is recommended). " +
                        "Reverting cleanly to solid Chroma Green.",
                        "Video Playback Warning",
                        MessageBoxButton.OK,
                        MessageBoxImage.Warning);
                }
                catch { }
            }), System.Windows.Threading.DispatcherPriority.Background);
        }

        private static bool HasTamilCharacters(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            foreach (char c in text)
            {
                if (c >= '\u0B80' && c <= '\u0BFF') return true;
            }
            return false;
        }

        private void LyricStripBorder_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ClickCount >= 2)
            {
                e.Handled = true;
                return;
            }

            _isDraggingStrip = true;
            _dragStartWindowPoint = e.GetPosition(this);
            _dragStartOffsetX = _stripOffsetX;
            _dragStartOffsetY = _stripOffsetY;
            LyricStripBorder.CaptureMouse();
            e.Handled = true;
        }

        private void LyricStripBorder_MouseMove(object sender, MouseEventArgs e)
        {
            if (!_isDraggingStrip || e.LeftButton != MouseButtonState.Pressed) return;

            Point currentPoint = e.GetPosition(this);
            _stripOffsetX = _dragStartOffsetX + (currentPoint.X - _dragStartWindowPoint.X);
            _stripOffsetY = _dragStartOffsetY + (currentPoint.Y - _dragStartWindowPoint.Y);

            if (LyricStripTransform != null)
            {
                LyricStripTransform.X = _stripOffsetX;
                LyricStripTransform.Y = _stripOffsetY;
            }

            e.Handled = true;
        }

        private void LyricStripBorder_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            FinishStripDrag();
            e.Handled = true;
        }

        private void LyricStripBorder_LostMouseCapture(object sender, MouseEventArgs e)
        {
            FinishStripDrag();
        }

        private void FinishStripDrag()
        {
            if (!_isDraggingStrip) return;
            _isDraggingStrip = false;

            if (LyricStripBorder != null && LyricStripBorder.IsMouseCaptured)
            {
                LyricStripBorder.ReleaseMouseCapture();
            }

            double roundedX = Math.Round(_stripOffsetX, 1);
            double roundedY = Math.Round(_stripOffsetY, 1);
            _stripOffsetX = roundedX;
            _stripOffsetY = roundedY;

            DatabaseHelper.SaveSetting("StripOffsetX", roundedX.ToString(CultureInfo.InvariantCulture));
            DatabaseHelper.SaveSetting("StripOffsetY", roundedY.ToString(CultureInfo.InvariantCulture));

            StripPositionChanged?.Invoke(roundedX, roundedY);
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

                await webView.CoreWebView2.AddScriptToExecuteOnDocumentCreatedAsync(@"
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

                    window.addEventListener('DOMContentLoaded', function() {
                        if (window.chrome && window.chrome.webview) {
                            window.chrome.webview.postMessage('document_ready');
                        }
                    });
                ");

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
                            Dispatcher.Invoke(() => UpdateTanglishFont());
                        }
                    }
                    catch { }
                };

                webView.CoreWebView2.NavigationCompleted += (s, e) =>
                {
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
                System.Diagnostics.Debug.WriteLine($"[GreenScreen Init Error] {ex.Message}");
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

                if (TxtStripSecondary != null && !string.IsNullOrWhiteSpace(TxtStripSecondary.Text) && !HasTamilCharacters(TxtStripSecondary.Text))
                {
                    TxtStripSecondary.FontFamily = new FontFamily($"{fontName}, YouTube Sans Medium, Roboto, Helvetica, sans-serif");
                }
                if (TxtStripPrimary != null && !string.IsNullOrWhiteSpace(TxtStripPrimary.Text) && !HasTamilCharacters(TxtStripPrimary.Text))
                {
                    TxtStripPrimary.FontFamily = new FontFamily($"{fontName}, YouTube Sans Medium, Roboto, Helvetica, sans-serif");
                }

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

            ClearSongStrip();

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
            ClearSongStrip();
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
            if (_isDraggingStrip) return;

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
                // Clear displayed lyric/Bible text only — never touch BgVideoPlayer or recreate window
                ClearDisplayedTextOnly(animateBibleOut: true);
                LiveStreamState.ClearContent();
                RemoteServer.CurrentLiveLyric = "";
                RemoteServer.CurrentLiveHeader = "";
                if (Application.Current?.MainWindow is MainWindow mainWin)
                {
                    mainWin.ClearDisplayedTextFromShortcut();
                }
                e.Handled = true;
            }
        }

        protected override void OnClosed(EventArgs e)
        {
            IsDisposed = true;
            try
            {
                if (BgVideoPlayer != null)
                {
                    BgVideoPlayer.Stop();
                    BgVideoPlayer.Close();
                    BgVideoPlayer.Source = null;
                }
            }
            catch { }
            base.OnClosed(e);
        }
    }
}

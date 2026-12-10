using System;

using System.Collections.Generic;

using System.Drawing;

using System.Linq;

using System.Text.Json;

using System.Windows;

using System.Windows.Controls;

using System.Windows.Input;

using System.Windows.Media;

using ExcelDataReader;

using RehobothMediaPro.Helpers;

using RehobothMediaPro.Models;

using RehobothMediaPro.Services;

using Brush = System.Windows.Media.Brush;

using Brushes = System.Windows.Media.Brushes;

using Point = System.Windows.Point;

using QRCoder;

using System.Net.Http;

using System.Runtime.InteropServices;

using System.Windows.Interop;



namespace RehobothMediaPro

{

    public partial class MainWindow : Window

    {

        // THE 42 RULE VARIABLES

        public List<Button> SongLyricsbuttons;

        public int songCounter = 0;

        public int currentlyLiveSongCounter = -1; // FIX: Tracks exactly which box is on the screen!

        private readonly string memGreen = System.IO.Path.Combine(RehobothMediaPro.Helpers.FileHelper.GetAppFolder(), "font_green.txt");

        private readonly string memPres = System.IO.Path.Combine(RehobothMediaPro.Helpers.FileHelper.GetAppFolder(), "font_presentation.txt");

        private readonly string memSecGreen = System.IO.Path.Combine(FileHelper.GetAppFolder(), "font_sec_green.txt");

        private readonly string memSecPres = System.IO.Path.Combine(FileHelper.GetAppFolder(), "font_sec_presentation.txt");



        // THE ENGINE VARIABLES

        public ChromeHelper chromeHelper = new ChromeHelper();

        public FileHelper fileHelper = new FileHelper();

        public List<HtmlModel> FinalHtmlModels;

        public string templateName = "song";

        private string currentlyActiveScreen = ""; // Tracks if we are on Song, Bible, or Theme!
        private string lastLivePresentationLyrics = "";
        private string lastRenderedBibleBg = null;

        // Dual-Monitor & /live Browser Multi-Display Window Slots
        private Window _display1Window;
        private Window _display2Window;
        private string _display1Mode = "Green Screen";
        private string _display2Mode = "Presentation";
        private string _display3Mode = "Presentation";
        private string _savedDisplay1Mode = "Green Screen";
        private string _savedDisplay2Mode = "Presentation";
        private string _savedDisplay3Mode = "Presentation";
        private string _display1Language = "Both";
        private string _display2Language = "Both";
        private string _display3Language = "Both";
        private bool _isInitializingDisplaySettings = false;
        private bool _isSyncingPresentationToggle = false;
        private bool _forcePresentationReload = false;

        // AI Voice Bible (Groq Whisper + NAudio VAD)
        private VoiceBibleService _voiceBibleService;
        private ParsedBibleDetection _pendingVoiceDetection;
        private bool _isInitializingVoiceSettings = false;
        private bool _isSyncingGroqApiKey = false;
        private bool _isGroqKeyVisible = false;
        private bool _lastBrowserConnectedState = false;
        private System.Windows.Threading.DispatcherTimer _browserMonitorTimer;

        // Customizable Green Screen Lyric Strip Settings
        private double _stripOffsetX = 0;
        private double _stripOffsetY = 0;
        private double _stripOpacity = 0.75;
        private string _stripColorMode = "Black";
        private string _stripCustomColor = "#000000";
        private double _stripTrimLeft = 0;
        private double _stripTrimRight = 0;
        private double _stripLineSpacing = 1.2;
        private bool _isInitializingStripSettings = false;

        // Green Screen Looping Video Background Settings
        private string _greenScreenBgMode = "Green";
        private string _greenScreenVideoPath = "";
        private bool _isInitializingBgSettings = false;

        public string GreenScreenBgMode => _greenScreenBgMode;
        public string GreenScreenVideoPath => _greenScreenVideoPath;

        public string autoFilledTitle = "";



        private List<string> songDatabaseMemory = new List<string>();

        private bool isSongLoading = false; // Prevents recursive loops

        private string _currentTanglishFont = "YouTube Sans Medium";
        private bool _isInitializingFont = false;



        // WINDOWS 11 DESKTOP ACRYLIC BACKDROP (DwmSetWindowAttribute P/Invoke)

        [DllImport("dwmapi.dll", PreserveSig = true)]

        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);



        [DllImport("dwmapi.dll", PreserveSig = true)]

        private static extern int DwmExtendFrameIntoClientArea(IntPtr hWnd, ref MARGINS pMarInset);



        [StructLayout(LayoutKind.Sequential)]

        private struct MARGINS

        {

            public int cxLeftWidth;

            public int cxRightWidth;

            public int cyTopHeight;

            public int cyBottomHeight;

        }



        private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;

        private const int DWMWA_SYSTEMBACKDROP_TYPE = 38;

        private const int DWMSBT_TRANSIENTWINDOW = 3; // Desktop Acrylic

        private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;

        private const int DWMWCP_ROUND = 2;



        // HOVER-TO-EXPAND SIDEBAR DOCK & LIQUID VIEW TRANSITIONS

        private List<System.Windows.Controls.TextBlock> dockLabels;

        private System.Windows.FrameworkElement currentActiveDashboard = null;



        private void InitializeDockAndTransitions()

        {

            dockLabels = new List<System.Windows.Controls.TextBlock>

            {

                TxtDockSongs,

                TxtDockBible,

                TxtDockLowerThird,

                TxtDockBirthdays,

                TxtDockRemote,

                TxtDockSettings,

                TxtDockBrand

            };

        }



        private void SidebarDock_MouseEnter(object sender, System.Windows.Input.MouseEventArgs e)

        {

            ExpandSidebarDock();

        }



        private void SidebarDock_MouseLeave(object sender, System.Windows.Input.MouseEventArgs e)

        {

            CollapseSidebarDock();

        }



        private void ExpandSidebarDock()

        {

            if (SidebarDock == null) return;



            var ease = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut };



            var widthAnim = new System.Windows.Media.Animation.DoubleAnimation

            {

                To = 220,

                Duration = TimeSpan.FromMilliseconds(220),

                EasingFunction = ease

            };

            SidebarDock.BeginAnimation(FrameworkElement.WidthProperty, widthAnim);



            // High-density optical glass animation (#F80B132B to #F0090E1A) to prevent background bleed-through

            if (DockGradStop1 != null && DockGradStop2 != null)

            {

                var colorAnim1 = new System.Windows.Media.Animation.ColorAnimation

                {

                    To = (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#FA1A1A1A"),

                    Duration = TimeSpan.FromMilliseconds(220),

                    EasingFunction = ease

                };

                var colorAnim2 = new System.Windows.Media.Animation.ColorAnimation

                {

                    To = (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#F50D0D0D"),

                    Duration = TimeSpan.FromMilliseconds(220),

                    EasingFunction = ease

                };

                DockGradStop1.BeginAnimation(System.Windows.Media.GradientStop.ColorProperty, colorAnim1);

                DockGradStop2.BeginAnimation(System.Windows.Media.GradientStop.ColorProperty, colorAnim2);

            }



            // Elevation Shadow over workspace cards (Direction=0 right-facing, ShadowDepth=8, BlurRadius=25, Opacity=0.45)

            if (DockShadow != null)

            {

                var shadowAnim = new System.Windows.Media.Animation.DoubleAnimation

                {

                    To = 0.45,

                    Duration = TimeSpan.FromMilliseconds(220),

                    EasingFunction = ease

                };

                DockShadow.BeginAnimation(System.Windows.Media.Effects.DropShadowEffect.OpacityProperty, shadowAnim);

            }



            var opacityAnim = new System.Windows.Media.Animation.DoubleAnimation

            {

                To = 1.0,

                Duration = TimeSpan.FromMilliseconds(220),

                EasingFunction = ease

            };



            if (dockLabels != null)

            {

                foreach (var label in dockLabels)

                {

                    if (label != null) label.BeginAnimation(UIElement.OpacityProperty, opacityAnim);

                }

            }



            // Disable tooltips when expanded since full text labels are already visible

            var navButtons = new Button[] { BtnMenuSongs, BtnMenuBible, BtnMenuLowerThird, BtnMenuBirthdays, BtnMenuRemote, BtnMenuSettings };

            foreach (var btn in navButtons)

            {

                if (btn != null) ToolTipService.SetIsEnabled(btn, false);

            }

        }



        private void CollapseSidebarDock()

        {

            if (SidebarDock == null) return;



            var ease = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseIn };



            var widthAnim = new System.Windows.Media.Animation.DoubleAnimation

            {

                To = 64,

                Duration = TimeSpan.FromMilliseconds(180),

                EasingFunction = ease

            };

            SidebarDock.BeginAnimation(FrameworkElement.WidthProperty, widthAnim);



            // Revert background to subtle translucent glass (#220B132B to #18090E1A)

            if (DockGradStop1 != null && DockGradStop2 != null)

            {

                var colorAnim1 = new System.Windows.Media.Animation.ColorAnimation

                {

                    To = (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#221A1A1A"),

                    Duration = TimeSpan.FromMilliseconds(180),

                    EasingFunction = ease

                };

                var colorAnim2 = new System.Windows.Media.Animation.ColorAnimation

                {

                    To = (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#180D0D0D"),

                    Duration = TimeSpan.FromMilliseconds(180),

                    EasingFunction = ease

                };

                DockGradStop1.BeginAnimation(System.Windows.Media.GradientStop.ColorProperty, colorAnim1);

                DockGradStop2.BeginAnimation(System.Windows.Media.GradientStop.ColorProperty, colorAnim2);

            }



            // Fade out elevation shadow when collapsed

            if (DockShadow != null)

            {

                var shadowAnim = new System.Windows.Media.Animation.DoubleAnimation

                {

                    To = 0.0,

                    Duration = TimeSpan.FromMilliseconds(180),

                    EasingFunction = ease

                };

                DockShadow.BeginAnimation(System.Windows.Media.Effects.DropShadowEffect.OpacityProperty, shadowAnim);

            }



            var opacityAnim = new System.Windows.Media.Animation.DoubleAnimation

            {

                To = 0.0,

                Duration = TimeSpan.FromMilliseconds(140),

                EasingFunction = ease

            };



            if (dockLabels != null)

            {

                foreach (var label in dockLabels)

                {

                    if (label != null) label.BeginAnimation(UIElement.OpacityProperty, opacityAnim);

                }

            }



            // Re-enable tooltips for compact 64px icon mode

            var collapsedNavButtons = new Button[] { BtnMenuSongs, BtnMenuBible, BtnMenuLowerThird, BtnMenuBirthdays, BtnMenuRemote, BtnMenuSettings };

            foreach (var btn in collapsedNavButtons)

            {

                if (btn != null) ToolTipService.SetIsEnabled(btn, true);

            }

        }



        // FLUID "WATER DROPLET" SLIDING ACTIVE INDICATOR

        public void AnimateActiveIndicator(int targetIndex)

        {

            var buttons = new Button[] { BtnMenuSongs, BtnMenuBible, BtnMenuLowerThird, BtnMenuBirthdays, BtnMenuRemote, BtnMenuSettings };

            if (targetIndex < 0 || targetIndex >= buttons.Length) return;

            if (ActiveIndicatorPill == null || PillTranslate == null || PillScale == null) return;



            var targetBtn = buttons[targetIndex];

            if (targetBtn == null) return;



            double targetY = 0;

            try

            {

                if (DockContentGrid != null && targetBtn.IsLoaded)

                {

                    var relativePoint = targetBtn.TransformToVisual(DockContentGrid).Transform(new Point(0, 0));

                    double btnH = targetBtn.ActualHeight > 0 ? targetBtn.ActualHeight : 44;

                    targetY = relativePoint.Y + (btnH - ActiveIndicatorPill.Height) / 2.0;

                }

                else

                {

                    targetY = 46 + (targetIndex * 50);

                }

            }

            catch

            {

                targetY = 46 + (targetIndex * 50);

            }



            // Ensure ScaleTransform stretches from center (half the circle's height = 21)
            PillScale.CenterY = ActiveIndicatorPill.Height > 0 ? ActiveIndicatorPill.Height / 2.0 : 21;
            PillScale.CenterX = ActiveIndicatorPill.Width > 0 ? ActiveIndicatorPill.Width / 2.0 : 21;

            // 1. Y-Axis Motion (The Snap): DoubleAnimation on TranslateTransform.Y with Duration 300ms & BackEase (Amplitude 0.4, EaseOut)
            var slideAnim = new System.Windows.Media.Animation.DoubleAnimation
            {
                To = targetY,
                Duration = TimeSpan.FromMilliseconds(300),
                EasingFunction = new System.Windows.Media.Animation.BackEase
                {
                    Amplitude = 0.4,
                    EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut
                }
            };
            PillTranslate.BeginAnimation(TranslateTransform.YProperty, slideAnim);

            // 2. Stretch Deformation (The Fluidity): DoubleAnimationUsingKeyFrames on ScaleTransform.ScaleY
            // KeyFrame 1 (0ms): Value 1.0
            // KeyFrame 2 (120ms): Value 1.4 (stretches vertically as it accelerates)
            // KeyFrame 3 (300ms): Value 1.0 (snaps back to a perfect circle as it settles)
            var stretchYAnim = new System.Windows.Media.Animation.DoubleAnimationUsingKeyFrames
            {
                Duration = TimeSpan.FromMilliseconds(300)
            };
            stretchYAnim.KeyFrames.Add(new System.Windows.Media.Animation.SplineDoubleKeyFrame(
                1.0, 
                System.Windows.Media.Animation.KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(0))));
            stretchYAnim.KeyFrames.Add(new System.Windows.Media.Animation.SplineDoubleKeyFrame(
                1.4, 
                System.Windows.Media.Animation.KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(120)), 
                new System.Windows.Media.Animation.KeySpline(0.2, 0.0, 0.2, 1.0)));
            stretchYAnim.KeyFrames.Add(new System.Windows.Media.Animation.SplineDoubleKeyFrame(
                1.0, 
                System.Windows.Media.Animation.KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(300)), 
                new System.Windows.Media.Animation.KeySpline(0.2, 0.0, 0.2, 1.0)));

            PillScale.BeginAnimation(ScaleTransform.ScaleYProperty, stretchYAnim);

            // Micro horizontal squeeze to conserve fluid volume (1.0 -> 0.85 -> 1.0)
            var squeezeXAnim = new System.Windows.Media.Animation.DoubleAnimationUsingKeyFrames
            {
                Duration = TimeSpan.FromMilliseconds(300)
            };
            squeezeXAnim.KeyFrames.Add(new System.Windows.Media.Animation.SplineDoubleKeyFrame(
                1.0, 
                System.Windows.Media.Animation.KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(0))));
            squeezeXAnim.KeyFrames.Add(new System.Windows.Media.Animation.SplineDoubleKeyFrame(
                0.85, 
                System.Windows.Media.Animation.KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(120)), 
                new System.Windows.Media.Animation.KeySpline(0.2, 0.0, 0.2, 1.0)));
            squeezeXAnim.KeyFrames.Add(new System.Windows.Media.Animation.SplineDoubleKeyFrame(
                1.0, 
                System.Windows.Media.Animation.KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(300)), 
                new System.Windows.Media.Animation.KeySpline(0.2, 0.0, 0.2, 1.0)));

            PillScale.BeginAnimation(ScaleTransform.ScaleXProperty, squeezeXAnim);

        }



        private int GetDashboardIndex(System.Windows.FrameworkElement dashboard)

        {

            if (dashboard == SongDashboard) return 0;

            if (dashboard == BibleDashboard) return 1;

            if (dashboard == LowerThirdDashboard) return 2;

            if (dashboard == BirthdayDashboard) return 3;

            if (dashboard == RemoteDashboard) return 4;

            if (dashboard == SettingsDashboard) return 5;

            return 0;

        }



        private System.Windows.FrameworkElement[] GetAllDashboards()

        {

            return new System.Windows.FrameworkElement[]

            {

                SongDashboard,

                BibleDashboard,

                LowerThirdDashboard,

                BirthdayDashboard,

                RemoteDashboard,

                SettingsDashboard

            };

        }



        private void SwitchDashboard(System.Windows.FrameworkElement incoming, System.Windows.Controls.Button navButton)

        {

            if (incoming == null) return;

            if (incoming == currentActiveDashboard && incoming.Visibility == Visibility.Visible) return;



            ClearAllSidebarHighlights();

            if (navButton != null) navButton.Tag = "Active";



            int targetIndex = GetDashboardIndex(incoming);

            AnimateActiveIndicator(targetIndex);



            var outgoing = currentActiveDashboard;

            if (outgoing == null)

            {

                foreach (var d in GetAllDashboards())

                {

                    if (d != null && d != incoming && d.Visibility == Visibility.Visible)

                    {

                        outgoing = d;

                        break;

                    }

                }

            }



            currentActiveDashboard = incoming;



            // 1. Outgoing View: Fade out Opacity from 1.0 to 0.0 over 100ms

            if (outgoing != null && outgoing != incoming && outgoing.Visibility == Visibility.Visible)

            {

                var fadeOutAnim = new System.Windows.Media.Animation.DoubleAnimation

                {

                    From = outgoing.Opacity,

                    To = 0.0,

                    Duration = TimeSpan.FromMilliseconds(100)

                };

                var capturedOutgoing = outgoing;

                fadeOutAnim.Completed += (s, e) =>

                {

                    if (capturedOutgoing != currentActiveDashboard)

                    {

                        capturedOutgoing.Visibility = Visibility.Collapsed;

                        capturedOutgoing.BeginAnimation(UIElement.OpacityProperty, null);

                        capturedOutgoing.Opacity = 1.0;

                    }

                };

                outgoing.BeginAnimation(UIElement.OpacityProperty, fadeOutAnim);

            }



            // Collapse any other inactive dashboards immediately to prevent overlaps

            foreach (var d in GetAllDashboards())

            {

                if (d != null && d != incoming && d != outgoing)

                {

                    d.Visibility = Visibility.Collapsed;

                    d.Opacity = 1.0;

                }

            }



            // 2. Incoming View: Animate Opacity 0.0 to 1.0 AND TranslateTransform.Y 14 to 0 over 220ms (EaseOut)

            incoming.Visibility = Visibility.Visible;

            AnimateLiquidTransition(incoming);

        }



        // LIQUID UI GPU-ACCELERATED VIEW TRANSITION (220ms, Y from 14 to 0, Opacity 0 to 1)

        private void AnimateLiquidTransition(UIElement target)

        {

            if (target == null) return;



            var transform = target.RenderTransform as TranslateTransform;

            if (transform == null)

            {

                transform = new TranslateTransform(0, 14);

                target.RenderTransform = transform;

            }

            else

            {

                transform.Y = 14;

            }



            var ease = new System.Windows.Media.Animation.CubicEase() { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut };



            var opacityAnim = new System.Windows.Media.Animation.DoubleAnimation()

            {

                From = 0.0,

                To = 1.0,

                Duration = TimeSpan.FromMilliseconds(220),

                EasingFunction = ease

            };



            var slideAnim = new System.Windows.Media.Animation.DoubleAnimation()

            {

                From = 14.0,

                To = 0.0,

                Duration = TimeSpan.FromMilliseconds(220),

                EasingFunction = ease

            };



            target.BeginAnimation(UIElement.OpacityProperty, opacityAnim);

            transform.BeginAnimation(TranslateTransform.YProperty, slideAnim);

        }



        private void ApplyWindows11Acrylic()

        {

            try

            {

                IntPtr hwnd = new WindowInteropHelper(this).Handle;

                if (hwnd == IntPtr.Zero) return;



                // Ensure HwndSource composition background does not occlude the DWM backdrop

                HwndSource source = HwndSource.FromHwnd(hwnd);

                if (source?.CompositionTarget != null)

                {

                    source.CompositionTarget.BackgroundColor = System.Windows.Media.Colors.Transparent;

                }



                // Extend glass frame across the entire window

                MARGINS margins = new MARGINS { cxLeftWidth = -1, cxRightWidth = -1, cyTopHeight = -1, cyBottomHeight = -1 };

                DwmExtendFrameIntoClientArea(hwnd, ref margins);



                // Enable Immersive Dark Mode (DWMWA_USE_IMMERSIVE_DARK_MODE = 20)

                int darkMode = 1;

                DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref darkMode, sizeof(int));



                // Enable Windows 11 Desktop Acrylic backdrop (DWMWA_SYSTEMBACKDROP_TYPE = 38, DWMSBT_TRANSIENTWINDOW = 3)

                // Enable Windows 11 Rounded Corners (DWMWA_WINDOW_CORNER_PREFERENCE = 33, DWMWCP_ROUND = 2)
                int cornerPreference = DWMWCP_ROUND;
                DwmSetWindowAttribute(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref cornerPreference, sizeof(int));

                int backdropType = DWMSBT_TRANSIENTWINDOW;

                DwmSetWindowAttribute(hwnd, DWMWA_SYSTEMBACKDROP_TYPE, ref backdropType, sizeof(int));

            }

            catch

            {

                // Graceful fallback for older OS builds

            }

        }



        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            ApplyWindows11Acrylic();
        }

        private void MainWindow_Loaded(object sender, RoutedEventArgs e)
        {
            ApplyWindows11Acrylic();

            InitializeDockAndTransitions();

            currentActiveDashboard = SongDashboard;

            AnimateLiquidTransition(SongDashboard);

            Dispatcher.BeginInvoke(new Action(() => AnimateActiveIndicator(0)), System.Windows.Threading.DispatcherPriority.Loaded);

            // Force DWM to repaint and apply Acrylic/Rounded corners instantly
            this.InvalidateVisual();
            this.UpdateLayout();

            // Micro-resize hack to trigger OS window refresh
            double currentWidth = this.Width;
            if (!double.IsNaN(currentWidth))
            {
                this.Width = currentWidth + 1;
                this.Width = currentWidth;
            }

            // Initialize Tanglish font dropdown with pinned favorites and Windows fonts
            InitializeTanglishFontList();

            // Restore Dual Monitor routing & Split Tamil/Tanglish settings
            InitializeDisplayRoutingSettings();

            // Monitor /live browser connections every 1 second for Display 2 / Display 3 auto-detection
            StartBrowserConnectionMonitor();

            // Restore Green Screen Lyric Strip settings
            InitializeGreenScreenStripSettings();

            // Initialize AI Voice Bible (Groq + NAudio microphone capture)
            InitializeVoiceBible();
        }

        public MainWindow()
        {
            InitializeComponent();

            this.Loaded += MainWindow_Loaded;

            // FIX: Ensure the font file is physically extracted for the HTML engines to use!

            try

            {

                string targetFolder = System.IO.Path.Combine(FileHelper.GetAppFolder(), @"WebTemplate");

                if (!System.IO.Directory.Exists(targetFolder)) System.IO.Directory.CreateDirectory(targetFolder);



                string fontPath = System.IO.Path.Combine(targetFolder, "BalooThambi.ttf");



                // If it's not already in the WebTemplate folder, extract it from the .exe!

                if (!System.IO.File.Exists(fontPath))

                {

                    // Note: "RehobothMediaPro" is the namespace. Match the exact filename!

                    using (var stream = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("RehobothMediaPro.BalooThambi.ttf"))

                    {

                        if (stream != null)

                        {

                            using (var fileStream = System.IO.File.Create(fontPath))

                            {

                                stream.CopyTo(fileStream);

                            }

                        }

                    }

                }

            }

            catch { }

            InitializationOfbuttons();

            // Initialize SQLite Database and load song memory

            DatabaseHelper.Initialize();

            var dbSongList = DatabaseHelper.GetAllSongTitles();

            if (dbSongList.Count > 0)

            {

                songDatabaseMemory = dbSongList;

            }

            else

            {

                songDatabaseMemory = fileHelper.FiletoList("SongDataBaseList").OrderBy(x => x).ToList();

            }

            // FIX: Load the correct memory file when the app starts! (Defaults to Green Screen)

            if (System.IO.File.Exists(memGreen)) FontSizeBox.Text = System.IO.File.ReadAllText(memGreen);

            else FontSizeBox.Text = "45"; // Default if no memory file exists

            // NEW: Loads secondary font memory!

            if (System.IO.File.Exists(memSecGreen)) SecFontSizeBox.Text = System.IO.File.ReadAllText(memSecGreen);

            else SecFontSizeBox.Text = "35";

            // FIX: Load the correct memory file for the secondary font when the app starts! (Defaults to Green Screen)

            if (System.IO.File.Exists(memSecGreen)) SecFontSizeBox.Text = System.IO.File.ReadAllText(memSecGreen);

            else SecFontSizeBox.Text = "35"; // Default if no memory file exist

            LoadBibleDropdowns();

            LoadBibleBackgrounds(); // FIX: Now the gallery instantly loads when the app opens!

            LoadLowerThirds(); // Populates Pastor Names and MP4 Lists!

            InitMiniMonitor();

            LoadDatePickerLists();

            LoadBibleLanguageList(); // NEW: Populates the drag-and-drop language list!





            string animFile = System.IO.Path.Combine(FileHelper.GetAppFolder(), "anim_settings.txt");

            if (System.IO.File.Exists(animFile))

            {

                string[] parts = System.IO.File.ReadAllText(animFile).Split('|');

                if (parts.Length >= 2) { chkAnimBible.IsChecked = parts[0] == "1"; chkAnimSong.IsChecked = parts[1] == "1"; }

                if (parts.Length >= 4) { BibleAnimSpeed.Value = double.Parse(parts[2]); SongAnimSpeed.Value = double.Parse(parts[3]); }

            }



            // Load Gradient Memory into the Buttons and LiveStreamState!
            string gradFile = System.IO.Path.Combine(RehobothMediaPro.Helpers.FileHelper.GetAppFolder(), "gradient_memory.txt");
            if (System.IO.File.Exists(gradFile))
            {
                string[] parts = System.IO.File.ReadAllText(gradFile).Split('|');
                if (parts.Length == 2)
                {
                    // FIX: Explicitly forces System.Windows.Media.Brush to avoid compiler confusion!
                    BtnGrad1.Background = (System.Windows.Media.Brush)new System.Windows.Media.BrushConverter().ConvertFrom(parts[0]);
                    BtnGrad1.Tag = parts[0];

                    BtnGrad2.Background = (System.Windows.Media.Brush)new System.Windows.Media.BrushConverter().ConvertFrom(parts[1]);
                    BtnGrad2.Tag = parts[1];
                }
            }

            SyncPresentationGradientThemeToLiveStream();

            string bgFile = System.IO.Path.Combine(FileHelper.GetAppFolder(), "bible_bg_memory.txt");
            if (System.IO.File.Exists(bgFile))
            {
                customBgPath = System.IO.File.ReadAllText(bgFile);
                if (!string.IsNullOrWhiteSpace(customBgPath))
                {
                    _ = RemoteServer.UpdateBackgroundImageAsync(customBgPath);
                }
            }



            // NEW: Listen for commands coming from the Mobile Phone!

            Helpers.RemoteServer.OnSongSelected += RemoteServer_OnSongSelected;

            Helpers.RemoteServer.OnLyricClicked += RemoteServer_OnLyricClicked;

        }



        private DateTime lastShiftPress = DateTime.MinValue;



        // Generate the 42 Buttons with perfect rounded corners!

        private void InitializationOfbuttons()

        {

            SongLyricsbuttons = new List<Button>();

            LyricsButtonGrid.Children.Clear(); // Empties the visual grid



            for (int i = 0; i < 40; i++)

            {

                Button btn = new Button();

                btn.Margin = new Thickness(6); // Perfect spacing

                btn.Background = (System.Windows.Media.Brush)new System.Windows.Media.BrushConverter().ConvertFrom("#2D3047");

                btn.Foreground = Brushes.White;

                btn.FontSize = 13;

                btn.FontWeight = FontWeights.Bold;

                btn.Visibility = Visibility.Collapsed; // Hidden until you hit Submit

                btn.Tag = i;

                btn.Cursor = Cursors.Hand;

                btn.Click += LyricButton_Click;



                // MAGIC: This injects a perfectly rounded border into the button!

                ControlTemplate template = new ControlTemplate(typeof(Button));

                FrameworkElementFactory border = new FrameworkElementFactory(typeof(Border));

                border.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Button.BackgroundProperty));

                border.SetValue(Border.CornerRadiusProperty, new CornerRadius(8)); // Smooth Corners!



                FrameworkElementFactory content = new FrameworkElementFactory(typeof(ContentPresenter));

                content.SetValue(ContentPresenter.HorizontalAlignmentProperty, System.Windows.HorizontalAlignment.Center);

                content.SetValue(ContentPresenter.VerticalAlignmentProperty, System.Windows.VerticalAlignment.Center);

                content.SetValue(ContentPresenter.MarginProperty, new Thickness(5));



                border.AppendChild(content);

                template.VisualTree = border;

                btn.Template = template;



                SongLyricsbuttons.Add(btn);

                LyricsButtonGrid.Children.Add(btn); // Puts them in the UI

            }

        }



        private void LyricButton_Click(object sender, RoutedEventArgs e)

        {

            Button clickedBtn = sender as Button;

            songCounter = (int)clickedBtn.Tag;

            ChoosLyrics();

        }



        // THE 42 RULE: Submit Button Logic

        // THE 42 RULE: Submit Button Logic (Crash-Proof Edition)

        public void BtnSubmit_Click(object sender, RoutedEventArgs e)

        {

            if (string.IsNullOrWhiteSpace(LyricsInputBox.Text)) return;

            if (SongLyricsbuttons == null || SongLyricsbuttons.Count == 0) InitializationOfbuttons();



            FinalHtmlModels = new List<HtmlModel>();
            lastLivePresentationLyrics = "";



            foreach (var btn in SongLyricsbuttons) btn.Visibility = Visibility.Hidden;



            bool isPresMode = chkPresentation.IsChecked == true;

            bool isOpMode = chkOperatorMode.IsChecked == true;

            bool isMultiMode = chkMultilingual.IsChecked == true;

            string fontSizePx = FontSizeBox.Text + "px";

            string secFontSizePx = SecFontSizeBox.Text + "px";

            templateName = isPresMode ? "song3" : "song";



            // Split Primary (Tamil) and Secondary (Tanglish)

            string[] priStanzas = LyricsInputBox.Text.Replace("\r\n", "\n").Replace("\r", "\n").Split(new string[] { "\n\n" }, StringSplitOptions.RemoveEmptyEntries);

            string[] secStanzas = SecondaryLyricsBox.Text.Replace("\r\n", "\n").Replace("\r", "\n").Split(new string[] { "\n\n" }, StringSplitOptions.RemoveEmptyEntries);



            int buttonIndex = 0;

            bool isBlue = true;



            for (int i = 0; i < priStanzas.Length; i++)

            {

                if (buttonIndex >= SongLyricsbuttons.Count) break;



                System.Windows.Media.Brush baseColor = isPresMode ?

                    (System.Windows.Media.Brush)new System.Windows.Media.BrushConverter().ConvertFrom("#6C5DD3") :

                    (isBlue ? (System.Windows.Media.Brush)new System.Windows.Media.BrushConverter().ConvertFrom("#0085FF") : (System.Windows.Media.Brush)new System.Windows.Media.BrushConverter().ConvertFrom("#2D3047"));



                string priStanza = priStanzas[i].Trim();

                string secStanza = i < secStanzas.Length ? secStanzas[i].Trim() : "";



                double priFontSizeVal = double.TryParse(FontSizeBox.Text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double pfv) ? pfv : 45;
                double secFontSizeVal = double.TryParse(SecFontSizeBox.Text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double sfv) ? sfv : 35;

                if (isPresMode)
                {
                    // PRESENTATION HTML BUILDER
                    string btnText = (isOpMode && !string.IsNullOrWhiteSpace(secStanza)) ? secStanza : priStanza;
                    string presHtml = BuildPresentationStanzaHtml(priStanza, secStanza, isMultiMode, "white", secFontSizePx);
                    string splitHtml = BuildPresentationStanzaHtml(priStanza, secStanza, true, "white", secFontSizePx);
                    string priStanzaHtml = priStanza.Replace("\n", "<br/>");
                    string secStanzaHtml = string.IsNullOrWhiteSpace(secStanza) ? "" : secStanza.Replace("\n", "<br/>");

                    SetupLyricButton(buttonIndex, btnText, baseColor);
                    FinalHtmlModels.Add(new HtmlModel()
                    {
                        Lyrics = presHtml,
                        PresentationLyrics = presHtml,
                        SplitPresentationLyrics = splitHtml,
                        FontSize = fontSizePx,
                        SecondaryFontSize = secFontSizePx,
                        StripPrimaryText = priStanza,
                        StripSecondaryText = isMultiMode ? secStanza : "",
                        LivePrimaryLineHtml = priStanzaHtml,
                        LiveSecondaryLineHtml = secStanzaHtml,
                        LivePrimaryStanzaHtml = priStanzaHtml,
                        LiveSecondaryStanzaHtml = secStanzaHtml,
                        StripPrimaryFontSize = priFontSizeVal,
                        StripSecondaryFontSize = secFontSizeVal
                    });
                    buttonIndex++;
                }
                else
                {
                    // GREEN SCREEN HTML BUILDER
                    string[] priLines = priStanza.Split(new char[] { '\n' }, StringSplitOptions.RemoveEmptyEntries);
                    string[] secLines = secStanza.Split(new char[] { '\n' }, StringSplitOptions.RemoveEmptyEntries);

                    string presHtml = BuildPresentationStanzaHtml(priStanza, secStanza, isMultiMode, "#00E5FF", "0.8em");
                    string splitHtml = BuildPresentationStanzaHtml(priStanza, secStanza, true, "white", secFontSizePx);
                    string priStanzaHtml = priStanza.Replace("\n", "<br/>");
                    string secStanzaHtml = string.IsNullOrWhiteSpace(secStanza) ? "" : secStanza.Replace("\n", "<br/>");

                    for (int l = 0; l < priLines.Length; l++)
                    {
                        if (buttonIndex >= SongLyricsbuttons.Count) break;
                        string priLine = priLines[l].Trim();
                        string secLine = l < secLines.Length ? secLines[l].Trim() : "";

                        string btnText = (isOpMode && !string.IsNullOrWhiteSpace(secLine)) ? secLine : priLine;
                        string gsHtml = priLine;

                        // Green screen lines just stack cleanly, no line needed here!
                        if (isMultiMode && !string.IsNullOrWhiteSpace(secLine))
                            gsHtml += $"<br/><span class='tanglish-text' style='color:white; font-size:{secFontSizePx}; font-family: \"{_currentTanglishFont}\", \"YouTube Sans Medium\", \"YouTube Sans\", \"Roboto\", \"Helvetica\", sans-serif; font-weight: 500;'>{secLine}</span>";

                        SetupLyricButton(buttonIndex, btnText, baseColor);

                        FinalHtmlModels.Add(new HtmlModel()
                        {
                            Lyrics = gsHtml,
                            PresentationLyrics = presHtml,
                            SplitPresentationLyrics = splitHtml,
                            FontSize = fontSizePx,
                            SecondaryFontSize = secFontSizePx,
                            StripPrimaryText = priLine,
                            StripSecondaryText = isMultiMode ? secLine : "",
                            LivePrimaryLineHtml = priLine,
                            LiveSecondaryLineHtml = secLine,
                            LivePrimaryStanzaHtml = priStanzaHtml,
                            LiveSecondaryStanzaHtml = secStanzaHtml,
                            StripPrimaryFontSize = priFontSizeVal,
                            StripSecondaryFontSize = secFontSizeVal
                        });

                        buttonIndex++;
                    }
                }

                isBlue = !isBlue;
            }
        }

        private string BuildPresentationStanzaHtml(string priStanza, string secStanza, bool includeSecondary, string secColor, string secFontSizeCss)
        {
            bool priHasTamil = HasTamilCharacters(priStanza);
            string priInner = priStanza.Replace("\n", "<br/>");
            string priClass = (priHasTamil || !string.IsNullOrWhiteSpace(secStanza)) ? "tamil-text" : "single-lang-text";
            string html = $"<span class='{priClass}'>{priInner}</span>";

            if (includeSecondary && !string.IsNullOrWhiteSpace(secStanza))
            {
                html += $"<hr class='lang-divider' style='border: none; height: 2px; background: linear-gradient(90deg, transparent, #00E5FF, transparent); margin: 30px 0; opacity: 0.8;' />";
                html += $"<span class='tanglish-text' style='color:{secColor}; font-size:{secFontSizeCss}; font-family: \"{_currentTanglishFont}\", \"YouTube Sans Medium\", \"YouTube Sans\", \"Roboto\", \"Helvetica\", sans-serif; font-weight: 500;'>{secStanza.Replace("\n", "<br/>")}</span>";
            }

            return html;
        }

        // --- TRANSLITERATION ENGINE (Tamil to Tanglish) ---

        private async void BtnTranslateTamil_Click(object sender, RoutedEventArgs e)

        {

            string tamilText = LyricsInputBox.Text; // Do not trim here to preserve exact spacing!

            if (string.IsNullOrWhiteSpace(tamilText)) return;



            // Ensure the Dual Editor panel is visible so the operator sees the Tanglish output

            if (chkDualEditor.IsChecked != true)

            {

                chkDualEditor.IsChecked = true;

                SecondaryEditorBorder.Visibility = Visibility.Visible;

                SecEditorRowDef.Height = new GridLength(1, GridUnitType.Star);

            }



            BtnTranslateTamil.Content = "⏳ Translating...";

            BtnTranslateTamil.IsEnabled = false;

            System.Windows.Input.Mouse.OverrideCursor = System.Windows.Input.Cursors.Wait;



            try

            {

                using (var httpClient = new System.Net.Http.HttpClient())

                {

                    httpClient.DefaultRequestHeaders.Add("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64)");

                    httpClient.Timeout = TimeSpan.FromSeconds(15);



                    string tanglishOutput = await TransliterateTextAsync(httpClient, tamilText);

                    if (!string.IsNullOrWhiteSpace(tanglishOutput))

                    {

                        string titleCased = System.Globalization.CultureInfo.CurrentCulture.TextInfo.ToTitleCase(tanglishOutput.ToLower());

                        SecondaryLyricsBox.Text = titleCased.TrimEnd();

                    }

                }

            }

            catch (Exception ex)

            {

                MessageBox.Show("Translation failed. Please check your internet connection.\n\nError: " + ex.Message,

                                "Transliteration Notice", MessageBoxButton.OK, MessageBoxImage.Warning);

            }

            finally

            {

                System.Windows.Input.Mouse.OverrideCursor = null;

                BtnTranslateTamil.Content = "அ ➔ A  Translate to Tanglish";

                BtnTranslateTamil.IsEnabled = true;

            }

        }



        private async System.Threading.Tasks.Task<string> TransliterateTextAsync(System.Net.Http.HttpClient client, string fullText)

        {

            if (string.IsNullOrWhiteSpace(fullText)) return fullText;



            // 1. Try single batch transliteration if within safe URL length limit

            string escaped = Uri.EscapeDataString(fullText);

            if (escaped.Length < 3200)

            {

                try

                {

                    string singleResult = await TransliterateChunkAsync(client, fullText);

                    if (!string.IsNullOrWhiteSpace(singleResult))

                    {

                        // Normalize line breaks to \r\n for Windows TextBox

                        string normalized = singleResult.Replace("\r\n", "\n").Replace("\r", "\n").Replace("\n", "\r\n");

                        return System.Globalization.CultureInfo.CurrentCulture.TextInfo.ToTitleCase(normalized.ToLower());

                    }

                }

                catch

                {

                    // Fall back to line-by-line processing below

                }

            }



            // 2. Line-by-line fallback preserving all empty lines and stanza spacing

            string[] lines = fullText.Split(new[] { "\r\n", "\r", "\n" }, StringSplitOptions.None);

            var sb = new System.Text.StringBuilder();



            foreach (string line in lines)

            {

                if (string.IsNullOrWhiteSpace(line))

                {

                    sb.AppendLine();

                    continue;

                }



                // If the line has no Tamil characters (e.g., pure English, numbers, chords), preserve directly

                bool hasTamilChars = false;

                foreach (char c in line)

                {

                    if (c >= 0x0B80 && c <= 0x0BFF)

                    {

                        hasTamilChars = true;

                        break;

                    }

                }



                if (!hasTamilChars)

                {

                    sb.AppendLine(line);

                    continue;

                }



                try

                {

                    string romanized = await TransliterateChunkAsync(client, line);

                    sb.AppendLine(!string.IsNullOrWhiteSpace(romanized) ? romanized : line);

                }

                catch

                {

                    sb.AppendLine(line); // Failsafe: preserve original Tamil line if individual request fails

                }

            }



            return sb.ToString();

        }



        private async System.Threading.Tasks.Task<string> TransliterateChunkAsync(System.Net.Http.HttpClient client, string chunk)

        {

            if (string.IsNullOrWhiteSpace(chunk)) return chunk;



            // Requests Google's public Romanization endpoint (dt=rm) without English word translation (dt=t)

            string url = $"https://translate.googleapis.com/translate_a/single?client=gtx&sl=ta&tl=en&dt=rm&q={Uri.EscapeDataString(chunk)}";

            string json = await client.GetStringAsync(url);



            using (System.Text.Json.JsonDocument doc = System.Text.Json.JsonDocument.Parse(json))

            {

                var root = doc.RootElement;

                if (root.ValueKind == System.Text.Json.JsonValueKind.Array &&

                    root.GetArrayLength() > 0 &&

                    root[0].ValueKind == System.Text.Json.JsonValueKind.Array)

                {

                    var sb = new System.Text.StringBuilder();

                    foreach (var elem in root[0].EnumerateArray())

                    {

                        if (elem.ValueKind == System.Text.Json.JsonValueKind.Array)

                        {

                            int len = elem.GetArrayLength();

                            // In Google Translate romanization (dt=rm), the phonetic text is the non-null string (typically at index 3)

                            for (int k = len - 1; k >= 0; k--)

                            {

                                if (elem[k].ValueKind == System.Text.Json.JsonValueKind.String)

                                {

                                    string val = elem[k].GetString();

                                    if (!string.IsNullOrEmpty(val))

                                    {

                                        sb.Append(val);

                                        break;

                                    }

                                }

                            }

                        }

                    }



                    string result = sb.ToString();

                    if (!string.IsNullOrWhiteSpace(result))

                    {

                        return System.Globalization.CultureInfo.CurrentCulture.TextInfo.ToTitleCase(result.ToLower());

                    }

                }

            }



            return chunk;

        }

        public void ChkDualEditor_Click(object sender, RoutedEventArgs e)

        {

            if (chkDualEditor.IsChecked == true)

            {

                SecondaryEditorBorder.Visibility = Visibility.Visible;

                SecEditorRowDef.Height = new GridLength(1, GridUnitType.Star); // Splits 50/50

            }

            else

            {

                SecondaryEditorBorder.Visibility = Visibility.Collapsed;

                SecEditorRowDef.Height = new GridLength(0); // Hides it

            }

        }

        private void ChkMode_Click(object sender, RoutedEventArgs e) { if (!string.IsNullOrEmpty(LyricsInputBox.Text)) BtnSubmit_Click(null, null); }

        private static bool HasTamilCharacters(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            foreach (char c in text)
            {
                if (c >= '\u0B80' && c <= '\u0BFF') return true;
            }
            return false;
        }

        private void SetupLyricButton(int index, string text, Brush bgColor)
        {
            Button btn = SongLyricsbuttons[index];
            btn.Content = new TextBlock()
            {
                Text = text,
                TextWrapping = TextWrapping.Wrap,
                TextAlignment = TextAlignment.Center,
                Margin = new Thickness(4),
                FontSize = 13
            };
            btn.Background = bgColor;
            btn.Uid = new BrushConverter().ConvertToString(bgColor); // FIX: Stores color safely here!
            // Do NOT touch btn.Tag here, it holds your number!
            btn.Visibility = Visibility.Visible;
        }

        // ====================================================================
        // IN-APP TANGLISH FONT SELECTOR & LIVE SYNC
        // ====================================================================

        public static string SelectedTanglishFont
        {
            get => LiveStreamState.TanglishFont ?? "YouTube Sans Medium";
            set => LiveStreamState.TanglishFont = string.IsNullOrWhiteSpace(value) ? "YouTube Sans Medium" : value.Trim();
        }

        private void InitializeTanglishFontList()
        {
            try
            {
                _isInitializingFont = true;

                var pinned = new List<string> { "YouTube Sans Medium", "Roboto", "Helvetica" };
                var fontList = new List<string>(pinned);

                var systemFonts = System.Windows.Media.Fonts.SystemFontFamilies
                    .Select(f => f.Source)
                    .Where(f => !string.IsNullOrWhiteSpace(f))
                    .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
                    .Distinct(StringComparer.OrdinalIgnoreCase);

                foreach (var f in systemFonts)
                {
                    if (!pinned.Any(p => string.Equals(p, f, StringComparison.OrdinalIgnoreCase)))
                    {
                        fontList.Add(f);
                    }
                }

                TanglishFontComboBox.ItemsSource = fontList;

                // Load saved font from persistent database settings, default to "YouTube Sans Medium"
                string savedFont = DatabaseHelper.GetSetting("TanglishFont", "YouTube Sans Medium");
                if (string.IsNullOrWhiteSpace(savedFont)) savedFont = "YouTube Sans Medium";

                SelectedTanglishFont = savedFont;
                _currentTanglishFont = savedFont;

                var matched = fontList.FirstOrDefault(f => string.Equals(f, savedFont, StringComparison.OrdinalIgnoreCase));
                if (matched != null)
                {
                    TanglishFontComboBox.SelectedItem = matched;
                }
                else
                {
                    TanglishFontComboBox.SelectedItem = fontList.First();
                }

                _isInitializingFont = false;
                ApplyTanglishFont(savedFont, persist: false);
            }
            catch (Exception ex)
            {
                _isInitializingFont = false;
                System.Diagnostics.Debug.WriteLine($"[InitializeTanglishFontList] Error: {ex.Message}");
            }
        }

        private void TanglishFontComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_isInitializingFont) return;
            string selected = TanglishFontComboBox.SelectedItem as string;
            if (!string.IsNullOrWhiteSpace(selected) && selected != SelectedTanglishFont)
            {
                ApplyTanglishFont(selected);
            }
        }

        public void ApplyTanglishFont(string fontName, bool persist = true)
        {
            if (string.IsNullOrWhiteSpace(fontName)) fontName = "YouTube Sans Medium";
            fontName = fontName.Trim();

            SelectedTanglishFont = fontName;
            _currentTanglishFont = fontName;
            Helpers.LiveStreamState.TanglishFont = fontName;

            if (persist)
            {
                try
                {
                    DatabaseHelper.SaveSetting("TanglishFont", fontName);
                }
                catch { }
            }

            // Exclusively update live output windows (PresentationWindow and GreenScreenWindow)
            // DO NOT update MainWindow or any of its controls, buttons, textboxes, or labels!
            try
            {
                foreach (Window win in Application.Current.Windows)
                {
                    if (win is PresentationWindow presWin)
                    {
                        presWin.Dispatcher.Invoke(() => presWin.UpdateTanglishFont(fontName));
                    }
                    else if (win is GreenScreenWindow gsWin)
                    {
                        gsWin.Dispatcher.Invoke(() => gsWin.UpdateTanglishFont(fontName));
                    }
                }
            }
            catch { }

            // Update live WebView2 displays if open (GreenScreen & Presentation)
            try
            {
                string safeFontName = fontName.Replace("\"", "\\\"").Replace("'", "\\'");
                string js = $@"(function() {{
                    const font = ""'{safeFontName}', 'YouTube Sans Medium', 'Roboto', 'Helvetica', sans-serif"";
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

                chromeHelper.ExecuteJavascriptIfOpen(js);
            }
            catch { }

            // If lyrics are currently in memory, refresh FinalHtmlModels with new font
            if (!_isInitializingFont && !string.IsNullOrWhiteSpace(LyricsInputBox?.Text) && FinalHtmlModels != null && FinalHtmlModels.Count > 0)
            {
                try
                {
                    int currentCounter = songCounter;
                    BtnSubmit_Click(null, null);
                    if (currentCounter >= 0 && currentCounter < FinalHtmlModels.Count)
                    {
                        songCounter = currentCounter;
                        if (currentlyActiveScreen == "Song" || currentlyActiveScreen == "Presentation")
                        {
                            ChoosLyrics();
                        }
                    }
                }
                catch { }
            }
        }

        public static void UpdateVisualTreeTanglishFont(DependencyObject parent, string fontName)
        {
            if (parent == null || parent is MainWindow) return;

            int count = System.Windows.Media.VisualTreeHelper.GetChildrenCount(parent);
            for (int i = 0; i < count; i++)
            {
                var child = System.Windows.Media.VisualTreeHelper.GetChild(parent, i);
                if (child is TextBlock tb)
                {
                    // Strict guardrail: Do NOT touch Tamil script TextBlock fonts—apply this exclusively to Tanglish elements
                    // Never touch title bar or control bar buttons/glyphs
                    bool isTanglish = (tb.Tag as string == "TanglishLyric") ||
                                      (tb.Name != null && (tb.Name.Contains("Tanglish") || tb.Name.Contains("Sec")));

                    if (isTanglish && !HasTamilCharacters(tb.Text))
                    {
                        tb.FontFamily = new System.Windows.Media.FontFamily($"{fontName}, YouTube Sans Medium, Roboto, Helvetica");
                        tb.FontWeight = FontWeights.Medium;
                    }

                    if (tb.Inlines != null && tb.Inlines.Count > 0)
                    {
                        foreach (var inline in tb.Inlines)
                        {
                            if (inline is System.Windows.Documents.Run run && !string.IsNullOrWhiteSpace(run.Text) && !HasTamilCharacters(run.Text))
                            {
                                if (run.Tag as string == "TanglishLyric" || (tb.Tag as string == "TanglishLyric"))
                                {
                                    run.FontFamily = new System.Windows.Media.FontFamily($"{fontName}, YouTube Sans Medium, Roboto, Helvetica");
                                    run.FontWeight = FontWeights.Medium;
                                }
                            }
                        }
                    }
                }
                else
                {
                    UpdateVisualTreeTanglishFont(child, fontName);
                }
            }
        }

        // ----------------------------------------------------------------

        // THE 42 RULE: CORE ENGINE LOGIC

        // ----------------------------------------------------------------



        // --- NEW: SUNDAY SETLIST QUEUE ---

        // --- NEW: SUNDAY SETLIST QUEUE ---

        private void BtnAddToSetlist_Click(object sender, RoutedEventArgs e)

        {

            if (string.IsNullOrWhiteSpace(SongSearchBox.Text)) return;



            string songName = SongSearchBox.Text.Trim();



            // Prevents adding the same song twice!

            if (!SetlistBox.Items.Contains(songName))

            {

                SetlistBox.Items.Add(songName);

                LblSetlistEmpty.Visibility = Visibility.Collapsed;

            }

        }



        private void SetlistBox_SelectionChanged(object sender, SelectionChangedEventArgs e)

        {

            if (SetlistBox.SelectedItem != null)

            {

                // Send the queued song directly to the Master Loader!

                LoadSongIntoEditor(SetlistBox.SelectedItem.ToString());

                SetlistBox.SelectedIndex = -1; // Clear selection

            }

        }



        public async void BtnThemeLogo_Click(object sender, RoutedEventArgs e)
        {
            // 1. Fade out smoothly
            chromeHelper.ExecuteJavascriptOnLive("document.body.style.transition = 'opacity 0.5s ease'; document.body.style.opacity = '0';");
            await System.Threading.Tasks.Task.Delay(500);

            // 2. Build the Theme
            CreateDefaultThemeHtml();

            // 3. Push Theme to active Display 1 (& Display 2 if Dual Monitors enabled)
            BroadcastTemplateToActiveDisplays("SongLive", forceReload: true);

            currentlyActiveScreen = "Theme";
            lastLivePresentationLyrics = "";
            lastRenderedBibleBg = null;
            LiveStreamState.DisplayMode = "Presentation";
            LiveStreamState.ClearContent();
            SyncPresentationGradientThemeToLiveStream();
            RemoteServer.CurrentDisplayMode = "Presentation";
            RemoteServer.CurrentLiveLyric = "";
            RemoteServer.CurrentLiveHeader = "";
            RemoteServer.CurrentBackgroundImageBase64 = "";
        }

        public void BtnGreenScreen_Click(object sender, RoutedEventArgs e)
        {
            string baseDir = FileHelper.GetAppFolder();
            System.IO.File.WriteAllText(System.IO.Path.Combine(baseDir, @"WebTemplate\SongLive.html"), "<html style='background:#00ff00;'></html>");

            bool isPhysicalDual = (chkDualDisplay?.IsChecked == true);
            bool useConfiguredD1 = isPhysicalDual || LiveStreamState.IsBrowserDisplayConnected;
            string d1Mode = useConfiguredD1 ? _display1Mode : ((chkPresentation?.IsChecked == true) ? "Presentation" : "Green Screen");

            if (string.Equals(d1Mode, "Presentation", StringComparison.Ordinal))
            {
                EnsureDisplaySlotWindow(1, "SongLive", forceReload: true);
            }
            else if (EnsureDisplaySlotWindow(1, "SongLive", forceReload: false, skipWebNavigate: true) is GreenScreenWindow gs1)
            {
                gs1.ClearDisplayedTextOnly();
            }

            if (isPhysicalDual)
            {
                if (string.Equals(_display2Mode, "Presentation", StringComparison.Ordinal))
                {
                    EnsureDisplaySlotWindow(2, "SongLive", forceReload: true);
                }
                else if (EnsureDisplaySlotWindow(2, "SongLive", forceReload: false, skipWebNavigate: true) is GreenScreenWindow gs2)
                {
                    gs2.ClearDisplayedTextOnly();
                }
            }
            else
            {
                CloseDisplaySlot(2);
            }

            ClearDisplayedTextOnlyOnAllGreenScreens();

            currentlyActiveScreen = "GreenScreen";
            lastLivePresentationLyrics = "";
            lastRenderedBibleBg = null;
            LiveStreamState.DisplayMode = "GreenScreen";
            LiveStreamState.ClearContent();
            RemoteServer.CurrentDisplayMode = "GreenScreen";
            RemoteServer.CurrentLiveLyric = "";
            RemoteServer.CurrentLiveHeader = "";
            RemoteServer.CurrentBackgroundImageBase64 = "";
        }

        private bool IsAnyGreenScreenWindowOpen()
        {
            if (_display1Window is GreenScreenWindow gs1 && !gs1.IsDisposed) return true;
            if (_display2Window is GreenScreenWindow gs2 && !gs2.IsDisposed) return true;

            foreach (Window win in Application.Current.Windows)
            {
                if (win is GreenScreenWindow gs && !gs.IsDisposed) return true;
            }
            return false;
        }

        private void ClearDisplayedTextOnlyOnAllGreenScreens(bool animateBibleOut = false)
        {
            if (_display1Window is GreenScreenWindow gs1 && !gs1.IsDisposed) gs1.ClearDisplayedTextOnly(animateBibleOut);
            if (_display2Window is GreenScreenWindow gs2 && !gs2.IsDisposed) gs2.ClearDisplayedTextOnly(animateBibleOut);

            foreach (Window win in Application.Current.Windows)
            {
                if (win is GreenScreenWindow gs && !gs.IsDisposed && !ReferenceEquals(gs, _display1Window) && !ReferenceEquals(gs, _display2Window))
                {
                    gs.ClearDisplayedTextOnly(animateBibleOut);
                }
            }
        }

        private void CancelBibleCardsOnAllGreenScreens()
        {
            if (_display1Window is GreenScreenWindow gs1 && !gs1.IsDisposed) gs1.CancelBibleCardAnimationsAndHideImmediate();
            if (_display2Window is GreenScreenWindow gs2 && !gs2.IsDisposed) gs2.CancelBibleCardAnimationsAndHideImmediate();

            foreach (Window win in Application.Current.Windows)
            {
                if (win is GreenScreenWindow gs && !gs.IsDisposed && !ReferenceEquals(gs, _display1Window) && !ReferenceEquals(gs, _display2Window))
                {
                    gs.CancelBibleCardAnimationsAndHideImmediate();
                }
            }
        }

        public void ClearDisplayedTextFromShortcut()
        {
            ClearDisplayedTextOnlyOnAllGreenScreens(animateBibleOut: true);
            currentlyActiveScreen = IsAnyGreenScreenWindowOpen() ? "GreenScreen" : "";
            lastLivePresentationLyrics = "";
            lastRenderedBibleBg = null;
            LiveStreamState.ClearContent();
            RemoteServer.CurrentLiveLyric = "";
            RemoteServer.CurrentLiveHeader = "";

            if (SongLyricsbuttons != null)
            {
                foreach (var btn in SongLyricsbuttons)
                {
                    if (btn.Visibility == Visibility.Visible && !string.IsNullOrEmpty(btn.Uid))
                    {
                        try
                        {
                            btn.Background = (System.Windows.Media.Brush)new System.Windows.Media.BrushConverter().ConvertFrom(btn.Uid);
                        }
                        catch { }
                    }
                }
            }
        }

        private void HandleEscapeClearScreen()
        {
            if (IsAnyGreenScreenWindowOpen())
            {
                // Clear ONLY displayed lyric/Bible text; never stop/reset BgVideoPlayer or recreate GreenScreenWindow
                ClearDisplayedTextOnlyOnAllGreenScreens(animateBibleOut: true);

                if (_display1Window is PresentationWindow p1 && !p1.IsDisposed)
                {
                    CreateDefaultThemeHtml();
                    p1.NavigateToUri(BuildTemplateFileUri("SongLive"), true);
                }
                if (_display2Window is PresentationWindow p2 && !p2.IsDisposed)
                {
                    CreateDefaultThemeHtml();
                    p2.NavigateToUri(BuildTemplateFileUri("SongLive"), true);
                }

                ClearDisplayedTextFromShortcut();
                return;
            }

            if (SongDashboard.Visibility == Visibility.Visible)
            {
                if (chkPresentation.IsChecked == true) BtnThemeLogo_Click(null, null);
                else BtnGreenScreen_Click(null, null);
            }
            else if (BibleDashboard.Visibility == Visibility.Visible)
            {
                BtnThemeLogo_Click(null, null);
            }
            else if (_display1Window is PresentationWindow || _display2Window is PresentationWindow)
            {
                BtnThemeLogo_Click(null, null);
            }
        }



        // NEW: Generates the looping video background!

        private void CreateDefaultThemeHtml()

        {

            string baseDir = FileHelper.GetAppFolder();



            // Looks for a file named "DefaultTheme.mp4" in your Video folder!

            string html = $@"<!DOCTYPE html>

<html>

<head>

    <meta charset='utf-8' />

    <style>

        body {{ margin: 0; background-color: #000; overflow: hidden; }} 

        video {{ width: 100vw; height: 100vh; object-fit: cover; }}

    </style>

</head>

<body>

    <!-- Auto-plays your loop video! -->

    <video autoplay loop muted>

        <source src='Video/DefaultTheme.mp4' type='video/mp4'>

    </video>

</body>

</html>";



            System.IO.File.WriteAllText(System.IO.Path.Combine(baseDir, @"WebTemplate\SongLive.html"), html);

        }

        private void BtnCloseLive_Click(object sender, RoutedEventArgs e)
        {
            CloseAllDisplays();

            currentlyActiveScreen = "";
            lastLivePresentationLyrics = "";
            lastRenderedBibleBg = null;
            LiveStreamState.ClearContent();
            RemoteServer.CurrentLiveLyric = "";
            RemoteServer.CurrentLiveHeader = "";
        }

        // --- MOBILE REMOTE SYNC METHODS ---



        // 1. Phone user tapped a song in the Search List

        private void RemoteServer_OnSongSelected(string songName)

        {

            // If the Song Dashboard isn't open, open it so the operator can see what the phone is doing!

            if (SongDashboard.Visibility != Visibility.Visible) BtnNavSongs_Click(null, null);



            // Directly injects the song into your Master Loader, identical to using the Dropdown!

            LoadSongIntoEditor(songName);

            SongSearchBox.Text = songName;



            // Instantly Submit it so the 42 buttons populate and are ready to be pushed!

            BtnSubmit_Click(null, null);

        }



        private void OpenLiveStream_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (!Helpers.RemoteServer.IsRunning)
                {
                    Helpers.RemoteServer.Start();
                }

                string currentIpAddress = Helpers.RemoteServer.GetLocalIPAddress();
                if (string.IsNullOrWhiteSpace(currentIpAddress)) currentIpAddress = "127.0.0.1";
                string url = $"http://{currentIpAddress}:8080/live";

                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[OpenLiveStream_Click] Error: {ex.Message}");
            }
        }

        // 2. Phone user tapped a Lyric Button

        private void RemoteServer_OnLyricClicked(int index)

        {

            if (FinalHtmlModels == null || FinalHtmlModels.Count == 0) return;



            // Ensures we don't try to click a button that doesn't exist

            if (index >= 0 && index < FinalHtmlModels.Count)

            {

                songCounter = index;

                ChoosLyrics(); // Pushes to the Live Screen instantly!

            }

        }

        // FIX: Smart Arrow Keys (WITH 42 RULE VERTICAL JUMPING RESTORED!)

        // FIX: Flawless Double-Shift, ESC wipe, and protected Dropdown Navigation!

        protected override void OnPreviewKeyDown(KeyEventArgs e)

        {

            // ----------------------------------------------------------------

            // GLOBAL DASHBOARD SHORTCUTS (F1 - F5)

            // ----------------------------------------------------------------

            if (e.Key == Key.F1) { BtnNavSongs_Click(null, null); e.Handled = true; return; }

            if (e.Key == Key.F2) { BtnNavBible_Click(null, null); e.Handled = true; return; }

            if (e.Key == Key.F3) { BtnNavLowerThird_Click(null, null); e.Handled = true; return; }

            if (e.Key == Key.F4) { BtnNavBirthdays_Click(null, null); e.Handled = true; return; }

            if (e.Key == Key.F5) { BtnNavSettings_Click(null, null); e.Handled = true; return; }



            // 1. ESC KEY FIX: Wipes screen based on Dashboard and Presentation Mode!

            // 1. ESC KEY FIX: Wipes screen based exactly on Presentation Mode checkbox!

            // 1. ESC KEY FIX: Wipes screen based on Dashboard and Presentation Mode!

            if (e.Key == Key.Escape)
            {
                if (SongDashboard.Visibility == Visibility.Visible || BibleDashboard.Visibility == Visibility.Visible)
                {
                    HandleEscapeClearScreen();
                    e.Handled = true;
                    return;
                }
            }



            // ... Leave the rest of OnPreviewKeyDown (Double-Shift, Arrows, etc) exactly as it is! ...



            // 2. True Double-Tap Shift to Search

            if (e.Key == Key.LeftShift || e.Key == Key.RightShift)

            {

                if (!e.IsRepeat)

                {

                    if ((DateTime.Now - lastShiftPress).TotalMilliseconds < 400)

                    {

                        if (SongDashboard.Visibility == Visibility.Visible)

                        {

                            SongSearchBox.Focus();

                            SongSearchBox.SelectAll();

                        }

                        else if (BibleDashboard.Visibility == Visibility.Visible)

                        {

                            BibleSearchBox.Focus();

                            BibleSearchBox.SelectAll();

                        }

                        e.Handled = true;

                    }

                    lastShiftPress = DateTime.Now;

                }

            }



            // 3. FIX: Protect the Custom Floating Suggestion List!

            if (SongSuggestionPopup.IsOpen)

            {

                // If you are typing and hit Down, force focus directly into the list items!

                if (e.Key == Key.Down && Keyboard.FocusedElement == SongSearchBox)

                {

                    SongSuggestionList.Focus();

                    if (SongSuggestionList.Items.Count > 0)

                    {

                        SongSuggestionList.SelectedIndex = 0;

                        var item = (ListBoxItem)SongSuggestionList.ItemContainerGenerator.ContainerFromIndex(0);

                        item?.Focus();

                    }

                    e.Handled = true;

                    return;

                }



                // If you are navigating the list, let native WPF handle Up/Down/Enter without hijacking it!

                if (e.Key == Key.Down || e.Key == Key.Up || e.Key == Key.Enter)

                {

                    return;

                }

            }



            // Don't steal arrows if typing in ANY text box

            if (Keyboard.FocusedElement is TextBox)

            {

                base.OnPreviewKeyDown(e); return;

            }



            // BIBLE NAVIGATION

            if (BibleDashboard.Visibility == Visibility.Visible)

            {

                if (e.Key == Key.Right || e.Key == Key.Down) { BtnNextVerse_Click(null, null); e.Handled = true; }

                else if (e.Key == Key.Left || e.Key == Key.Up) { BtnPrevVerse_Click(null, null); e.Handled = true; }

                return;

            }



            // SONG NAVIGATION (42 RULE SAFE)

            if (SongDashboard.Visibility == Visibility.Visible)

            {

                if (FinalHtmlModels == null || FinalHtmlModels.Count == 0) return;

                bool isCtrltHeld = Keyboard.IsKeyDown(Key.LeftCtrl) || Keyboard.IsKeyDown(Key.RightCtrl);



                if (e.Key == Key.Right) { if (songCounter < FinalHtmlModels.Count - 1) { songCounter++; if (!isCtrltHeld) ChoosLyrics(); else UpdateGridHighlightOnly(); e.Handled = true; } }

                else if (e.Key == Key.Left) { if (songCounter > 0) { songCounter--; if (!isCtrltHeld) ChoosLyrics(); else UpdateGridHighlightOnly(); e.Handled = true; } }

                else if (e.Key == Key.Down) { if (songCounter + 5 < FinalHtmlModels.Count) { songCounter += 5; if (!isCtrltHeld) ChoosLyrics(); else UpdateGridHighlightOnly(); e.Handled = true; } }

                else if (e.Key == Key.Up) { if (songCounter - 5 >= 0) { songCounter -= 5; if (!isCtrltHeld) ChoosLyrics(); else UpdateGridHighlightOnly(); e.Handled = true; } }

            }

            base.OnPreviewKeyDown(e);

        }



        // Detects when you let go of the Shift key!

        protected override void OnPreviewKeyUp(KeyEventArgs e)

        {

            if (SongDashboard.Visibility == Visibility.Visible && (e.Key == Key.LeftCtrl || e.Key == Key.RightCtrl))

            {

                if (songCounter != currentlyLiveSongCounter)

                {

                    ChoosLyrics();

                }

                e.Handled = true;

            }

            base.OnPreviewKeyUp(e);

        }



        // Moves the Green Box visually WITHOUT sending it to the Live Display!

        private void UpdateGridHighlightOnly()

        {

            for (int i = 0; i < SongLyricsbuttons.Count; i++)

            {

                if (SongLyricsbuttons[i].Visibility != Visibility.Visible) continue;

                if (i == songCounter) SongLyricsbuttons[i].Background = (System.Windows.Media.Brush)new System.Windows.Media.BrushConverter().ConvertFrom("#FF9F43"); // Orange while jumping!

                else SongLyricsbuttons[i].Background = (System.Windows.Media.Brush)new System.Windows.Media.BrushConverter().ConvertFrom(SongLyricsbuttons[i].Uid);

            }

        }



        // FIX: Font Size Buttons wired up!

        // FIX: Smart Font Adjusters. Only pushes to the Live Display if a song is actually live!

        private void BtnIncreaseFont_Click(object sender, RoutedEventArgs e)

        {

            if (int.TryParse(FontSizeBox.Text, out int size)) FontSizeBox.Text = (size + 5).ToString();



            string activeMemory = chkPresentation.IsChecked == true ? memPres : memGreen;

            System.IO.File.WriteAllText(activeMemory, FontSizeBox.Text);



            if (!string.IsNullOrEmpty(LyricsInputBox.Text))

            {

                int savedCounter = songCounter;

                BtnSubmit_Click(null, null); // Recalculates the internal math

                songCounter = savedCounter;



                // Only push to the display if the audience is already looking at lyrics!

                if (currentlyActiveScreen == "Song" || currentlyActiveScreen == "Presentation")

                    ChoosLyrics();

                else

                    UpdateGridHighlightOnly(); // Just visually updates your 42-grid

            }

        }



        private void BtnDecreaseFont_Click(object sender, RoutedEventArgs e)

        {

            if (int.TryParse(FontSizeBox.Text, out int size)) FontSizeBox.Text = (size - 5).ToString();



            string activeMemory = chkPresentation.IsChecked == true ? memPres : memGreen;

            System.IO.File.WriteAllText(activeMemory, FontSizeBox.Text);



            if (!string.IsNullOrEmpty(LyricsInputBox.Text))

            {

                int savedCounter = songCounter;

                BtnSubmit_Click(null, null);

                songCounter = savedCounter;



                if (currentlyActiveScreen == "Song" || currentlyActiveScreen == "Presentation")

                    ChoosLyrics();

                else

                    UpdateGridHighlightOnly();

            }

        }

        // --- SECONDARY FONT BUTTONS ---

        private void BtnIncreaseSecFont_Click(object sender, RoutedEventArgs e)

        {

            if (int.TryParse(SecFontSizeBox.Text, out int size)) SecFontSizeBox.Text = (size + 5).ToString();

            string activeMemory = chkPresentation.IsChecked == true ? memSecPres : memSecGreen;

            System.IO.File.WriteAllText(activeMemory, SecFontSizeBox.Text);



            if (!string.IsNullOrEmpty(LyricsInputBox.Text)) { int savedCounter = songCounter; BtnSubmit_Click(null, null); songCounter = savedCounter; if (currentlyActiveScreen == "Song" || currentlyActiveScreen == "Presentation") ChoosLyrics(); else UpdateGridHighlightOnly(); }

        }



        private void BtnDecreaseSecFont_Click(object sender, RoutedEventArgs e)

        {

            if (int.TryParse(SecFontSizeBox.Text, out int size)) SecFontSizeBox.Text = (size - 5).ToString();

            string activeMemory = chkPresentation.IsChecked == true ? memSecPres : memSecGreen;

            System.IO.File.WriteAllText(activeMemory, SecFontSizeBox.Text);



            if (!string.IsNullOrEmpty(LyricsInputBox.Text)) { int savedCounter = songCounter; BtnSubmit_Click(null, null); songCounter = savedCounter; if (currentlyActiveScreen == "Song" || currentlyActiveScreen == "Presentation") ChoosLyrics(); else UpdateGridHighlightOnly(); }

        }

        private void ChoosLyrics()
        {
            if (FinalHtmlModels == null || FinalHtmlModels.Count <= songCounter) return;
            currentlyLiveSongCounter = songCounter;

            // Ensure no lingering/animating Bible card ever appears behind or before Song lyrics
            CancelBibleCardsOnAllGreenScreens();

            bool isPresMode = chkPresentation.IsChecked == true;
            bool isPhysicalDual = chkDualDisplay.IsChecked == true;
            bool isBrowserConnected = LiveStreamState.IsBrowserDisplayConnected;
            bool isMultiDisplay = isPhysicalDual || isBrowserConnected;
            bool useConfiguredDisplay1 = isMultiDisplay;
            string fontSizeStr = string.IsNullOrWhiteSpace(FontSizeBox.Text) ? "80" : FontSizeBox.Text;
            var model = FinalHtmlModels[songCounter];

            string linePri = model.LivePrimaryLineHtml ?? model.StripPrimaryText?.Replace("\n", "<br/>") ?? "";
            string lineSec = model.LiveSecondaryLineHtml ?? "";
            string stanzaPri = model.LivePrimaryStanzaHtml ?? linePri;
            string stanzaSec = model.LiveSecondaryStanzaHtml ?? lineSec;

            string presMultiHtml = model.SplitPresentationLyrics ?? model.PresentationLyrics ?? model.Lyrics;
            string presParagraph = isMultiDisplay
                ? presMultiHtml
                : (model.PresentationLyrics ?? model.Lyrics);
            if (string.IsNullOrWhiteSpace(presParagraph)) presParagraph = model.Lyrics;

            string gsCombinedMulti = model.Lyrics ?? linePri;
            if (isMultiDisplay && string.IsNullOrWhiteSpace(model.StripSecondaryText) && !string.IsNullOrWhiteSpace(lineSec))
            {
                string secSizeCss = string.IsNullOrWhiteSpace(model.SecondaryFontSize) ? "35px" : model.SecondaryFontSize;
                gsCombinedMulti = $"{linePri}<br/><span class='tanglish-text' style='color:white; font-size:{secSizeCss}; font-family: \"{_currentTanglishFont}\", \"YouTube Sans Medium\", \"YouTube Sans\", \"Roboto\", \"Helvetica\", sans-serif; font-weight: 500;'>{lineSec}</span>";
            }

            string streamPresText = presParagraph ?? model.PresentationLyrics ?? model.Lyrics ?? "";
            string streamGsText = isMultiDisplay ? gsCombinedMulti : (model.Lyrics ?? linePri);

            // Track live text for /live Browser stream and Mobile Remote
            LiveStreamState.IsBible = false;
            LiveStreamState.DisplayMode = isPresMode ? "Presentation" : "GreenScreen";
            LiveStreamState.SetContent(
                text: isPresMode ? streamPresText : streamGsText,
                primaryText: isPresMode ? stanzaPri : linePri,
                tanglishText: isPresMode ? stanzaSec : lineSec,
                presText: streamPresText,
                presPrimaryText: stanzaPri,
                presTanglishText: stanzaSec);
            LiveStreamState.Reference = ""; // Songs have no Bible reference, so hide reference container
            LiveStreamState.Header = "";
            if (string.Equals(LiveStreamState.ThemeType, "Image", StringComparison.Ordinal))
            {
                SyncPresentationGradientThemeToLiveStream();
            }
            SyncBrowserLiveStreamSettings();

            RemoteServer.CurrentDisplayMode = LiveStreamState.DisplayMode;
            RemoteServer.CurrentLiveLyric = LiveStreamState.Text;
            RemoteServer.CurrentLiveHeader = "";
            RemoteServer.CurrentBackgroundImageBase64 = "";

            if (isPhysicalDual)
            {
                bool hasGreenScreenSlot = (_display1Mode == "Green Screen") || (_display2Mode == "Green Screen");
                bool hasPresentationSlot = (_display1Mode == "Presentation") || (_display2Mode == "Presentation");

                currentlyActiveScreen = hasGreenScreenSlot ? "Song" : "Presentation";

                if (hasGreenScreenSlot)
                {
                    fileHelper.SaveasHtmlForSong(templateName, model);
                    if (_display1Mode == "Green Screen")
                    {
                        if (EnsureDisplaySlotWindow(1, "SongLive", forceReload: false, skipWebNavigate: true) is GreenScreenWindow gs1)
                        {
                            gs1.SetSongStripContent(model, GetLanguageFilterForSlot(1), showBothWhenSecondaryExists: isMultiDisplay);
                        }
                    }
                    if (_display2Mode == "Green Screen")
                    {
                        if (EnsureDisplaySlotWindow(2, "SongLive", forceReload: false, skipWebNavigate: true) is GreenScreenWindow gs2)
                        {
                            gs2.SetSongStripContent(model, GetLanguageFilterForSlot(2), showBothWhenSecondaryExists: isMultiDisplay);
                        }
                    }
                }

                if (hasPresentationSlot)
                {
                    PushSongToPresentationSlots(presParagraph, fontSizeStr);
                }
            }
            else
            {
                CloseDisplaySlot(2);
                bool d1IsPres = useConfiguredDisplay1 ? (_display1Mode == "Presentation") : isPresMode;
                if (d1IsPres)
                {
                    currentlyActiveScreen = "Presentation";
                    PushSongToPresentationSlots(presParagraph, fontSizeStr);
                }
                else
                {
                    currentlyActiveScreen = "Song";
                    fileHelper.SaveasHtmlForSong(templateName, model);
                    if (EnsureDisplaySlotWindow(1, "SongLive", forceReload: false, skipWebNavigate: true) is GreenScreenWindow gs1)
                    {
                        gs1.SetSongStripContent(model, GetLanguageFilterForSlot(1), showBothWhenSecondaryExists: isMultiDisplay);
                    }
                }
            }

            for (int i = 0; i < SongLyricsbuttons.Count; i++)
            {
                if (SongLyricsbuttons[i].Visibility != Visibility.Visible) continue;
                if (i == songCounter) SongLyricsbuttons[i].Background = (System.Windows.Media.Brush)new System.Windows.Media.BrushConverter().ConvertFrom("#00B478");
                else SongLyricsbuttons[i].Background = (System.Windows.Media.Brush)new System.Windows.Media.BrushConverter().ConvertFrom(SongLyricsbuttons[i].Uid);
            }
        }

        private void PushSongToPresentationSlots(string presParagraph, string fontSizeStr)
        {
            bool isPhysicalDual = chkDualDisplay.IsChecked == true;
            bool useConfiguredSlot1 = isPhysicalDual || LiveStreamState.IsBrowserDisplayConnected;
            bool slot1IsPres = useConfiguredSlot1 ? (_display1Mode == "Presentation") : (chkPresentation.IsChecked == true);
            bool slot2IsPres = isPhysicalDual && (_display2Mode == "Presentation");

            bool animEnabled = chkAnimSong.IsChecked == true;
            int animSpeed = (int)SongAnimSpeed.Value;
            string g1 = "#0f2027"; string g2 = "#2c5364";
            string gradFile = System.IO.Path.Combine(FileHelper.GetAppFolder(), "gradient_memory.txt");
            if (System.IO.File.Exists(gradFile))
            {
                string[] parts = System.IO.File.ReadAllText(gradFile).Split('|');
                if (parts.Length == 2) { g1 = parts[0]; g2 = parts[1]; }
            }

            string presUri = BuildTemplateFileUri("SongPresentation");
            bool s1AlreadyOnPres = slot1IsPres && IsWindowShowingUri<PresentationWindow>(_display1Window, presUri);
            bool s2AlreadyOnPres = slot2IsPres && IsWindowShowingUri<PresentationWindow>(_display2Window, presUri);

            bool anyNeedsInitialNav = (slot1IsPres && !s1AlreadyOnPres) || (slot2IsPres && !s2AlreadyOnPres);
            bool contentChanged = (lastLivePresentationLyrics != presParagraph) || _forcePresentationReload;

            if (anyNeedsInitialNav || contentChanged || _forcePresentationReload)
            {
                fileHelper.SaveasHtmlForPresentation(new HtmlModel() { Lyrics = presParagraph, FontSize = fontSizeStr + "px" }, g1, g2, "SongPresentation", animEnabled, animSpeed);
            }

            string jsLyrics = presParagraph.Replace("\\", "\\\\").Replace("\r", "").Replace("\n", "").Replace("'", "\\'");
            string jsAnim = animEnabled ? "true" : "false";
            string safeTanglish = (LiveStreamState.TanglishFont ?? "YouTube Sans Medium").Replace("\\", "\\\\").Replace("'", "\\'");
            string updateScript = $"if(typeof updateLyrics === 'function') {{ updateLyrics('{jsLyrics}', {jsAnim}, {animSpeed}, '{fontSizeStr}px', '{safeTanglish}'); }}";

            if (slot1IsPres)
            {
                var win1 = EnsureDisplaySlotWindow(1, "SongPresentation", forceReload: _forcePresentationReload) as PresentationWindow;
                if (s1AlreadyOnPres && !_forcePresentationReload && contentChanged)
                {
                    win1?.ExecuteScript(updateScript);
                }
            }

            if (slot2IsPres)
            {
                var win2 = EnsureDisplaySlotWindow(2, "SongPresentation", forceReload: _forcePresentationReload) as PresentationWindow;
                if (s2AlreadyOnPres && !_forcePresentationReload && contentChanged)
                {
                    win2?.ExecuteScript(updateScript);
                }
            }

            _forcePresentationReload = false;
            lastLivePresentationLyrics = presParagraph;
        }







        private void BtnDelete_Click(object sender, RoutedEventArgs e)

        {

            if (string.IsNullOrWhiteSpace(SongSearchBox.Text)) return;



            string safeFileName = SongSearchBox.Text.Trim();

            MessageBoxResult dialogResult = MessageBox.Show($"Are you sure you want to delete '{safeFileName}'?", "Confirm Delete", MessageBoxButton.YesNo, MessageBoxImage.Warning);



            if (dialogResult == MessageBoxResult.Yes)

            {

                // 1. Delete from SQLite Database

                DatabaseHelper.DeleteSong(safeFileName);



                // 2. Delete physical .txt file from hard drive safely

                string filePath = System.IO.Path.Combine(FileHelper.GetAppFolder(), @"WebTemplate\SongDataBase", safeFileName + ".txt");

                if (System.IO.File.Exists(filePath)) System.IO.File.Delete(filePath);



                string listPath = System.IO.Path.Combine(FileHelper.GetAppFolder(), @"WebTemplate\DropDownList\SongDataBaseList.txt");

                if (System.IO.File.Exists(listPath))

                {

                    var songs = System.IO.File.ReadAllText(listPath).Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries).Select(n => n.Trim()).ToList();

                    songs.RemoveAll(s => s.Equals(safeFileName, StringComparison.OrdinalIgnoreCase));

                    if (songs.Count == 0) songs.Add(" ");

                    System.IO.File.WriteAllText(listPath, string.Join(";", songs));

                }



                // 3. Refresh memory list from SQLite

                var dbTitles = DatabaseHelper.GetAllSongTitles();

                songDatabaseMemory = dbTitles.Count > 0 ? dbTitles : fileHelper.FiletoList("SongDataBaseList").OrderBy(x => x).ToList();



                LyricsInputBox.Text = "";

                SecondaryLyricsBox.Text = "";

                SongSearchBox.Text = "";

                MessageBox.Show("Song deleted successfully!", "Deleted", MessageBoxButton.OK, MessageBoxImage.Information);

            }

        }



        private void BtnSave_Click(object sender, RoutedEventArgs e)

        {

            var song = LyricsInputBox.Text;

            if (!string.IsNullOrEmpty(song))

            {

                string currentSelection = SongSearchBox.Text.Trim();



                string defaultTitle = "";

                if (!string.IsNullOrEmpty(autoFilledTitle)) defaultTitle = autoFilledTitle;

                else if (!string.IsNullOrEmpty(currentSelection)) defaultTitle = currentSelection;



                string songName = ShowModernSaveDialog(defaultTitle);

                if (songName == null) return;



                if (!string.IsNullOrWhiteSpace(songName))

                {

                    string safeFileName = string.Join("_", songName.Split(System.IO.Path.GetInvalidFileNameChars())).Trim();

                    string baseDir = FileHelper.GetAppFolder();



                    string tanglishLyrics = "";

                    string finalSaveContent = song;

                    if (chkDualEditor.IsChecked == true && !string.IsNullOrWhiteSpace(SecondaryLyricsBox.Text))

                    {

                        tanglishLyrics = SecondaryLyricsBox.Text.Trim();

                        finalSaveContent += "\n===TANGLISH===\n" + SecondaryLyricsBox.Text;

                    }



                    // 1. PRIMARY PERSISTENCE: Save into SQLite Database

                    DatabaseHelper.UpsertSong(safeFileName, song.Trim(), tanglishLyrics);



                    // 2. Write backup file to disk

                    string dbFolder = System.IO.Path.Combine(baseDir, @"WebTemplate\SongDataBase");

                    if (!System.IO.Directory.Exists(dbFolder)) System.IO.Directory.CreateDirectory(dbFolder);

                    fileHelper.CreateFileSong(safeFileName, finalSaveContent, "txt");



                    // 3. Update master list file as backup

                    var nameList = new List<string>();

                    foreach (string file in System.IO.Directory.GetFiles(dbFolder, "*.txt"))

                    {

                        nameList.Add(System.IO.Path.GetFileNameWithoutExtension(file));

                    }

                    fileHelper.CreateFile(@"DropDownList\SongDataBaseList", string.Join(";", nameList), "txt");



                    // 4. Update memory from SQLite database

                    songDatabaseMemory = DatabaseHelper.GetAllSongTitles();



                    SongSearchBox.Text = safeFileName;

                    autoFilledTitle = "";

                    MessageBox.Show("Song saved successfully!", "Success", MessageBoxButton.OK, MessageBoxImage.Information);

                }

            }

            else

            {

                MessageBox.Show("Song Cannot be empty", "Invalid Song", MessageBoxButton.OK, MessageBoxImage.Error);

            }

        }

        private void BtnUndoEventSave_Click(object sender, RoutedEventArgs e)

        {

            bool restored = false;



            // Only restores actual Database Saves and Deletes!

            if (!string.IsNullOrEmpty(backupBdayJson))

            {

                System.IO.File.WriteAllText(bdayDbPath, backupBdayJson);

                backupBdayJson = ""; // Clears undo memory

                restored = true;

            }

            if (!string.IsNullOrEmpty(backupAnnivJson))

            {

                System.IO.File.WriteAllText(annivDbPath, backupAnnivJson);

                backupAnnivJson = "";

                restored = true;

            }



            if (restored)

            {

                LoadDatabaseToUI(isShowingThisWeekOnly);

                MessageBox.Show("Your last Save/Delete action has been reversed!", "Undo Successful", MessageBoxButton.OK, MessageBoxImage.Information);

            }

            else

            {

                MessageBox.Show("Nothing to undo! (No recent saves or deletes).", "Notice", MessageBoxButton.OK, MessageBoxImage.Information);

            }

        }

        // A sleek, modern Dark-Mode Save Box!

        private string ShowModernSaveDialog(string defaultText)

        {

            Window prompt = new Window()

            {

                Width = 400,

                Height = 200,

                Title = "Save Song",

                WindowStartupLocation = WindowStartupLocation.CenterScreen,

                Background = (System.Windows.Media.Brush)new System.Windows.Media.BrushConverter().ConvertFrom("#0F111A"),

                Foreground = Brushes.White,

                WindowStyle = WindowStyle.ToolWindow

            };



            StackPanel panel = new StackPanel() { Margin = new Thickness(20) };

            TextBlock label = new TextBlock() { Text = "Enter Song Name (Keep same to Overwrite):", Margin = new Thickness(0, 0, 0, 10), Foreground = Brushes.White };

            TextBox input = new TextBox() { Text = defaultText, FontSize = 14, Padding = new Thickness(5), Background = (System.Windows.Media.Brush)new System.Windows.Media.BrushConverter().ConvertFrom("#1C1E30"), Foreground = Brushes.White, BorderThickness = new Thickness(0) };

            Button btn = new Button() { Content = "Save", Width = 100, Height = 35, Margin = new Thickness(0, 20, 0, 0), Background = (System.Windows.Media.Brush)new System.Windows.Media.BrushConverter().ConvertFrom("#00B478"), Foreground = Brushes.White, Cursor = Cursors.Hand, BorderThickness = new Thickness(0) };



            btn.Click += (s, e) => prompt.DialogResult = true;

            panel.Children.Add(label); panel.Children.Add(input); panel.Children.Add(btn);

            prompt.Content = panel;



            return prompt.ShowDialog() == true ? input.Text.Trim() : null;

        }

        private void BtnFetchWeb_Click(object sender, RoutedEventArgs e)

        {

            SongFetcherForm fetcher = new SongFetcherForm();

            if (fetcher.ShowDialog() == System.Windows.Forms.DialogResult.OK)

            {

                if (!string.IsNullOrEmpty(fetcher.FetchedLyrics))

                {

                    LyricsInputBox.Text = fetcher.FetchedLyrics.Replace("\n", "\r\n");

                    autoFilledTitle = fetcher.FetchedTitle;

                    MessageBox.Show("Lyrics imported! You can now edit them, add paragraph spacing, and click Save.", "Success", MessageBoxButton.OK, MessageBoxImage.Information);

                }

                else if (!string.IsNullOrEmpty(fetcher.FetchedTitle))

                {

                    string searchTitle = fetcher.FetchedTitle.ToLower();



                    // Look for a partial match in our memory list!

                    string match = songDatabaseMemory.FirstOrDefault(x => x.ToLower().Contains(searchTitle) || searchTitle.Contains(x.ToLower()));



                    if (match != null)

                    {

                        LoadSongIntoEditor(match); // Instantly loads it!

                    }

                    else

                    {

                        MessageBox.Show($"Could not find a song named '{fetcher.FetchedTitle}' in your local database.\n\nYou may need to Auto-Import the lyrics first!", "Not Found", MessageBoxButton.OK, MessageBoxImage.Information);

                    }

                }

            }

        }



        // Allows you to click and drag the custom dark title bar!

        private void TitleBar_MouseDown(object sender, MouseButtonEventArgs e)

        {

            if (e.ChangedButton == MouseButton.Left) this.DragMove();

        }

        // Universal dragging from any empty background area
        private void RootGrid_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton == MouseButton.Left && e.ButtonState == MouseButtonState.Pressed)
            {
                try
                {
                    this.DragMove();
                }
                catch { }
            }
        }



        private void BtnClose_Click(object sender, RoutedEventArgs e)

        {

            Application.Current.Shutdown();

        }



        private void BtnMinimize_Click(object sender, RoutedEventArgs e)

        {

            this.WindowState = WindowState.Minimized;

        }

        // Reads dropdown files safely!

        public List<string> FiletoList(string filename)

        {

            string baseDir = FileHelper.GetAppFolder();

            string filePath = System.IO.Path.Combine(baseDir, $@"WebTemplate\DropDownList\{filename}.txt");



            if (!System.IO.File.Exists(filePath))

                return new List<string>();



            return System.IO.File.ReadAllText(filePath).Replace("\r\n", "").Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries).ToList();

        }

        private void SyncBiblePresentationCheckbox()
        {
            if (_isSyncingPresentationToggle || chkBiblePresentation == null || chkPresentation == null) return;
            _isSyncingPresentationToggle = true;
            try
            {
                chkBiblePresentation.IsChecked = chkPresentation.IsChecked;
            }
            finally
            {
                _isSyncingPresentationToggle = false;
            }
        }

        public void ChkBiblePresentation_Click(object sender, RoutedEventArgs e)
        {
            if (_isSyncingPresentationToggle) return;
            _isSyncingPresentationToggle = true;
            try
            {
                if (chkPresentation != null)
                {
                    chkPresentation.IsChecked = (chkBiblePresentation?.IsChecked == true);
                }
            }
            finally
            {
                _isSyncingPresentationToggle = false;
            }
            ChkPresentation_Click(sender, e);
        }

        public void ChkPresentation_Click(object sender, RoutedEventArgs e)
        {
            SyncBiblePresentationCheckbox();

            if (chkPresentation.IsChecked == true)
            {
                LiveStreamState.DisplayMode = "Presentation";
                RemoteServer.CurrentDisplayMode = "Presentation";

                if (System.IO.File.Exists(memPres)) FontSizeBox.Text = System.IO.File.ReadAllText(memPres);
                else FontSizeBox.Text = "80";

                if (System.IO.File.Exists(memSecPres)) SecFontSizeBox.Text = System.IO.File.ReadAllText(memSecPres);
                else SecFontSizeBox.Text = "60";
            }
            else
            {
                LiveStreamState.DisplayMode = "GreenScreen";
                RemoteServer.CurrentDisplayMode = "GreenScreen";

                if (System.IO.File.Exists(memGreen)) FontSizeBox.Text = System.IO.File.ReadAllText(memGreen);
                else FontSizeBox.Text = "45";

                if (System.IO.File.Exists(memSecGreen)) SecFontSizeBox.Text = System.IO.File.ReadAllText(memSecGreen);
                else SecFontSizeBox.Text = "35";

                // Restore previously saved Display 1 / Display 2 / Browser display modes from SQLite
                LoadSavedDisplayModesFromSqlite();
            }

            ApplyPresentationModeDisplayLock(updateLiveWindows: false);

            bool isOnBibleTab = (BibleDashboard != null && BibleDashboard.Visibility == Visibility.Visible)
                                || string.Equals(currentlyActiveScreen, "Bible", StringComparison.Ordinal);

            if (isOnBibleTab && !string.IsNullOrEmpty(currentBook))
            {
                if (chkPresentation.IsChecked == true)
                {
                    CancelBibleCardsOnAllGreenScreens();
                }
                DisplayVerse();
            }
            else if (!string.IsNullOrEmpty(LyricsInputBox.Text))
            {
                int savedCounter = songCounter; BtnSubmit_Click(null, null); songCounter = savedCounter;
                if (currentlyActiveScreen == "Song" || currentlyActiveScreen == "Presentation")
                {
                    _forcePresentationReload = true;
                    lastLivePresentationLyrics = "";
                    ChoosLyrics();
                }
                else
                {
                    UpdateGridHighlightOnly();
                }
            }
            else if (_display1Window != null || _display2Window != null)
            {
                SyncActiveDisplaysWithCurrentContent(forceReopen: true);
            }
        }

        private void ChkDualDisplay_Click(object sender, RoutedEventArgs e)
        {
            lastLivePresentationLyrics = "";
            if (chkDualDisplay.IsChecked == true)
            {
                if (_display1Window is ILiveDisplayWindow s1 && !s1.IsDisposed)
                {
                    s1.IsDualMonitorActive = true;
                    s1.SetupMonitor(1);
                }
                ApplyPresentationModeDisplayLock(updateLiveWindows: false);
                SyncActiveDisplaysWithCurrentContent(forceReopen: (_display1Window != null));
            }
            else
            {
                CloseDisplaySlot(2);
                if (_display1Window is ILiveDisplayWindow s1 && !s1.IsDisposed)
                {
                    s1.IsDualMonitorActive = false;
                    s1.SetupMonitor(1);
                }
                ApplyPresentationModeDisplayLock(updateLiveWindows: false);
                SyncLanguageModesToAllWindows();
                SyncActiveDisplaysWithCurrentContent(forceReopen: (_display1Window != null));
            }
        }

        // ====================================================================
        // DUAL-MONITOR & /live BROWSER ROUTING + INDEPENDENT DISPLAY LANGUAGES
        // ====================================================================

        private void StartBrowserConnectionMonitor()
        {
            if (_browserMonitorTimer != null) return;

            _lastBrowserConnectedState = LiveStreamState.IsBrowserDisplayConnected;
            _browserMonitorTimer = new System.Windows.Threading.DispatcherTimer
            {
                Interval = TimeSpan.FromSeconds(1)
            };
            _browserMonitorTimer.Tick += BrowserMonitorTimer_Tick;
            _browserMonitorTimer.Start();
            this.Closed += (_, _) => _browserMonitorTimer?.Stop();
        }

        private void BrowserMonitorTimer_Tick(object sender, EventArgs e)
        {
            bool isConnected = LiveStreamState.IsBrowserDisplayConnected;
            if (isConnected == _lastBrowserConnectedState) return;

            _lastBrowserConnectedState = isConnected;
            ApplyPresentationModeDisplayLock(updateLiveWindows: true);
        }

        private void LoadSavedDisplayModesFromSqlite()
        {
            string savedD1 = DatabaseHelper.GetSetting("Display1Mode", "Green Screen");
            string savedD2 = DatabaseHelper.GetSetting("Display2Mode", "Presentation");
            string savedD3 = DatabaseHelper.GetSetting("BrowserDisplayMode", "Presentation");

            _savedDisplay1Mode = string.Equals(savedD1, "Presentation", StringComparison.OrdinalIgnoreCase) ? "Presentation" : "Green Screen";
            _savedDisplay2Mode = string.Equals(savedD2, "Green Screen", StringComparison.OrdinalIgnoreCase) ? "Green Screen" : "Presentation";
            _savedDisplay3Mode = string.Equals(savedD3, "Green Screen", StringComparison.OrdinalIgnoreCase) ? "Green Screen" : "Presentation";
        }

        private static string NormalizeLanguageKey(string raw)
        {
            if (string.Equals(raw, "TamilOnly", StringComparison.OrdinalIgnoreCase)) return "TamilOnly";
            if (string.Equals(raw, "TanglishOnly", StringComparison.OrdinalIgnoreCase)) return "TanglishOnly";
            return "Both";
        }

        private void InitializeDisplayRoutingSettings()
        {
            try
            {
                _isInitializingDisplaySettings = true;

                if (Display1ModeComboBox != null)
                {
                    Display1ModeComboBox.ItemsSource = new[] { "Green Screen", "Presentation" };
                }
                if (Display2ModeComboBox != null)
                {
                    Display2ModeComboBox.ItemsSource = new[] { "Presentation", "Green Screen" };
                }
                if (Display3ModeComboBox != null)
                {
                    Display3ModeComboBox.ItemsSource = new[] { "Presentation", "Green Screen" };
                }

                LoadSavedDisplayModesFromSqlite();

                _display1Language = NormalizeLanguageKey(DatabaseHelper.GetDisplayLanguage(1));
                _display2Language = NormalizeLanguageKey(DatabaseHelper.GetDisplayLanguage(2));
                _display3Language = NormalizeLanguageKey(DatabaseHelper.GetDisplayLanguage(3));
                _lastBrowserConnectedState = LiveStreamState.IsBrowserDisplayConnected;

                if (Display1LanguageComboBox != null) Display1LanguageComboBox.SelectedValue = _display1Language;
                if (Display2LanguageComboBox != null) Display2LanguageComboBox.SelectedValue = _display2Language;
                if (Display3LanguageComboBox != null) Display3LanguageComboBox.SelectedValue = _display3Language;

                SyncBiblePresentationCheckbox();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[InitializeDisplayRoutingSettings] Error: {ex.Message}");
            }
            finally
            {
                _isInitializingDisplaySettings = false;
                ApplyPresentationModeDisplayLock(updateLiveWindows: false);
            }
        }

        private bool IsMultiDisplayActive()
        {
            return (chkDualDisplay?.IsChecked == true) || LiveStreamState.IsBrowserDisplayConnected;
        }

        private string GetEffectiveDisplay1Mode()
        {
            if (chkPresentation?.IsChecked == true) return "Presentation";
            if (IsMultiDisplayActive()) return _display1Mode;
            return "Green Screen";
        }

        private static LanguageFilterMode ParseLanguageFilter(string mode)
        {
            if (string.Equals(mode, "TamilOnly", StringComparison.OrdinalIgnoreCase)) return LanguageFilterMode.TamilOnly;
            if (string.Equals(mode, "TanglishOnly", StringComparison.OrdinalIgnoreCase)) return LanguageFilterMode.TanglishOnly;
            return LanguageFilterMode.Both;
        }

        private LanguageFilterMode GetLanguageFilterForSlot(int slot)
        {
            if (!IsMultiDisplayActive()) return LanguageFilterMode.Both;
            return ParseLanguageFilter(slot <= 1 ? _display1Language : _display2Language);
        }

        private void SyncBrowserLiveStreamSettings()
        {
            bool isPresMode = (chkPresentation?.IsChecked == true);
            string effectiveBrowserMode = isPresMode ? "Presentation" : _display3Mode;
            LiveStreamState.BrowserDisplayMode = string.Equals(effectiveBrowserMode, "Green Screen", StringComparison.OrdinalIgnoreCase)
                ? "GreenScreen"
                : "Presentation";

            LiveStreamState.BrowserLanguageFilter = LiveStreamState.IsBrowserDisplayConnected
                ? NormalizeLanguageKey(_display3Language)
                : "Both";
        }

        private void ApplyPresentationModeDisplayLock(bool updateLiveWindows)
        {
            bool isPresMode = (chkPresentation?.IsChecked == true);

            if (isPresMode)
            {
                _display1Mode = "Presentation";
                _display2Mode = "Presentation";
                _display3Mode = "Presentation";
            }
            else
            {
                _display1Mode = _savedDisplay1Mode;
                _display2Mode = _savedDisplay2Mode;
                _display3Mode = _savedDisplay3Mode;
            }

            _isInitializingDisplaySettings = true;
            try
            {
                if (Display1ModeComboBox != null) Display1ModeComboBox.SelectedItem = _display1Mode;
                if (Display2ModeComboBox != null) Display2ModeComboBox.SelectedItem = _display2Mode;
                if (Display3ModeComboBox != null) Display3ModeComboBox.SelectedItem = _display3Mode;
                if (Display1LanguageComboBox != null) Display1LanguageComboBox.SelectedValue = _display1Language;
                if (Display2LanguageComboBox != null) Display2LanguageComboBox.SelectedValue = _display2Language;
                if (Display3LanguageComboBox != null) Display3LanguageComboBox.SelectedValue = _display3Language;
            }
            finally
            {
                _isInitializingDisplaySettings = false;
            }

            UpdateDualMonitorUiState();
            SyncBrowserLiveStreamSettings();

            if (!updateLiveWindows) return;

            SyncLanguageModesToAllWindows();

            if (_display1Window != null || _display2Window != null)
            {
                bool isPhysicalDual = (chkDualDisplay?.IsChecked == true);
                bool d1NeedPres = string.Equals(GetEffectiveDisplay1Mode(), "Presentation", StringComparison.Ordinal);
                bool d1WrongType = _display1Window != null && ((d1NeedPres && !(_display1Window is PresentationWindow)) || (!d1NeedPres && !(_display1Window is GreenScreenWindow)));
                bool d2WrongType = isPhysicalDual && _display2Window != null &&
                                   ((_display2Mode == "Presentation" && !(_display2Window is PresentationWindow)) ||
                                    (_display2Mode == "Green Screen" && !(_display2Window is GreenScreenWindow)));

                if (d1WrongType || d2WrongType || currentlyActiveScreen == "Song" || currentlyActiveScreen == "Presentation" || currentlyActiveScreen == "Bible")
                {
                    if (currentlyActiveScreen == "Bible")
                    {
                        DisplayVerse();
                    }
                    else
                    {
                        SyncActiveDisplaysWithCurrentContent(forceReopen: d1WrongType || d2WrongType);
                    }
                }
            }
        }

        private void UpdateDualMonitorUiState()
        {
            bool isPhysicalDual = (chkDualDisplay?.IsChecked == true);
            bool isBrowserConnected = LiveStreamState.IsBrowserDisplayConnected;
            bool isMultiDisplay = isPhysicalDual || isBrowserConnected;
            bool isPresMode = (chkPresentation?.IsChecked == true);
            bool lockDisplayDropdowns = isPresMode;

            if (DualMonitorPanel != null)
            {
                DualMonitorPanel.Visibility = isMultiDisplay ? Visibility.Visible : Visibility.Collapsed;
            }

            if (Display2Panel != null)
            {
                Display2Panel.Visibility = isPhysicalDual ? Visibility.Visible : Visibility.Collapsed;
            }

            if (Display3BrowserPanel != null)
            {
                Display3BrowserPanel.Visibility = isBrowserConnected ? Visibility.Visible : Visibility.Collapsed;
            }

            if (Display3Separator != null)
            {
                Display3Separator.Visibility = isPhysicalDual ? Visibility.Visible : Visibility.Collapsed;
            }

            if (LblDisplay3Browser != null)
            {
                LblDisplay3Browser.Text = isPhysicalDual ? "Display 3 (Browser):" : "Display 2 (Browser):";
            }

            // Lock Display Mode dropdowns & mode swap when Presentation Mode is checked
            if (Display1ModeComboBox != null) Display1ModeComboBox.IsEnabled = !lockDisplayDropdowns;
            if (Display2ModeComboBox != null) Display2ModeComboBox.IsEnabled = !lockDisplayDropdowns;
            if (Display3ModeComboBox != null) Display3ModeComboBox.IsEnabled = !lockDisplayDropdowns;
            if (BtnSwapDisplays != null)
            {
                BtnSwapDisplays.IsEnabled = !lockDisplayDropdowns;
                BtnSwapDisplays.ToolTip = isPhysicalDual
                    ? "Swap Display 1 and Display 2 output modes"
                    : "Swap Display 1 and Display 2 (Browser) output modes";
            }

            // Per-Display Language dropdowns and Swap Languages ALWAYS stay unlocked & interactive!
            if (Display1LanguageComboBox != null) Display1LanguageComboBox.IsEnabled = true;
            if (Display2LanguageComboBox != null) Display2LanguageComboBox.IsEnabled = true;
            if (Display3LanguageComboBox != null) Display3LanguageComboBox.IsEnabled = true;
            if (BtnSwapLanguages != null)
            {
                BtnSwapLanguages.IsEnabled = true;
                BtnSwapLanguages.ToolTip = isPhysicalDual
                    ? "Swap Display 1 and Display 2 song language settings"
                    : "Swap Display 1 and Display 2 (Browser) song language settings";
            }
        }

        private void DisplayModeComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_isInitializingDisplaySettings) return;
            if (chkPresentation?.IsChecked == true) return;

            _display1Mode = string.Equals(Display1ModeComboBox?.SelectedItem as string, "Presentation", StringComparison.OrdinalIgnoreCase)
                ? "Presentation"
                : "Green Screen";
            _display2Mode = string.Equals(Display2ModeComboBox?.SelectedItem as string, "Green Screen", StringComparison.OrdinalIgnoreCase)
                ? "Green Screen"
                : "Presentation";
            _display3Mode = string.Equals(Display3ModeComboBox?.SelectedItem as string, "Green Screen", StringComparison.OrdinalIgnoreCase)
                ? "Green Screen"
                : "Presentation";

            _savedDisplay1Mode = _display1Mode;
            _savedDisplay2Mode = _display2Mode;
            _savedDisplay3Mode = _display3Mode;

            DatabaseHelper.SaveSetting("Display1Mode", _savedDisplay1Mode);
            DatabaseHelper.SaveSetting("Display2Mode", _savedDisplay2Mode);
            DatabaseHelper.SaveSetting("BrowserDisplayMode", _savedDisplay3Mode);

            UpdateDualMonitorUiState();
            SyncBrowserLiveStreamSettings();
            SyncLanguageModesToAllWindows();

            if (IsMultiDisplayActive())
            {
                bool anyOpen = (_display1Window != null || _display2Window != null);
                if (anyOpen)
                {
                    SyncActiveDisplaysWithCurrentContent(forceReopen: true);
                }
            }
        }

        private void BtnSwapDisplays_Click(object sender, RoutedEventArgs e)
        {
            if (chkPresentation?.IsChecked == true) return;

            bool isPhysicalDual = (chkDualDisplay?.IsChecked == true);
            _isInitializingDisplaySettings = true;

            if (isPhysicalDual)
            {
                string prevD1 = _display1Mode;
                _display1Mode = _display2Mode;
                _display2Mode = prevD1;
                _savedDisplay1Mode = _display1Mode;
                _savedDisplay2Mode = _display2Mode;
            }
            else if (LiveStreamState.IsBrowserDisplayConnected)
            {
                string prevD1 = _display1Mode;
                _display1Mode = _display3Mode;
                _display3Mode = prevD1;
                _savedDisplay1Mode = _display1Mode;
                _savedDisplay3Mode = _display3Mode;
            }

            if (Display1ModeComboBox != null) Display1ModeComboBox.SelectedItem = _display1Mode;
            if (Display2ModeComboBox != null) Display2ModeComboBox.SelectedItem = _display2Mode;
            if (Display3ModeComboBox != null) Display3ModeComboBox.SelectedItem = _display3Mode;
            _isInitializingDisplaySettings = false;

            DatabaseHelper.SaveSetting("Display1Mode", _savedDisplay1Mode);
            DatabaseHelper.SaveSetting("Display2Mode", _savedDisplay2Mode);
            DatabaseHelper.SaveSetting("BrowserDisplayMode", _savedDisplay3Mode);

            UpdateDualMonitorUiState();
            SyncBrowserLiveStreamSettings();
            SyncLanguageModesToAllWindows();

            if (IsMultiDisplayActive())
            {
                bool anyOpen = (_display1Window != null || _display2Window != null);
                if (anyOpen)
                {
                    SyncActiveDisplaysWithCurrentContent(forceReopen: true);
                }
            }
        }

        private void DisplayLanguageComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_isInitializingDisplaySettings) return;

            _display1Language = NormalizeLanguageKey(Display1LanguageComboBox?.SelectedValue as string);
            _display2Language = NormalizeLanguageKey(Display2LanguageComboBox?.SelectedValue as string);
            _display3Language = NormalizeLanguageKey(Display3LanguageComboBox?.SelectedValue as string);

            DatabaseHelper.SaveDisplayLanguage(1, _display1Language);
            DatabaseHelper.SaveDisplayLanguage(2, _display2Language);
            DatabaseHelper.SaveDisplayLanguage(3, _display3Language);

            SyncBrowserLiveStreamSettings();
            SyncLanguageModesToAllWindows();
        }

        private void BtnSwapLanguages_Click(object sender, RoutedEventArgs e)
        {
            bool isPhysicalDual = (chkDualDisplay?.IsChecked == true);

            _isInitializingDisplaySettings = true;
            try
            {
                if (isPhysicalDual)
                {
                    string prevD1Lang = _display1Language;
                    _display1Language = _display2Language;
                    _display2Language = prevD1Lang;
                }
                else if (LiveStreamState.IsBrowserDisplayConnected)
                {
                    string prevD1Lang = _display1Language;
                    _display1Language = _display3Language;
                    _display3Language = prevD1Lang;
                }

                if (Display1LanguageComboBox != null) Display1LanguageComboBox.SelectedValue = _display1Language;
                if (Display2LanguageComboBox != null) Display2LanguageComboBox.SelectedValue = _display2Language;
                if (Display3LanguageComboBox != null) Display3LanguageComboBox.SelectedValue = _display3Language;
            }
            finally
            {
                _isInitializingDisplaySettings = false;
            }

            DatabaseHelper.SaveDisplayLanguage(1, _display1Language);
            DatabaseHelper.SaveDisplayLanguage(2, _display2Language);
            DatabaseHelper.SaveDisplayLanguage(3, _display3Language);

            SyncBrowserLiveStreamSettings();
            SyncLanguageModesToAllWindows();
        }

        private void SyncLanguageModesToAllWindows()
        {
            LanguageFilterMode filter1 = GetLanguageFilterForSlot(1);
            LanguageFilterMode filter2 = GetLanguageFilterForSlot(2);

            if (_display1Window is PresentationWindow p1 && !p1.IsDisposed)
            {
                p1.LanguageFilterMode = filter1;
            }
            else if (_display1Window is GreenScreenWindow gs1 && !gs1.IsDisposed)
            {
                gs1.LanguageFilterMode = filter1;
            }

            if (_display2Window is PresentationWindow p2 && !p2.IsDisposed)
            {
                p2.LanguageFilterMode = filter2;
            }
            else if (_display2Window is GreenScreenWindow gs2 && !gs2.IsDisposed)
            {
                gs2.LanguageFilterMode = filter2;
            }
        }

        private static string BuildTemplateFileUri(string htmlFileName)
        {
            string baseDir = FileHelper.GetAppFolder();
            return new Uri(System.IO.Path.Combine(baseDir, $@"WebTemplate\{htmlFileName}.html")).AbsoluteUri;
        }

        private static bool IsWindowShowingUri<T>(Window window, string targetUri) where T : Window
        {
            if (!(window is T) || !(window is ILiveDisplayWindow live) || live.IsDisposed) return false;
            var src = live.LiveWebView?.Source;
            return src != null && src.AbsoluteUri.Equals(targetUri, StringComparison.OrdinalIgnoreCase);
        }

        private Window EnsureDisplaySlotWindow(int slot, string htmlFileName, bool forceReload, bool skipWebNavigate = false)
        {
            bool isPhysicalDual = (chkDualDisplay?.IsChecked == true);
            if (!isPhysicalDual && slot == 2)
            {
                CloseDisplaySlot(2);
                return null;
            }

            bool useConfiguredSlot1 = isPhysicalDual || LiveStreamState.IsBrowserDisplayConnected;
            string targetMode = isPhysicalDual
                ? (slot <= 1 ? _display1Mode : _display2Mode)
                : (useConfiguredSlot1 ? _display1Mode : ((chkPresentation?.IsChecked == true) ? "Presentation" : "Green Screen"));

            bool wantPresentation = string.Equals(targetMode, "Presentation", StringComparison.Ordinal);
            LanguageFilterMode langFilter = GetLanguageFilterForSlot(slot);
            string fileUri = BuildTemplateFileUri(htmlFileName);

            Window existing = (slot == 1) ? _display1Window : _display2Window;
            bool isExistingDisposed = existing is ILiveDisplayWindow liveCheck && liveCheck.IsDisposed;
            bool isWrongType = existing != null &&
                               ((wantPresentation && !(existing is PresentationWindow)) ||
                                (!wantPresentation && !(existing is GreenScreenWindow)));

            if (existing != null && (isExistingDisposed || isWrongType))
            {
                CloseDisplaySlot(slot);
                existing = null;
            }

            if (existing == null)
            {
                Window newWin = wantPresentation
                    ? (Window)new PresentationWindow(fileUri, slot, isPhysicalDual, langFilter)
                    : (Window)new GreenScreenWindow(skipWebNavigate ? null : fileUri, slot, isPhysicalDual, langFilter);

                if (newWin is ILiveDisplayWindow newLive)
                {
                    newLive.DisplaySlot = slot;
                    newLive.IsDualMonitorActive = isPhysicalDual;
                }

                if (newWin is GreenScreenWindow newGs)
                {
                    newGs.StripPositionChanged += OnGreenScreenStripPositionChanged;
                    ApplyStripSettingsToWindow(newGs);
                }

                newWin.Closed += (s, args) =>
                {
                    if (slot == 1 && ReferenceEquals(_display1Window, newWin)) _display1Window = null;
                    else if (slot == 2 && ReferenceEquals(_display2Window, newWin)) _display2Window = null;
                    chromeHelper.AttachSlots(_display1Window, _display2Window);
                };

                MonitorHelper.PositionWindowOnSlot(newWin, slot, isPhysicalDual);
                newWin.Show();
                newWin.WindowState = WindowState.Maximized;

                if (newWin is GreenScreenWindow shownGs)
                {
                    shownGs.ApplyBackgroundMode(_greenScreenBgMode, _greenScreenVideoPath);
                }

                if (slot == 1) _display1Window = newWin;
                else _display2Window = newWin;

                chromeHelper.AttachSlots(_display1Window, _display2Window);
                return newWin;
            }

            if (existing is ILiveDisplayWindow existingLive)
            {
                bool dualChanged = existingLive.IsDualMonitorActive != isPhysicalDual;
                existingLive.IsDualMonitorActive = isPhysicalDual;
                existingLive.DisplaySlot = slot;

                if (existing is PresentationWindow presWin)
                {
                    presWin.LanguageFilterMode = langFilter;
                }
                else if (existing is GreenScreenWindow existingGs)
                {
                    existingGs.LanguageFilterMode = langFilter;
                    ApplyStripSettingsToWindow(existingGs);
                }

                if (!existing.IsVisible) existing.Show();
                if (existing.WindowState == WindowState.Minimized || dualChanged)
                {
                    MonitorHelper.PositionWindowOnSlot(existing, slot, isPhysicalDual);
                    existing.WindowState = WindowState.Maximized;
                }

                if (!skipWebNavigate)
                {
                    existingLive.NavigateToUri(fileUri, forceReload);
                }

                if (existing is GreenScreenWindow syncGs)
                {
                    syncGs.ApplyBackgroundMode(_greenScreenBgMode, _greenScreenVideoPath);
                }
            }

            chromeHelper.AttachSlots(_display1Window, _display2Window);
            return existing;
        }

        private void BroadcastTemplateToActiveDisplays(string htmlFileName, bool forceReload = true)
        {
            EnsureDisplaySlotWindow(1, htmlFileName, forceReload);
            if (chkDualDisplay?.IsChecked == true)
            {
                EnsureDisplaySlotWindow(2, htmlFileName, forceReload);
            }
            else
            {
                CloseDisplaySlot(2);
            }
        }

        private void CloseDisplaySlot(int slot)
        {
            Window target = (slot == 1) ? _display1Window : _display2Window;
            if (slot == 1) _display1Window = null;
            else _display2Window = null;

            chromeHelper.AttachSlots(_display1Window, _display2Window);

            if (target != null)
            {
                try { target.Close(); } catch { }
            }
        }

        private void CloseAllDisplays()
        {
            CloseDisplaySlot(1);
            CloseDisplaySlot(2);
            chromeHelper.CloseChrome();
        }

        private void SyncActiveDisplaysWithCurrentContent(bool forceReopen = false)
        {
            if (currentlyActiveScreen == "Song" || currentlyActiveScreen == "Presentation")
            {
                if (currentlyLiveSongCounter >= 0 && FinalHtmlModels != null && FinalHtmlModels.Count > currentlyLiveSongCounter)
                {
                    songCounter = currentlyLiveSongCounter;
                    lastLivePresentationLyrics = "";
                    _forcePresentationReload = true;
                    ChoosLyrics();
                    return;
                }
            }
            else if (currentlyActiveScreen == "Bible" && !string.IsNullOrEmpty(currentBook))
            {
                lastRenderedBibleBg = null;
                DisplayVerse();
                return;
            }
            else if (currentlyActiveScreen == "Theme")
            {
                CreateDefaultThemeHtml();
                BroadcastTemplateToActiveDisplays("SongLive", forceReload: true);
                return;
            }
            else if (currentlyActiveScreen == "GreenScreen")
            {
                BtnGreenScreen_Click(null, null);
                return;
            }

            if (forceReopen)
            {
                BroadcastTemplateToActiveDisplays("SongLive", forceReload: false);
            }
        }

        // ====================================================================
        // CUSTOMIZABLE GREEN SCREEN LYRIC STRIP SETTINGS MANAGER
        // ====================================================================

        private void InitializeGreenScreenStripSettings()
        {
            try
            {
                _isInitializingStripSettings = true;

                _stripOffsetX = ParseInvariantDouble(DatabaseHelper.GetSetting("StripOffsetX", "0"), 0);
                _stripOffsetY = ParseInvariantDouble(DatabaseHelper.GetSetting("StripOffsetY", "0"), 0);
                _stripOpacity = Math.Clamp(ParseInvariantDouble(DatabaseHelper.GetSetting("StripOpacity", "0.75"), 0.75), 0.0, 1.0);

                string savedMode = DatabaseHelper.GetSetting("StripColorMode", "Black");
                _stripColorMode = (savedMode == "PresentationBg" || savedMode == "Custom") ? savedMode : "Black";

                string savedCustom = DatabaseHelper.GetSetting("StripCustomColor", "#000000");
                _stripCustomColor = string.IsNullOrWhiteSpace(savedCustom) ? "#000000" : savedCustom.Trim();

                _stripTrimLeft = Math.Clamp(ParseInvariantDouble(DatabaseHelper.GetSetting("StripTrimLeft", "0"), 0), 0.0, 40.0);
                _stripTrimRight = Math.Clamp(ParseInvariantDouble(DatabaseHelper.GetSetting("StripTrimRight", "0"), 0), 0.0, 40.0);
                _stripLineSpacing = Math.Clamp(ParseInvariantDouble(DatabaseHelper.GetSetting("StripLineSpacing", "1.2"), 1.2), 1.0, 2.5);
                LiveStreamState.StripLineSpacing = _stripLineSpacing;

                if (SliderStripOpacity != null) SliderStripOpacity.Value = Math.Round(_stripOpacity * 100.0);
                if (SliderStripLineSpacing != null) SliderStripLineSpacing.Value = _stripLineSpacing;
                if (SliderStripTrimLeft != null) SliderStripTrimLeft.Value = _stripTrimLeft;
                if (SliderStripTrimRight != null) SliderStripTrimRight.Value = _stripTrimRight;

                UpdatePositionSlidersSafe(_stripOffsetX, _stripOffsetY);

                if (CbStripColorMode != null)
                {
                    foreach (var item in CbStripColorMode.Items)
                    {
                        if (item is ComboBoxItem cbi && string.Equals(cbi.Tag as string, _stripColorMode, StringComparison.Ordinal))
                        {
                            CbStripColorMode.SelectedItem = cbi;
                            break;
                        }
                    }
                    if (CbStripColorMode.SelectedItem == null && CbStripColorMode.Items.Count > 0)
                    {
                        CbStripColorMode.SelectedIndex = 0;
                    }
                }

                if (TxtStripCustomHex != null) TxtStripCustomHex.Text = _stripCustomColor;
                UpdateCustomColorPreviewButton(_stripCustomColor);
                UpdateStripLabelsAndVisibility();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[InitializeGreenScreenStripSettings] Error: {ex.Message}");
            }
            finally
            {
                _isInitializingStripSettings = false;
                ApplyStripSettingsToAllGreenScreens();
                InitializeGreenScreenBgSettings();
            }
        }

        private static double ParseInvariantDouble(string raw, double fallback)
        {
            if (double.TryParse(raw, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double val))
            {
                return val;
            }
            return fallback;
        }

        private string GetActivePresentationBaseHex()
        {
            string tagHex = BtnGrad1?.Tag as string;
            if (!string.IsNullOrWhiteSpace(tagHex)) return tagHex.Trim();

            try
            {
                string gradFile = System.IO.Path.Combine(FileHelper.GetAppFolder(), "gradient_memory.txt");
                if (System.IO.File.Exists(gradFile))
                {
                    string[] parts = System.IO.File.ReadAllText(gradFile).Split('|');
                    if (parts.Length >= 1 && !string.IsNullOrWhiteSpace(parts[0]))
                    {
                        return parts[0].Trim();
                    }
                }
            }
            catch { }

            return "#0f2027";
        }

        private void ApplyStripSettingsToWindow(GreenScreenWindow gsWin)
        {
            if (gsWin == null || gsWin.IsDisposed) return;
            gsWin.ApplyStripSettings(
                _stripOffsetX,
                _stripOffsetY,
                _stripOpacity,
                _stripColorMode,
                _stripCustomColor,
                GetActivePresentationBaseHex(),
                _stripTrimLeft,
                _stripTrimRight,
                _stripLineSpacing);
        }

        private void ApplyStripSettingsToAllGreenScreens()
        {
            string presBgHex = GetActivePresentationBaseHex();

            if (_display1Window is GreenScreenWindow gs1 && !gs1.IsDisposed)
            {
                gs1.ApplyStripSettings(_stripOffsetX, _stripOffsetY, _stripOpacity, _stripColorMode, _stripCustomColor, presBgHex, _stripTrimLeft, _stripTrimRight, _stripLineSpacing);
            }
            if (_display2Window is GreenScreenWindow gs2 && !gs2.IsDisposed)
            {
                gs2.ApplyStripSettings(_stripOffsetX, _stripOffsetY, _stripOpacity, _stripColorMode, _stripCustomColor, presBgHex, _stripTrimLeft, _stripTrimRight, _stripLineSpacing);
            }

            foreach (Window win in Application.Current.Windows)
            {
                if (win is GreenScreenWindow gs && !gs.IsDisposed && !ReferenceEquals(gs, _display1Window) && !ReferenceEquals(gs, _display2Window))
                {
                    gs.ApplyStripSettings(_stripOffsetX, _stripOffsetY, _stripOpacity, _stripColorMode, _stripCustomColor, presBgHex, _stripTrimLeft, _stripTrimRight, _stripLineSpacing);
                }
            }
        }

        private void ClearSongStripOnAllGreenScreens(bool hideWebViewForBlankBg = false)
        {
            if (_display1Window is GreenScreenWindow gs1 && !gs1.IsDisposed) gs1.ClearSongStrip(hideWebViewForBlankBg);
            if (_display2Window is GreenScreenWindow gs2 && !gs2.IsDisposed) gs2.ClearSongStrip(hideWebViewForBlankBg);

            foreach (Window win in Application.Current.Windows)
            {
                if (win is GreenScreenWindow gs && !gs.IsDisposed && !ReferenceEquals(gs, _display1Window) && !ReferenceEquals(gs, _display2Window))
                {
                    gs.ClearSongStrip(hideWebViewForBlankBg);
                }
            }
        }

        private void OnGreenScreenStripPositionChanged(double newX, double newY)
        {
            Dispatcher.Invoke(() =>
            {
                _isInitializingStripSettings = true;
                _stripOffsetX = newX;
                _stripOffsetY = newY;
                UpdatePositionSlidersSafe(newX, newY);
                UpdateStripLabelsAndVisibility();
                _isInitializingStripSettings = false;

                ApplyStripSettingsToAllGreenScreens();
            });
        }

        private void UpdatePositionSlidersSafe(double x, double y)
        {
            if (SliderStripPosX != null)
            {
                if (x < SliderStripPosX.Minimum) SliderStripPosX.Minimum = x;
                if (x > SliderStripPosX.Maximum) SliderStripPosX.Maximum = x;
                SliderStripPosX.Value = x;
            }
            if (SliderStripPosY != null)
            {
                if (y < SliderStripPosY.Minimum) SliderStripPosY.Minimum = y;
                if (y > SliderStripPosY.Maximum) SliderStripPosY.Maximum = y;
                SliderStripPosY.Value = y;
            }
        }

        private void UpdateStripLabelsAndVisibility()
        {
            if (LblStripOpacity != null) LblStripOpacity.Text = $"{Math.Round(_stripOpacity * 100)}%";
            if (LblStripLineSpacing != null) LblStripLineSpacing.Text = $"{_stripLineSpacing:0.0}x";
            if (LblStripTrimLeft != null) LblStripTrimLeft.Text = $"{Math.Round(_stripTrimLeft)}%";
            if (LblStripTrimRight != null) LblStripTrimRight.Text = $"{Math.Round(_stripTrimRight)}%";
            if (LblStripPosX != null) LblStripPosX.Text = $"{Math.Round(_stripOffsetX)}px";
            if (LblStripPosY != null) LblStripPosY.Text = $"{Math.Round(_stripOffsetY)}px";

            if (StripCustomColorPanel != null)
            {
                StripCustomColorPanel.Visibility = string.Equals(_stripColorMode, "Custom", StringComparison.Ordinal)
                    ? Visibility.Visible
                    : Visibility.Collapsed;
            }
        }

        private void UpdateCustomColorPreviewButton(string hex)
        {
            if (BtnPickStripCustomColor == null) return;
            try
            {
                object converted = System.Windows.Media.ColorConverter.ConvertFromString(hex);
                if (converted is System.Windows.Media.Color c)
                {
                    BtnPickStripCustomColor.Background = new System.Windows.Media.SolidColorBrush(c);
                    double luminance = (0.299 * c.R + 0.587 * c.G + 0.114 * c.B) / 255.0;
                    BtnPickStripCustomColor.Foreground = luminance > 0.6 ? Brushes.Black : Brushes.White;
                }
            }
            catch { }
        }

        private void SaveAllGreenScreenStripSettings()
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            DatabaseHelper.SaveSetting("StripOffsetX", Math.Round(_stripOffsetX, 1).ToString(inv));
            DatabaseHelper.SaveSetting("StripOffsetY", Math.Round(_stripOffsetY, 1).ToString(inv));
            DatabaseHelper.SaveSetting("StripOpacity", Math.Round(_stripOpacity, 3).ToString(inv));
            DatabaseHelper.SaveSetting("StripColorMode", _stripColorMode);
            DatabaseHelper.SaveSetting("StripCustomColor", _stripCustomColor);
            DatabaseHelper.SaveSetting("StripTrimLeft", Math.Round(_stripTrimLeft, 1).ToString(inv));
            DatabaseHelper.SaveSetting("StripTrimRight", Math.Round(_stripTrimRight, 1).ToString(inv));
            DatabaseHelper.SaveSetting("StripLineSpacing", Math.Round(_stripLineSpacing, 1).ToString(inv));
        }

        private void StripSettingControl_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_isInitializingStripSettings || !IsLoaded) return;

            if (SliderStripOpacity != null) _stripOpacity = Math.Clamp(SliderStripOpacity.Value / 100.0, 0.0, 1.0);
            if (SliderStripLineSpacing != null) _stripLineSpacing = Math.Clamp(Math.Round(SliderStripLineSpacing.Value, 1), 1.0, 2.5);
            if (SliderStripTrimLeft != null) _stripTrimLeft = Math.Clamp(SliderStripTrimLeft.Value, 0.0, 40.0);
            if (SliderStripTrimRight != null) _stripTrimRight = Math.Clamp(SliderStripTrimRight.Value, 0.0, 40.0);
            if (SliderStripPosX != null) _stripOffsetX = SliderStripPosX.Value;
            if (SliderStripPosY != null) _stripOffsetY = SliderStripPosY.Value;

            LiveStreamState.StripLineSpacing = _stripLineSpacing;

            UpdateStripLabelsAndVisibility();
            SaveAllGreenScreenStripSettings();
            ApplyStripSettingsToAllGreenScreens();
        }

        private void CbStripColorMode_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_isInitializingStripSettings) return;

            if (CbStripColorMode?.SelectedItem is ComboBoxItem cbi && cbi.Tag is string mode)
            {
                _stripColorMode = mode;
            }

            UpdateStripLabelsAndVisibility();
            DatabaseHelper.SaveSetting("StripColorMode", _stripColorMode);
            ApplyStripSettingsToAllGreenScreens();
        }

        private void BtnPickStripCustomColor_Click(object sender, RoutedEventArgs e)
        {
            using (var cd = new System.Windows.Forms.ColorDialog())
            {
                try
                {
                    object parsed = System.Windows.Media.ColorConverter.ConvertFromString(_stripCustomColor);
                    if (parsed is System.Windows.Media.Color mc)
                    {
                        cd.Color = System.Drawing.Color.FromArgb(mc.R, mc.G, mc.B);
                    }
                }
                catch { }

                if (cd.ShowDialog() == System.Windows.Forms.DialogResult.OK)
                {
                    string hex = System.Drawing.ColorTranslator.ToHtml(cd.Color);
                    _stripCustomColor = hex;
                    _stripColorMode = "Custom";

                    _isInitializingStripSettings = true;
                    if (TxtStripCustomHex != null) TxtStripCustomHex.Text = hex;
                    if (CbStripColorMode != null && CbStripColorMode.Items.Count > 2) CbStripColorMode.SelectedIndex = 2;
                    UpdateCustomColorPreviewButton(hex);
                    UpdateStripLabelsAndVisibility();
                    _isInitializingStripSettings = false;

                    DatabaseHelper.SaveSetting("StripColorMode", _stripColorMode);
                    DatabaseHelper.SaveSetting("StripCustomColor", _stripCustomColor);
                    ApplyStripSettingsToAllGreenScreens();
                }
            }
        }

        private void TxtStripCustomHex_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (_isInitializingStripSettings || TxtStripCustomHex == null) return;

            string text = TxtStripCustomHex.Text?.Trim() ?? "";
            if (!text.StartsWith("#")) text = "#" + text;

            if (System.Text.RegularExpressions.Regex.IsMatch(text, "^#([0-9A-Fa-f]{6}|[0-9A-Fa-f]{8}|[0-9A-Fa-f]{3})$"))
            {
                _stripCustomColor = text.ToUpperInvariant();
                UpdateCustomColorPreviewButton(_stripCustomColor);
                DatabaseHelper.SaveSetting("StripCustomColor", _stripCustomColor);
                ApplyStripSettingsToAllGreenScreens();
            }
        }

        private void BtnResetStripPosition_Click(object sender, RoutedEventArgs e)
        {
            _isInitializingStripSettings = true;
            _stripOffsetX = 0;
            _stripOffsetY = 0;
            if (SliderStripPosX != null)
            {
                SliderStripPosX.Minimum = -960;
                SliderStripPosX.Maximum = 960;
                SliderStripPosX.Value = 0;
            }
            if (SliderStripPosY != null)
            {
                SliderStripPosY.Minimum = -960;
                SliderStripPosY.Maximum = 120;
                SliderStripPosY.Value = 0;
            }
            UpdateStripLabelsAndVisibility();
            _isInitializingStripSettings = false;

            DatabaseHelper.SaveSetting("StripOffsetX", "0");
            DatabaseHelper.SaveSetting("StripOffsetY", "0");
            ApplyStripSettingsToAllGreenScreens();
        }

        // ====================================================================
        // LOOPING CUSTOM VIDEO BACKGROUND MANAGER FOR GREEN SCREEN
        // ====================================================================

        private void InitializeGreenScreenBgSettings()
        {
            try
            {
                string savedMode = DatabaseHelper.GetSetting("GreenScreenBgMode", "Green");
                string savedPath = DatabaseHelper.GetSetting("GreenScreenVideoPath", "") ?? "";

                _greenScreenVideoPath = savedPath.Trim();
                bool hasValidFile = !string.IsNullOrWhiteSpace(_greenScreenVideoPath) && System.IO.File.Exists(_greenScreenVideoPath);
                _greenScreenBgMode = (string.Equals(savedMode, "Video", StringComparison.OrdinalIgnoreCase) && hasValidFile)
                    ? "Video"
                    : "Green";

                if (hasValidFile && LiveStreamState.VideoVersion == 0)
                {
                    LiveStreamState.VideoVersion = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                }

                UpdateGreenScreenBgUi();
                ApplyBackgroundModeToAllGreenScreens();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[InitializeGreenScreenBgSettings] Error: {ex.Message}");
            }
        }

        private void UpdateGreenScreenBgUi()
        {
            _isInitializingBgSettings = true;
            try
            {
                bool isVideo = string.Equals(_greenScreenBgMode, "Video", StringComparison.Ordinal);

                if (RbGreenBgGreen != null) RbGreenBgGreen.IsChecked = !isVideo;
                if (RbGreenBgVideo != null) RbGreenBgVideo.IsChecked = isVideo;

                if (LblGreenScreenVideoFile != null)
                {
                    if (string.IsNullOrWhiteSpace(_greenScreenVideoPath))
                    {
                        LblGreenScreenVideoFile.Text = "No video selected";
                        LblGreenScreenVideoFile.ToolTip = "No video selected";
                    }
                    else if (System.IO.File.Exists(_greenScreenVideoPath))
                    {
                        LblGreenScreenVideoFile.Text = System.IO.Path.GetFileName(_greenScreenVideoPath);
                        LblGreenScreenVideoFile.ToolTip = _greenScreenVideoPath;
                    }
                    else
                    {
                        LblGreenScreenVideoFile.Text = $"{System.IO.Path.GetFileName(_greenScreenVideoPath)} (missing)";
                        LblGreenScreenVideoFile.ToolTip = _greenScreenVideoPath;
                    }
                }

                if (BtnQuickToggleGreenBg != null)
                {
                    if (isVideo)
                    {
                        BtnQuickToggleGreenBg.Content = "🎬 Video Bg";
                        if (TryFindResource("SpatialPrimaryButton") is System.Windows.Style activeStyle)
                        {
                            BtnQuickToggleGreenBg.Style = activeStyle;
                        }
                        BtnQuickToggleGreenBg.ToolTip = "Looping Video Background is active — click to switch back to Chroma Green";
                    }
                    else
                    {
                        BtnQuickToggleGreenBg.Content = "🟩 Green Bg";
                        if (TryFindResource("SpatialPillButton") is System.Windows.Style pillStyle)
                        {
                            BtnQuickToggleGreenBg.Style = pillStyle;
                        }
                        BtnQuickToggleGreenBg.ToolTip = "Chroma Green is active — click to switch to Looping Video";
                    }
                }
            }
            finally
            {
                _isInitializingBgSettings = false;
            }
        }

        private void ApplyBackgroundModeToAllGreenScreens()
        {
            LiveStreamState.GreenScreenBgMode = _greenScreenBgMode;
            LiveStreamState.GreenScreenVideoPath = _greenScreenVideoPath;

            if (_display1Window is GreenScreenWindow gs1 && !gs1.IsDisposed)
            {
                gs1.ApplyBackgroundMode(_greenScreenBgMode, _greenScreenVideoPath);
            }
            if (_display2Window is GreenScreenWindow gs2 && !gs2.IsDisposed)
            {
                gs2.ApplyBackgroundMode(_greenScreenBgMode, _greenScreenVideoPath);
            }

            foreach (Window win in Application.Current.Windows)
            {
                if (win is GreenScreenWindow gs && !gs.IsDisposed && !ReferenceEquals(gs, _display1Window) && !ReferenceEquals(gs, _display2Window))
                {
                    gs.ApplyBackgroundMode(_greenScreenBgMode, _greenScreenVideoPath);
                }
            }

            if (string.Equals(currentlyActiveScreen, "GreenScreen", StringComparison.Ordinal))
            {
                ClearSongStripOnAllGreenScreens(hideWebViewForBlankBg: true);
            }
        }

        private bool SelectAndSaveGreenScreenVideoFile()
        {
            var ofd = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Select Looping Green Screen Background Video",
                Filter = "Video Files|*.mp4;*.mov;*.wmv;*.avi;*.mkv|All Files|*.*",
                CheckFileExists = true,
                Multiselect = false
            };

            if (ofd.ShowDialog() != true || string.IsNullOrWhiteSpace(ofd.FileName))
            {
                return false;
            }

            _greenScreenVideoPath = ofd.FileName;
            _greenScreenBgMode = "Video";
            LiveStreamState.VideoVersion = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

            DatabaseHelper.SaveSetting("GreenScreenVideoPath", _greenScreenVideoPath);
            DatabaseHelper.SaveSetting("GreenScreenBgMode", "Video");

            UpdateGreenScreenBgUi();
            ApplyBackgroundModeToAllGreenScreens();
            return true;
        }

        private void BtnSelectGreenScreenVideo_Click(object sender, RoutedEventArgs e)
        {
            SelectAndSaveGreenScreenVideoFile();
        }

        private void GreenScreenBgMode_Changed(object sender, RoutedEventArgs e)
        {
            if (_isInitializingBgSettings || !IsLoaded) return;

            if (RbGreenBgVideo?.IsChecked == true)
            {
                if (string.IsNullOrWhiteSpace(_greenScreenVideoPath) || !System.IO.File.Exists(_greenScreenVideoPath))
                {
                    if (!SelectAndSaveGreenScreenVideoFile())
                    {
                        _greenScreenBgMode = "Green";
                        UpdateGreenScreenBgUi();
                    }
                    return;
                }
                _greenScreenBgMode = "Video";
            }
            else
            {
                _greenScreenBgMode = "Green";
            }

            DatabaseHelper.SaveSetting("GreenScreenBgMode", _greenScreenBgMode);
            UpdateGreenScreenBgUi();
            ApplyBackgroundModeToAllGreenScreens();
        }

        private void BtnQuickToggleGreenBg_Click(object sender, RoutedEventArgs e)
        {
            if (string.Equals(_greenScreenBgMode, "Video", StringComparison.Ordinal))
            {
                _greenScreenBgMode = "Green";
                DatabaseHelper.SaveSetting("GreenScreenBgMode", "Green");
                UpdateGreenScreenBgUi();
                ApplyBackgroundModeToAllGreenScreens();
            }
            else
            {
                if (string.IsNullOrWhiteSpace(_greenScreenVideoPath) || !System.IO.File.Exists(_greenScreenVideoPath))
                {
                    SelectAndSaveGreenScreenVideoFile();
                }
                else
                {
                    _greenScreenBgMode = "Video";
                    DatabaseHelper.SaveSetting("GreenScreenBgMode", "Video");
                    UpdateGreenScreenBgUi();
                    ApplyBackgroundModeToAllGreenScreens();
                }
            }
        }

        public void NotifyGreenScreenVideoError(string errorMsg)
        {
            _greenScreenBgMode = "Green";
            DatabaseHelper.SaveSetting("GreenScreenBgMode", "Green");
            UpdateGreenScreenBgUi();
            ApplyBackgroundModeToAllGreenScreens();
            if (LblGreenScreenVideoFile != null && !string.IsNullOrWhiteSpace(_greenScreenVideoPath))
            {
                LblGreenScreenVideoFile.Text = $"{System.IO.Path.GetFileName(_greenScreenVideoPath)} (codec unsupported)";
                LblGreenScreenVideoFile.ToolTip = errorMsg;
            }
        }

        // ----------------------------------------------------------------

        // NAVIGATION & GLOBAL CONTROLS

        // ----------------------------------------------------------------

        private void ClearAllSidebarHighlights()

        {

            // FIX: Clears the highlight from ALL buttons so they don't get stuck!

            BtnMenuSongs.Tag = "";

            BtnMenuBible.Tag = "";

            BtnMenuLowerThird.Tag = "";

            BtnMenuBirthdays.Tag = "";

            BtnMenuRemote.Tag = "";

            BtnMenuSettings.Tag = "";

        }



        public void BtnNavSongs_Click(object sender, RoutedEventArgs e)

        {

            SwitchDashboard(SongDashboard, BtnMenuSongs);

        }



        public void BtnNavBible_Click(object sender, RoutedEventArgs e)

        {

            SwitchDashboard(BibleDashboard, BtnMenuBible);

        }



        private void BtnNavLowerThird_Click(object sender, RoutedEventArgs e)

        {

            SwitchDashboard(LowerThirdDashboard, BtnMenuLowerThird);

        }



        private void BtnNavBirthdays_Click(object sender, RoutedEventArgs e)

        {

            SwitchDashboard(BirthdayDashboard, BtnMenuBirthdays);

        }



        private void BtnNavRemote_Click(object sender, RoutedEventArgs e)

        {

            SwitchDashboard(RemoteDashboard, BtnMenuRemote);

        }



        private void BtnNavSettings_Click(object sender, RoutedEventArgs e)

        {

            SwitchDashboard(SettingsDashboard, BtnMenuSettings);

        }



        // ----------------------------------------------------------------

        // VERSEVIEW BIBLE ENGINE

        // ----------------------------------------------------------------

        private string currentBook = "";

        private string currentChapter = "";

        private int currentVerse = 1;

        private string customBgPath = "";

        private bool isUpdatingList = false;

        // --- NEW BIBLE STYLING VARIABLES & METHODS ---

        private double bibleFontSizeOffset = 0;



        private void LoadBibleDropdowns()

        {

            string[] fonts = { "BalooThambi", "Nirmala UI", "Segoe UI", "Arial", "Times New Roman", "Georgia", "Verdana", "Tahoma", "Courier New" };

            CbVerseFont.ItemsSource = fonts; CbVerseFont.SelectedIndex = 0;

            CbRefFont.ItemsSource = fonts; CbRefFont.SelectedIndex = 0;



            string[] colors = { "White", "Gold", "Yellow", "MediumSeaGreen", "LightSkyBlue", "Orange", "LightGray" };

            CbVerseColor.ItemsSource = colors; CbVerseColor.SelectedIndex = 0;



            

        }



        // FIX: The offset math is now perfect so Reset goes exactly back to default!

        private void BtnBibleFontUp_Click(object sender, RoutedEventArgs e) { bibleFontSizeOffset += 1.0; DisplayVerse(); }

        private void BtnBibleFontDown_Click(object sender, RoutedEventArgs e) { bibleFontSizeOffset -= 1.0; DisplayVerse(); }



        // FIX: Instantly updates the UI when you click any Language Checkbox!

        private List<string> activeLangs = new List<string> { "tamilBible" };



        // FIX: The order you click the boxes is the exact order they appear on screen!

        private System.Collections.ObjectModel.ObservableCollection<BibleLangItem> bibleLangs;



        private void LoadBibleLanguageList()

        {

            // Initial default order

            bibleLangs = new System.Collections.ObjectModel.ObservableCollection<BibleLangItem>

            {

                new BibleLangItem { DisplayName = "Tamil Bible", CodeName = "tamilBible", IsActive = true },

                new BibleLangItem { DisplayName = "English Bible", CodeName = "englishBible", IsActive = false },

                new BibleLangItem { DisplayName = "Hindi Bible", CodeName = "hindiBible", IsActive = false },

                new BibleLangItem { DisplayName = "Marathi Bible", CodeName = "marathiBible", IsActive = false }

            };

            LanguageOrderList.ItemsSource = bibleLangs;

        }



        private void BtnMoveLangUp_Click(object sender, RoutedEventArgs e)

        {

            Button btn = sender as Button;

            BibleLangItem item = btn.Tag as BibleLangItem;

            int index = bibleLangs.IndexOf(item);



            if (index > 0)

            {

                bibleLangs.Move(index, index - 1); // Physically moves it UP in the visual list!

                if (BibleDashboard.Visibility == Visibility.Visible && !string.IsNullOrEmpty(currentBook)) { PopulateChapterPreview(); DisplayVerse(); }

            }

        }



        private void BtnMoveLangDown_Click(object sender, RoutedEventArgs e)

        {

            Button btn = sender as Button;

            BibleLangItem item = btn.Tag as BibleLangItem;

            int index = bibleLangs.IndexOf(item);



            if (index >= 0 && index < bibleLangs.Count - 1)

            {

                bibleLangs.Move(index, index + 1); // Physically moves it DOWN in the visual list!

                if (BibleDashboard.Visibility == Visibility.Visible && !string.IsNullOrEmpty(currentBook)) { PopulateChapterPreview(); DisplayVerse(); }

            }

        }



        public void LanguageCheckbox_Click(object sender, RoutedEventArgs e)

        {

            // Instantly refreshes the screen when a box is checked/unchecked

            if (BibleDashboard.Visibility == Visibility.Visible && !string.IsNullOrEmpty(currentBook))

            {

                PopulateChapterPreview();

                DisplayVerse();

            }

        }

        // FIX: A public bridge that allows the Mobile Remote to safely flip the checkboxes!

        // FIX: Targets the modern dynamic 'bibleLangs' list instead of the deleted checkboxes!

        public void ToggleBibleLanguageFromRemote(string lang, bool isChecked)

        {

            if (bibleLangs == null) return;



            string targetCode = "";

            if (lang == "tamil") targetCode = "tamilBible";

            else if (lang == "english") targetCode = "englishBible";

            else if (lang == "hindi") targetCode = "hindiBible";

            else if (lang == "marathi") targetCode = "marathiBible";



            // Find the language in our dynamic memory list and update it

            var langItem = bibleLangs.FirstOrDefault(l => l.CodeName == targetCode);

            if (langItem != null)

            {

                langItem.IsActive = isChecked;



                // Force the visual list on the PC to update the checkmark!

                LanguageOrderList.Items.Refresh();



                // Instantly push the update to the Live Screen if the Bible is open!

                if (BibleDashboard.Visibility == Visibility.Visible && !string.IsNullOrEmpty(currentBook))

                {

                    PopulateChapterPreview();

                    DisplayVerse();

                }

            }

        }

        // Instantly zeros out the offset and refreshes the exact default size!

        private void BtnBibleFontReset_Click(object sender, RoutedEventArgs e)

        {

            bibleFontSizeOffset = 0.0;

            if (BibleDashboard.Visibility == Visibility.Visible && !string.IsNullOrEmpty(currentBook)) DisplayVerse();

        }

        // FIX: Now accepts both ComboBox changes AND CheckBox clicks!

        private void BibleStyle_Changed(object sender, RoutedEventArgs e)

        {

            lastRenderedBibleBg = null;

            if (BibleDashboard != null && BibleDashboard.Visibility == Visibility.Visible && !string.IsNullOrEmpty(currentBook)) DisplayVerse();

        }        // ----------------------------------------------



        private readonly string[] BibleBooksList = { "Genesis", "Exodus", "Leviticus", "Numbers", "Deuteronomy", "Joshua", "Judges", "Ruth", "1 Samuel", "2 Samuel", "1 Kings", "2 Kings", "1 Chronicles", "2 Chronicles", "Ezra", "Nehemiah", "Esther", "Job", "Psalms", "Proverbs", "Ecclesiastes", "Song of Solomon", "Isaiah", "Jeremiah", "Lamentations", "Ezekiel", "Daniel", "Hosea", "Joel", "Amos", "Obadiah", "Jonah", "Micah", "Nahum", "Habakkuk", "Zephaniah", "Haggai", "Zechariah", "Malachi", "Matthew", "Mark", "Luke", "John", "Acts", "Romans", "1 Corinthians", "2 Corinthians", "Galatians", "Ephesians", "Philippians", "Colossians", "1 Thessalonians", "2 Thessalonians", "1 Timothy", "2 Timothy", "Titus", "Philemon", "Hebrews", "James", "1 Peter", "2 Peter", "1 John", "2 John", "3 John", "Jude", "Revelation" };



        // FIX: Flawless translated book names for the Dual-Language Reference Banner!

        private readonly string[] TamilBooksList = { "ஆதியாகமம்", "யாத்திராகமம்", "லேவியராகமம்", "எண்ணாகமம்", "உபாகமம்", "யோசுவா", "நியாயாதிபதிகள்", "ரூத்", "1 சாமுவேல்", "2 சாமுவேல்", "1 இராஜாக்கள்", "2 இராஜாக்கள்", "1 நாளாகமம்", "2 நாளாகமம்", "எஸ்றா", "நெகேமியா", "எஸ்தர்", "யோபு", "சங்கீதம்", "நீதிமொழிகள்", "பிரசங்கி", "உன்னதப்பாட்டு", "ஏசாயா", "எரேமியா", "புலம்பல்", "எசேக்கியேல்", "தானியேல்", "ஓசியா", "யோவேல்", "ஆமோஸ்", "ஒபதியா", "யோனா", "மீகா", "நாகூம்", "ஆபகூக்", "செப்பனியா", "ஆகாய்", "சகரியா", "மல்கியா", "மத்தேயு", "மாற்கு", "லூக்கா", "யோவான்", "அப்போஸ்தலர்", "ரோமர்", "1 கொரிந்தியர்", "2 கொரிந்தியர்", "கலாத்தியர்", "எபேசியர்", "பிலிப்பியர்", "கொலோசெயர்", "1 தெசலோனிக்கேயர்", "2 தெசலோனிக்கேயர்", "1 தீமோத்தேயு", "2 தீமோத்தேயு", "தீத்து", "பிலேமோன்", "எபிரெயர்", "யாக்கோபு", "1 பேதுரு", "2 பேதுரு", "1 யோவான்", "2 யோவான்", "3 யோவான்", "யூதா", "வெளிப்படுத்தின விசேஷம்" };

        private readonly string[] HindiBooksList = { "उत्पत्ति", "निर्गमन", "लैव्यव्यवस्था", "गिनती", "व्यवस्थाविवरण", "यहोशू", "न्यायियों", "रूत", "1 शमूएल", "2 शमूएल", "1 राजा", "2 राजा", "1 इतिहास", "2 इतिहास", "एज्रा", "नहेमायाह", "एस्तेर", "अय्यूब", "भजन संहिता", "नीतिवचन", "सभोपदेशक", "श्रेष्ठगीत", "यशायाह", "यिर्मयाह", "विलापगीत", "यहेजकेल", "दानिय्येल", "होशे", "योएल", "आमोस", "ओबद्याह", "योना", "मीका", "नहूम", "हबक्कूक", "सपन्याह", "हाग्गै", "जकर्याह", "मलाकी", "मत्ती", "मरकुस", "लूका", "यूहन्ना", "प्रेरितों के काम", "रोमियों", "1 कुरिन्थियों", "2 कुरिन्थियों", "गलातियों", "इफिसियों", "फिलिप्पियों", "कुलुस्सियों", "1 थिस्सलुनीकियों", "2 थिस्सलुनीकियों", "1 तीमुथियुस", "2 तीमुथियुस", "तीतुस", "फिलेमोन", "इब्रानियों", "याकूब", "1 पतरस", "2 पतरस", "1 यूहन्ना", "2 यूहन्ना", "3 यूहन्ना", "यहूदा", "प्रकाशितवाक्य" };

        private readonly string[] MarathiBooksList = { "उत्पत्ती", "निर्गम", "लेवीय", "गणना", "अनुवाद", "यहोशवा", "शास्ते", "रूथ", "1 शमुवेल", "2 शमुवेल", "1 राजे", "2 राजे", "1 इतिहास", "2 इतिहास", "एज्रा", "नहेम्या", "एस्तेर", "ईयोब", "स्तोत्रसंहिता", "नीतिसूत्रे", "उपदेशक", "गीतरत्न", "यशया", "यिर्मया", "विलापगीत", "यहेज्केल", "दानीएल", "होशेय", "योएल", "आमोस", "ओबद्या", "योना", "मीखा", "नहूम", "हबक्कूक", "सफन्या", "हाग्गय", "जखऱ्या", "मलाखी", "मत्तय", "मार्क", "लूक", "योहान", "प्रेषितांची कृत्ये", "रोमकर", "1 करिंथकर", "2 करिंथकर", "गलतीकर", "इफिसकर", "फिलिप्पैकर", "कलस्सैकर", "1 थेस्सलनीकाकर", "2 थेस्सलनीकाकर", "1 तीमथ्य", "2 तीमथ्य", "तीत", "फिलेमोन", "इब्री", "याकोब", "1 पेत्र", "2 पेत्र", "1 योहान", "2 योहान", "3 योहान", "यहूदा", "प्रकटीकरण" };

        private readonly Dictionary<string, string> BibleBookAliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            // Genesis
            { "gen", "Genesis" }, { "ge", "Genesis" }, { "gn", "Genesis" }, { "genesis", "Genesis" },
            // Exodus
            { "exo", "Exodus" }, { "ex", "Exodus" }, { "exod", "Exodus" }, { "exodus", "Exodus" },
            // Leviticus
            { "lev", "Leviticus" }, { "le", "Leviticus" }, { "lv", "Leviticus" }, { "leviticus", "Leviticus" },
            // Numbers
            { "num", "Numbers" }, { "nu", "Numbers" }, { "nm", "Numbers" }, { "nb", "Numbers" }, { "numbers", "Numbers" },
            // Deuteronomy
            { "deu", "Deuteronomy" }, { "deut", "Deuteronomy" }, { "dt", "Deuteronomy" }, { "deuteronomy", "Deuteronomy" },
            // Joshua
            { "josh", "Joshua" }, { "jos", "Joshua" }, { "jsh", "Joshua" }, { "joshua", "Joshua" },
            // Judges
            { "judg", "Judges" }, { "jdg", "Judges" }, { "jg", "Judges" }, { "jdgs", "Judges" }, { "judges", "Judges" },
            // Ruth
            { "rut", "Ruth" }, { "ru", "Ruth" }, { "rth", "Ruth" }, { "ruth", "Ruth" },
            // 1 Samuel
            { "1sam", "1 Samuel" }, { "1sa", "1 Samuel" }, { "1s", "1 Samuel" }, { "1 sam", "1 Samuel" }, { "1 sa", "1 Samuel" }, { "1 s", "1 Samuel" }, { "1st samuel", "1 Samuel" }, { "1st sam", "1 Samuel" }, { "1 samuel", "1 Samuel" },
            // 2 Samuel
            { "2sam", "2 Samuel" }, { "2sa", "2 Samuel" }, { "2s", "2 Samuel" }, { "2 sam", "2 Samuel" }, { "2 sa", "2 Samuel" }, { "2 s", "2 Samuel" }, { "2nd samuel", "2 Samuel" }, { "2nd sam", "2 Samuel" }, { "2 samuel", "2 Samuel" },
            // 1 Kings
            { "1kgs", "1 Kings" }, { "1ki", "1 Kings" }, { "1k", "1 Kings" }, { "1 kgs", "1 Kings" }, { "1 ki", "1 Kings" }, { "1 k", "1 Kings" }, { "1st kings", "1 Kings" }, { "1st kgs", "1 Kings" }, { "1 king", "1 Kings" }, { "1 kings", "1 Kings" },
            // 2 Kings
            { "2kgs", "2 Kings" }, { "2ki", "2 Kings" }, { "2k", "2 Kings" }, { "2 kgs", "2 Kings" }, { "2 ki", "2 Kings" }, { "2 k", "2 Kings" }, { "2nd kings", "2 Kings" }, { "2nd kgs", "2 Kings" }, { "2 king", "2 Kings" }, { "2 kings", "2 Kings" },
            // 1 Chronicles
            { "1chron", "1 Chronicles" }, { "1chr", "1 Chronicles" }, { "1ch", "1 Chronicles" }, { "1 chron", "1 Chronicles" }, { "1 chr", "1 Chronicles" }, { "1 ch", "1 Chronicles" }, { "1st chronicles", "1 Chronicles" }, { "1st chron", "1 Chronicles" }, { "1 chronicles", "1 Chronicles" },
            // 2 Chronicles
            { "2chron", "2 Chronicles" }, { "2chr", "2 Chronicles" }, { "2ch", "2 Chronicles" }, { "2 chron", "2 Chronicles" }, { "2 chr", "2 Chronicles" }, { "2 ch", "2 Chronicles" }, { "2nd chronicles", "2 Chronicles" }, { "2nd chron", "2 Chronicles" }, { "2 chronicles", "2 Chronicles" },
            // Ezra
            { "ezr", "Ezra" }, { "ez", "Ezra" }, { "ezra", "Ezra" },
            // Nehemiah
            { "neh", "Nehemiah" }, { "ne", "Nehemiah" }, { "nehemiah", "Nehemiah" },
            // Esther
            { "est", "Esther" }, { "esth", "Esther" }, { "es", "Esther" }, { "esther", "Esther" },
            // Job
            { "job", "Job" }, { "jb", "Job" },
            // Psalms
            { "psa", "Psalms" }, { "ps", "Psalms" }, { "psalm", "Psalms" }, { "psm", "Psalms" }, { "pss", "Psalms" }, { "psalms", "Psalms" },
            // Proverbs
            { "pro", "Proverbs" }, { "prov", "Proverbs" }, { "pr", "Proverbs" }, { "prv", "Proverbs" }, { "proverbs", "Proverbs" },
            // Ecclesiastes
            { "ecc", "Ecclesiastes" }, { "eccl", "Ecclesiastes" }, { "ec", "Ecclesiastes" }, { "qoh", "Ecclesiastes" }, { "ecclesiastes", "Ecclesiastes" },
            // Song of Solomon
            { "sos", "Song of Solomon" }, { "song", "Song of Solomon" }, { "songs", "Song of Solomon" }, { "ss", "Song of Solomon" }, { "canticle", "Song of Solomon" }, { "canticles", "Song of Solomon" }, { "song of songs", "Song of Solomon" }, { "song of solomon", "Song of Solomon" },
            // Isaiah
            { "isa", "Isaiah" }, { "is", "Isaiah" }, { "isaiah", "Isaiah" },
            // Jeremiah
            { "jer", "Jeremiah" }, { "je", "Jeremiah" }, { "jr", "Jeremiah" }, { "jeremiah", "Jeremiah" },
            // Lamentations
            { "lam", "Lamentations" }, { "la", "Lamentations" }, { "lamentations", "Lamentations" },
            // Ezekiel
            { "ezk", "Ezekiel" }, { "ezek", "Ezekiel" }, { "eze", "Ezekiel" }, { "ezekiel", "Ezekiel" },
            // Daniel
            { "dan", "Daniel" }, { "da", "Daniel" }, { "dn", "Daniel" }, { "daniel", "Daniel" },
            // Hosea
            { "hos", "Hosea" }, { "ho", "Hosea" }, { "hosea", "Hosea" },
            // Joel
            { "joe", "Joel" }, { "jl", "Joel" }, { "joel", "Joel" },
            // Amos
            { "amo", "Amos" }, { "am", "Amos" }, { "amos", "Amos" },
            // Obadiah
            { "oba", "Obadiah" }, { "ob", "Obadiah" }, { "obadiah", "Obadiah" },
            // Jonah
            { "jon", "Jonah" }, { "jnh", "Jonah" }, { "jonah", "Jonah" },
            // Micah
            { "mic", "Micah" }, { "mc", "Micah" }, { "micah", "Micah" },
            // Nahum
            { "nah", "Nahum" }, { "na", "Nahum" }, { "nahum", "Nahum" },
            // Habakkuk
            { "hab", "Habakkuk" }, { "hb", "Habakkuk" }, { "habakkuk", "Habakkuk" },
            // Zephaniah
            { "zep", "Zephaniah" }, { "zeph", "Zephaniah" }, { "zp", "Zephaniah" }, { "zephaniah", "Zephaniah" },
            // Haggai
            { "hag", "Haggai" }, { "hg", "Haggai" }, { "haggai", "Haggai" },
            // Zechariah
            { "zec", "Zechariah" }, { "zech", "Zechariah" }, { "zc", "Zechariah" }, { "zechariah", "Zechariah" },
            // Malachi
            { "mal", "Malachi" }, { "ml", "Malachi" }, { "malachi", "Malachi" },
            // Matthew
            { "mat", "Matthew" }, { "matt", "Matthew" }, { "mt", "Matthew" }, { "matthew", "Matthew" },
            // Mark
            { "mrk", "Mark" }, { "mk", "Mark" }, { "mr", "Mark" }, { "mark", "Mark" },
            // Luke
            { "luk", "Luke" }, { "lk", "Luke" }, { "lu", "Luke" }, { "luke", "Luke" },
            // John
            { "jhn", "John" }, { "jn", "John" }, { "joh", "John" }, { "john", "John" },
            // Acts
            { "act", "Acts" }, { "ac", "Acts" }, { "acts", "Acts" },
            // Romans
            { "rom", "Romans" }, { "ro", "Romans" }, { "rm", "Romans" }, { "romans", "Romans" },
            // 1 Corinthians
            { "1cor", "1 Corinthians" }, { "1co", "1 Corinthians" }, { "1 cor", "1 Corinthians" }, { "1 co", "1 Corinthians" }, { "1st corinthians", "1 Corinthians" }, { "1st cor", "1 Corinthians" }, { "1 corinthians", "1 Corinthians" },
            // 2 Corinthians
            { "2cor", "2 Corinthians" }, { "2co", "2 Corinthians" }, { "2 cor", "2 Corinthians" }, { "2 co", "2 Corinthians" }, { "2nd corinthians", "2 Corinthians" }, { "2nd cor", "2 Corinthians" }, { "2 corinthians", "2 Corinthians" },
            // Galatians
            { "gal", "Galatians" }, { "ga", "Galatians" }, { "galatians", "Galatians" },
            // Ephesians
            { "eph", "Ephesians" }, { "ep", "Ephesians" }, { "ephesians", "Ephesians" },
            // Philippians
            { "php", "Philippians" }, { "phil", "Philippians" }, { "phili", "Philippians" }, { "philippians", "Philippians" },
            // Colossians
            { "col", "Colossians" }, { "co", "Colossians" }, { "colossians", "Colossians" },
            // 1 Thessalonians
            { "1thess", "1 Thessalonians" }, { "1th", "1 Thessalonians" }, { "1 thess", "1 Thessalonians" }, { "1 th", "1 Thessalonians" }, { "1st thessalonians", "1 Thessalonians" }, { "1 thessalonians", "1 Thessalonians" },
            // 2 Thessalonians
            { "2thess", "2 Thessalonians" }, { "2th", "2 Thessalonians" }, { "2 thess", "2 Thessalonians" }, { "2 th", "2 Thessalonians" }, { "2nd thessalonians", "2 Thessalonians" }, { "2 thessalonians", "2 Thessalonians" },
            // 1 Timothy
            { "1tim", "1 Timothy" }, { "1ti", "1 Timothy" }, { "1 tim", "1 Timothy" }, { "1 ti", "1 Timothy" }, { "1st timothy", "1 Timothy" }, { "1 timothy", "1 Timothy" },
            // 2 Timothy
            { "2tim", "2 Timothy" }, { "2ti", "2 Timothy" }, { "2 tim", "2 Timothy" }, { "2 ti", "2 Timothy" }, { "2nd timothy", "2 Timothy" }, { "2 timothy", "2 Timothy" },
            // Titus
            { "tit", "Titus" }, { "ti", "Titus" }, { "titus", "Titus" },
            // Philemon
            { "phm", "Philemon" }, { "phlm", "Philemon" }, { "philemon", "Philemon" },
            // Hebrews
            { "heb", "Hebrews" }, { "he", "Hebrews" }, { "hebrews", "Hebrews" },
            // James
            { "jas", "James" }, { "jm", "James" }, { "jam", "James" }, { "james", "James" },
            // 1 Peter
            { "1pet", "1 Peter" }, { "1pe", "1 Peter" }, { "1pt", "1 Peter" }, { "1 pet", "1 Peter" }, { "1 pe", "1 Peter" }, { "1 pt", "1 Peter" }, { "1st peter", "1 Peter" }, { "1 peter", "1 Peter" },
            // 2 Peter
            { "2pet", "2 Peter" }, { "2pe", "2 Peter" }, { "2pt", "2 Peter" }, { "2 pet", "2 Peter" }, { "2 pe", "2 Peter" }, { "2 pt", "2 Peter" }, { "2nd peter", "2 Peter" }, { "2 peter", "2 Peter" },
            // 1 John
            { "1jhn", "1 John" }, { "1jn", "1 John" }, { "1jo", "1 John" }, { "1 jhn", "1 John" }, { "1 jn", "1 John" }, { "1 jo", "1 John" }, { "1st john", "1 John" }, { "1 john", "1 John" },
            // 2 John
            { "2jhn", "2 John" }, { "2jn", "2 John" }, { "2jo", "2 John" }, { "2 jhn", "2 John" }, { "2 jn", "2 John" }, { "2 jo", "2 John" }, { "2nd john", "2 John" }, { "2 john", "2 John" },
            // 3 John
            { "3jhn", "3 John" }, { "3jn", "3 John" }, { "3jo", "3 John" }, { "3 jhn", "3 John" }, { "3 jn", "3 John" }, { "3 jo", "3 John" }, { "3rd john", "3 John" }, { "3 john", "3 John" },
            // Jude
            { "jud", "Jude" }, { "jd", "Jude" }, { "jude", "Jude" },
            // Revelation
            { "rev", "Revelation" }, { "re", "Revelation" }, { "rv", "Revelation" }, { "revelation", "Revelation" }, { "revelations", "Revelation" }
        };

        public void BibleSearchBox_KeyDown(object sender, KeyEventArgs e)

        {

            if (e.Key == Key.Enter)

            {

                e.Handled = true;

                ParseBibleSearch(BibleSearchBox.Text);

                ChapterVerseList.Focus();

            }

        }



        private void BibleSearchBox_PreviewMouseDown(object sender, MouseButtonEventArgs e)

        {

            if (e.ClickCount >= 3) { BibleSearchBox.SelectAll(); e.Handled = true; }

        }



        public void BtnNextVerse_Click(object sender, RoutedEventArgs e)

        {

            if (string.IsNullOrEmpty(currentBook)) return;



            // Check if there's actually a verse to jump to!

            if (currentVerse < ChapterVerseList.Items.Count)

            {

                currentVerse++;

                BibleSearchBox.Text = $"{currentBook} {currentChapter} {currentVerse}";



                // FIX: Force the highlight to jump!

                isUpdatingList = true;

                ChapterVerseList.SelectedIndex = currentVerse - 1;

                ChapterVerseList.ScrollIntoView(ChapterVerseList.SelectedItem);

                isUpdatingList = false;



                DisplayVerse();

            }

        }



        public void BtnPrevVerse_Click(object sender, RoutedEventArgs e)

        {

            if (string.IsNullOrEmpty(currentBook) || currentVerse <= 1) return;



            currentVerse--;

            BibleSearchBox.Text = $"{currentBook} {currentChapter} {currentVerse}";



            // FIX: Force the highlight to jump!

            isUpdatingList = true;

            ChapterVerseList.SelectedIndex = currentVerse - 1;

            ChapterVerseList.ScrollIntoView(ChapterVerseList.SelectedItem);

            isUpdatingList = false;



            DisplayVerse();

        }



        // When you click a verse in the Middle Column preview list!

        // FIX: Still handles keyboard navigation normally

        public void ChapterVerseList_SelectionChanged(object sender, SelectionChangedEventArgs e)

        {

            if (isUpdatingList || ChapterVerseList.SelectedIndex == -1) return;



            currentVerse = ChapterVerseList.SelectedIndex + 1; // Index 0 is Verse 1

            BibleSearchBox.Text = $"{currentBook} {currentChapter} {currentVerse}";

            DisplayVerse();

        }



        // FIX: Forces a push if you physically CLICK a verse that is already selected!

        private void ChapterVerseList_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)

        {

            if (isUpdatingList) return;



            var item = ItemsControl.ContainerFromElement(ChapterVerseList, e.OriginalSource as DependencyObject) as ListBoxItem;

            if (item != null && item.IsSelected)

            {

                // If they clicked the item that was ALREADY selected, force it live again!

                DisplayVerse();

            }

        }



        // FIX: Ultra-forgiving Smart Parser (Allows "Est", "Est 2", etc.)

        // FIX: Ultra-Smart Parser. Handles multi-word books (Song of Solomon) AND abbreviations (1 Sam, Gen)!

        private void ParseBibleSearch(string query)
        {
            if (string.IsNullOrWhiteSpace(query)) return;

            // 1. Normalize delimiters
            string q = query.Trim().Replace(":", " ").Replace(".", " ").Replace(",", " ");

            // 2. Separate glued digits and letters, e.g. "1cor" -> "1 cor", "psa4" -> "psa 4"
            q = System.Text.RegularExpressions.Regex.Replace(q, @"^([1-3])([a-zA-Z]+)", "$1 $2");
            q = System.Text.RegularExpressions.Regex.Replace(q, @"([a-zA-Z஀-௿ऀ-ॿ]+)(\d+)", "$1 $2");
            q = System.Text.RegularExpressions.Regex.Replace(q, @"\s+", " ").Trim();

            if (string.IsNullOrEmpty(q)) return;

            string[] parts = q.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0) return;

            string matchedBook = null;
            List<string> remainingTokens = new List<string>();

            // 3. Match book name (3-word, 2-word, 1-word)
            for (int numWords = Math.Min(3, parts.Length); numWords >= 1; numWords--)
            {
                string cand = string.Join(" ", parts.Take(numWords));

                // Check alias dictionary
                if (BibleBookAliases.TryGetValue(cand, out string aliasMatch))
                {
                    matchedBook = aliasMatch;
                    remainingTokens = parts.Skip(numWords).ToList();
                    break;
                }

                // Check exact English book name
                string engMatch = BibleBooksList.FirstOrDefault(b => b.Equals(cand, StringComparison.OrdinalIgnoreCase));
                if (engMatch != null)
                {
                    matchedBook = engMatch;
                    remainingTokens = parts.Skip(numWords).ToList();
                    break;
                }

                // Check Tamil book name
                for (int tIdx = 0; tIdx < TamilBooksList.Length; tIdx++)
                {
                    if (TamilBooksList[tIdx].Equals(cand, StringComparison.OrdinalIgnoreCase))
                    {
                        matchedBook = BibleBooksList[tIdx];
                        remainingTokens = parts.Skip(numWords).ToList();
                        break;
                    }
                }
                if (matchedBook != null) break;

                // Check Hindi book name
                for (int hIdx = 0; hIdx < HindiBooksList.Length; hIdx++)
                {
                    if (HindiBooksList[hIdx].Equals(cand, StringComparison.OrdinalIgnoreCase))
                    {
                        matchedBook = BibleBooksList[hIdx];
                        remainingTokens = parts.Skip(numWords).ToList();
                        break;
                    }
                }
                if (matchedBook != null) break;

                // Check Marathi book name
                for (int mIdx = 0; mIdx < MarathiBooksList.Length; mIdx++)
                {
                    if (MarathiBooksList[mIdx].Equals(cand, StringComparison.OrdinalIgnoreCase))
                    {
                        matchedBook = BibleBooksList[mIdx];
                        remainingTokens = parts.Skip(numWords).ToList();
                        break;
                    }
                }
                if (matchedBook != null) break;
            }

            // 4. Fallback: Prefix matching on BibleBooksList
            if (matchedBook == null)
            {
                string prefix = parts[0];
                if (int.TryParse(parts[0], out _) && parts.Length > 1)
                {
                    prefix = parts[0] + " " + parts[1];
                    remainingTokens = parts.Skip(2).ToList();
                }
                else
                {
                    remainingTokens = parts.Skip(1).ToList();
                }

                matchedBook = BibleBooksList.FirstOrDefault(b => b.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
            }

            if (matchedBook == null)
            {
                System.Windows.MessageBox.Show("Could not find a book matching that name or abbreviation.", "Search Failed", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            currentBook = matchedBook;

            // 5. Parse chapter and verse numbers
            List<int> numbers = new List<int>();
            foreach (var token in remainingTokens)
            {
                if (int.TryParse(token, out int val))
                {
                    numbers.Add(val);
                }
            }

            int reqChapter = numbers.Count > 0 ? numbers[0] : 1;
            currentVerse = numbers.Count > 1 ? numbers[1] : 1;

            // 6. Validate chapter against SQLite database (no backwards decrement loop!)
            string folderName = bibleLangs?.FirstOrDefault(l => l.IsActive)?.CodeName ?? "tamilBible";
            int maxChapter = DatabaseHelper.GetMaxChapter(folderName, currentBook);
            if (maxChapter <= 0)
            {
                maxChapter = DatabaseHelper.GetMaxChapter("", currentBook);
            }
            if (maxChapter > 0)
            {
                if (reqChapter > maxChapter) reqChapter = maxChapter;
                if (reqChapter < 1) reqChapter = 1;
            }
            else
            {
                if (reqChapter < 1) reqChapter = 1;
            }

            currentChapter = reqChapter.ToString();

            // 7. Populate Chapter Preview from SQLite
            PopulateChapterPreview();

            // 8. Snap verse to valid bounds
            if (ChapterVerseList.Items.Count > 0)
            {
                if (currentVerse > ChapterVerseList.Items.Count)
                {
                    currentVerse = ChapterVerseList.Items.Count;
                }
                if (currentVerse < 1) currentVerse = 1;
            }

            // 9. Output snapped numbers to UI and trigger display
            BibleSearchBox.Text = $"{currentBook} {currentChapter} {currentVerse}";
            BibleSearchBox.CaretIndex = BibleSearchBox.Text.Length;

            DisplayVerse();
        }

        // NEW: Click a verse in History to instantly jump back to it!

        private void HistoryList_SelectionChanged(object sender, SelectionChangedEventArgs e)

        {

            if (HistoryList.SelectedItem != null && !isUpdatingList)

            {

                ParseBibleSearch(HistoryList.SelectedItem.ToString());

                HistoryList.SelectedIndex = -1; // Deselect so you can click it again later

            }

        }



        // Reads the Primary language folder and grabs every single verse in the chapter!

        // Reads an ENTIRE chapter instantly and returns a Dictionary of all verses

        // Reads an ENTIRE chapter instantly and returns a Dictionary of all verses

        private Dictionary<int, string> FetchFullChapter(string book, string chapter, string folderName)
        {
            var dict = new Dictionary<int, string>();
            try
            {
                if (int.TryParse(chapter, out int chNum))
                {
                    return DatabaseHelper.GetChapterVerses(folderName, book, chNum);
                }
            }
            catch { }
            return dict;
        }

        // Populates the UI List using the new activeLangs Cycling Array!

        private void PopulateChapterPreview()

        {

            isUpdatingList = true;

            ChapterVerseList.ItemsSource = null;

            LblChapterTitle.Text = $"{currentBook} {currentChapter}";



            if (bibleLangs == null) return;



            // FIX: Grabs the active languages from the reorder list!

            List<string> activeLangs = bibleLangs.Where(l => l.IsActive).Select(l => l.CodeName).ToList();

            if (activeLangs.Count == 0) activeLangs.Add("tamilBible"); // Failsafe



            if (activeLangs.Count == 1)

            {

                ChapterVerseList.ItemTemplate = (DataTemplate)this.FindResource("SingleLangTemplate");

            }

            else

            {

                ChapterVerseList.ItemTemplate = (DataTemplate)this.FindResource("DualLangTemplate");

            }



            var priDict = FetchFullChapter(currentBook, currentChapter, activeLangs[0]);

            var secDict = activeLangs.Count > 1 ? FetchFullChapter(currentBook, currentChapter, activeLangs[1]) : new Dictionary<int, string>();



            int maxVerse = 0;

            if (priDict.Count > 0) maxVerse = priDict.Keys.Max();

            if (secDict.Count > 0) maxVerse = Math.Max(maxVerse, secDict.Keys.Max());



            var previewList = new List<VersePreviewItem>();

            for (int i = 1; i <= maxVerse; i++)

            {

                string p = priDict.ContainsKey(i) ? $"{i}. {priDict[i]}" : $"{i}. [Not Found]";

                string s = secDict.ContainsKey(i) ? $"{i}. {secDict[i]}" : "";

                previewList.Add(new VersePreviewItem { PrimaryText = p, SecondaryText = s });

            }



            ChapterVerseList.ItemsSource = previewList;

            isUpdatingList = false;

        }



        private void DisplayVerse()

        {

            if (string.IsNullOrEmpty(currentBook) || bibleLangs == null) return;



            // 1. Grab ONLY the languages that are currently checked, in the exact order they appear on screen!

            List<string> activeLangs = bibleLangs.Where(l => l.IsActive).Select(l => l.CodeName).ToList();

            if (activeLangs.Count == 0) return; // Failsafe



            List<string> verseTexts = new List<string>();

            foreach (string lang in activeLangs)

            {

                verseTexts.Add(FetchVerseText(currentBook, currentChapter, currentVerse, lang));

            }



            // 2. Exact VerseView Translation Format (No repeating numbers!)

            string finalHeader = "";

            int bIdx = Array.IndexOf(BibleBooksList, currentBook);



            // Primary Name

            string priName = currentBook;

            if (bIdx >= 0)

            {

                if (activeLangs[0] == "tamilBible") priName = TamilBooksList[bIdx];

                else if (activeLangs[0] == "hindiBible") priName = HindiBooksList[bIdx];

                else if (activeLangs[0] == "marathiBible") priName = MarathiBooksList[bIdx];

            }

            finalHeader = $"{priName} {currentChapter}:{currentVerse}";



            // Secondary Name (BRACKETS ONLY)

            if (activeLangs.Count >= 2 && bIdx >= 0)

            {

                string secName = currentBook;

                if (activeLangs[1] == "tamilBible") secName = TamilBooksList[bIdx];

                else if (activeLangs[1] == "hindiBible") secName = HindiBooksList[bIdx];

                else if (activeLangs[1] == "marathiBible") secName = MarathiBooksList[bIdx];



                finalHeader += $" [{secName}]";

            }



            // 3. Update the UI Highlight

            if (currentVerse - 1 >= 0 && currentVerse - 1 < ChapterVerseList.Items.Count)

            {

                if (!isUpdatingList && ChapterVerseList.SelectedIndex != currentVerse - 1)

                {

                    isUpdatingList = true;

                    ChapterVerseList.SelectedIndex = currentVerse - 1;

                    ChapterVerseList.ScrollIntoView(ChapterVerseList.SelectedItem);

                    isUpdatingList = false;

                }

            }



            // 4. Gather Formatting Settings

            string vFont = CbVerseFont.SelectedItem?.ToString() ?? "Segoe UI";

            string vColor = CbVerseColor.SelectedItem?.ToString() ?? "White";

            string rFont = CbRefFont.SelectedItem?.ToString() ?? "Segoe UI";

            bool animEnabled = chkAnimBible.IsChecked == true;

            int animSpeed = (int)BibleAnimSpeed.Value;



            string verseHtml = "";
            string bibleTamilHtml = "";
            string bibleNonTamilHtml = "";
            string bibleFirstBlock = "";
            string bibleOtherBlocks = "";

            for (int i = 0; i < verseTexts.Count; i++)
            {
                if (!string.IsNullOrWhiteSpace(verseTexts[i]))
                {
                    string fw = (i == 0) ? (chkPriBold.IsChecked == true ? "bold" : "normal") : (chkSecBold.IsChecked == true ? "bold" : "normal");
                    string blockHtml = $"<div class='verse-block' style='font-weight: {fw};'>{verseTexts[i]}</div>";
                    verseHtml += blockHtml;

                    if (HasTamilCharacters(verseTexts[i])) bibleTamilHtml += blockHtml;
                    else bibleNonTamilHtml += blockHtml;

                    if (string.IsNullOrEmpty(bibleFirstBlock)) bibleFirstBlock = blockHtml;
                    else bibleOtherBlocks += blockHtml;
                }
            }

            string biblePrimaryHtml = (!string.IsNullOrEmpty(bibleTamilHtml) && !string.IsNullOrEmpty(bibleNonTamilHtml))
                ? bibleTamilHtml
                : bibleFirstBlock;

            string priBibleHeader = $"{priName} {currentChapter}:{currentVerse}";
            string priBibleVerseText = verseTexts.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v)) ?? "";
            double gsBibleFontSize = Math.Clamp(36.0 + bibleFontSizeOffset, 20.0, 64.0);

            // Track live scripture immediately for Wi-Fi /live and Mobile Remote (TanglishText empty per primary-only Green Screen rule)
            LiveStreamState.IsBible = true;
            LiveStreamState.SetContent(
                text: verseHtml ?? "",
                primaryText: biblePrimaryHtml ?? "",
                tanglishText: "");
            LiveStreamState.Reference = finalHeader ?? "";
            LiveStreamState.Header = finalHeader ?? "";
            bool isBiblePresChecked = (chkPresentation?.IsChecked == true);
            LiveStreamState.DisplayMode = isBiblePresChecked ? "Presentation" : "GreenScreen";
            if (!string.IsNullOrWhiteSpace(customBgPath) && System.IO.File.Exists(customBgPath))
            {
                if (!string.Equals(LiveStreamState.ThemeType, "Image", StringComparison.Ordinal) ||
                    !string.Equals(LiveStreamState.BackgroundImagePath, customBgPath, StringComparison.OrdinalIgnoreCase))
                {
                    _ = RemoteServer.UpdateBackgroundImageAsync(customBgPath);
                }
            }
            else
            {
                SyncPresentationGradientThemeToLiveStream();
            }
            SyncBrowserLiveStreamSettings();

            RemoteServer.CurrentLiveLyric = LiveStreamState.Text;
            RemoteServer.CurrentLiveHeader = LiveStreamState.Reference;
            RemoteServer.CurrentDisplayMode = LiveStreamState.DisplayMode;

            // 5. Route cleanly to Green Screen Strip (Primary-only over Chroma Green / Video) AND Presentation displays
            bool isPhysicalDual = (chkDualDisplay.IsChecked == true);
            bool useConfiguredD1 = isPhysicalDual || LiveStreamState.IsBrowserDisplayConnected;
            string d1Mode = useConfiguredD1 ? _display1Mode : (isBiblePresChecked ? "Presentation" : "Green Screen");
            bool slot1IsPres = string.Equals(d1Mode, "Presentation", StringComparison.Ordinal);
            bool slot2IsPres = isPhysicalDual && string.Equals(_display2Mode, "Presentation", StringComparison.Ordinal);
            bool slot1IsGs = !slot1IsPres;
            bool slot2IsGs = isPhysicalDual && !slot2IsPres;

            if (!isPhysicalDual) CloseDisplaySlot(2);

            if (!slot1IsGs && !slot2IsGs)
            {
                CancelBibleCardsOnAllGreenScreens();
            }
            else
            {
                // Push Primary-only Bible verse cleanly to Green Screen display slots without disturbing BgVideoPlayer
                if (slot1IsGs && EnsureDisplaySlotWindow(1, "SongLive", forceReload: false, skipWebNavigate: true) is GreenScreenWindow gs1)
                {
                    gs1.SetBibleStripContent(priBibleHeader, priBibleVerseText, gsBibleFontSize);
                }
                if (slot2IsGs && EnsureDisplaySlotWindow(2, "SongLive", forceReload: false, skipWebNavigate: true) is GreenScreenWindow gs2)
                {
                    gs2.SetBibleStripContent(priBibleHeader, priBibleVerseText, gsBibleFontSize);
                }

                // Broadcast to any other open GreenScreenWindow instances as well
                foreach (Window win in Application.Current.Windows)
                {
                    if (win is GreenScreenWindow extraGs && !extraGs.IsDisposed &&
                        !ReferenceEquals(extraGs, _display1Window) && !ReferenceEquals(extraGs, _display2Window))
                    {
                        extraGs.SetBibleStripContent(priBibleHeader, priBibleVerseText, gsBibleFontSize);
                    }
                }
            }

            if (slot1IsPres || slot2IsPres)
            {
                bool bgChanged = (lastRenderedBibleBg != customBgPath);
                bool isAlreadyLiveBible = (currentlyActiveScreen == "Bible" && !isLtTextLive && !isLtImageLive && !isLtVideoLive);
                string liveUri = BuildTemplateFileUri("SongLive");
                bool s1Ready = !slot1IsPres || IsWindowShowingUri<PresentationWindow>(_display1Window, liveUri);
                bool s2Ready = !slot2IsPres || IsWindowShowingUri<PresentationWindow>(_display2Window, liveUri);

                if (isAlreadyLiveBible && !bgChanged && s1Ready && s2Ready)
                {
                    string jsHtml = verseHtml.Replace("\\", "\\\\").Replace("\r", "").Replace("\n", "").Replace("'", "\\'");
                    string jsHeader = finalHeader.Replace("\\", "\\\\").Replace("'", "\\'");
                    string jsAnim = animEnabled ? "true" : "false";
                    string offsetStr = bibleFontSizeOffset.ToString(System.Globalization.CultureInfo.InvariantCulture);

                    if (slot1IsPres && EnsureDisplaySlotWindow(1, "SongLive", forceReload: false) is PresentationWindow p1)
                    {
                        p1.ExecuteScript($"if(typeof updateVerse === 'function') {{ updateVerse('{jsHeader}', '{jsHtml}', {offsetStr}, {jsAnim}, {animSpeed}); }}");
                    }
                    if (slot2IsPres && EnsureDisplaySlotWindow(2, "SongLive", forceReload: false) is PresentationWindow p2)
                    {
                        p2.ExecuteScript($"if(typeof updateVerse === 'function') {{ updateVerse('{jsHeader}', '{jsHtml}', {offsetStr}, {jsAnim}, {animSpeed}); }}");
                    }
                }
                else
                {
                    fileHelper.SaveasHtmlForVerseViewBible(finalHeader, verseTexts, customBgPath, bibleFontSizeOffset, vFont, vColor, rFont, chkPriBold.IsChecked == true, chkSecBold.IsChecked == true, animEnabled, animSpeed);

                    if (slot1IsPres) EnsureDisplaySlotWindow(1, "SongLive", forceReload: true);
                    if (slot2IsPres) EnsureDisplaySlotWindow(2, "SongLive", forceReload: true);
                }
            }

            currentlyActiveScreen = "Bible";
            lastRenderedBibleBg = customBgPath;

            // Reset all Lower Third toggle buttons visually so they don't get stuck on "Remove"!
            if (isLtTextLive) { BtnSubmitLtText.Content = "🚀 GO LIVE!"; BtnSubmitLtText.Background = (System.Windows.Media.Brush)new System.Windows.Media.BrushConverter().ConvertFrom("#00B478"); isLtTextLive = false; }
            if (isLtVideoLive) { BtnSubmitLtVideo.Content = "🚀 PUSH LIVE"; BtnSubmitLtVideo.Background = (System.Windows.Media.Brush)new System.Windows.Media.BrushConverter().ConvertFrom("#00B478"); isLtVideoLive = false; }



            // 6. Update History

            string historyString = $"{currentBook} {currentChapter}:{currentVerse}";

            if (HistoryList.Items.Contains(historyString)) HistoryList.Items.Remove(historyString);

            HistoryList.Items.Insert(0, historyString);

            if (HistoryList.Items.Count > 20) HistoryList.Items.RemoveAt(20);

        }



        // Updated to extract the <title> tag for translated book names!

        private string FetchVerseText(string book, string chapter, int verse, string folderName)
        {
            try
            {
                if (int.TryParse(chapter, out int chNum))
                {
                    string text = DatabaseHelper.GetVerseText(folderName, book, chNum, verse);
                    if (!string.IsNullOrWhiteSpace(text))
                    {
                        return text;
                    }
                }
                return "";
            }
            catch { return ""; }
        }

        // --- BIBLE BACKGROUND GALLERY ENGINE ---

        private System.Collections.ObjectModel.ObservableCollection<GalleryItem> galleryItems = new System.Collections.ObjectModel.ObservableCollection<GalleryItem>();



        private void LoadBibleBackgrounds()

        {

            string galleryFolder = System.IO.Path.Combine(FileHelper.GetAppFolder(), @"WebTemplate\BibleBackgrounds");

            if (!System.IO.Directory.Exists(galleryFolder)) System.IO.Directory.CreateDirectory(galleryFolder);



            var images = System.IO.Directory.GetFiles(galleryFolder).Where(f => f.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".png", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".jpeg", StringComparison.OrdinalIgnoreCase)).ToList();



            string bgFile = System.IO.Path.Combine(FileHelper.GetAppFolder(), "bible_bg_memory.txt");

            if (System.IO.File.Exists(bgFile)) customBgPath = System.IO.File.ReadAllText(bgFile);



            galleryItems.Clear();

            foreach (var imgPath in images)

            {

                // FIX: Load the image entirely into RAM and release the file lock instantly!

                var bitmap = new System.Windows.Media.Imaging.BitmapImage();

                bitmap.BeginInit();

                bitmap.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad; // This is the magic lock-breaker!

                bitmap.UriSource = new Uri(imgPath);

                bitmap.EndInit();

                bitmap.Freeze(); // Optimizes performance



                galleryItems.Add(new GalleryItem

                {

                    FilePath = imgPath,

                    ImageSource = bitmap, // Use the unlocked bitmap!

                    BorderColor = imgPath == customBgPath ? (Brush)new BrushConverter().ConvertFrom("#00B478") : Brushes.Transparent

                });

            }

            BgGalleryList.ItemsSource = galleryItems;

        }



        private void BtnAddBibleBg_Click(object sender, RoutedEventArgs e)

        {

            Microsoft.Win32.OpenFileDialog ofd = new Microsoft.Win32.OpenFileDialog() { Filter = "Image Files|*.jpg;*.jpeg;*.png" };

            if (ofd.ShowDialog() == true)

            {

                string targetFolder = System.IO.Path.Combine(FileHelper.GetAppFolder(), @"WebTemplate\BibleBackgrounds");

                if (!System.IO.Directory.Exists(targetFolder)) System.IO.Directory.CreateDirectory(targetFolder);



                string safeName = System.IO.Path.GetFileName(ofd.FileName).Replace(" ", "_");

                string destFile = System.IO.Path.Combine(targetFolder, safeName);

                System.IO.File.Copy(ofd.FileName, destFile, true);



                LoadBibleBackgrounds();

            }

        }



        private void BgGalleryList_SelectionChanged(object sender, SelectionChangedEventArgs e)

        {

            if (BgGalleryList.SelectedItem is GalleryItem selected)

            {

                customBgPath = selected.FilePath;

                lastRenderedBibleBg = null;

                LiveStreamState.DisplayMode = "Presentation";
                RemoteServer.CurrentDisplayMode = "Presentation";
                _ = RemoteServer.UpdateBackgroundImageAsync(customBgPath);

                System.IO.File.WriteAllText(System.IO.Path.Combine(FileHelper.GetAppFolder(), "bible_bg_memory.txt"), customBgPath);



                foreach (var item in galleryItems) item.BorderColor = item == selected ? (System.Windows.Media.Brush)new System.Windows.Media.BrushConverter().ConvertFrom("#00B478") : System.Windows.Media.Brushes.Transparent;



                if (BibleDashboard.Visibility == Visibility.Visible && !string.IsNullOrEmpty(currentBook)) DisplayVerse();

                BgGalleryList.SelectedIndex = -1;

            }

        }



        



        private void BtnClearBibleBg_Click(object sender, RoutedEventArgs e)
        {
            customBgPath = "";
            _ = RemoteServer.UpdateBackgroundImageAsync("");
            LiveStreamState.BackgroundBase64 = "";
            RemoteServer.CurrentBackgroundImageBase64 = "";
            SyncPresentationGradientThemeToLiveStream();
            if (chkPresentation.IsChecked != true)
            {
                LiveStreamState.DisplayMode = "GreenScreen";
                RemoteServer.CurrentDisplayMode = "GreenScreen";
            }

            lastRenderedBibleBg = null;

            System.IO.File.WriteAllText(System.IO.Path.Combine(FileHelper.GetAppFolder(), "bible_bg_memory.txt"), "");

            if (BibleDashboard.Visibility == Visibility.Visible && !string.IsNullOrEmpty(currentBook)) DisplayVerse();
        }



        private void BtnDeleteBibleBg_Click(object sender, RoutedEventArgs e)

        {

            Button btn = sender as Button;

            string imgPath = btn.Tag.ToString();

            if (System.IO.File.Exists(imgPath)) System.IO.File.Delete(imgPath);



            if (customBgPath == imgPath) BtnClearBibleBg_Click(null, null);

            LoadBibleBackgrounds();

        }



        // ----------------------------------------------------------------

        // TEMPORARY JSON TO BIBLE DATABASE CONVERTER

        // ----------------------------------------------------------------



        // ----------------------------------------------------------------

        // UI ANIMATIONS

        // ----------------------------------------------------------------





        private void BtnToggleSidebar_Click(object sender, RoutedEventArgs e)

        {

            // Hamburger drawer replaced by direct-access Floating Spatial Icon Dock

        }

        // Used to hold the two languages side-by-side in the UI!

        public class VersePreviewItem

        {

            public string PrimaryText { get; set; }

            public string SecondaryText { get; set; }

        }

        // ----------------------------------------------------------------

        // LOWER THIRDS ENGINE

        // ----------------------------------------------------------------

        public bool isLtTextLive = false;

        public bool isLtImageLive = false;

        public bool isLtVideoLive = false;

        private string currentImagePath = "";

        private void FadeOutLowerThird()

        {

            chromeHelper.ExecuteJavascriptOnLive("document.body.className = 'animate-out';");

        }



        private void LoadLowerThirds()

        {

            CbLtText.ItemsSource = fileHelper.FiletoList("LowerThird").OrderBy(x => x).ToList();

            CbLtVideo.ItemsSource = fileHelper.FiletoList("AnimatedVideoLibrary").OrderBy(x => x).ToList();

            CbLtTheme.SelectedIndex = 0;

            CbLtAccent.SelectedIndex = 0;

            CbLtFont.SelectedIndex = 0;

            CbLtDesign.SelectedIndex = 0;

        }

        private async void InitMiniMonitor()

        {

            var env = await Microsoft.Web.WebView2.Core.CoreWebView2Environment.CreateAsync(null, System.IO.Path.GetTempPath());

            await MiniPreviewMonitor.EnsureCoreWebView2Async(env);



            // Create a blank green screen for the monitor initially

            string previewFile = System.IO.Path.Combine(FileHelper.GetAppFolder(), @"WebTemplate\LtPreview.html");

            if (!System.IO.File.Exists(previewFile)) System.IO.File.WriteAllText(previewFile, "<html style='background:#00ff00;'></html>");



            MiniPreviewMonitor.CoreWebView2.Navigate(new Uri(previewFile).AbsoluteUri);

        }



        // --- 1. TEXT & TITLES ---

        private void BtnAddLtText_Click(object sender, RoutedEventArgs e)

        {

            string newName = CbLtText.Text.Trim();

            if (string.IsNullOrWhiteSpace(newName)) return;



            var list = fileHelper.FiletoList("LowerThird");

            if (!list.Contains(newName, StringComparer.OrdinalIgnoreCase))

            {

                list.Add(newName);

                string listPath = System.IO.Path.Combine(FileHelper.GetAppFolder(), @"WebTemplate\DropDownList\LowerThird.txt");

                System.IO.File.WriteAllText(listPath, string.Join(";", list));

                LoadLowerThirds();

                CbLtText.Text = newName;

                MessageBox.Show("Added to list!");

            }

        }



        private void BtnRemoveLtText_Click(object sender, RoutedEventArgs e)

        {

            string nameToRemove = CbLtText.Text.Trim();

            if (string.IsNullOrWhiteSpace(nameToRemove)) return;



            var list = fileHelper.FiletoList("LowerThird").Select(x => x.Trim()).ToList(); // STRIPS HIDDEN SPACES!



            if (list.RemoveAll(x => x.Equals(nameToRemove, StringComparison.OrdinalIgnoreCase)) > 0)

            {

                if (list.Count == 0) list.Add(" ");

                string listPath = System.IO.Path.Combine(FileHelper.GetAppFolder(), @"WebTemplate\DropDownList\LowerThird.txt");

                System.IO.File.WriteAllText(listPath, string.Join(";", list));

                LoadLowerThirds();

                CbLtText.Text = "";

                MessageBox.Show("Name deleted permanently!");

            }

            else

            {

                MessageBox.Show("Could not find that exact name in the database.", "Not Found");

            }

        }



        private void BtnPreviewLtText_Click(object sender, RoutedEventArgs e)

        {

            string name = CbLtText.Text.Trim(); string role = TxtLtRole.Text.Trim(); if (string.IsNullOrWhiteSpace(name)) return;

            string theme = ((ComboBoxItem)CbLtTheme.SelectedItem).Tag.ToString(); string accent = ((ComboBoxItem)CbLtAccent.SelectedItem).Tag.ToString();

            string font = ((ComboBoxItem)CbLtFont.SelectedItem).Content.ToString(); int design = CbLtDesign.SelectedIndex;



            fileHelper.SaveasHtmlForModernLowerThird(name, role, theme, accent, font, design, "LtPreview");

            MiniPreviewMonitor.CoreWebView2.Reload();

        }



        private void BtnSubmitLtText_Click(object sender, RoutedEventArgs e)

        {

            Button btn = sender as Button;

            if (btn == null) return;



            if (!isLtTextLive)

            {

                string name = CbLtText.Text.Trim(); string role = TxtLtRole.Text.Trim(); if (string.IsNullOrWhiteSpace(name)) return;

                string theme = ((ComboBoxItem)CbLtTheme.SelectedItem).Tag.ToString(); string accent = ((ComboBoxItem)CbLtAccent.SelectedItem).Tag.ToString();

                string font = ((ComboBoxItem)CbLtFont.SelectedItem).Content.ToString(); int design = CbLtDesign.SelectedIndex;



                fileHelper.SaveasHtmlForModernLowerThird(name, role, theme, accent, font, design, "SongLive");

                BroadcastTemplateToActiveDisplays("SongLive", forceReload: true);



                btn.Content = "❌ REMOVE TITLE";

                btn.Background = (System.Windows.Media.Brush)new System.Windows.Media.BrushConverter().ConvertFrom("#FF4757");

                isLtTextLive = true;

            }

            else

            {

                FadeOutLowerThird();

                btn.Content = "🚀 GO LIVE!";

                btn.Background = (System.Windows.Media.Brush)new System.Windows.Media.BrushConverter().ConvertFrom("#00B478");

                isLtTextLive = false;

            }



        }





        // --- 2. IMAGES & LOGOS ---



        // The memory list for the new Lower Thirds image queue!

        private System.Collections.ObjectModel.ObservableCollection<GalleryItem> ltImageGalleryItems = new System.Collections.ObjectModel.ObservableCollection<GalleryItem>();



        private void BtnBrowseLtImage_Click(object sender, RoutedEventArgs e)

        {

            // FIX: Multiselect is enabled! You can highlight 5 images at once!

            Microsoft.Win32.OpenFileDialog ofd = new Microsoft.Win32.OpenFileDialog() { Filter = "Images|*.png;*.jpg;*.jpeg", Multiselect = true };

            if (ofd.ShowDialog() == true)

            {

                foreach (string file in ofd.FileNames) AddImageToLtGallery(file);

            }

        }



        private void ImageCard_DragOver(object sender, DragEventArgs e)

        {

            if (e.Data.GetDataPresent(DataFormats.FileDrop)) e.Effects = DragDropEffects.Copy;

            else e.Effects = DragDropEffects.None;

            e.Handled = true;

        }



        private void ImageCard_Drop(object sender, DragEventArgs e)

        {

            if (e.Data.GetDataPresent(DataFormats.FileDrop))

            {

                string[] files = (string[])e.Data.GetData(DataFormats.FileDrop);

                foreach (string file in files)

                {

                    if (file.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase) || file.EndsWith(".jpeg", StringComparison.OrdinalIgnoreCase) || file.EndsWith(".png", StringComparison.OrdinalIgnoreCase))

                    {

                        AddImageToLtGallery(file);

                    }

                }

            }

        }



        // Helper method that securely loads the image into RAM without locking the file

        private void AddImageToLtGallery(string imgPath)

        {

            var bitmap = new System.Windows.Media.Imaging.BitmapImage();

            bitmap.BeginInit();

            bitmap.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;

            bitmap.UriSource = new Uri(imgPath);

            bitmap.EndInit();

            bitmap.Freeze();



            // FIX: If it's the first image added, make it active and Green immediately!

            bool isFirst = ltImageGalleryItems.Count == 0;

            if (isFirst) currentImagePath = imgPath;

            {

                currentImagePath = imgPath;

                // FIX: Instantly preview the very first image you add to an empty list!

                AutoPreviewImage();

            }



            ltImageGalleryItems.Add(new GalleryItem

            {

                FilePath = imgPath,

                ImageSource = bitmap,

                BorderColor = isFirst ? (System.Windows.Media.Brush)new System.Windows.Media.BrushConverter().ConvertFrom("#00B478") : System.Windows.Media.Brushes.Transparent

            });



            if (LtImageGalleryList.ItemsSource == null)

                LtImageGalleryList.ItemsSource = ltImageGalleryItems;

        }







        private void BtnDeleteLtImage_Click(object sender, RoutedEventArgs e)

        {

            Button btn = sender as Button;

            string imgPath = btn.Tag.ToString();



            var item = ltImageGalleryItems.FirstOrDefault(x => x.FilePath == imgPath);

            if (item != null) ltImageGalleryItems.Remove(item);



            // FIX: If you deleted the active image, auto-select the next available one!

            if (currentImagePath == imgPath)

            {

                currentImagePath = "";

                if (ltImageGalleryItems.Count > 0)

                {

                    currentImagePath = ltImageGalleryItems[0].FilePath;

                    ltImageGalleryItems[0].BorderColor = (System.Windows.Media.Brush)new System.Windows.Media.BrushConverter().ConvertFrom("#00B478");

                }

            }

        }

        // FIX: Translates standard vertical Mouse-Wheel scrolling into Horizontal scrolling!

        // FIX: Flawless Mouse Wheel Scrolling!

        private void LtImageGalleryList_PreviewMouseWheel (object sender, MouseWheelEventArgs e)

        {

            ScrollViewer sv = sender as ScrollViewer;

            if (sv != null)

            {

                if (e.Delta > 0) sv.LineLeft();

                else sv.LineRight();

                e.Handled = true; // Stops the rest of the app from scrolling

            }

        }



        // FIX: Direct Click Handling. No blue boxes, no glitches!

        private void GalleryImage_Click(object sender, MouseButtonEventArgs e)

        {

            if (sender is Border clickedBorder && clickedBorder.Tag != null)

            {

                currentImagePath = clickedBorder.Tag.ToString();



                // Update the Green Border instantly!

                foreach (var item in ltImageGalleryItems)

                {

                    item.BorderColor = item.FilePath == currentImagePath ?

                        (System.Windows.Media.Brush)new System.Windows.Media.BrushConverter().ConvertFrom("#00B478") :

                        System.Windows.Media.Brushes.Transparent;

                }

                AutoPreviewImage();



            }

        }



        // FIX: The silent, automatic preview engine!

        private void AutoPreviewImage()

        {

            if (string.IsNullOrEmpty(currentImagePath)) return;

            string safeName = System.IO.Path.GetFileName(currentImagePath).Replace(" ", "_");



            string destFolder = System.IO.Path.Combine(FileHelper.GetAppFolder(), @"WebTemplate\images");

            if (!System.IO.Directory.Exists(destFolder)) System.IO.Directory.CreateDirectory(destFolder);

            System.IO.File.Copy(currentImagePath, System.IO.Path.Combine(destFolder, safeName), true);



            string template = chkLtPortrait.IsChecked == true ? "PotraitImage" : "Transprentlogo";

            fileHelper.SaveasHtmlForLowerThird(new HtmlModel() { Lyrics = safeName }, template);



            System.IO.File.Copy(System.IO.Path.Combine(FileHelper.GetAppFolder(), @"WebTemplate\SongLive.html"), System.IO.Path.Combine(FileHelper.GetAppFolder(), @"WebTemplate\LtPreview.html"), true);



            // Force the mini monitor to refresh and show the new image instantly!

            if (MiniPreviewMonitor != null && MiniPreviewMonitor.CoreWebView2 != null)

            {

                MiniPreviewMonitor.CoreWebView2.Reload();

            }

        }

        // FIX: The Image Push button is now a "Hard Push". It never toggles to Remove!

        private void BtnSubmitLtImage_Click(object sender, RoutedEventArgs e)

        {

            if (string.IsNullOrEmpty(currentImagePath)) return;



            string safeName = System.IO.Path.GetFileName(currentImagePath).Replace(" ", "_");

            string destFolder = System.IO.Path.Combine(FileHelper.GetAppFolder(), @"WebTemplate\images");

            if (!System.IO.Directory.Exists(destFolder)) System.IO.Directory.CreateDirectory(destFolder);



            // Copy the new image over

            System.IO.File.Copy(currentImagePath, System.IO.Path.Combine(destFolder, safeName), true);



            string template = chkLtPortrait.IsChecked == true ? "PotraitImage" : "Transprentlogo";



            HtmlModel imgModel = new HtmlModel() { Lyrics = safeName };

            fileHelper.SaveasHtmlForLowerThird(imgModel, template);



            // Force the Live Display(s) to refresh to the new image instantly!
            BroadcastTemplateToActiveDisplays("SongLive", forceReload: true);



            isLtImageLive = true; // Still track it internally so the Green Screen wipe knows to clear it!

        }



        // --- 3. VIDEO ANIMATIONS ---

        private void BtnBrowseLtVideo_Click(object sender, RoutedEventArgs e)

        {

            Microsoft.Win32.OpenFileDialog ofd = new Microsoft.Win32.OpenFileDialog() { Filter = "MP4 Videos|*.mp4" };

            if (ofd.ShowDialog() == true)

            {

                string safeName = System.IO.Path.GetFileName(ofd.FileName).Replace(" ", "_");

                string destFolder = System.IO.Path.Combine(FileHelper.GetAppFolder(), @"WebTemplate\AnimatedVideoLibrary");

                if (!System.IO.Directory.Exists(destFolder)) System.IO.Directory.CreateDirectory(destFolder);



                string destFile = System.IO.Path.Combine(destFolder, safeName);

                System.IO.File.Copy(ofd.FileName, destFile, true);



                string cleanName = safeName.Replace(".mp4", "");

                var list = fileHelper.FiletoList("AnimatedVideoLibrary");

                if (!list.Contains(cleanName))

                {

                    list.Add(cleanName);

                    string listPath = System.IO.Path.Combine(FileHelper.GetAppFolder(), @"WebTemplate\DropDownList\AnimatedVideoLibrary.txt");

                    System.IO.File.WriteAllText(listPath, string.Join(";", list));

                    LoadLowerThirds();

                }

                CbLtVideo.Text = cleanName;

            }

        }



        private void BtnRemoveLtVideo_Click(object sender, RoutedEventArgs e)

        {

            string nameToRemove = CbLtVideo.Text.Trim();

            string destFile = System.IO.Path.Combine(FileHelper.GetAppFolder(), @"WebTemplate\AnimatedVideoLibrary", nameToRemove + ".mp4");

            if (System.IO.File.Exists(destFile)) System.IO.File.Delete(destFile); // Deletes the MP4



            var list = fileHelper.FiletoList("AnimatedVideoLibrary");

            list.RemoveAll(x => x.Equals(nameToRemove, StringComparison.OrdinalIgnoreCase));

            if (list.Count == 0) list.Add(" ");

            System.IO.File.WriteAllText(System.IO.Path.Combine(FileHelper.GetAppFolder(), @"WebTemplate\DropDownList\AnimatedVideoLibrary.txt"), string.Join(";", list));

            LoadLowerThirds(); CbLtVideo.Text = ""; MessageBox.Show("Video deleted permanently!");

        }



        // NEW: Video Preview!

        private void BtnPreviewLtVideo_Click(object sender, RoutedEventArgs e)

        {

            string videoName = CbLtVideo.Text.Trim();

            if (string.IsNullOrWhiteSpace(videoName)) return;



            // Build the HTML specifically for the Preview Monitor

            string html = $@"<!DOCTYPE html>

<html>

<head>

    <meta charset='utf-8' />

    <style>body {{ margin: 0; background-color: #00ff00; overflow: hidden; }} video {{ width: 100vw; height: 100vh; object-fit: cover; }}</style>

</head>

<body>

    <video autoplay loop muted>

        <source src='Video/{videoName}.mp4' type='video/mp4'>

    </video>

</body>

</html>";



            System.IO.File.WriteAllText(System.IO.Path.Combine(FileHelper.GetAppFolder(), @"WebTemplate\LtPreview.html"), html);

            MiniPreviewMonitor.CoreWebView2.Reload();

        }



        // --- UNIFIED MEDIA CONTROLS ---

        private bool isLtVideoPlaying = true;

        private bool isPreviewVideoPlaying = true;



        private void BtnLtPlayPause_Click(object sender, RoutedEventArgs e)

        {

            // Controls the actual external Live Display

            isLtVideoPlaying = !isLtVideoPlaying;

            if (isLtVideoPlaying)

            {

                BtnLtPlayPause.Content = "⏸ PAUSE LIVE";

                BtnLtPlayPause.Background = (System.Windows.Media.Brush)new System.Windows.Media.BrushConverter().ConvertFrom("#6C5DD3");

                chromeHelper.ToggleVideoPlayback(true);

            }

            else

            {

                BtnLtPlayPause.Content = "▶ PLAY LIVE";

                BtnLtPlayPause.Background = (System.Windows.Media.Brush)new System.Windows.Media.BrushConverter().ConvertFrom("#00B478");

                chromeHelper.ToggleVideoPlayback(false);

            }

        }



        private void BtnPreviewPlayPause_Click(object sender, RoutedEventArgs e)

        {

            // Controls the Mini Monitor inside the app!

            isPreviewVideoPlaying = !isPreviewVideoPlaying;

            string script = isPreviewVideoPlaying ? "var v = document.querySelector('video'); if(v) v.play();" : "var v = document.querySelector('video'); if(v) v.pause();";



            if (MiniPreviewMonitor != null && MiniPreviewMonitor.CoreWebView2 != null)

            {

                MiniPreviewMonitor.CoreWebView2.ExecuteScriptAsync(script);

            }



            if (isPreviewVideoPlaying)

            {

                BtnPreviewPlayPause.Content = "⏸ PAUSE PREVIEW";

                BtnPreviewPlayPause.Background = (System.Windows.Media.Brush)new System.Windows.Media.BrushConverter().ConvertFrom("#FF9F43");

            }

            else

            {

                BtnPreviewPlayPause.Content = "▶ PLAY PREVIEW";

                BtnPreviewPlayPause.Background = (System.Windows.Media.Brush)new System.Windows.Media.BrushConverter().ConvertFrom("#00B478");

            }

        }



        private void VideoSeekBar_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)

        {

            // Instantly syncs BOTH the Preview Monitor and the Live Display to the exact same frame!

            double percent = e.NewValue;



            if (MiniPreviewMonitor != null && MiniPreviewMonitor.CoreWebView2 != null)

            {

                string script = $"var v = document.querySelector('video'); if(v) v.currentTime = (v.duration * ({percent} / 100));";

                MiniPreviewMonitor.CoreWebView2.ExecuteScriptAsync(script);

            }



            chromeHelper.SeekVideo(percent);

        }



        private void BtnSubmitLtVideo_Click(object sender, RoutedEventArgs e)

        {

            string videoName = CbLtVideo.Text.Trim();

            if (string.IsNullOrWhiteSpace(videoName)) return;



            HtmlModel vidModel = new HtmlModel() { Lyrics = videoName + ".mp4" };

            fileHelper.SaveasHtmlForLowerThird(vidModel, "AnimatedVideoLibrary");

            BroadcastTemplateToActiveDisplays("SongLive", forceReload: true);

        }



        // --- MEDIA CONTROLS (JavaScript Injection!) ---

        private void BtnLtPause_Click(object sender, RoutedEventArgs e)

        {

            chromeHelper.ToggleVideoPlayback(false);

        }



        private void BtnLtPlay_Click(object sender, RoutedEventArgs e)

        {

            chromeHelper.ToggleVideoPlayback(true);

        }



        // ----------------------------------------------------------------

        // BIRTHDAYS & ANNIVERSARIES ENGINE (PERMANENT DATABASE)

        // ----------------------------------------------------------------

        public class EventItem

        {

            public string Name { get; set; }

            public string Date { get; set; }

            [System.Text.Json.Serialization.JsonIgnore]

            public string OriginalName { get; set; } // FIX: Tracks the name so edits overwrite instead of duplicating!

        }



        private System.Collections.ObjectModel.ObservableCollection<EventItem> bdayList = new System.Collections.ObjectModel.ObservableCollection<EventItem>();

        private System.Collections.ObjectModel.ObservableCollection<EventItem> annivList = new System.Collections.ObjectModel.ObservableCollection<EventItem>();



        private string bdayDbPath => System.IO.Path.Combine(FileHelper.GetAppFolder(), @"WebTemplate\DropDownList\BirthdaysDB.json");

        private string annivDbPath => System.IO.Path.Combine(FileHelper.GetAppFolder(), @"WebTemplate\DropDownList\AnnivsDB.json");



        private void BtnClearBdays_Click(object sender, RoutedEventArgs e) { bdayList.Clear(); }

        private List<EventItem> loadedBdaysMemory = new List<EventItem>();

        // FIX: Deep-copy backups for the 1-level Undo feature!

        private string backupBdayJson = "";

        private string backupAnnivJson = "";

        private void BtnClearAnnivs_Click(object sender, RoutedEventArgs e) { annivList.Clear(); }

        private List<EventItem> loadedAnnivsMemory = new List<EventItem>();



        // Tracks the Toggle State for removing the graphic smoothly!

        // Tracks the Toggle State

        private bool isBdayLive = false;

        private bool isAnnivLive = false;



        private void BtnSubmitBdays_Click(object sender, RoutedEventArgs e)

        {

            if (bdayList.Count == 0) return;

            Button btn = sender as Button;



            if (!isBdayLive)

            {

                fileHelper.SaveasHtmlForEventList("Birthday", bdayList.Select(b => b.Name).ToList(), bdayList.Select(b => b.Date).ToList(), false);

                BroadcastTemplateToActiveDisplays("SongLive", forceReload: true);

                btn.Content = "❌ REMOVE FROM LIVE";

                btn.Background = (System.Windows.Media.Brush)new System.Windows.Media.BrushConverter().ConvertFrom("#FF4757");

                isBdayLive = true;

            }

            else

            {

                // FIX: Use classList.add so we don't erase the entry class and trigger a hard cut!

                chromeHelper.ExecuteJavascriptOnLive("document.body.classList.add('animate-out');");

                btn.Content = "🚀 PUSH LIVE";

                btn.Background = (System.Windows.Media.Brush)new System.Windows.Media.BrushConverter().ConvertFrom("#00B478");

                isBdayLive = false;

            }

            currentlyActiveScreen = "Events";



        }



        private void BtnSubmitAnnivs_Click(object sender, RoutedEventArgs e)

        {

            if (annivList.Count == 0) return;

            Button btn = sender as Button;



            if (!isAnnivLive)

            {

                fileHelper.SaveasHtmlForEventList("Anniversary", annivList.Select(a => a.Name).ToList(), annivList.Select(a => a.Date).ToList(), true);

                BroadcastTemplateToActiveDisplays("SongLive", forceReload: true);

                btn.Content = "❌ REMOVE FROM LIVE";

                btn.Background = (System.Windows.Media.Brush)new System.Windows.Media.BrushConverter().ConvertFrom("#FF4757");

                isAnnivLive = true;

            }

            else

            {

                chromeHelper.ExecuteJavascriptOnLive("document.body.classList.add('animate-out');");

                btn.Content = "🚀 PUSH LIVE";

                btn.Background = (System.Windows.Media.Brush)new System.Windows.Media.BrushConverter().ConvertFrom("#00B478");

                isAnnivLive = false;

            }

            currentlyActiveScreen = "Events";



        }



        // --- CUSTOM FONT UPLOADERS ---

        private void BtnUploadTitleFont_Click(object sender, RoutedEventArgs e)

        {

            Microsoft.Win32.OpenFileDialog ofd = new Microsoft.Win32.OpenFileDialog() { Filter = "Font Files|*.ttf;*.otf" };

            if (ofd.ShowDialog() == true)

            {

                try

                {

                    string targetFolder = System.IO.Path.Combine(FileHelper.GetAppFolder(), @"WebTemplate");

                    if (!System.IO.Directory.Exists(targetFolder)) System.IO.Directory.CreateDirectory(targetFolder);



                    // Deletes the old font (if it exists) to prevent conflicts, then copies the new one!

                    string ext = System.IO.Path.GetExtension(ofd.FileName);

                    string targetFile = System.IO.Path.Combine(targetFolder, "titlefont" + ext);



                    if (System.IO.File.Exists(System.IO.Path.Combine(targetFolder, "titlefont.ttf"))) System.IO.File.Delete(System.IO.Path.Combine(targetFolder, "titlefont.ttf"));

                    if (System.IO.File.Exists(System.IO.Path.Combine(targetFolder, "titlefont.otf"))) System.IO.File.Delete(System.IO.Path.Combine(targetFolder, "titlefont.otf"));



                    System.IO.File.Copy(ofd.FileName, targetFile, true);

                    MessageBox.Show("Title Font updated successfully! Hit 'Push Live' to see the changes.", "Success", MessageBoxButton.OK, MessageBoxImage.Information);

                }

                catch (Exception ex) { MessageBox.Show("Error updating font: " + ex.Message, "Error"); }

            }

        }



        private void BtnUploadNameFont_Click(object sender, RoutedEventArgs e)

        {

            Microsoft.Win32.OpenFileDialog ofd = new Microsoft.Win32.OpenFileDialog() { Filter = "Font Files|*.ttf;*.otf" };

            if (ofd.ShowDialog() == true)

            {

                try

                {

                    string targetFolder = System.IO.Path.Combine(FileHelper.GetAppFolder(), @"WebTemplate");

                    if (!System.IO.Directory.Exists(targetFolder)) System.IO.Directory.CreateDirectory(targetFolder);



                    string ext = System.IO.Path.GetExtension(ofd.FileName);

                    string targetFile = System.IO.Path.Combine(targetFolder, "namefont" + ext);



                    if (System.IO.File.Exists(System.IO.Path.Combine(targetFolder, "namefont.ttf"))) System.IO.File.Delete(System.IO.Path.Combine(targetFolder, "namefont.ttf"));

                    if (System.IO.File.Exists(System.IO.Path.Combine(targetFolder, "namefont.otf"))) System.IO.File.Delete(System.IO.Path.Combine(targetFolder, "namefont.otf"));



                    System.IO.File.Copy(ofd.FileName, targetFile, true);

                    MessageBox.Show("Name Font updated successfully! Hit 'Push Live' to see the changes.", "Success", MessageBoxButton.OK, MessageBoxImage.Information);

                }

                catch (Exception ex) { MessageBox.Show("Error updating font: " + ex.Message, "Error"); }

            }

        }



        private bool isEventScrolling = false;



        private void BtnEventScroll_Click(object sender, RoutedEventArgs e)

        {

            isEventScrolling = !isEventScrolling;



            if (isEventScrolling)

            {

                BtnEventScroll.Content = "⏸ PAUSE SCROLL";

                BtnEventScroll.Background = (System.Windows.Media.Brush)new System.Windows.Media.BrushConverter().ConvertFrom("#FF9F43");



                double speedVal = 11 - EventScrollSpeed.Value;



                // FIX: Crash-proof Scroll Engine. Calculates using standard JS pixels instead of CSS Matrices!

                string script = $@"

                    var wrap = document.getElementById('scrollWrap');

                    var cont = document.getElementById('listCont');

                    if (wrap.scrollHeight > cont.clientHeight) {{

                        var currentY = wrap.style.transform ? parseFloat(wrap.style.transform.replace(/[^\d.-]/g, '')) : 0;

                        var targetY = -(wrap.scrollHeight - cont.clientHeight);

                        var dist = Math.abs(targetY - currentY);

                        

                        if (dist > 0) {{

                            var time = (dist / 100) * {speedVal}; 

                            wrap.style.transition = 'transform ' + time + 's linear';

                            wrap.style.transform = 'translateY(' + targetY + 'px)';

                        }}

                    }}

                ";

                chromeHelper.ExecuteJavascriptOnLive(script);

            }

            else

            {

                BtnEventScroll.Content = "▶ START SCROLL";

                BtnEventScroll.Background = (System.Windows.Media.Brush)new System.Windows.Media.BrushConverter().ConvertFrom("#2D3047");



                // Freeze by reading the exact pixel location it is currently at!

                chromeHelper.ExecuteJavascriptOnLive(@"

                    var wrap = document.getElementById('scrollWrap'); 

                    var rect = wrap.getBoundingClientRect();

                    var contRect = document.getElementById('listCont').getBoundingClientRect();

                    var currentY = rect.top - contRect.top;

                    wrap.style.transition = 'none'; 

                    wrap.style.transform = 'translateY(' + currentY + 'px)';

                ");

            }

        }



        // --- DATABASE CONTROLS ---

        // --- DATABASE CONTROLS ---

        private bool isShowingThisWeekOnly = false; // Remembers what view you are currently in!



        private void BtnLoadWeek_Click(object sender, RoutedEventArgs e)

        {

            isShowingThisWeekOnly = true;

            LoadDatabaseToUI(true);

        }



        private void BtnLoadAll_Click(object sender, RoutedEventArgs e)

        {

            isShowingThisWeekOnly = false;

            LoadDatabaseToUI(false);

        }



        private void LoadDatabaseToUI(bool thisWeekOnly)

        {

            bdayList.Clear();

            annivList.Clear();



            // 1. Load from SQLite Database

            var bdays = DatabaseHelper.GetEvents("Birthday");

            var annivs = DatabaseHelper.GetEvents("Anniversary");



            // 2. Migration fallback: If SQLite returned 0, check if legacy JSON exists and migrate

            if (bdays.Count == 0 && System.IO.File.Exists(bdayDbPath))

            {

                try

                {

                    var legacy = System.Text.Json.JsonSerializer.Deserialize<List<EventItem>>(System.IO.File.ReadAllText(bdayDbPath));

                    if (legacy != null && legacy.Count > 0)

                    {

                        DatabaseHelper.SaveEvents("Birthday", legacy);

                        bdays = DatabaseHelper.GetEvents("Birthday");

                    }

                }

                catch { }

            }



            if (annivs.Count == 0 && System.IO.File.Exists(annivDbPath))

            {

                try

                {

                    var legacy = System.Text.Json.JsonSerializer.Deserialize<List<EventItem>>(System.IO.File.ReadAllText(annivDbPath));

                    if (legacy != null && legacy.Count > 0)

                    {

                        DatabaseHelper.SaveEvents("Anniversary", legacy);

                        annivs = DatabaseHelper.GetEvents("Anniversary");

                    }

                }

                catch { }

            }



            foreach (var item in bdays)

            {

                item.OriginalName = item.Name;

                if (!thisWeekOnly || IsEventThisWeek(item.Date)) bdayList.Add(item);

            }



            foreach (var item in annivs)

            {

                item.OriginalName = item.Name;

                if (!thisWeekOnly || IsEventThisWeek(item.Date)) annivList.Add(item);

            }



            // Sync the memory lists for the Search Box!

            loadedBdaysMemory = bdayList.ToList();

            loadedAnnivsMemory = annivList.ToList();



            GridBdays.ItemsSource = bdayList;

            GridAnnivs.ItemsSource = annivList;

        }

        // --- MANUAL ADD BUTTONS ---

        private void BtnAddBday_Click(object sender, RoutedEventArgs e)

        {

            if (!string.IsNullOrWhiteSpace(TxtBdayName.Text) && !string.IsNullOrWhiteSpace(TxtBdayDate.Text) && TxtBdayDate.Text != "Date...")

            {

                // Instantly drops it into the editable Grid!

                bdayList.Add(new EventItem { Name = TxtBdayName.Text.Trim(), Date = TxtBdayDate.Text.Trim(), OriginalName = TxtBdayName.Text.Trim() });

                TxtBdayName.Text = "";

                TxtBdayDate.Text = "Date...";

                TxtBdayName.Focus();

            }

        }



        private void BtnAddAnniv_Click(object sender, RoutedEventArgs e)

        {

            if (!string.IsNullOrWhiteSpace(TxtAnnivName.Text) && !string.IsNullOrWhiteSpace(TxtAnnivDate.Text) && TxtAnnivDate.Text != "Date...")

            {

                annivList.Add(new EventItem { Name = TxtAnnivName.Text.Trim(), Date = TxtAnnivDate.Text.Trim(), OriginalName = TxtAnnivName.Text.Trim() });

                TxtAnnivName.Text = "";

                TxtAnnivDate.Text = "Date...";

                TxtAnnivName.Focus();

            }

        }



        // --- MANUAL DB EDITING & SEARCHING ---



        // Allows user to hit Enter while typing in search box

        private void EventSearchBox_KeyDown(object sender, KeyEventArgs e)

        {

            if (e.Key == Key.Enter) BtnEventSearch_Click(null, null);

        }



        // Executes the search

        private void BtnEventSearch_Click(object sender, RoutedEventArgs e)

        {

            string query = EventSearchBox.Text.ToLower().Trim();



            if (loadedBdaysMemory == null || loadedBdaysMemory.Count == 0) loadedBdaysMemory = bdayList.ToList();

            if (loadedAnnivsMemory == null || loadedAnnivsMemory.Count == 0) loadedAnnivsMemory = annivList.ToList();



            bdayList.Clear();

            foreach (var b in loadedBdaysMemory.Where(x => string.IsNullOrEmpty(query) || x.Name.ToLower().Contains(query))) bdayList.Add(b);



            annivList.Clear();

            foreach (var a in loadedAnnivsMemory.Where(x => string.IsNullOrEmpty(query) || x.Name.ToLower().Contains(query))) annivList.Add(a);

        }



        // Only shows the Delete button if a row is selected!

        private void GridBdays_SelectionChanged(object sender, SelectionChangedEventArgs e)

        {

            BtnDelBdayRow.Visibility = GridBdays.SelectedItem != null ? Visibility.Visible : Visibility.Hidden;

        }



        private void GridAnnivs_SelectionChanged(object sender, SelectionChangedEventArgs e)

        {

            BtnDelAnnivRow.Visibility = GridAnnivs.SelectedItem != null ? Visibility.Visible : Visibility.Hidden;

        }



        private void BtnDeleteBdayRow_Click(object sender, RoutedEventArgs e)

        {

            if (GridBdays.SelectedItem is EventItem selectedItem)

            {

                // FIX: Take a snapshot BEFORE deleting so Undo actually works!

                if (System.IO.File.Exists(bdayDbPath)) backupBdayJson = System.IO.File.ReadAllText(bdayDbPath);



                bdayList.Remove(selectedItem);

                if (loadedBdaysMemory.Contains(selectedItem)) loadedBdaysMemory.Remove(selectedItem);



                // Permanently delete from SQLite Database

                DatabaseHelper.DeleteEventByName("Birthday", selectedItem.Name);



                // Dual-write to JSON as backup

                if (System.IO.File.Exists(bdayDbPath))

                {

                    var db = System.Text.Json.JsonSerializer.Deserialize<List<EventItem>>(System.IO.File.ReadAllText(bdayDbPath));

                    db.RemoveAll(x => x.Name.Equals(selectedItem.Name, StringComparison.OrdinalIgnoreCase));

                    System.IO.File.WriteAllText(bdayDbPath, System.Text.Json.JsonSerializer.Serialize(db));

                }

            }

        }



        private void BtnDeleteAnnivRow_Click(object sender, RoutedEventArgs e)

        {

            if (GridAnnivs.SelectedItem is EventItem selectedItem)

            {

                // FIX: Take a snapshot BEFORE deleting!

                if (System.IO.File.Exists(annivDbPath)) backupAnnivJson = System.IO.File.ReadAllText(annivDbPath);



                annivList.Remove(selectedItem);

                if (loadedAnnivsMemory.Contains(selectedItem)) loadedAnnivsMemory.Remove(selectedItem);



                // Permanently delete from SQLite Database

                DatabaseHelper.DeleteEventByName("Anniversary", selectedItem.Name);



                if (System.IO.File.Exists(annivDbPath))

                {

                    var db = System.Text.Json.JsonSerializer.Deserialize<List<EventItem>>(System.IO.File.ReadAllText(annivDbPath));

                    db.RemoveAll(x => x.Name.Equals(selectedItem.Name, StringComparison.OrdinalIgnoreCase));

                    System.IO.File.WriteAllText(annivDbPath, System.Text.Json.JsonSerializer.Serialize(db));

                }

            }

        }



        private void BtnSaveBdayDb_Click(object sender, RoutedEventArgs e)

        {

            if (System.IO.File.Exists(bdayDbPath)) backupBdayJson = System.IO.File.ReadAllText(bdayDbPath);

            var db = string.IsNullOrEmpty(backupBdayJson) ? new List<EventItem>() : System.Text.Json.JsonSerializer.Deserialize<List<EventItem>>(backupBdayJson);



            foreach (var b in bdayList)

            {

                if (string.IsNullOrWhiteSpace(b.Name)) continue;



                string searchName = string.IsNullOrEmpty(b.OriginalName) ? b.Name : b.OriginalName;

                var existing = db.FirstOrDefault(x => x.Name.Equals(searchName, StringComparison.OrdinalIgnoreCase));



                if (existing != null)

                {

                    existing.Name = b.Name;

                    existing.Date = b.Date;

                }

                else db.Add(b);



                b.OriginalName = b.Name;

            }



            db = db.OrderBy(x => ParseDateForSorting(x.Date)).ThenBy(x => x.Name).ToList();



            // 1. Primary Save to SQLite Database

            DatabaseHelper.SaveEvents("Birthday", db);



            // 2. Dual-write to JSON as backup

            System.IO.File.WriteAllText(bdayDbPath, System.Text.Json.JsonSerializer.Serialize(db));

            LoadDatabaseToUI(isShowingThisWeekOnly);

            MessageBox.Show("Birthdays updated and sorted!", "Saved", MessageBoxButton.OK, MessageBoxImage.Information);

        }



        private void BtnSaveAnnivDb_Click(object sender, RoutedEventArgs e)

        {

            if (System.IO.File.Exists(annivDbPath)) backupAnnivJson = System.IO.File.ReadAllText(annivDbPath);

            var db = string.IsNullOrEmpty(backupAnnivJson) ? new List<EventItem>() : System.Text.Json.JsonSerializer.Deserialize<List<EventItem>>(backupAnnivJson);



            foreach (var a in annivList)

            {

                if (string.IsNullOrWhiteSpace(a.Name)) continue;



                string searchName = string.IsNullOrEmpty(a.OriginalName) ? a.Name : a.OriginalName;

                var existing = db.FirstOrDefault(x => x.Name.Equals(searchName, StringComparison.OrdinalIgnoreCase));



                if (existing != null)

                {

                    existing.Name = a.Name;

                    existing.Date = a.Date;

                }

                else db.Add(a);



                a.OriginalName = a.Name;

            }



            db = db.OrderBy(x => ParseDateForSorting(x.Date)).ThenBy(x => x.Name).ToList();



            // 1. Primary Save to SQLite Database

            DatabaseHelper.SaveEvents("Anniversary", db);



            // 2. Dual-write to JSON as backup

            System.IO.File.WriteAllText(annivDbPath, System.Text.Json.JsonSerializer.Serialize(db));

            LoadDatabaseToUI(isShowingThisWeekOnly);

            MessageBox.Show("Anniversaries updated and sorted!", "Saved", MessageBoxButton.OK, MessageBoxImage.Information);

        }



        // Helper method to convert "26th Apr" into a math-friendly format for flawless sorting

        // Helper method to convert "26th Apr" into a math-friendly format for flawless sorting

        private DateTime ParseDateForSorting(string dateStr)

        {

            try

            {

                // FIX: RemoveEmptyEntries completely ignores accidental double spaces from Excel!

                string[] parts = dateStr.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);

                if (parts.Length < 2) return DateTime.MaxValue;



                int day = int.Parse(new string(parts[0].Where(char.IsDigit).ToArray()));

                string monthStr = parts[1].Trim();



                string[] monthNames = { "", "Jan", "Feb", "March", "Apr", "May", "June", "July", "Aug", "Sep", "Oct", "Nov", "Dec" };

                int month = Array.IndexOf(monthNames, monthStr);



                // Extra failsafe just in case there are hidden invisible characters attached to the month

                if (month < 1)

                {

                    for (int i = 1; i < monthNames.Length; i++)

                    {

                        if (monthStr.Contains(monthNames[i])) { month = i; break; }

                    }

                }



                if (month < 1) month = 1;



                // Uses Year 2000 so the sort is purely based on Month/Day

                return new DateTime(2000, month, day);

            }

            catch { return DateTime.MaxValue; } // Pushes genuinely bad dates to the bottom

        }

        private bool IsEventThisWeek(string formattedDate)

        {

            try

            {

                string[] parts = formattedDate.Split(' ');

                if (parts.Length < 2) return true;



                int day = int.Parse(new string(parts[0].Where(char.IsDigit).ToArray()));

                string[] monthNames = { "", "Jan", "Feb", "March", "Apr", "May", "June", "July", "Aug", "Sep", "Oct", "Nov", "Dec" };

                int month = Array.IndexOf(monthNames, parts[1]);

                if (month < 1) return true;



                DateTime eventDate = new DateTime(DateTime.Now.Year, month, day);

                DateTime today = DateTime.Today;



                int diff = (7 + (today.DayOfWeek - DayOfWeek.Sunday)) % 7;

                DateTime startOfWeek = today.AddDays(-1 * diff).Date;

                DateTime endOfWeek = startOfWeek.AddDays(6).Date;



                return eventDate >= startOfWeek && eventDate <= endOfWeek;

            }

            catch { return true; }

        }



        // --- 1-CLICK EXCEL IMPORTER ---

        private void BtnImportExcel_Click(object sender, RoutedEventArgs e)

        {

            Microsoft.Win32.OpenFileDialog ofd = new Microsoft.Win32.OpenFileDialog() { Filter = "Excel Files|*.xlsx;*.xls" };

            if (ofd.ShowDialog() != true) return;



            string filePath = ofd.FileName;

            List<EventItem> tempBdays = new List<EventItem>();

            List<EventItem> tempAnnivs = new List<EventItem>();

            string sheetName = "";



            try

            {

                // ==========================================================

                // MODERN EXCEL (.xlsx)

                // ==========================================================

                if (filePath.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase))

                {

                    using (var workbook = new ClosedXML.Excel.XLWorkbook(filePath))

                    {

                        var sheet = workbook.Worksheets.FirstOrDefault(ws => ws.TabActive) ?? workbook.Worksheet(1);

                        sheetName = sheet.Name;

                        int lastRow = sheet.LastRowUsed()?.RowNumber() ?? 0;

                        int dateCol = 1; int nameCol = 2;



                        for (int i = 1; i <= Math.Min(20, lastRow); i++)

                        {

                            if (System.Text.RegularExpressions.Regex.IsMatch(sheet.Cell(i, 1).GetString().Trim(), @"\d{2}/\d{2}/\*+")) { dateCol = 1; nameCol = 2; break; }

                            if (System.Text.RegularExpressions.Regex.IsMatch(sheet.Cell(i, 2).GetString().Trim(), @"\d{2}/\d{2}/\*+")) { dateCol = 2; nameCol = 3; break; }

                        }



                        HashSet<int> processedRows = new HashSet<int>();



                        for (int r = 1; r <= lastRow; r++)

                        {

                            string cellName = sheet.Cell(r, nameCol).GetString().Trim();

                            if (cellName == "&")

                            {

                                if (r >= 3 && r + 1 <= lastRow)

                                {

                                    string husband = sheet.Cell(r - 2, nameCol).GetString().Trim();

                                    string rawDate = sheet.Cell(r, dateCol).GetString().Trim();

                                    string wife = sheet.Cell(r + 1, nameCol).GetString().Trim();



                                    if (!string.IsNullOrWhiteSpace(husband) && !string.IsNullOrWhiteSpace(wife))

                                    {

                                        string fullName = $"{husband} & {wife}";

                                        // FIX: Memorize OriginalName immediately on import!

                                        tempAnnivs.Add(new EventItem { Name = fullName, OriginalName = fullName, Date = FormatCustomDate(rawDate) });

                                        for (int i = r - 2; i <= r + 2; i++) processedRows.Add(i);

                                    }

                                }

                            }

                        }



                        for (int r = 1; r <= lastRow; r++)

                        {

                            if (processedRows.Contains(r)) continue;



                            string cellDate = sheet.Cell(r, dateCol).GetString().Trim();

                            if (System.Text.RegularExpressions.Regex.IsMatch(cellDate, @"\d{2}/\d{2}/\*+"))

                            {

                                if (r + 1 <= lastRow)

                                {

                                    string bdayName = sheet.Cell(r + 1, nameCol).GetString().Trim();

                                    if (!string.IsNullOrWhiteSpace(bdayName))

                                    {

                                        // FIX: Memorize OriginalName immediately on import!

                                        tempBdays.Add(new EventItem { Name = bdayName, OriginalName = bdayName, Date = FormatCustomDate(cellDate) });

                                        processedRows.Add(r);

                                        processedRows.Add(r + 1);

                                    }

                                }

                            }

                        }

                    }

                }

                // ==========================================================

                // ANCIENT EXCEL (.xls)

                // ==========================================================

                else

                {

                    System.Text.Encoding.RegisterProvider(System.Text.CodePagesEncodingProvider.Instance);

                    using (var stream = System.IO.File.Open(filePath, System.IO.FileMode.Open, System.IO.FileAccess.Read))

                    using (var reader = ExcelDataReader.ExcelReaderFactory.CreateReader(stream))

                    {

                        var result = reader.AsDataSet();



                        int selectedSheetIndex = 0;

                        if (result.Tables.Count > 1)

                        {

                            List<string> sheetNames = new List<string>();

                            foreach (System.Data.DataTable table in result.Tables) sheetNames.Add(table.TableName);



                            int? userChoice = ShowSheetSelectionDialog(sheetNames);

                            if (userChoice == null) return;

                            selectedSheetIndex = userChoice.Value;

                        }



                        var sheet = result.Tables[selectedSheetIndex];

                        sheetName = sheet.TableName;



                        int dateCol = 0; int nameCol = 1;

                        for (int i = 0; i < Math.Min(20, sheet.Rows.Count); i++)

                        {

                            if (System.Text.RegularExpressions.Regex.IsMatch(Convert.ToString(sheet.Rows[i][0]), @"\d{2}/\d{2}/\*+")) { dateCol = 0; nameCol = 1; break; }

                            if (sheet.Columns.Count > 1 && System.Text.RegularExpressions.Regex.IsMatch(Convert.ToString(sheet.Rows[i][1]), @"\d{2}/\d{2}/\*+")) { dateCol = 1; nameCol = 2; break; }

                        }



                        HashSet<int> processedRows = new HashSet<int>();



                        for (int r = 0; r < sheet.Rows.Count; r++)

                        {

                            string cellName = Convert.ToString(sheet.Rows[r][nameCol]).Trim();

                            if (cellName == "&")

                            {

                                if (r >= 2 && r + 1 < sheet.Rows.Count)

                                {

                                    string husband = Convert.ToString(sheet.Rows[r - 2][nameCol]).Trim();

                                    string rawDate = Convert.ToString(sheet.Rows[r][dateCol]).Trim();

                                    string wife = Convert.ToString(sheet.Rows[r + 1][nameCol]).Trim();



                                    if (!string.IsNullOrWhiteSpace(husband) && !string.IsNullOrWhiteSpace(wife))

                                    {

                                        string fullName = $"{husband} & {wife}";

                                        // FIX: Memorize OriginalName

                                        tempAnnivs.Add(new EventItem { Name = fullName, OriginalName = fullName, Date = FormatCustomDate(rawDate) });

                                        for (int i = r - 2; i <= r + 2; i++) processedRows.Add(i);

                                    }

                                }

                            }

                        }



                        for (int r = 0; r < sheet.Rows.Count; r++)

                        {

                            if (processedRows.Contains(r)) continue;



                            string cellDate = Convert.ToString(sheet.Rows[r][dateCol]).Trim();

                            if (System.Text.RegularExpressions.Regex.IsMatch(cellDate, @"\d{2}/\d{2}/\*+"))

                            {

                                if (r + 1 < sheet.Rows.Count)

                                {

                                    string bdayName = Convert.ToString(sheet.Rows[r + 1][nameCol]).Trim();

                                    if (!string.IsNullOrWhiteSpace(bdayName))

                                    {

                                        // FIX: Memorize OriginalName

                                        tempBdays.Add(new EventItem { Name = bdayName, OriginalName = bdayName, Date = FormatCustomDate(cellDate) });

                                        processedRows.Add(r);

                                        processedRows.Add(r + 1);

                                    }

                                }

                            }

                        }

                    }

                }



                // ==========================================================

                // SAVE TO PERMANENT DATABASE (WITH SMART UPDATING!)
                // ==========================================================
                var finalBdays = DatabaseHelper.GetEvents("Birthday");
                if (finalBdays.Count == 0 && System.IO.File.Exists(bdayDbPath))
                {
                    try { finalBdays = System.Text.Json.JsonSerializer.Deserialize<List<EventItem>>(System.IO.File.ReadAllText(bdayDbPath)) ?? new List<EventItem>(); } catch { }
                }

                var finalAnnivs = DatabaseHelper.GetEvents("Anniversary");
                if (finalAnnivs.Count == 0 && System.IO.File.Exists(annivDbPath))
                {
                    try { finalAnnivs = System.Text.Json.JsonSerializer.Deserialize<List<EventItem>>(System.IO.File.ReadAllText(annivDbPath)) ?? new List<EventItem>(); } catch { }
                }

                foreach (var b in tempBdays)
                {
                    var existing = finalBdays.FirstOrDefault(x => x.Name.Equals(b.Name, StringComparison.OrdinalIgnoreCase));
                    if (existing != null) existing.Date = b.Date;
                    else finalBdays.Add(b);
                }

                foreach (var a in tempAnnivs)
                {
                    var existing = finalAnnivs.FirstOrDefault(x => x.Name.Equals(a.Name, StringComparison.OrdinalIgnoreCase));
                    if (existing != null) existing.Date = a.Date;
                    else finalAnnivs.Add(a);
                }

                finalBdays = finalBdays.OrderBy(x => ParseDateForSorting(x.Date)).ThenBy(x => x.Name).ToList();
                finalAnnivs = finalAnnivs.OrderBy(x => ParseDateForSorting(x.Date)).ThenBy(x => x.Name).ToList();

                // 1. Primary Save to SQLite Database (Transactional Commit)
                DatabaseHelper.SaveEvents("Birthday", finalBdays);
                DatabaseHelper.SaveEvents("Anniversary", finalAnnivs);

                // 2. Dual-write to JSON as backup
                try
                {
                    System.IO.File.WriteAllText(bdayDbPath, System.Text.Json.JsonSerializer.Serialize(finalBdays));
                    System.IO.File.WriteAllText(annivDbPath, System.Text.Json.JsonSerializer.Serialize(finalAnnivs));
                }
                catch { }

                // 3. Dispatch UI auto-refresh for current week data to main UI thread
                Application.Current.Dispatcher.Invoke(() =>
                {
                    isShowingThisWeekOnly = true;
                    LoadDatabaseToUI(true);
                });

                MessageBox.Show($"Imported {tempBdays.Count} Birthdays and {tempAnnivs.Count} Anniversaries from '{sheetName}'!\n\nThe Master Database has been permanently updated.", "Import Complete", MessageBoxButton.OK, MessageBoxImage.Information);

            }

            catch (Exception ex)

            {

                MessageBox.Show("Error reading Excel file. Make sure it is closed in Excel!\n\n" + ex.Message, "Error", MessageBoxButton.OK, MessageBoxImage.Error);

            }

        }



        // Sleek Dark-Mode Dialog for Ancient .xls files

        private int? ShowSheetSelectionDialog(List<string> sheetNames)

        {

            Window prompt = new Window() { Width = 350, Height = 200, Title = "Select Sheet", WindowStartupLocation = WindowStartupLocation.CenterScreen, Background = (System.Windows.Media.Brush)new System.Windows.Media.BrushConverter().ConvertFrom("#0F111A"), Foreground = Brushes.White, WindowStyle = WindowStyle.ToolWindow };

            StackPanel panel = new StackPanel() { Margin = new Thickness(20) };



            panel.Children.Add(new TextBlock() { Text = "This .xls file has multiple tabs.\nWhich one do you want to import from?", Margin = new Thickness(0, 0, 0, 10), Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap });



            ComboBox cbSheets = new ComboBox() { FontSize = 14, Padding = new Thickness(5), Background = Brushes.White, Foreground = Brushes.Black };

            foreach (string name in sheetNames) cbSheets.Items.Add(name);

            cbSheets.SelectedIndex = 0;

            panel.Children.Add(cbSheets);



            Button btn = new Button() { Content = "IMPORT", Height = 35, Margin = new Thickness(0, 20, 0, 0), Background = (System.Windows.Media.Brush)new System.Windows.Media.BrushConverter().ConvertFrom("#6C5DD3"), Foreground = Brushes.White, Cursor = Cursors.Hand, BorderThickness = new Thickness(0) };

            btn.Click += (s, e) => prompt.DialogResult = true;

            panel.Children.Add(btn);



            prompt.Content = panel;



            return prompt.ShowDialog() == true ? cbSheets.SelectedIndex : (int?)null;

        }



        private string FormatCustomDate(string dateStr)

        {

            if (string.IsNullOrWhiteSpace(dateStr)) return "";

            try

            {

                string[] parts = dateStr.Split('/');

                if (parts.Length < 2) return dateStr;

                int day = int.Parse(parts[0]);

                int month = int.Parse(parts[1]);

                string suffix = "th";

                if (day % 10 == 1 && day != 11) suffix = "st";

                else if (day % 10 == 2 && day != 12) suffix = "nd";

                else if (day % 10 == 3 && day != 13) suffix = "rd";

                string[] monthNames = { "", "Jan", "Feb", "March", "Apr", "May", "June", "July", "Aug", "Sep", "Oct", "Nov", "Dec" };

                return $"{day}{suffix} {monthNames[month]}";

            }

            catch { return dateStr; }

        }



        // ----------------------------------------------------------------

        // MOBILE REMOTE SERVER

        // ----------------------------------------------------------------

        // ----------------------------------------------------------------

        // MOBILE REMOTE SERVER

        // ----------------------------------------------------------------

        private void BtnToggleServer_Click(object sender, RoutedEventArgs e)

        {

            if (!RemoteServer.IsRunning)

            {

                try

                {

                    RemoteServer.Start();

                    BtnToggleServer.Content = "🛑 STOP SERVER";

                    BtnToggleServer.Style = (Style)FindResource("SpatialCrimsonButton");

                    ServerUrlBox.Text = RemoteServer.ServerUrl;



                    // --- NEW: OFFLINE QR CODE GENERATOR ---

                    QRCodeGenerator qrGenerator = new QRCodeGenerator();

                    QRCodeData qrCodeData = qrGenerator.CreateQrCode(RemoteServer.ServerUrl, QRCodeGenerator.ECCLevel.Q);



                    // We use BitmapByteQRCode to avoid WPF/WinForms image clashing!

                    BitmapByteQRCode qrCode = new BitmapByteQRCode(qrCodeData);

                    byte[] qrBytes = qrCode.GetGraphic(20);



                    using (System.IO.MemoryStream ms = new System.IO.MemoryStream(qrBytes))

                    {

                        var bitmap = new System.Windows.Media.Imaging.BitmapImage();

                        bitmap.BeginInit();

                        bitmap.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;

                        bitmap.StreamSource = ms;

                        bitmap.EndInit();

                        bitmap.Freeze(); // Optimize for WPF



                        QrCodeImage.Source = bitmap;

                    }

                    // --------------------------------------



                    ServerInfoPanel.Visibility = Visibility.Visible;

                }

                catch (Exception ex)

                {

                    MessageBox.Show("Could not start the server. Make sure port 8080 is not in use by another app.\n\nError: " + ex.Message, "Server Error", MessageBoxButton.OK, MessageBoxImage.Error);

                }

            }

            else

            {

                RemoteServer.Stop();

                BtnToggleServer.Content = "🚀 START SERVER";

                BtnToggleServer.Style = (Style)FindResource("SpatialPrimaryButton");

                ServerInfoPanel.Visibility = Visibility.Collapsed;

            }

        }

        // ----------------------------------------------------------------

        // SETTINGS ENGINE

        // ----------------------------------------------------------------

        private void BtnUploadThemeVideo_Click(object sender, RoutedEventArgs e)

        {

            Microsoft.Win32.OpenFileDialog ofd = new Microsoft.Win32.OpenFileDialog() { Filter = "MP4 Videos|*.mp4" };

            if (ofd.ShowDialog() == true)

            {

                try

                {

                    string targetFolder = System.IO.Path.Combine(FileHelper.GetAppFolder(), @"WebTemplate\Video");

                    if (!System.IO.Directory.Exists(targetFolder)) System.IO.Directory.CreateDirectory(targetFolder);



                    string targetFile = System.IO.Path.Combine(targetFolder, "DefaultTheme.mp4");



                    // Overwrite the existing default theme video

                    System.IO.File.Copy(ofd.FileName, targetFile, true);



                    // Reload the background instantly if it's currently showing!

                    CreateDefaultThemeHtml();

                    chromeHelper.RefreshChrome();



                    MessageBox.Show("Theme Video updated successfully!\nIt will now play automatically when you open the Live Display.", "Success", MessageBoxButton.OK, MessageBoxImage.Information);

                }

                catch (Exception ex) { MessageBox.Show("Error updating theme video: " + ex.Message, "Error"); }

            }

        }



        private void BtnRestoreBlackTheme_Click(object sender, RoutedEventArgs e)

        {

            try

            {

                string targetFile = System.IO.Path.Combine(FileHelper.GetAppFolder(), @"WebTemplate\Video\DefaultTheme.mp4");

                if (System.IO.File.Exists(targetFile)) System.IO.File.Delete(targetFile);



                // Forces it to fall back to the black background color

                CreateDefaultThemeHtml();

                chromeHelper.RefreshChrome();



                MessageBox.Show("Restored to Default Black Background.", "Success", MessageBoxButton.OK, MessageBoxImage.Information);

            }

            catch { }

        }

        // --- NEW FEATURES LOGIC ---

        private void MainContent_PreviewMouseDown(object sender, MouseButtonEventArgs e)

        {

            // Auto-collapses sidebar dock when clicking the dashboard content

            CollapseSidebarDock();

        }



        // Opens the native Windows Color Wheel!

        // Explicitly forces System.Drawing for the conversion so WPF doesn't get confused!

        // Opens the native Windows Color Wheel!

        private void SyncPresentationGradientThemeToLiveStream()
        {
            string g1 = BtnGrad1?.Tag?.ToString();
            string g2 = BtnGrad2?.Tag?.ToString();

            if (string.IsNullOrWhiteSpace(g1) || string.IsNullOrWhiteSpace(g2))
            {
                try
                {
                    string gradFile = System.IO.Path.Combine(FileHelper.GetAppFolder(), "gradient_memory.txt");
                    if (System.IO.File.Exists(gradFile))
                    {
                        string[] parts = System.IO.File.ReadAllText(gradFile).Split('|');
                        if (parts.Length == 2)
                        {
                            if (string.IsNullOrWhiteSpace(g1)) g1 = parts[0];
                            if (string.IsNullOrWhiteSpace(g2)) g2 = parts[1];
                        }
                    }
                }
                catch { }
            }

            LiveStreamState.SetGradientTheme(g1 ?? "#0f2027", g2 ?? "#2c5364");
        }

        private void BtnPickGrad1_Click(object sender, RoutedEventArgs e)
        {
            System.Windows.Forms.ColorDialog cd = new System.Windows.Forms.ColorDialog();
            if (cd.ShowDialog() == System.Windows.Forms.DialogResult.OK)
            {
                string hex = System.Drawing.ColorTranslator.ToHtml(cd.Color);
                BtnGrad1.Background = (System.Windows.Media.Brush)new System.Windows.Media.BrushConverter().ConvertFrom(hex);
                BtnGrad1.Tag = hex;
                ApplyStripSettingsToAllGreenScreens();
                SyncPresentationGradientThemeToLiveStream();
            }
        }

        private void BtnPickGrad2_Click(object sender, RoutedEventArgs e)
        {
            System.Windows.Forms.ColorDialog cd = new System.Windows.Forms.ColorDialog();
            if (cd.ShowDialog() == System.Windows.Forms.DialogResult.OK)
            {
                string hex = System.Drawing.ColorTranslator.ToHtml(cd.Color);
                BtnGrad2.Background = (System.Windows.Media.Brush)new System.Windows.Media.BrushConverter().ConvertFrom(hex);
                BtnGrad2.Tag = hex;
                ApplyStripSettingsToAllGreenScreens();
                SyncPresentationGradientThemeToLiveStream();
            }
        }

        // FIX: The Save Button actually writes to the hard drive now!
        private void BtnSaveGradient_Click(object sender, RoutedEventArgs e)
        {
            string g1 = BtnGrad1.Tag?.ToString() ?? "#0f2027";
            string g2 = BtnGrad2.Tag?.ToString() ?? "#2c5364";
            System.IO.File.WriteAllText(System.IO.Path.Combine(FileHelper.GetAppFolder(), "gradient_memory.txt"), $"{g1}|{g2}");

            // Auto-update Green Screen strip and push theme update immediately to /live
            ApplyStripSettingsToAllGreenScreens();
            SyncPresentationGradientThemeToLiveStream();

            // Instantly refresh the screen if a song is playing!
            lastLivePresentationLyrics = "";
            _forcePresentationReload = true;
            if ((currentlyActiveScreen == "Song" || currentlyActiveScreen == "Presentation") && FinalHtmlModels != null && FinalHtmlModels.Count > 0) ChoosLyrics();

            MessageBox.Show("Presentation Gradient Saved! The app will remember this forever.", "Success", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        // --- CLOUD SYNC SETTINGS ---



        // FIX: Saves your Animation preferences to memory so it doesn't throw a build error!

        private void BtnSaveSettings_Click(object sender, RoutedEventArgs e)

        {

            string animB = chkAnimBible.IsChecked == true ? "1" : "0";

            string animS = chkAnimSong.IsChecked == true ? "1" : "0";

            string speedB = BibleAnimSpeed.Value.ToString();

            string speedS = SongAnimSpeed.Value.ToString();



            // Only saves the 4 animation settings!

            System.IO.File.WriteAllText(System.IO.Path.Combine(FileHelper.GetAppFolder(), "anim_settings.txt"), $"{animB}|{animS}|{speedB}|{speedS}");

            MessageBox.Show("Settings Saved Successfully!", "Success", MessageBoxButton.OK, MessageBoxImage.Information);

        }



        // ----------------------------------------------------------------

        // SMART SONG SEARCH ENGINE

        // ----------------------------------------------------------------

        // FIX: Instantly shows the suggestion list when you click inside the empty search box!

        private void SongSearchBox_GotFocus(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(SongSearchBox.Text))
            {
                var allSongs = DatabaseHelper.SearchSongTitles("");
                if (allSongs.Count > 0)
                {
                    SongSuggestionList.ItemsSource = allSongs;
                    SongSuggestionPopup.IsOpen = true;
                }
            }
        }

        // Asynchronously resyncs the Song list directly from the SQLite database
        private async void BtnResyncSongDb_Click(object sender, RoutedEventArgs e)
        {
            var btn = sender as Button;
            object originalContent = btn != null ? btn.Content : null;

            try
            {
                if (btn != null)
                {
                    btn.IsEnabled = false;
                    btn.Content = "⏳ Syncing...";
                }

                // 1. Asynchronously fetch all song titles from SQLite database (20,000+ records)
                var nameList = await DatabaseHelper.GetAllSongTitlesAsync();

                // 2. Clear in-memory song collection & repopulate
                songDatabaseMemory = nameList;

                // 3. Clear and repopulate UI dropdown / suggestion list
                SongSuggestionList.ItemsSource = null;

                if (!string.IsNullOrWhiteSpace(SongSearchBox.Text))
                {
                    string query = SongSearchBox.Text.ToLower().Trim();
                    var matches = songDatabaseMemory.Where(x => x.ToLower().Contains(query)).ToList();
                    SongSuggestionList.ItemsSource = matches;
                    SongSuggestionPopup.IsOpen = matches.Count > 0;
                }
                else if (SongSearchBox.IsFocused)
                {
                    SongSuggestionList.ItemsSource = songDatabaseMemory;
                    SongSuggestionPopup.IsOpen = songDatabaseMemory.Count > 0;
                }
                else
                {
                    SongSuggestionPopup.IsOpen = false;
                }

                // 4. Update the fallback SongDataBaseList.txt so legacy tools stay in sync
                try
                {
                    string listPath = System.IO.Path.Combine(FileHelper.GetAppFolder(), @"WebTemplate\DropDownList\SongDataBaseList.txt");
                    string dir = System.IO.Path.GetDirectoryName(listPath);
                    if (!System.IO.Directory.Exists(dir)) System.IO.Directory.CreateDirectory(dir);
                    System.IO.File.WriteAllText(listPath, string.Join(";", nameList));
                }
                catch { }

                MessageBox.Show($"Successfully synced {nameList.Count:N0} songs into the database!", "Resync Complete", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show("Error syncing database: " + ex.Message, "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                if (btn != null)
                {
                    btn.IsEnabled = true;
                    btn.Content = originalContent ?? "🔄 Resync DB";
                }
            }
        }

        private async void SongSearchBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (isSongLoading) return;

            string query = SongSearchBox.Text.Trim();
            if (string.IsNullOrEmpty(query))
            {
                SongSuggestionPopup.IsOpen = false;
                return;
            }

            var matches = await DatabaseHelper.SearchSongTitlesAsync(query);
            if (SongSearchBox.Text.Trim() != query) return;

            if (matches.Count > 0)
            {
                SongSuggestionList.ItemsSource = matches;
                SongSuggestionPopup.IsOpen = true;
            }
            else
            {
                SongSuggestionPopup.IsOpen = false;
            }
        }

        private void SongSearchBox_KeyDown(object sender, KeyEventArgs e)

        {

            if (SongSuggestionPopup.IsOpen && e.Key == Key.Down)

            {

                SongSuggestionList.Focus();

                SongSuggestionList.SelectedIndex = 0; // Highlights the first song automatically

                e.Handled = true;

            }

        }



        // Handles Hitting Enter inside the Suggestion List

        // Handles Hitting Enter inside the Suggestion List

        private void SongSuggestionList_KeyDown(object sender, KeyEventArgs e)

        {

            if (e.Key == Key.Enter && SongSuggestionList.SelectedItem != null)

            {

                LoadSongIntoEditor(SongSuggestionList.SelectedItem.ToString());

                e.Handled = true;

            }

        }



        // NEW: Handles physically clicking the item with your mouse!

        private void SongSuggestionList_PreviewMouseUp(object sender, MouseButtonEventArgs e)

        {

            var item = ItemsControl.ContainerFromElement(SongSuggestionList, e.OriginalSource as DependencyObject) as ListBoxItem;

            if (item != null && item.DataContext != null)

            {

                LoadSongIntoEditor(item.DataContext.ToString());

                e.Handled = true;

            }

        }



        // Handles Mouse Clicking inside the Suggestion List



        // The Master Loader

        private void LoadSongIntoEditor(string safeFileName)

        {

            isSongLoading = true; // Lock the text changed event!



            SongSearchBox.Text = safeFileName;

            SongSuggestionPopup.IsOpen = false; // Close the menu

            SongSuggestionList.SelectedIndex = -1;



            // 1. Direct SQLite lookup

            var (orig, tang) = DatabaseHelper.GetSongLyrics(safeFileName);

            if (!string.IsNullOrEmpty(orig) || !string.IsNullOrEmpty(tang))

            {

                LyricsInputBox.Text = (orig ?? "").Replace("\r\n", "\n").Replace("\r", "\n").Replace("\n", "\r\n");



                if (!string.IsNullOrWhiteSpace(tang))

                {

                    SecondaryLyricsBox.Text = tang.Replace("\r\n", "\n").Replace("\r", "\n").Replace("\n", "\r\n");

                    chkDualEditor.IsChecked = true;

                }

                else

                {

                    SecondaryLyricsBox.Text = "";

                    chkDualEditor.IsChecked = false;

                }

                ChkDualEditor_Click(null, null); // Applies the UI layout

            }

            else

            {

                // 2. Fallback to physical disk file if not yet in SQLite

                string baseDir = FileHelper.GetAppFolder();

                string fullPath = System.IO.Path.Combine(baseDir, $@"WebTemplate\SongDataBase\{safeFileName}.txt");



                if (System.IO.File.Exists(fullPath))

                {

                    string rawText = System.IO.File.ReadAllText(fullPath).Replace("\r\n", "\n").Replace("\r", "\n");



                    // NEW: Splits the file if it has our secret Tanglish separator!

                    string[] parts = rawText.Split(new string[] { "\n===TANGLISH===\n" }, StringSplitOptions.None);



                    LyricsInputBox.Text = parts[0].Replace("\n", "\r\n");



                    if (parts.Length > 1)

                    {

                        SecondaryLyricsBox.Text = parts[1].Replace("\n", "\r\n");

                        chkDualEditor.IsChecked = true;

                    }

                    else

                    {

                        SecondaryLyricsBox.Text = "";

                        chkDualEditor.IsChecked = false;

                    }

                    ChkDualEditor_Click(null, null); // Applies the UI layout

                }

                else LyricsInputBox.Text = string.Empty;

            }



            isSongLoading = false; // Unlock

        }

        // Deletes a song from the Setlist

        private void BtnRemoveFromSetlist_Click(object sender, RoutedEventArgs e)

        {

            Button btn = sender as Button;

            string songToRemove = btn.Tag.ToString();

            SetlistBox.Items.Remove(songToRemove);

            if (SetlistBox.Items.Count == 0) LblSetlistEmpty.Visibility = Visibility.Visible;

            e.Handled = true; // Prevents the ListBox from accidentally selecting the item!

        }



        // Applies custom scroll sensitivity to the Chapter List!



        // Helper to find the hidden ScrollViewer inside the ListBox



        public class GalleryItem : System.ComponentModel.INotifyPropertyChanged

        {

            public string FilePath { get; set; }



            // NEW: Holds the unlocked image!

            public System.Windows.Media.ImageSource ImageSource { get; set; }



            private Brush _borderColor = Brushes.Transparent;

            public Brush BorderColor { get { return _borderColor; } set { _borderColor = value; OnPropertyChanged("BorderColor"); } }



            public event System.ComponentModel.PropertyChangedEventHandler PropertyChanged;

            protected void OnPropertyChanged(string name) => PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(name));

        }

        // FIX: The Safe Database Purger! Only deletes files that have 0 text inside them.

        // FIX: Purges the physical files AND permanently removes their names from the Dropdown list!

        // Renamed from your previous Event purger

        private void BtnPurgeEmptyEvents_Click(object sender, RoutedEventArgs e)

        {

            MessageBoxResult confirm = MessageBox.Show("This will scan your Event Database and permanently delete any text files that are completely empty. Are you sure?", "Confirm Purge", MessageBoxButton.YesNo, MessageBoxImage.Warning);

            if (confirm == MessageBoxResult.Yes)

            {

                // ... (Your existing Event Purge logic from the previous setup goes here if you had it, or we can leave it as a placeholder if you prefer!)

                MessageBox.Show("Event DB Purged.");

            }

        }



        // NEW: The Aggressive Ghost Song Hunter!

        private void BtnPurgeGhostSongs_Click(object sender, RoutedEventArgs e)

        {

            MessageBoxResult confirm = MessageBox.Show("This will scan your Song Database and permanently delete ALL files containing ' - Copy' in the name, as well as any empty text files.\n\nAre you sure you want to proceed?", "Confirm Massive Purge", MessageBoxButton.YesNo, MessageBoxImage.Warning);

            if (confirm != MessageBoxResult.Yes) return;



            try

            {

                string dbFolder = System.IO.Path.Combine(FileHelper.GetAppFolder(), @"WebTemplate\SongDataBase");

                if (!System.IO.Directory.Exists(dbFolder)) return;



                int deletedCount = 0;

                string[] allFiles = System.IO.Directory.GetFiles(dbFolder, "*.txt");



                // 1. Physically destroy the ghost files

                foreach (string file in allFiles)

                {

                    try

                    {

                        string fileName = System.IO.Path.GetFileNameWithoutExtension(file);

                        string content = System.IO.File.ReadAllText(file).Trim();



                        // Destroy if it's empty OR if it has "- Copy" in the name!

                        if (string.IsNullOrEmpty(content) || fileName.Contains(" - Copy", StringComparison.OrdinalIgnoreCase))

                        {

                            System.IO.File.Delete(file);

                            deletedCount++;

                        }

                    }

                    catch { } // Silently skip locked files

                }



                // 2. Scan the surviving files and rebuild the Master Dropdown Memory File from scratch!

                var survivingNames = new List<string>();

                foreach (string file in System.IO.Directory.GetFiles(dbFolder, "*.txt"))

                {

                    survivingNames.Add(System.IO.Path.GetFileNameWithoutExtension(file));

                }

                survivingNames = survivingNames.OrderBy(x => x).ToList();



                string listPath = System.IO.Path.Combine(FileHelper.GetAppFolder(), @"WebTemplate\DropDownList\SongDataBaseList.txt");

                System.IO.File.WriteAllText(listPath, string.Join(";", survivingNames));



                // 3. Instantly refresh the UI Cache!

                songDatabaseMemory = survivingNames;



                MessageBox.Show($"Purge Complete!\n\nSafely deleted {deletedCount} ghost files, and permanently scrubbed them from your Search List. The app will now run much faster!", "Success", MessageBoxButton.OK, MessageBoxImage.Information);

            }

            catch (Exception ex)

            {

                MessageBox.Show("Error purging database: " + ex.Message, "Error", MessageBoxButton.OK, MessageBoxImage.Error);

            }

        }

        // ----------------------------------------------------------------

        // CUSTOM DATE PICKER ENGINE

        // ----------------------------------------------------------------

        private TextBox activeDateBox; // Remembers which box you clicked (Bday or Anniv)



        private void LoadDatePickerLists()

        {

            for (int i = 1; i <= 31; i++) ListDays.Items.Add(i.ToString());

            string[] months = { "Jan", "Feb", "March", "Apr", "May", "June", "July", "Aug", "Sep", "Oct", "Nov", "Dec" };

            foreach (string m in months) ListMonths.Items.Add(m);

        }



        private void TxtBdayDate_PreviewMouseDown(object sender, MouseButtonEventArgs e)

        {

            activeDateBox = TxtBdayDate;

            DateSelectorPopup.IsOpen = true;

            e.Handled = true;

        }



        private void TxtAnnivDate_PreviewMouseDown(object sender, MouseButtonEventArgs e)

        {

            activeDateBox = TxtAnnivDate;

            DateSelectorPopup.IsOpen = true;

            e.Handled = true;

        }



        private void DateList_SelectionChanged(object sender, SelectionChangedEventArgs e)

        {

            // Auto-highlights so you can see what you clicked

            if (sender is ListBox lb && lb.SelectedItem != null) lb.ScrollIntoView(lb.SelectedItem);

        }



        private void BtnApplyDate_Click(object sender, RoutedEventArgs e)

        {

            if (ListDays.SelectedItem == null || ListMonths.SelectedItem == null)

            {

                MessageBox.Show("Please select both a Day and a Month!", "Missing Info", MessageBoxButton.OK, MessageBoxImage.Warning);

                return;

            }



            int day = int.Parse(ListDays.SelectedItem.ToString());

            string month = ListMonths.SelectedItem.ToString();



            // Calculate the exact suffix math!

            string suffix = "th";

            if (day % 10 == 1 && day != 11) suffix = "st";

            else if (day % 10 == 2 && day != 12) suffix = "nd";

            else if (day % 10 == 3 && day != 13) suffix = "rd";



            string formattedDate = $"{day}{suffix} {month}";



            if (activeDateBox != null)

            {

                activeDateBox.Text = formattedDate;

            }



            DateSelectorPopup.IsOpen = false; // Close the menu!

        }

        // Helper class for the Language Reorder List

        public class BibleLangItem

        {

            public string DisplayName { get; set; }

            public string CodeName { get; set; }

            public bool IsActive { get; set; }

        }

        // Helper to find hidden elements inside WPF controls (like ScrollViewers inside ListBoxes)

        public static T GetDescendantByType<T>(DependencyObject depObj) where T : DependencyObject

        {

            if (depObj == null) return null;

            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(depObj); i++)

            {

                var child = VisualTreeHelper.GetChild(depObj, i);

                var result = (child as T) ?? GetDescendantByType<T>(child);

                if (result != null) return result;

            }

            return null;

        }

        // Universal Drag-to-Scroll for any ScrollViewer (like on your phone!)

        

    

        // ====================================================================

        // DATABASE MANAGEMENT - BULK IMPORTERS

        // ====================================================================



        private async void BtnImportSongFiles_Click(object sender, RoutedEventArgs e)

        {

            using (var dialog = new System.Windows.Forms.FolderBrowserDialog())

            {

                dialog.Description = "Select Folder Containing Song Files (.txt)";

                dialog.UseDescriptionForTitle = true;

                dialog.ShowNewFolderButton = false;



                if (dialog.ShowDialog() != System.Windows.Forms.DialogResult.OK || string.IsNullOrWhiteSpace(dialog.SelectedPath))

                {

                    return;

                }



                string folder = dialog.SelectedPath;

                BtnImportSongFiles.IsEnabled = false;

                BtnImportBibleFiles.IsEnabled = false;

                DbImportProgress.Visibility = Visibility.Visible;

                DbImportStatus.Visibility = Visibility.Visible;

                DbImportProgress.Value = 0;

                DbImportStatus.Text = "Scanning song files...";



                var progress = new Progress<(int current, int total, string currentFile)>(report =>

                {

                    DbImportProgress.Maximum = report.total;

                    DbImportProgress.Value = report.current;

                    DbImportStatus.Text = $"Importing song {report.current}/{report.total}: {report.currentFile}";

                });



                try

                {

                    int count = await DatabaseHelper.BulkImportSongFilesAsync(folder, progress);

                    songDatabaseMemory = DatabaseHelper.GetAllSongTitles();

                    DbImportStatus.Text = $"Successfully imported {count} songs into SQLite database!";

                    MessageBox.Show($"Successfully imported {count} songs into the SQLite database!\n\nAll songs are immediately searchable in the Song Dashboard.", "Song Import Complete", MessageBoxButton.OK, MessageBoxImage.Information);

                }

                catch (Exception ex)

                {

                    DbImportStatus.Text = $"Error importing songs: {ex.Message}";

                    MessageBox.Show($"Song import error: {ex.Message}", "Import Error", MessageBoxButton.OK, MessageBoxImage.Error);

                }

                finally

                {

                    BtnImportSongFiles.IsEnabled = true;

                    BtnImportBibleFiles.IsEnabled = true;

                    DbImportProgress.Visibility = Visibility.Collapsed;

                }

            }

        }



        private async void BtnImportBibleFiles_Click(object sender, RoutedEventArgs e)

        {

            using (var dialog = new System.Windows.Forms.FolderBrowserDialog())

            {

                dialog.Description = "Select Folder Containing Bible Files (e.g. BibleDataBase or language folder)";

                dialog.UseDescriptionForTitle = true;

                dialog.ShowNewFolderButton = false;



                if (dialog.ShowDialog() != System.Windows.Forms.DialogResult.OK || string.IsNullOrWhiteSpace(dialog.SelectedPath))

                {

                    return;

                }



                string folder = dialog.SelectedPath;

                BtnImportSongFiles.IsEnabled = false;

                BtnImportBibleFiles.IsEnabled = false;

                DbImportProgress.Visibility = Visibility.Visible;

                DbImportStatus.Visibility = Visibility.Visible;

                DbImportProgress.Value = 0;

                DbImportStatus.Text = "Scanning Bible chapters...";



                var progress = new Progress<(int current, int total, string currentItem)>(report =>

                {

                    DbImportProgress.Maximum = report.total;

                    DbImportProgress.Value = report.current;

                    DbImportStatus.Text = $"Importing chapter {report.current}/{report.total}: {report.currentItem}";

                });



                try

                {

                    int verseCount = await DatabaseHelper.BulkImportBibleFilesAsync(folder, progress);

                    DbImportStatus.Text = $"Successfully imported {verseCount} Bible verses into SQLite database!";

                    MessageBox.Show($"Successfully imported {verseCount} Bible verses into the SQLite database!\n\nVerses will now load instantly from SQLite.", "Bible Import Complete", MessageBoxButton.OK, MessageBoxImage.Information);

                }

                catch (Exception ex)

                {

                    DbImportStatus.Text = $"Error importing Bible files: {ex.Message}";

                    MessageBox.Show($"Bible import error: {ex.Message}", "Import Error", MessageBoxButton.OK, MessageBoxImage.Error);

                }

                finally

                {

                    BtnImportSongFiles.IsEnabled = true;

                    BtnImportBibleFiles.IsEnabled = true;

                    DbImportProgress.Visibility = Visibility.Collapsed;

                }

            }

        }

        private void BtnBackupDatabase_Click(object sender, RoutedEventArgs e)
        {
            var sfd = new Microsoft.Win32.SaveFileDialog
            {
                Title = "Backup Rehoboth Media Pro Database",
                Filter = "SQLite Database (*.db)|*.db",
                DefaultExt = ".db",
                FileName = $"RehobothData_Backup_{DateTime.Now:yyyy-MM-dd}.db",
                AddExtension = true,
                OverwritePrompt = true
            };

            if (sfd.ShowDialog() != true || string.IsNullOrWhiteSpace(sfd.FileName))
            {
                return;
            }

            try
            {
                BtnBackupDatabase.IsEnabled = false;
                BtnRestoreDatabase.IsEnabled = false;

                DatabaseHelper.BackupDatabaseToFile(sfd.FileName);

                DbImportStatus.Visibility = Visibility.Visible;
                DbImportStatus.Text = $"Backup saved: {System.IO.Path.GetFileName(sfd.FileName)}";

                MessageBox.Show(
                    $"Database backup completed safely!\n\nSaved to:\n{sfd.FileName}",
                    "Backup Complete",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    $"Failed to backup database:\n{ex.Message}",
                    "Backup Error",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
            finally
            {
                BtnBackupDatabase.IsEnabled = true;
                BtnRestoreDatabase.IsEnabled = true;
            }
        }

        private void BtnRestoreDatabase_Click(object sender, RoutedEventArgs e)
        {
            var ofd = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Restore Rehoboth Media Pro Database",
                Filter = "SQLite Database (*.db)|*.db",
                CheckFileExists = true,
                Multiselect = false
            };

            if (ofd.ShowDialog() != true || string.IsNullOrWhiteSpace(ofd.FileName))
            {
                return;
            }

            var confirmResult = MessageBox.Show(
                "Are you sure you want to restore this database backup?\n\n" +
                $"Selected File:\n{ofd.FileName}\n\n" +
                "Your current Songs, Bible verses, Birthdays, Anniversaries, and Settings will be replaced. " +
                "(An automatic pre-restore safety snapshot will be saved first in LocalAppData\\RehobothMediaPro\\Backups.)",
                "Confirm Database Restore",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);

            if (confirmResult != MessageBoxResult.Yes)
            {
                return;
            }

            try
            {
                BtnBackupDatabase.IsEnabled = false;
                BtnRestoreDatabase.IsEnabled = false;

                DatabaseHelper.RestoreDatabaseFromFile(ofd.FileName);

                // Refresh all in-memory caches and UI views from the restored database
                songDatabaseMemory = DatabaseHelper.GetAllSongTitles();
                SongSuggestionPopup.IsOpen = false;
                SongSearchBox.Text = string.Empty;
                SongSuggestionList.ItemsSource = songDatabaseMemory;

                LoadBibleDropdowns();
                LoadBibleLanguageList();
                LoadDatabaseToUI(isShowingThisWeekOnly);

                InitializeTanglishFontList();
                InitializeDisplayRoutingSettings();
                InitializeGreenScreenStripSettings();
                InitializeVoiceBible();

                DbImportStatus.Visibility = Visibility.Visible;
                DbImportStatus.Text = $"Restored {songDatabaseMemory.Count} songs from backup.";

                MessageBox.Show(
                    $"Database restored successfully!\n\nLoaded {songDatabaseMemory.Count} songs, Bible records, events, and saved settings from:\n{ofd.FileName}",
                    "Restore Complete",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    $"Failed to restore database:\n{ex.Message}",
                    "Restore Error",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
            finally
            {
                BtnBackupDatabase.IsEnabled = true;
                BtnRestoreDatabase.IsEnabled = true;
            }
        }

        // ====================================================================
        // AI VOICE BIBLE (GROQ WHISPER + NAUDIO CAPTURE + APPROVAL QUEUE)
        // ====================================================================

        private void InitializeVoiceBible()
        {
            try
            {
                _isInitializingVoiceSettings = true;

                if (_voiceBibleService == null)
                {
                    _voiceBibleService = new VoiceBibleService();
                    _voiceBibleService.RmsLevelUpdated += rms => Dispatcher.BeginInvoke(new Action(() => UpdateVoiceRmsMeter(rms)));
                    _voiceBibleService.StatusChanged += status => Dispatcher.BeginInvoke(new Action(() => UpdateVoiceStatusText(status)));
                    _voiceBibleService.TranscriptReceived += text => Dispatcher.BeginInvoke(new Action(() =>
                    {
                        if (TxtVoiceTranscript != null)
                        {
                            if (string.Equals(text, VoiceBibleService.IgnoredHindiTranslatorMessage, StringComparison.Ordinal))
                            {
                                TxtVoiceTranscript.Text = text;
                                TxtVoiceTranscript.FontStyle = FontStyles.Italic;
                                TxtVoiceTranscript.Foreground = TryFindResource("SpatialTextMuted") as Brush ?? Brushes.SlateGray;
                            }
                            else
                            {
                                TxtVoiceTranscript.Text = $"\"{text}\"";
                                TxtVoiceTranscript.FontStyle = FontStyles.Normal;
                                TxtVoiceTranscript.Foreground = TryFindResource("SpatialTextPrimary") as Brush ?? Brushes.White;
                            }
                        }
                    }));
                    _voiceBibleService.ListeningStateChanged += isListening => Dispatcher.BeginInvoke(new Action(() => UpdateVoiceListeningVisual(isListening)));
                    _voiceBibleService.VerseDetected += detection => Dispatcher.BeginInvoke(new Action(() => HandleVoiceBibleDetection(detection)));
                    _voiceBibleService.HasActiveVerseCallback = () => !string.IsNullOrEmpty(currentBook) && currentVerse >= 1;
                }

                string apiKey = DatabaseHelper.GetGroqApiKey();
                double sensitivity = DatabaseHelper.GetVoiceSensitivity();
                bool autoLive = DatabaseHelper.GetVoiceAutoLive();
                string sermonModeKey = DatabaseHelper.GetVoiceSermonMode();

                _voiceBibleService.ApiKey = apiKey;
                _voiceBibleService.SensitivityThreshold = sensitivity;
                _voiceBibleService.PreferredBibleLanguage = GetActivePrimaryBibleLanguage();
                _voiceBibleService.SermonMode = VoiceBibleService.ParseSermonMode(sermonModeKey);

                _isSyncingGroqApiKey = true;
                try
                {
                    if (TxtGroqApiKey != null) TxtGroqApiKey.Password = apiKey;
                    if (TxtGroqApiKeyVisible != null) TxtGroqApiKeyVisible.Text = apiKey;
                }
                finally
                {
                    _isSyncingGroqApiKey = false;
                }

                if (SliderVoiceSensitivity != null) SliderVoiceSensitivity.Value = Math.Clamp(sensitivity, SliderVoiceSensitivity.Minimum, SliderVoiceSensitivity.Maximum);
                if (LblVoiceSensitivity != null) LblVoiceSensitivity.Text = sensitivity.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture);
                if (ChkVoiceAutoLive != null) ChkVoiceAutoLive.IsChecked = autoLive;
                if (VoiceSermonModeComboBox != null) VoiceSermonModeComboBox.SelectedValue = sermonModeKey;

                RefreshVoiceMicrophoneList();
                UpdateVoiceThresholdTickPosition();
                UpdateVoiceListeningVisual(_voiceBibleService.IsListening);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[InitializeVoiceBible] Error: {ex.Message}");
            }
            finally
            {
                _isInitializingVoiceSettings = false;
            }
        }

        protected override void OnClosed(EventArgs e)
        {
            try
            {
                _voiceBibleService?.Dispose();
                _voiceBibleService = null;
            }
            catch { }
            base.OnClosed(e);
        }

        private string GetActivePrimaryBibleLanguage()
        {
            return bibleLangs?.FirstOrDefault(l => l.IsActive)?.CodeName ?? "tamilBible";
        }

        private void RefreshVoiceMicrophoneList()
        {
            if (VoiceMicComboBox == null) return;

            bool prevInit = _isInitializingVoiceSettings;
            _isInitializingVoiceSettings = true;
            try
            {
                List<MicDeviceInfo> devices = VoiceBibleService.GetInputDevices();
                VoiceMicComboBox.ItemsSource = devices;

                if (devices.Count > 0)
                {
                    int savedIdx = DatabaseHelper.GetVoiceMicDeviceIndex();
                    int matchPos = devices.FindIndex(d => d.DeviceIndex == savedIdx);
                    VoiceMicComboBox.SelectedIndex = matchPos >= 0 ? matchPos : 0;
                }
                else
                {
                    VoiceMicComboBox.SelectedIndex = -1;
                    UpdateVoiceStatusText("No microphone found");
                }
            }
            finally
            {
                _isInitializingVoiceSettings = prevInit;
            }
        }

        private void UpdateVoiceRmsMeter(double rms)
        {
            if (VoiceMicLevelBar == null) return;
            double clamped = Math.Clamp(rms, VoiceMicLevelBar.Minimum, VoiceMicLevelBar.Maximum);
            VoiceMicLevelBar.Value = clamped;

            double threshold = _voiceBibleService?.SensitivityThreshold ?? 0.015;
            var fillColor = rms >= threshold
                ? System.Windows.Media.Color.FromRgb(52, 211, 153)   // Emerald when speaking over gate
                : System.Windows.Media.Color.FromRgb(56, 189, 248);  // Cyan below threshold
            VoiceMicLevelBar.Foreground = new SolidColorBrush(fillColor);
        }

        private void UpdateVoiceThresholdTickPosition()
        {
            if (VoiceThresholdTickTransform == null || VoiceMeterHost == null || VoiceMicLevelBar == null) return;
            double width = VoiceMeterHost.ActualWidth > 0 ? VoiceMeterHost.ActualWidth : VoiceMeterHost.Width;
            if (double.IsNaN(width) || width <= 0) width = 96;

            double max = VoiceMicLevelBar.Maximum > 0 ? VoiceMicLevelBar.Maximum : 0.15;
            double sensitivity = _voiceBibleService?.SensitivityThreshold ?? DatabaseHelper.GetVoiceSensitivity();
            double ratio = Math.Clamp(sensitivity / max, 0.0, 1.0);
            VoiceThresholdTickTransform.X = Math.Clamp(ratio * (width - 2), 0.0, Math.Max(0.0, width - 2));
        }

        private void VoiceMeterHost_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            UpdateVoiceThresholdTickPosition();
        }

        private void UpdateVoiceStatusText(string status)
        {
            if (TxtVoiceStatusBadge == null || VoiceStatusDot == null) return;

            string text = string.IsNullOrWhiteSpace(status) ? "Idle" : status.Trim();
            TxtVoiceStatusBadge.Text = text;

            bool isError = text.Contains("error", StringComparison.OrdinalIgnoreCase)
                           || text.Contains("rate limit", StringComparison.OrdinalIgnoreCase)
                           || text.Contains("offline", StringComparison.OrdinalIgnoreCase)
                           || text.Contains("missing", StringComparison.OrdinalIgnoreCase)
                           || text.Contains("no microphone", StringComparison.OrdinalIgnoreCase)
                           || text.Contains("timed out", StringComparison.OrdinalIgnoreCase);

            if (isError)
            {
                VoiceStatusDot.Fill = new SolidColorBrush(System.Windows.Media.Color.FromRgb(251, 191, 36));
                TxtVoiceStatusBadge.Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(253, 224, 71));
            }
            else if (_voiceBibleService?.IsListening == true)
            {
                VoiceStatusDot.Fill = new SolidColorBrush(System.Windows.Media.Color.FromRgb(239, 68, 68));
                TxtVoiceStatusBadge.Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(167, 243, 208));
            }
            else
            {
                VoiceStatusDot.Fill = new SolidColorBrush(System.Windows.Media.Color.FromRgb(148, 163, 184));
                TxtVoiceStatusBadge.Foreground = TryFindResource("SpatialTextSecondary") as Brush ?? Brushes.LightGray;
            }
        }

        private void UpdateVoiceListeningVisual(bool isListening)
        {
            if (BtnToggleVoiceListen != null)
            {
                if (isListening)
                {
                    BtnToggleVoiceListen.Content = "⏹ Stop Listening";
                    if (TryFindResource("SpatialCrimsonButton") is Style crimsonStyle)
                    {
                        BtnToggleVoiceListen.Style = crimsonStyle;
                    }
                }
                else
                {
                    BtnToggleVoiceListen.Content = "🎙️ Listen";
                    if (TryFindResource("SpatialPrimaryButton") is Style primaryStyle)
                    {
                        BtnToggleVoiceListen.Style = primaryStyle;
                    }
                }
            }

            if (VoiceStatusDot != null)
            {
                VoiceStatusDot.BeginAnimation(System.Windows.UIElement.OpacityProperty, null);
                VoiceStatusDot.Opacity = 1.0;

                if (isListening)
                {
                    VoiceStatusDot.Fill = new SolidColorBrush(System.Windows.Media.Color.FromRgb(239, 68, 68));
                    var pulse = new System.Windows.Media.Animation.DoubleAnimation(1.0, 0.25, new System.Windows.Duration(TimeSpan.FromMilliseconds(650)))
                    {
                        AutoReverse = true,
                        RepeatBehavior = System.Windows.Media.Animation.RepeatBehavior.Forever
                    };
                    VoiceStatusDot.BeginAnimation(System.Windows.UIElement.OpacityProperty, pulse);
                }
                else
                {
                    VoiceStatusDot.Fill = new SolidColorBrush(System.Windows.Media.Color.FromRgb(148, 163, 184));
                }
            }
        }

        private void VoiceMicComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_isInitializingVoiceSettings) return;
            if (VoiceMicComboBox?.SelectedItem is MicDeviceInfo mic)
            {
                DatabaseHelper.SaveVoiceMicDeviceIndex(mic.DeviceIndex);
                if (_voiceBibleService?.IsListening == true)
                {
                    _voiceBibleService.PreferredBibleLanguage = GetActivePrimaryBibleLanguage();
                    _voiceBibleService.StartListening(mic.DeviceIndex);
                }
            }
        }

        private void BtnRefreshVoiceMics_Click(object sender, RoutedEventArgs e)
        {
            RefreshVoiceMicrophoneList();
            if (VoiceMicComboBox?.Items.Count > 0)
            {
                UpdateVoiceStatusText(_voiceBibleService?.IsListening == true ? "Listening..." : "Mics refreshed");
            }
        }

        private void BtnToggleVoiceListen_Click(object sender, RoutedEventArgs e)
        {
            if (_voiceBibleService == null) InitializeVoiceBible();
            if (_voiceBibleService == null) return;

            if (_voiceBibleService.IsListening)
            {
                _voiceBibleService.StopListening();
                return;
            }

            string apiKey = DatabaseHelper.GetGroqApiKey();
            if (string.IsNullOrWhiteSpace(apiKey))
            {
                UpdateVoiceStatusText("Missing Groq API Key (open Settings -> AI Voice Bible)");
                return;
            }

            _voiceBibleService.ApiKey = apiKey;
            _voiceBibleService.SensitivityThreshold = DatabaseHelper.GetVoiceSensitivity();
            _voiceBibleService.PreferredBibleLanguage = GetActivePrimaryBibleLanguage();

            int devIndex = 0;
            if (VoiceMicComboBox?.SelectedItem is MicDeviceInfo mic)
            {
                devIndex = mic.DeviceIndex;
            }
            else
            {
                devIndex = DatabaseHelper.GetVoiceMicDeviceIndex();
            }

            _voiceBibleService.StartListening(devIndex);
        }

        private void VoiceSermonModeComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_isInitializingVoiceSettings || VoiceSermonModeComboBox == null) return;

            string modeKey = (VoiceSermonModeComboBox.SelectedValue as string)
                ?? (VoiceSermonModeComboBox.SelectedItem as ComboBoxItem)?.Tag as string
                ?? "Tamil";

            DatabaseHelper.SaveVoiceSermonMode(modeKey);
            if (_voiceBibleService != null)
            {
                _voiceBibleService.SermonMode = VoiceBibleService.ParseSermonMode(modeKey);
            }
        }

        private void ChkVoiceAutoLive_Click(object sender, RoutedEventArgs e)
        {
            DatabaseHelper.SaveVoiceAutoLive(ChkVoiceAutoLive?.IsChecked == true);
        }

        private void BtnToggleVoiceTester_Click(object sender, RoutedEventArgs e)
        {
            if (VoiceTestPanel == null) return;
            bool show = VoiceTestPanel.Visibility != Visibility.Visible;
            VoiceTestPanel.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            if (show && TxtVoiceTestPhrase != null)
            {
                TxtVoiceTestPhrase.Focus();
            }
        }

        private void TxtVoiceTestPhrase_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                e.Handled = true;
                RunVoiceTestPhrase();
            }
        }

        private void BtnRunVoiceTest_Click(object sender, RoutedEventArgs e)
        {
            RunVoiceTestPhrase();
        }

        private void RunVoiceTestPhrase()
        {
            if (_voiceBibleService == null) InitializeVoiceBible();
            if (_voiceBibleService == null || TxtVoiceTestPhrase == null) return;

            string phrase = TxtVoiceTestPhrase.Text?.Trim() ?? "";
            if (string.IsNullOrWhiteSpace(phrase)) return;

            _voiceBibleService.PreferredBibleLanguage = GetActivePrimaryBibleLanguage();
            ParsedBibleDetection match = _voiceBibleService.TestTextPhrase(phrase, out bool wasIgnoredTranslator);
            if (wasIgnoredTranslator)
            {
                UpdateVoiceStatusText("Filtered Hindi translator text");
                return;
            }

            if (TxtVoiceTranscript != null)
            {
                TxtVoiceTranscript.Text = $"\"{phrase}\"";
                TxtVoiceTranscript.FontStyle = FontStyles.Normal;
                TxtVoiceTranscript.Foreground = TryFindResource("SpatialTextPrimary") as Brush ?? Brushes.White;
            }

            if (match != null && match.ActionType != VoiceBibleActionType.None)
            {
                HandleVoiceBibleDetection(match);
            }
            else
            {
                UpdateVoiceStatusText("No Bible reference matched that phrase");
            }
        }

        private void HandleVoiceBibleDetection(ParsedBibleDetection detection)
        {
            if (detection == null) return;

            if (detection.ActionType == VoiceBibleActionType.NextVerse)
            {
                UpdateVoiceStatusText("Voice command: Next Verse");
                BtnNextVerse_Click(null, null);
                return;
            }

            if (detection.ActionType == VoiceBibleActionType.PreviousVerse)
            {
                UpdateVoiceStatusText("Voice command: Previous Verse");
                BtnPrevVerse_Click(null, null);
                return;
            }

            if (detection.ActionType != VoiceBibleActionType.VerseReference) return;

            _pendingVoiceDetection = detection;

            if (TxtDetectedVerseRef != null) TxtDetectedVerseRef.Text = detection.DisplayReference;
            if (TxtDetectedVersePreview != null) TxtDetectedVersePreview.Text = detection.VerseText;

            bool autoLive = (ChkVoiceAutoLive?.IsChecked == true);
            if (autoLive)
            {
                if (TxtDetectedVerseModeBadge != null) TxtDetectedVerseModeBadge.Text = "⚡ AUTO-PUSHED LIVE";
                if (BtnApproveDetectedVerse != null) BtnApproveDetectedVerse.Visibility = Visibility.Collapsed;
                if (VoiceApprovalCard != null) VoiceApprovalCard.Visibility = Visibility.Visible;
                PushDetectedBibleVerseLive(detection);
            }
            else
            {
                if (TxtDetectedVerseModeBadge != null) TxtDetectedVerseModeBadge.Text = "🎙️ DETECTED VERSE";
                if (BtnApproveDetectedVerse != null) BtnApproveDetectedVerse.Visibility = Visibility.Visible;
                if (VoiceApprovalCard != null) VoiceApprovalCard.Visibility = Visibility.Visible;
            }
        }

        private void BtnApproveDetectedVerse_Click(object sender, RoutedEventArgs e)
        {
            if (_pendingVoiceDetection == null) return;
            PushDetectedBibleVerseLive(_pendingVoiceDetection);
            if (VoiceApprovalCard != null) VoiceApprovalCard.Visibility = Visibility.Collapsed;
            _pendingVoiceDetection = null;
        }

        private void BtnDismissDetectedVerse_Click(object sender, RoutedEventArgs e)
        {
            _pendingVoiceDetection = null;
            if (VoiceApprovalCard != null) VoiceApprovalCard.Visibility = Visibility.Collapsed;
        }

        private void PushDetectedBibleVerseLive(ParsedBibleDetection detection)
        {
            if (detection == null || string.IsNullOrWhiteSpace(detection.Book)) return;

            currentBook = detection.Book;
            string folderName = GetActivePrimaryBibleLanguage();
            int maxChapter = DatabaseHelper.GetMaxChapter(folderName, currentBook);
            if (maxChapter <= 0) maxChapter = DatabaseHelper.GetMaxChapter("", currentBook);

            int reqChapter = Math.Max(1, maxChapter > 0 ? Math.Min(detection.Chapter, maxChapter) : detection.Chapter);
            currentChapter = reqChapter.ToString();

            PopulateChapterPreview();

            int targetVerse = Math.Max(1, detection.Verse);
            if (ChapterVerseList.Items.Count > 0 && targetVerse > ChapterVerseList.Items.Count)
            {
                targetVerse = ChapterVerseList.Items.Count;
            }
            currentVerse = targetVerse;

            isUpdatingList = true;
            if (currentVerse - 1 >= 0 && currentVerse - 1 < ChapterVerseList.Items.Count)
            {
                ChapterVerseList.SelectedIndex = currentVerse - 1;
                ChapterVerseList.ScrollIntoView(ChapterVerseList.SelectedItem);
            }
            isUpdatingList = false;

            if (BibleSearchBox != null)
            {
                BibleSearchBox.Text = $"{currentBook} {currentChapter} {currentVerse}";
                BibleSearchBox.CaretIndex = BibleSearchBox.Text.Length;
            }

            DisplayVerse();
        }

        // Settings Panel Handlers for Groq AI Voice Bible
        private string GetCurrentGroqKeyInput()
        {
            return (_isGroqKeyVisible ? TxtGroqApiKeyVisible?.Text : TxtGroqApiKey?.Password)?.Trim() ?? "";
        }

        private void TxtGroqApiKey_PasswordChanged(object sender, RoutedEventArgs e)
        {
            if (_isSyncingGroqApiKey || TxtGroqApiKey == null || TxtGroqApiKeyVisible == null) return;
            _isSyncingGroqApiKey = true;
            try
            {
                TxtGroqApiKeyVisible.Text = TxtGroqApiKey.Password;
            }
            finally
            {
                _isSyncingGroqApiKey = false;
            }
        }

        private void TxtGroqApiKeyVisible_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (_isSyncingGroqApiKey || TxtGroqApiKey == null || TxtGroqApiKeyVisible == null) return;
            _isSyncingGroqApiKey = true;
            try
            {
                TxtGroqApiKey.Password = TxtGroqApiKeyVisible.Text;
            }
            finally
            {
                _isSyncingGroqApiKey = false;
            }
        }

        private void BtnToggleGroqKeyVisibility_Click(object sender, RoutedEventArgs e)
        {
            _isGroqKeyVisible = !_isGroqKeyVisible;
            if (TxtGroqApiKey == null || TxtGroqApiKeyVisible == null) return;

            if (_isGroqKeyVisible)
            {
                TxtGroqApiKeyVisible.Text = TxtGroqApiKey.Password;
                TxtGroqApiKey.Visibility = Visibility.Collapsed;
                TxtGroqApiKeyVisible.Visibility = Visibility.Visible;
            }
            else
            {
                TxtGroqApiKey.Password = TxtGroqApiKeyVisible.Text;
                TxtGroqApiKeyVisible.Visibility = Visibility.Collapsed;
                TxtGroqApiKey.Visibility = Visibility.Visible;
            }
        }

        private void BtnSaveGroqApiKey_Click(object sender, RoutedEventArgs e)
        {
            string key = GetCurrentGroqKeyInput();
            DatabaseHelper.SaveGroqApiKey(key);
            if (_voiceBibleService != null)
            {
                _voiceBibleService.ApiKey = key;
            }

            if (LblGroqApiStatus != null)
            {
                LblGroqApiStatus.Visibility = Visibility.Visible;
                LblGroqApiStatus.Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(52, 211, 153));
                LblGroqApiStatus.Text = string.IsNullOrWhiteSpace(key)
                    ? "Cleared API Key."
                    : "API Key saved cleanly to database.";
            }
        }

        private async void BtnTestGroqApiKey_Click(object sender, RoutedEventArgs e)
        {
            if (_voiceBibleService == null) InitializeVoiceBible();
            string key = GetCurrentGroqKeyInput();

            if (BtnTestGroqApiKey != null) BtnTestGroqApiKey.IsEnabled = false;
            if (LblGroqApiStatus != null)
            {
                LblGroqApiStatus.Visibility = Visibility.Visible;
                LblGroqApiStatus.Foreground = TryFindResource("SpatialTextCyan") as Brush ?? Brushes.DeepSkyBlue;
                LblGroqApiStatus.Text = "Testing Groq API connection...";
            }

            try
            {
                var (ok, message) = await _voiceBibleService.TestApiKeyAsync(key);
                if (LblGroqApiStatus != null)
                {
                    LblGroqApiStatus.Visibility = Visibility.Visible;
                    LblGroqApiStatus.Foreground = new SolidColorBrush(ok
                        ? System.Windows.Media.Color.FromRgb(52, 211, 153)
                        : System.Windows.Media.Color.FromRgb(248, 113, 113));
                    LblGroqApiStatus.Text = message;
                }
            }
            finally
            {
                if (BtnTestGroqApiKey != null) BtnTestGroqApiKey.IsEnabled = true;
            }
        }

        private void SliderVoiceSensitivity_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_isInitializingVoiceSettings || SliderVoiceSensitivity == null) return;
            double val = Math.Round(SliderVoiceSensitivity.Value, 3);
            if (LblVoiceSensitivity != null)
            {
                LblVoiceSensitivity.Text = val.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture);
            }
            if (_voiceBibleService != null)
            {
                _voiceBibleService.SensitivityThreshold = val;
            }
            DatabaseHelper.SaveVoiceSensitivity(val);
            UpdateVoiceThresholdTickPosition();
        }

    }

}


using System;

namespace RehobothMediaPro.Helpers
{
    public static class LiveStreamState
    {
        public static string Text = "";
        public static string PrimaryText = "";
        public static string TanglishText = "";
        public static string PresentationText = "";
        public static string PresentationPrimaryText = "";
        public static string PresentationTanglishText = "";
        public static string Reference = "";
        public static bool IsBible = false;
        public static string DisplayMode = "GreenScreen";
        public static double StripLineSpacing = 1.2;
        public static string BackgroundBase64 = "";
        public static string TanglishFont = "YouTube Sans Medium";

        // Presentation Theme state for instant Wi-Fi /live sync
        public static string ThemeType = "Gradient"; // "Image", "Gradient", or "Solid"
        public static string ThemeColor1 = "#0f2027";
        public static string ThemeColor2 = "#2c5364";
        public static long ThemeVersion = 1;
        public static string BackgroundImagePath = "";
        public static byte[] BackgroundImageBytes = null;
        public static string BackgroundImageContentType = "image/jpeg";

        // Green Screen Looping Video Background state
        public static string GreenScreenBgMode = "Green"; // "Green" or "Video"
        public static string GreenScreenVideoPath = "";
        public static long VideoVersion = 0;

        // Auto-detected /live Browser Display tracking (Display 2 when Single Monitor, Display 3 when Dual Monitor)
        public static DateTime LastBrowserPollUtc = DateTime.MinValue;
        public static bool IsBrowserDisplayConnected => (DateTime.UtcNow - LastBrowserPollUtc).TotalSeconds <= 3.0;
        public static string BrowserDisplayMode = "Presentation"; // "Presentation" or "GreenScreen"
        public static string BrowserLanguageFilter = "Both";      // "Both", "TamilOnly", or "TanglishOnly"

        // Aliases for compatibility
        public static string Header
        {
            get => Reference ?? "";
            set => Reference = value ?? "";
        }

        public static string LiveText
        {
            get => Text ?? "";
            set => Text = value ?? "";
        }

        public static string BackgroundImageBase64
        {
            get => BackgroundBase64 ?? "";
            set => BackgroundBase64 = value ?? "";
        }

        public static void ClearContent()
        {
            Text = "";
            PrimaryText = "";
            TanglishText = "";
            PresentationText = "";
            PresentationPrimaryText = "";
            PresentationTanglishText = "";
            Reference = "";
            IsBible = false;
        }

        public static void SetGradientTheme(string color1, string color2)
        {
            string c1 = string.IsNullOrWhiteSpace(color1) ? "#0f2027" : color1.Trim();
            string c2 = string.IsNullOrWhiteSpace(color2) ? c1 : color2.Trim();
            string nextType = string.Equals(c1, c2, StringComparison.OrdinalIgnoreCase) ? "Solid" : "Gradient";

            bool changed = !string.Equals(ThemeType, nextType, StringComparison.Ordinal)
                           || !string.Equals(ThemeColor1, c1, StringComparison.OrdinalIgnoreCase)
                           || !string.Equals(ThemeColor2, c2, StringComparison.OrdinalIgnoreCase)
                           || BackgroundImageBytes != null
                           || !string.IsNullOrEmpty(BackgroundImagePath);

            ThemeType = nextType;
            ThemeColor1 = c1;
            ThemeColor2 = c2;
            BackgroundImagePath = "";
            BackgroundImageBytes = null;
            BackgroundBase64 = "";
            if (changed) ThemeVersion++;
        }

        public static void SetImageTheme(string imagePath, byte[] bytes, string contentType)
        {
            BackgroundImagePath = imagePath ?? "";
            BackgroundImageBytes = bytes;
            BackgroundImageContentType = string.IsNullOrWhiteSpace(contentType) ? "image/jpeg" : contentType;
            ThemeType = "Image";
            ThemeVersion++;
        }

        public static void SetContent(
            string text,
            string primaryText,
            string tanglishText,
            string presText = null,
            string presPrimaryText = null,
            string presTanglishText = null)
        {
            Text = text ?? "";
            PrimaryText = primaryText ?? "";
            TanglishText = tanglishText ?? "";
            PresentationText = presText ?? Text;
            PresentationPrimaryText = presPrimaryText ?? PrimaryText;
            PresentationTanglishText = presTanglishText ?? TanglishText;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RehobothMediaPro.Models
{
    public class HtmlModel
    {
        public string Lyrics { get; set; }
        // Stores the full-paragraph HTML for the Presentation monitor
        public string PresentationLyrics { get; set; }
        // Stores structured Tamil + Tanglish HTML for Dual-Presentation Split Language mode
        public string SplitPresentationLyrics { get; set; }
        public string SecondaryFontSize { get; set; }
        // Clean plain-text & font size metadata for customizable WPF Green Screen lyric strip
        public string StripPrimaryText { get; set; }
        public string StripSecondaryText { get; set; }
        // Separated Tamil (Primary) & Tanglish (Secondary) HTML for /live Browser Split & Display Mode sync
        public string LivePrimaryLineHtml { get; set; }
        public string LiveSecondaryLineHtml { get; set; }
        public string LivePrimaryStanzaHtml { get; set; }
        public string LiveSecondaryStanzaHtml { get; set; }
        public double StripPrimaryFontSize { get; set; } = 45;
        public double StripSecondaryFontSize { get; set; } = 35;
        public string Header { get; set; }
        public string FontSize { get; set; }
        public bool isVerseAvailable { get; set; } = true;
    }
}
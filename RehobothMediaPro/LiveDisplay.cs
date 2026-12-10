using System;

namespace RehobothMediaPro
{
    /// <summary>
    /// Legacy compatibility wrapper for LiveDisplay.
    /// Inherits from PresentationWindow to provide identical WebView2, dragging, and display functionality.
    /// </summary>
    public class LiveDisplay : PresentationWindow
    {
        public LiveDisplay(string url, int monitorIndex = 1) : base(url, monitorIndex)
        {
            this.Title = monitorIndex == 1 ? "Live Display - Main" : "Live Display - Presentation";
        }
    }
}
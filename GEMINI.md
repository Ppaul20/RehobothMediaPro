# 📖 Rehoboth Media Pro - AI Developer Guide & Architecture

Hello, AI Agent.

If you are reading this, you are assisting with the development or maintenance of Rehoboth Media Pro, a broadcast-grade WPF church media application. This software handles live dual-monitor projection, multi-language Bible displays, Lower Thirds, and a Mobile Web Remote.

---

## ⚠️ CRITICAL DIRECTIVE: THE 42 RULE ⚠️

You are operating under **The 42 Rule**. You must **NEVER** modify, alter, or "refactor" the following systems without explicit, unprompted permission from the user:
- The 42-Button Song Grid layout (5 columns, 8 rows).
- The HTML/CSS for the Translucent Strip (Green Screen) or Presentation Mode.
- The Song Save, Delete, and Smart Search Engine.
- The Dual-Editor Tanglish/Tamil text box logic.

If asked to add a feature, you must isolate your changes. Do not randomly rewrite working UI elements.

---

## 🏗️ 1. Core Architecture

The app is built on WPF (C# .NET) and relies heavily on Microsoft Edge WebView2 as its rendering engine.

Instead of building complex WPF graphics for the live stream, the C# app acts as a "Server" that writes raw HTML/CSS/JS strings to local files, and commands the WebView2 browsers to render them.

- **Operator UI**: `MainWindow.xaml` and `MainWindow.xaml.cs`.
- **Green Screen Output (Screen 1)**: Renders `WebTemplate\SongLive.html`. Background is strictly `#00ff00` so external video switchers (ATEM) can chroma-key the text over live cameras.
- **Presentation Output (Screen 2)**: Renders `WebTemplate\SongPresentation.html`. Full-screen graphics with custom CSS gradients and heavy text shadows.

### The "No-Flash" JavaScript Engine
To prevent the Live Displays from flashing black/white during slide changes, we do not use `location.reload()`.

Instead, C# dynamically injects JavaScript directly into the running WebView2 instances (via `chromeHelper.ExecuteJavascriptOnLive()`). The JS smoothly fades the opacity to 0, replaces the inner HTML, recalculates the font size, and fades back to 1.

---

## 📂 2. File Responsibilities

- **MainWindow.xaml / .cs**: The central nervous system. Contains all 5 Dashboards, keyboard shortcuts (F1-F5), layout rendering, and UI click events.
- **Helpers\FileHelper.cs**: The HTML Generator. Contains massive interpolated strings (`$@"..."`). Receives data from the UI and writes flawless HTML/CSS files to the hard drive.
- **Helpers\ChromeHelper.cs**: The Multi-Monitor Manager. Opens, tracks, and sends JS commands to the hidden `LiveDisplay.cs` WebView2 windows.
- **Helpers\RemoteServer.cs**: The Mobile Remote backend. Uses EmbedIO on port 8080 to host a REST API and a mobile HTML/JS frontend over the local Wi-Fi.
- **Models\HtmlModel.cs**: Data structure passed between C# and `FileHelper`.

---

## 🎛️ 3. Dashboard Breakdown

### 🎵 Song Dashboard
- **Dual Editor**: Primary box handles Tamil; Secondary box (hidden by default) handles Tanglish.
- **Output Routing**: If "I Don't Read Tamil" is checked, the Operator sees Tanglish on their 42 buttons, but the congregation sees Tamil on the screen.
- **Navigation**: Arrow keys move 1 box. Holding `Ctrl` + Arrow Keys moves the visual highlight silently. Releasing `Ctrl` pushes the selected lyric to the live screen.

### 📖 VerseView Bible
- **Data Source**: Offline `.htm` files stored in `BibleDataBase\[language]\[book]\[chapter].htm`.
- **Parser**: Uses `HtmlAgilityPack` to read DOM elements (specifically looking for text next to ID nodes), skipping Roman numeral translation.
- **Smart Search**: Input `"Gen 1 1"` auto-resolves to Genesis. Features a Chapter/Verse Snapper that prevents out-of-bounds crashes.
- **Rendering**: Dual-language capability. Languages can be dragged/dropped to prioritize screen order. The HTML uses pure CSS `clamp()` and `vw`/`vh`/`vmin` to organically scale massive verses without JS loops. Features a "Torn Paper" sticky reference banner.

### 📺 Lower Thirds
- **Text & Titles**: 15 custom, broadcast-quality CSS animations (e.g., Neon Cyber, Clean Glass). Handled by `switch(designType)` in `FileHelper.cs`.
- **Media**: Supports image/logo uploads (Drag & Drop) and MP4 loops.
- **Preview**: Features a mini, embedded WebView2 monitor inside the app that accurately renders animations before pushing them live.

### 🎂 Birthdays & Anniversaries
- **Database**: Permanent hidden `BirthdaysDB.json` and `AnnivsDB.json`.
- **Excel Importer**: Uses `ClosedXML` and `ExcelDataReader` to auto-detect the "Active" tab in a sheet. Scans rows looking for `****` (Dates) and `&` (Anniversary couples), automatically skipping Tamil translation rows.
- **Animation**: Outputs a frosted-glass sliding card with staggered CSS animation delays (`--in-delay`) for individual name pills.

### 📱 Mobile Remote
- **Server**: Starts an EmbedIO instance. Generates an offline QR Code (`QRCoder`) for easy device connection.
- **Sync Logic**: The mobile app does not guess layout. It queries `/api/current_lyrics` to mirror the exact 42 buttons (and language toggle states) currently physically drawn on the PC screen.
- **Cross-Threading**: Web Server requests use `Application.Current.Dispatcher.Invoke()` to safely trigger PC UI button clicks without crashing the main thread.

### ⚙️ Settings
Manages Global Presentation Gradients (uses WinForms `ColorDialog`), Background Videos (`DefaultTheme.mp4`), Bible Background Image Gallery (uses `BitmapCacheOption.OnLoad` to prevent file locking), and animation speed sliders.

---

## 🛑 4. Rules for AI Modifying the Code

1. **Do not mess with CSS math.** The HTML generators in `FileHelper.cs` are heavily optimized using `vh`, `vw`, and flexbox (specifically `justify-content: space-evenly` and `gap`).
2. **No `location.reload()`.** The Live Display relies entirely on JavaScript DOM replacement. Force-reloading the page causes black/white screen flashes on the projector.
3. **UI Element Names are Static.** WPF `x:Name` references (e.g., `SongSearchBox`, `LyricsInputBox`) are deeply tied to C# logic. Do not rename them.
4. **Implicit Usings are DISABLED.** This project runs with `<ImplicitUsings>disable</ImplicitUsings>` to prevent clashes between `System.Windows.Forms` and `System.Windows.Controls`. If you write new code, you MUST specify full paths or use explicit using aliases (e.g., `using Brush = System.Windows.Media.Brush;`).


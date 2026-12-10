using EmbedIO;
using EmbedIO.Actions;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using System.Windows;
using System.Windows.Input;
using System.Threading.Tasks;

namespace RehobothMediaPro.Helpers
{
    public static class RemoteServer
    {
        private static WebServer _server;
        public static string ServerUrl { get; private set; }
        public static bool IsRunning => _server != null && _server.State == WebServerState.Listening;

        public static string CurrentLiveLyric
        {
            get => LiveStreamState.Text ?? "";
            set => LiveStreamState.Text = value ?? "";
        }

        public static string CurrentLiveHeader
        {
            get => LiveStreamState.Reference ?? "";
            set => LiveStreamState.Reference = value ?? "";
        }

        public static string Reference
        {
            get => LiveStreamState.Reference ?? "";
            set => LiveStreamState.Reference = value ?? "";
        }

        public static string CurrentDisplayMode
        {
            get => LiveStreamState.DisplayMode ?? "GreenScreen";
            set => LiveStreamState.DisplayMode = value ?? "GreenScreen";
        }

        public static string CurrentBackgroundImageBase64
        {
            get => LiveStreamState.BackgroundBase64 ?? "";
            set => LiveStreamState.BackgroundBase64 = value ?? "";
        }

        // Aliases for live streaming and mobile synchronization
        public static string LiveText
        {
            get => LiveStreamState.Text ?? "";
            set => LiveStreamState.Text = value ?? "";
        }

        public static string DisplayMode
        {
            get => LiveStreamState.DisplayMode ?? "GreenScreen";
            set => LiveStreamState.DisplayMode = value ?? "GreenScreen";
        }

        public static string BackgroundImageBase64
        {
            get => LiveStreamState.BackgroundBase64 ?? "";
            set => LiveStreamState.BackgroundBase64 = value ?? "";
        }

        private static readonly Dictionary<string, (byte[] Bytes, string ContentType)> _imageCache = new Dictionary<string, (byte[], string)>(StringComparer.OrdinalIgnoreCase);

        private static void ApplyNoCacheHeaders(IHttpContext ctx)
        {
            if (ctx?.Response?.Headers == null) return;
            ctx.Response.Headers["Cache-Control"] = "no-store, no-cache, must-revalidate, max-age=0";
            ctx.Response.Headers["Pragma"] = "no-cache";
        }

        private static string GetImageContentType(string path)
        {
            string ext = System.IO.Path.GetExtension(path)?.ToLowerInvariant() ?? "";
            return ext switch
            {
                ".png" => "image/png",
                ".webp" => "image/webp",
                ".gif" => "image/gif",
                ".bmp" => "image/bmp",
                _ => "image/jpeg"
            };
        }

        public static async Task UpdateBackgroundImageAsync(string imagePath)
        {
            if (string.IsNullOrWhiteSpace(imagePath) || !System.IO.File.Exists(imagePath))
            {
                LiveStreamState.SetGradientTheme(LiveStreamState.ThemeColor1, LiveStreamState.ThemeColor2);
                return;
            }

            if (_imageCache.TryGetValue(imagePath, out var cached) && cached.Bytes != null && cached.Bytes.Length > 0)
            {
                LiveStreamState.SetImageTheme(imagePath, cached.Bytes, cached.ContentType);
                return;
            }

            try
            {
                byte[] bytes = await Task.Run(() => System.IO.File.ReadAllBytes(imagePath));
                string contentType = GetImageContentType(imagePath);

                _imageCache[imagePath] = (bytes, contentType);
                LiveStreamState.SetImageTheme(imagePath, bytes, contentType);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[UpdateBackgroundImageAsync] Error: {ex.Message}");
                LiveStreamState.SetGradientTheme(LiveStreamState.ThemeColor1, LiveStreamState.ThemeColor2);
            }
        }

        public class SongLookupDto
        {
            public int id { get; set; }
            public string title { get; set; }
        }

        private static List<SongLookupDto> FetchSongsFromDatabase(string query = null)
        {
            var list = new List<SongLookupDto>();
            try
            {
                using (var conn = DatabaseHelper.CreateConnection())
                using (var cmd = conn.CreateCommand())
                {
                    if (string.IsNullOrWhiteSpace(query))
                    {
                        cmd.CommandText = @"
                            SELECT Id, Title FROM (
                                SELECT 1 AS Priority, Id, Title FROM PrimarySongs
                                UNION ALL
                                SELECT 2 AS Priority, Id, Title FROM SecondarySongs 
                                WHERE Title NOT IN (SELECT Title FROM PrimarySongs)
                            )
                            ORDER BY Priority ASC, Title ASC;
                        ";
                    }
                    else
                    {
                        cmd.CommandText = @"
                            SELECT Id, Title FROM (
                                SELECT 1 AS Priority, Id, Title FROM PrimarySongs WHERE Title LIKE @query
                                UNION ALL
                                SELECT 2 AS Priority, Id, Title FROM SecondarySongs 
                                WHERE Title LIKE @query
                                  AND Title NOT IN (SELECT Title FROM PrimarySongs)
                            )
                            ORDER BY Priority ASC, Title ASC
                            LIMIT 100;
                        ";
                        cmd.Parameters.AddWithValue("@query", "%" + query.Trim() + "%");
                    }

                    using (var reader = cmd.ExecuteReader())
                    {
                        while (reader.Read())
                        {
                            int id = reader.GetInt32(0);
                            string title = reader.IsDBNull(1) ? "" : reader.GetString(1);
                            if (!string.IsNullOrWhiteSpace(title))
                            {
                                list.Add(new SongLookupDto { id = id, title = title });
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[RemoteServer.FetchSongsFromDatabase] Error: {ex.Message}");
            }

            // Safety fallback: if database returned no songs, check legacy file
            if (list.Count == 0)
            {
                try
                {
                    var fileHelper = new FileHelper();
                    var songs = fileHelper.FiletoList("SongDataBaseList").OrderBy(x => x).ToList();
                    int idx = 1;
                    foreach (var s in songs)
                    {
                        if (string.IsNullOrWhiteSpace(query) || s.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            list.Add(new SongLookupDto { id = idx++, title = s });
                        }
                    }
                }
                catch { }
            }

            return list;
        }

        // An event that tells the Main Window when the phone clicks a lyric!
        public static event Action<string> OnSongSelected;
        public static event Action<int> OnLyricClicked;

        public static void Start()
        {
            if (IsRunning) return;

            string currentIpAddress = GetLocalIPAddress();
            ServerUrl = $"http://{currentIpAddress}:8080/";

            _server = new WebServer(o => o
                .WithUrlPrefix($"http://{currentIpAddress}:8080/")
                .WithUrlPrefix("http://localhost:8080/")
                .WithUrlPrefix("http://127.0.0.1:8080/")
                .WithMode(HttpListenerMode.EmbedIO))
                // 1. API: Send the full list of songs to the phone! (SQLite)
                .WithAction("/api/songs", HttpVerbs.Get, async ctx =>
                {
                    ApplyNoCacheHeaders(ctx);
                    var songs = FetchSongsFromDatabase();
                    string json = JsonSerializer.Serialize(songs);
                    await ctx.SendStringAsync(json, "application/json", System.Text.Encoding.UTF8);
                })
                // NEW API: Search songs in SQLite
                .WithAction("/api/search", HttpVerbs.Get, async ctx =>
                {
                    ApplyNoCacheHeaders(ctx);
                    string query = ctx.Request.QueryString["q"] ?? ctx.Request.QueryString["query"] ?? "";
                    var songs = FetchSongsFromDatabase(query);
                    string json = JsonSerializer.Serialize(songs);
                    await ctx.SendStringAsync(json, "application/json", System.Text.Encoding.UTF8);
                })
                // FIX: Synchronized loading! The phone waits for the PC to physically finish building the buttons!
                // FIX: Blazing fast background processing! Reads the file instantly!
                // FIX: 100% Non-Blocking Async Request. The phone gets the data instantly!
                // FIX: Forceful File Reader with Diagnostic Output!
                // FIX: Safely grabs the ACTUAL MainWindow, completely ignoring Visual Studio's hidden testing tools!
                // FIX: Flawless PC-to-Phone Sync! The phone asks the PC to do the math and copies the EXACT text from the 42 buttons!
                .WithAction("/api/loadsong", HttpVerbs.Get, async ctx =>
                {
                    ApplyNoCacheHeaders(ctx);
                    string songName = ctx.Request.QueryString["song"];
                    List<string> activeLyrics = new List<string>();

                    if (!string.IsNullOrEmpty(songName))
                    {
                        try
                        {
                            // Use InvokeAsync to prevent the server from hanging!
                            await Application.Current.Dispatcher.InvokeAsync(() =>
                            {
                                // 1. Tell the PC to load the song, apply the checkboxes, and hit Submit!
                                OnSongSelected?.Invoke(songName);

                                // 2. Read the exact text physically sitting on the 42 PC buttons!
                                foreach (Window window in Application.Current.Windows)
                                {
                                    if (window is MainWindow mainWin && mainWin.SongLyricsbuttons != null)
                                    {
                                        foreach (var btn in mainWin.SongLyricsbuttons)
                                        {
                                            if (btn.Visibility == Visibility.Visible && btn.Content is System.Windows.Controls.TextBlock tb)
                                            {
                                                // Grabs the clean text so the phone screen matches the PC screen 1-to-1!
                                                activeLyrics.Add(System.Net.WebUtility.HtmlEncode(tb.Text));
                                            }
                                        }
                                        break;
                                    }
                                }
                            });
                        }
                        catch { }
                    }

                    // 3. Send the perfect array back to the phone!
                    string json = JsonSerializer.Serialize(activeLyrics);
                    await ctx.SendStringAsync(json, "application/json", System.Text.Encoding.UTF8);
                })
                // NEW API: The Phone tells the PC to toggle Presentation Mode!
                // NEW API: The Phone tells the PC to toggle Presentation Mode!
                .WithAction("/action/togglepres", HttpVerbs.Get, async ctx =>
                {
                    string mode = ctx.Request.QueryString["mode"]; // "true" or "false"
                    Application.Current.Dispatcher.Invoke(() =>
                    {
                        foreach (Window window in Application.Current.Windows)
                        {
                            if (window is MainWindow mainWin)
                            {
                                // Physically check or uncheck the box on the main laptop!
                                mainWin.chkPresentation.IsChecked = (mode == "true");

                                // FIX: Force the PC to physically rebuild the 42 buttons with the new paragraph formatting!
                                if (!string.IsNullOrEmpty(mainWin.LyricsInputBox.Text))
                                {
                                    mainWin.BtnSubmit_Click(null, null);
                                }

                                // Updates the background colors and UI
                                mainWin.ChkPresentation_Click(null, null);
                                break;
                            }
                        }
                    });
                    await ctx.SendStringAsync("OK", "text/plain", System.Text.Encoding.UTF8);
                })
                // NEW API: Toggles the 3 Dual-Language Checkboxes from the phone!
                .WithAction("/action/togglelang", HttpVerbs.Get, async ctx =>
                {
                    string target = ctx.Request.QueryString["target"]; // "op", "multi", or "dual"
                    string mode = ctx.Request.QueryString["mode"];     // "true" or "false"

                    Application.Current.Dispatcher.Invoke(() =>
                    {
                        foreach (Window window in Application.Current.Windows)
                        {
                            if (window is MainWindow mainWin)
                            {
                                bool isChecked = (mode == "true");

                                // Physically flip the boxes on the PC!
                                if (target == "op") mainWin.chkOperatorMode.IsChecked = isChecked;
                                else if (target == "multi") mainWin.chkMultilingual.IsChecked = isChecked;
                                else if (target == "dual") { mainWin.chkDualEditor.IsChecked = isChecked; mainWin.ChkDualEditor_Click(null, null); }

                                // Force the PC to rebuild the 42 buttons with the new language rules!
                                if (!string.IsNullOrEmpty(mainWin.LyricsInputBox.Text))
                                {
                                    mainWin.BtnSubmit_Click(null, null);
                                }
                                break;
                            }
                        }
                    });
                    await ctx.SendStringAsync("OK", "text/plain", System.Text.Encoding.UTF8);
                })
                // NEW API: Triggers the Green Screen Wipe!
                .WithAction("/action/greenscreen", HttpVerbs.Get, async ctx =>
                {
                    Application.Current.Dispatcher.Invoke(() =>
                    {
                        foreach (Window window in Application.Current.Windows)
                        {
                            if (window is MainWindow mainWin)
                            {
                                // Simulates clicking the Green Screen button on the PC!
                                mainWin.BtnGreenScreen_Click(null, null);
                                break;
                            }
                        }
                    });
                    await ctx.SendStringAsync("OK", "text/plain", System.Text.Encoding.UTF8);
                })
                // --- NEW API: BIBLE REMOTE CONTROLS ---
                .WithAction("/api/biblesearch", HttpVerbs.Get, async ctx =>
                {
                    ApplyNoCacheHeaders(ctx);
                    string query = ctx.Request.QueryString["q"];
                    List<string> chapterList = new List<string>();

                    if (!string.IsNullOrEmpty(query))
                    {
                        await Application.Current.Dispatcher.InvokeAsync(() =>
                        {
                            foreach (Window window in Application.Current.Windows)
                            {
                                if (window is MainWindow mainWin)
                                {
                                    if (mainWin.BibleDashboard.Visibility != Visibility.Visible) mainWin.BtnNavBible_Click(null, null);
                                    mainWin.BibleSearchBox.Text = query;
                                    mainWin.BibleSearchBox_KeyDown(null, new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(mainWin), 0, Key.Enter) { RoutedEvent = Keyboard.KeyDownEvent });

                                    // Rip the generated Chapter Preview list straight from the PC!
                                    if (mainWin.ChapterVerseList.Items != null)
                                    {
                                        foreach (var item in mainWin.ChapterVerseList.Items)
                                        {
                                            if (item is MainWindow.VersePreviewItem vp) chapterList.Add(System.Net.WebUtility.HtmlEncode(vp.PrimaryText));
                                        }
                                    }
                                    break;
                                }
                            }
                        });
                    }
                    string json = JsonSerializer.Serialize(chapterList);
                    await ctx.SendStringAsync(json, "application/json", System.Text.Encoding.UTF8);
                })
                .WithAction("/action/bibleprev", HttpVerbs.Get, async ctx =>
                {
                    Application.Current.Dispatcher.Invoke(() => { foreach (Window w in Application.Current.Windows) if (w is MainWindow m) { m.BtnPrevVerse_Click(null, null); break; } });
                    await ctx.SendStringAsync("OK", "text/plain", System.Text.Encoding.UTF8);
                })
                .WithAction("/action/biblenext", HttpVerbs.Get, async ctx =>
                {
                    Application.Current.Dispatcher.Invoke(() => { foreach (Window w in Application.Current.Windows) if (w is MainWindow m) { m.BtnNextVerse_Click(null, null); break; } });
                    await ctx.SendStringAsync("OK", "text/plain", System.Text.Encoding.UTF8);
                })
                .WithAction("/action/biblejump", HttpVerbs.Get, async ctx =>
                {
                    string idxStr = ctx.Request.QueryString["index"];
                    if (int.TryParse(idxStr, out int idx))
                    {
                        Application.Current.Dispatcher.Invoke(() => {
                            foreach (Window w in Application.Current.Windows) if (w is MainWindow m)
                            {
                                m.ChapterVerseList.SelectedIndex = idx;
                                m.ChapterVerseList_SelectionChanged(null, null); break;
                            }
                        });
                    }
                    await ctx.SendStringAsync("OK", "text/plain", System.Text.Encoding.UTF8);
                })
                // NEW API: Toggles the Bible Languages from the phone!
                // NEW API: Toggles the Bible Languages via the safe bridge!
                .WithAction("/action/biblelang", HttpVerbs.Get, async ctx =>
                {
                    string lang = ctx.Request.QueryString["lang"];
                    bool isChecked = ctx.Request.QueryString["state"] == "true";

                    Application.Current.Dispatcher.Invoke(() =>
                    {
                        foreach (Window window in Application.Current.Windows)
                        {
                            if (window is MainWindow mainWin)
                            {
                                // FIX: Use the public bridge instead of trying to touch the private checkboxes!
                                mainWin.ToggleBibleLanguageFromRemote(lang, isChecked);
                                break;
                            }
                        }
                    });
                    await ctx.SendStringAsync("OK", "text/plain", System.Text.Encoding.UTF8);
                })
                // NEW API: Triggers the Theme Loop Wipe!
                .WithAction("/action/theme", HttpVerbs.Get, async ctx =>
                {
                    Application.Current.Dispatcher.Invoke(() =>
                    {
                        foreach (Window window in Application.Current.Windows)
                        {
                            if (window is MainWindow mainWin)
                            {
                                // Simulates clicking the Theme button on the PC!
                                mainWin.BtnThemeLogo_Click(null, null);
                                break;
                            }
                        }
                    });
                    await ctx.SendStringAsync("OK", "text/plain", System.Text.Encoding.UTF8);
                })
                // NEW API: Triggers the PC's Submit button!
                .WithAction("/action/submit", HttpVerbs.Get, async ctx =>
                {
                    Application.Current.Dispatcher.Invoke(() =>
                    {
                        foreach (Window window in Application.Current.Windows)
                        {
                            if (window is MainWindow mainWin)
                            {
                                // Simulates clicking the Submit button on the PC!
                                mainWin.BtnSubmit_Click(null, null);
                                break;
                            }
                        }
                    });
                    await ctx.SendStringAsync("OK", "text/plain", System.Text.Encoding.UTF8);
                })
                // FIX: Triggers the PC to load an existing song!
                .WithAction("/action/selectsong", HttpVerbs.Get, async ctx =>
                {
                    string songName = ctx.Request.QueryString["song"];
                    if (!string.IsNullOrEmpty(songName))
                    {
                        Application.Current.Dispatcher.Invoke(() => OnSongSelected?.Invoke(songName));
                    }
                    await ctx.SendStringAsync("OK", "text/plain", System.Text.Encoding.UTF8);
                })
                // NEW API: Sends the raw text of a saved song to the Phone's edit boxes!
                .WithAction("/api/rawsong", HttpVerbs.Get, async ctx =>
                {
                    ApplyNoCacheHeaders(ctx);
                    string songName = ctx.Request.QueryString["song"];
                    var result = new { primary = "", secondary = "" };

                    if (!string.IsNullOrEmpty(songName))
                    {
                        try
                        {
                            var (orig, tang) = DatabaseHelper.GetSongLyrics(songName);
                            if (!string.IsNullOrEmpty(orig) || !string.IsNullOrEmpty(tang))
                            {
                                result = new
                                {
                                    primary = orig,
                                    secondary = tang
                                };
                            }
                        }
                        catch { }

                        if (string.IsNullOrEmpty(result.primary) && string.IsNullOrEmpty(result.secondary))
                        {
                            string fullPath = System.IO.Path.Combine(FileHelper.GetAppFolder(), $@"WebTemplate\SongDataBase\{songName}.txt");
                            if (System.IO.File.Exists(fullPath))
                            {
                                string rawText = System.IO.File.ReadAllText(fullPath).Replace("\r\n", "\n").Replace("\r", "\n");
                                string[] parts = rawText.Split(new string[] { "\n===TANGLISH===\n" }, StringSplitOptions.None);

                                // Splits it cleanly for the two mobile boxes!
                                result = new
                                {
                                    primary = parts[0],
                                    secondary = parts.Length > 1 ? parts[1] : ""
                                };
                            }
                        }
                    }
                    string json = JsonSerializer.Serialize(result);
                    await ctx.SendStringAsync(json, "application/json", System.Text.Encoding.UTF8);
                })
                // NEW API: Grabs whatever lyrics are currently loaded on the PC screen (Even unsaved ones!)
                // FIX: Grabs the exact text off the physical PC buttons so it strips HTML and respects the "I Don't Read Tamil" toggle!
                .WithAction("/api/current_lyrics", HttpVerbs.Get, async ctx =>
                {
                    ApplyNoCacheHeaders(ctx);
                    List<string> activeLyrics = new List<string>();
                    Application.Current.Dispatcher.Invoke(() =>
                    {
                        foreach (Window window in Application.Current.Windows)
                        {
                            if (window is MainWindow mainWin && mainWin.SongLyricsbuttons != null)
                            {
                                foreach (var btn in mainWin.SongLyricsbuttons)
                                {
                                    // Reads the clean text exactly as it appears on the PC operator's screen!
                                    if (btn.Visibility == Visibility.Visible && btn.Content is System.Windows.Controls.TextBlock tb)
                                    {
                                        activeLyrics.Add(System.Net.WebUtility.HtmlEncode(tb.Text));
                                    }
                                }
                                break;
                            }
                        }
                    });
                    string json = JsonSerializer.Serialize(activeLyrics);
                    await ctx.SendStringAsync(json, "application/json", System.Text.Encoding.UTF8);
                })
                // NEW API: Receives raw lyrics pasted from the phone!
                // FIX: Flawlessly splits the pasted payload into the correct Dual Editor boxes!
                // FIX: Flawlessly splits the pasted payload into the correct Dual Editor boxes!
                .WithAction("/action/pastelyrics", HttpVerbs.Post, async ctx =>
                {
                    using (var reader = new System.IO.StreamReader(ctx.Request.InputStream))
                    {
                        string rawPayload = await reader.ReadToEndAsync();

                        Application.Current.Dispatcher.Invoke(() =>
                        {
                            foreach (Window window in Application.Current.Windows)
                            {
                                if (window is MainWindow mainWin)
                                {
                                    if (mainWin.SongDashboard.Visibility != Visibility.Visible)
                                        mainWin.BtnNavSongs_Click(null, null);

                                    mainWin.SongSearchBox.Text = "";

                                    // SPLIT THE PAYLOAD JUST LIKE THE MASTER LOADER DOES!
                                    string[] parts = rawPayload.Split(new string[] { "\n===TANGLISH===\n" }, StringSplitOptions.None);

                                    // Primary Box (Tamil)
                                    mainWin.LyricsInputBox.Text = parts[0].Replace("\r\n", "\n").Replace("\n", "\r\n");

                                    // Secondary Box (Tanglish) - if it exists!
                                    if (parts.Length > 1)
                                    {
                                        mainWin.SecondaryLyricsBox.Text = parts[1].Replace("\r\n", "\n").Replace("\n", "\r\n");
                                        mainWin.chkDualEditor.IsChecked = true;
                                    }
                                    else
                                    {
                                        mainWin.SecondaryLyricsBox.Text = "";
                                        mainWin.chkDualEditor.IsChecked = false;
                                    }

                                    // Force the PC's UI to physically update to match the new check state!
                                    mainWin.ChkDualEditor_Click(null, null);
                                    break;
                                }
                            }
                        });
                    }
                    await ctx.SendStringAsync("OK", "text/plain", System.Text.Encoding.UTF8);
                })
                .WithAction("/action/clicklyric", HttpVerbs.Get, async ctx =>
                {
                    string indexStr = ctx.Request.QueryString["index"];
                    if (int.TryParse(indexStr, out int index)) Application.Current.Dispatcher.Invoke(() => OnLyricClicked?.Invoke(index));
                    await ctx.SendStringAsync("OK", "text/plain", System.Text.Encoding.UTF8);
                })
                // --- BROWSER-BASED LIVE STREAMING URL (/live) ---
                .WithAction("/live", HttpVerbs.Get, async ctx =>
                {
                    ApplyNoCacheHeaders(ctx);
                    await ctx.SendStringAsync(GetLiveStreamHtml(), "text/html", System.Text.Encoding.UTF8);
                })
                // --- CURRENT LIVE LYRIC API (<1 KB fast JSON payload, zero base64 lag) ---
                .WithAction("/api/currentlyric", HttpVerbs.Get, async ctx =>
                {
                    LiveStreamState.LastBrowserPollUtc = DateTime.UtcNow;
                    ApplyNoCacheHeaders(ctx);
                    try
                    {
                        ctx.Response.StatusCode = 200;
                        bool browserIsPres = string.Equals(LiveStreamState.BrowserDisplayMode, "Presentation", StringComparison.OrdinalIgnoreCase);
                        string outText = (browserIsPres && !string.IsNullOrEmpty(LiveStreamState.PresentationText))
                            ? LiveStreamState.PresentationText
                            : (LiveStreamState.Text ?? "");
                        string outPrimary = (browserIsPres && !string.IsNullOrEmpty(LiveStreamState.PresentationPrimaryText))
                            ? LiveStreamState.PresentationPrimaryText
                            : (LiveStreamState.PrimaryText ?? "");
                        string outTanglish = (browserIsPres && !string.IsNullOrEmpty(LiveStreamState.PresentationTanglishText))
                            ? LiveStreamState.PresentationTanglishText
                            : (LiveStreamState.TanglishText ?? "");

                        if (ctx.Request.QueryString["format"] == "text")
                        {
                            ctx.Response.ContentType = "text/plain; charset=utf-8";
                            await ctx.SendStringAsync(outText, "text/plain", System.Text.Encoding.UTF8);
                            return;
                        }

                        ctx.Response.ContentType = "application/json; charset=utf-8";
                        string safeText = System.Text.Json.JsonEncodedText.Encode(outText).ToString();
                        string safePrimary = System.Text.Json.JsonEncodedText.Encode(outPrimary).ToString();
                        string safeTanglish = System.Text.Json.JsonEncodedText.Encode(outTanglish).ToString();
                        string safeRef = System.Text.Json.JsonEncodedText.Encode(LiveStreamState.Reference ?? "").ToString();
                        string safeMode = System.Text.Json.JsonEncodedText.Encode(LiveStreamState.DisplayMode ?? "GreenScreen").ToString();
                        string safeBrowserMode = System.Text.Json.JsonEncodedText.Encode(browserIsPres ? "Presentation" : "GreenScreen").ToString();
                        string safeLangFilter = System.Text.Json.JsonEncodedText.Encode(LiveStreamState.BrowserLanguageFilter ?? "Both").ToString();
                        string safeGsBgMode = System.Text.Json.JsonEncodedText.Encode(LiveStreamState.GreenScreenBgMode ?? "Green").ToString();
                        string safeFont = System.Text.Json.JsonEncodedText.Encode(LiveStreamState.TanglishFont ?? "YouTube Sans Medium").ToString();
                        string safeThemeType = System.Text.Json.JsonEncodedText.Encode(LiveStreamState.ThemeType ?? "Gradient").ToString();
                        string safeThemeColor1 = System.Text.Json.JsonEncodedText.Encode(LiveStreamState.ThemeColor1 ?? "#0f2027").ToString();
                        string safeThemeColor2 = System.Text.Json.JsonEncodedText.Encode(LiveStreamState.ThemeColor2 ?? "#2c5364").ToString();
                        long videoVer = LiveStreamState.VideoVersion;
                        long themeVer = LiveStreamState.ThemeVersion;
                        string lineSpacingStr = Math.Clamp(LiveStreamState.StripLineSpacing, 1.0, 2.5).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
                        string isBibleBool = LiveStreamState.IsBible ? "true" : "false";

                        string json = $"{{\"Text\":\"{safeText}\",\"PrimaryText\":\"{safePrimary}\",\"TanglishText\":\"{safeTanglish}\",\"Reference\":\"{safeRef}\",\"IsBible\":{isBibleBool},\"StripLineSpacing\":{lineSpacingStr},\"DisplayMode\":\"{safeMode}\",\"BrowserDisplayMode\":\"{safeBrowserMode}\",\"BrowserLanguageFilter\":\"{safeLangFilter}\",\"GreenScreenBgMode\":\"{safeGsBgMode}\",\"VideoVersion\":{videoVer},\"ThemeType\":\"{safeThemeType}\",\"ThemeColor1\":\"{safeThemeColor1}\",\"ThemeColor2\":\"{safeThemeColor2}\",\"ThemeVersion\":{themeVer},\"TanglishFont\":\"{safeFont}\",\"text\":\"{safeText}\",\"primaryText\":\"{safePrimary}\",\"tanglishText\":\"{safeTanglish}\",\"reference\":\"{safeRef}\",\"isBible\":{isBibleBool},\"stripLineSpacing\":{lineSpacingStr},\"displayMode\":\"{safeMode}\",\"browserDisplayMode\":\"{safeBrowserMode}\",\"browserLanguageFilter\":\"{safeLangFilter}\",\"greenScreenBgMode\":\"{safeGsBgMode}\",\"videoVersion\":{videoVer},\"themeType\":\"{safeThemeType}\",\"themeColor1\":\"{safeThemeColor1}\",\"themeColor2\":\"{safeThemeColor2}\",\"themeVersion\":{themeVer},\"tanglishFont\":\"{safeFont}\",\"lyric\":\"{safeText}\",\"header\":\"{safeRef}\"}}";

                        await ctx.SendStringAsync(json, "application/json", System.Text.Encoding.UTF8);
                    }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Debug.WriteLine($"[/api/currentlyric error] {ex.Message}");
                        try
                        {
                            ctx.Response.StatusCode = 200;
                            ctx.Response.ContentType = "application/json; charset=utf-8";
                            string fallbackJson = "{\"Text\":\"\",\"PrimaryText\":\"\",\"TanglishText\":\"\",\"Reference\":\"\",\"IsBible\":false,\"StripLineSpacing\":1.2,\"DisplayMode\":\"GreenScreen\",\"BrowserDisplayMode\":\"Presentation\",\"BrowserLanguageFilter\":\"Both\",\"GreenScreenBgMode\":\"Green\",\"VideoVersion\":0,\"ThemeType\":\"Gradient\",\"ThemeColor1\":\"#0f2027\",\"ThemeColor2\":\"#2c5364\",\"ThemeVersion\":1,\"TanglishFont\":\"YouTube Sans Medium\"}";
                            await ctx.SendStringAsync(fallbackJson, "application/json", System.Text.Encoding.UTF8);
                        }
                        catch { }
                    }
                })
                // --- DEDICATED BINARY BACKGROUND IMAGE ENDPOINT FOR PRESENTATION THEMES ---
                .WithAction("/api/bgimage", HttpVerbs.Get, async ctx =>
                {
                    ApplyNoCacheHeaders(ctx);
                    try
                    {
                        byte[] bytes = LiveStreamState.BackgroundImageBytes;
                        string contentType = LiveStreamState.BackgroundImageContentType;
                        if ((bytes == null || bytes.Length == 0) &&
                            !string.IsNullOrWhiteSpace(LiveStreamState.BackgroundImagePath) &&
                            System.IO.File.Exists(LiveStreamState.BackgroundImagePath))
                        {
                            bytes = System.IO.File.ReadAllBytes(LiveStreamState.BackgroundImagePath);
                            contentType = GetImageContentType(LiveStreamState.BackgroundImagePath);
                        }

                        if (bytes == null || bytes.Length == 0)
                        {
                            ctx.Response.StatusCode = 404;
                            await ctx.SendStringAsync("No background image configured", "text/plain", System.Text.Encoding.UTF8);
                            return;
                        }

                        ctx.Response.StatusCode = 200;
                        ctx.Response.ContentType = string.IsNullOrWhiteSpace(contentType) ? "image/jpeg" : contentType;
                        ctx.Response.ContentLength64 = bytes.Length;
                        await using var output = ctx.OpenResponseStream();
                        await output.WriteAsync(bytes, 0, bytes.Length, ctx.CancellationToken);
                    }
                    catch (OperationCanceledException) { }
                    catch (System.IO.IOException) { }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Debug.WriteLine($"[/api/bgimage error] {ex.Message}");
                    }
                })
                // --- STREAMING BACKGROUND VIDEO FOR /live WITH HTTP RANGE (206 PARTIAL CONTENT) ---
                .WithAction("/api/bgvideo", HttpVerbs.Get, async ctx =>
                {
                    ApplyNoCacheHeaders(ctx);
                    try
                    {
                        string videoPath = LiveStreamState.GreenScreenVideoPath;
                        if (string.IsNullOrWhiteSpace(videoPath) || !System.IO.File.Exists(videoPath))
                        {
                            ctx.Response.StatusCode = 404;
                            await ctx.SendStringAsync("No video configured", "text/plain", System.Text.Encoding.UTF8);
                            return;
                        }

                        string ext = System.IO.Path.GetExtension(videoPath)?.ToLowerInvariant() ?? "";
                        string mimeType = ext switch
                        {
                            ".mp4" or ".m4v" => "video/mp4",
                            ".webm" => "video/webm",
                            ".mov" => "video/quicktime",
                            ".mkv" => "video/x-matroska",
                            ".avi" => "video/x-msvideo",
                            ".wmv" => "video/x-ms-wmv",
                            _ => "application/octet-stream"
                        };

                        using var fs = new System.IO.FileStream(videoPath, System.IO.FileMode.Open, System.IO.FileAccess.Read, System.IO.FileShare.ReadWrite);
                        long totalLength = fs.Length;
                        if (totalLength <= 0)
                        {
                            ctx.Response.StatusCode = 404;
                            return;
                        }

                        ctx.Response.Headers["Accept-Ranges"] = "bytes";
                        ctx.Response.ContentType = mimeType;

                        string rangeHeader = ctx.Request.Headers["Range"];
                        long start = 0;
                        long end = totalLength - 1;
                        bool isRange = false;

                        if (!string.IsNullOrWhiteSpace(rangeHeader) && rangeHeader.StartsWith("bytes=", StringComparison.OrdinalIgnoreCase))
                        {
                            string spec = rangeHeader.Substring(6).Split(',')[0].Trim();
                            int dash = spec.IndexOf('-');
                            if (dash >= 0)
                            {
                                string startStr = spec.Substring(0, dash).Trim();
                                string endStr = spec.Substring(dash + 1).Trim();

                                if (string.IsNullOrEmpty(startStr) && long.TryParse(endStr, out long suffixLen) && suffixLen > 0)
                                {
                                    start = Math.Max(0, totalLength - suffixLen);
                                    end = totalLength - 1;
                                    isRange = true;
                                }
                                else if (long.TryParse(startStr, out long parsedStart))
                                {
                                    start = parsedStart;
                                    if (!string.IsNullOrEmpty(endStr) && long.TryParse(endStr, out long parsedEnd))
                                    {
                                        end = Math.Min(parsedEnd, totalLength - 1);
                                    }
                                    isRange = true;
                                }
                            }
                        }

                        if (isRange)
                        {
                            if (start < 0 || start >= totalLength || end < start)
                            {
                                ctx.Response.StatusCode = 416;
                                ctx.Response.Headers["Content-Range"] = $"bytes */{totalLength}";
                                return;
                            }

                            long contentLength = (end - start) + 1;
                            ctx.Response.StatusCode = 206;
                            ctx.Response.Headers["Content-Range"] = $"bytes {start}-{end}/{totalLength}";
                            ctx.Response.ContentLength64 = contentLength;

                            fs.Seek(start, System.IO.SeekOrigin.Begin);
                            await using var output = ctx.OpenResponseStream();
                            byte[] buffer = new byte[65536];
                            long remaining = contentLength;
                            while (remaining > 0)
                            {
                                int toRead = (int)Math.Min(buffer.Length, remaining);
                                int bytesRead = await fs.ReadAsync(buffer, 0, toRead, ctx.CancellationToken);
                                if (bytesRead <= 0) break;
                                await output.WriteAsync(buffer, 0, bytesRead, ctx.CancellationToken);
                                remaining -= bytesRead;
                            }
                        }
                        else
                        {
                            ctx.Response.StatusCode = 200;
                            ctx.Response.ContentLength64 = totalLength;
                            await using var output = ctx.OpenResponseStream();
                            await fs.CopyToAsync(output, 65536, ctx.CancellationToken);
                        }
                    }
                    catch (OperationCanceledException) { }
                    catch (System.IO.IOException) { }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Debug.WriteLine($"[/api/bgvideo error] {ex.Message}");
                    }
                })
                .WithAction("/api/current_lyric", HttpVerbs.Get, async ctx =>
                {
                    ApplyNoCacheHeaders(ctx);
                    try
                    {
                        ctx.Response.StatusCode = 200;
                        ctx.Response.ContentType = "application/json; charset=utf-8";
                        string safeText = System.Text.Json.JsonEncodedText.Encode(LiveStreamState.Text ?? "").ToString();
                        string safeRef = System.Text.Json.JsonEncodedText.Encode(LiveStreamState.Reference ?? "").ToString();
                        string safeMode = System.Text.Json.JsonEncodedText.Encode(LiveStreamState.DisplayMode ?? "GreenScreen").ToString();
                        string safeFont = System.Text.Json.JsonEncodedText.Encode(LiveStreamState.TanglishFont ?? "YouTube Sans Medium").ToString();

                        string json = $"{{\"Text\":\"{safeText}\",\"Reference\":\"{safeRef}\",\"DisplayMode\":\"{safeMode}\",\"TanglishFont\":\"{safeFont}\",\"text\":\"{safeText}\",\"reference\":\"{safeRef}\",\"displayMode\":\"{safeMode}\",\"tanglishFont\":\"{safeFont}\",\"lyric\":\"{safeText}\",\"header\":\"{safeRef}\"}}";
                        await ctx.SendStringAsync(json, "application/json", System.Text.Encoding.UTF8);
                    }
                    catch
                    {
                        try
                        {
                            ctx.Response.StatusCode = 200;
                            ctx.Response.ContentType = "application/json; charset=utf-8";
                            string fallbackJson = "{\"Text\":\"\",\"Reference\":\"\",\"DisplayMode\":\"GreenScreen\",\"text\":\"\",\"reference\":\"\",\"displayMode\":\"GreenScreen\",\"lyric\":\"\",\"header\":\"\"}";
                            await ctx.SendStringAsync(fallbackJson, "application/json", System.Text.Encoding.UTF8);
                        }
                        catch { }
                    }
                })
                // --- DUAL EDITOR TOGGLE API ---
                .WithAction("/api/toggleDualEditor", HttpVerbs.Any, async ctx =>
                {
                    ApplyNoCacheHeaders(ctx);
                    string mode = ctx.Request.QueryString["enabled"] ?? ctx.Request.QueryString["mode"] ?? ctx.Request.QueryString["state"];
                    bool isChecked = false;
                    if (!string.IsNullOrEmpty(mode))
                    {
                        isChecked = (mode.Equals("true", StringComparison.OrdinalIgnoreCase) || mode == "1");
                    }

                    Application.Current.Dispatcher.Invoke(() =>
                    {
                        foreach (Window window in Application.Current.Windows)
                        {
                            if (window is MainWindow mainWin)
                            {
                                mainWin.chkDualEditor.IsChecked = isChecked;
                                mainWin.ChkDualEditor_Click(null, null);
                                break;
                            }
                        }
                    });

                    string json = JsonSerializer.Serialize(new { status = "OK", dualEditor = isChecked });
                    await ctx.SendStringAsync(json, "application/json", System.Text.Encoding.UTF8);
                })
                .WithAction("/action/toggleDualEditor", HttpVerbs.Any, async ctx =>
                {
                    string mode = ctx.Request.QueryString["enabled"] ?? ctx.Request.QueryString["mode"] ?? ctx.Request.QueryString["state"];
                    bool isChecked = (mode == "true" || mode == "1");

                    Application.Current.Dispatcher.Invoke(() =>
                    {
                        foreach (Window window in Application.Current.Windows)
                        {
                            if (window is MainWindow mainWin)
                            {
                                mainWin.chkDualEditor.IsChecked = isChecked;
                                mainWin.ChkDualEditor_Click(null, null);
                                break;
                            }
                        }
                    });

                    await ctx.SendStringAsync("OK", "text/plain", System.Text.Encoding.UTF8);
                })
                // 4. Serve the actual Web App HTML to the phone!
                .WithAction("/", HttpVerbs.Get, async ctx => { await ctx.SendStringAsync(GetHtmlInterface(), "text/html", System.Text.Encoding.UTF8); });

            _server.RunAsync();
        }

        public static void Stop()
        {
            if (_server != null) { _server.Dispose(); _server = null; }
        }

        public static string GetLocalIPAddress()
        {
            var host = Dns.GetHostEntry(Dns.GetHostName());
            foreach (var ip in host.AddressList) { if (ip.AddressFamily == AddressFamily.InterNetwork) return ip.ToString(); }
            return "127.0.0.1";
        }

        // The True Mobile Web App (HTML/CSS/JS)
        // The True Mobile Web App (HTML/CSS/JS)
        private static string GetHtmlInterface()
        {
            return @"
<!DOCTYPE html>
<html>
<head>
    <meta name='viewport' content='width=device-width, initial-scale=1, maximum-scale=1, user-scalable=0'/>
    <style>
        body { background-color: #0F111A; color: white; font-family: 'Segoe UI', sans-serif; margin: 0; padding: 20px; padding-bottom: 80px; display: flex; flex-direction: column; align-items: center; }
        h2 { color: #6C5DD3; margin-top: 0; }
        
        .tab-view { width: 100%; max-width: 400px; display: none; flex-direction: column; align-items: center; }
        .active-tab { display: flex; }
        
        .bottom-nav { position: fixed; bottom: 0; left: 0; width: 100%; height: 60px; background: #1C1E30; display: flex; box-shadow: 0 -5px 15px rgba(0,0,0,0.5); z-index: 100; }
        .nav-btn { flex: 1; background: transparent; color: gray; border: none; font-size: 16px; font-weight: bold; cursor: pointer; transition: 0.2s; }
        .nav-btn.active { color: #00E5FF; border-top: 3px solid #00E5FF; background: rgba(0, 229, 255, 0.1); }

        input { width: 100%; max-width: 400px; padding: 15px; border-radius: 10px; border: none; background: #1C1E30; color: white; font-size: 16px; margin-bottom: 12px; font-weight: bold; box-sizing: border-box; }
        #songList { width: 100%; max-height: 250px; overflow-y: auto; background: #1C1E30; border-radius: 10px; display: none; margin-bottom: 20px; box-sizing: border-box; border: 1px solid #2D3047; }
        .song-item { padding: 15px; border-bottom: 1px solid #2D3047; cursor: pointer; font-size: 15px; }
        .song-item:hover, .song-item:active { background: #6C5DD3; }

        .switch-container { display: flex; align-items: center; justify-content: space-between; width: 100%; background: transparent; padding: 10px 0; box-sizing: border-box; }
        .switch-label { font-size: 16px; font-weight: bold; color: white; }
        .switch { position: relative; display: inline-block; width: 50px; height: 28px; }
        .switch input { opacity: 0; width: 0; height: 0; }
        .slider { position: absolute; cursor: pointer; top: 0; left: 0; right: 0; bottom: 0; background-color: #2D3047; transition: .4s; border-radius: 34px; }
        .slider:before { position: absolute; content: ''; height: 20px; width: 20px; left: 4px; bottom: 4px; background-color: white; transition: .4s; border-radius: 50%; }
        input:checked + .slider { background-color: #6C5DD3; }
        input:checked + .slider:before { transform: translateX(22px); }

        #lyricsGrid { display: grid; grid-template-columns: 1fr 1fr; gap: 10px; width: 100%; max-width: 400px; margin-bottom: 50px; }
        .lyric-btn { background-color: #2D3047; color: white; border: none; border-radius: 10px; padding: 15px; font-size: 14px; font-weight: bold; box-shadow: 0 4px 6px rgba(0,0,0,0.3); transition: 0.1s; white-space: pre-wrap; word-break: break-word; }
        .lyric-btn:active { background-color: #00B478; transform: scale(0.95); }
        .lyric-btn-pres { grid-column: span 2; font-size: 16px; padding: 20px; background-color: #0085FF; } 
        .active-lyric { background-color: #00B478 !important; }

        .wipe-btn { width: 48%; padding: 15px; border-radius: 10px; font-weight: bold; border: none; color: white; cursor: pointer; transition: 0.1s; box-sizing: border-box; }
        .wipe-btn:active { transform: scale(0.95); }

        #pasteArea { display: none; width: 100%; margin-bottom: 20px; }
        textarea { width: 100%; height: 150px; background: #1C1E30; color: white; font-family: 'Segoe UI', sans-serif; font-size: 14px; padding: 15px; border-radius: 10px; border: 1px solid #6C5DD3; resize: vertical; box-sizing: border-box; margin-bottom: 10px; }
        .toggle-btn { background: transparent; color: #00E5FF; border: none; font-size: 14px; cursor: pointer; margin-bottom: 20px; font-weight: bold; text-decoration: underline; }

        .bible-control-row { display: flex; width: 100%; gap: 10px; margin-bottom: 20px; }
        .bible-btn { flex: 1; background: #2D3047; color: white; border: none; border-radius: 10px; padding: 15px; font-weight: bold; font-size: 16px; }
        .bible-btn:active { background: #00B478; }
        #chapterList { width: 100%; display: flex; flex-direction: column; gap: 10px; }
        .verse-item { background: #1C1E30; padding: 15px; border-radius: 10px; border-left: 4px solid #2D3047; color: white; font-size: 15px; cursor: pointer; }
        .verse-item.active-verse { border-left-color: #6C5DD3; background: #2D3047; }
    </style>
</head>
<body>
    <h2>Rehoboth Remote</h2>
    
    <div style='display: flex; justify-content: space-between; width: 100%; max-width: 400px; margin-bottom: 10px;'>
        <button class='wipe-btn' style='background-color: #00B478;' onclick='fetch(""/action/greenscreen"")'>🟩 Green Screen</button>
        <button class='wipe-btn' style='background-color: #6C5DD3;' onclick='fetch(""/action/theme"")'>✨ Theme Loop</button>
    </div>


    <!-- SONG DASHBOARD TAB -->
    <div id='tabSongs' class='tab-view active-tab'>
        <input type='text' id='searchInput' placeholder='🔍 Search Songs in Database...' oninput='onSearchInput()' onkeyup='onSearchInput()'/>
        <div id='songList'></div>

        <button class='toggle-btn' id='togglePasteBtn' onclick='togglePasteBox()'>+ Paste New Song Lyrics</button>
        
        <div id='pasteArea' style='display: none;'>
            <textarea id='lyricsInput' placeholder='Primary lyrics (Tamil)...'></textarea>
            <textarea id='secondaryLyricsInput' placeholder='Secondary lyrics (Tanglish)...' style='display: none;'></textarea>
            
            <button class='wipe-btn' id='btnSubmitSong' style='background-color: #6C5DD3; width: 100%;' onclick='submitPastedSong()'>🚀 SEND &amp; SUBMIT</button>
        </div>

        <div style='width: 100%; background: #1C1E30; border-radius: 10px; margin-bottom: 20px; padding: 5px 15px; box-sizing: border-box;'>
            <div class='switch-container' style='border-bottom: 1px solid #2D3047;'>
                <span class='switch-label'>Presentation Mode</span>
                <label class='switch'><input type='checkbox' id='presToggle' onchange='togglePresMode()'><span class='slider'></span></label>
            </div>
            <div class='switch-container' style='border-bottom: 1px solid #2D3047;'>
                <span class='switch-label' style='color: #00E5FF;'>Multilingual Live</span>
                <label class='switch'><input type='checkbox' id='multiToggle' onchange='toggleLangMode(""multi"")'><span class='slider'></span></label>
            </div>
            <div class='switch-container' style='border-bottom: 1px solid #2D3047;'>
                <span class='switch-label' style='color: #FF9F43;'>I Don't Read Tamil</span>
                <label class='switch'><input type='checkbox' id='opToggle' onchange='toggleLangMode(""op"")'><span class='slider'></span></label>
            </div>
            <div class='switch-container'>
                <span class='switch-label' style='color: #A0A5C0;'>Dual Editor</span>
                <label class='switch'><input type='checkbox' id='dualToggle' onchange='toggleDualEditor()'><span class='slider'></span></label>
            </div>
        </div>

        <h3 id='currentSongLabel' style='color: #00E5FF; display: none; width: 100%;'></h3>
        <div id='lyricsGrid'></div>
    </div>

    <!-- BIBLE DASHBOARD TAB -->
    <div id='tabBible' class='tab-view'>
        <input type='text' id='bibleSearch' placeholder='🔍 Search Verses (e.g. Gen 1 1)' onkeypress='handleBibleSearch(event)'/>
        
        <div style='width: 100%; background: #1C1E30; border-radius: 10px; margin-bottom: 20px; padding: 5px 15px; box-sizing: border-box;'>
            <div class='switch-container' style='border-bottom: 1px solid #2D3047;'>
                <span class='switch-label'>Tamil Bible</span>
                <label class='switch'><input type='checkbox' id='chkMobTamil' checked onchange='toggleBibleLang(""tamil"")'><span class='slider'></span></label>
            </div>
            <div class='switch-container' style='border-bottom: 1px solid #2D3047;'>
                <span class='switch-label'>English Bible</span>
                <label class='switch'><input type='checkbox' id='chkMobEnglish' onchange='toggleBibleLang(""english"")'><span class='slider'></span></label>
            </div>
            <div class='switch-container' style='border-bottom: 1px solid #2D3047;'>
                <span class='switch-label'>Hindi Bible</span>
                <label class='switch'><input type='checkbox' id='chkMobHindi' onchange='toggleBibleLang(""hindi"")'><span class='slider'></span></label>
            </div>
            <div class='switch-container'>
                <span class='switch-label'>Marathi Bible</span>
                <label class='switch'><input type='checkbox' id='chkMobMarathi' onchange='toggleBibleLang(""marathi"")'><span class='slider'></span></label>
            </div>
        </div>

        <div id='chapterList'></div>
    </div>

    <div class='bottom-nav'>
        <button id='navSongs' class='nav-btn active' onclick='switchTab(""Songs"")'>🎵 SONGS</button>
        <button id='navBible' class='nav-btn' onclick='switchTab(""Bible"")'>📖 BIBLE</button>
    </div>

    <script>
        function switchTab(tab) {
            document.getElementById('tabSongs').classList.remove('active-tab');
            document.getElementById('tabBible').classList.remove('active-tab');
            document.getElementById('navSongs').classList.remove('active');
            document.getElementById('navBible').classList.remove('active');
            document.getElementById('tab' + tab).classList.add('active-tab');
            document.getElementById('nav' + tab).classList.add('active');
        }

        let currentBibleBtn = null;
        async function handleBibleSearch(e) {
            if (e.key === 'Enter') {
                let query = document.getElementById('bibleSearch').value;
                if (!query) return;
                let list = document.getElementById('chapterList');
                list.innerHTML = '<p style=""color:gray;"">Loading chapter...</p>';
                let res = await fetch('/api/biblesearch?q=' + encodeURIComponent(query));
                let verses = await res.json();
                list.innerHTML = '';
                verses.forEach((v, index) => {
                    let div = document.createElement('div');
                    div.className = 'verse-item';
                    div.innerHTML = v;
                    div.onclick = () => {
                        if (currentBibleBtn) currentBibleBtn.classList.remove('active-verse');
                        div.classList.add('active-verse');
                        currentBibleBtn = div;
                        fetch('/action/biblejump?index=' + index);
                    };
                    list.appendChild(div);
                });
            }
        }

        let currentActiveBtn = null;
        let currentLoadedSong = '';
        let searchDebounce = null;

        function onSearchInput() {
            clearTimeout(searchDebounce);
            searchDebounce = setTimeout(performSongSearch, 200);
        }

        async function performSongSearch() {
            let query = (document.getElementById('searchInput').value || '').trim();
            let list = document.getElementById('songList');
            if (query.length === 0) {
                list.innerHTML = '';
                list.style.display = 'none';
                return;
            }
            try {
                let res = await fetch('/api/search?q=' + encodeURIComponent(query));
                if (res.ok) {
                    let results = await res.json();
                    list.innerHTML = '';
                    if (results && results.length > 0) {
                        list.style.display = 'block';
                        results.forEach(item => {
                            let title = (typeof item === 'string') ? item : (item.title || item.Title || '');
                            if (!title) return;
                            let div = document.createElement('div');
                            div.className = 'song-item';
                            div.innerText = title;
                            div.onclick = () => selectSongFromSearch(title);
                            list.appendChild(div);
                        });
                    } else {
                        list.style.display = 'none';
                    }
                }
            } catch (err) {
                console.error('Song search error:', err);
            }
        }

        // When a user selects a song from the search results, instantly fetch its lyrics
        // and populate them into the main textarea so the user can edit the song directly from mobile.
        async function selectSongFromSearch(title) {
            currentLoadedSong = title;
            document.getElementById('searchInput').value = title;
            document.getElementById('songList').style.display = 'none';
            document.getElementById('currentSongLabel').innerText = 'Loading: ' + title;
            document.getElementById('currentSongLabel').style.display = 'block';

            // Ensure the main textarea container is visible so the user can edit directly from mobile!
            let pasteBox = document.getElementById('pasteArea');
            if (pasteBox) pasteBox.style.display = 'block';

            let grid = document.getElementById('lyricsGrid');
            if (grid) grid.innerHTML = '';

            try {
                // 1. Fetch raw lyrics from SQLite database
                let rawRes = await fetch('/api/rawsong?song=' + encodeURIComponent(title));
                let rawData = await rawRes.json();

                // 2. Populate the main textarea (Tamil / Primary)
                document.getElementById('lyricsInput').value = rawData.primary || '';

                // 3. Populate the secondary textarea (Tanglish)
                let secondaryInput = document.getElementById('secondaryLyricsInput');
                secondaryInput.value = rawData.secondary || '';

                // 4. Update Dual Editor toggle switch based on Tanglish content
                let dualToggle = document.getElementById('dualToggle');
                if (rawData.secondary && rawData.secondary.trim().length > 0) {
                    dualToggle.checked = true;
                    secondaryInput.style.display = 'block';
                } else {
                    dualToggle.checked = false;
                    secondaryInput.style.display = 'none';
                }

                // 5. Notify desktop PC to select song
                await fetch('/action/selectsong?song=' + encodeURIComponent(title));

                // 6. Download the generated 42 buttons from the PC
                setTimeout(async () => {
                    let res = await fetch('/api/current_lyrics');
                    let stanzas = await res.json();
                    document.getElementById('currentSongLabel').innerText = title;
                    let isPres = document.getElementById('presToggle').checked;
                    buildButtons(stanzas, isPres, grid);
                }, 500);

            } catch (err) {
                console.error('Error fetching song lyrics:', err);
                document.getElementById('currentSongLabel').innerText = 'Error loading lyrics: ' + title;
            }
        }

        async function loadSong(name) {
            await selectSongFromSearch(name);
        }

        function togglePasteBox() {
            let box = document.getElementById('pasteArea');
            if (!box) return;
            let isVisible = (box.style.display === 'block' || window.getComputedStyle(box).display === 'block');
            box.style.display = isVisible ? 'none' : 'block';
        }

        async function toggleDualEditor() {
            let isChecked = document.getElementById('dualToggle').checked;
            let secBox = document.getElementById('secondaryLyricsInput');
            if (secBox) {
                secBox.style.display = isChecked ? 'block' : 'none';
            }
            try {
                await fetch('/api/toggleDualEditor?enabled=' + isChecked);
            } catch (e) {
                console.error('Error syncing dual editor:', e);
            }
        }

        // Flawless Single-Button Submit Engine
        async function submitPastedSong() {
            let primaryText = document.getElementById('lyricsInput').value;
            let secondaryText = document.getElementById('secondaryLyricsInput').value;
            let isDual = document.getElementById('dualToggle').checked;
            
            if (primaryText.trim().length === 0) return;
            
            let payload = primaryText;
            if (isDual && secondaryText.trim().length > 0) {
                payload += ""\n===TANGLISH===\n"" + secondaryText;
            }

            // 1. Send text to PC
            await fetch('/action/pastelyrics', { method: 'POST', body: payload });
            
            // 2. Command the PC to process it and return the buttons!
            submitOnPC();
        }

        async function submitOnPC() {
            await fetch('/action/submit');
            currentLoadedSong = ''; 
            document.getElementById('songList').style.display = 'none';
            document.getElementById('currentSongLabel').innerText = 'Unsaved Song (Live)';
            document.getElementById('currentSongLabel').style.display = 'block';
            let grid = document.getElementById('lyricsGrid');
            grid.innerHTML = ''; 
            setTimeout(async () => {
                let res = await fetch('/api/current_lyrics');
                let stanzas = await res.json();
                let isPres = document.getElementById('presToggle').checked;
                buildButtons(stanzas, isPres, grid);
            }, 500);
        }

        async function togglePresMode() {
            let isPres = document.getElementById('presToggle').checked;
            await fetch('/action/togglepres?mode=' + isPres);
            if (currentLoadedSong) selectSongFromSearch(currentLoadedSong); 
            else submitOnPC();
        }

        async function toggleLangMode(target) {
            if (target === 'dual') {
                await toggleDualEditor();
                return;
            }
            let isChecked = document.getElementById(target + 'Toggle').checked;
            await fetch('/action/togglelang?target=' + target + '&mode=' + isChecked);
            if (currentLoadedSong) selectSongFromSearch(currentLoadedSong); 
            else submitOnPC();
        }

        async function toggleBibleLang(lang) {
            let checkboxId = 'chkMob' + lang.charAt(0).toUpperCase() + lang.slice(1);
            let isChecked = document.getElementById(checkboxId).checked;
            await fetch('/action/biblelang?lang=' + lang + '&state=' + isChecked);
            let searchBox = document.getElementById('bibleSearch');
            if (searchBox.value.trim() !== '') handleBibleSearch({ key: 'Enter' });
        }

        function buildButtons(stanzas, isPres, grid) {
            stanzas.forEach((stanza, index) => {
                let btn = document.createElement('button');
                btn.className = isPres ? 'lyric-btn lyric-btn-pres' : 'lyric-btn';
                
                let parser = new DOMParser();
                btn.innerText = parser.parseFromString(stanza, 'text/html').body.textContent; 
                
                btn.onclick = () => {
                    if (currentActiveBtn) currentActiveBtn.classList.remove('active-lyric');
                    btn.classList.add('active-lyric');
                    currentActiveBtn = btn;
                    fetch('/action/clicklyric?index=' + index); 
                };
                grid.appendChild(btn);
            });
        }
    </script>
</body>
</html>
";
        }

        private static string GetLiveStreamHtml()
        {
            return @"<!DOCTYPE html>
<html>
<head>
    <meta charset='utf-8' />
    <meta name='viewport' content='width=device-width, initial-scale=1.0' />
    <title>Rehoboth Live Stream</title>
    <style>
        @font-face {
            font-family: 'BalooThambi';
            src: url('BalooThambi.ttf') format('truetype');
        }
        html, body {
            margin: 0;
            padding: 0;
            width: 100vw;
            height: 100vh;
            overflow: hidden;
            transition: background-color 0.3s ease-in-out;
        }

        /* Responsive Reference Tag */
        #referenceText {
            display: none;
            font-family: 'BalooThambi', 'Segoe UI', Arial, sans-serif;
            font-size: clamp(16px, 2.5vw, 5vh);
            color: #FFD700;
            opacity: 0.85;
            font-weight: bold;
            margin-bottom: 10px;
            text-transform: uppercase;
            letter-spacing: 1px;
            text-shadow: 2px 2px 6px rgba(0, 0, 0, 0.9);
            max-width: 90vw;
            word-wrap: break-word;
            line-height: 1.2;
        }

        /* Base lyrics container constraints */
        .lyrics {
            font-family: 'BalooThambi', 'Segoe UI', Arial, sans-serif;
            font-weight: 700;
            color: white;
            font-size: clamp(24px, 4.5vw, 8vh);
            line-height: 1.4;
            max-width: 90vw;
            max-height: 90vh;
            overflow: hidden;
            word-wrap: break-word;
            text-wrap: balance;
            text-align: center;
            margin: 0;
        }

        /* Looping Green Screen Background Video Layer */
        #bgVideo {
            position: fixed;
            top: 0;
            left: 0;
            width: 100vw;
            height: 100vh;
            object-fit: cover;
            z-index: 0;
            display: none;
            pointer-events: none;
        }

        /* Green Screen Mode (Lower Third) */
        body.greenscreen {
            background-color: #00ff00;
            background-image: none;
        }
        body.greenscreen.transparent {
            background-color: transparent !important;
            background-image: none !important;
        }
        body.greenscreen .strip-container {
            position: absolute;
            bottom: 5%;
            left: 5%;
            right: 5%;
            max-height: 30vh;
            text-align: center;
            display: flex;
            flex-direction: column;
            align-items: center;
            justify-content: center;
            background-color: rgba(0, 0, 0, 0.65);
            border-radius: 12px;
            padding: 1.5vh 3vw;
            box-sizing: border-box;
            z-index: 10;
            opacity: 0;
            transition: opacity 0.3s ease-in-out;
        }
        body.greenscreen #referenceText {
            text-align: center;
        }
        body.greenscreen .lyrics {
            font-family: 'BalooThambi', 'Segoe UI', Arial, sans-serif;
            font-weight: 700;
            color: white;
            font-size: clamp(20px, 3.8vw, 6vh);
            text-shadow: 2px 2px 5px rgba(0, 0, 0, 0.8);
            margin: 0;
            line-height: 1.4;
            max-width: 90vw;
            max-height: 25vh;
            overflow: hidden;
            word-wrap: break-word;
            text-wrap: balance;
            text-align: center;
        }

        /* Presentation Mode (Center) */
        body.presentation {
            background-color: #000000;
            background-size: cover;
            background-position: center center;
            background-repeat: no-repeat;
        }
        body.presentation.transparent {
            background-color: transparent !important;
        }
        body.presentation .strip-container {
            position: absolute;
            top: 0;
            left: 0;
            width: 100vw;
            height: 100vh;
            margin: 0;
            padding: 0;
            display: flex;
            flex-direction: column;
            justify-content: center;
            align-items: center;
            text-align: center;
            background-color: transparent !important;
            box-sizing: border-box;
            opacity: 0;
            transition: opacity 0.3s ease-in-out;
        }
        body.presentation #referenceText {
            text-align: center;
        }
        body.presentation .lyrics {
            font-family: 'BalooThambi', 'Segoe UI', Arial, sans-serif;
            font-weight: 700;
            color: white;
            font-size: clamp(24px, 4.5vw, 8vh);
            text-shadow: 3px 3px 12px rgba(0, 0, 0, 0.95), 0 0 25px rgba(0, 0, 0, 0.85);
            margin: 0;
            line-height: 1.4;
            max-width: 90vw;
            max-height: 85vh;
            overflow: hidden;
            word-wrap: break-word;
            text-wrap: balance;
            text-align: center;
        }

        .verse-block {
            margin-bottom: 1.5vh;
            max-width: 100%;
        }

        /* Tanglish Text Rendering */
        .tanglish-text, .tanglish, .lyrics.tanglish, span.tanglish, span.tanglish-text {
            font-family: 'YouTube Sans Medium', 'YouTube Sans', 'Roboto', 'Helvetica', sans-serif;
            font-weight: 500;
        }

        /* Sleek Lower-Third Bible Card (Green Screen Mode) */
        body.greenscreen .strip-container.bible-card {
            left: 6%;
            right: 6%;
            bottom: 3.5%;
            max-height: 34vh;
            align-items: flex-start;
            text-align: left;
            background: linear-gradient(135deg, rgba(15, 23, 42, 0.92), rgba(30, 41, 59, 0.90));
            border-left: 6px solid #38BDF8;
            border-radius: 14px;
            padding: 18px 28px;
            box-shadow: 0 12px 32px rgba(0, 0, 0, 0.55);
            transform: translateY(220px);
            opacity: 0;
            transition: transform 0.35s cubic-bezier(0.22, 1, 0.36, 1), opacity 0.35s cubic-bezier(0.22, 1, 0.36, 1);
        }
        body.greenscreen .strip-container.bible-card.visible {
            transform: translateY(0);
            opacity: 1;
        }
        body.greenscreen .strip-container.bible-card #referenceText {
            display: inline-block;
            text-align: left;
            font-size: clamp(14px, 1.5vw, 2.2vh);
            font-weight: 800;
            letter-spacing: 0.04em;
            color: #38BDF8;
            background: rgba(56, 189, 248, 0.14);
            border: 1px solid rgba(56, 189, 248, 0.38);
            border-radius: 6px;
            padding: 4px 12px;
            margin-bottom: 10px;
        }
        body.greenscreen .strip-container.bible-card .lyrics {
            text-align: left;
            align-self: stretch;
            max-width: 100%;
            font-size: clamp(18px, 2.8vw, 4.4vh);
            line-height: 1.25;
        }
    </style>
</head>
<body class='greenscreen'>
    <video id='bgVideo' autoplay loop muted playsinline></video>
    <div class='strip-container' id='stripContainer'>
        <div id='referenceText'></div>
        <div class='lyrics' id='liveText'></div>
    </div>
    <script>
        const urlParams = new URLSearchParams(window.location.search);
        const isTransparent = urlParams.get('bg') === 'transparent' || urlParams.get('transparent') === 'true';
        if (isTransparent) {
            document.body.classList.add('transparent');
        }

        let customSize = urlParams.get('size');
        if (customSize) {
            if (!isNaN(customSize)) customSize += 'px';
            const ltEl = document.getElementById('liveText');
            if (ltEl) ltEl.style.fontSize = customSize;
        }

        const bgVideo = document.getElementById('bgVideo');
        if (bgVideo) {
            bgVideo.onerror = function() {
                bgVideo.style.display = 'none';
            };
        }

        let currentMode = '';
        let lastRenderMode = '';
        let lastContent = null;
        let lastLangFilter = null;
        let lastRef = null;
        let lastThemeSig = '';
        let lastThemeVersion = null;
        let lastLineSpacing = null;
        let lastTanglishFont = null;
        let lastBgVideoUrl = '';
        let hideStripTimer = null;

        async function pollLiveLyric() {
            try {
                const res = await fetch('/api/currentlyric', { cache: 'no-store' });
                if (!res.ok) return;

                const data = await res.json();
                if (!data) return;

                // Null-safe field extraction
                const text = (data.Text != null) ? String(data.Text) : ((data.text != null) ? String(data.text) : ((data.lyric != null) ? String(data.lyric) : ''));
                const primaryText = (data.PrimaryText != null) ? String(data.PrimaryText) : ((data.primaryText != null) ? String(data.primaryText) : '');
                const tanglishText = (data.TanglishText != null) ? String(data.TanglishText) : ((data.tanglishText != null) ? String(data.tanglishText) : '');
                const ref = (data.Reference != null) ? String(data.Reference).trim() : ((data.reference != null) ? String(data.reference).trim() : ((data.header != null) ? String(data.header).trim() : ''));
                const isBible = !!(data.IsBible ?? data.isBible ?? false);
                const rawLineSpacing = Number(data.StripLineSpacing ?? data.stripLineSpacing ?? 1.2);
                const lineSpacing = (!isNaN(rawLineSpacing) && rawLineSpacing >= 1.0 && rawLineSpacing <= 2.5) ? rawLineSpacing : 1.2;
                const mode = (data.BrowserDisplayMode || data.browserDisplayMode || data.DisplayMode || data.displayMode || 'GreenScreen');
                const langFilter = (data.BrowserLanguageFilter || data.browserLanguageFilter || 'Both');
                const gsBgMode = (data.GreenScreenBgMode || data.greenScreenBgMode || 'Green');
                const videoVer = (data.VideoVersion != null) ? String(data.VideoVersion) : ((data.videoVersion != null) ? String(data.videoVersion) : '0');
                const themeType = (data.ThemeType || data.themeType || 'Gradient');
                const themeColor1 = (data.ThemeColor1 || data.themeColor1 || '#0f2027');
                const themeColor2 = (data.ThemeColor2 || data.themeColor2 || '#2c5364');
                const themeVer = (data.ThemeVersion != null) ? String(data.ThemeVersion) : ((data.themeVersion != null) ? String(data.themeVersion) : '1');
                const tanglishFont = (data.TanglishFont || data.tanglishFont || 'YouTube Sans Medium').trim();

                // 1. Instant BrowserDisplayMode & Presentation Theme switching (Image via /api/bgimage, Gradient, or Solid)
                const themeSig = `${mode}|${gsBgMode}|${themeType}|${themeColor1}|${themeColor2}|${themeVer}`;
                if (mode !== currentMode || themeSig !== lastThemeSig) {
                    const prevMode = currentMode;
                    currentMode = mode;
                    lastThemeSig = themeSig;

                    if (mode === 'Presentation') {
                        document.body.classList.remove('greenscreen');
                        document.body.classList.add('presentation');
                        if (isTransparent) {
                            document.body.style.backgroundColor = 'transparent';
                            document.body.style.backgroundImage = 'none';
                        } else if (themeType === 'Image') {
                            document.body.style.backgroundColor = '#000000';
                            if (themeVer !== lastThemeVersion || prevMode !== 'Presentation') {
                                lastThemeVersion = themeVer;
                                document.body.style.backgroundImage = 'url(/api/bgimage?v=' + encodeURIComponent(themeVer) + ')';
                            }
                        } else if (themeType === 'Solid') {
                            lastThemeVersion = themeVer;
                            document.body.style.backgroundColor = themeColor1;
                            document.body.style.backgroundImage = 'none';
                        } else {
                            lastThemeVersion = themeVer;
                            document.body.style.backgroundColor = themeColor1;
                            document.body.style.backgroundImage = 'linear-gradient(135deg, ' + themeColor1 + ', ' + themeColor2 + ')';
                        }
                    } else {
                        // GreenScreen lower-third strip mode: black fallback under video, chroma green otherwise
                        document.body.classList.remove('presentation');
                        document.body.classList.add('greenscreen');
                        document.body.style.backgroundImage = 'none';
                        if (!isTransparent) {
                            document.body.style.backgroundColor = (gsBgMode === 'Video') ? '#000000' : '#00ff00';
                        }
                    }
                }

                // 1b. Green Screen Looping Video Layer
                if (bgVideo) {
                    const showVideo = (mode === 'GreenScreen' && gsBgMode === 'Video' && !isTransparent);
                    if (showVideo) {
                        const desiredSrc = '/api/bgvideo?v=' + encodeURIComponent(videoVer);
                        bgVideo.style.display = 'block';
                        if (lastBgVideoUrl !== desiredSrc) {
                            lastBgVideoUrl = desiredSrc;
                            bgVideo.src = desiredSrc;
                            bgVideo.load();
                            bgVideo.play().catch(() => {});
                        } else if (bgVideo.paused) {
                            bgVideo.play().catch(() => {});
                        }
                    } else {
                        bgVideo.style.display = 'none';
                        if (!bgVideo.paused) {
                            bgVideo.pause();
                        }
                    }
                }

                const strip = document.getElementById('stripContainer');
                const liveText = document.getElementById('liveText');
                const refBox = document.getElementById('referenceText');
                const isGsBibleCard = (mode === 'GreenScreen' && isBible);

                // 2. Determine HTML content according to mode + Bible primary-only rule + BrowserLanguageFilter
                const tamilRegex = /[\u0B80-\u0BFF]/;
                let effectiveHtml = text;
                if (isGsBibleCard) {
                    effectiveHtml = primaryText || text;
                } else if (langFilter === 'TamilOnly') {
                    effectiveHtml = primaryText || text;
                } else if (langFilter === 'TanglishOnly') {
                    if (tanglishText && tanglishText.trim().length > 0) {
                        effectiveHtml = tanglishText;
                    } else if (primaryText && !tamilRegex.test(primaryText.replace(/<[^>]+>/g, ''))) {
                        effectiveHtml = primaryText;
                    } else if (!primaryText && text && !tamilRegex.test(text.replace(/<[^>]+>/g, ''))) {
                        effectiveHtml = text;
                    } else if (isBible && text) {
                        effectiveHtml = text;
                    } else {
                        effectiveHtml = '';
                    }
                }

                const hasContent = !!(effectiveHtml && effectiveHtml.trim().length > 0);

                // 3. Dynamic Reference update (hold badge text during Bible slide-out so Esc never flashes empty pill)
                if (refBox && ref !== lastRef) {
                    lastRef = ref;
                    if (ref) {
                        refBox.innerText = ref;
                        refBox.style.display = isGsBibleCard ? 'inline-block' : 'block';
                    } else if (hasContent || !strip || !strip.classList.contains('bible-card') || !strip.classList.contains('visible')) {
                        refBox.innerText = '';
                        refBox.style.display = 'none';
                    }
                }

                // 4. Dynamic Text DOM, Bible Card Slide Animation & Line Spacing update (no location.reload)
                if (strip && liveText) {
                    if (lastLineSpacing !== lineSpacing || lastRenderMode !== mode) {
                        lastLineSpacing = lineSpacing;
                    }
                    liveText.style.lineHeight = (mode === 'GreenScreen') ? String(lineSpacing) : '1.4';

                    const fontChanged = (tanglishFont !== lastTanglishFont);
                    if (fontChanged) {
                        lastTanglishFont = tanglishFont;
                    }

                    const modeChanged = (mode !== lastRenderMode);
                    const effectiveLangKey = isGsBibleCard ? 'BiblePrimaryOnly' : langFilter;
                    if (effectiveHtml !== lastContent || effectiveLangKey !== lastLangFilter || fontChanged || modeChanged) {
                        lastContent = effectiveHtml;
                        lastLangFilter = effectiveLangKey;
                        lastRenderMode = mode;

                        if (hideStripTimer) {
                            clearTimeout(hideStripTimer);
                            hideStripTimer = null;
                        }

                        if (hasContent) {
                            liveText.innerHTML = effectiveHtml;
                            const tanglishFamily = `'${tanglishFont}', 'YouTube Sans Medium', 'Roboto', 'Helvetica', sans-serif`;

                            if (effectiveLangKey === 'TamilOnly') {
                                liveText.classList.remove('tanglish');
                                liveText.style.removeProperty('font-family');
                                liveText.style.removeProperty('font-weight');
                                liveText.querySelectorAll('.tanglish-text, .tanglish, span.tanglish, span.tanglish-text, .lang-divider, hr').forEach(el => {
                                    el.style.display = 'none';
                                });
                            } else if (effectiveLangKey === 'TanglishOnly') {
                                liveText.classList.add('tanglish');
                                liveText.style.setProperty('font-family', tanglishFamily, 'important');
                                liveText.style.setProperty('font-weight', '500', 'important');
                                liveText.style.setProperty('color', 'white', 'important');
                                liveText.querySelectorAll('.tamil-text, .lang-divider, hr').forEach(el => {
                                    el.style.display = 'none';
                                });
                                if (isBible) {
                                    const blocks = Array.from(liveText.querySelectorAll('.verse-block'));
                                    if (blocks.length > 1) {
                                        blocks.forEach(b => {
                                            if (tamilRegex.test(b.innerText || '')) b.style.display = 'none';
                                        });
                                    }
                                }
                                liveText.querySelectorAll('span, .verse-block, .tanglish-text, .tanglish').forEach(el => {
                                    if (el.style.display !== 'none') {
                                        el.classList.add('tanglish-text');
                                        el.style.setProperty('font-family', tanglishFamily, 'important');
                                        el.style.setProperty('font-weight', '500', 'important');
                                        el.style.setProperty('color', 'white', 'important');
                                    }
                                });
                            } else {
                                const hasTamil = tamilRegex.test(liveText.innerText || '');
                                if (!hasTamil) {
                                    liveText.classList.add('tanglish');
                                    liveText.style.setProperty('font-family', tanglishFamily, 'important');
                                    liveText.style.setProperty('font-weight', '500', 'important');
                                } else {
                                    liveText.classList.remove('tanglish');
                                    liveText.style.removeProperty('font-family');
                                    liveText.style.removeProperty('font-weight');
                                }
                                liveText.style.removeProperty('color');
                                liveText.querySelectorAll('span, .verse-block').forEach(s => {
                                    if (!tamilRegex.test(s.innerText || '') && (s.innerText || '').trim().length > 0) {
                                        s.classList.add('tanglish-text');
                                        s.style.setProperty('font-family', tanglishFamily, 'important');
                                        s.style.setProperty('font-weight', '500', 'important');
                                    }
                                });
                            }

                            if (isGsBibleCard) {
                                const wasBibleCardVisible = strip.classList.contains('bible-card') && strip.classList.contains('visible');
                                strip.style.removeProperty('opacity');
                                strip.classList.add('bible-card');
                                strip.style.display = 'flex';
                                if (!wasBibleCardVisible) {
                                    strip.classList.remove('visible');
                                    void strip.offsetWidth;
                                    requestAnimationFrame(() => {
                                        if (strip.classList.contains('bible-card')) {
                                            strip.classList.add('visible');
                                        }
                                    });
                                }
                            } else {
                                strip.classList.remove('bible-card', 'visible');
                                strip.style.display = 'flex';
                                requestAnimationFrame(() => {
                                    if (!strip.classList.contains('bible-card')) {
                                        strip.style.opacity = '1';
                                    }
                                });
                            }
                        } else {
                            if (strip.classList.contains('bible-card')) {
                                strip.style.removeProperty('opacity');
                                strip.classList.remove('visible');
                                hideStripTimer = setTimeout(() => {
                                    hideStripTimer = null;
                                    if (!lastContent || lastContent.trim().length === 0) {
                                        strip.style.display = 'none';
                                        strip.classList.remove('bible-card', 'visible');
                                        liveText.innerHTML = '';
                                        if (refBox) {
                                            refBox.innerText = '';
                                            refBox.style.display = 'none';
                                        }
                                    }
                                }, 360);
                            } else {
                                strip.classList.remove('visible');
                                strip.style.opacity = '0';
                                hideStripTimer = setTimeout(() => {
                                    hideStripTimer = null;
                                    if (!lastContent || lastContent.trim().length === 0) {
                                        strip.style.display = 'none';
                                        strip.classList.remove('bible-card', 'visible');
                                        liveText.innerHTML = '';
                                        if (refBox) {
                                            refBox.innerText = '';
                                            refBox.style.display = 'none';
                                        }
                                    }
                                }, 300);
                            }
                        }
                    }
                }
            } catch (err) {
                console.error('Live stream poll error:', err);
            }
        }

        setInterval(pollLiveLyric, 250);
        pollLiveLyric();
    </script>
</body>
</html>";
        }
    }
}

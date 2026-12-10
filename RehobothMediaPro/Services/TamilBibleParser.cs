using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;
using RehobothMediaPro.Helpers;

namespace RehobothMediaPro.Services
{
    public enum VoiceBibleActionType
    {
        None = 0,
        VerseReference = 1,
        NextVerse = 2,
        PreviousVerse = 3
    }

    public sealed class ParsedBibleDetection
    {
        public VoiceBibleActionType ActionType { get; set; } = VoiceBibleActionType.None;
        public string Book { get; set; } = "";
        public string TamilBookName { get; set; } = "";
        public string HindiBookName { get; set; } = "";
        public int Chapter { get; set; }
        public int Verse { get; set; }
        public string DisplayReference { get; set; } = "";
        public string VerseText { get; set; } = "";
        public string RawMatchedText { get; set; } = "";
    }

    /// <summary>
    /// Parses spoken Tamil, Hindi, colloquial spoken variants, and English/Tanglish/Hinglish Bible references.
    /// Maintains a rolling 2-chunk window (expiring after 12 seconds) so references split across
    /// speech chunks resolve cleanly.
    /// </summary>
    public sealed class TamilBibleParser
    {
        private readonly object _sync = new object();
        private string _previousChunk = "";
        private DateTime _previousChunkUtc = DateTime.MinValue;
        private readonly Dictionary<string, DateTime> _recentDetections = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);

        private static readonly string[] TamilBooksList = {
            "ஆதியாகமம்", "யாத்திராகமம்", "லேவியராகமம்", "எண்ணாகமம்", "உபாகமம்", "யோசுவா", "நியாயாதிபதிகள்", "ரூத்",
            "1 சாமுவேல்", "2 சாமுவேல்", "1 இராஜாக்கள்", "2 இராஜாக்கள்", "1 நாளாகமம்", "2 நாளாகமம்", "எஸ்றா", "நெகேமியா",
            "எஸ்தர்", "யோபு", "சங்கீதம்", "நீதிமொழிகள்", "பிரசங்கி", "உன்னதப்பாட்டு", "ஏசாயா", "எரேமியா",
            "புலம்பல்", "எசேக்கியேல்", "தானியேல்", "ஓசியா", "யோவேல்", "ஆமோஸ்", "ஒபதியா", "யோனா",
            "மீகா", "நாகூம்", "ஆபகூக்", "செப்பனியா", "ஆகாய்", "சகரியா", "மல்கியா", "மத்தேயு",
            "மாற்கு", "லூக்கா", "யோவான்", "அப்போஸ்தலர்", "ரோமர்", "1 கொரிந்தியர்", "2 கொரிந்தியர்", "கலாத்தியர்",
            "எபேசியர்", "பிலிப்பியர்", "கொலோசெயர்", "1 தெசலோனிக்கேயர்", "2 தெசலோனிக்கேயர்", "1 தீமோத்தேயு",
            "2 தீமோத்தேயு", "தீத்து", "பிலேமோன்", "எபிரெயர்", "யாக்கோபு", "1 பேதுரு", "2 பேதுரு", "1 யோவான்",
            "2 யோவான்", "3 யோவான்", "யூதா", "வெளிப்படுத்தின விசேஷம்"
        };

        private static readonly string[] HindiBooksList = {
            "उत्पत्ति", "निर्गमन", "लैव्यव्यवस्था", "गिनती", "व्यवस्थाविवरण", "यहोशू", "न्यायियों", "रूत",
            "1 शमूएल", "2 शमूएल", "1 राजा", "2 राजा", "1 इतिहास", "2 इतिहास", "एज्रा", "नहेमायाह",
            "एस्तेर", "अय्यूब", "भजन संहिता", "नीतिवचन", "सभोपदेशक", "श्रेष्ठगीत", "यशायाह", "यिर्मयाह",
            "विलापगीत", "यहेजकेल", "दानिय्येल", "होशे", "योएल", "आमोस", "ओबद्याह", "योना",
            "मीका", "नहूम", "हबक्कूक", "सपन्याह", "हाग्गै", "जकर्याह", "मलाकी", "मत्ती",
            "मरकुस", "लूका", "यूहन्ना", "प्रेरितों के काम", "रोमियों", "1 कुरिन्थियों", "2 कुरिन्थियों", "गलातियों",
            "इफिसियों", "फिलिप्पियों", "कुलुस्सियों", "1 थिस्सलुनीकियों", "2 थिस्सलुनीकियों", "1 तीमुथियुस",
            "2 तीमुथियुस", "तीतुस", "फिलेमोन", "इब्रानियों", "याकूब", "1 पतरस", "2 पतरस", "1 यूहन्ना",
            "2 यूहन्ना", "3 यूहन्ना", "यहूदा", "प्रकाशितवाक्य"
        };

        private static readonly Dictionary<string, string> BookAliases = BuildBookAliasDictionary();
        private static readonly Dictionary<string, int> UnitWords = BuildNumberWordsDictionary();

        private static readonly Dictionary<string, int> StandaloneTens = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
        {
            // Tamil tens
            { "இருபது", 20 }, { "இருவது", 20 },
            { "முப்பது", 30 }, { "முப்பத்து", 30 },
            { "நாற்பது", 40 }, { "நாப்பது", 40 },
            { "ஐம்பது", 50 }, { "அம்பது", 50 },
            { "அறுபது", 60 }, { "அருபது", 60 },
            { "எழுபது", 70 },
            { "எண்பது", 80 }, { "எம்பது", 80 },
            { "தொண்ணூறு", 90 },

            // English tens
            { "twenty", 20 }, { "thirty", 30 }, { "forty", 40 }, { "fifty", 50 },
            { "sixty", 60 }, { "seventy", 70 }, { "eighty", 80 }, { "ninety", 90 }
        };

        // Tamil compound prefixes (20..100+) sorted longest-first
        private static readonly (string Prefix, int Value)[] CompoundPrefixes = new[]
        {
            ("தொண்ணூற்றுப்", 90), ("தொண்ணூற்று", 90), ("தொண்ணூற்றி", 90), ("தொண்ணூத்து", 90), ("தொண்ணூத்தி", 90),
            ("நூற்றுப்", 100), ("நூற்றுப", 100), ("நூற்று", 100), ("நூற்றி", 100), ("நூத்தி", 100),
            ("இருபத்து", 20), ("இருபத்தி", 20), ("இருவத்து", 20), ("இருவத்தி", 20),
            ("முப்பத்து", 30), ("முப்பத்தி", 30),
            ("நாற்பத்து", 40), ("நாற்பத்தி", 40), ("நாப்பத்து", 40), ("நாப்பத்தி", 40),
            ("ஐம்பத்து", 50), ("ஐம்பத்தி", 50), ("அம்பத்து", 50), ("அம்பத்தி", 50),
            ("அறுபத்து", 60), ("அறுபத்தி", 60), ("அருபத்து", 60), ("அருபத்தி", 60),
            ("எழுபத்து", 70), ("எழுபத்தி", 70),
            ("எண்பத்து", 80), ("எண்பத்தி", 80), ("எம்பத்து", 80), ("எம்பத்தி", 80)
        };

        public void ResetContext()
        {
            lock (_sync)
            {
                _previousChunk = "";
                _previousChunkUtc = DateTime.MinValue;
            }
        }

        public ParsedBibleDetection ProcessVoiceChunk(
            string transcript,
            string preferredBibleLanguage,
            bool hasActiveVerse)
            => ProcessVoiceChunk(transcript, preferredBibleLanguage, VoiceSermonMode.Tamil, hasActiveVerse);

        public ParsedBibleDetection ProcessVoiceChunk(
            string transcript,
            string preferredBibleLanguage,
            VoiceSermonMode sermonMode,
            bool hasActiveVerse)
        {
            if (string.IsNullOrWhiteSpace(transcript)) return null;

            string combined;
            lock (_sync)
            {
                DateTime now = DateTime.UtcNow;
                bool prevValid = !string.IsNullOrWhiteSpace(_previousChunk) && (now - _previousChunkUtc).TotalSeconds <= 12.0;
                combined = prevValid ? ($"{_previousChunk} {transcript}").Trim() : transcript.Trim();

                _previousChunk = transcript.Trim();
                _previousChunkUtc = now;
            }

            ParsedBibleDetection nav = TryParseNavigationCommand(transcript, hasActiveVerse);
            if (nav != null) return nav;

            ParsedBibleDetection detected =
                ParseTextForReference(transcript, preferredBibleLanguage, sermonMode, allowChapterOnly: false, bypassDedupe: false)
                ?? ParseTextForReference(combined, preferredBibleLanguage, sermonMode, allowChapterOnly: false, bypassDedupe: false);

            return detected;
        }

        public ParsedBibleDetection ParsePhraseDirect(
            string phrase,
            string preferredBibleLanguage,
            bool hasActiveVerse)
            => ParsePhraseDirect(phrase, preferredBibleLanguage, VoiceSermonMode.Tamil, hasActiveVerse);

        public ParsedBibleDetection ParsePhraseDirect(
            string phrase,
            string preferredBibleLanguage,
            VoiceSermonMode sermonMode,
            bool hasActiveVerse)
        {
            if (string.IsNullOrWhiteSpace(phrase)) return null;

            ParsedBibleDetection nav = TryParseNavigationCommand(phrase, hasActiveVerse);
            if (nav != null) return nav;

            return ParseTextForReference(phrase, preferredBibleLanguage, sermonMode, allowChapterOnly: true, bypassDedupe: true);
        }

        private ParsedBibleDetection TryParseNavigationCommand(string text, bool hasActiveVerse)
        {
            if (!hasActiveVerse || string.IsNullOrWhiteSpace(text)) return null;

            string lower = Regex.Replace(text.Trim().ToLowerInvariant(), @"\s+", " ");
            bool isNext = lower.Contains("அடுத்த வசனம்") || lower.Contains("அடுத்தவசனம்") ||
                          lower.Contains("next verse") || lower.Contains("adutha vasanam") ||
                          lower.Contains("अगला पद") || lower.Contains("अगला वचन") || lower.Contains("अगली आयत") ||
                          lower.Contains("अगले पद") || lower.Contains("agla pad") || lower.Contains("agla vachan");
            if (isNext)
            {
                if (IsRecentlyDetected("__CMD_NEXT__", 2)) return null;
                return new ParsedBibleDetection
                {
                    ActionType = VoiceBibleActionType.NextVerse,
                    RawMatchedText = text.Trim()
                };
            }

            bool isPrev = lower.Contains("முந்தைய வசனம்") || lower.Contains("முந்தின வசனம்") ||
                          lower.Contains("previous verse") || lower.Contains("prev verse") || lower.Contains("munthaiya vasanam") ||
                          lower.Contains("पिछला पद") || lower.Contains("पिछला वचन") || lower.Contains("पिछली आयत") ||
                          lower.Contains("पिछले पद") || lower.Contains("pichla pad") || lower.Contains("pichla vachan");
            if (isPrev)
            {
                if (IsRecentlyDetected("__CMD_PREV__", 2)) return null;
                return new ParsedBibleDetection
                {
                    ActionType = VoiceBibleActionType.PreviousVerse,
                    RawMatchedText = text.Trim()
                };
            }

            return null;
        }

        private enum TokenKind { Word, Number, ChapterMarker, VerseMarker }

        private sealed class ParsedToken
        {
            public TokenKind Kind { get; set; }
            public string Raw { get; set; } = "";
            public string Text { get; set; } = "";
            public int NumberValue { get; set; }
            public bool IsHundredWord { get; set; }
        }

        private ParsedBibleDetection ParseTextForReference(
            string rawText,
            string preferredLanguage,
            VoiceSermonMode sermonMode,
            bool allowChapterOnly,
            bool bypassDedupe)
        {
            if (string.IsNullOrWhiteSpace(rawText)) return null;

            List<ParsedToken> tokens = TokenizeAndNormalizeNumbers(rawText);
            if (tokens.Count == 0) return null;

            ParsedBibleDetection bestMatch = null;

            for (int i = 0; i < tokens.Count; i++)
            {
                if (TryMatchBookAt(tokens, i, out string canonicalBook, out int bookTokenSpan))
                {
                    int chapter = 0;
                    int verse = 0;

                    // Case A: Numbers follow the book name ("यूहन्ना तीन सोलह", "யோவான் மூணு பதினாறு", "John 3:16")
                    var trailingNumbers = new List<int>();
                    bool sawChapterMarkerBeforeBook = false;
                    int scanLimit = Math.Min(tokens.Count, i + bookTokenSpan + 8);
                    for (int k = i + bookTokenSpan; k < scanLimit; k++)
                    {
                        if (k > i + bookTokenSpan && TryMatchBookAt(tokens, k, out _, out _))
                        {
                            break;
                        }
                        if (tokens[k].Kind == TokenKind.Number)
                        {
                            trailingNumbers.Add(tokens[k].NumberValue);
                            if (trailingNumbers.Count >= 2) break;
                        }
                    }

                    // Case B: "<Chapter> [ChapterMarker] <Book> <Verse>" ("23-ம் சங்கீதம் 1-ம் வசனம்", "23वां भजन 1 वचन")
                    if (i >= 1)
                    {
                        int checkIdx = i - 1;
                        if (tokens[checkIdx].Kind == TokenKind.ChapterMarker && checkIdx >= 1)
                        {
                            checkIdx--;
                            sawChapterMarkerBeforeBook = true;
                        }
                        if (tokens[checkIdx].Kind == TokenKind.Number && trailingNumbers.Count == 1)
                        {
                            int preNum = tokens[checkIdx].NumberValue;
                            if (preNum >= 1 && preNum <= 150)
                            {
                                chapter = preNum;
                                verse = trailingNumbers[0];
                            }
                        }
                        else if (tokens[checkIdx].Kind == TokenKind.Number && trailingNumbers.Count == 0 && (allowChapterOnly || sawChapterMarkerBeforeBook))
                        {
                            chapter = tokens[checkIdx].NumberValue;
                            verse = 1;
                        }
                    }

                    if (chapter == 0)
                    {
                        if (trailingNumbers.Count >= 2)
                        {
                            chapter = trailingNumbers[0];
                            verse = trailingNumbers[1];
                        }
                        else if (trailingNumbers.Count == 1 && allowChapterOnly)
                        {
                            chapter = trailingNumbers[0];
                            verse = 1;
                        }
                    }

                    if (chapter >= 1 && chapter <= 150 && verse >= 1 && verse <= 176)
                    {
                        string verseText = DatabaseHelper.LookupVerseWithFallback(preferredLanguage, canonicalBook, chapter, verse);
                        if (!string.IsNullOrWhiteSpace(verseText))
                        {
                            int bookIdx = Array.IndexOf(DatabaseHelper.BibleBooksList, canonicalBook);
                            string taName = (bookIdx >= 0 && bookIdx < TamilBooksList.Length) ? TamilBooksList[bookIdx] : canonicalBook;
                            string hiName = (bookIdx >= 0 && bookIdx < HindiBooksList.Length) ? HindiBooksList[bookIdx] : canonicalBook;
                            string primaryRefBook = (sermonMode == VoiceSermonMode.Hindi) ? hiName : taName;

                            string cleanText = StripHtmlToPlainText(verseText);
                            string refLabel = primaryRefBook.Equals(canonicalBook, StringComparison.OrdinalIgnoreCase)
                                ? $"{canonicalBook} {chapter}:{verse}"
                                : $"{primaryRefBook} {chapter}:{verse} ({canonicalBook})";

                            bestMatch = new ParsedBibleDetection
                            {
                                ActionType = VoiceBibleActionType.VerseReference,
                                Book = canonicalBook,
                                TamilBookName = taName,
                                HindiBookName = hiName,
                                Chapter = chapter,
                                Verse = verse,
                                DisplayReference = refLabel,
                                VerseText = cleanText,
                                RawMatchedText = rawText.Trim()
                            };
                        }
                    }

                    // Advance past multi-token book names so "1 John" / "1 यूहन्ना" is never re-sliced
                    i += bookTokenSpan - 1;
                }
            }

            if (bestMatch == null) return null;

            string dedupeKey = $"{bestMatch.Book}|{bestMatch.Chapter}|{bestMatch.Verse}";
            if (!bypassDedupe && IsRecentlyDetected(dedupeKey, 10))
            {
                return null;
            }

            return bestMatch;
        }

        private bool IsRecentlyDetected(string key, int secondsWindow)
        {
            lock (_sync)
            {
                DateTime now = DateTime.UtcNow;
                var expired = _recentDetections.Where(kv => (now - kv.Value).TotalSeconds > 30).Select(kv => kv.Key).ToList();
                foreach (var k in expired) _recentDetections.Remove(k);

                if (_recentDetections.TryGetValue(key, out DateTime last) && (now - last).TotalSeconds < secondsWindow)
                {
                    return true;
                }

                _recentDetections[key] = now;
                return false;
            }
        }

        private static bool TryMatchBookAt(List<ParsedToken> tokens, int startIndex, out string canonicalBook, out int span)
        {
            canonicalBook = "";
            span = 0;

            int maxLen = Math.Min(3, tokens.Count - startIndex);
            for (int len = maxLen; len >= 1; len--)
            {
                var parts = new string[len];
                for (int k = 0; k < len; k++)
                {
                    ParsedToken t = tokens[startIndex + k];
                    parts[k] = t.Kind == TokenKind.Number ? t.NumberValue.ToString() : t.Text;
                }

                string joined = string.Join(" ", parts);
                if (TryLookupBookString(joined, out canonicalBook))
                {
                    span = len;
                    return true;
                }

                if (len > 1)
                {
                    string compact = string.Concat(parts);
                    if (TryLookupBookString(compact, out canonicalBook))
                    {
                        span = len;
                        return true;
                    }
                }
            }

            return false;
        }

        private static bool TryLookupBookString(string candidate, out string canonicalBook)
        {
            canonicalBook = "";
            if (string.IsNullOrWhiteSpace(candidate)) return false;

            string norm = candidate.Trim().ToLowerInvariant();
            if (BookAliases.TryGetValue(norm, out canonicalBook)) return true;

            // Strip common Tamil grammatical case suffixes
            string[] tamilSuffixes = { "த்திலிருந்து", "த்தில்", "த்திலே", "த்துல", "க்குப்", "க்கு", "வுக்கும்", "வில்", "விலே", "யில்", "யிலே", "னில்", "ரில்", "லில்", "னுடைய", "ருடைய", "உடைய", "ன்", "ல்" };
            foreach (string sfx in tamilSuffixes)
            {
                if (norm.EndsWith(sfx, StringComparison.Ordinal) && norm.Length > sfx.Length + 2)
                {
                    string stem = norm.Substring(0, norm.Length - sfx.Length);
                    if (BookAliases.TryGetValue(stem, out canonicalBook)) return true;

                    if (sfx.StartsWith("த்", StringComparison.Ordinal) || sfx.StartsWith("த்த", StringComparison.Ordinal))
                    {
                        if (BookAliases.TryGetValue(stem + "ம்", out canonicalBook)) return true;
                    }
                    if (BookAliases.TryGetValue(stem + "ன்", out canonicalBook)) return true;
                    if (BookAliases.TryGetValue(stem + "ர்", out canonicalBook)) return true;
                }
            }

            // Strip common glued Hindi postpositions ("में", "से", "को", "की", "के", "का")
            string[] hindiSuffixes = { "में", "से", "को", "की", "के", "का" };
            foreach (string sfx in hindiSuffixes)
            {
                if (norm.EndsWith(sfx, StringComparison.Ordinal) && norm.Length > sfx.Length + 2)
                {
                    string stem = norm.Substring(0, norm.Length - sfx.Length).Trim();
                    if (BookAliases.TryGetValue(stem, out canonicalBook)) return true;
                }
            }

            return false;
        }

        private static string ConvertDevanagariDigitsToAscii(string text)
        {
            if (string.IsNullOrEmpty(text)) return text;
            char[] chars = text.ToCharArray();
            bool modified = false;
            for (int i = 0; i < chars.Length; i++)
            {
                if (chars[i] >= '\u0966' && chars[i] <= '\u096F')
                {
                    chars[i] = (char)('0' + (chars[i] - '\u0966'));
                    modified = true;
                }
            }
            return modified ? new string(chars) : text;
        }

        private static List<ParsedToken> TokenizeAndNormalizeNumbers(string text)
        {
            string normalizedDigits = ConvertDevanagariDigitsToAscii(text.Trim());

            string cleaned = normalizedDigits
                .Replace(":", " ")
                .Replace(".", " ")
                .Replace(",", " ")
                .Replace(";", " ")
                .Replace("!", " ")
                .Replace("?", " ")
                .Replace("।", " ")
                .Replace("/", " ")
                .Replace("-", " ")
                .Replace("–", " ")
                .Replace("—", " ");

            // Detach digits cleanly from adjacent letters in any script ("1cor", "3ம்", "3वां", "यूहन्ना3")
            cleaned = Regex.Replace(cleaned, @"([0-9]+)", " $1 ");
            cleaned = Regex.Replace(cleaned, @"\s+", " ").Trim();

            string[] rawParts = cleaned.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var stage1 = new List<ParsedToken>(rawParts.Length);

            foreach (string raw in rawParts)
            {
                string t = raw.Trim();
                if (string.IsNullOrEmpty(t)) continue;

                // Filter standalone Tamil & Hindi ordinal suffixes separated by whitespace/hyphen
                if (t == "ம்" || t == "ஆம்" || t == "ஆவது" || t == "வது" ||
                    t == "वां" || t == "वाँ" || t == "वा" || t == "वीं" || t == "वी" || t == "वें" || t == "वे" ||
                    t == "st" || t == "nd" || t == "rd" || t == "th")
                {
                    continue;
                }

                if (t == "அதிகாரம்" || t == "அதிகாரத்தில்" || t == "அதிகாரத்திலே" || t == "அதி" ||
                    t == "अध्याय" || t == "अध्यायों" || t == "बाप" || t == "बाब" ||
                    t.Equals("chapter", StringComparison.OrdinalIgnoreCase) || t.Equals("ch", StringComparison.OrdinalIgnoreCase))
                {
                    stage1.Add(new ParsedToken { Kind = TokenKind.ChapterMarker, Raw = raw, Text = t });
                    continue;
                }

                if (t == "வசனம்" || t == "வசனத்தில்" || t == "வசனத்திலே" || t == "வசன" ||
                    t == "पद" || t == "पदों" || t == "वचन" || t == "आयत" || t == "आयतें" ||
                    t.Equals("verse", StringComparison.OrdinalIgnoreCase) || t.Equals("verses", StringComparison.OrdinalIgnoreCase) || t.Equals("vs", StringComparison.OrdinalIgnoreCase))
                {
                    stage1.Add(new ParsedToken { Kind = TokenKind.VerseMarker, Raw = raw, Text = t });
                    continue;
                }

                if (int.TryParse(t, out int digitVal))
                {
                    stage1.Add(new ParsedToken { Kind = TokenKind.Number, Raw = raw, Text = t, NumberValue = digitVal, IsHundredWord = false });
                    continue;
                }

                if (TryParseSpokenNumberWord(t, out int wordVal, out bool isCompoundStemOnly, out bool isHundredWord))
                {
                    stage1.Add(new ParsedToken
                    {
                        Kind = TokenKind.Number,
                        Raw = raw,
                        Text = isCompoundStemOnly ? "__STEM__" : t,
                        NumberValue = wordVal,
                        IsHundredWord = isHundredWord
                    });
                    continue;
                }

                stage1.Add(new ParsedToken { Kind = TokenKind.Word, Raw = raw, Text = t.ToLowerInvariant() });
            }

            // Merge multi-word numbers:
            //   Tamil: "நூற்று பத்து ஒன்பது" (100+19), "இருபத்து மூன்று" (20+3)
            //   Hindi: "एक सौ उन्नीस" (1 + IsHundredWord(100) + 19 -> 119), "सौ पचास" (100+50)
            //   English: "twenty three" (20+3), "one hundred nineteen" (1+100+19)
            var merged = new List<ParsedToken>(stage1.Count);
            for (int i = 0; i < stage1.Count; i++)
            {
                ParsedToken cur = stage1[i];
                if (cur.Kind == TokenKind.Number)
                {
                    int acc = cur.NumberValue;
                    int consumed = i;

                    // Check "1 + सौ/hundred -> 100"
                    if (acc == 1 && consumed + 1 < stage1.Count && stage1[consumed + 1].Kind == TokenKind.Number && stage1[consumed + 1].IsHundredWord)
                    {
                        acc = 100;
                        consumed++;
                    }

                    while (consumed + 1 < stage1.Count && stage1[consumed + 1].Kind == TokenKind.Number)
                    {
                        int nextVal = stage1[consumed + 1].NumberValue;
                        if (acc == 100 && nextVal >= 1 && nextVal < 100)
                        {
                            acc += nextVal;
                            consumed++;
                            continue;
                        }
                        if ((acc % 10 == 0 && acc >= 20 && acc <= 140) && nextVal >= 1 && nextVal <= 9)
                        {
                            acc += nextVal;
                            consumed++;
                            continue;
                        }
                        break;
                    }

                    i = consumed;
                    merged.Add(new ParsedToken { Kind = TokenKind.Number, Raw = cur.Raw, Text = acc.ToString(), NumberValue = acc });
                }
                else
                {
                    merged.Add(cur);
                }
            }

            return merged;
        }

        private static bool TryParseSpokenNumberWord(string token, out int value, out bool isCompoundStemOnly, out bool isHundredWord)
        {
            value = 0;
            isCompoundStemOnly = false;
            isHundredWord = false;
            if (string.IsNullOrWhiteSpace(token)) return false;

            string normRaw = token.Trim().ToLowerInvariant();
            isHundredWord = (normRaw == "सौ" || normRaw == "hundred" || normRaw == "நூறு" || normRaw == "நூற்று" || normRaw == "நூற்றி" || normRaw == "நூத்தி");

            // Try direct dictionary lookup before stripping any suffix (critical for Hindi words like "ग्यारह")
            if (UnitWords.TryGetValue(normRaw, out value)) return true;
            if (StandaloneTens.TryGetValue(normRaw, out value)) return true;

            // Try stripping Hindi ordinals (-वां, -वाँ, -वीं, -वें, -वा, -वी, -वे)
            string hiNorm = StripHindiOrdinalSuffix(normRaw);
            if (!hiNorm.Equals(normRaw, StringComparison.Ordinal))
            {
                if (hiNorm == "सौ") isHundredWord = true;
                if (UnitWords.TryGetValue(hiNorm, out value)) return true;
                if (StandaloneTens.TryGetValue(hiNorm, out value)) return true;
            }

            // Try stripping Tamil ordinals
            string norm = StripTamilOrdinalSuffix(normRaw);
            if (string.IsNullOrEmpty(norm)) return false;

            if (UnitWords.TryGetValue(norm, out value)) return true;
            if (StandaloneTens.TryGetValue(norm, out value)) return true;

            // Elided Tamil sandhi prefixes
            (string Stem, int BaseVal)[] elidedStems = new[]
            {
                ("தொண்ணூற்ற", 90), ("நூற்ற", 100),
                ("இருபத்த", 20), ("இருவத்த", 20), ("முப்பத்த", 30),
                ("நாற்பத்த", 40), ("நாப்பத்த", 40), ("ஐம்பத்த", 50), ("அம்பத்த", 50),
                ("அறுபத்த", 60), ("எழுபத்த", 70), ("எண்பத்த", 80), ("எம்பத்த", 80)
            };
            foreach (var (stem, baseVal) in elidedStems)
            {
                if (norm.StartsWith(stem, StringComparison.Ordinal) && norm.Length > stem.Length)
                {
                    string rawTail = norm.Substring(stem.Length);
                    string restored = RestoreInitialTamilVowelFromSign(rawTail);
                    if ((TryResolveTamilSandhiRemainder(restored, out int rVal) ||
                         TryResolveTamilSandhiRemainder("அ" + rawTail, out rVal)) && baseVal + rVal <= 150)
                    {
                        value = baseVal + rVal;
                        return true;
                    }
                }
            }

            // Tamil compound prefix stems
            foreach (var (prefix, baseVal) in CompoundPrefixes)
            {
                if (norm.Equals(prefix, StringComparison.Ordinal))
                {
                    value = baseVal;
                    isCompoundStemOnly = true;
                    return true;
                }

                if (norm.StartsWith(prefix, StringComparison.Ordinal) && norm.Length > prefix.Length)
                {
                    string rawRem = norm.Substring(prefix.Length);
                    string rem = rawRem;
                    foreach (string geminate in new[] { "ப்", "த்", "க்", "ச்", "ம்", "ந்" })
                    {
                        if (rem.StartsWith(geminate, StringComparison.Ordinal))
                        {
                            rem = rem.Substring(geminate.Length);
                            break;
                        }
                    }

                    if (TryResolveTamilSandhiRemainder(rawRem, out int remVal) || TryResolveTamilSandhiRemainder(rem, out remVal))
                    {
                        if (baseVal + remVal <= 150)
                        {
                            value = baseVal + remVal;
                            return true;
                        }
                    }
                }
            }

            return false;
        }

        private static string StripHindiOrdinalSuffix(string s)
        {
            string[] suffixes = { "वां", "वाँ", "वीं", "वें", "वा", "वी", "वे" };
            foreach (string sfx in suffixes)
            {
                if (s.EndsWith(sfx, StringComparison.Ordinal) && s.Length > sfx.Length + 1)
                {
                    return s.Substring(0, s.Length - sfx.Length);
                }
            }
            return s;
        }

        private static string RestoreInitialTamilVowelFromSign(string tail)
        {
            if (string.IsNullOrEmpty(tail)) return tail;
            char c = tail[0];
            string rest = tail.Length > 1 ? tail.Substring(1) : "";
            return c switch
            {
                'ு' => rest,
                'ி' => "இ" + rest,
                'ொ' => "ஒ" + rest,
                'ை' => "ஐ" + rest,
                'ா' => "ஆ" + rest,
                'ே' => "ஏ" + rest,
                'ெ' => "எ" + rest,
                _ => tail
            };
        }

        private static bool TryResolveTamilSandhiRemainder(string rem, out int remVal)
        {
            remVal = 0;
            if (string.IsNullOrEmpty(rem)) return false;

            if (UnitWords.TryGetValue(rem, out remVal) || StandaloneTens.TryGetValue(rem, out remVal))
                return true;

            if (rem.StartsWith("ப்ப", StringComparison.Ordinal) && TryResolveTamilSandhiRemainder(rem.Substring(1), out remVal)) return true;
            if (rem.StartsWith("ப்", StringComparison.Ordinal) && TryResolveTamilSandhiRemainder(rem.Substring(2), out remVal)) return true;
            if (rem.StartsWith("த்", StringComparison.Ordinal) && TryResolveTamilSandhiRemainder(rem.Substring(2), out remVal)) return true;

            foreach (var (prefix, subBase) in CompoundPrefixes)
            {
                if (rem.StartsWith(prefix, StringComparison.Ordinal) && rem.Length > prefix.Length)
                {
                    if (TryResolveTamilSandhiRemainder(rem.Substring(prefix.Length), out int subUnit))
                    {
                        remVal = subBase + subUnit;
                        return true;
                    }
                }
                else if (rem.Equals(prefix, StringComparison.Ordinal))
                {
                    remVal = subBase;
                    return true;
                }
            }

            return false;
        }

        private static string StripTamilOrdinalSuffix(string s)
        {
            if (s.EndsWith("ஆவது", StringComparison.Ordinal) && s.Length > 4) return s.Substring(0, s.Length - 4);
            if (s.EndsWith("ாவது", StringComparison.Ordinal) && s.Length > 4) return RestoreConsonantFromAaVowel(s.Substring(0, s.Length - 4));
            if (s.EndsWith("வது", StringComparison.Ordinal) && s.Length > 3) return s.Substring(0, s.Length - 3);
            if (s.EndsWith("ஆம்", StringComparison.Ordinal) && s.Length > 3) return s.Substring(0, s.Length - 3);
            if (s.EndsWith("ாம்", StringComparison.Ordinal) && s.Length > 3) return RestoreConsonantFromAaVowel(s.Substring(0, s.Length - 3));
            if (s.EndsWith("ம்", StringComparison.Ordinal) && s.Length > 2) return s.Substring(0, s.Length - 2);
            return s;
        }

        private static string RestoreConsonantFromAaVowel(string stem)
        {
            if (string.IsNullOrEmpty(stem)) return stem;
            return stem + "ு";
        }

        private static string StripHtmlToPlainText(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return "";
            string normalized = Regex.Replace(raw, @"<\s*br\s*/?\s*>", " ", RegexOptions.IgnoreCase);
            normalized = Regex.Replace(normalized, @"<[^>]+>", "");
            normalized = Regex.Replace(WebUtility.HtmlDecode(normalized), @"\s+", " ").Trim();
            return normalized;
        }

        private static Dictionary<string, int> BuildNumberWordsDictionary()
        {
            var d = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            void Set(int val, params string[] words)
            {
                foreach (var w in words)
                {
                    if (!string.IsNullOrWhiteSpace(w)) d[w] = val;
                }
            }

            // Tamil 1..19 & 100
            Set(1, "ஒன்று", "ஒண்ணு", "ஒன்னு", "ஒண்ணே", "ஒன்றே", "ஒர்", "ஒரு", "முதல்", "முதலாம்");
            Set(2, "இரண்டு", "ரெண்டு", "ரண்டு", "இரண்டே", "ரெண்டே");
            Set(3, "மூன்று", "மூணு", "மூன்றே", "மூணே");
            Set(4, "நான்கு", "நாலு", "நான்கே", "நாலே");
            Set(5, "ஐந்து", "அஞ்சு", "அஞ்சி");
            Set(6, "ஆறு", "ஆறே");
            Set(7, "ஏழு", "ஏழே");
            Set(8, "எட்டு", "எட்டே");
            Set(9, "ஒன்பது", "ஒன்பதே", "ஒம்போது");
            Set(10, "பத்து", "பத்தே");
            Set(11, "பதினொன்று", "பதினொண்ணு", "பதினொன்னு");
            Set(12, "பன்னிரண்டு", "பன்னெண்டு", "பன்னிரெண்டு");
            Set(13, "பதின்மூன்று", "பதிமூன்று", "பதிமூணு", "பதின்மூணு");
            Set(14, "பதிநான்கு", "பதினான்கு", "பதினாலு");
            Set(15, "பதினைந்து", "பதினஞ்சு", "பதினஞ்சி");
            Set(16, "பதினாறு");
            Set(17, "பதினேழு");
            Set(18, "பதினெட்டு");
            Set(19, "பத்தொன்பது", "பத்தொம்போது");
            Set(100, "நூறு", "நூற்று", "நூற்றி", "நூத்தி");

            // English 1..19 & 100
            Set(1, "one", "first");
            Set(2, "two", "second");
            Set(3, "three", "third");
            Set(4, "four", "fourth");
            Set(5, "five", "fifth");
            Set(6, "six", "sixth");
            Set(7, "seven", "seventh");
            Set(8, "eight", "eighth");
            Set(9, "nine", "ninth");
            Set(10, "ten", "tenth");
            Set(11, "eleven", "eleventh");
            Set(12, "twelve", "twelfth");
            Set(13, "thirteen");
            Set(14, "fourteen");
            Set(15, "fifteen");
            Set(16, "sixteen");
            Set(17, "seventeen");
            Set(18, "eighteen");
            Set(19, "nineteen");
            Set(100, "hundred");

            // Complete Hindi 1..100 (cardinal + common spoken spellings + ordinals)
            Set(1, "एक", "पहला", "पहली", "पहले", "प्रथम", "पहिला");
            Set(2, "दो", "दूसरा", "दूसरी", "दूसरे", "द्वितीय");
            Set(3, "तीन", "तीसरा", "तीसरी", "तीसरे", "तृतीय");
            Set(4, "चार", "चौथा", "चौथी", "चौथे");
            Set(5, "पांच", "पाँच", "पांचवा", "पाँचवा");
            Set(6, "छह", "छः", "छे", "छठा", "छठी", "छठे", "छठवा", "छठ");
            Set(7, "सात");
            Set(8, "आठ");
            Set(9, "नौ", "नवा");
            Set(10, "दस");
            Set(11, "ग्यारह", "ग्यारा");
            Set(12, "बारह", "बारा");
            Set(13, "तेरह", "तेरा");
            Set(14, "चौदह", "चौदा");
            Set(15, "पंद्रह", "पन्द्रह", "पंदरा");
            Set(16, "सोलह", "सोला");
            Set(17, "सत्रह", "सतरा");
            Set(18, "अठारह", "अठारा");
            Set(19, "उन्नीस", "उनीस");
            Set(20, "बीस");
            Set(21, "इक्कीस", "इकीस");
            Set(22, "बाईस");
            Set(23, "तेईस");
            Set(24, "चौबीस");
            Set(25, "पच्चीस", "पचीस");
            Set(26, "छब्बीस");
            Set(27, "सत्ताईस", "सताईस");
            Set(28, "अट्ठाईस", "अठाईस");
            Set(29, "उनतीस", "उन्तीस");
            Set(30, "तीस");
            Set(31, "इकतीस", "इकत्तीस");
            Set(32, "बत्तीस");
            Set(33, "तैंतीस", "तेंतीस");
            Set(34, "चौंतीस", "चोंतीस");
            Set(35, "पैंतीस");
            Set(36, "छत्तीस");
            Set(37, "सैंतीस");
            Set(38, "अड़तीस", "अड़तीस");
            Set(39, "उनतालीस", "उन्तालीस");
            Set(40, "चालीस");
            Set(41, "इकतालीस");
            Set(42, "बयालीस", "बियालीस");
            Set(43, "तैंतालीस");
            Set(44, "चवालीस", "चौवालीस");
            Set(45, "पैंतालीस");
            Set(46, "छियालीस");
            Set(47, "सैंतालीस");
            Set(48, "अड़तालीस", "अड़तालीस");
            Set(49, "उनचास", "उन्चास");
            Set(50, "पचास");
            Set(51, "इक्यावन", "इकावन");
            Set(52, "बावन");
            Set(53, "तिरेपन", "तिरपन");
            Set(54, "चौवन", "चौव्वन");
            Set(55, "पचपन");
            Set(56, "छप्पन");
            Set(57, "सत्तावन", "सतावन");
            Set(58, "अट्ठावन", "अठावन");
            Set(59, "उनसठ");
            Set(60, "साठ");
            Set(61, "इकसठ");
            Set(62, "बासठ");
            Set(63, "तिरसठ", "तिरेसठ");
            Set(64, "चौंसठ", "चौसठ");
            Set(65, "पैंसठ");
            Set(66, "छियासठ");
            Set(67, "सड़सठ", "सरसठ", "सड़सठ");
            Set(68, "अड़सठ", "अरसठ", "अड़सठ");
            Set(69, "उनहत्तर", "उन्हत्तर");
            Set(70, "सत्तर");
            Set(71, "इकहत्तर");
            Set(72, "बहत्तर");
            Set(73, "तिहत्तर");
            Set(74, "चौहत्तर");
            Set(75, "पचहत्तर");
            Set(76, "छहत्तर", "छिहत्तर");
            Set(77, "सतहत्तर", "सत्तहत्तर");
            Set(78, "अठहत्तर", "अठत्तर");
            Set(79, "उनासी", "उन्यासी");
            Set(80, "अस्सी");
            Set(81, "इक्यासी", "इकासी");
            Set(82, "बयासी", "बियासी");
            Set(83, "तिरासी");
            Set(84, "चौरासी");
            Set(85, "पचासी", "पिचासी");
            Set(86, "छियासी");
            Set(87, "सत्तासी", "सतासी");
            Set(88, "अट्ठासी", "अठासी");
            Set(89, "नवासी");
            Set(90, "नब्बे", "नव्वे");
            Set(91, "इक्यानवे", "इक्यानबे");
            Set(92, "बानवे", "बयानवे");
            Set(93, "तिरानवे", "तिरानबे");
            Set(94, "चौरानवे", "चौरानबे");
            Set(95, "पचानवे", "पिचानवे", "पचाणवे");
            Set(96, "छियानवे", "छियाणवे");
            Set(97, "सत्तानवे", "सतानवे");
            Set(98, "अट्ठानवे", "अठानवे");
            Set(99, "निन्यानवे", "निन्यानबे");
            Set(100, "सौ");

            return d;
        }

        private static Dictionary<string, string> BuildBookAliasDictionary()
        {
            var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            void Add(string canonical, params string[] aliases)
            {
                d[canonical.ToLowerInvariant()] = canonical;
                foreach (var a in aliases)
                {
                    if (!string.IsNullOrWhiteSpace(a))
                    {
                        d[a.Trim().ToLowerInvariant()] = canonical;
                    }
                }
            }

            // Old Testament (39 books — English, Tamil, Spoken Variants, Hindi Devanagari)
            Add("Genesis", "gen", "ge", "gn", "ஆதியாகமம்", "ஆதியாகம", "ஆதி", "aathiyagamam", "उत्पत्ति", "उत्पत्ती", "उत्पति", "utpatti");
            Add("Exodus", "exo", "ex", "exod", "யாத்திராகமம்", "யாத்திராகம", "யாத்", "யாத்திரை", "निर्गमन", "nirgaman");
            Add("Leviticus", "lev", "le", "lv", "லேவியராகமம்", "லேவியராகம", "லேவி", "लैव्यव्यवस्था", "लेव्यव्यवस्था", "लैव्य व्यवस्था", "लेवीव्यवस्था", "लेवी");
            Add("Numbers", "num", "nu", "nm", "nb", "எண்ணாகமம்", "எண்ணாகம", "எண்", "गिनती", "ginti");
            Add("Deuteronomy", "deu", "deut", "dt", "உபாகமம்", "உபாகம", "உபா", "व्यवस्थाविवरण", "व्यवस्था विवरण");
            Add("Joshua", "josh", "jos", "jsh", "யோசுவா", "யோசுவ", "यहोशू", "यहोशु");
            Add("Judges", "judg", "jdg", "jg", "jdgs", "நியாயாதிபதிகள்", "நியாயாதிபதி", "நியாயதிபதிகள்", "न्यायियों", "न्यायाधीश");
            Add("Ruth", "rut", "ru", "rth", "ரூத்", "ரூத்து", "रूत", "रूथ");
            Add("1 Samuel", "1sam", "1sa", "1s", "1 sam", "1 sa", "1st samuel", "first samuel",
                "1 சாமுவேல்", "1சாமுவேல்", "1ம் சாமுவேல்", "1ஆம் சாமுவேல்", "ஒன்று சாமுவேல்", "ஒண்ணு சாமுவேல்", "முதல் சாமுவேல்", "முதலாம் சாமுவேல்",
                "1 शमूएल", "1शमूएल", "1 समुएल", "पहला शमूएल", "पहली शमूएल", "प्रथम शमूएल");
            Add("2 Samuel", "2sam", "2sa", "2s", "2 sam", "2 sa", "2nd samuel", "second samuel",
                "2 சாமுவேல்", "2சாமுவேல்", "2ம் சாமுவேல்", "2ஆம் சாமுவேல்", "இரண்டு சாமுவேல்", "ரெண்டு சாமுவேல்", "இரண்டாம் சாமுவேல்", "ரெண்டாம் சாமுவேல்",
                "2 शमूएल", "2शमूएल", "2 समुएल", "दूसरा शमूएल", "दूसरी शमूएल", "द्वितीय शमूएल");
            Add("1 Kings", "1kgs", "1ki", "1k", "1 kgs", "1 ki", "1st kings", "1 king", "first kings",
                "1 இராஜாக்கள்", "1இராஜாக்கள்", "1 ராஜாக்கள்", "1ராஜாக்கள்", "1 அரசர்கள்", "1ம் இராஜாக்கள்", "1ம் ராஜாக்கள்", "1ஆம் இராஜாக்கள்",
                "ஒன்று இராஜாக்கள்", "ஒன்று ராஜாக்கள்", "முதல் இராஜாக்கள்", "முதலாம் இராஜாக்கள்", "முதலாம் ராஜாக்கள்", "முதலாம் அரசர்கள்",
                "1 राजा", "1राजा", "1 राजाओं", "पहला राजा", "प्रथम राजा", "1 किंग्स");
            Add("2 Kings", "2kgs", "2ki", "2k", "2 kgs", "2 ki", "2nd kings", "2 king", "second kings",
                "2 இராஜாக்கள்", "2இராஜாக்கள்", "2 ராஜாக்கள்", "2ராஜாக்கள்", "2 அரசர்கள்", "2ம் இராஜாக்கள்", "2ம் ராஜாக்கள்", "2ஆம் இராஜாக்கள்",
                "இரண்டு இராஜாக்கள்", "ரெண்டு இராஜாக்கள்", "இரண்டாம் இராஜாக்கள்", "இரண்டாம் ராஜாக்கள்", "இரண்டாம் அரசர்கள்",
                "2 राजा", "2राजा", "2 राजाओं", "दूसरा राजा", "द्वितीय राजा", "2 किंग्स");
            Add("1 Chronicles", "1chron", "1chr", "1ch", "1 chron", "1 chr", "1 ch", "1st chronicles", "first chronicles",
                "1 நாளாகமம்", "1நாளாகமம்", "1ம் நாளாகமம்", "1ஆம் நாளாகமம்", "ஒன்று நாளாகமம்", "முதல் நாளாகமம்", "முதலாம் நாளாகமம்",
                "1 इतिहास", "1इतिहास", "पहला इतिहास", "प्रथम इतिहास");
            Add("2 Chronicles", "2chron", "2chr", "2ch", "2 chron", "2 chr", "2 ch", "2nd chronicles", "second chronicles",
                "2 நாளாகமம்", "2நாளாகமம்", "2ம் நாளாகமம்", "2ஆம் நாளாகமம்", "இரண்டு நாளாகமம்", "ரெண்டு நாளாகமம்", "இரண்டாம் நாளாகமம்",
                "2 इतिहास", "2इतिहास", "दूसरा इतिहास", "द्वितीय इतिहास");
            Add("Ezra", "ezr", "ez", "எஸ்றா", "எஸ்ரா", "एज्रा", "एज़्रा", "एजरा", "एज़रा");
            Add("Nehemiah", "neh", "ne", "நெகேமியா", "நெஹேமியா", "நெகேமியாஸ்", "नहेमायाह", "नहेम्याह", "नहेम्या", "नहेमियाह");
            Add("Esther", "est", "esth", "es", "எஸ்தர்", "एस्तेर", "एस्थर", "एस्तर");
            Add("Job", "jb", "யோபு", "अय्यूब", "अयूब", "अय्युब");
            Add("Psalms", "psa", "ps", "psalm", "psm", "pss", "சங்கீதம்", "சங்கீதங்கள்", "சங்கீத", "சங்", "sangeetham",
                "भजन संहिता", "भजनसंहिता", "भजन", "भजनों", "स्तोत्र", "bhajan", "bhajan sanhita");
            Add("Proverbs", "pro", "prov", "pr", "prv", "proverb", "நீதிமொழிகள்", "நீதிமொழி", "நீதி", "नीतिवचन", "नीति वचन", "नीतीवचन");
            Add("Ecclesiastes", "ecc", "eccl", "ec", "qoh", "பிரசங்கி", "सभोपदेशक", "सभो", "उपदेशक");
            Add("Song of Solomon", "sos", "song", "songs", "ss", "canticle", "canticles", "song of songs", "உன்னதப்பாட்டு", "உன்னத பாட்டு", "உன்னதப்பாடல்", "श्रेष्ठगीत", "श्रेष्ठ गीत", "सुलैमान का गीत");
            Add("Isaiah", "isa", "is", "ஏசாயா", "ஏசாய", "यशायाह", "यशयाह", "यशाया", "यशया");
            Add("Jeremiah", "jer", "je", "jr", "எரேமியா", "எரேமிய", "यिर्मयाह", "यिर्मया", "यिरमियाह", "यिरमिया");
            Add("Lamentations", "lam", "la", "புலம்பல்", "புலம்பல்கள்", "विलापगीत", "विलाप गीत");
            Add("Ezekiel", "ezk", "ezek", "eze", "எசேக்கியேல்", "எசேக்கியல்", "यहेजकेल", "यहेज़केल", "यहेज्केल");
            Add("Daniel", "dan", "da", "dn", "தானியேல்", "தானியல்", "दानिय्येल", "दानिएल", "दानियल", "दानियेल");
            Add("Hosea", "hos", "ho", "ஓசியா", "ஓசேயா", "होशे", "होशेय", "होशिया");
            Add("Joel", "joe", "jl", "யோவேல்", "योएल", "जोएल");
            Add("Amos", "amo", "am", "ஆமோஸ்", "आमोस", "अमोस");
            Add("Obadiah", "oba", "ob", "ஒபதியா", "ஓபதியா", "ओबद्याह", "ओबदियाह", "ओबद्या");
            Add("Jonah", "jon", "jnh", "யோனா", "योना", "योनाह");
            Add("Micah", "mic", "mc", "மீகா", "मीका", "मीकाह");
            Add("Nahum", "nah", "na", "நாகூம்", "नहूम", "नाहूम");
            Add("Habakkuk", "hab", "hb", "ஆபகூக்", "ஹபக்கூக்", "हबक्कूक", "हबकूक");
            Add("Zephaniah", "zep", "zeph", "zp", "செப்பனியா", "செபனியா", "सपन्याह", "सफन्याह", "सपन्या");
            Add("Haggai", "hag", "hg", "ஆகாய்", "ஹகாய்", "हाग्गै", "हागै", "हाग्गय");
            Add("Zechariah", "zec", "zech", "zc", "சகரியா", "சக்கரியா", "जकर्याह", "ज़कर्याह", "जकरियाह", "ज़करियाह", "जकरिया");
            Add("Malachi", "mal", "ml", "மல்கியா", "மலாக்கி", "मलाकी", "मलाखी");

            // New Testament (27 books — English, Tamil, Spoken Variants, Hindi Devanagari)
            Add("Matthew", "mat", "matt", "mt", "மத்தேயு", "மத்", "mathayu", "mathew", "मत्ती", "मत्ति", "मत्ती रचित सुसमाचार");
            Add("Mark", "mrk", "mk", "mr", "மாற்கு", "மார்க்கு", "மார்க்", "मरकुस", "मार्क", "मरकुस रचित सुसमाचार");
            Add("Luke", "luk", "lk", "lu", "லூக்கா", "லூக்", "लूका", "लूक", "लूका रचित सुसमाचार");
            Add("John", "jhn", "jn", "joh", "யோவான்", "யோவா", "yovan", "यूहन्ना", "योहन्ना", "यूहना", "योहान", "yohanna", "yuhanna");
            Add("Acts", "act", "ac", "acts of the apostles", "அப்போஸ்தலர்", "அப்போஸ்தலர்கள்", "அப்போஸ்தல நடபடிகள்", "அப்போஸ்தலருடைய நடபடிகள்", "நடபடிகள்", "அப்",
                "प्रेरितों के काम", "प्रेरितों", "प्रेरित");
            Add("Romans", "rom", "ro", "rm", "roman", "ரோமர்", "ரோமருக்கு", "ரோம", "romar", "रोमियों", "रोमियो");
            Add("1 Corinthians", "1cor", "1co", "1 cor", "1 co", "1st corinthians", "1st cor", "first corinthians",
                "1 கொரிந்தியர்", "1கொரிந்தியர்", "1ம் கொரிந்தியர்", "1ஆம் கொரிந்தியர்", "ஒன்று கொரிந்தியர்", "ஒண்ணு கொரிந்தியர்", "முதல் கொரிந்தியர்", "முதலாம் கொரிந்தியர்",
                "1 कुरिन्थियों", "1कुरिन्थियों", "1 कुरिंथियों", "1कुरिंथियों", "1 कुरिंथी", "पहला कुरिन्थियों", "पहला कुरिंथियों", "प्रथम कुरिन्थियों");
            Add("2 Corinthians", "2cor", "2co", "2 cor", "2 co", "2nd corinthians", "2nd cor", "second corinthians",
                "2 கொரிந்தியர்", "2கொரிந்தியர்", "2ம் கொரிந்தியர்", "2ஆம் கொரிந்தியர்", "இரண்டு கொரிந்தியர்", "ரெண்டு கொரிந்தியர்", "இரண்டாம் கொரிந்தியர்", "ரெண்டாம் கொரிந்தியர்",
                "2 कुरिन्थियों", "2कुरिन्थियों", "2 कुरिंथियों", "2कुरिंथियों", "2 कुरिंथी", "दूसरा कुरिन्थियों", "दूसरा कुरिंथियों", "द्वितीय कुरिन्थियों");
            Add("Galatians", "gal", "ga", "கலாத்தியர்", "கலாத்தியருக்கு", "गलातियों", "गलातियो", "गलतियों");
            Add("Ephesians", "eph", "ep", "எபேசியர்", "எபேசியருக்கு", "எபேசர்", "इफिसियों", "इफिसियो", "एफेसियों");
            Add("Philippians", "php", "phil", "phili", "பிலிப்பியர்", "பிலிப்பியருக்கு", "பிலிப்பி", "फिलिप्पियों", "फिलिप्पियो", "फिलिपि");
            Add("Colossians", "col", "கொலோசெயர்", "கொலோசேயர்", "கொலொசெயர்", "கொலோசியர்", "கொலொசேயர்", "कुलुस्सियों", "कुलुस्सियो", "कलुस्सियों", "कोलोसियों");
            Add("1 Thessalonians", "1thess", "1th", "1 thess", "1 th", "1st thessalonians", "first thessalonians",
                "1 தெசலோனிக்கேயர்", "1தெசலோனிக்கேயர்", "1 தெசலோனிக்கர்", "1ம் தெசலோனிக்கேயர்", "1ஆம் தெசலோனிக்கேயர்", "ஒன்று தெசலோனிக்கேயர்", "முதல் தெசலோனிக்கேயர்", "முதலாம் தெசலோனிக்கேயர்",
                "1 थिस्सलुनीकियों", "1थिस्सलुनीकियों", "1 थिस्सलुनीकियो", "1 थिस्सलुनिकियों", "पहला थिस्सलुनीकियों", "पहला थिस्सलुनिकियों");
            Add("2 Thessalonians", "2thess", "2th", "2 thess", "2 th", "2nd thessalonians", "second thessalonians",
                "2 தெசலோனிக்கேயர்", "2தெசலோனிக்கேயர்", "2 தெசலோனிக்கர்", "2ம் தெசலோனிக்கேயர்", "2ஆம் தெசலோனிக்கேயர்", "இரண்டு தெசலோனிக்கேயர்", "இரண்டாம் தெசலோனிக்கேயர்",
                "2 थिस्सलुनीकियों", "2थिस्सलुनीकियों", "2 थिस्सलुनीकियो", "2 थिस्सलुनिकियों", "दूसरा थिस्सलुनीकियों", "दूसरा थिस्सलुनिकियों");
            Add("1 Timothy", "1tim", "1ti", "1 tim", "1 ti", "1st timothy", "first timothy",
                "1 தீமோத்தேயு", "1தீமோத்தேயு", "1 திமோத்தேயு", "1ம் தீமோத்தேயு", "1ஆம் தீமோத்தேயு", "ஒன்று தீமோத்தேயு", "முதல் தீமோத்தேயு", "முதலாம் தீமோத்தேயு",
                "1 तीमुथियुस", "1तीमुथियुस", "1 तिमोथियुस", "1 तिमोथी", "पहला तीमुथियुस", "पहला तिमोथियुस", "पहला तिमोथी");
            Add("2 Timothy", "2tim", "2ti", "2 tim", "2 ti", "2nd timothy", "second timothy",
                "2 தீமோத்தேயு", "2தீமோத்தேயு", "2 திமோத்தேயு", "2ம் தீமோத்தேயு", "2ஆம் தீமோத்தேயு", "இரண்டு தீமோத்தேயு", "ரெண்டு தீமோத்தேயு", "இரண்டாம் தீமோத்தேயு",
                "2 तीमुथियुस", "2तीमुथियुस", "2 तिमोथियुस", "2 तिमोथी", "दूसरा तीमुथियुस", "दूसरा तिमोथियुस", "दूसरा तिमोथी");
            Add("Titus", "tit", "ti", "தீத்து", "தீத்துவுக்கு", "तीतुस", "तितुस", "टीटस");
            Add("Philemon", "phm", "phlm", "பிலேமோன்", "பிலமோன்", "फिलेमोन", "फिलेमौन");
            Add("Hebrews", "heb", "he", "hebrew", "எபிரெயர்", "எபிரேயர்", "எபிரேயருக்கு", "எபிரெய", "इब्रानियों", "इब्रानियो", "इब्री");
            Add("James", "jas", "jm", "jam", "யாக்கோபு", "याकूब", "जेम्स");
            Add("1 Peter", "1pet", "1pe", "1pt", "1 pet", "1 pe", "1 pt", "1st peter", "first peter",
                "1 பேதுரு", "1பேதுரு", "1ம் பேதுரு", "1ஆம் பேதுரு", "ஒன்று பேதுரு", "ஒண்ணு பேதுரு", "முதல் பேதுரு", "முதலாம் பேதுரு",
                "1 पतरस", "1पतरस", "1 पतस", "पहला पतरस", "पहिला पतरस", "प्रथम पतरस");
            Add("2 Peter", "2pet", "2pe", "2pt", "2 pet", "2 pe", "2 pt", "2nd peter", "second peter",
                "2 பேதுரு", "2பேதுரு", "2ம் பேதுரு", "2ஆம் பேதுரு", "இரண்டு பேதுரு", "ரெண்டு பேதுரு", "இரண்டாம் பேதுரு", "ரெண்டாம் பேதுரு",
                "2 पतरस", "2पतरस", "2 पतस", "दूसरा पतरस", "द्वितीय पतरस");
            Add("1 John", "1jhn", "1jn", "1jo", "1 jhn", "1 jn", "1 jo", "1st john", "first john",
                "1 யோவான்", "1யோவான்", "1ம் யோவான்", "1ஆம் யோவான்", "ஒன்று யோவான்", "ஒண்ணு யோவான்", "முதல் யோவான்", "முதலாம் யோவான்",
                "1 यूहन्ना", "1यूहन्ना", "1 योहन्ना", "पहला यूहन्ना", "पहला योहन्ना", "प्रथम यूहन्ना");
            Add("2 John", "2jhn", "2jn", "2jo", "2 jhn", "2 jn", "2 jo", "2nd john", "second john",
                "2 யோவான்", "2யோவான்", "2ம் யோவான்", "2ஆம் யோவான்", "இரண்டு யோவான்", "ரெண்டு யோவான்", "இரண்டாம் யோவான்", "ரெண்டாம் யோவான்",
                "2 यूहन्ना", "2यूहन्ना", "2 योहन्ना", "दूसरा यूहन्ना", "दूसरा योहन्ना", "द्वितीय यूहन्ना");
            Add("3 John", "3jhn", "3jn", "3jo", "3 jhn", "3 jn", "3 jo", "3rd john", "third john",
                "3 யோவான்", "3யோவான்", "3ம் யோவான்", "3ஆம் யோவான்", "மூன்று யோவான்", "மூணு யோவான்", "மூன்றாம் யோவான்", "மூணாம் யோவான்",
                "3 यूहन्ना", "3यूहन्ना", "3 योहन्ना", "तीसरा यूहन्ना", "तीसरा योहन्ना", "तृतीय यूहन्ना");
            Add("Jude", "jud", "jd", "யூதா", "यहूदा", "यहूदाह");
            Add("Revelation", "rev", "re", "rv", "revelations", "வெளிப்படுத்தின விசேஷம்", "வெளிப்படுத்தின விசேடம்", "வெளிப்படுத்தல்", "வெளிப்படுத்துதல்", "வெளிப்படுத்தின", "வெளி",
                "प्रकाशितवाक्य", "प्रकाशित वाक्य", "प्रकटीकरण", "प्रकाशन");

            return d;
        }
    }
}

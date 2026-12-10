using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace RehobothMediaPro.Services
{
    public enum VoiceSermonMode
    {
        Tamil = 0,
        Hindi = 1,
        TamilIgnoreHindi = 2
    }

    public sealed class GroqTranscriptionResult
    {
        public bool Success { get; set; }
        public string Text { get; set; } = "";
        public string DetectedLanguage { get; set; } = "";
        public string StatusMessage { get; set; } = "";
        public bool IsRateLimited { get; set; }
        public int RetryAfterSeconds { get; set; }
        public string ErrorDetail { get; set; } = "";
    }

    /// <summary>
    /// Lightweight async REST client for Groq Whisper-large-v3 speech-to-text API.
    /// Supports Tamil, Hindi, and Auto-Detect (TamilIgnoreHindi) modes and parses both
    /// transcript text (filtered for no_speech_prob > 0.72) and detected top-level language.
    /// </summary>
    public sealed class GroqWhisperClient
    {
        private const string ModelsEndpoint = "https://api.groq.com/openai/v1/models";
        private const string TranscriptionsEndpoint = "https://api.groq.com/openai/v1/audio/transcriptions";

        // Strictly concise (<150 tokens) prompts biasing Bible book & verse spelling
        private const string TamilBiblePrompt =
            "ஆதியாகமம், யாத்திராகமம், சங்கீதம், நீதிமொழிகள், ஏசாயா, மத்தேயு, மாற்கு, லூக்கா, யோவான், அப்போஸ்தலர், ரோமர், கொரிந்தியர், கலாத்தியர், எபேசியர், பிலிப்பியர், தெசலோனிக்கேயர், தீமோத்தேயு, எபிரெயர், யாக்கோபு, பேதுரு, வெளிப்படுத்தின விசேஷம், அதிகாரம், வசனம்.";

        private const string HindiBiblePrompt =
            "उत्पत्ति, निर्गमन, भजन संहिता, नीतिवचन, यशायाह, मत्ती, मरकुस, लूका, यूहन्ना, प्रेरितों के काम, रोमियों, कुरिन्थियों, गलातियों, इफिसियों, फिलिप्पियों, कुलुस्सियों, इब्रानियों, याकूब, पतरस, प्रकाशितवाक्य, अध्याय, पद, वचन.";

        private static readonly HttpClient _http = new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(20)
        };

        public async Task<(bool Ok, string Message)> TestConnectionAsync(string apiKey, CancellationToken ct = default)
        {
            string key = (apiKey ?? "").Trim();
            if (string.IsNullOrWhiteSpace(key))
            {
                return (false, "API key is empty.");
            }

            try
            {
                using (var req = new HttpRequestMessage(HttpMethod.Get, ModelsEndpoint))
                {
                    req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);

                    using (var res = await _http.SendAsync(req, ct).ConfigureAwait(false))
                    {
                        string body = await res.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
                        if (res.IsSuccessStatusCode)
                        {
                            return (true, "Connected");
                        }

                        string err = ExtractApiErrorMessage(body);
                        return (false, string.IsNullOrWhiteSpace(err)
                            ? $"HTTP {(int)res.StatusCode} ({res.ReasonPhrase})"
                            : $"HTTP {(int)res.StatusCode}: {err}");
                    }
                }
            }
            catch (TaskCanceledException) when (!ct.IsCancellationRequested)
            {
                return (false, "Connection timed out checking Groq API.");
            }
            catch (Exception ex)
            {
                return (false, ex.Message);
            }
        }

        public async Task<GroqTranscriptionResult> TranscribeWavAsync(
            byte[] wavBytes,
            string apiKey,
            VoiceSermonMode sermonMode = VoiceSermonMode.Tamil,
            CancellationToken ct = default)
        {
            string key = (apiKey ?? "").Trim();
            if (string.IsNullOrWhiteSpace(key))
            {
                return new GroqTranscriptionResult
                {
                    Success = false,
                    StatusMessage = "Missing Groq API Key (check Settings).",
                    ErrorDetail = "GroqApiKey is empty."
                };
            }

            if (wavBytes == null || wavBytes.Length <= 44)
            {
                return new GroqTranscriptionResult
                {
                    Success = true,
                    Text = "",
                    DetectedLanguage = "",
                    StatusMessage = "Skipped empty audio."
                };
            }

            try
            {
                using (var form = new MultipartFormDataContent())
                {
                    var fileContent = new ByteArrayContent(wavBytes);
                    fileContent.Headers.ContentType = new MediaTypeHeaderValue("audio/wav");
                    form.Add(fileContent, "file", "chunk.wav");
                    form.Add(new StringContent("whisper-large-v3"), "model");
                    form.Add(new StringContent("verbose_json"), "response_format");
                    form.Add(new StringContent("0"), "temperature");

                    if (sermonMode == VoiceSermonMode.Tamil)
                    {
                        form.Add(new StringContent("ta"), "language");
                        form.Add(new StringContent(TamilBiblePrompt), "prompt");
                    }
                    else if (sermonMode == VoiceSermonMode.Hindi)
                    {
                        form.Add(new StringContent("hi"), "language");
                        form.Add(new StringContent(HindiBiblePrompt), "prompt");
                    }
                    // For VoiceSermonMode.TamilIgnoreHindi: intentionally omit both "language"
                    // and any Tamil-biased "prompt" so Whisper auto-detects spoken Hindi vs Tamil.

                    using (var req = new HttpRequestMessage(HttpMethod.Post, TranscriptionsEndpoint))
                    {
                        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
                        req.Content = form;

                        using (var res = await _http.SendAsync(req, ct).ConfigureAwait(false))
                        {
                            string body = await res.Content.ReadAsStringAsync(ct).ConfigureAwait(false);

                            if ((int)res.StatusCode == 429)
                            {
                                int retrySec = 5;
                                if (res.Headers.RetryAfter?.Delta is TimeSpan delta && delta.TotalSeconds >= 1)
                                {
                                    retrySec = (int)Math.Ceiling(delta.TotalSeconds);
                                }
                                string err = ExtractApiErrorMessage(body);
                                return new GroqTranscriptionResult
                                {
                                    Success = false,
                                    IsRateLimited = true,
                                    RetryAfterSeconds = retrySec,
                                    StatusMessage = $"Rate limit (429) — retrying in {retrySec}s",
                                    ErrorDetail = err
                                };
                            }

                            if (!res.IsSuccessStatusCode)
                            {
                                string err = ExtractApiErrorMessage(body);
                                string msg = string.IsNullOrWhiteSpace(err)
                                    ? $"Groq HTTP {(int)res.StatusCode}: {res.ReasonPhrase}"
                                    : $"Groq {(int)res.StatusCode}: {err}";
                                return new GroqTranscriptionResult
                                {
                                    Success = false,
                                    StatusMessage = msg,
                                    ErrorDetail = body
                                };
                            }

                            var (cleanText, detectedLang) = ParseVerboseJson(body);
                            return new GroqTranscriptionResult
                            {
                                Success = true,
                                Text = cleanText,
                                DetectedLanguage = detectedLang,
                                StatusMessage = string.IsNullOrWhiteSpace(cleanText) ? "No speech detected" : "Listening..."
                            };
                        }
                    }
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                return new GroqTranscriptionResult { Success = false, StatusMessage = "Stopped" };
            }
            catch (TaskCanceledException)
            {
                return new GroqTranscriptionResult
                {
                    Success = false,
                    StatusMessage = "Network timeout calling Groq — continuing...",
                    ErrorDetail = "HttpClient timeout."
                };
            }
            catch (HttpRequestException ex)
            {
                return new GroqTranscriptionResult
                {
                    Success = false,
                    StatusMessage = $"Offline / network error: {ex.Message}",
                    ErrorDetail = ex.Message
                };
            }
            catch (Exception ex)
            {
                return new GroqTranscriptionResult
                {
                    Success = false,
                    StatusMessage = $"Transcription error: {ex.Message}",
                    ErrorDetail = ex.Message
                };
            }
        }

        private static (string Text, string DetectedLanguage) ParseVerboseJson(string jsonBody)
        {
            if (string.IsNullOrWhiteSpace(jsonBody)) return ("", "");

            string detectedLanguage = "";
            try
            {
                using (JsonDocument doc = JsonDocument.Parse(jsonBody))
                {
                    JsonElement root = doc.RootElement;

                    if (root.TryGetProperty("language", out JsonElement langProp) && langProp.ValueKind == JsonValueKind.String)
                    {
                        detectedLanguage = (langProp.GetString() ?? "").Trim();
                    }

                    if (root.TryGetProperty("segments", out JsonElement segments) && segments.ValueKind == JsonValueKind.Array)
                    {
                        var kept = new List<string>();
                        foreach (JsonElement seg in segments.EnumerateArray())
                        {
                            double noSpeechProb = 0.0;
                            if (seg.TryGetProperty("no_speech_prob", out JsonElement nspProp) && nspProp.ValueKind == JsonValueKind.Number)
                            {
                                noSpeechProb = nspProp.GetDouble();
                            }

                            // Filter Whisper silence/noise hallucinations
                            if (noSpeechProb > 0.72) continue;

                            if (seg.TryGetProperty("text", out JsonElement textProp) && textProp.ValueKind == JsonValueKind.String)
                            {
                                string part = (textProp.GetString() ?? "").Trim();
                                if (!string.IsNullOrWhiteSpace(part))
                                {
                                    kept.Add(part);
                                }
                            }
                        }
                        return (string.Join(" ", kept).Trim(), detectedLanguage);
                    }

                    if (root.TryGetProperty("text", out JsonElement rootText) && rootText.ValueKind == JsonValueKind.String)
                    {
                        return ((rootText.GetString() ?? "").Trim(), detectedLanguage);
                    }
                }
            }
            catch
            {
                // Ignore malformed JSON gracefully
            }

            return ("", detectedLanguage);
        }

        private static string ExtractApiErrorMessage(string body)
        {
            if (string.IsNullOrWhiteSpace(body)) return "";
            try
            {
                using (JsonDocument doc = JsonDocument.Parse(body))
                {
                    if (doc.RootElement.TryGetProperty("error", out JsonElement errObj))
                    {
                        if (errObj.ValueKind == JsonValueKind.Object && errObj.TryGetProperty("message", out JsonElement msg))
                        {
                            return (msg.GetString() ?? "").Trim();
                        }
                        if (errObj.ValueKind == JsonValueKind.String)
                        {
                            return (errObj.GetString() ?? "").Trim();
                        }
                    }
                }
            }
            catch { }
            return body.Length > 140 ? body.Substring(0, 140) : body;
        }
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using NAudio.Wave;

namespace RehobothMediaPro.Services
{
    public sealed class MicDeviceInfo
    {
        public int DeviceIndex { get; set; }
        public string Name { get; set; } = "";
        public override string ToString() => Name;
    }

    /// <summary>
    /// Captures 16kHz 16-bit mono PCM audio via NAudio WaveIn, computes real-time RMS
    /// audio levels every 100ms, performs voice-activity speech chunking, applies multi-mode
    /// sermon language selection & translator filtering, and sends non-silent WAV chunks to Groq.
    /// </summary>
    public sealed class VoiceBibleService : IDisposable
    {
        public const string IgnoredHindiTranslatorMessage = "[Ignored Hindi Translator]";

        private const int SampleRate = 16000;
        private const int BitsPerSample = 16;
        private const int Channels = 1;
        private const int BufferMs = 100;

        // Smart chunking bounds (in milliseconds)
        private const int MaxSpeechChunkMs = 4500;
        private const int MinSpeechToFlushMs = 1200;
        private const int SilenceTailToFlushMs = 800;
        private const int PreRollBufferCount = 3; // ~300ms pre-roll before trigger

        private readonly object _captureLock = new object();
        private readonly GroqWhisperClient _groqClient = new GroqWhisperClient();
        private readonly TamilBibleParser _parser = new TamilBibleParser();

        private NAudio.Wave.WaveIn _waveIn;
        private Channel<byte[]> _chunkQueue;
        private CancellationTokenSource _workerCts;
        private Task _workerTask;

        // Active speech VAD state (guarded by _captureLock)
        private readonly Queue<byte[]> _preRoll = new Queue<byte[]>(PreRollBufferCount + 1);
        private MemoryStream _speechPcmBuffer;
        private bool _isInSpeech;
        private double _activeSpeechMs;
        private double _totalChunkMs;
        private double _silenceAfterSpeechMs;
        private bool _disposed;

        public bool IsListening { get; private set; }
        public double SensitivityThreshold { get; set; } = 0.015;
        public string ApiKey { get; set; } = "";
        public string PreferredBibleLanguage { get; set; } = "tamilBible";
        public VoiceSermonMode SermonMode { get; set; } = VoiceSermonMode.Tamil;
        public Func<bool> HasActiveVerseCallback { get; set; }

        public event Action<double> RmsLevelUpdated;
        public event Action<string> StatusChanged;
        public event Action<string> TranscriptReceived;
        public event Action<ParsedBibleDetection> VerseDetected;
        public event Action<bool> ListeningStateChanged;

        public static VoiceSermonMode ParseSermonMode(string modeKey)
        {
            if (string.Equals(modeKey, "Hindi", StringComparison.OrdinalIgnoreCase)) return VoiceSermonMode.Hindi;
            if (string.Equals(modeKey, "TamilIgnoreHindi", StringComparison.OrdinalIgnoreCase)) return VoiceSermonMode.TamilIgnoreHindi;
            return VoiceSermonMode.Tamil;
        }

        public static string SermonModeToKey(VoiceSermonMode mode)
        {
            return mode switch
            {
                VoiceSermonMode.Hindi => "Hindi",
                VoiceSermonMode.TamilIgnoreHindi => "TamilIgnoreHindi",
                _ => "Tamil"
            };
        }

        public static List<MicDeviceInfo> GetInputDevices()
        {
            var list = new List<MicDeviceInfo>();
            try
            {
                int count = NAudio.Wave.WaveIn.DeviceCount;
                for (int i = 0; i < count; i++)
                {
                    WaveInCapabilities caps = NAudio.Wave.WaveIn.GetCapabilities(i);
                    list.Add(new MicDeviceInfo
                    {
                        DeviceIndex = i,
                        Name = string.IsNullOrWhiteSpace(caps.ProductName) ? $"Microphone {i + 1}" : caps.ProductName.Trim()
                    });
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[VoiceBibleService.GetInputDevices] Error: {ex.Message}");
            }
            return list;
        }

        public bool StartListening(int deviceIndex)
        {
            if (_disposed) return false;
            StopListening();

            int count;
            try
            {
                count = NAudio.Wave.WaveIn.DeviceCount;
            }
            catch (Exception ex)
            {
                StatusChanged?.Invoke($"Mic enumeration failed: {ex.Message}");
                return false;
            }

            if (count <= 0)
            {
                StatusChanged?.Invoke("No microphone detected.");
                return false;
            }

            if (string.IsNullOrWhiteSpace(ApiKey))
            {
                StatusChanged?.Invoke("Enter & save Groq API Key in Settings first.");
                return false;
            }

            int safeDevice = (deviceIndex >= 0 && deviceIndex < count) ? deviceIndex : 0;
            _parser.ResetContext();

            lock (_captureLock)
            {
                _preRoll.Clear();
                _speechPcmBuffer?.Dispose();
                _speechPcmBuffer = new MemoryStream(SampleRate * 2 * 5);
                _isInSpeech = false;
                _activeSpeechMs = 0;
                _totalChunkMs = 0;
                _silenceAfterSpeechMs = 0;
            }

            _chunkQueue = Channel.CreateBounded<byte[]>(new BoundedChannelOptions(3)
            {
                SingleReader = true,
                SingleWriter = false,
                FullMode = BoundedChannelFullMode.DropOldest
            });

            _workerCts = new CancellationTokenSource();
            CancellationToken ct = _workerCts.Token;
            _workerTask = Task.Run(() => ProcessAudioQueueAsync(ct), ct);

            try
            {
                var waveIn = new NAudio.Wave.WaveIn
                {
                    DeviceNumber = safeDevice,
                    WaveFormat = new WaveFormat(SampleRate, BitsPerSample, Channels),
                    BufferMilliseconds = BufferMs
                };
                waveIn.DataAvailable += OnAudioDataAvailable;
                waveIn.RecordingStopped += OnRecordingStopped;
                waveIn.StartRecording();

                _waveIn = waveIn;
                IsListening = true;
                ListeningStateChanged?.Invoke(true);
                StatusChanged?.Invoke("Listening...");
                return true;
            }
            catch (Exception ex)
            {
                StopListening();
                StatusChanged?.Invoke($"Microphone error: {ex.Message}");
                return false;
            }
        }

        public void StopListening()
        {
            NAudio.Wave.WaveIn oldWave = _waveIn;
            _waveIn = null;

            if (oldWave != null)
            {
                try
                {
                    oldWave.DataAvailable -= OnAudioDataAvailable;
                    oldWave.RecordingStopped -= OnRecordingStopped;
                    oldWave.StopRecording();
                }
                catch { }
                try
                {
                    oldWave.Dispose();
                }
                catch { }
            }

            lock (_captureLock)
            {
                _preRoll.Clear();
                _isInSpeech = false;
                _activeSpeechMs = 0;
                _totalChunkMs = 0;
                _silenceAfterSpeechMs = 0;
                _speechPcmBuffer?.Dispose();
                _speechPcmBuffer = null;
            }

            try
            {
                _chunkQueue?.Writer.TryComplete();
            }
            catch { }

            try
            {
                _workerCts?.Cancel();
                _workerCts?.Dispose();
            }
            catch { }
            _workerCts = null;
            _workerTask = null;

            bool wasListening = IsListening;
            IsListening = false;
            RmsLevelUpdated?.Invoke(0.0);
            if (wasListening)
            {
                ListeningStateChanged?.Invoke(false);
                StatusChanged?.Invoke("Stopped");
            }
        }

        private void OnRecordingStopped(object sender, StoppedEventArgs e)
        {
            if (e.Exception != null && IsListening)
            {
                StatusChanged?.Invoke($"Mic stopped: {e.Exception.Message}");
                StopListening();
            }
        }

        private void OnAudioDataAvailable(object sender, WaveInEventArgs e)
        {
            if (!IsListening || e.BytesRecorded <= 1) return;

            double rms = CalculateRms16Bit(e.Buffer, e.BytesRecorded);
            RmsLevelUpdated?.Invoke(rms);

            double chunkDurationMs = (e.BytesRecorded / 2.0) * 1000.0 / SampleRate;
            byte[] wavToEnqueue = null;

            lock (_captureLock)
            {
                if (_speechPcmBuffer == null) return;

                bool aboveThreshold = rms >= SensitivityThreshold;
                if (aboveThreshold)
                {
                    if (!_isInSpeech)
                    {
                        _isInSpeech = true;
                        _activeSpeechMs = 0;
                        _totalChunkMs = 0;
                        _silenceAfterSpeechMs = 0;

                        // Include short pre-roll so starting syllable isn't clipped
                        while (_preRoll.Count > 0)
                        {
                            byte[] pre = _preRoll.Dequeue();
                            _speechPcmBuffer.Write(pre, 0, pre.Length);
                            _totalChunkMs += (pre.Length / 2.0) * 1000.0 / SampleRate;
                        }
                    }

                    _speechPcmBuffer.Write(e.Buffer, 0, e.BytesRecorded);
                    _activeSpeechMs += chunkDurationMs;
                    _totalChunkMs += chunkDurationMs;
                    _silenceAfterSpeechMs = 0;

                    if (_totalChunkMs >= MaxSpeechChunkMs)
                    {
                        wavToEnqueue = ExtractAndResetSpeechBuffer();
                    }
                }
                else
                {
                    if (_isInSpeech)
                    {
                        _speechPcmBuffer.Write(e.Buffer, 0, e.BytesRecorded);
                        _totalChunkMs += chunkDurationMs;
                        _silenceAfterSpeechMs += chunkDurationMs;

                        if (_totalChunkMs >= MaxSpeechChunkMs)
                        {
                            wavToEnqueue = (_activeSpeechMs >= MinSpeechToFlushMs)
                                ? ExtractAndResetSpeechBuffer()
                                : DiscardAndResetSpeechBuffer();
                        }
                        else if (_silenceAfterSpeechMs >= SilenceTailToFlushMs)
                        {
                            wavToEnqueue = (_activeSpeechMs >= MinSpeechToFlushMs)
                                ? ExtractAndResetSpeechBuffer()
                                : DiscardAndResetSpeechBuffer();
                        }
                    }
                    else
                    {
                        // Maintain compact ring pre-roll buffer while silent (never sent alone to Groq)
                        var copy = new byte[e.BytesRecorded];
                        Buffer.BlockCopy(e.Buffer, 0, copy, 0, e.BytesRecorded);
                        _preRoll.Enqueue(copy);
                        while (_preRoll.Count > PreRollBufferCount)
                        {
                            _preRoll.Dequeue();
                        }
                    }
                }
            }

            if (wavToEnqueue != null)
            {
                _chunkQueue?.Writer.TryWrite(wavToEnqueue);
            }
        }

        private byte[] ExtractAndResetSpeechBuffer()
        {
            byte[] pcm = _speechPcmBuffer.ToArray();
            _speechPcmBuffer.SetLength(0);
            _isInSpeech = false;
            _activeSpeechMs = 0;
            _totalChunkMs = 0;
            _silenceAfterSpeechMs = 0;

            return pcm.Length > 0 ? WrapPcmAsWav(pcm) : null;
        }

        private byte[] DiscardAndResetSpeechBuffer()
        {
            _speechPcmBuffer.SetLength(0);
            _isInSpeech = false;
            _activeSpeechMs = 0;
            _totalChunkMs = 0;
            _silenceAfterSpeechMs = 0;
            return null;
        }

        public static bool ShouldIgnoreTranslatorOutput(string transcriptText, string detectedLanguage)
        {
            string lang = (detectedLanguage ?? "").Trim().ToLowerInvariant();
            if (lang == "hindi" || lang == "hi" || lang == "urdu" || lang == "ur")
            {
                return true;
            }

            if (!string.IsNullOrEmpty(transcriptText))
            {
                foreach (char c in transcriptText)
                {
                    // Devanagari (\u0900-\u097F) or Arabic/Urdu (\u0600-\u06FF)
                    if ((c >= '\u0900' && c <= '\u097F') || (c >= '\u0600' && c <= '\u06FF'))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private async Task ProcessAudioQueueAsync(CancellationToken ct)
        {
            try
            {
                while (await _chunkQueue.Reader.WaitToReadAsync(ct).ConfigureAwait(false))
                {
                    while (_chunkQueue.Reader.TryRead(out byte[] wavBytes))
                    {
                        if (ct.IsCancellationRequested) return;

                        VoiceSermonMode activeMode = SermonMode;
                        StatusChanged?.Invoke("Transcribing...");
                        GroqTranscriptionResult res = await _groqClient.TranscribeWavAsync(wavBytes, ApiKey, activeMode, ct).ConfigureAwait(false);
                        if (ct.IsCancellationRequested) return;

                        if (!res.Success)
                        {
                            StatusChanged?.Invoke(res.StatusMessage);
                            if (res.IsRateLimited)
                            {
                                int waitSec = Math.Clamp(res.RetryAfterSeconds, 2, 20);
                                await Task.Delay(TimeSpan.FromSeconds(waitSec), ct).ConfigureAwait(false);
                            }
                            continue;
                        }

                        if (!string.IsNullOrWhiteSpace(res.Text))
                        {
                            // Automatic Translator Filter in TamilIgnoreHindi mode:
                            // Discard Hindi/Urdu chunks completely without touching rolling 2-chunk buffer or parser.
                            if (activeMode == VoiceSermonMode.TamilIgnoreHindi &&
                                ShouldIgnoreTranslatorOutput(res.Text, res.DetectedLanguage))
                            {
                                TranscriptReceived?.Invoke(IgnoredHindiTranslatorMessage);
                                StatusChanged?.Invoke("Listening...");
                                continue;
                            }

                            TranscriptReceived?.Invoke(res.Text);
                            StatusChanged?.Invoke("Listening...");

                            bool hasActive = HasActiveVerseCallback?.Invoke() ?? false;
                            string parsePreferredLang = GetEffectiveLookupLanguage(activeMode);
                            ParsedBibleDetection detection = _parser.ProcessVoiceChunk(res.Text, parsePreferredLang, activeMode, hasActive);
                            if (detection != null && detection.ActionType != VoiceBibleActionType.None)
                            {
                                VerseDetected?.Invoke(detection);
                            }
                        }
                        else
                        {
                            StatusChanged?.Invoke("Listening...");
                        }
                    }
                }
            }
            catch (OperationCanceledException)
            {
                // Expected on stop
            }
            catch (Exception ex)
            {
                StatusChanged?.Invoke($"Voice worker error: {ex.Message}");
            }
        }

        private string GetEffectiveLookupLanguage(VoiceSermonMode mode)
        {
            if (mode == VoiceSermonMode.Hindi)
            {
                return "hindiBible";
            }
            return string.IsNullOrWhiteSpace(PreferredBibleLanguage) ? "tamilBible" : PreferredBibleLanguage;
        }

        public ParsedBibleDetection TestTextPhrase(string phrase, out bool wasIgnoredTranslator)
        {
            wasIgnoredTranslator = false;
            VoiceSermonMode activeMode = SermonMode;

            if (activeMode == VoiceSermonMode.TamilIgnoreHindi && ShouldIgnoreTranslatorOutput(phrase, ""))
            {
                wasIgnoredTranslator = true;
                TranscriptReceived?.Invoke(IgnoredHindiTranslatorMessage);
                return null;
            }

            bool hasActive = HasActiveVerseCallback?.Invoke() ?? false;
            string parsePreferredLang = GetEffectiveLookupLanguage(activeMode);
            return _parser.ParsePhraseDirect(phrase, parsePreferredLang, activeMode, hasActive);
        }

        public Task<(bool Ok, string Message)> TestApiKeyAsync(string apiKey, CancellationToken ct = default)
            => _groqClient.TestConnectionAsync(apiKey, ct);

        private static double CalculateRms16Bit(byte[] buffer, int bytesRecorded)
        {
            int sampleCount = bytesRecorded / 2;
            if (sampleCount <= 0) return 0.0;

            double sumSquares = 0.0;
            for (int i = 0; i + 1 < bytesRecorded; i += 2)
            {
                short sample = (short)(buffer[i] | (buffer[i + 1] << 8));
                double normalized = sample / 32768.0;
                sumSquares += normalized * normalized;
            }

            double rms = Math.Sqrt(sumSquares / sampleCount);
            return Math.Clamp(rms, 0.0, 1.0);
        }

        private static byte[] WrapPcmAsWav(byte[] pcmBytes)
        {
            int byteRate = SampleRate * Channels * (BitsPerSample / 8);
            short blockAlign = (short)(Channels * (BitsPerSample / 8));

            using (var ms = new MemoryStream(44 + pcmBytes.Length))
            using (var bw = new BinaryWriter(ms, Encoding.ASCII, leaveOpen: false))
            {
                bw.Write(Encoding.ASCII.GetBytes("RIFF"));
                bw.Write(36 + pcmBytes.Length);
                bw.Write(Encoding.ASCII.GetBytes("WAVE"));
                bw.Write(Encoding.ASCII.GetBytes("fmt "));
                bw.Write(16);
                bw.Write((short)1);
                bw.Write((short)Channels);
                bw.Write(SampleRate);
                bw.Write(byteRate);
                bw.Write(blockAlign);
                bw.Write((short)BitsPerSample);
                bw.Write(Encoding.ASCII.GetBytes("data"));
                bw.Write(pcmBytes.Length);
                bw.Write(pcmBytes);
                bw.Flush();
                return ms.ToArray();
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            StopListening();
        }
    }
}

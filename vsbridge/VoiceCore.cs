// TcAgent Chat - voice input (TcAgent-internal#573), the pure parts without WPF, microphone or process: the settings in
// chat-backends.json "voiceInput", the language of the recognition, the vocabulary prompt from the open project, inserting
// the text at the cursor and the level of a piece of audio. The window: ChatVoice.cs, the settings dialog: ChatVoiceDialog.cs,
// the transcription itself: TcAgent.exe stt (src/SpeechToText.cs). Linked into the unit tests.
//
// chat-backends.json "voiceInput":
//   enabled     false (default): the microphone button only offers the settings - nothing is recorded
//   engine      "whisper" (built-in, offline, default) | "api" (an OpenAI-compatible /v1/audio/transcriptions service)
//               | "windows" (Windows voice typing, Win+H: the audio goes to Microsoft over the internet - opt-in, #616)
//   model       a model name of the download list (base, small, large-v3-turbo-q5_0) or the path of an own ggml file
//   language    "" = the answer language of the chat, "auto" = Whisper detects it, or a language ("de", "en")
//   device      -1 = the Windows default microphone, otherwise the number of a recording device
//   autoSend    true: the text is sent right after the dictation (default false: it waits in the input box)
//   gpu         true (default): the built-in Whisper runs on the graphics card (Vulkan) when there is one, else on the CPU (#616)
//   keepLoadedMinutes  10 (default): how long the model stays in memory (RAM / graphics card) after the last dictation;
//               0 = free it right after each dictation (the next one loads it again, 1-3 s), up to 240 (#616)
//   silenceStopSeconds  0 (default) = off; 1..60: the recording stops by itself after that many seconds without speech (#616)
//   vocabulary  true (default): the names of the PLC objects of the open project go to the recognition as a hint
//   apiUrl, apiModel, apiKeyVar   the external service: address, model name, the NAME of the environment variable with the key
//
// SPDX-License-Identifier: MIT
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace TcAgentBridge
{
    internal sealed class VoiceSettings
    {
        public bool Enabled;
        public string Engine = "whisper";
        public string Model = "small";
        public string Language = "";
        public int Device = -1;
        public bool AutoSend;
        public int SilenceStopSeconds;
        public bool Gpu = true;
        public int KeepLoadedMinutes = DefaultKeepLoadedMinutes;
        internal const int DefaultKeepLoadedMinutes = 10, MaxKeepLoadedMinutes = 240;
        internal const int MaxSilenceStopSeconds = 60;
        public bool Vocabulary = true;
        /// <summary>Engine "windows": what happens to Windows' voice typing bar - hidden (default), near (moved to the input box),
        /// embedded (experiment: made a child of the chat window), normal (left alone).</summary>
        public string WinBar = "hidden";
        internal static readonly string[] WinBars = { "hidden", "near", "embedded", "normal" };
        public string ApiUrl = "", ApiModel = "whisper-1", ApiKeyVar = "";

        public bool UsesApi => Engine == "api";
        public bool UsesWindows => Engine == "windows";

        public VoiceSettings Clone() => (VoiceSettings)MemberwiseClone();

        public static VoiceSettings From(object value)
        {
            var v = new VoiceSettings();
            if (!(value is IDictionary<string, object> d)) return v;
            string S(string k, string def) => d.TryGetValue(k, out var x) && x is string s ? s.Trim() : def;
            bool B(string k, bool def) => d.TryGetValue(k, out var x) && x is bool b ? b : def;
            v.Enabled = B("enabled", false);
            var engine = S("engine", "whisper").ToLowerInvariant();
            v.Engine = engine == "api" || engine == "windows" ? engine : "whisper";
            v.Model = S("model", "small");
            if (v.Model.Length == 0) v.Model = "small";
            v.Language = S("language", "");
            v.Device = d.TryGetValue("device", out var dev) && int.TryParse(Convert.ToString(dev, CultureInfo.InvariantCulture), out var n) && n >= -1 ? n : -1;
            v.AutoSend = B("autoSend", false);
            v.Gpu = B("gpu", true);
            v.KeepLoadedMinutes = d.TryGetValue("keepLoadedMinutes", out var kl) && int.TryParse(Convert.ToString(kl, CultureInfo.InvariantCulture), out var km) && km >= 0
                ? Math.Min(MaxKeepLoadedMinutes, km) : DefaultKeepLoadedMinutes;
            v.SilenceStopSeconds = d.TryGetValue("silenceStopSeconds", out var sil) && int.TryParse(Convert.ToString(sil, CultureInfo.InvariantCulture), out var ss)
                ? Math.Max(0, Math.Min(MaxSilenceStopSeconds, ss)) : 0;
            v.Vocabulary = B("vocabulary", true);
            var bar = S("winBar", "hidden").ToLowerInvariant();
            v.WinBar = Array.IndexOf(WinBars, bar) >= 0 ? bar : "hidden";
            v.ApiUrl = S("apiUrl", "");
            v.ApiModel = S("apiModel", "whisper-1");
            v.ApiKeyVar = S("apiKeyVar", "");
            return v;
        }

        public Dictionary<string, object> ToJson() => new Dictionary<string, object>
        {
            ["enabled"] = Enabled, ["engine"] = Engine, ["model"] = Model, ["language"] = Language, ["device"] = Device,
            ["autoSend"] = AutoSend, ["silenceStopSeconds"] = SilenceStopSeconds, ["gpu"] = Gpu, ["keepLoadedMinutes"] = KeepLoadedMinutes, ["vocabulary"] = Vocabulary, ["winBar"] = WinBar, ["apiUrl"] = ApiUrl, ["apiModel"] = ApiModel, ["apiKeyVar"] = ApiKeyVar
        };
    }

    internal static class VoiceCore
    {
        /// <summary>16 kHz mono 16-bit PCM - what TcAgent.exe stt takes (SpeechCore.SampleRate).</summary>
        internal const int SampleRate = 16000;

        /// <summary>%LOCALAPPDATA%\TcAgent\voice - runtime and models of voice input (SpeechCore.VoiceRoot).</summary>
        internal static string VoiceRoot =>
            System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TcAgent", "voice");

        /// <summary>%LOCALAPPDATA%\TcAgent\voice\models - where TcAgent.exe stt download puts the models (SpeechCore.ModelFolder).</summary>
        internal static string ModelFolder => System.IO.Path.Combine(VoiceRoot, "models");

        /// <summary>A Whisper runtime installed by TcAgent.exe stt install (any version; TcAgent.exe checks its own one).</summary>
        internal static bool RuntimeInstalled(string root = null)
        {
            try
            {
                var rt = System.IO.Path.Combine(root ?? VoiceRoot, "runtime");
                return System.IO.Directory.Exists(rt) && System.IO.Directory.EnumerateDirectories(rt)
                    .Any(d => System.IO.File.Exists(System.IO.Path.Combine(d, "runtimes", "win-x64", "whisper.dll")));
            }
            catch (Exception) { return false; }
        }

        /// <summary>The model file of a setting: a path as it is, a model name of the download list as ggml-&lt;name&gt;.bin in the
        /// model folder (the same rule as SpeechCore.ModelPath - a unit test keeps them equal).</summary>
        internal static string ModelPath(string setting, string folder = null)
        {
            var s = (setting ?? "").Trim().Trim('"');
            if (s.Length == 0) s = "small";
            if (s.IndexOf('\\') >= 0 || s.IndexOf('/') >= 0 || s.EndsWith(".bin", StringComparison.OrdinalIgnoreCase))
                return System.IO.Path.IsPathRooted(s) ? s : System.IO.Path.Combine(folder ?? ModelFolder, s);
            if (!Regex.IsMatch(s, @"^[A-Za-z0-9._-]+$")) return null;
            return System.IO.Path.Combine(folder ?? ModelFolder, "ggml-" + s + ".bin");
        }

        /// <summary>The model to record with: the chosen one when its file is there, else a model that is installed (a download
        /// that was stopped leaves only a .part file) - the best one first. Null when no model is on this PC.
        /// fallback: the name of the model used instead of the chosen one (null when the chosen one is used).</summary>
        internal static string UsableModel(string setting, out string fallback, string folder = null)
        {
            fallback = null;
            var chosen = ModelPath(setting, folder);
            if (chosen != null && System.IO.File.Exists(chosen)) return chosen;
            try
            {
                var dir = folder ?? ModelFolder;
                if (!System.IO.Directory.Exists(dir)) return null;
                var files = System.IO.Directory.GetFiles(dir, "ggml-*.bin");
                if (files.Length == 0) return null;
                string Name(string f) => System.IO.Path.GetFileNameWithoutExtension(f).Substring("ggml-".Length);
                var order = new[] { "large-v3-turbo-q5_0", "small", "base" };
                var best = files.OrderBy(f => { var i = Array.IndexOf(order, Name(f).ToLowerInvariant()); return i < 0 ? order.Length : i; })
                                .ThenByDescending(f => new System.IO.FileInfo(f).Length).First();
                fallback = Name(best);
                return best;
            }
            catch (Exception) { return null; }
        }

        /// <summary>Words of the trade the recognition should know even without a project (Whisper takes them as context).</summary>
        internal const string BaseTerms = "TwinCAT, PLC, MAIN, POU, FB, FC, DUT, GVL, ST, SFC, TON, TOF, TP, R_TRIG, F_TRIG, CTU, TcUnit, EtherCAT, ADS, NC, HMI";

        // Whisper reads at most 224 tokens of prompt - about 600 characters of names
        internal const int PromptChars = 600;

        /// <summary>The hint for the recognition: the base terms and the names of the project (most useful first, no duplicates).</summary>
        internal static string Prompt(IEnumerable<string> names, int maxChars = PromptChars)
        {
            var sb = new StringBuilder(BaseTerms);
            var seen = new HashSet<string>(BaseTerms.Split(',').Select(x => x.Trim()), StringComparer.OrdinalIgnoreCase);
            foreach (var n in names ?? Enumerable.Empty<string>())
            {
                var name = (n ?? "").Trim();
                if (name.Length < 2 || name.Length > 40 || !seen.Add(name)) continue;
                if (sb.Length + 2 + name.Length > maxChars) break;
                sb.Append(", ").Append(name);
            }
            return sb.ToString();
        }

        /// <summary>The names of the code objects in a .plcproj (&lt;Compile Include="POUs\Conveyor\ConveyorFB.TcPOU"&gt; -> ConveyorFB).</summary>
        internal static IEnumerable<string> ObjectNames(string plcprojText)
        {
            foreach (Match m in Regex.Matches(plcprojText ?? "", "<Compile\\s+Include=\"([^\"]+)\\.(TcPOU|TcGVL|TcDUT)\"", RegexOptions.IgnoreCase))
            {
                var path = System.Net.WebUtility.HtmlDecode(m.Groups[1].Value).Replace('/', '\\');
                var i = path.LastIndexOf('\\');
                yield return i >= 0 ? path.Substring(i + 1) : path;
            }
        }

        /// <summary>The language for the recognition: the setting, else the answer language ("de-DE" -> "de"); "request" or
        /// nothing -> the Windows language. "auto" stays.</summary>
        internal static string ResolveLanguage(string setting, string answerLanguage, string windowsLanguage)
        {
            string Two(string tag)
            {
                var t = (tag ?? "").Trim().ToLowerInvariant();
                var i = t.IndexOfAny(new[] { '-', '_' });
                return i > 0 ? t.Substring(0, i) : t;
            }
            var s = Two(setting);
            if (s.Length > 0) return s;
            var a = Two(answerLanguage);
            if (a.Length > 0 && a != "request") return a;
            var w = Two(windowsLanguage);
            return w.Length > 0 ? w : "en";
        }

        /// <summary>True for an address on this PC (the audio does not leave it): localhost, 127.x, ::1.</summary>
        internal static bool IsLocal(string url)
        {
            if (string.IsNullOrWhiteSpace(url)) return true;
            var u = url.Trim();
            if (!Regex.IsMatch(u, "^[a-z]+://", RegexOptions.IgnoreCase)) u = "http://" + u;
            if (!Uri.TryCreate(u, UriKind.Absolute, out var uri)) return false;
            var h = uri.Host.Trim('[', ']');
            return h.Equals("localhost", StringComparison.OrdinalIgnoreCase) || h.StartsWith("127.") || h == "::1";
        }

        /// <summary>The dictated text in place of the selection at the caret, with a space where it touches other words.
        /// Returns the new text and the caret behind the insertion.</summary>
        internal static (string Text, int Caret) Insert(string text, int selectionStart, int selectionLength, string add)
        {
            text = text ?? "";
            add = (add ?? "").Trim();
            selectionStart = Math.Max(0, Math.Min(selectionStart, text.Length));
            selectionLength = Math.Max(0, Math.Min(selectionLength, text.Length - selectionStart));
            if (add.Length == 0) return (text, selectionStart + selectionLength);
            var before = text.Substring(0, selectionStart);
            var after = text.Substring(selectionStart + selectionLength);
            if (before.Length > 0 && !char.IsWhiteSpace(before[before.Length - 1])) add = " " + add;
            if (after.Length > 0 && !char.IsWhiteSpace(after[0]) && !char.IsPunctuation(after[0])) add += " ";
            return (before + add + after, before.Length + add.Length);
        }

        /// <summary>The loudness of 16-bit PCM as 0..1 (RMS, scaled so normal speech fills about half).</summary>
        internal static double Level(byte[] pcm16, int count)
        {
            var n = Math.Min(count, pcm16?.Length ?? 0) / 2;
            if (n == 0) return 0;
            double sum = 0;
            for (int i = 0; i < n; i++)
            {
                var s = (short)(pcm16[2 * i] | pcm16[2 * i + 1] << 8) / 32768.0;
                sum += s * s;
            }
            var rms = Math.Sqrt(sum / n);
            // in decibels like audio programs (#616): linear, normal speech of a headset (often -35 dBFS) hardly moved the
            // meter; -60 dBFS = empty, -6 dBFS = full
            if (rms <= 0) return 0;
            var db = 20 * Math.Log10(rms);
            return Math.Max(0, Math.Min(1.0, (db + 60) / 54));
        }

        /// <summary>Raises quiet audio before the recognition (#616: headsets in hands-free mode are quiet): the loudest sample
        /// to about 90 % of full scale, at most 8 times louder; loud audio stays as it is.</summary>
        internal static void Normalize(byte[] pcm16)
        {
            if (pcm16 == null || pcm16.Length < 2) return;
            var n = pcm16.Length / 2;
            int peak = 0;
            for (int i = 0; i < n; i++) { var s = Math.Abs((int)(short)(pcm16[2 * i] | pcm16[2 * i + 1] << 8)); if (s > peak) peak = s; }
            if (peak == 0) return;
            var gain = Math.Min(8.0, 0.9 * 32767 / peak);
            if (gain <= 1.05) return;
            for (int i = 0; i < n; i++)
            {
                var s = (short)(pcm16[2 * i] | pcm16[2 * i + 1] << 8);
                var v = (int)Math.Round(s * gain);
                v = Math.Max(short.MinValue, Math.Min(short.MaxValue, v));
                pcm16[2 * i] = (byte)v; pcm16[2 * i + 1] = (byte)(v >> 8);
            }
        }

        /// <summary>Where the recognition ran, for the status line: "vulkan" -> GPU, "cpu"/"noavx" -> CPU, "api" -> the service.</summary>
        internal static string RuntimeLabel(string runtime, string serviceLabel)
        {
            var r = (runtime ?? "").Trim().ToLowerInvariant();
            if (r.Length == 0) return null;
            if (r == "api") return serviceLabel;
            return r.StartsWith("vulkan", StringComparison.Ordinal) && !r.Contains("gpu off") ? "GPU" : "CPU";
        }

        /// <summary>Level (0..1, see Level) below which a piece of audio counts as silence (room noise, breathing).</summary>
        internal const double SilenceLevel = 0.42;          // about -37 dBFS

        /// <summary>The optional stop after silence (#616): fed with the loudest level of each timer tick. Stop: speech was heard
        /// and then nothing for the configured seconds; Cancel: nothing was heard at all for that long (no audio to recognise).</summary>
        internal sealed class SilenceWatch
        {
            internal enum Result { Go, Stop, Cancel }
            readonly double seconds;
            double quiet;
            bool spoke;
            internal SilenceWatch(int seconds) { this.seconds = seconds; }
            internal Result Feed(double level, double elapsedSeconds)
            {
                if (seconds <= 0) return Result.Go;
                if (level >= SilenceLevel) { spoke = true; quiet = 0; return Result.Go; }
                quiet += elapsedSeconds;
                if (quiet + 1e-6 < seconds) return Result.Go;          // the ticks add up with rounding
                return spoke ? Result.Stop : Result.Cancel;
            }
        }

        /// <summary>"0:07" - minutes and seconds of a recording.</summary>
        internal static string Clock(TimeSpan t) => ((int)t.TotalMinutes).ToString(CultureInfo.InvariantCulture) + ":" + t.Seconds.ToString("00", CultureInfo.InvariantCulture);
    }
}

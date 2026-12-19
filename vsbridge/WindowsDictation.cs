// TcAgent Chat - voice input with the Windows speech recognition (engine "windows", TcAgent-internal#616).
// Windows.Media.SpeechRecognition (WinRT) in continuous dictation: no Win+H bar, the chat's own microphone button starts and
// stops it, the text arrives while the person talks (Hypothesis = the words so far, Final = a finished phrase).
// The audio goes over the internet to Microsoft (Windows' online speech recognition) - the settings say so in red, a company
// or team "api": false forbids it. Windows uses its default microphone; the setting "Online speech recognition"
// (Settings > Privacy > Speech) must be on.
//
// SPDX-License-Identifier: MIT
using System;
using System.Linq;
using System.Threading.Tasks;
using Windows.Globalization;
using Windows.Media.SpeechRecognition;

namespace TcAgentBridge
{
    internal sealed class WindowsDictation : IDisposable
    {
        /// <summary>HRESULT when "Online speech recognition" is off in the Windows privacy settings.</summary>
        internal const int PrivacyNotAccepted = unchecked((int)0x80045509);

        SpeechRecognizer recognizer;
        bool stopping;

        /// <summary>The words recognised so far in the current phrase (may still change). Raised off the UI thread.</summary>
        public event Action<string> Hypothesis;
        /// <summary>A finished phrase. Raised off the UI thread.</summary>
        public event Action<string> Final;
        /// <summary>The session ended: null when stopped normally, else the reason. Raised off the UI thread.</summary>
        public event Action<string> Ended;

        public string LanguageTag { get; private set; }

        /// <summary>A dictation language of Windows for the wanted one ("de", "en-US"): the exact tag, else the first with the
        /// same base language, preferring Windows' speech language; null = Windows' speech language.</summary>
        static Language Pick(string wanted)
        {
            if (string.IsNullOrWhiteSpace(wanted)) return null;
            var all = SpeechRecognizer.SupportedTopicLanguages.ToList();
            var exact = all.FirstOrDefault(l => string.Equals(l.LanguageTag, wanted, StringComparison.OrdinalIgnoreCase));
            if (exact != null) return exact;
            var b = wanted.Split('-')[0];
            bool Same(Language l) => string.Equals(l.LanguageTag.Split('-')[0], b, StringComparison.OrdinalIgnoreCase);
            var sys = SpeechRecognizer.SystemSpeechLanguage;
            if (sys != null && Same(sys)) return sys;
            return all.FirstOrDefault(Same);
        }

        /// <param name="language">"de", "en", a full tag, or null for Windows' speech language</param>
        /// <param name="silenceSeconds">stop after that long without speech; 0 = only by the button (up to maxMinutes)</param>
        public async Task Start(string language, int silenceSeconds, double maxMinutes)
        {
            var lang = Pick(language);
            recognizer = lang != null ? new SpeechRecognizer(lang) : new SpeechRecognizer();
            LanguageTag = recognizer.CurrentLanguage?.LanguageTag;
            recognizer.Constraints.Add(new SpeechRecognitionTopicConstraint(SpeechRecognitionScenario.Dictation, "dictation"));
            var compiled = await recognizer.CompileConstraintsAsync();
            if (compiled.Status != SpeechRecognitionResultStatus.Success)
                throw new InvalidOperationException("Windows speech recognition: " + compiled.Status);
            var session = recognizer.ContinuousRecognitionSession;
            session.AutoStopSilenceTimeout = silenceSeconds > 0 ? TimeSpan.FromSeconds(silenceSeconds) : TimeSpan.FromMinutes(maxMinutes);
            recognizer.HypothesisGenerated += (s, e) => { if (!stopping) Hypothesis?.Invoke(e.Hypothesis?.Text ?? ""); };
            session.ResultGenerated += (s, e) =>
            {
                if (stopping) return;
                var r = e.Result;
                if (r.Status == SpeechRecognitionResultStatus.Success && r.Confidence != SpeechRecognitionConfidence.Rejected)
                    Final?.Invoke(r.Text ?? "");
                else Final?.Invoke("");                      // the hypothesis is gone
            };
            session.Completed += (s, e) =>
            {
                var ok = e.Status == SpeechRecognitionResultStatus.Success || e.Status == SpeechRecognitionResultStatus.TimeoutExceeded
                         || e.Status == SpeechRecognitionResultStatus.UserCanceled;
                Ended?.Invoke(ok ? null : e.Status.ToString());
            };
            await session.StartAsync();
        }

        /// <summary>Stops listening; the phrase being spoken still arrives as Final, then Ended.</summary>
        public async Task Stop()
        {
            if (recognizer == null) return;
            try { await recognizer.ContinuousRecognitionSession.StopAsync(); } catch { }
        }

        /// <summary>Stops at once; nothing more arrives.</summary>
        public async Task Cancel()
        {
            stopping = true;
            if (recognizer == null) return;
            try { await recognizer.ContinuousRecognitionSession.CancelAsync(); } catch { }
        }

        public void Dispose()
        {
            stopping = true;
            try { recognizer?.Dispose(); } catch { }
            recognizer = null;
        }
    }
}

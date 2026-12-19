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
using Windows.Foundation;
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

        /// <summary>What happened, for bridge.log (states, results, end). Raised off the UI thread.</summary>
        public event Action<string> Log;

        public string LanguageTag { get; private set; }
        int hypotheses;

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
        public Task Start(string language, int silenceSeconds, double maxMinutes) =>
            // off the UI thread (multithreaded apartment): compiling the dictation takes a second, and the recognizer's events
            // come reliably there
            Task.Run(() => StartMta(language, silenceSeconds, maxMinutes));

        async Task StartMta(string language, int silenceSeconds, double maxMinutes)
        {
            var lang = Pick(language);
            recognizer = lang != null ? new SpeechRecognizer(lang) : new SpeechRecognizer();
            LanguageTag = recognizer.CurrentLanguage?.LanguageTag;
            recognizer.Constraints.Add(new SpeechRecognitionTopicConstraint(SpeechRecognitionScenario.Dictation, "dictation"));
            var compiled = await Wait(recognizer.CompileConstraintsAsync());
            if (compiled.Status != SpeechRecognitionResultStatus.Success)
                throw new InvalidOperationException("Windows speech recognition: " + compiled.Status);
            var session = recognizer.ContinuousRecognitionSession;
            session.AutoStopSilenceTimeout = silenceSeconds > 0 ? TimeSpan.FromSeconds(silenceSeconds) : TimeSpan.FromMinutes(maxMinutes);
            recognizer.StateChanged += (s, e) => Log?.Invoke("state " + e.State);
            recognizer.RecognitionQualityDegrading += (s, e) => Log?.Invoke("quality " + e.Problem);
            recognizer.HypothesisGenerated += (s, e) => { if (hypotheses++ == 0) Log?.Invoke("first hypothesis"); if (!stopping) Hypothesis?.Invoke(e.Hypothesis?.Text ?? ""); };
            session.ResultGenerated += (s, e) =>
            {
                if (stopping) return;
                var r = e.Result;
                Log?.Invoke($"result {r.Status}, {r.Confidence}, {(r.Text ?? "").Length} chars");
                if (r.Status == SpeechRecognitionResultStatus.Success && r.Confidence != SpeechRecognitionConfidence.Rejected)
                    Final?.Invoke(r.Text ?? "");
                else Final?.Invoke("");                      // the hypothesis is gone
            };
            session.Completed += (s, e) =>
            {
                Log?.Invoke("completed " + e.Status);
                var ok = e.Status == SpeechRecognitionResultStatus.Success || e.Status == SpeechRecognitionResultStatus.TimeoutExceeded
                         || e.Status == SpeechRecognitionResultStatus.UserCanceled;
                Ended?.Invoke(ok ? null : e.Status.ToString());
            };
            await Wait(session.StartAsync());
        }

        /// <summary>Stops listening; the phrase being spoken still arrives as Final, then Ended.</summary>
        public async Task Stop()
        {
            if (recognizer == null) return;
            try { await Wait(recognizer.ContinuousRecognitionSession.StopAsync()); } catch { }
        }

        /// <summary>Stops at once; nothing more arrives.</summary>
        public async Task Cancel()
        {
            stopping = true;
            if (recognizer == null) return;
            try { await Wait(recognizer.ContinuousRecognitionSession.CancelAsync()); } catch { }
        }

        // WinRT operations as tasks without System.Runtime.WindowsRuntime: its await helpers need the single Windows.winmd of
        // the Windows SDK, which the XAE Shell build on a PC without the SDK does not have (it uses System32\WinMetadata)
        static Task Wait(IAsyncAction a)
        {
            var t = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            a.Completed = (op, st) =>
            {
                if (st == AsyncStatus.Completed) t.TrySetResult(true);
                else if (st == AsyncStatus.Error) t.TrySetException(op.ErrorCode ?? new InvalidOperationException("WinRT error"));
                else t.TrySetCanceled();
            };
            return t.Task;
        }

        static Task<T> Wait<T>(IAsyncOperation<T> a)
        {
            var t = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
            a.Completed = (op, st) =>
            {
                if (st == AsyncStatus.Completed) { try { t.TrySetResult(op.GetResults()); } catch (Exception e) { t.TrySetException(e); } }
                else if (st == AsyncStatus.Error) t.TrySetException(op.ErrorCode ?? new InvalidOperationException("WinRT error"));
                else t.TrySetCanceled();
            };
            return t.Task;
        }

        public void Dispose()
        {
            stopping = true;
            try { recognizer?.Dispose(); } catch { }
            recognizer = null;
        }
    }
}

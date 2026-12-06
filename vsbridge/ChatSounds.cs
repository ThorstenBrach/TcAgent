// TcAgent Chat - sound and voice notices (chime, then a short spoken sentence) when the agent waits for the user:
//   question       a question card (AskUserQuestion, tc_ask_user) or a manual step / OIL dialog
//   confirmation   a permission card, a gate card (activate, PLC start/stop, ADS write) or a refactoring proposal
//   done           a long agent turn (> 60 s) has ended while the IDE is not in focus
//   quips          PlayQuip(key) - only the API and the files; when to say one belongs to the agent character
// The sound mode (chat-backends.json "soundMode": off | unfocused | always, default unfocused) decides when; the language
// follows the chat's answer language. The files and their rules: SoundPack.cs, sounds\sounds.json, sounds\SOUNDS-LICENSE.md.
// Playback runs on a background thread, one notice at a time (a notice while one plays is dropped); never throws.
//
// SPDX-License-Identifier: MIT
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Media;
using System.Runtime.InteropServices;
using System.Threading;
using System.Web.Script.Serialization;

namespace TcAgentBridge
{
    internal static class ChatSounds
    {
        /// <summary>An agent turn at least this long says "done" at its end (if the IDE is not in focus).</summary>
        internal static readonly TimeSpan DoneAfter = TimeSpan.FromSeconds(60);

        static readonly string Root = Path.Combine(Path.GetDirectoryName(typeof(ChatSounds).Assembly.Location) ?? "", "sounds");
        static readonly string SettingsFile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TcAgent", "chat-backends.json");
        static readonly string LogFile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TcAgent", "bridge", "bridge.log");
        static readonly int Pid = Process.GetCurrentProcess().Id;

        static readonly object gate = new object();
        static SoundMode mode = SoundMode.Unfocused;
        static string answerLanguage;
        static DateTime settingsStamp;
        static SoundPack pack;
        static DateTime packStamp;
        static int playing;                 // 1 while a notice plays

        /// <summary>Raised (any thread) when the mode changes, so the speaker icon of the chat follows.</summary>
        internal static event Action ModeChanged;

        // ------------------------------------------------------------------ settings
        /// <summary>The sound mode; read again from chat-backends.json when the file changed.</summary>
        internal static SoundMode Mode { get { Refresh(); lock (gate) return mode; } }

        /// <summary>The chat has changed the mode or the answer language (and saved it, if the file exists).</summary>
        internal static void Use(SoundMode newMode, string language)
        {
            bool changed;
            lock (gate)
            {
                changed = mode != newMode;
                mode = newMode; answerLanguage = language;
                try { settingsStamp = File.Exists(SettingsFile) ? File.GetLastWriteTimeUtc(SettingsFile) : default; } catch { }
            }
            if (changed) RaiseModeChanged();
        }

        static void Refresh()
        {
            try
            {
                var t = File.Exists(SettingsFile) ? File.GetLastWriteTimeUtc(SettingsFile) : default;
                SoundMode before, after;
                lock (gate)
                {
                    if (t == settingsStamp || t == default) return;
                    settingsStamp = t;
                    var js = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(File.ReadAllText(SettingsFile));
                    before = mode;
                    mode = SoundPack.ParseMode(js != null && js.TryGetValue("soundMode", out var m) ? m as string : null);
                    answerLanguage = js != null && js.TryGetValue("answerLanguage", out var al) ? al as string : null;
                    after = mode;
                }
                if (before != after) RaiseModeChanged();
            }
            catch (Exception ex) { Log("could not read the sound settings: " + ex.Message); }
        }

        static void RaiseModeChanged() { try { ModeChanged?.Invoke(); } catch { } }

        [DllImport("kernel32.dll")] static extern ushort GetUserDefaultUILanguage();

        static string WindowsLanguage
        {
            get { try { return new CultureInfo(GetUserDefaultUILanguage()).Name; } catch { return CultureInfo.CurrentUICulture.Name; } }
        }

        internal static string Language { get { Refresh(); lock (gate) return SoundPack.LanguageOf(answerLanguage, WindowsLanguage); } }

        static SoundPack Pack()
        {
            var file = Path.Combine(Root, "sounds.json");
            try
            {
                var t = File.Exists(file) ? File.GetLastWriteTimeUtc(file) : default;
                lock (gate)
                {
                    if (pack != null && t == packStamp) return pack;
                    packStamp = t;
                    pack = t == default ? new SoundPack()
                         : SoundPack.FromJson(new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(File.ReadAllText(file)));
                    return pack;
                }
            }
            catch (Exception ex) { Log("sounds.json is invalid: " + ex.Message); lock (gate) return pack = new SoundPack(); }
        }

        // ------------------------------------------------------------------ focus
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

        /// <summary>Whether the window in front belongs to this IDE (Visual Studio or the XAE Shell, also their dialogs).</summary>
        internal static bool IdeFocused()
        {
            try
            {
                var h = GetForegroundWindow();
                if (h == IntPtr.Zero) return false;
                GetWindowThreadProcessId(h, out var pid);
                return pid == Pid;
            }
            catch { return false; }
        }

        // ------------------------------------------------------------------ notices
        /// <summary>A card for the user: "question" or "confirmation". Plays per the sound mode.</summary>
        internal static void Notify(string ev)
        {
            try
            {
                if (!SoundPack.ShouldPlay(Mode, IdeFocused())) return;
                Play(Pack().Events.TryGetValue(ev ?? "", out var e) ? e : null, ev);
            }
            catch (Exception ex) { Log("sound " + ev + ": " + ex.Message); }
        }

        /// <summary>An agent turn has ended: "done" if it took long and the IDE is not in focus (mode unfocused or always).</summary>
        internal static void TurnEnded(TimeSpan took)
        {
            try
            {
                if (took < DoneAfter || Mode == SoundMode.Off || IdeFocused()) return;
                Play(Pack().Events.TryGetValue("done", out var e) ? e : null, "done");
            }
            catch (Exception ex) { Log("sound done: " + ex.Message); }
        }

        /// <summary>A quip of the agent character (sounds.json "quips"), unless the sounds are off. When to say one is up to
        /// the caller; returns false if it did not play (off, unknown key, another notice is playing).</summary>
        internal static bool PlayQuip(string key)
        {
            try
            {
                if (Mode == SoundMode.Off) return false;
                return Play(Pack().Quips.TryGetValue(key ?? "", out var e) ? e : null, "quip " + key, chime: false);
            }
            catch (Exception ex) { Log("quip " + key + ": " + ex.Message); return false; }
        }

        /// <summary>The "question" notice, whatever the mode (the menu item "Play test sound").</summary>
        internal static bool PlayTest()
        {
            try { return Play(Pack().Events.TryGetValue("question", out var e) ? e : null, "test"); }
            catch (Exception ex) { Log("test sound: " + ex.Message); return false; }
        }

        // the chime, then the voice - on a background thread; dropped while another notice plays
        static bool Play(SoundEntry entry, string what, bool chime = true)
        {
            var p = Pack();
            var files = new List<string>();
            if (chime && p.ChimePath(Root) is string c) files.Add(c);
            if (p.VoicePath(Root, Language, entry) is string v) files.Add(v);
            if (files.Count == 0) { Log("sound " + what + ": no file in " + Root); return false; }
            if (Interlocked.CompareExchange(ref playing, 1, 0) != 0) return false;
            try
            {
                var t = new Thread(() =>
                {
                    try
                    {
                        foreach (var f in files)
                            using (var sp = new SoundPlayer(f)) sp.PlaySync();
                    }
                    catch (Exception ex) { Log("sound " + what + ": " + ex.Message); }
                    finally { Interlocked.Exchange(ref playing, 0); }
                }) { IsBackground = true, Name = "TcAgent sound" };
                t.Start();
                return true;
            }
            catch (Exception ex) { Interlocked.Exchange(ref playing, 0); Log("sound " + what + ": " + ex.Message); return false; }
        }

        static void Log(string msg)
        {
            try { BridgePackage.AppendShared(LogFile, $"{DateTime.Now:HH:mm:ss.fff} [{Pid}] {msg}{Environment.NewLine}"); } catch { }
        }
    }
}

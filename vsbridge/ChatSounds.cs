// TcAgent Chat - sound and voice notices (chime, then a short spoken sentence) when the agent waits for the user:
//   question       a question card (AskUserQuestion, tc_ask_user) or a manual step / OIL dialog
//   confirmation   a permission card, a gate card (activate, PLC start/stop, ADS write) or a refactoring proposal
//   done           a long agent turn (> 60 s) has ended while the IDE is not in focus
//   quips          PlayQuip(key) - only the API and the files; when to say one belongs to the agent character
//   work sound     a short typing sound driven by the agent's tool calls ("workSound", default off; "workSoundIntervalSeconds"
//                  0..3600, default 10, old "workSoundIntervalMinutes" migrated): a tool call starts and the last typing is
//                  one interval ago, or a call still runs after one interval (again every interval); 0 = every call (#581).
//                  None while a card waits, per the sound mode; a notice stops it, a busy player leaves it out (#533)
// The sound mode (chat-backends.json "soundMode": off | unfocused | always, default unfocused) decides when; the language
// follows the chat's answer language. The voice character (chat-backends.json "voiceCharacter": normal | serious | funny | sarcastic,
// default normal) picks the sub-folder of the three notices - the first step of the agent character (internal ticket #520);
// "custom" picks the character per notice ("voiceCustom": { "question": "funny", ... }); "random" a character at random for
// every notice (#531). Equal notices in a row sound once
// per pause ("soundCooldownSeconds", default 10, 0 = no pause); the card always appears.
// Taskbar flash (#417): a waiting card (question, confirmation) flashes the IDE window and its taskbar button while the
// IDE is not in front, until it is activated or the card is answered ("flashMode": unfocused | off, default unfocused;
// independent of the sound mode).
// The dialog "Sound settings": ChatSoundsDialog.cs (previews of every character, the quips as a teaser).
// The files and their rules: SoundPack.cs, sounds\sounds.json, sounds\SOUNDS-LICENSE.md.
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
        static string voiceCharacter;       // the setting as written; Character resolves it against the pack
        static Dictionary<string, string> voiceCustom = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        static int cooldownSeconds = SoundPack.DefaultCooldownSeconds;
        static readonly SoundCooldown cooldown = new SoundCooldown();
        static volatile bool stopRequested; // "Stop" of the dialog: the sequence ends after the current file
        static DateTime settingsStamp;
        static SoundPack pack;
        static DateTime packStamp;
        static int playing;                 // 1 while a notice plays
        static bool workSound;              // "workSound": the typing sound while the agent works (default off)
        static int workIntervalSeconds = SoundPack.DefaultWorkIntervalSeconds;
        static readonly WorkSoundTimer work = new WorkSoundTimer();
        static int hoverPauseSeconds = SoundPack.DefaultHoverPauseSeconds;
        static Timer workClock;             // checks every second while a turn runs (long tool calls)
        static volatile SoundPlayer effectPlayer;   // the effect that plays now - a notice stops it
        static bool flash = true;           // "flashMode": flash the taskbar button for a waiting card (#417)
        static IntPtr flashedWindow;        // the window that flashes now (stopped when the wait ends)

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

        /// <summary>The chat has changed the voice character (and saved it, if the file exists).</summary>
        internal static void UseCharacter(string character)
        {
            lock (gate)
            {
                voiceCharacter = character;
                try { settingsStamp = File.Exists(SettingsFile) ? File.GetLastWriteTimeUtc(SettingsFile) : default; } catch { }
            }
            RaiseModeChanged();         // the tooltip of the speaker icon names the character
        }

        /// <summary>The dialog "Sound settings" has saved: everything at once (the file is already written, if it exists).</summary>
        internal static void UseSettings(SoundMode newMode, int cooldownSecs, string character, IDictionary<string, string> custom,
                                         bool workOn, int workSeconds, bool flashOn, int hoverPauseSecs)
        {
            lock (gate)
            {
                mode = newMode;
                flash = flashOn;
                workSound = workOn;
                workIntervalSeconds = SoundPack.ParseWorkIntervalSeconds(workSeconds);
                hoverPauseSeconds = SoundPack.ParseHoverPause(hoverPauseSecs);
                cooldownSeconds = Math.Max(0, Math.Min(SoundPack.MaxCooldownSeconds, cooldownSecs));
                voiceCharacter = character;
                voiceCustom = new Dictionary<string, string>(custom ?? new Dictionary<string, string>(), StringComparer.OrdinalIgnoreCase);
                try { settingsStamp = File.Exists(SettingsFile) ? File.GetLastWriteTimeUtc(SettingsFile) : default; } catch { }
            }
            RaiseModeChanged();
        }

        /// <summary>Whether a waiting card flashes the taskbar button while the IDE is not in front ("flashMode", default on).</summary>
        internal static bool Flash { get { Refresh(); lock (gate) return flash; } }

        /// <summary>Whether the typing sound plays now and then while the agent works ("workSound", default off).</summary>
        internal static bool WorkSound { get { Refresh(); lock (gate) return workSound; } }

        /// <summary>The interval of the typing sound in seconds ("workSoundIntervalSeconds" 0..3600, default 10; 0 = every tool call).</summary>
        internal static int WorkIntervalSeconds { get { Refresh(); lock (gate) return workIntervalSeconds; } }

        /// <summary>The pause between two hover quips of the figure in seconds ("hoverQuipPauseSeconds", 0 = none, #600).</summary>
        internal static int HoverPauseSeconds { get { Refresh(); lock (gate) return hoverPauseSeconds; } }

        /// <summary>The pause between equal notices in seconds (0 = none).</summary>
        internal static int CooldownSeconds { get { Refresh(); lock (gate) return cooldownSeconds; } }

        /// <summary>The characters of the profile "Custom" per notice (a copy; missing = normal).</summary>
        internal static Dictionary<string, string> Custom
        {
            get { Refresh(); lock (gate) return new Dictionary<string, string>(voiceCustom, StringComparer.OrdinalIgnoreCase); }
        }

        /// <summary>The character that speaks this notice now: the chosen one, with "Custom" the one picked for the notice, with
        /// "Random" one picked at random (a new pick per call).</summary>
        internal static string CharacterFor(string ev) => Pack().CharacterFor(ev, Character, Custom);

        /// <summary>The pack as it is now (sounds.json), for the dialog.</summary>
        internal static SoundPack CurrentPack => Pack();

        /// <summary>Whether the pack has a folder for the current language (else the voice speaks English).</summary>
        internal static bool HasLanguageFolder => HasLanguageFolderFor(Language);

        /// <summary>Whether the pack has a folder for this voice language (the language switch of the dialog).</summary>
        internal static bool HasLanguageFolderFor(string language)
        {
            try { return !string.IsNullOrEmpty(language) && Directory.Exists(Path.Combine(Root, language)); } catch { return false; }
        }

        /// <summary>The voice character, resolved against the pack: a known key of sounds.json "characters", else its default.</summary>
        internal static string Character { get { Refresh(); string c; lock (gate) c = voiceCharacter; return Pack().CharacterOf(c); } }

        /// <summary>The label of the current character for the menu and tooltips, in the language of the voice ("Serious", "Seriös").</summary>
        internal static string CharacterLabel
        {
            get
            {
                var c = Character;
                var lang = Language;
                return c == SoundPack.CustomCharacterKey ? UiText.Get("sounds.character.custom", lang)
                     : c == SoundPack.RandomCharacterKey ? UiText.Get("sounds.character.random", lang) : Pack().LabelOf(c, lang);
            }
        }

        /// <summary>The characters of the pack in their order: key and label.</summary>
        internal static IList<SoundCharacter> Characters => Pack().Characters;

        static void Refresh()
        {
            try
            {
                var t = File.Exists(SettingsFile) ? File.GetLastWriteTimeUtc(SettingsFile) : default;
                SoundMode before, after;
                bool characterChanged;
                lock (gate)
                {
                    if (t == settingsStamp || t == default) return;
                    settingsStamp = t;
                    var js = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(File.ReadAllText(SettingsFile));
                    before = mode;
                    var characterBefore = voiceCharacter;
                    mode = SoundPack.ParseMode(js != null && js.TryGetValue("soundMode", out var m) ? m as string : null);
                    answerLanguage = js != null && js.TryGetValue("answerLanguage", out var al) ? al as string : null;
                    voiceCharacter = js != null && js.TryGetValue("voiceCharacter", out var vc) ? vc as string : null;
                    voiceCustom = SoundPack.ParseCustom(js != null && js.TryGetValue("voiceCustom", out var cu) ? cu : null);
                    cooldownSeconds = SoundPack.ParseCooldown(js != null && js.TryGetValue("soundCooldownSeconds", out var cd) ? cd : null);
                    workSound = SoundPack.ParseWorkSound(js != null && js.TryGetValue("workSound", out var ws) ? ws : null);
                    workIntervalSeconds = SoundPack.ParseWorkIntervalSeconds(js != null && js.TryGetValue("workSoundIntervalSeconds", out var wi) ? wi : null,
                                                                            js != null && js.TryGetValue("workSoundIntervalMinutes", out var wm) ? wm : null);
                    hoverPauseSeconds = SoundPack.ParseHoverPause(js != null && js.TryGetValue("hoverQuipPauseSeconds", out var hp) ? hp : null);
                    flash = SoundPack.ParseFlash(js != null && js.TryGetValue("flashMode", out var fm) ? fm : null);
                    after = mode;
                    characterChanged = !string.Equals(characterBefore, voiceCharacter, StringComparison.OrdinalIgnoreCase);
                }
                if (before != after || characterChanged) RaiseModeChanged();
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

        /// <summary>The voice language a value of the answer language would give ("de", null = Windows, "request" = Windows):
        /// the language switch of the dialog before it is saved.</summary>
        internal static string LanguageFor(string answerLanguageSetting) => SoundPack.LanguageOf(answerLanguageSetting, WindowsLanguage);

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

        // ------------------------------------------------------------------ taskbar flash (#417)
        [StructLayout(LayoutKind.Sequential)]
        struct FLASHWINFO { public uint cbSize; public IntPtr hwnd; public uint dwFlags; public uint uCount; public uint dwTimeout; }
        [DllImport("user32.dll")] static extern bool FlashWindowEx(ref FLASHWINFO info);
        const uint FLASHW_STOP = 0, FLASHW_ALL = 3, FLASHW_TIMERNOFG = 12;

        // the main window of the IDE (Visual Studio or the XAE Shell); the process's main window if WPF has none
        static IntPtr IdeWindow()
        {
            IntPtr h = IntPtr.Zero;
            try
            {
                var app = System.Windows.Application.Current;
                if (app != null)
                    h = (IntPtr)app.Dispatcher.Invoke(new Func<IntPtr>(() =>
                        app.MainWindow != null ? new System.Windows.Interop.WindowInteropHelper(app.MainWindow).Handle : IntPtr.Zero));
            }
            catch { }
            if (h == IntPtr.Zero) try { h = Process.GetCurrentProcess().MainWindowHandle; } catch { }
            return h;
        }

        static void FlashIde(bool start)
        {
            IntPtr h;
            lock (gate) h = start ? IntPtr.Zero : flashedWindow;
            if (start) h = IdeWindow();
            if (h == IntPtr.Zero) return;
            var info = new FLASHWINFO { hwnd = h, dwFlags = start ? FLASHW_ALL | FLASHW_TIMERNOFG : FLASHW_STOP };
            info.cbSize = (uint)Marshal.SizeOf(info);
            FlashWindowEx(ref info);
            lock (gate) flashedWindow = start ? h : IntPtr.Zero;
        }

        // ------------------------------------------------------------------ notices
        /// <summary>A card for the user: "question" or "confirmation". Flashes the taskbar button (if on and the IDE is not in
        /// front, until it is activated) and plays per the sound mode.</summary>
        internal static void Notify(string ev)
        {
            var focused = IdeFocused();
            try
            {
                if (SoundPack.ShouldFlash(Flash, focused)) { FlashIde(true); Log("flash: " + ev + " waits - the taskbar button flashes until the IDE is activated"); }
            }
            catch (Exception ex) { Log("flash " + ev + ": " + ex.Message); }
            try
            {
                if (!SoundPack.ShouldPlay(Mode, focused)) return;
                PlayEvent(ev, ev, pause: true);
            }
            catch (Exception ex) { Log("sound " + ev + ": " + ex.Message); }
        }

        /// <summary>An agent turn has ended: "done" if it took long and the IDE is not in focus (mode unfocused or always).</summary>
        internal static void TurnEnded(TimeSpan took)
        {
            try
            {
                if (took < DoneAfter || Mode == SoundMode.Off || IdeFocused()) return;
                PlayEvent("done", "done", pause: true);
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

        /// <summary>What the agent says when the mouse keeps coming back to its figure (#600), in the current character; not the
        /// last one again. Null if the pack has none.</summary>
        internal static SoundEntry HoverQuip(string lastText) => Pack().PickHoverQuip(Character, lastText);

        /// <summary>The voice of a hover quip, if its entry names a file that is there and the sound mode plays now; how long
        /// it takes (zero: it does not play).</summary>
        internal static TimeSpan PlayHoverQuip(SoundEntry quip)
        {
            try
            {
                if (quip == null || !SoundPack.ShouldPlay(Mode, IdeFocused())) return TimeSpan.Zero;
                var file = Pack().VoicePath(Root, Language, quip);
                if (file == null || !Play(quip, "hover quip", chime: false)) return TimeSpan.Zero;
                return TimeSpan.FromSeconds(new FileInfo(file).Length / 48000.0);     // the format of the pack: 24 kHz, 16 bit, mono
            }
            catch (Exception ex) { Log("hover quip: " + ex.Message); return TimeSpan.Zero; }
        }

        /// <summary>The "question" notice of the chosen character, whatever the mode (the menu item "Play test sound").</summary>
        internal static bool PlayTest()
        {
            try { return PlayEvent("question", "test"); }
            catch (Exception ex) { Log("test sound: " + ex.Message); return false; }
        }

        /// <summary>A notice in the voice of a given character ("custom": the one picked for the notice), whatever the mode and
        /// the pause (the preview grid of the dialog). False if the file is missing or a sound plays.</summary>
        internal static bool PlayPreview(string ev, string character, IDictionary<string, string> custom = null, string language = null)
        {
            try
            {
                var p = Pack();
                var c = p.CharacterFor(ev, character, custom ?? Custom);
                var lang = language ?? Language;
                return Play(p.Events.TryGetValue(ev ?? "", out var e) ? e : null, "preview " + ev, character: c, text: p.TextOf(ev, c, lang), language: lang);
            }
            catch (Exception ex) { Log("sound preview: " + ex.Message); return false; }
        }

        /// <summary>A quip, whatever the mode (the teaser in the dialog); false if its file is missing or a sound plays.</summary>
        internal static bool PlayQuipPreview(string key, string language = null)
        {
            try { return Play(Pack().Quips.TryGetValue(key ?? "", out var e) ? e : null, "quip preview " + key, chime: false, language: language); }
            catch (Exception ex) { Log("quip preview " + key + ": " + ex.Message); return false; }
        }

        /// <summary>The quips of sounds.json whose file is there in the current language (or English): key and text in that language.</summary>
        internal static List<KeyValuePair<string, string>> InstalledQuips(string language = null)
        {
            var list = new List<KeyValuePair<string, string>>();
            try
            {
                var p = Pack();
                var lang = language ?? Language;
                foreach (var kv in p.Quips)
                    if (p.VoicePath(Root, lang, kv.Value) != null) list.Add(new KeyValuePair<string, string>(kv.Key, kv.Value.TextIn(lang)));
            }
            catch (Exception ex) { Log("quips: " + ex.Message); }
            return list;
        }

        /// <summary>Notices one after the other (the button "Play all" of the dialog): one chime, then each voice with a short
        /// gap; done runs on the UI thread at the end. False if nothing can play or a sound plays already. StopPlaying ends it.</summary>
        internal static bool PlaySequence(IList<KeyValuePair<string, string>> noticeAndCharacter, IDictionary<string, string> custom, Action done = null,
                                          string language = null)
        {
            try
            {
                var p = Pack();
                var lang = language ?? Language;
                var files = new List<string>();
                foreach (var nc in noticeAndCharacter)
                {
                    var c = p.CharacterFor(nc.Key, nc.Value, custom);
                    if (p.Events.TryGetValue(nc.Key ?? "", out var e) && p.VoicePath(Root, lang, e, character: c) is string f) files.Add(f);
                }
                if (files.Count == 0) return false;
                if (p.ChimePath(Root) is string chime) files.Insert(0, chime);
                Log($"sound play all: {files.Count} file(s)");
                return Start(files, "play all", done, 350);
            }
            catch (Exception ex) { Log("sound play all: " + ex.Message); return false; }
        }

        // ------------------------------------------------------------------ the typing sound while the agent works (#533)
        /// <summary>A turn of this chat has started: its tool calls may type (if "workSound" is on).</summary>
        internal static void WorkStarted(object chat)
        {
            try
            {
                if (!work.TurnStarted(chat)) return;
                lock (gate)
                {
                    workClock?.Dispose();
                    workClock = new Timer(_ => WorkTick(), null, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1));
                }
            }
            catch (Exception ex) { Log("work sound: " + ex.Message); }
        }

        /// <summary>A turn of this chat has ended (stopped, failed or answered): no more typing for it.</summary>
        internal static void WorkEnded(object chat)
        {
            try
            {
                if (!work.TurnEnded(chat)) return;
                lock (gate) { workClock?.Dispose(); workClock = null; }
            }
            catch (Exception ex) { Log("work sound: " + ex.Message); }
        }

        /// <summary>The agent waits for the user (a card, a manual step): no typing until WaitEnded; a typing sound that
        /// plays now stops.</summary>
        internal static void WaitStarted() { work.BeginWait(); StopEffect(); }

        /// <summary>The user has answered: running tool calls count again from now.</summary>
        internal static void WaitEnded()
        {
            work.EndWait();
            // the card is answered (or gone): the taskbar button stops flashing once nothing waits any more (#417)
            try { if (!work.Waiting) FlashIde(false); } catch { }
        }

        /// <summary>A tool call of this chat starts (reader thread): typing, if the last one is one interval ago (#581).</summary>
        internal static void WorkToolStarted(object chat, string id, string name)
        {
            try
            {
                var secs = WorkIntervalSeconds;
                if (!work.ToolStarted(chat, id, TimeSpan.FromSeconds(secs)) || !WorkSound) return;
                PlayTyping("tool call " + name + (secs > 0 ? ", every " + secs + " s at most" : ""));
            }
            catch (Exception ex) { Log("work sound: " + ex.Message); }
        }

        /// <summary>A tool call of this chat has ended.</summary>
        internal static void WorkToolEnded(object chat, string id) { try { work.ToolEnded(chat, id); } catch { } }

        // every second while a turn runs: a tool call that runs for one interval types again (sign of life), every interval
        static void WorkTick()
        {
            try
            {
                var secs = WorkIntervalSeconds;
                if (!work.Due(TimeSpan.FromSeconds(secs)) || !WorkSound) return;
                PlayTyping("a tool call still runs, every " + secs + " s");
            }
            catch (Exception ex) { Log("work sound: " + ex.Message); }
        }

        // the typing sound, unless the mode forbids it or another sound plays (then it is left out)
        static void PlayTyping(string why)
        {
            if (!SoundPack.ShouldPlay(Mode, IdeFocused())) { Log("work sound: left out - the IDE is in front (sound mode " + SoundPack.ModeName(Mode) + ")"); return; }
            if (IsPlaying) { Log("work sound: left out - another sound plays"); return; }
            if (PlayEffect(SoundPack.TypingEffect, "work sound")) Log("work sound: typing (" + why + ")");
        }

        /// <summary>The typing sound, whatever the mode (the ▶ of the dialog); false if its file is missing or a sound plays.</summary>
        internal static bool PlayWorkPreview() => PlayEffect(SoundPack.TypingEffect, "work sound preview");

        /// <summary>Whether the pack has the typing sound.</summary>
        internal static bool HasWorkSound { get { try { return Pack().EffectPath(Root, SoundPack.TypingEffect) != null; } catch { return false; } } }

        // an effect on a background thread, one sound at a time; a notice that comes meanwhile stops it (Start)
        static bool PlayEffect(string key, string what)
        {
            var f = Pack().EffectPath(Root, key);
            if (f == null) { Log(what + ": no file for effect '" + key + "' in " + Root); return false; }
            if (Interlocked.CompareExchange(ref playing, 1, 0) != 0) return false;
            try
            {
                var sp = new SoundPlayer(f);
                effectPlayer = sp;
                var t = new Thread(() =>
                {
                    try { sp.PlaySync(); }
                    catch (Exception ex) { Log(what + ": " + ex.Message); }
                    finally { effectPlayer = null; sp.Dispose(); Interlocked.Exchange(ref playing, 0); }
                }) { IsBackground = true, Name = "TcAgent effect" };
                t.Start();
                return true;
            }
            catch (Exception ex) { effectPlayer = null; Interlocked.Exchange(ref playing, 0); Log(what + ": " + ex.Message); return false; }
        }

        // stops the effect that plays now and waits a moment until its thread has let go (notices win)
        static void StopEffect()
        {
            var sp = effectPlayer;
            if (sp == null) return;
            try { sp.Stop(); } catch { }
            for (var i = 0; i < 25 && Volatile.Read(ref playing) != 0; i++) Thread.Sleep(20);
        }

        /// <summary>Ends "Play all" after the file that plays now.</summary>
        internal static void StopPlaying() => stopRequested = true;

        internal static bool IsPlaying => Volatile.Read(ref playing) != 0;

        // a notice (question, confirmation, done) in the voice of the chosen character; pause: equal notices wait for the pause
        static bool PlayEvent(string ev, string what, bool pause = false)
        {
            var p = Pack();
            var character = CharacterFor(ev);
            var secs = CooldownSeconds;
            if (pause && !cooldown.Allowed(ev, TimeSpan.FromSeconds(secs), out var wait))
            {
                Log($"sound {what}: left out - the same notice sounded less than {secs} s ago (again in {Math.Ceiling(wait.TotalSeconds)} s)");
                return false;
            }
            var played = Play(p.Events.TryGetValue(ev ?? "", out var e) ? e : null, what, character: character, text: p.TextOf(ev, character, Language));
            if (played && pause) cooldown.Played(ev);
            return played;
        }

        // the chime, then the voice - on a background thread; dropped while another notice plays; language: the voice
        // language (null = the current one); text: the line in that language for the log
        static bool Play(SoundEntry entry, string what, bool chime = true, string character = null, string text = null, string language = null)
        {
            var p = Pack();
            var files = new List<string>();
            if (chime && p.ChimePath(Root) is string c) files.Add(c);
            var voice = p.VoicePath(Root, language ?? Language, entry, character: character);
            if (voice != null) files.Add(voice);
            if (files.Count == 0) { Log("sound " + what + ": no file in " + Root); return false; }
            if (!Start(files, what, null, 0)) return false;
            if (character != null) Log($"sound {what} ({character}): {voice ?? "chime only"} - \"{text}\"");
            return true;
        }

        // plays the files one after the other on a background thread; one sound at a time (false if one plays already);
        // gapMs: a pause between the voices of a sequence; done: on the UI thread at the end
        static bool Start(List<string> files, string what, Action done, int gapMs)
        {
            if (effectPlayer != null) StopEffect();     // a notice never waits for the typing sound
            if (Interlocked.CompareExchange(ref playing, 1, 0) != 0) return false;
            stopRequested = false;
            var ui = System.Windows.Application.Current?.Dispatcher;
            try
            {
                var t = new Thread(() =>
                {
                    try
                    {
                        for (var i = 0; i < files.Count && !stopRequested; i++)
                        {
                            using (var sp = new SoundPlayer(files[i])) sp.PlaySync();
                            if (gapMs > 0 && i > 0 && i < files.Count - 1) Thread.Sleep(gapMs);
                        }
                    }
                    catch (Exception ex) { Log("sound " + what + ": " + ex.Message); }
                    finally
                    {
                        Interlocked.Exchange(ref playing, 0);
                        if (done != null) try { ui?.BeginInvoke(done); } catch { }
                    }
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

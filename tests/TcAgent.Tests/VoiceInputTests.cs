// Tests for the voice input of the chat (internal#573): the pure parts of TcAgent.exe stt (src/SpeechCore.cs) and of the
// chat (vsbridge/VoiceCore.cs) - WAV and multipart bodies, the endpoint address, the model catalog and paths, the clean-up of
// a transcription, the settings, the vocabulary prompt, inserting at the cursor.
//
// SPDX-License-Identifier: MIT
using System.Text;
using TcAgentBridge;
using Xunit;

namespace TcAgent.Tests;

public sealed class VoiceInputTests
{
    static byte[] Pcm(params short[] samples)
    {
        var b = new byte[samples.Length * 2];
        for (int i = 0; i < samples.Length; i++) { b[2 * i] = (byte)(samples[i] & 0xFF); b[2 * i + 1] = (byte)((samples[i] >> 8) & 0xFF); }
        return b;
    }

    [Fact]
    public void Wav_has_a_16k_mono_16bit_header_and_the_audio()
    {
        var pcm = Pcm(0, 1000, -1000, short.MaxValue);
        var wav = SpeechCore.Wav(pcm);
        Assert.Equal(44 + pcm.Length, wav.Length);
        Assert.Equal("RIFF", Encoding.ASCII.GetString(wav, 0, 4));
        Assert.Equal("WAVE", Encoding.ASCII.GetString(wav, 8, 4));
        Assert.Equal(1, BitConverter.ToInt16(wav, 22));          // mono
        Assert.Equal(16000, BitConverter.ToInt32(wav, 24));      // rate
        Assert.Equal(16, BitConverter.ToInt16(wav, 34));         // bits
        Assert.Equal(pcm.Length, BitConverter.ToInt32(wav, 40)); // data size
        Assert.Equal(pcm, wav.Skip(44).ToArray());
    }

    [Fact]
    public void Samples_are_scaled_to_minus_one_to_one()
    {
        var s = SpeechCore.Samples(Pcm(0, 16384, -32768));
        Assert.Equal(new[] { 0f, 0.5f, -1f }, s);
        Assert.Equal(0.5, SpeechCore.Seconds(new byte[16000]), 3);
    }

    [Theory]
    [InlineData("http://127.0.0.1:8080", "http://127.0.0.1:8080/v1/audio/transcriptions")]
    [InlineData("127.0.0.1:8080/", "http://127.0.0.1:8080/v1/audio/transcriptions")]
    [InlineData("https://speech.example.com/v1", "https://speech.example.com/v1/audio/transcriptions")]
    [InlineData("http://gpu-pc:8000/v1/audio/transcriptions", "http://gpu-pc:8000/v1/audio/transcriptions")]
    [InlineData("http://gpu-pc:8000/inference/transcriptions/", "http://gpu-pc:8000/inference/transcriptions")]
    [InlineData("", null)]
    [InlineData("ftp://x", null)]
    public void Transcription_endpoint_from_the_address(string url, string expected) => Assert.Equal(expected, SpeechCore.TranscriptionsUrl(url));

    [Fact]
    public void Multipart_body_has_file_model_language_prompt_and_format()
    {
        var (body, type) = SpeechCore.Multipart(new byte[] { 1, 2, 3 }, "whisper-1", "de", "TON, MAIN", "BOUND");
        Assert.Equal("multipart/form-data; boundary=BOUND", type);
        var text = Encoding.UTF8.GetString(body);
        Assert.Contains("name=\"file\"; filename=\"speech.wav\"\r\nContent-Type: audio/wav", text);
        Assert.Contains("name=\"model\"\r\n\r\nwhisper-1\r\n", text);
        Assert.Contains("name=\"language\"\r\n\r\nde\r\n", text);
        Assert.Contains("name=\"prompt\"\r\n\r\nTON, MAIN\r\n", text);
        Assert.Contains("name=\"response_format\"\r\n\r\njson\r\n", text);
        Assert.EndsWith("--BOUND--\r\n", text);
        // auto: no language field, the service detects it; no model: whisper-1
        var auto = Encoding.UTF8.GetString(SpeechCore.Multipart(new byte[0], "", "auto", null, "B").Body);
        Assert.DoesNotContain("name=\"language\"", auto);
        Assert.DoesNotContain("name=\"prompt\"", auto);
        Assert.Contains("whisper-1", auto);
    }

    [Theory]
    [InlineData("[BLANK_AUDIO]", "")]
    [InlineData(" Create a function block   for a conveyor. ", "Create a function block for a conveyor.")]
    [InlineData("(Musik) Starte den Test. [Applaus]", "Starte den Test.")]
    [InlineData(" . ", "")]
    [InlineData("TON und R_TRIG", "TON und R_TRIG")]
    public void Clean_text_drops_whisper_markers(string raw, string expected) => Assert.Equal(expected, SpeechCore.CleanText(raw));

    [Fact]
    public void Silence_stop_is_optional_and_needs_speech_first()
    {
        var off = new VoiceCore.SilenceWatch(0);
        for (int i = 0; i < 100; i++) Assert.Equal(VoiceCore.SilenceWatch.Result.Go, off.Feed(0, 0.1));

        var w = new VoiceCore.SilenceWatch(2);
        Assert.Equal(VoiceCore.SilenceWatch.Result.Go, w.Feed(0.5, 0.1));          // speech
        for (int i = 0; i < 19; i++) Assert.Equal(VoiceCore.SilenceWatch.Result.Go, w.Feed(0.01, 0.1));
        Assert.Equal(VoiceCore.SilenceWatch.Result.Go, w.Feed(0.6, 0.1));          // speech again: the pause starts over
        for (int i = 0; i < 19; i++) w.Feed(0, 0.1);
        Assert.Equal(VoiceCore.SilenceWatch.Result.Stop, w.Feed(0, 0.1));

        var quiet = new VoiceCore.SilenceWatch(1);                                // nothing said at all: cancel, nothing to recognise
        for (int i = 0; i < 9; i++) quiet.Feed(0.02, 0.1);
        Assert.Equal(VoiceCore.SilenceWatch.Result.Cancel, quiet.Feed(0.02, 0.1));

        var back = VoiceSettings.From(new VoiceSettings { SilenceStopSeconds = 4 }.ToJson());
        Assert.Equal(4, back.SilenceStopSeconds);
        Assert.Equal(0, VoiceSettings.From(new Dictionary<string, object>()).SilenceStopSeconds);
        Assert.Equal(VoiceSettings.MaxSilenceStopSeconds, VoiceSettings.From(new Dictionary<string, object> { ["silenceStopSeconds"] = 999 }).SilenceStopSeconds);
    }

    [Fact]
    public void Missing_model_falls_back_to_an_installed_one()
    {
        var dir = Path.Combine(Path.GetTempPath(), "tcagent-voice-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            Assert.Null(VoiceCore.UsableModel("small", out var none, dir));
            Assert.Null(none);
            // a download that stopped leaves only a .part file: it does not count
            File.WriteAllText(Path.Combine(dir, "ggml-small.bin.part"), "x");
            File.WriteAllText(Path.Combine(dir, "ggml-base.bin"), "x");
            File.WriteAllText(Path.Combine(dir, "ggml-large-v3-turbo-q5_0.bin"), "x");
            Assert.Equal(Path.Combine(dir, "ggml-large-v3-turbo-q5_0.bin"), VoiceCore.UsableModel("small", out var fb, dir));
            Assert.Equal("large-v3-turbo-q5_0", fb);
            // the chosen one is there: no fallback
            Assert.Equal(Path.Combine(dir, "ggml-base.bin"), VoiceCore.UsableModel("base", out var none2, dir));
            Assert.Null(none2);
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void Model_catalog_is_complete_and_the_chat_finds_the_same_files()
    {
        Assert.Contains(SpeechCore.Models, m => m.Name == SpeechCore.DefaultModel);
        foreach (var m in SpeechCore.Models)
        {
            Assert.Matches("^[0-9a-f]{40}$", m.Sha1);
            Assert.StartsWith("https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-", SpeechCore.ModelUrl(m));
            // the chat computes the path without TcAgent.exe: both must agree
            Assert.Equal(SpeechCore.ModelPath(m.Name, "models"), VoiceCore.ModelPath(m.Name, "models"));
            Assert.Equal(Path.Combine("models", m.File), VoiceCore.ModelPath(m.Name, "models"));
        }
        Assert.Equal(SpeechCore.ModelPath("", "x"), VoiceCore.ModelPath("", "x"));
        var own = Path.Combine(Path.GetTempPath(), "share", "ggml-medium.bin");      // an own file stays as it is
        Assert.Equal(own, VoiceCore.ModelPath(own));
        Assert.Equal(own, SpeechCore.ModelPath(own));
        Assert.Null(SpeechCore.ModelPath("nonsense"));
    }

    [Theory]
    [InlineData("de-DE", "de")]
    [InlineData("", "auto")]
    [InlineData("AUTO", "auto")]
    [InlineData("en", "en")]
    public void Language_tag_to_whisper_language(string tag, string expected) => Assert.Equal(expected, SpeechCore.Language(tag));

    [Fact]
    public void Settings_are_off_by_default_and_round_trip()
    {
        var d = VoiceSettings.From(null);
        Assert.False(d.Enabled);
        Assert.Equal("whisper", d.Engine);
        Assert.Equal("small", d.Model);
        Assert.Equal(-1, d.Device);
        Assert.True(d.Vocabulary);
        Assert.False(d.AutoSend);
        Assert.True(d.Live);
        Assert.False(VoiceSettings.From(new VoiceSettings { Live = false }.ToJson()).Live);
        var v = new VoiceSettings { Enabled = true, Engine = "api", ApiUrl = "http://127.0.0.1:8080", ApiKeyVar = "MY_KEY", Device = 2, AutoSend = true, Language = "de" };
        var back = VoiceSettings.From(v.ToJson());
        Assert.True(back.Enabled); Assert.True(back.UsesApi); Assert.Equal(2, back.Device); Assert.True(back.AutoSend);
        Assert.Equal("http://127.0.0.1:8080", back.ApiUrl); Assert.Equal("MY_KEY", back.ApiKeyVar); Assert.Equal("de", back.Language);
        // a hand-written odd value falls back to the default
        Assert.Equal("whisper", VoiceSettings.From(new Dictionary<string, object> { ["engine"] = "dragon" }).Engine);
    }

    [Theory]
    [InlineData("", null, "de-DE", "de")]
    [InlineData("", "en-US", "de-DE", "en")]
    [InlineData("", "request", "de-DE", "de")]
    [InlineData("auto", "en", "de-DE", "auto")]
    [InlineData("de", "en", "en-US", "de")]
    [InlineData("", null, null, "en")]
    public void Recognition_language_follows_the_setting_then_the_answer_language(string setting, string answer, string windows, string expected) =>
        Assert.Equal(expected, VoiceCore.ResolveLanguage(setting, answer, windows));

    [Fact]
    public void Prompt_has_the_base_terms_and_project_names_without_duplicates_within_the_limit()
    {
        var names = new[] { "MAIN", "ConveyorFB", "ConveyorFB", "TON", "x", new string('A', 60) }.Concat(Enumerable.Range(0, 200).Select(i => "Station" + i + "FB"));
        var p = VoiceCore.Prompt(names);
        Assert.StartsWith(VoiceCore.BaseTerms, p);
        Assert.Contains("ConveyorFB", p);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(p, "ConveyorFB"));
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(p, @"\bMAIN\b"));
        Assert.DoesNotContain(", x,", p);
        Assert.True(p.Length <= VoiceCore.PromptChars);
    }

    [Fact]
    public void Object_names_come_from_the_plcproj()
    {
        var plcproj = "<Compile Include=\"POUs\\MAIN.TcPOU\"><SubType>Code</SubType></Compile>\n<Compile Include=\"POUs/Conveyor/ConveyorFB.TcPOU\" />\n" +
                      "<Compile Include=\"DUTs\\StateEnum.TcDUT\" /><Compile Include=\"GVLs\\Io.TcGVL\" /><Compile Include=\"PlcTask.TcTTO\" />";
        Assert.Equal(new[] { "MAIN", "ConveyorFB", "StateEnum", "Io" }, VoiceCore.ObjectNames(plcproj).ToArray());
    }

    [Theory]
    [InlineData("", 0, 0, "Start the test", "Start the test", 14)]
    [InlineData("Please", 6, 0, "start", "Please start", 12)]
    [InlineData("Please now", 6, 1, "start", "Please start now", 13)]
    [InlineData("Hello", 0, 0, "Well", "Well Hello", 5)]
    [InlineData("Fix it.", 6, 0, "now", "Fix it now.", 10)]
    [InlineData("abc", 1, 1, "  ", "abc", 2)]
    public void Insert_at_the_caret_with_spaces(string text, int start, int length, string add, string expected, int caret)
    {
        var (t, c) = VoiceCore.Insert(text, start, length, add);
        Assert.Equal(expected, t);
        Assert.Equal(caret, c);
    }

    [Fact]
    public void Level_is_zero_for_silence_and_grows_with_loudness()
    {
        Assert.Equal(0, VoiceCore.Level(new byte[3200], 3200));
        var quiet = VoiceCore.Level(Pcm(Enumerable.Repeat((short)500, 1600).ToArray()), 3200);
        var loud = VoiceCore.Level(Pcm(Enumerable.Repeat((short)8000, 1600).ToArray()), 3200);
        Assert.True(quiet > 0 && loud > quiet && loud <= 1);
        // a quiet headset (about -36 dBFS) shows a good part of the meter, not a sliver
        var headset = VoiceCore.Level(Pcm(Enumerable.Repeat((short)520, 1600).ToArray()), 3200);
        Assert.InRange(headset, 0.4, 0.5);
    }

    [Fact]
    public void Quiet_audio_is_raised_before_the_recognition_at_most_eightfold()
    {
        var quiet = Pcm(new short[] { 1000, -2000, 500 });
        VoiceCore.Normalize(quiet);
        Assert.Equal(16000, (short)(quiet[2] | quiet[3] << 8) * -1);          // 8x, the limit
        var loud = Pcm(new short[] { 20000, -10000 });
        VoiceCore.Normalize(loud);
        Assert.Equal(29490, (short)(loud[0] | loud[1] << 8));                 // peak to 90 %
    }

    [Theory]
    [InlineData("http://127.0.0.1:8080", true)]
    [InlineData("localhost:9000", true)]
    [InlineData("http://[::1]:8080", true)]
    [InlineData("https://api.example.com/v1", false)]
    [InlineData("http://gpu-pc:8000", false)]
    public void Local_address_keeps_the_audio_on_the_pc(string url, bool local) => Assert.Equal(local, VoiceCore.IsLocal(url));

    [Fact]
    public void Clock_shows_minutes_and_seconds() => Assert.Equal("1:07", VoiceCore.Clock(TimeSpan.FromSeconds(67)));

    // ------------------------------------------------------------------ runtime installed on demand, company/team decisions
    static string Repo([System.Runtime.CompilerServices.CallerFilePath] string here = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", ".."));

    [Fact]
    public void Runtime_packages_match_the_managed_Whisper_net_and_are_not_shipped()
    {
        var csproj = File.ReadAllText(Path.Combine(Repo(), "TcAgent.csproj"));
        Assert.Contains($"<PackageReference Include=\"Whisper.net\" Version=\"{SpeechCore.RuntimeVersion}\" />", csproj);
        Assert.DoesNotContain("Whisper.net.Runtime", csproj.Split('\n').Where(l => l.Contains("<PackageReference")).Aggregate("", (a, b) => a + b));
        foreach (var p in SpeechCore.RuntimePackages)
        {
            Assert.Matches("^[0-9a-f]{64}$", p.Sha256);
            Assert.Equal($"https://api.nuget.org/v3-flatcontainer/{p.Id.ToLowerInvariant()}/{SpeechCore.RuntimeVersion}/{p.Id.ToLowerInvariant()}.{SpeechCore.RuntimeVersion}.nupkg", p.Url);
        }
    }

    [Fact]
    public void Only_the_win_x64_libraries_are_unpacked()
    {
        var rt = SpeechCore.RuntimePackages[0];
        var noavx = SpeechCore.RuntimePackages[1];
        Assert.Equal(Path.Combine("runtimes", "win-x64", "whisper.dll"), SpeechCore.RuntimeTarget(rt, "build/win-x64/whisper.dll"));
        Assert.Equal(Path.Combine("runtimes", "noavx", "win-x64", "ggml-cpu-whisper.dll"), SpeechCore.RuntimeTarget(noavx, "build/win-x64/ggml-cpu-whisper.dll"));
        Assert.Equal(Path.Combine("runtimes", "win-x64", "ggml-base-whisper.dll"), SpeechCore.RuntimeTarget(rt, "build\\win-x64\\ggml-base-whisper.dll"));
        Assert.Null(SpeechCore.RuntimeTarget(rt, "build/win-x86/whisper.dll"));
        Assert.Null(SpeechCore.RuntimeTarget(rt, "build/linux-x64/libwhisper.so"));
        Assert.Null(SpeechCore.RuntimeTarget(rt, "build/win-x64/other.dll"));
        Assert.Null(SpeechCore.RuntimeTarget(rt, "build/win-x64/../../evil.dll"));
        Assert.Null(SpeechCore.RuntimeTarget(rt, null));
        var vk = SpeechCore.RuntimePackages.Single(p => p.Gpu);
        Assert.Equal(Path.Combine("runtimes", "vulkan", "win-x64", "ggml-vulkan-whisper.dll"), SpeechCore.RuntimeTarget(vk, "build/win-x64/ggml-vulkan-whisper.dll"));
        Assert.Null(SpeechCore.RuntimeTarget(rt, "build/win-x64/ggml-vulkan-whisper.dll"));
        Assert.Equal(14, SpeechCore.WhisperThreads(28));
        Assert.Equal(2, SpeechCore.WhisperThreads(2));
        Assert.Equal(16, SpeechCore.WhisperThreads(64));
        // how long the model stays loaded (#616): the chat's setting and the request field agree
        Assert.Equal(10, new VoiceSettings().KeepLoadedMinutes);
        // the engines: whisper (default), api, windows (opt-in, #616); anything else is whisper
        Assert.True(VoiceSettings.From(new Dictionary<string, object> { ["engine"] = "Windows" }).UsesWindows);
        Assert.True(VoiceSettings.From(new VoiceSettings { Engine = "windows" }.ToJson()).UsesWindows);
        Assert.Equal("whisper", VoiceSettings.From(new Dictionary<string, object> { ["engine"] = "cloud" }).Engine);
        Assert.Equal(0, VoiceSettings.From(new VoiceSettings { KeepLoadedMinutes = 0 }.ToJson()).KeepLoadedMinutes);
        Assert.Equal(VoiceSettings.MaxKeepLoadedMinutes, VoiceSettings.From(new Dictionary<string, object> { ["keepLoadedMinutes"] = 9999 }).KeepLoadedMinutes);
        Assert.Equal(VoiceSettings.DefaultKeepLoadedMinutes, VoiceSettings.From(new Dictionary<string, object> { ["keepLoadedMinutes"] = -3 }).KeepLoadedMinutes);
        Assert.Equal(0, SpeechCore.KeepMinutes("0"));
        Assert.Equal(SpeechCore.MaxKeepMinutes, SpeechCore.KeepMinutes("100000"));
        Assert.Null(SpeechCore.KeepMinutes("x"));
        Assert.Null(SpeechCore.KeepMinutes(null));
        Assert.Equal(SpeechCore.MaxKeepMinutes, VoiceSettings.MaxKeepLoadedMinutes);
    }

    [Fact]
    public void Runtime_counts_as_installed_only_when_every_library_is_there()
    {
        var root = Path.Combine(Path.GetTempPath(), "tcagent-voice-" + Guid.NewGuid().ToString("N"));
        try
        {
            var folder = SpeechCore.RuntimeFolder(root);
            Assert.False(SpeechCore.RuntimeInstalled(folder));
            Assert.False(VoiceCore.RuntimeInstalled(root));
            foreach (var p in SpeechCore.RuntimePackages)
                foreach (var l in SpeechCore.RuntimeLibraries)
                {
                    Directory.CreateDirectory(p.Folder(folder));
                    File.WriteAllText(Path.Combine(p.Folder(folder), l), "x");
                }
            Assert.True(SpeechCore.RuntimeInstalled(folder));
            Assert.True(VoiceCore.RuntimeInstalled(root));
            // the graphics card (Vulkan) is optional: the CPU runtime counts without it
            Assert.False(SpeechCore.GpuInstalled(folder));
            var vk = SpeechCore.RuntimePackages.Single(p => p.Gpu);
            File.WriteAllText(Path.Combine(vk.Folder(folder), SpeechCore.VulkanLibrary), "x");
            Assert.True(SpeechCore.GpuInstalled(folder));
            File.Delete(Path.Combine(SpeechCore.RuntimePackages[1].Folder(folder), "ggml-whisper.dll"));
            Assert.False(SpeechCore.RuntimeInstalled(folder));
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }

    [Fact]
    public void Models_and_runtime_live_under_one_voice_folder()
    {
        Assert.Equal(SpeechCore.VoiceRoot, VoiceCore.VoiceRoot);
        Assert.Equal(SpeechCore.ModelFolder, VoiceCore.ModelFolder);
        Assert.StartsWith(SpeechCore.VoiceRoot, SpeechCore.ModelFolder);
        Assert.StartsWith(SpeechCore.VoiceRoot, SpeechCore.RuntimeFolder());
    }

    [Fact]
    public void Company_decides_before_team_and_a_broken_file_counts_as_not_there()
    {
        var none = SpeechCore.Policy(new (string, string)[0]);
        Assert.Null(none.Enabled); Assert.Null(none.Api); Assert.Null(none.Source);

        var p = SpeechCore.Policy(new[]
        {
            ("company", "{ \"api\": false }"),
            ("team", "{ \"enabled\": true, \"api\": true, \"source\": \"\\\\\\\\srv\\\\voice\" }"),
            ("team", "{ \"enabled\": false }"),
        });
        Assert.True(p.Enabled); Assert.Equal("team", p.EnabledBy);
        Assert.False(p.Api); Assert.Equal("company", p.ApiBy);
        Assert.Equal(@"\\srv\voice", p.Source); Assert.Equal("team", p.SourceBy);

        var broken = SpeechCore.Policy(new[] { ("company", "{ not json"), ("team", "{ \"enabled\": \"no\" }"), ("team", "[1]") });
        Assert.Null(broken.Enabled);
        Assert.Equal("company", SpeechCore.Policy(new[] { ("company", "{ \"enabled\": false }") }).EnabledBy);
    }

    [Fact]
    public void Runtime_install_merges_and_leaves_unchanged_libraries_alone()
    {
        var root = Path.Combine(Path.GetTempPath(), "tcagent-merge-" + Guid.NewGuid().ToString("N"));
        var from = Path.Combine(root, "new"); var target = Path.Combine(root, "rt");
        try
        {
            Directory.CreateDirectory(Path.Combine(from, "runtimes", "win-x64"));
            Directory.CreateDirectory(Path.Combine(from, "runtimes", "vulkan", "win-x64"));
            Directory.CreateDirectory(Path.Combine(target, "runtimes", "win-x64"));
            File.WriteAllText(Path.Combine(from, "runtimes", "win-x64", "whisper.dll"), "cpu");
            File.WriteAllText(Path.Combine(from, "runtimes", "vulkan", "win-x64", "whisper.dll"), "gpu");
            var loaded = Path.Combine(target, "runtimes", "win-x64", "whisper.dll");
            File.WriteAllText(loaded, "cpu");
            var stamp = new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            File.SetLastWriteTimeUtc(loaded, stamp);
            // the CPU library is open (as a running "stt serve" has it), the GPU part is new
            using (new FileStream(loaded, FileMode.Open, FileAccess.Read, FileShare.Read))
                SpeechCore.MergeRuntime(from, target);
            Assert.Equal(stamp, File.GetLastWriteTimeUtc(loaded));
            Assert.Equal("gpu", File.ReadAllText(Path.Combine(target, "runtimes", "vulkan", "win-x64", "whisper.dll")));
        }
        finally { try { Directory.Delete(root, true); } catch { } }
    }
}

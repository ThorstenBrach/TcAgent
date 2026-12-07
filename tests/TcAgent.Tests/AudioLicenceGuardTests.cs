// Tests for the release guard tools/check-audio-licences.ps1: shipped audio needs a documented licence. A release build
// (build-vsix.ps1 -Release) fails on a missing row or a fill-in placeholder, a development build only warns.
// The tests run the script on sound folders of their own - never on the shipped one.
//
// SPDX-License-Identifier: MIT
using System.Diagnostics;
using System.Runtime.CompilerServices;
using Xunit;

namespace TcAgent.Tests;

public sealed class AudioLicenceGuardTests : IDisposable
{
    static string Repo([CallerFilePath] string here = "") => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", ".."));
    static string Script => Path.Combine(Repo(), "tools", "check-audio-licences.ps1");
    static string PowerShell => Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");

    readonly string dir = Path.Combine(Path.GetTempPath(), "tcagent-audio-guard-" + Guid.NewGuid().ToString("N"));

    public AudioLicenceGuardTests()
    {
        Directory.CreateDirectory(Path.Combine(dir, "en"));
        Directory.CreateDirectory(Path.Combine(dir, "de"));
        File.WriteAllBytes(Path.Combine(dir, "chime.wav"), new byte[] { 1 });
        File.WriteAllBytes(Path.Combine(dir, "en", "done.wav"), new byte[] { 1 });
        File.WriteAllBytes(Path.Combine(dir, "de", "done.wav"), new byte[] { 1 });
    }

    public void Dispose() { try { Directory.Delete(dir, true); } catch (IOException) { } }

    void Licence(string deRow) => File.WriteAllText(Path.Combine(dir, "SOUNDS-LICENSE.md"),
        "# Sounds\n\n| Files | Source | Licence |\n|---|---|---|\n| `chime.wav` | own | MIT |\n| `en/*.wav` | model X | Apache-2.0 |\n" + deRow + "\n");

    (int Exit, string Output) Run(bool release, string folder = null)
    {
        var psi = new ProcessStartInfo(PowerShell)
        {
            RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true
        };
        foreach (var a in new[] { "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", Script, "-Folder", folder ?? dir }) psi.ArgumentList.Add(a);
        if (release) psi.ArgumentList.Add("-Release");
        using var p = Process.Start(psi)!;
        var stdout = p.StandardOutput.ReadToEndAsync();
        var stderr = p.StandardError.ReadToEndAsync();
        p.WaitForExit(60000);
        return (p.ExitCode, stdout.Result + stderr.Result);
    }

    static bool CanRun => OperatingSystem.IsWindows() && File.Exists(PowerShell);

    [Fact]
    public void A_placeholder_fails_the_release_and_names_the_file_and_ticket()
    {
        if (!CanRun) return;
        Licence("| `de/*.wav` | TTS service | service, voice and licence: TO FILL IN before release |");
        var (exit, output) = Run(release: true);
        Assert.NotEqual(0, exit);
        Assert.Contains("RELEASE BLOCKED", output);
        Assert.Contains("SOUNDS-LICENSE.md", output);
        Assert.Contains("#532", output);
        Assert.Contains("TO FILL IN", output);
    }

    [Fact]
    public void A_placeholder_only_warns_in_a_development_build()
    {
        if (!CanRun) return;
        Licence("| `de/*.wav` | TTS service | TO FILL IN |");
        var (exit, output) = Run(release: false);
        Assert.Equal(0, exit);
        Assert.Contains("WARNING", output);
        Assert.Contains("TO FILL IN", output);
    }

    [Fact]
    public void An_audio_file_without_a_row_fails_the_release()
    {
        if (!CanRun) return;
        Licence("");
        var (exit, output) = Run(release: true);
        Assert.NotEqual(0, exit);
        Assert.Contains("de/done.wav has no row", output);
    }

    [Fact]
    public void Documented_audio_passes_the_release()
    {
        if (!CanRun) return;
        Licence("| `de/*.wav` | TTS service, voice Y, paid plan, 2026-12-06 | commercial use allowed |");
        var (exit, output) = Run(release: true);
        Assert.Equal(0, exit);
        Assert.Contains("Audio licences: OK (3 file(s)", output);
    }

    // voice characters live in sub-folders (sounds/<lang>/<character>/) and may come from another source: a top-level row
    // such as `en/*.wav` must not cover them
    [Fact]
    public void Character_files_in_sub_folders_need_their_own_row()
    {
        if (!CanRun) return;
        Directory.CreateDirectory(Path.Combine(dir, "en", "funny"));
        File.WriteAllBytes(Path.Combine(dir, "en", "funny", "question.wav"), new byte[] { 1 });
        Licence("| `de/*.wav` | TTS service, paid plan | commercial use allowed |");
        var (exit, output) = Run(release: true);
        Assert.NotEqual(0, exit);
        Assert.Contains("en/funny/question.wav has no row", output);
    }

    [Theory]
    [InlineData("`en/*/*.wav`")]
    [InlineData("`en/funny/*.wav`")]
    [InlineData("`**/funny/*.wav`")]
    [InlineData("`EN/Funny/Question.wav`")]
    public void Character_files_pass_with_a_sub_folder_pattern(string pattern)
    {
        if (!CanRun) return;
        Directory.CreateDirectory(Path.Combine(dir, "en", "funny"));
        File.WriteAllBytes(Path.Combine(dir, "en", "funny", "question.wav"), new byte[] { 1 });
        Licence("| `de/*.wav` | TTS service, paid plan | commercial use allowed |\n| " + pattern + " | TTS service, voice Z | commercial use allowed |");
        var (exit, output) = Run(release: true);
        Assert.True(exit == 0, output);
        Assert.Contains("Audio licences: OK (4 file(s)", output);
    }

    // the shipped sound pack: every audio file has its row; only the open fill-in (model of "normal", #532) may be left
    [Fact]
    public void Every_shipped_audio_file_has_a_licence_row()
    {
        if (!CanRun) return;
        var (exit, output) = Run(release: false, folder: Path.Combine(Repo(), "vsbridge", "sounds"));
        Assert.Equal(0, exit);
        Assert.DoesNotContain("has no row", output);
        Assert.DoesNotContain("is missing", output);
    }
}

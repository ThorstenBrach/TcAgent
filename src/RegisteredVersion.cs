// The TcAgent version the AI clients are registered to (settings.json "server.version", written by setup-clients.ps1) compared
// with the version of a Visual Studio / XAE Shell extension.
//
// A build from the source folder (bin\publish\TcAgent.exe) records the ProductVersion of the file. Up to 0.57.0 TcAgent.csproj
// set no <Version>, so that was the SDK default "1.0.0+<commit>" - and every extension saw it as newer than itself and warned
// "newer than this extension". Such a registration is a build from the source folder, never a newer release.
//
// Shared by the extension (vsbridge links this file, .NET Framework) and the unit tests; setup-clients.ps1 applies the same
// rule. No dependencies besides the base library.

using System;
using System.Text.RegularExpressions;

static class RegisteredVersion
{
    /// <summary>"0.57.0" or "0.57.0+abc" -> 0.57.0 (a suffix such as "+abc" or "-dev" is ignored); null if it is not a version.</summary>
    public static Version Parse(string v)
    {
        var m = Regex.Match(v ?? "", @"^\d+(\.\d+){1,3}");
        return m.Success && Version.TryParse(m.Value, out var r) ? r : null;
    }

    /// <summary>"1.0.0+&lt;commit&gt;": a source build from before TcAgent.csproj took its version from Program.cs.</summary>
    public static bool IsLegacySourceBuild(string v) =>
        Regex.IsMatch(v ?? "", @"^1\.0\.0(\.0)?\+[0-9a-fA-F]{7,40}$");

    /// <summary>True when the registered version is a newer release than <paramref name="own"/>; a legacy source build
    /// ("1.0.0+&lt;commit&gt;") or a text that is no version never is.</summary>
    public static bool IsNewer(string registered, string own)
    {
        if (IsLegacySourceBuild(registered)) return false;
        var reg = Parse(registered);
        var mine = Parse(own);
        return reg != null && mine != null && reg > mine;
    }

    /// <summary>The registered TcAgent is a build from the source folder of the same release as <paramref name="own"/>
    /// ("0.57.0+&lt;commit&gt;" next to the extension 0.57.0) or a legacy "1.0.0+&lt;commit&gt;" one - not a version mismatch.</summary>
    public static bool IsSourceBuildOf(string registered, string own)
    {
        if (IsLegacySourceBuild(registered)) return true;
        if (registered == null || registered.IndexOf('+') < 0) return false;
        var reg = Parse(registered);
        var mine = Parse(own);
        return reg != null && mine != null && reg == mine;
    }
}

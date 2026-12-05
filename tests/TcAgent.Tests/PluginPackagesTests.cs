// Tests for plugin packages (PluginPackages.cs, ADR 0021): pack, refused paths, install into the user and project level,
// update only to a higher version, company rules, uninstall to removed\plugins (also while the plugin still runs).
//
// SPDX-License-Identifier: MIT
using System.IO.Compression;
using Xunit;

namespace TcAgent.Tests;

[Collection("knowledge-layers")]
public sealed class PluginPackagesTests : IDisposable
{
    readonly string dir = Path.Combine(Path.GetTempPath(), "tcagent-pkg-" + Guid.NewGuid().ToString("N"));
    readonly string oldCompany = Environment.GetEnvironmentVariable("TCAGENT_COMPANY");
    readonly string oldTeam = Environment.GetEnvironmentVariable("TCAGENT_TEAM");
    readonly int[] defaultDelays = PluginPackages.RetryDelaysMs;
    string Sln => Path.Combine(dir, "MachineX");
    string User => Path.Combine(dir, "user");

    public PluginPackagesTests()
    {
        Directory.CreateDirectory(Sln);
        Environment.SetEnvironmentVariable("TCAGENT_COMPANY", Path.Combine(dir, "company"));
        Environment.SetEnvironmentVariable("TCAGENT_TEAM", null);
        KnowledgeLayers.UserRootOverride = User;
        KnowledgeLayers.BuiltInRootOverride = Path.Combine(dir, "builtin");
    }

    public void Dispose()
    {
        Environment.SetEnvironmentVariable("TCAGENT_COMPANY", oldCompany);
        Environment.SetEnvironmentVariable("TCAGENT_TEAM", oldTeam);
        KnowledgeLayers.UserRootOverride = KnowledgeLayers.BuiltInRootOverride = null;
        PluginPackages.RetryDelaysMs = defaultDelays;
        try { Directory.Delete(dir, true); } catch { }
    }

    string Source(string id, string version, string extra = "")
    {
        var d = Path.Combine(dir, "src-" + id + "-" + version);
        Directory.CreateDirectory(Path.Combine(d, ".git"));
        File.WriteAllText(Path.Combine(d, ".git", "HEAD"), "ref");
        File.WriteAllText(Path.Combine(d, "plugin.json"),
            $"{{\"id\":\"{id}\",\"name\":\"Line check\",\"version\":\"{version}\",\"command\":\"python\",\"args\":[\"server.py\"],\"tools\":{{\"count_lines\":\"read\"}}}}");
        File.WriteAllText(Path.Combine(d, "server.py"), "print('hi')" + extra);
        return d;
    }

    string Pack(string id, string version, string extra = "") => PluginPackages.Pack(Source(id, version, extra), Path.Combine(dir, $"{id}-{version}.tcap"));

    [Fact]
    public void Pack_puts_plugin_json_at_the_root_without_git()
    {
        var f = Pack("line-check", "1.0.0");
        Assert.EndsWith(".tcap", f);
        using var z = ZipFile.OpenRead(f);
        var names = z.Entries.Select(e => e.FullName).OrderBy(x => x).ToList();
        Assert.Equal(new[] { "plugin.json", "server.py" }, names);
    }

    [Fact]
    public void Open_reads_the_manifest_and_the_hash_of_the_content()
    {
        var f = Pack("line-check", "1.0.0");
        using var p = PluginPackages.Open(f, null);
        Assert.Equal("line-check", p.Plugin.Id);
        Assert.Equal("1.0.0", p.Plugin.Version);
        Assert.Equal(Plugins.HashOf(p.Folder), p.Plugin.Hash);
        Assert.Null(p.Installed);
    }

    [Theory]
    [InlineData("../evil.txt")]
    [InlineData(".git/config")]
    [InlineData("sub/../../evil.txt")]
    public void Open_refuses_paths_outside_and_git(string entry)
    {
        var f = Path.Combine(dir, "bad.tcap");
        Directory.CreateDirectory(dir);
        using (var z = ZipFile.Open(f, ZipArchiveMode.Create))
        {
            using (var w = new StreamWriter(z.CreateEntry("plugin.json").Open())) w.Write("{\"id\":\"bad-one\",\"command\":\"x.exe\"}");
            using (var w = new StreamWriter(z.CreateEntry(entry).Open())) w.Write("x");
        }
        var ex = Assert.Throws<Exception>(() => PluginPackages.Open(f, null));
        Assert.Contains("refused", ex.Message);
        Assert.False(File.Exists(Path.Combine(Path.GetTempPath(), "evil.txt")));
    }

    [Fact]
    public void Open_refuses_a_package_without_plugin_json_at_the_root()
    {
        var f = Path.Combine(dir, "nested.tcap");
        Directory.CreateDirectory(dir);
        using (var z = ZipFile.Open(f, ZipArchiveMode.Create))
        using (var w = new StreamWriter(z.CreateEntry("line-check/plugin.json").Open())) w.Write("{\"id\":\"line-check\",\"command\":\"x.exe\"}");
        var ex = Assert.Throws<Exception>(() => PluginPackages.Open(f, null));
        Assert.Contains("not at the root", ex.Message);
    }

    [Fact]
    public void Install_user_level_then_only_a_higher_version_replaces_it()
    {
        var r = PluginPackages.Install(Pack("line-check", "1.0.0"), "user", null, false);
        Assert.Equal(Path.Combine(User, "plugins", "line-check"), r.Folder);
        Assert.False(r.Approved);                                      // the user level needs no approval
        Assert.Equal("ready", Plugins.Found(null).Single().Status);

        var same = Assert.Throws<Exception>(() => PluginPackages.Install(Pack("line-check", "1.0.0", "#2"), "user", null, false));
        Assert.Contains("Only a higher version", same.Message);

        var up = PluginPackages.Install(Pack("line-check", "1.1.0"), "user", null, false);
        Assert.Equal("1.0.0", up.Replaced);
        Assert.True(Directory.Exists(up.Backup));
        Assert.StartsWith(Path.Combine(User, "removed", "plugins"), up.Backup);
        Assert.Equal("1.1.0", Plugins.Found(null).Single().Version);

        var down = PluginPackages.Install(Pack("line-check", "0.9.0"), "user", null, true);       // --force
        Assert.Equal("0.9.0", Plugins.Found(null).Single().Version);
    }

    [Fact]
    public void Install_project_level_approves_exactly_this_content()
    {
        var r = PluginPackages.Install(Pack("line-check", "1.0.0"), "project", Sln, false);
        Assert.True(r.Approved);
        Assert.Equal(Path.Combine(Sln, ".tcagent", "plugins", "line-check"), r.Folder);
        Assert.Equal("ready", Plugins.Found(Sln).Single().Status);
        File.AppendAllText(Path.Combine(r.Folder, "server.py"), "#changed");
        Assert.Equal("needs approval", Plugins.Found(Sln).Single().Status);
    }

    [Fact]
    public void Install_follows_the_company_rules()
    {
        Directory.CreateDirectory(Path.Combine(dir, "company"));
        File.WriteAllText(Path.Combine(dir, "company", "modules.json"), "{\"plugins\":\"none\"}");
        var ex = Assert.Throws<Exception>(() => PluginPackages.Install(Pack("line-check", "1.0.0"), "user", null, false));
        Assert.Contains("allows no plugins", ex.Message);
        Assert.False(Directory.Exists(Path.Combine(User, "plugins", "line-check")));
    }

    [Fact]
    public void A_company_plugin_of_the_same_id_wins_and_cannot_be_uninstalled()
    {
        var c = Path.Combine(dir, "company", "plugins", "line-check");
        Directory.CreateDirectory(c);
        File.WriteAllText(Path.Combine(c, "plugin.json"), "{\"id\":\"line-check\",\"version\":\"1.0.0\",\"command\":\"x.exe\"}");
        var ex = Assert.Throws<Exception>(() => PluginPackages.Install(Pack("line-check", "2.0.0"), "user", null, false));
        Assert.Contains("company level already has", ex.Message);
        var un = Assert.Throws<Exception>(() => PluginPackages.Uninstall("line-check", null, null));
        Assert.Contains("only be switched off", un.Message);
    }

    [Fact]
    public void Uninstall_moves_the_folder_to_removed_plugins()
    {
        PluginPackages.Install(Pack("line-check", "1.0.0"), "user", null, false);
        var (p, to, pending) = PluginPackages.Uninstall("line-check", null, null);
        Assert.Equal("line-check", p.Id);
        Assert.False(pending);
        Assert.False(Directory.Exists(Path.Combine(User, "plugins", "line-check")));
        Assert.True(File.Exists(Path.Combine(to, "plugin.json")));
        Assert.Empty(Plugins.Found(null));
        Assert.Contains(Storage.Contents("removed"), i => i.Path == to);
    }

    // a running plugin process keeps a file of its folder open: the folder cannot be moved until the servers stopped it
    static FileStream Hold(string file) => new(file, FileMode.Open, FileAccess.Read, FileShare.None);

    [Fact]
    public void Uninstall_waits_until_the_plugin_stopped()
    {
        var r = PluginPackages.Install(Pack("line-check", "1.0.0"), "user", null, false);
        PluginPackages.RetryDelaysMs = Enumerable.Repeat(100, 20).ToArray();
        var held = Hold(Path.Combine(r.Folder, "server.py"));
        var release = Task.Run(async () => { await Task.Delay(400); held.Dispose(); });
        var u = PluginPackages.Uninstall("line-check", null, null);
        release.Wait();
        Assert.False(u.Pending);
        Assert.False(Directory.Exists(r.Folder));
        Assert.True(File.Exists(Path.Combine(u.MovedTo, "plugin.json")));
        Assert.False(File.Exists(Path.Combine(u.MovedTo, PluginPackages.UninstallMarker)));
    }

    [Fact]
    public void Uninstall_of_a_folder_still_in_use_finishes_later()
    {
        var r = PluginPackages.Install(Pack("line-check", "1.0.0"), "user", null, false);
        PluginPackages.RetryDelaysMs = new[] { 10, 10 };
        using (Hold(Path.Combine(r.Folder, "server.py")))
        {
            var u = PluginPackages.Uninstall("line-check", null, null);
            Assert.True(u.Pending);
            Assert.Null(u.MovedTo);
            Assert.True(File.Exists(Path.Combine(r.Folder, PluginPackages.UninstallMarker)));
            Assert.Empty(Plugins.Found(null));                       // no server starts it again
            Assert.True(Directory.Exists(r.Folder));                 // still in use: stays
        }
        Assert.Empty(Plugins.Found(null));                           // the next look moves it
        Assert.False(Directory.Exists(r.Folder));
        var moved = Directory.GetDirectories(Path.Combine(User, "removed", "plugins")).Single();
        Assert.StartsWith("line-check-1.0.0-", Path.GetFileName(moved));
        Assert.False(File.Exists(Path.Combine(moved, PluginPackages.UninstallMarker)));
    }

    [Fact]
    public void An_update_over_a_folder_in_use_keeps_the_old_version()
    {
        var r = PluginPackages.Install(Pack("line-check", "1.0.0"), "user", null, false);
        PluginPackages.RetryDelaysMs = new[] { 10, 10 };
        using (Hold(Path.Combine(r.Folder, "server.py")))
        {
            var ex = Assert.Throws<Exception>(() => PluginPackages.Install(Pack("line-check", "1.1.0"), "user", null, false));
            Assert.Contains("still in use", ex.Message);
        }
        Assert.False(File.Exists(Path.Combine(r.Folder, PluginPackages.UninstallMarker)));
        var p = Plugins.Found(null).Single();
        Assert.Equal("1.0.0", p.Version);
        Assert.Equal("ready", p.Status);
    }
}

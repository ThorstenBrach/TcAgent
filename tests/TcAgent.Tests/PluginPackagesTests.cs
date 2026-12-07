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
    readonly string oldPlatforms = Environment.GetEnvironmentVariable("TCAGENT_PLATFORMS");
    readonly int[] defaultDelays = PluginPackages.RetryDelaysMs;
    string Sln => Path.Combine(dir, "MachineX");
    string User => Path.Combine(dir, "user");

    public PluginPackagesTests()
    {
        Directory.CreateDirectory(Sln);
        Environment.SetEnvironmentVariable("TCAGENT_COMPANY", Path.Combine(dir, "company"));
        Environment.SetEnvironmentVariable("TCAGENT_TEAM", null);
        Environment.SetEnvironmentVariable("TCAGENT_PLATFORMS", null);
        KnowledgeLayers.UserRootOverride = User;
        KnowledgeLayers.BuiltInRootOverride = Path.Combine(dir, "builtin");
    }

    [Fact]
    public void ItemsOf_lists_skills_by_folder_and_other_kinds_by_file()
    {
        var pl = Path.Combine(dir, "pl");
        void Write(string rel) { var f = Path.Combine(pl, rel); Directory.CreateDirectory(Path.GetDirectoryName(f)!); File.WriteAllText(f, "x"); }
        Write("skills/b-skill/SKILL.md"); Write("skills/a-skill/SKILL.md"); Directory.CreateDirectory(Path.Combine(pl, "skills", "no-skill"));
        Write("coding-rules/naming.md"); Write("risk-rules/outputs.md"); Write("knowledge/api/chains.md"); Write("lessons/one.md");
        var items = PluginPackages.ItemsOf(pl);
        Assert.Equal(new[] { "a-skill", "b-skill" }, items["skills"]!.AsArray().Select(x => x!.ToString()));
        Assert.Equal(new[] { "naming", "outputs" }, items["rules"]!.AsArray().Select(x => x!.ToString()));
        Assert.Equal(new[] { "api/chains" }, items["knowledge"]!.AsArray().Select(x => x!.ToString()));
        Assert.Equal(new[] { "one" }, items["lessons"]!.AsArray().Select(x => x!.ToString()));
        Assert.Empty(items["workflows"]!.AsArray());
        Assert.Empty(PluginPackages.ItemsOf(Path.Combine(dir, "missing")));
    }

    [Fact]
    public void ItemsOf_gives_the_description_from_front_matter_title_or_heading()
    {
        var pl = Path.Combine(dir, "pl2");
        void Write(string rel, string text) { var f = Path.Combine(pl, rel); Directory.CreateDirectory(Path.GetDirectoryName(f)!); File.WriteAllText(f, text); }
        Write("skills/s/SKILL.md", "---\nname: s\ndescription: Does the\n  first thing\n---\n# Skill\n");
        Write("lessons/l.md", "---\ntitle: A lesson\n---\ntext\n");
        Write("knowledge/api/k.md", "Intro\n## The API\n");
        Write("prompts/p.md", "no heading at all");
        var d = PluginPackages.ItemsOf(pl)["descriptions"]!;
        Assert.Equal("Does the first thing", d["skills"]!["s"]!.ToString());
        Assert.Equal("A lesson", d["lessons"]!["l"]!.ToString());
        Assert.Equal("The API", d["knowledge"]!["api/k"]!.ToString());
        Assert.Null(d["prompts"]!["p"]);
    }

    public void Dispose()
    {
        Environment.SetEnvironmentVariable("TCAGENT_COMPANY", oldCompany);
        Environment.SetEnvironmentVariable("TCAGENT_TEAM", oldTeam);
        Environment.SetEnvironmentVariable("TCAGENT_PLATFORMS", oldPlatforms);
        KnowledgeLayers.UserRootOverride = KnowledgeLayers.BuiltInRootOverride = null;
        PluginPackages.RetryDelaysMs = defaultDelays;
        PluginPackages.BeforeCopyForTests = null;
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

    [Fact]
    public void A_tool_may_be_an_object_with_class_and_description()
    {
        var d = Path.Combine(dir, "src-desc");
        Directory.CreateDirectory(d);
        File.WriteAllText(Path.Combine(d, "plugin.json"),
            "{\"id\":\"line-check\",\"version\":\"1.0.0\",\"command\":\"python\",\"tools\":{\"count_lines\":{\"class\":\"read\",\"description\":\"Counts  the\\nlines\"},\"fix\":\"write\"}}");
        using var p = PluginPackages.Open(PluginPackages.Pack(d, Path.Combine(dir, "desc.tcap")), null);
        Assert.Equal(ToolClass.Read, p.Plugin.Tools["count_lines"]);
        Assert.Equal("Counts the lines", p.Plugin.ToolDescriptions["count_lines"]);
        Assert.False(p.Plugin.ToolDescriptions.ContainsKey("fix"));
        var json = PluginPackages.Describe(p);
        Assert.Equal("read", json["tools"]!["x_line_check_count_lines"]!.ToString());
        Assert.Equal("Counts the lines", json["toolDescriptions"]!["x_line_check_count_lines"]!.ToString());
    }

    [Fact]
    public void A_tool_object_without_a_valid_class_is_refused()
    {
        var d = Path.Combine(dir, "src-bad");
        Directory.CreateDirectory(d);
        File.WriteAllText(Path.Combine(d, "plugin.json"), "{\"id\":\"line-check\",\"command\":\"python\",\"tools\":{\"count_lines\":{\"description\":\"x\"}}}");
        Assert.ThrowsAny<Exception>(() => PluginPackages.Open(PluginPackages.Pack(d, Path.Combine(dir, "bad.tcap")), null));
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
        var (p, to, pending, _) = PluginPackages.Uninstall("line-check", null, null);
        Assert.Equal("line-check", p.Id);
        Assert.False(pending);
        Assert.False(Directory.Exists(Path.Combine(User, "plugins", "line-check")));
        Assert.True(File.Exists(Path.Combine(to, "plugin.json")));
        Assert.Empty(Plugins.Found(null));
        Assert.Contains(Storage.Contents("removed"), i => i.Path == to);
    }

    // ------------------------------------------------------------------ platform knowledge (platforms/<id>/)
    /// <summary>A plugin source with the platform fw-a (platform.md, a coding rule, a skill, a knowledge file).</summary>
    string SourceWithPlatform(string id, string version, string platformText = "", string platform = "fw-a")
    {
        var d = Source(id, version);
        var p = Path.Combine(d, "platforms", platform);
        Directory.CreateDirectory(Path.Combine(p, "coding-rules"));
        Directory.CreateDirectory(Path.Combine(p, "skills", "fw-step"));
        Directory.CreateDirectory(Path.Combine(p, "knowledge"));
        File.WriteAllText(Path.Combine(p, "platform.md"), $"---\nname: {platform}\ndescription: Framework A\ndetect-libraries: [FwA_*]\n---\n# Framework A\n{platformText}");
        File.WriteAllText(Path.Combine(p, "coding-rules", "fw-naming.md"), "# Naming\nfw rule " + version);
        File.WriteAllText(Path.Combine(p, "skills", "fw-step", "SKILL.md"), "---\nname: fw-step\ndescription: a step\n---\nbody");
        File.WriteAllText(Path.Combine(p, "knowledge", "api.md"), "# API");
        return d;
    }

    string PackWithPlatform(string id, string version, string platformText = "", string platform = "fw-a") =>
        PluginPackages.Pack(SourceWithPlatform(id, version, platformText, platform), Path.Combine(dir, $"{id}-{version}-{platform}.tcap"));

    string UserPlatform => Path.Combine(User, "platforms", "fw-a");

    [Fact]
    public void Pack_and_inspect_list_the_platforms_of_the_package()
    {
        var f = PackWithPlatform("line-check", "1.0.0");
        using (var z = ZipFile.OpenRead(f))
            Assert.Contains(z.Entries, e => e.FullName == "platforms/fw-a/platform.md");
        using var p = PluginPackages.Open(f, Sln);
        var pl = Assert.Single(p.Platforms);
        Assert.Equal("fw-a", pl.Id);
        Assert.Equal((1, 1, 1, 0, 0), (pl.Skills, pl.Rules, pl.Knowledge, pl.Workflows, pl.Prompts));
        var d = PluginPackages.Describe(p);
        var j = d["platforms"]![0]!;
        Assert.Equal("fw-a", (string)j["id"]!);
        Assert.Equal("new", (string)j["targets"]!["user"]!["state"]!);
        Assert.Equal(UserPlatform, (string)j["targets"]!["user"]!["folder"]!);
        Assert.Equal(Path.Combine(Sln, ".tcagent", "platforms", "fw-a"), (string)j["targets"]!["project"]!["folder"]!);
    }

    [Fact]
    public void Install_puts_the_platform_into_the_platform_folder_of_the_level_with_a_marker()
    {
        var r = PluginPackages.Install(PackWithPlatform("line-check", "1.0.0"), "user", null, false);
        var pr = Assert.Single(r.Platforms);
        Assert.Equal(("fw-a", "installed"), (pr.Id, pr.Action));
        Assert.True(File.Exists(Path.Combine(UserPlatform, "platform.md")));
        Assert.True(File.Exists(Path.Combine(UserPlatform, "coding-rules", "fw-naming.md")));
        var m = PluginPackages.ReadMarker(UserPlatform);
        Assert.Equal(("line-check", "1.0.0", r.Plugin.Hash), (m!.Plugin, m.Version, m.Hash));
        Assert.Contains("skills/fw-step/SKILL.md", m.Files);
        // the standard mechanism knows it, and the plugin folder keeps its copy: its hash is still the package hash
        Assert.Contains(KnowledgeLayers.KnownPlatforms(), x => x.Name == "fw-a" && x.Libraries.Contains("FwA_*"));
        var installed = Plugins.Found(null).Single();
        Assert.Equal(r.Plugin.Hash, installed.Hash);
        Assert.True(Directory.Exists(Path.Combine(r.Folder, "platforms", "fw-a")));
    }

    [Fact]
    public void Install_project_level_platform_is_a_layer_of_the_project_and_the_approval_holds()
    {
        var r = PluginPackages.Install(PackWithPlatform("line-check", "1.0.0"), "project", Sln, false);
        var target = Path.Combine(Sln, ".tcagent", "platforms", "fw-a");
        Assert.Equal(target, r.Platforms.Single().Folder);
        Assert.Equal("ready", Plugins.Found(Sln).Single().Status);           // approved for exactly the package content
        Assert.Contains(KnowledgeLayers.KnownPlatforms(Sln), x => x.Name == "fw-a");
        Assert.DoesNotContain(KnowledgeLayers.KnownPlatforms(null), x => x.Name == "fw-a");
        var layer = Assert.Single(KnowledgeLayers.Layers(Sln, new[] { "fw-a" }), l => l.Root == target);
        Assert.Equal(("project", "fw-a"), (layer.Level, layer.Platform));
        Assert.Equal("project-platform:fw-a", KnowledgeLayers.LevelName(layer));
        var rules = KnowledgeLayers.Resolve("coding-rules", Sln, new[] { "fw-a" }, true);
        Assert.Contains(rules, e => e.Name == "fw-naming" && e.Active && e.Layer.Root == target);
    }

    [Fact]
    public void A_platform_folder_not_of_this_plugin_is_kept_unless_replace_knowledge()
    {
        Directory.CreateDirectory(UserPlatform);
        File.WriteAllText(Path.Combine(UserPlatform, "platform.md"), "# mine");
        using (var p = PluginPackages.Open(PackWithPlatform("line-check", "1.0.0"), null))
            Assert.Equal("conflict", PluginPackages.Plan(p, "user").Single().State);

        var r = PluginPackages.Install(PackWithPlatform("line-check", "1.0.0"), "user", null, false);
        Assert.Equal("kept", r.Platforms.Single().Action);
        Assert.Contains("not from a plugin", r.Platforms.Single().Reason);
        Assert.Equal("# mine", File.ReadAllText(Path.Combine(UserPlatform, "platform.md")));
        Assert.Null(PluginPackages.ReadMarker(UserPlatform));

        var r2 = PluginPackages.Install(PackWithPlatform("line-check", "1.0.0"), "user", null, true, replaceKnowledge: true);
        var pr = r2.Platforms.Single();
        Assert.Equal("replaced", pr.Action);
        Assert.StartsWith(Path.Combine(User, "removed", "platforms"), pr.Backup);
        Assert.Equal("# mine", File.ReadAllText(Path.Combine(pr.Backup, "platform.md")));
        Assert.Equal("line-check", PluginPackages.ReadMarker(UserPlatform)!.Plugin);
        Assert.Contains(Storage.Contents("removed"), i => i.Path == pr.Backup);
    }

    [Fact]
    public void A_platform_of_the_same_name_from_TCAGENT_PLATFORMS_is_kept_by_default()
    {
        var ext = Path.Combine(dir, "ext-platforms", "fw-a");
        Directory.CreateDirectory(ext);
        File.WriteAllText(Path.Combine(ext, "platform.md"), "---\nname: fw-a\n---\n# from the repository");
        Environment.SetEnvironmentVariable("TCAGENT_PLATFORMS", ext);
        var r = PluginPackages.Install(PackWithPlatform("line-check", "1.0.0"), "user", null, false);
        Assert.Equal("kept", r.Platforms.Single().Action);
        Assert.Contains("TCAGENT_PLATFORMS", r.Platforms.Single().Reason);
        Assert.False(Directory.Exists(UserPlatform));

        var r2 = PluginPackages.Install(PackWithPlatform("line-check", "1.0.0"), "user", null, true, replaceKnowledge: true);
        Assert.Equal("installed", r2.Platforms.Single().Action);
        Assert.True(File.Exists(Path.Combine(UserPlatform, PluginPackages.MarkerFile)));
    }

    [Fact]
    public void No_knowledge_installs_the_plugin_only()
    {
        var r = PluginPackages.Install(PackWithPlatform("line-check", "1.0.0"), "user", null, false, knowledge: false);
        Assert.Equal("skipped", r.Platforms.Single().Action);
        Assert.False(Directory.Exists(UserPlatform));
        Assert.Equal("ready", Plugins.Found(null).Single().Status);
    }

    [Fact]
    public void An_update_replaces_its_own_platform_keeps_added_files_and_drops_platforms_it_no_longer_brings()
    {
        PluginPackages.Install(PackWithPlatform("line-check", "1.0.0"), "user", null, false);
        var lesson = Path.Combine(UserPlatform, "lessons", "my-lesson.md");
        Directory.CreateDirectory(Path.GetDirectoryName(lesson)!);
        File.WriteAllText(lesson, "# learned");
        // 1.1.0 brings fw-a again (changed) and fw-b
        var src = SourceWithPlatform("line-check", "1.1.0");
        var b = Path.Combine(src, "platforms", "fw-b");
        Directory.CreateDirectory(b);
        File.WriteAllText(Path.Combine(b, "platform.md"), "# B");
        var up = PluginPackages.Install(PluginPackages.Pack(src, Path.Combine(dir, "up.tcap")), "user", null, false);
        Assert.Equal("updated", up.Platforms.Single(x => x.Id == "fw-a").Action);
        Assert.Equal("installed", up.Platforms.Single(x => x.Id == "fw-b").Action);
        Assert.Contains("fw rule 1.1.0", File.ReadAllText(Path.Combine(UserPlatform, "coding-rules", "fw-naming.md")));
        Assert.True(File.Exists(lesson));                                        // what the user added stays
        Assert.Equal("1.1.0", PluginPackages.ReadMarker(UserPlatform)!.Version);
        // 1.2.0 without fw-b: it goes to removed\platforms
        var down = PluginPackages.Install(PackWithPlatform("line-check", "1.2.0"), "user", null, false);
        Assert.Equal("removed", down.Platforms.Single(x => x.Id == "fw-b").Action);
        Assert.False(Directory.Exists(Path.Combine(User, "platforms", "fw-b")));
    }

    [Fact]
    public void Uninstall_of_a_running_plugin_still_moves_its_platforms()
    {
        var r = PluginPackages.Install(PackWithPlatform("line-check", "1.0.0"), "user", null, false);
        PluginPackages.RetryDelaysMs = new[] { 10, 10 };
        using (Hold(Path.Combine(r.Folder, "server.py")))
        {
            var u = PluginPackages.Uninstall("line-check", null, null);
            Assert.True(u.Pending);                                            // the plugin folder moves later
            var pr = Assert.Single(u.Platforms);
            Assert.Equal("removed", pr.Action);
            Assert.False(Directory.Exists(UserPlatform));                     // its knowledge is gone right away
        }
        Assert.Empty(Plugins.Found(null));
        Assert.False(Directory.Exists(r.Folder));
    }

    [Fact]
    public void Uninstall_moves_the_platforms_of_the_plugin_to_removed_platforms()
    {
        PluginPackages.Install(PackWithPlatform("line-check", "1.0.0"), "user", null, false);
        var other = Path.Combine(User, "platforms", "own-one");
        Directory.CreateDirectory(other);
        File.WriteAllText(Path.Combine(other, "platform.md"), "# not from a plugin");
        File.WriteAllText(Path.Combine(UserPlatform, "knowledge", "added.md"), "x");
        var u = PluginPackages.Uninstall("line-check", null, null);
        var pr = Assert.Single(u.Platforms);
        Assert.Equal("fw-a", pr.Id);
        Assert.False(Directory.Exists(UserPlatform));
        Assert.True(File.Exists(Path.Combine(pr.Backup, "platform.md")));
        Assert.StartsWith(Path.Combine(User, "removed", "platforms"), pr.Backup);
        Assert.Contains("1 file(s) you added", pr.Reason);
        Assert.True(Directory.Exists(other));                                    // not this plugin's: stays
    }

    [Theory]
    [InlineData("platforms/../../evil.txt", "refused")]
    [InlineData("platforms/fw-a/../../../evil.txt", "refused")]
    [InlineData("platforms/Fw_A/platform.md", "platform id")]
    [InlineData("platforms/fw-a/knowledge/api.md", "no platform.md")]
    [InlineData("platforms/readme.md", "only contain platform folders")]
    [InlineData("platforms/fw-a/.tcagent-plugin.json", "the install writes it")]
    public void Open_refuses_bad_platforms(string entry, string why)
    {
        var f = Path.Combine(dir, "badplatform.tcap");
        Directory.CreateDirectory(dir);
        using (var z = ZipFile.Open(f, ZipArchiveMode.Create))
        {
            using (var w = new StreamWriter(z.CreateEntry("plugin.json").Open())) w.Write("{\"id\":\"bad-one\",\"command\":\"x.exe\"}");
            if (entry.EndsWith(".tcagent-plugin.json"))
                using (var w = new StreamWriter(z.CreateEntry("platforms/fw-a/platform.md").Open())) w.Write("# A");
            using (var w = new StreamWriter(z.CreateEntry(entry).Open())) w.Write("x");
        }
        var ex = Assert.Throws<Exception>(() => PluginPackages.Open(f, null));
        Assert.Contains(why, ex.Message);
        Assert.False(File.Exists(Path.Combine(Path.GetTempPath(), "evil.txt")));
        Assert.False(Directory.Exists(UserPlatform));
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

    // internal#525: a forced install that fails after the old version went to removed\plugins puts it back
    [Fact]
    public void A_failed_forced_install_restores_the_previous_version()
    {
        var r = PluginPackages.Install(Pack("line-check", "1.0.0"), "user", null, false);
        PluginPackages.BeforeCopyForTests = _ => throw new IOException("disk full");
        var ex = Assert.Throws<Exception>(() => PluginPackages.Install(Pack("line-check", "1.0.0", "x"), "user", null, true));
        Assert.Contains("disk full", ex.Message);
        Assert.Contains("previous version 1.0.0 was restored to " + r.Folder, ex.Message);
        Assert.DoesNotContain("still in use", ex.Message);
        var p = Plugins.Found(null).Single();
        Assert.Equal("1.0.0", p.Version);
        Assert.Equal("ready", p.Status);
        Assert.Equal(r.Plugin.Hash, p.Hash);                                   // the old content, not a part of the new one
        Assert.Empty(Directory.GetDirectories(Path.Combine(User, "removed", "plugins")));
    }

    [Fact]
    public void A_failed_install_whose_restore_fails_says_where_the_backup_is()
    {
        var r = PluginPackages.Install(Pack("line-check", "1.0.0"), "user", null, false);
        FileStream held = null;
        PluginPackages.BeforeCopyForTests = t =>
        {
            Directory.CreateDirectory(t);
            held = new FileStream(Path.Combine(t, "partial.txt"), FileMode.Create, FileAccess.Write, FileShare.None);   // blocks the clean-up
            throw new IOException("copy broke");
        };
        Exception ex;
        try { ex = Assert.Throws<Exception>(() => PluginPackages.Install(Pack("line-check", "1.1.0"), "user", null, false)); }
        finally { held?.Dispose(); }
        var backup = Directory.GetDirectories(Path.Combine(User, "removed", "plugins")).Single();
        Assert.Contains("copy broke", ex.Message);
        Assert.Contains("restoring the previous version 1.0.0 failed too", ex.Message);
        Assert.Contains("Its backup is " + backup, ex.Message);
        Assert.Contains("move the backup folder back to " + r.Folder, ex.Message);
        Assert.True(File.Exists(Path.Combine(backup, "plugin.json")));
    }

    [Fact]
    public async Task An_update_finds_the_old_version_a_running_server_moved_away()
    {
        // a server of an older TcAgent finishes the marked folder itself (FinishPending) while the install waits for it
        var r = PluginPackages.Install(Pack("line-check", "1.0.0"), "user", null, false);
        PluginPackages.RetryDelaysMs = Enumerable.Repeat(100, 20).ToArray();
        var removed = Path.Combine(User, "removed", "plugins");
        var held = Hold(Path.Combine(r.Folder, "server.py"));
        var serverMove = Task.Run(async () =>
        {
            while (!File.Exists(Path.Combine(r.Folder, PluginPackages.UninstallMarker))) await Task.Delay(20);
            held.Dispose();
            Directory.CreateDirectory(removed);
            Directory.Move(r.Folder, Path.Combine(removed, $"line-check-1.0.0-{DateTime.Now:yyyyMMdd-HHmmss}"));
        });
        var up = PluginPackages.Install(Pack("line-check", "1.1.0"), "user", null, true);
        await serverMove;
        Assert.Equal("1.1.0", Plugins.Found(null).Single().Version);
        Assert.Equal(Directory.GetDirectories(removed).Single(), up.Backup);
        Assert.False(File.Exists(Path.Combine(up.Backup, PluginPackages.UninstallMarker)));
    }

    [Fact]
    public void A_running_server_leaves_a_folder_marked_by_an_update_to_the_installer()
    {
        var r = PluginPackages.Install(Pack("line-check", "1.0.0"), "user", null, false);
        var marker = Path.Combine(r.Folder, PluginPackages.UninstallMarker);
        File.WriteAllText(marker, "update " + DateTime.Now.ToString("o"));
        Assert.Empty(Plugins.Found(null));                                     // stopped, but not moved
        Assert.True(Directory.Exists(r.Folder));
        File.SetLastWriteTime(marker, DateTime.Now.AddHours(-1));             // the installer ended without removing it
        Assert.Empty(Plugins.Found(null));
        Assert.False(File.Exists(marker));
        Assert.Equal("ready", Plugins.Found(null).Single().Status);
    }
}

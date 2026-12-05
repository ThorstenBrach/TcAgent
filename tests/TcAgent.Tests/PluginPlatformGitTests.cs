// Tests for platforms of plugin packages as Git repositories (PluginPackages.cs, KnowledgeOps.cs): platform.md names its
// repository (tcagent-repository / tcagent-ref), the install clones it (--knowledge-git) or falls back to the copy, connect
// turns a copy into a clone, updates of a clone, the uninstall warning, the Git bar level names and Pull & Merge.
// Everything runs against a local bare repository in a temporary folder (file:// URL, plain path, path with spaces);
// UNC addresses are checked by parsing only.
//
// SPDX-License-Identifier: MIT
using Xunit;

namespace TcAgent.Tests;

[Collection("knowledge-layers")]
public sealed class PluginPlatformGitTests : IDisposable
{
    readonly string dir = Path.Combine(Path.GetTempPath(), "tcagent-pkggit-" + Guid.NewGuid().ToString("N")[..12]);
    readonly string oldCompany = Environment.GetEnvironmentVariable("TCAGENT_COMPANY");
    readonly string oldTeam = Environment.GetEnvironmentVariable("TCAGENT_TEAM");
    readonly string oldPlatforms = Environment.GetEnvironmentVariable("TCAGENT_PLATFORMS");
    string User => Path.Combine(dir, "user");
    string UserPlatform => Path.Combine(User, "platforms", "fw-a");
    string Bare => Path.Combine(dir, "fw-a.git");
    string Url => "file:///" + Bare.Replace('\\', '/');

    public PluginPlatformGitTests()
    {
        Directory.CreateDirectory(dir);
        Environment.SetEnvironmentVariable("TCAGENT_COMPANY", Path.Combine(dir, "company"));
        Environment.SetEnvironmentVariable("TCAGENT_TEAM", null);
        Environment.SetEnvironmentVariable("TCAGENT_PLATFORMS", null);
        KnowledgeLayers.UserRootOverride = User;
        KnowledgeLayers.BuiltInRootOverride = Path.Combine(dir, "builtin");
        // the platform's repository: a bare repository with platform.md and a coding rule on main
        var work = Path.Combine(dir, "seed");
        Git(null, $"init -q -b main \"{work}\"");
        File.WriteAllText(Path.Combine(work, "platform.md"), "---\nname: fw-a\ndescription: Framework A\n---\n# Framework A (repository)\n");
        Directory.CreateDirectory(Path.Combine(work, "coding-rules"));
        File.WriteAllText(Path.Combine(work, "coding-rules", "fw-naming.md"), "# Naming\nline 1\nline 2\nline 3\n");
        Git(work, "add -A");
        Git(work, "commit -q -m seed");
        Git(null, $"clone -q --bare \"{work}\" \"{Bare}\"");
    }

    public void Dispose()
    {
        Environment.SetEnvironmentVariable("TCAGENT_COMPANY", oldCompany);
        Environment.SetEnvironmentVariable("TCAGENT_TEAM", oldTeam);
        Environment.SetEnvironmentVariable("TCAGENT_PLATFORMS", oldPlatforms);
        KnowledgeLayers.UserRootOverride = KnowledgeLayers.BuiltInRootOverride = null;
        try
        {
            foreach (var f in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories)) File.SetAttributes(f, FileAttributes.Normal);
            Directory.Delete(dir, true);
        }
        catch { }
    }

    static string Git(string cwd, string args) => Sources.Git(cwd, "-c user.name=test -c user.email=test@example.com " + args, 120_000);

    /// <summary>A package with the platform fw-a whose platform.md names the repository (or not).</summary>
    string Pack(string version, string repository = "default", string @ref = "main")
    {
        var d = Path.Combine(dir, "src-" + version + "-" + Guid.NewGuid().ToString("N")[..6]);
        Directory.CreateDirectory(d);
        File.WriteAllText(Path.Combine(d, "plugin.json"), $"{{\"id\":\"line-check\",\"version\":\"{version}\",\"command\":\"python\",\"args\":[\"server.py\"]}}");
        File.WriteAllText(Path.Combine(d, "server.py"), "print('hi')");
        var p = Path.Combine(d, "platforms", "fw-a");
        Directory.CreateDirectory(Path.Combine(p, "coding-rules"));
        var repo = repository == "default" ? Url : repository;
        var meta = repo == null ? "" : $"metadata:\n  tcagent-repository: {repo}\n" + (@ref != null ? $"  tcagent-ref: {@ref}\n" : "");
        File.WriteAllText(Path.Combine(p, "platform.md"), $"---\nname: fw-a\ndescription: Framework A\n{meta}---\n# Framework A (packaged copy)\n");
        File.WriteAllText(Path.Combine(p, "coding-rules", "fw-naming.md"), "# Naming (packaged " + version + ")");
        return PluginPackages.Pack(d, Path.Combine(dir, $"line-check-{version}-{Guid.NewGuid().ToString("N")[..6]}.tcap"));
    }

    /// <summary>A commit in the bare repository from another working copy (someone else pushed).</summary>
    void PushUpstream(string file, string text)
    {
        var other = Path.Combine(dir, "other-" + Guid.NewGuid().ToString("N")[..6]);
        Git(null, $"clone -q \"{Bare}\" \"{other}\"");
        File.WriteAllText(Path.Combine(other, file), text);
        Git(other, "add -A");
        Git(other, "commit -q -m upstream");
        Git(other, "push -q");
    }

    [Fact]
    public void Pack_and_inspect_read_the_repository_of_the_platform()
    {
        using var p = PluginPackages.Open(Pack("1.0.0"), null);
        var pl = Assert.Single(p.Platforms);
        Assert.Equal((Url, "main"), (pl.Repository, pl.Ref));
        var j = PluginPackages.Describe(p)["platforms"]![0]!;
        Assert.Equal(Url, (string)j["repository"]!);
        Assert.True((bool)j["git"]!["available"]!);
        Assert.True((bool)j["git"]!["reachable"]!);
    }

    [Theory]
    [InlineData("-upload-pack=evil")]
    [InlineData("repo\"name.git")]
    [InlineData("repo`cmd`.git")]
    public void A_repository_that_is_no_address_is_refused(string url)
    {
        var ex = Assert.Throws<Exception>(() => Pack("1.0.0", url));
        Assert.Contains("not a repository address", ex.Message);
    }

    [Fact]
    public void Install_with_knowledge_git_clones_the_repository_into_the_platform_folder()
    {
        var r = PluginPackages.Install(Pack("1.0.0"), "user", null, false, knowledgeGit: true);
        var pr = r.Platforms.Single();
        Assert.Equal("installed", pr.Action);
        Assert.Contains("clone of", pr.Reason);
        Assert.True(KnowledgeLayers.IsGitRepo(UserPlatform));
        Assert.Contains("(repository)", File.ReadAllText(Path.Combine(UserPlatform, "platform.md")));   // the repository, not the copy
        var m = PluginPackages.ReadMarker(UserPlatform)!;
        Assert.True(m.Git);
        Assert.Equal(("line-check", Url, "main"), (m.Plugin, m.Repository, m.Ref));
        Assert.Equal((0, 0), PluginPackages.GitLocal(UserPlatform));         // the marker is excluded from Git
        Assert.Contains(KnowledgeLayers.KnownPlatforms(), x => x.Name == "fw-a");
        Assert.Equal(r.Plugin.Hash, Plugins.Found(null).Single().Hash);     // the plugin folder is still the package
    }

    [Fact]
    public void An_unreachable_repository_falls_back_to_the_copy()
    {
        var r = PluginPackages.Install(Pack("1.0.0", "file:///" + Path.Combine(dir, "missing.git").Replace('\\', '/')), "user", null, false, knowledgeGit: true);
        var pr = r.Platforms.Single();
        Assert.Equal("installed", pr.Action);
        Assert.Contains("not reachable", pr.Reason);
        Assert.False(KnowledgeLayers.IsGitRepo(UserPlatform));
        Assert.Contains("(packaged copy)", File.ReadAllText(Path.Combine(UserPlatform, "platform.md")));
        Assert.False(PluginPackages.ReadMarker(UserPlatform)!.Git);
    }

    [Fact]
    public void Without_a_repository_or_on_the_project_level_the_copy_is_installed()
    {
        var r = PluginPackages.Install(Pack("1.0.0", repository: null), "user", null, false, knowledgeGit: true);
        Assert.Contains("names no repository", r.Platforms.Single().Reason);
        Assert.False(KnowledgeLayers.IsGitRepo(UserPlatform));

        var sln = Path.Combine(dir, "MachineX");
        Directory.CreateDirectory(sln);
        var rp = PluginPackages.Install(Pack("1.0.0"), "project", sln, false, knowledgeGit: true);
        Assert.Contains("project level gets the copy", rp.Platforms.Single().Reason);
        Assert.False(KnowledgeLayers.IsGitRepo(Path.Combine(sln, ".tcagent", "platforms", "fw-a")));
    }

    [Fact]
    public void Connect_turns_the_copy_into_a_clone_and_keeps_added_files()
    {
        PluginPackages.Install(Pack("1.0.0"), "user", null, false);
        Assert.False(KnowledgeLayers.IsGitRepo(UserPlatform));
        var mine = Path.Combine(UserPlatform, "lessons", "mine.md");
        Directory.CreateDirectory(Path.GetDirectoryName(mine)!);
        File.WriteAllText(mine, "# learned");
        var c = PluginPackages.ConnectPlatform("fw-a", "user", null);
        Assert.Equal("connected", c.Action);
        Assert.True(KnowledgeLayers.IsGitRepo(UserPlatform));
        Assert.True(File.Exists(mine));
        Assert.Contains("(packaged copy)", File.ReadAllText(Path.Combine(c.Backup, "platform.md")));
        Assert.StartsWith(Path.Combine(User, "removed", "platforms"), c.Backup);
        var m = PluginPackages.ReadMarker(UserPlatform)!;
        Assert.True(m.Git);
        Assert.Equal("line-check", m.Plugin);
        var again = Assert.Throws<Exception>(() => PluginPackages.ConnectPlatform("fw-a", "user", null));
        Assert.Contains("Git repository already", again.Message);
    }

    [Fact]
    public void An_update_moves_a_clean_clone_forward_and_keeps_a_changed_one()
    {
        PluginPackages.Install(Pack("1.0.0"), "user", null, false, knowledgeGit: true);
        PushUpstream("coding-rules/fw-naming.md", "# Naming\nfrom upstream\n");
        var up = PluginPackages.Install(Pack("1.1.0"), "user", null, false);       // a clone stays a clone, without --knowledge-git
        Assert.Equal("updated", up.Platforms.Single().Action);
        Assert.Contains("from upstream", File.ReadAllText(Path.Combine(UserPlatform, "coding-rules", "fw-naming.md")));
        Assert.Equal("1.1.0", PluginPackages.ReadMarker(UserPlatform)!.Version);

        File.WriteAllText(Path.Combine(UserPlatform, "coding-rules", "fw-naming.md"), "# my change");
        PushUpstream("platform.md", "---\nname: fw-a\n---\n# newer\n");
        var up2 = PluginPackages.Install(Pack("1.2.0"), "user", null, false);
        var pr = up2.Platforms.Single();
        Assert.Equal("kept", pr.Action);
        Assert.Contains("1 local change", pr.Reason);
        Assert.Equal("# my change", File.ReadAllText(Path.Combine(UserPlatform, "coding-rules", "fw-naming.md")));
        Assert.DoesNotContain("# newer", File.ReadAllText(Path.Combine(UserPlatform, "platform.md")));
    }

    [Fact]
    public void Uninstall_warns_about_commits_that_are_not_pushed()
    {
        PluginPackages.Install(Pack("1.0.0"), "user", null, false, knowledgeGit: true);
        File.WriteAllText(Path.Combine(UserPlatform, "coding-rules", "fw-new.md"), "# new rule");
        Git(UserPlatform, "add -A");
        Git(UserPlatform, "commit -q -m local");
        var u = PluginPackages.Uninstall("line-check", null, null);
        var pr = u.Platforms.Single();
        Assert.Contains("1 commit(s) not pushed", pr.Reason);
        Assert.True(KnowledgeLayers.IsGitRepo(pr.Backup));                     // nothing lost: the clone moved as it is
        Assert.False(Directory.Exists(UserPlatform));
    }

    [Fact]
    public void Files_of_an_own_platform_repository_can_be_deleted_those_of_the_company_platform_not()
    {
        // a platform repository of TCAGENT_PLATFORMS: labelled "repo", its files are the user's to delete (a working-tree change)
        var ext = Path.Combine(dir, "fw-b");
        Git(null, $"clone -q \"{Bare}\" \"{ext}\"");
        File.WriteAllText(Path.Combine(ext, "platform.md"), "---\nname: fw-b\n---\n# B");
        Environment.SetEnvironmentVariable("TCAGENT_PLATFORMS", ext);
        // a platform in the company root: read-only here
        var company = Path.Combine(dir, "company", "platforms", "fw-c");
        Directory.CreateDirectory(Path.Combine(company, "coding-rules"));
        File.WriteAllText(Path.Combine(company, "platform.md"), "---\nname: fw-c\n---\n# C");
        File.WriteAllText(Path.Combine(company, "coding-rules", "c.md"), "# c");
        var layers = KnowledgeLayers.Layers(null, new[] { "fw-b", "fw-c" });
        var repo = layers.Single(l => l.Root == ext);
        var comp = layers.Single(l => l.Platform == "fw-c" && l.Level == "company");
        Assert.Equal("repo · fw-b", repo.Label);
        Assert.Equal("company · fw-c", comp.Label);
        Assert.Equal("repo-platform:fw-b", KnowledgeLayers.LevelName(repo));
        Assert.Equal("company-platform:fw-c", KnowledgeLayers.LevelName(comp));
        Assert.True(KnowledgeOps.Deletable(repo));
        Assert.False(KnowledgeOps.Deletable(comp));

        var rule = Path.Combine(ext, "coding-rules", "fw-naming.md");
        Assert.StartsWith("Deleted", KnowledgeOps.Delete(null, rule, new[] { "fw-b", "fw-c" }));
        Assert.False(File.Exists(rule));
        Assert.Contains("fw-naming.md", Sources.Git(ext, "status --porcelain"));          // a change for the Git bar
        var ex = Assert.Throws<ArgumentException>(() => KnowledgeOps.Delete(null, Path.Combine(company, "coding-rules", "c.md"), new[] { "fw-b", "fw-c" }));
        Assert.Contains("not deleted here", ex.Message);
    }

    [Fact]
    public void The_git_bar_names_platform_repositories_and_pushes_a_file_share_directly()
    {
        PluginPackages.Install(Pack("1.0.0"), "user", null, false, knowledgeGit: true);
        var layer = KnowledgeLayers.Layers(null, new[] { "fw-a" }).Single(l => l.Root == UserPlatform);
        Assert.Equal("platform:fw-a", KnowledgeOps.GitLevelName(layer));
        Assert.False(KnowledgeOps.ViaPullRequest("platform:fw-a", UserPlatform));   // file:// remote: no pull requests

        // a platform repository in TCAGENT_PLATFORMS: repo-platform:<id>, its root found again by RootOf
        var ext = Path.Combine(dir, "fw-b");
        Git(null, $"clone -q \"{Bare}\" \"{ext}\"");
        File.WriteAllText(Path.Combine(ext, "platform.md"), "---\nname: fw-b\n---\n# B");
        Environment.SetEnvironmentVariable("TCAGENT_PLATFORMS", ext);
        var lb = KnowledgeLayers.Layers(null, new[] { "fw-b" }).Single(l => l.Root == ext);
        Assert.Equal("repo-platform:fw-b", KnowledgeOps.GitLevelName(lb));
        Assert.Equal(ext, KnowledgeOps.RootOf(null, "repo-platform:fw-b"));

        File.WriteAllText(Path.Combine(UserPlatform, "coding-rules", "fw-new.md"), "# new rule");
        Assert.Contains("Committed", KnowledgeOps.GitAction(null, "commit", "platform:fw-a", "new rule"));
        var push = KnowledgeOps.GitAction(null, "push", "platform:fw-a", null);
        Assert.Contains("no pull requests for a file share", push);
        Assert.DoesNotContain("refs/heads/tcagent/", Sources.Git(Bare, "for-each-ref --format=%(refname) refs/heads"));
        Assert.Contains("fw-new.md", Sources.Git(Bare, "ls-tree -r --name-only main"));   // pushed straight to main
    }

    [Fact]
    public void A_rejected_push_to_a_file_share_asks_for_pull_and_merge()
    {
        PluginPackages.Install(Pack("1.0.0"), "user", null, false, knowledgeGit: true);
        PushUpstream("upstream.md", "# from someone else");
        File.WriteAllText(Path.Combine(UserPlatform, "coding-rules", "mine.md"), "# mine");
        KnowledgeOps.GitAction(null, "commit", "platform:fw-a", "mine");
        var ex = Assert.ThrowsAny<Exception>(() => KnowledgeOps.GitAction(null, "push", "platform:fw-a", null));
        Assert.Contains("Pull & Merge first", ex.Message);
    }

    public static IEnumerable<object[]> ShareAddresses() => new[]
    {
        new object[] { "plain" }, new object[] { "slashes" }, new object[] { "spaces" }, new object[] { "file" },
    };

    [Theory]
    [MemberData(nameof(ShareAddresses))]
    public void A_platform_repository_on_a_file_share_or_local_path_can_be_cloned(string form)
    {
        var bare = Bare;
        if (form == "spaces")
        {
            bare = Path.Combine(dir, "my repos", "fw a.git");
            Directory.CreateDirectory(Path.GetDirectoryName(bare)!);
            Git(null, $"clone -q --bare \"{Bare}\" \"{bare}\"");
        }
        var address = form switch
        {
            "slashes" => bare.Replace('\\', '/'),
            "file" => "file:///" + bare.Replace('\\', '/'),
            _ => bare,
        };
        PluginPackages.Install(Pack("1.0.0", address), "user", null, false, knowledgeGit: true);
        Assert.True(Directory.Exists(Path.Combine(UserPlatform, ".git")));
        Assert.False(KnowledgeOps.IsHostedRemote(address));
    }

    [Theory]
    [InlineData(@"\\server\share\nexeed-controlplus.git", false)]
    [InlineData("//server/share/nexeed-controlplus.git", false)]
    [InlineData("file:///D:/Repos/x.git", false)]
    [InlineData(@"D:\Repos\x.git", false)]
    [InlineData("D:/Repos/x.git", false)]
    [InlineData("https://github.com/a/b.git", true)]
    [InlineData("git@github.com:a/b.git", true)]
    [InlineData("https://dev.azure.com/org/p/_git/r", true)]
    [InlineData("https://gitlab.example.com/a/b.git", true)]
    [InlineData("https://git.example.com/a/b.git", false)]
    public void Only_github_azure_devops_and_gitlab_remotes_use_pull_requests(string url, bool hosted)
        => Assert.Equal(hosted, KnowledgeOps.IsHostedRemote(url));

    [Fact]
    public void A_unc_repository_address_is_accepted_in_a_package()
    {
        using var p = PluginPackages.Open(Pack("1.0.0", @"\\server\share\nexeed-controlplus.git"), null);
        Assert.Equal(@"\\server\share\nexeed-controlplus.git", Assert.Single(p.Platforms).Repository);
    }

    [Fact]
    public void Dubious_ownership_gets_the_safe_directory_hint()
    {
        var hint = Sources.SafeDirectoryHint("fatal: detected dubious ownership in repository at '//server/share/x.git'\nTo add an exception ...");
        Assert.Contains("git config --global --add safe.directory \"//server/share/x.git\"", hint);
        Assert.Null(Sources.SafeDirectoryHint("fatal: repository not found"));
    }

    [Fact]
    public void Pull_and_merge_merges_and_reports_conflicts_for_the_merge_window()
    {
        PluginPackages.Install(Pack("1.0.0"), "user", null, false, knowledgeGit: true);
        // no conflict: upstream changed another file
        File.WriteAllText(Path.Combine(UserPlatform, "coding-rules", "fw-local.md"), "# local");
        KnowledgeOps.GitAction(null, "commit", "platform:fw-a", "local rule");
        PushUpstream("platform.md", "---\nname: fw-a\n---\n# Framework A (changed upstream)\n");
        Assert.Contains("merged", KnowledgeOps.GitAction(null, "merge", "platform:fw-a", null));
        Assert.Contains("changed upstream", File.ReadAllText(Path.Combine(UserPlatform, "platform.md")));

        // a conflict: both changed line 2 of the same rule
        File.WriteAllText(Path.Combine(UserPlatform, "coding-rules", "fw-naming.md"), "# Naming\nmine\nline 2\nline 3\n");
        KnowledgeOps.GitAction(null, "commit", "platform:fw-a", "mine");
        PushUpstream("coding-rules/fw-naming.md", "# Naming\ntheirs\nline 2\nline 3\n");
        var o = KnowledgeOps.GitAction(null, "merge", "platform:fw-a", null);
        Assert.Contains("Conflicts in 1 file(s): coding-rules/fw-naming.md", o);
        var json = o.Split('\n').Single(l => l.StartsWith("CONFLICT-FILES "))["CONFLICT-FILES ".Length..];
        var c = System.Text.Json.Nodes.JsonNode.Parse(json)![0]!;
        Assert.Contains("theirs", File.ReadAllText((string)c["theirs"]!));
        Assert.Contains("mine", File.ReadAllText((string)c["yours"]!));
        Assert.Contains("line 1", File.ReadAllText((string)c["base"]!));
        Assert.Contains("<<<<<<<", File.ReadAllText((string)c["result"]!));
        // not resolved yet: Commit refuses; resolved: the merge commit
        Assert.Throws<ArgumentException>(() => KnowledgeOps.GitAction(null, "commit", "platform:fw-a", "merge"));
        Git(UserPlatform, "checkout --theirs -- coding-rules/fw-naming.md");
        Git(UserPlatform, "add -- coding-rules/fw-naming.md");
        Assert.Contains("Committed", KnowledgeOps.GitAction(null, "commit", "platform:fw-a", "merge"));
        Assert.False(File.Exists(Path.Combine(UserPlatform, ".git", "MERGE_HEAD")));
    }
}

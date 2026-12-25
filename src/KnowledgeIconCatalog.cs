// The one icon catalog of the Knowledge window (internal#496): every category a tab shows → the tile it gets (a glyph of
// Segoe Fluent Icons / Segoe MDL2 Assets in white on a colour). The same category is the same tile everywhere - "skills"
// in Files, on the Overview and in the Sources tab; "folder" in Sources and in Reference. Within a tab the colours differ,
// and every colour keeps white text readable (contrast at least 4.5:1, WCAG AA).
//
// Shared with the VS bridge (linked in TcAgentBridge.csproj, build.ps1, install-xaeshell.ps1) and the tests, so it stays
// plain C# without WPF. The tiles themselves are drawn by vsbridge\KnowledgeIcons.cs (KnowledgeControl.Tile).
//
// SPDX-License-Identifier: MIT
using System;
using System.Collections.Generic;
using System.Linq;

namespace TcAgent
{
    public static class KnowledgeIconCatalog
    {
        /// <summary>A category and its tile: "group:id" (e.g. "kind:skills"), a name, what it is, the glyph and the colour "#RRGGBB".</summary>
        public sealed class Category
        {
            public string Key, Name, Description, Glyph, Color;
            public string Group => Key.Substring(0, Key.IndexOf(':'));
            public string Id => Key.Substring(Key.IndexOf(':') + 1);
        }

        static Category C(string key, string glyph, string color, string name, string description) =>
            new Category { Key = key, Glyph = glyph, Color = color, Name = name, Description = description };

        /// <summary>Every category, grouped. A group is a kind of thing (knowledge kind, place, level, ...); a tab may show several groups.</summary>
        public static readonly IReadOnlyList<Category> All = new[]
        {
            // what a knowledge file is (Files, Overview, the items installed from a source, the changes of Workflow runs)
            C("kind:coding-rules",  "\uE8FD", "#1F6FB2", "Coding rules",  "How the agent writes code - naming, structure, comments"),
            C("kind:risk-rules",    "\uE7BA", "#B3261E", "Risk rules",    "What the agent must not do or must ask first"),
            C("kind:skills",        "\uE945", "#7A3FB0", "Skill",         "Knowledge the agent loads for one kind of task"),
            C("kind:workflows",     "\uEA3C", "#0F7B6C", "Workflow",      "Steps with checkpoints for a larger task"),
            C("kind:lessons",       "\uE82F", "#8A5300", "Lessons",       "What was learned in earlier work"),
            C("kind:doc-templates", "\uE8A5", "#455A64", "Doc template",  "The layout of generated documentation"),
            C("kind:prompts",       "\uE8BD", "#3F51B5", "Prompt",        "A ready-made order for the chat"),
            C("kind:knowledge",     "\uE736", "#5D4037", "Knowledge",     "Background text of a platform the agent reads"),

            // what a tool of a plugin may do (the install dialog of a plugin package; plugin.json "tools")
            C("tool:read",          "\uE890", "#2E7D32", "Reads",         "Only reads - runs without asking"),
            C("tool:write",         "\uE70F", "#B04A00", "Changes files", "Changes the project or files - confirmed like TcAgent's own writing tools"),
            C("tool:runtime",       "\uE768", "#AD1457", "Changes the runtime", "Writes to the running PLC or target - confirmed every time"),
            C("tool:undeclared",    "\uE897", "#5F6B78", "Not declared",  "No class in plugin.json - counts as changing and is confirmed before each call"),

            // where something lies (Sources and Reference)
            C("place:folder",       "\uE8B7", "#7A5C00", "Folder",        "A folder on this PC"),
            C("place:share",        "\uEC27", "#00728A", "Network share", "A folder on another PC or server (\\\\server\\share)"),

            // a source of knowledge items (Sources)
            C("source:git",         "\uE753", "#B04A00", "Git repository", "A remote repository (https or ssh) with skills, workflows, rules or lessons"),

            // what the agent looks things up in (Reference)
            C("ref:web",            "\uE774", "#2E7D32", "Online help",   "The built-in online documentation, read on demand"),
            C("ref:link",           "\uE71B", "#8E24AA", "Link",          "A web address - pages below it are read"),
            C("ref:documents",      "\uE8F1", "#AD1457", "Documents",     "PDF, Word, HTML or text files in the knowledge folder of a level"),

            // the levels of the knowledge (Backups; Storage per project)
            C("level:built-in",     "\uE7B8", "#455A64", "Built-in",      "Comes with TcAgent"),
            C("level:company",      "\uE731", "#1A237E", "Company",       "For everybody in the company"),
            C("level:team",         "\uE716", "#00796B", "Team",          "For one team"),
            C("level:user",         "\uE77B", "#6A1B9A", "User",          "Only for you, in all your projects"),
            C("level:platform",     "\uE81E", "#B04A00", "Platform",      "For the projects built on one platform"),
            C("level:project",      "\uE80F", "#2E7D32", "Project",       "In the solution, for everybody who works on it"),

            // the default tile of a platform without an icon of its own (Platforms)
            C("platform:default",   "\uE81E", "#B04A00", "Platform",      "An automation framework a project is built on"),

            // what a feedback report is about (Feedback, tc_feedback type)
            C("feedback:bug",             "\uEBE8", "#B3261E", "Bug",             "A tool fails or does something wrong"),
            C("feedback:missing_feature", "\uE710", "#1F6FB2", "Missing feature", "A tool or option is missing"),
            C("feedback:usability",       "\uE76E", "#8A5300", "Usability",       "It works, but is hard to use"),
            C("feedback:docs",            "\uE736", "#2E7D32", "Docs",            "The documentation is wrong or missing"),
            C("feedback:other",           "\uE897", "#455A64", "Other",           "A report without a known type"),

            // what an Advisor run was asked for (Advisor)
            C("advice:review",      "\uE890", "#3F51B5", "Review",        "Reads the code or a change and advises"),
            C("advice:diagnose",    "\uE9D9", "#00728A", "Diagnose",      "Looks at a fault or an alarm"),
            C("advice:cause",       "\uE721", "#6D4C41", "Cause",         "Looks for the cause of a problem"),
            C("advice:code",        "\uE943", "#7A3FB0", "Code",          "Advises on code to write"),
            C("advice:operator",    "\uE77B", "#B3471D", "Operator",      "Handed over by a person at the machine from the web Advisor"),

            // what TcAgent keeps on this PC (Storage, Storage.cs areas)
            C("storage:chats",       "\uE8F2", "#3F51B5", "Chat conversations", "The chats of the TcAgent Chat window"),
            C("storage:attachments", "\uE723", "#8E24AA", "Chat attachments",   "Files and pictures added to chats"),
            C("storage:tcunit",      "\uE9D5", "#5D6B00", "TcUnit runs",        "Results of the unit tests"),
            C("storage:logs",        "\uE9F9", "#455A64", "Logs",               "What TcAgent and the extension wrote down"),
            C("storage:caches",      "\uE74E", "#00728A", "Caches",             "Library and document caches"),
            C("storage:app",         "\uE74C", "#1F6FB2", "Server versions",    "The installed versions of the TcAgent server"),
            C("storage:updates",     "\uE896", "#0F7B6C", "Updates",            "Downloaded updates"),
            C("storage:bak",         "\uE777", "#8A5300", "Config backups",     "Copies of config files before a change"),
            C("storage:stale",       "\uEA39", "#6D4C41", "Ended processes",    "Files left by processes that ended"),
            C("storage:removed",     "\uE74D", "#B3261E", "Removed plugins",    "Plugins that were removed or replaced"),
            C("storage:other",       "\uE897", "#5F6B78", "Other",              "An area this extension does not know yet"),
        };

        /// <summary>The groups each tab shows side by side: their colours must differ within the tab.</summary>
        public static readonly IReadOnlyDictionary<string, string[]> Tabs = new Dictionary<string, string[]>
        {
            ["Overview"] = new[] { "kind", "ref:documents" },
            ["Files"] = new[] { "kind" },
            ["Sources"] = new[] { "source", "place", "kind" },
            ["Platforms"] = new[] { "platform" },
            ["Reference"] = new[] { "ref", "place" },
            ["Feedback"] = new[] { "feedback" },
            ["Backups"] = new[] { "level" },
            ["Workflow runs"] = new[] { "kind:workflows", "kind:lessons" },
            ["Advisor"] = new[] { "advice" },
            ["Storage"] = new[] { "storage", "level:project" },
            ["Install plugin"] = new[] { "tool", "kind" },
        };

        /// <summary>The categories of a tab (a group name, or one key "group:id").</summary>
        public static IEnumerable<Category> OfTab(string tab) =>
            Tabs.TryGetValue(tab, out var gs) ? All.Where(c => gs.Any(g => g.Contains(':') ? c.Key == g : c.Group == g)) : Enumerable.Empty<Category>();

        static readonly Dictionary<string, Category> byKey = All.ToDictionary(c => c.Key, StringComparer.OrdinalIgnoreCase);

        /// <summary>The category of a key "group:id", or null.</summary>
        public static Category Find(string key) => key != null && byKey.TryGetValue(key, out var c) ? c : null;

        /// <summary>The class of a plugin tool ("read", "write", "runtime"); anything else is not declared.</summary>
        public static Category Tool(string cls) => Find("tool:" + (cls ?? "").Trim().ToLowerInvariant()) ?? Find("tool:undeclared");

        /// <summary>The knowledge kind of a file ("skills", "coding-rules", ...), also of an installed item key "skills/name".</summary>
        public static Category Kind(string kind)
        {
            if (kind == null) return null;
            var k = kind.Split('/')[0].Trim();
            return Find("kind:" + k) ?? Find("kind:" + k + "s");
        }

        /// <summary>A Git source by its address: a network share (\\server\...), a local folder (C:\..., file://) or a remote repository.</summary>
        public static Category Source(string url)
        {
            var u = (url ?? "").Trim();
            if (u.StartsWith(@"\\") || u.StartsWith("file://///", StringComparison.OrdinalIgnoreCase) || u.StartsWith("//")) return Find("place:share");
            if (u.Length > 2 && u[1] == ':' || u.StartsWith("file:", StringComparison.OrdinalIgnoreCase) || u.StartsWith("/") || u.StartsWith(".")) return Find("place:folder");
            return Find("source:git");
        }

        /// <summary>A reference source by its type of tc_docs: web, link, folder, share, documents.</summary>
        public static Category Reference(string type) =>
            type == "folder" ? Find("place:folder") : type == "share" ? Find("place:share") : Find("ref:" + (type ?? "")) ?? Find("ref:link");

        /// <summary>A level from a label: "company", "team · a", "platform:x", "company-platform:x", "user · platform-a", ...</summary>
        public static Category Level(string level)
        {
            var l = (level ?? "").Trim().ToLowerInvariant();
            if (l.Contains("platform") || l.Contains(" · ") && !l.StartsWith("team")) return Find("level:platform");
            foreach (var id in new[] { "built-in", "company", "team", "user", "project" })
                if (l.StartsWith(id)) return Find("level:" + id);
            return Find("level:user");
        }

        public static Category Feedback(string type) => Find("feedback:" + (type ?? "").Trim().ToLowerInvariant().Replace(' ', '_').Replace('-', '_')) ?? Find("feedback:other");
        public static Category Advice(string kind) => Find("advice:" + (kind ?? "review").Trim().ToLowerInvariant()) ?? Find("advice:review");
        public static Category Storage(string area) => Find("storage:" + (area ?? "")) ?? Find("storage:other");

        /// <summary>The change of a workflow run: a step hint belongs to the workflow, a promoted lesson to the lessons.</summary>
        public static Category Change(string kind) => (kind ?? "").Contains("lesson") ? Find("kind:lessons") : Find("kind:workflows");

        // ------------------------------------------------------------------ contrast (WCAG 2)
        /// <summary>The relative luminance of "#RRGGBB".</summary>
        public static double Luminance(string hex)
        {
            double Ch(int i)
            {
                var v = Convert.ToInt32(hex.Substring(1 + 2 * i, 2), 16) / 255.0;
                return v <= 0.03928 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
            }
            return 0.2126 * Ch(0) + 0.7152 * Ch(1) + 0.0722 * Ch(2);
        }

        /// <summary>The contrast ratio of two colours "#RRGGBB" (1 … 21).</summary>
        public static double Contrast(string a, string b)
        {
            double la = Luminance(a), lb = Luminance(b);
            return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
        }
    }
}

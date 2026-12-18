// Knowledge window, Platforms tab: what Delete does with the selected platforms (TcAgent-internal#59). A platform in a connected
// folder (TCAGENT_PLATFORMS) is detached - its files stay; one of your own is deleted with its folder; one without a folder of
// its own cannot be deleted. One question for all of them. Pure logic (no WPF), linked into the unit tests.
//
// SPDX-License-Identifier: MIT
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace TcAgentBridge
{
    internal sealed class PlatformDelete
    {
        public readonly List<KeyValuePair<string, string>> Delete = new List<KeyValuePair<string, string>>();    // name, its folder
        public readonly List<KeyValuePair<string, string>> Detach = new List<KeyValuePair<string, string>>();    // name, the connected folder
        public readonly List<string> Not = new List<string>();                                                         // no folder of their own
        /// <summary>The connected folders that stay when the detached ones are gone.</summary>
        public List<string> Rest = new List<string>();

        public bool Any => Delete.Count + Detach.Count > 0;

        /// <param name="platforms">name and path of its platform.md (null: none)</param>
        public static PlatformDelete Plan(IEnumerable<KeyValuePair<string, string>> platforms, IList<string> connected)
        {
            var p = new PlatformDelete();
            foreach (var x in platforms)
            {
                var folder = string.IsNullOrEmpty(x.Value) ? null : Path.GetDirectoryName(x.Value);
                if (folder == null) { p.Not.Add(x.Key); continue; }
                var root = connected.FirstOrDefault(r => Same(folder, r) || folder.StartsWith(r.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase));
                if (root != null) p.Detach.Add(new KeyValuePair<string, string>(x.Key, root));
                else p.Delete.Add(new KeyValuePair<string, string>(x.Key, folder));
            }
            p.Rest = connected.Where(r => !p.Detach.Any(d => Same(d.Value, r))).ToList();
            return p;
        }

        static bool Same(string a, string b) => a.TrimEnd('\\').Equals(b.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);

        /// <summary>The one question: what is deleted, what is detached, what stays.</summary>
        public string Question()
        {
            string N(int n) => n == 1 ? "the platform" : $"these {n} platforms";
            string Lines(IEnumerable<KeyValuePair<string, string>> l) => string.Join("\n", l.Select(x => $"{x.Key}  -  {x.Value}"));
            var parts = new List<string>();
            if (Delete.Count > 0)
                parts.Add($"Delete {N(Delete.Count)} with everything in {(Delete.Count == 1 ? "its folder" : "their folders")}?\n\n{Lines(Delete)}\n\n" +
                          $"(rules, skills and lessons of {(Delete.Count == 1 ? "the platform" : "the platforms")} go too; the level is backed up first)");
            if (Detach.Count > 0)
                parts.Add($"Detach {N(Detach.Count)}{(Delete.Count > 0 ? " too" : "")}?\n\n{Lines(Detach)}\n\n" +
                          $"TcAgent no longer uses {(Detach.Count == 1 ? "its" : "their")} skills, rules and lessons. The files stay. AI clients get the change with \"Set up clients\".");
            if (Not.Count > 0) parts.Add("Not changed, no folder of their own: " + string.Join(", ", Not));
            return string.Join("\n\n", parts);
        }
    }
}

// The search of the Modules tab of the Knowledge window (internal#494): does a module or plugin match what was typed?
// Shared with the VS bridge (linked in TcAgentBridge.csproj, build.ps1, install-xaeshell.ps1), so it stays plain C#.
//
// SPDX-License-Identifier: MIT
using System;
using System.Collections.Generic;
using System.Linq;

namespace TcAgent
{
    public static class ModuleSearch
    {
        /// <summary>True when every word of the filter occurs (case-insensitive, as a part of a word) in one of the texts -
        /// id, name, description, tool names. An empty filter matches everything.</summary>
        public static bool Matches(string filter, IEnumerable<string> texts)
        {
            var words = (filter ?? "").Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            if (words.Length == 0) return true;
            var all = (texts ?? Enumerable.Empty<string>()).Where(t => !string.IsNullOrEmpty(t)).ToList();
            return words.All(w => all.Any(t => t.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0));
        }
    }
}

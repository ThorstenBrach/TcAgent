// Which icon a menu entry of TcAgent has: one table for all menus, so the same command has the same icon everywhere
// (TcAgent-internal#691). The numbers are ids of the VS image catalog (KnownImageIds), only ones Visual Studio 2017 knows too.
// Pure, no WPF (tested in MenuIconTableTests.cs); MenuIcons.cs puts the icons into the menus.
//
// SPDX-License-Identifier: MIT
using System;
using System.Collections.Generic;

namespace TcAgentBridge
{
    internal static class MenuIconTable
    {
        const int Copy = 645, CopyItem = 647, Delete = 482, Edit = 1067, Open = 2158, Folder = 1298, Refresh = 2527, Settings = 2767, SettingsFile = 2768,
                  Compare = 572, Download = 1025, Undo = 3255, Save = 2664, Remove = 2544, Export = 1192, TextFile = 3109, Send = 2729;

        static readonly Dictionary<string, int> Ids = Build();

        static Dictionary<string, int> Build()
        {
            var d = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            void Add(int id, params string[] labels) { foreach (var l in labels) d.Add(l, id); }
            // files and entries
            Add(Open, "Open", "Open in the editor", "Im Editor öffnen", "Open used file");
            Add(Folder, "Open folder", "Open log folder", "Show in Explorer", "Show folder in Explorer", "Open (a program: shows its folder)");
            Add(TextFile, "Open feedback file", "Open knowledge.md");
            Add(227 /* Attach */, "Files");
            Add(3638 /* NewItem */, "New", "New target", "Neues Ziel");
            Add(78 /* AddItem */, "Add existing");
            Add(82 /* AddLink */, "Add link or folder");
            Add(62 /* AddDocument */, "Add documents");
            Add(2556 /* Rename */, "Rename");
            Add(Edit, "Edit", "Edit my copy", "Bearbeiten");
            Add(1934 /* MoveToFolder */, "Move to level");
            Add(Delete, "Delete", "Löschen", "Delete chat history of this solution", "Delete everything of this project", "Delete all ratings of this model");
            Add(Remove, "Remove from the question");
            Add(Copy, "Copy path", "Copy URL", "Copy text", "Copy name", "Copy order", "Copy conversation", "Copy readable path", "Copy raw path (^)",
                "Copy this line", "Diese Zeile kopieren", "Copy the old lines of the block", "Alte Zeilen des Blocks kopieren",
                "Copy the changed lines of the block", "Geänderte Zeilen des Blocks kopieren");
            Add(CopyItem, "Copy diagnostics");
            Add(Refresh, "Refresh", "Check for updates");
            Add(2855 /* Solution */, "Reveal in Solution Explorer");
            Add(2713 /* SelectAll */, "Select all like this");
            // settings
            Add(Settings, "Settings", "TcAgent settings");
            Add(SettingsFile, "Formatter settings", "Rules", "Open modules.json");
            Add(1668 /* Layer */, "Levels");
            Add(2865 /* Sound */, "Sound settings", "Sound-Einstellungen");
            Add(235 /* AudioPlayback */, "Play test sound", "Testsound abspielen");
            Add(236 /* AudioRecording */, "Voice input settings", "Einstellungen der Spracheingabe");
            Add(3133 /* Time */, "Extend", "Verlängern");
            // knowledge: backups, sources, modules
            Add(Save, "Backup now", "Save selection");
            Add(1499 /* History */, "Restore", "Earlier conversations");
            Add(2162 /* OpenFolder */, "Restore from a file", "Load selection", "Shared folders", "Share a folder");
            Add(Undo, "Reset TcAgent", "Revert to installed version");
            Add(Compare, "Compare with current state", "My changes");
            Add(2382 /* Power */, "Switch on", "Switch off");
            Add(3299 /* User */, "For me (all projects)");
            Add(1501 /* Home */, "For this project");
            Add(Download, "Browse and install", "Install plugin");
            Add(3261 /* Uninstall */, "Uninstall");
            Add(2209 /* Package */, "Pack plugin");
            Add(420 /* Certificate */, "Approve plugin");
            Add(421 /* CertificateError */, "Revoke approval");
            Add(3480 /* Web */, "Source", "Web Advisor");
            Add(3424 /* View */, "What's new upstream", "Show these ratings");
            Add(1855 /* Merge */, "Update and merge");
            Add(647, "Keep as own version");
            Add(3291 /* Upload */, "Propose upstream (pull request)");
            Add(476 /* CleanData */, "Clean up");
            // feedback and advice
            Add(Send, "Share with the TcAgent developers", "Act on it", "Let the agent check it");
            Add(2667 /* SaveAs */, "Save as");
            Add(1267 /* Flag */, "Set status");
            Add(1822 /* MaskedTextBox */, "Anonymize again");
            Add(454 /* Checkmark */, "Mark as done");
            // chat
            Add(47 /* AddComment */, "New chat");
            Add(2356 /* Play */, "Continue");
            Add(1001 /* Document */, "Read");
            Add(3061 /* Task */, "Token details", "Details");
            Add(545 /* ColumnChart */, "Usage and cost");
            Add(531 /* Collapse */, "Compact conversation");
            Add(Export, "The rows of the table", "Every tool call in this range", "Every web search in this range", "Every answer in this range");
            // tests
            Add(1183 /* ExpandAll */, "Expand all");
            Add(532 /* CollapseAll */, "Collapse all");
            return d;
        }

        /// <summary>The words of a label without the ✓ / ✕ in front and the … behind.</summary>
        public static string Words(string label)
        {
            var s = (label ?? "").Trim();
            if (Mark(s) != null) s = s.Substring(2);
            return s.TrimEnd('…', '.', ' ');
        }

        /// <summary>✓ or ✕ when the label starts with it (accept / reject), else null.</summary>
        public static string Mark(string label) =>
            label != null && label.Length > 2 && label[1] == ' ' && (label[0] == '✓' || label[0] == '✕') ? label.Substring(0, 1) : null;

        /// <summary>The symbol of an entry that rates an advice - the same as in the state column of the list; null for the others.</summary>
        public static string Symbol(string label)
        {
            switch (label) { case "Right": return "✓"; case "Partly": return "◐"; case "Wrong": return "✕"; case "n/a": return "–"; default: return Mark(label); }
        }

        /// <summary>The id in the image catalog, 0 = no icon.</summary>
        public static int Of(string label) => Ids.TryGetValue(Words(label), out var id) ? id : 0;
    }
}

// TcAgentBridge - "Export ST ..." / "Import ST ..." in the context menu of the project tree (Solution Explorer), next to
// TwinCAT's PLCopenXML import/export: plain-text .st files (docs/PLAINTEXT.md) for one object, a folder or a PLC project.
//
//   One object (POU, GVL, DUT, interface - also a method/property/action: its object):
//     Export: Save dialog for one .st file.  Import: Open dialog for one .st file, then the changes and Import / Cancel.
//   A folder, the PLC project or several nodes: a dialog like TwinCAT's PLCopenXML one - the objects below the node as a
//     tree with check boxes and their state (changed, new, unchanged), the text folder with Browse ...; Import shows the
//     changes before anything is written.
//   Export = TcAgent.exe st export --only <checked>; the state comes from st check --json. Import = st import --dry-run --json
//   (files only) for the preview, then st import --attach <pid of this IDE> --only <checked>: written through this IDE,
//   Ids kept, only changed parts replaced, nothing deleted, not saved afterwards.
//   Success goes to the status bar, errors are a dialog (log behind "Details").
//
// These dialogs exist only here, for the user's right-click. The agent and pipelines use tc_plaintext / TcAgent.exe st with
// only=/--only and never see a dialog.
// TcAgent.exe runs outside the UI thread: the import calls back into this IDE through COM.
//
// SPDX-License-Identifier: MIT
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.VisualStudio.PlatformUI;
using Microsoft.VisualStudio.Shell;

namespace TcAgentBridge
{
    public sealed partial class BridgePackage
    {
        const int CmdStExport = 0x0108, CmdStImport = 0x0109;
        static string lastStFolder;

        /// <summary>The selected part of one PLC project: Only empty = the whole PLC project.</summary>
        sealed class StSelection
        {
            public string Solution, PlcProj;
            public readonly List<string> Only = new List<string>();
            public string Stem => Path.GetFileNameWithoutExtension(PlcProj);
            public string Label => Only.Count == 0 ? Stem : Stem + ": " + string.Join(", ", Only);
            /// <summary>Exactly one object selected (or a method/property/action of it): its path relative to the PLC project.</summary>
            public string Object;
            public string ObjectName => Object?.Split('\\').Last();
        }

        void AddStMenuCommands(OleMenuCommandService mcs)
        {
            foreach (var (id, import) in new[] { (CmdStExport, false), (CmdStImport, true) })
            {
                var cmd = new OleMenuCommand((s, e) =>
                {
                    try { if (import) StImport(); else StExport(); }
                    catch (Exception ex) { Log("ST " + (import ? "import" : "export") + ": " + Inner(ex)); StError(import ? T("Import ST", "ST importieren") : T("Export ST", "ST exportieren"), Inner(ex), null); }
                }, new System.ComponentModel.Design.CommandID(CommandSet, id));
                // shown only for nodes of a PLC project (project, folder, POU, GVL, DUT, interface, method ...)
                cmd.BeforeQueryStatus += (s, e) =>
                {
                    bool on = false;
                    try { on = ResolveStSelection(out _) != null; } catch { }
                    cmd.Visible = cmd.Enabled = on;
                };
                mcs.AddCommand(cmd);
            }
        }

        // ------------------------------------------------------------------ selection -> PLC project + --only
        StSelection ResolveStSelection(out string why)
        {
            why = "Select a PLC project, a folder or objects of a PLC project in the Solution Explorer.";
            var dte = Package.GetGlobalService(typeof(EnvDTE.DTE)) as EnvDTE80.DTE2;
            var sln = dte?.Solution?.FullName;
            if (string.IsNullOrEmpty(sln) || !File.Exists(sln)) return null;
            if (!(dte.ToolWindows.SolutionExplorer.SelectedItems is Array items) || items.Length == 0) return null;
            StSelection sel = null;
            bool whole = false;
            foreach (var o in items)
            {
                if (!(o is EnvDTE.UIHierarchyItem it)) return null;
                var (plcproj, rel) = ResolveItem(it, Path.GetDirectoryName(sln));
                if (plcproj == null) return null;
                if (sel == null) sel = new StSelection { Solution = sln, PlcProj = plcproj };
                else if (!string.Equals(sel.PlcProj, plcproj, StringComparison.OrdinalIgnoreCase))
                { why = "The selection belongs to several PLC projects - select nodes of one PLC project."; return null; }
                if (rel == "") whole = true;                     // the PLC project itself: everything
                else if (!sel.Only.Contains(rel, StringComparer.OrdinalIgnoreCase)) sel.Only.Add(rel);
            }
            if (whole) sel.Only.Clear();
            if (!whole && sel.Only.Count == 1) sel.Object = ObjectOf(sel.PlcProj, sel.Only[0]);
            return sel;
        }

        static readonly Regex KindSuffixRx = new Regex(@"\s+\([^()]*\)$");   // "MAIN (PRG)", "FB_Axis (FB)"

        /// <summary>(.plcproj, path relative to the PLC project without extension; "" = the PLC project) or (null, null).</summary>
        (string PlcProj, string Rel) ResolveItem(EnvDTE.UIHierarchyItem it, string slnDir)
        {
            object obj = null;
            try { obj = it.Object; } catch { }
            // 1) the PLC project node: a (nested) project with the .plcproj
            try
            {
                if (obj is EnvDTE.Project p && (p.FullName ?? "").EndsWith(".plcproj", StringComparison.OrdinalIgnoreCase)) return (p.FullName, "");
            }
            catch { }
            // 2) a project item with a file below the .plcproj
            try
            {
                if (obj is EnvDTE.ProjectItem pi)
                {
                    var proj = pi.ContainingProject?.FullName;
                    var file = pi.FileCount > 0 ? pi.FileNames[1] : null;
                    if (!string.IsNullOrEmpty(proj) && proj.EndsWith(".plcproj", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(file))
                    {
                        var rel = RelToPlc(proj, file);
                        if (rel != null) return (proj, rel);
                    }
                }
            }
            catch { }
            // 3) the names of the nodes up to the PLC project node ("<Plc>" in the Solution Explorer)
            var names = new List<string>();
            var cur = it;
            for (int guard = 0; cur != null && guard < 40; guard++)
            {
                string n = null;
                try { n = cur.Name; } catch { }
                if (n == null) break;
                names.Insert(0, n);
                try { cur = cur.Collection?.Parent as EnvDTE.UIHierarchyItem; } catch { cur = null; }
            }
            var plcs = PlcProjsOf(slnDir);
            for (int i = names.Count - 1; i >= 0; i--)
            {
                var n = names[i];
                var hit = plcs.FirstOrDefault(x => x.Names.Any(y => string.Equals(y, n, StringComparison.OrdinalIgnoreCase)));
                if (hit.Path == null) continue;
                var rest = names.Skip(i + 1).Select(CleanNodeName).Where(x => x.Length > 0).ToList();
                // nodes below "References" and the like are no code
                if (rest.Count > 0 && (rest[0] is "References" or "Referenzen" or "External Types" or "Externe Typen" or "Libraries"
                                       || rest[0].EndsWith(" Instance", StringComparison.OrdinalIgnoreCase))) return (null, null);
                return (hit.Path, string.Join("\\", rest));
            }
            return (null, null);
        }

        static string CleanNodeName(string n)
        {
            n = KindSuffixRx.Replace(n ?? "", "").Trim();
            var dot = n.LastIndexOf('.');
            if (dot > 0 && n.Substring(dot).StartsWith(".Tc", StringComparison.OrdinalIgnoreCase)) n = n.Substring(0, dot);
            return n;
        }

        static string RelToPlc(string plcproj, string file)
        {
            var dir = Path.GetFullPath(Path.GetDirectoryName(plcproj) ?? "").TrimEnd('\\') + "\\";
            var full = Path.GetFullPath(file.TrimEnd('\\'));
            if (string.Equals(full + "\\", dir, StringComparison.OrdinalIgnoreCase)) return "";
            if (!full.StartsWith(dir, StringComparison.OrdinalIgnoreCase)) return null;
            var rel = full.Substring(dir.Length);
            var ext = Path.GetExtension(rel);
            if (ext.StartsWith(".Tc", StringComparison.OrdinalIgnoreCase)) rel = rel.Substring(0, rel.Length - ext.Length);
            return rel;
        }

        /// <summary>The object (folder\\name relative to the PLC project) that rel is or belongs to (a method of it), or null (a folder).</summary>
        static string ObjectOf(string plcproj, string rel)
        {
            var objs = ObjectsOf(plcproj);
            if (objs.Contains(rel)) return objs.First(o => string.Equals(o, rel, StringComparison.OrdinalIgnoreCase));
            return objs.Where(o => rel.StartsWith(o + "\\", StringComparison.OrdinalIgnoreCase)).OrderByDescending(o => o.Length).FirstOrDefault();
        }

        static readonly Dictionary<string, (DateTime Time, HashSet<string> Objects)> objCache = new Dictionary<string, (DateTime, HashSet<string>)>(StringComparer.OrdinalIgnoreCase);

        /// <summary>The code objects of a .plcproj (&lt;Compile Include&gt; .TcPOU/.TcGVL/.TcDUT/.TcIO) without extension, as written there.</summary>
        static HashSet<string> ObjectsOf(string plcproj)
        {
            DateTime t;
            try { t = File.GetLastWriteTimeUtc(plcproj); } catch { t = DateTime.MinValue; }
            if (objCache.TryGetValue(plcproj, out var c) && c.Time == t) return c.Objects;
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                foreach (Match m in Regex.Matches(File.ReadAllText(plcproj), "<Compile\\s+Include=\"([^\"]+)\\.(TcPOU|TcGVL|TcDUT|TcIO)\"", RegexOptions.IgnoreCase))
                    set.Add(System.Net.WebUtility.HtmlDecode(m.Groups[1].Value).Replace('/', '\\'));
            }
            catch { }
            objCache[plcproj] = (t, set);
            return set;
        }

        static string plcCacheDir;
        static DateTime plcCacheTime;
        static List<(string Path, string[] Names)> plcCache = new List<(string, string[])>();

        /// <summary>The *.plcproj below the solution folder with the names their node can have (file name, &lt;Name&gt;, "... Project").
        /// Cached for 30 s (the menu asks on every right-click).</summary>
        static List<(string Path, string[] Names)> PlcProjsOf(string slnDir)
        {
            if (plcCacheDir == slnDir && (DateTime.UtcNow - plcCacheTime).TotalSeconds < 30) return plcCache;
            var list = new List<(string, string[])>();
            void Walk(string d, int depth)
            {
                if (depth > 6) return;
                string[] files = new string[0], dirs = new string[0];
                try { files = Directory.GetFiles(d, "*.plcproj"); dirs = Directory.GetDirectories(d); } catch { }
                foreach (var f in files)
                {
                    var stem = Path.GetFileNameWithoutExtension(f);
                    string name = null;
                    try { var m = Regex.Match(File.ReadAllText(f), "<Name>([^<]+)</Name>"); if (m.Success) name = m.Groups[1].Value.Trim(); } catch { }
                    var names = new List<string> { stem, stem + " Project" };
                    if (!string.IsNullOrEmpty(name)) { names.Add(name); names.Add(name + " Project"); }
                    list.Add((f, names.ToArray()));
                }
                foreach (var sub in dirs)
                {
                    var n = Path.GetFileName(sub).ToLowerInvariant();
                    if (n is "bin" or "obj" or "_boot" or "_libraries" or ".git" or ".vs") continue;
                    Walk(sub, depth + 1);
                }
            }
            Walk(slnDir, 0);
            plcCache = list; plcCacheDir = slnDir; plcCacheTime = DateTime.UtcNow;
            return list;
        }

        // ------------------------------------------------------------------ the two commands
        static string lastStFile;

        void StExport()
        {
            fmtGerman = UiGerman();
            var sel = ResolveStSelection(out var why);
            if (sel == null) { StError(T("Export ST", "ST exportieren"), why, null); return; }
            Log($"ST export: {sel.Label}" + (sel.Object != null ? " (object " + sel.Object + ")" : ""));
            SaveAllForSt();
            if (sel.Object != null) StExportOne(sel); else StTreeDialog(sel, import: false);
        }

        void StImport()
        {
            fmtGerman = UiGerman();
            var sel = ResolveStSelection(out var why);
            if (sel == null) { StError(T("Import ST", "ST importieren"), why, null); return; }
            Log($"ST import: {sel.Label}" + (sel.Object != null ? " (object " + sel.Object + ")" : ""));
            SaveAllForSt();
            if (sel.Object != null) StImportOne(sel); else StTreeDialog(sel, import: true);
        }

        string DefaultStFolder(StSelection sel) =>
            lastStFolder != null && Directory.Exists(lastStFolder) ? lastStFolder : Path.Combine(Path.GetDirectoryName(sel.Solution) ?? "", "st");

        /// <summary>Where the .st file of an object lies in a text folder: &lt;folder&gt;\&lt;PLC project&gt;\&lt;object path&gt;.st</summary>
        static string StFileIn(string folder, StSelection sel, string obj) => Path.Combine(folder, sel.Stem, obj + ".st");

        // ---- one object: a .st file of the user's choice
        void StExportOne(StSelection sel)
        {
            var title = T("Export ST", "ST exportieren");
            var inFolder = StFileIn(DefaultStFolder(sel), sel, sel.Object);
            var dlg = new Microsoft.Win32.SaveFileDialog
            {
                Title = T($"Export {sel.ObjectName} as .st file", $"{sel.ObjectName} als .st-Datei exportieren"),
                Filter = T("Structured Text (*.st)|*.st|All files (*.*)|*.*", "Structured Text (*.st)|*.st|Alle Dateien (*.*)|*.*"),
                FileName = sel.ObjectName + ".st", AddExtension = true, DefaultExt = ".st", OverwritePrompt = true,
                InitialDirectory = Directory.Exists(Path.GetDirectoryName(inFolder)) ? Path.GetDirectoryName(inFolder)
                                 : lastStFile != null ? Path.GetDirectoryName(lastStFile) : Path.GetDirectoryName(sel.Solution)
            };
            if ((Application.Current?.MainWindow is Window mw ? dlg.ShowDialog(mw) : dlg.ShowDialog()) != true) return;
            var target = dlg.FileName;
            lastStFile = target;
            var tmp = NewTempDir();
            RunTcAgentAsync(StArgs("export", sel, new[] { sel.Object }, "--out", tmp, "--json"), (code, output) =>
            {
                try
                {
                    var j = JsonLine(output);
                    var src = StFileIn(tmp, sel, sel.Object);
                    if (code != 0 || !File.Exists(src)) { StError(title, T($"{sel.ObjectName} could not be exported.", $"{sel.ObjectName} konnte nicht exportiert werden."), output, Errors(j)); return; }
                    Directory.CreateDirectory(Path.GetDirectoryName(target));
                    File.Copy(src, target, true);
                    var warn = Warnings(j);
                    StStatus(T($"Exported {sel.ObjectName} to {ShortPath(target)}", $"{sel.ObjectName} exportiert nach {ShortPath(target)}") +
                             (warn.Count > 0 ? T($" - {warn.Count} warning(s): {warn[0]}", $" - {warn.Count} Warnung(en): {warn[0]}") : ""));
                }
                catch (Exception ex) { StError(title, Inner(ex), output); }
                finally { DeleteTemp(tmp); }
            }, T($"Exporting {sel.ObjectName} ...", $"Exportiere {sel.ObjectName} ..."));
        }

        void StImportOne(StSelection sel)
        {
            var title = T("Import ST", "ST importieren");
            var inFolder = StFileIn(DefaultStFolder(sel), sel, sel.Object);
            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                Title = T($"Import a .st file into {sel.ObjectName}", $".st-Datei in {sel.ObjectName} importieren"),
                Filter = T("Structured Text (*.st)|*.st|All files (*.*)|*.*", "Structured Text (*.st)|*.st|Alle Dateien (*.*)|*.*"),
                CheckFileExists = true,
                FileName = File.Exists(inFolder) ? inFolder : "",
                InitialDirectory = Directory.Exists(Path.GetDirectoryName(inFolder)) ? Path.GetDirectoryName(inFolder)
                                 : lastStFile != null ? Path.GetDirectoryName(lastStFile) : Path.GetDirectoryName(sel.Solution)
            };
            if ((Application.Current?.MainWindow is Window mw ? dlg.ShowDialog(mw) : dlg.ShowDialog()) != true) return;
            lastStFile = dlg.FileName;
            // the file goes into a temporary text folder at the place of the object: the import takes it whatever its name is
            var tmp = NewTempDir();
            var dst = StFileIn(tmp, sel, sel.Object);
            Directory.CreateDirectory(Path.GetDirectoryName(dst));
            File.Copy(dlg.FileName, dst, true);
            var objs = new[] { sel.Object };
            StPreviewAndImport(sel, tmp, objs, T($"{Path.GetFileName(dlg.FileName)} → {sel.ObjectName}", $"{Path.GetFileName(dlg.FileName)} → {sel.ObjectName}"), () => DeleteTemp(tmp));
        }

        /// <summary>Import: the planned changes (files only, nothing written), the preview, then the import through this IDE.</summary>
        void StPreviewAndImport(StSelection sel, string folder, IList<string> objs, string what, Action done)
        {
            var title = T("Import ST", "ST importieren");
            RunTcAgentAsync(StArgs("import", sel, objs, "--from", folder, "--dry-run", "--json"), (code, output) =>
            {
                bool keep = false;
                try
                {
                    var j = JsonLine(output);
                    var errors = Errors(j);
                    if (j == null || errors.Count > 0 || code != 0)
                    { StError(title, T("Nothing was imported - the .st files cannot be taken over:", "Nichts importiert - die .st-Dateien können nicht übernommen werden:"), output, errors); return; }
                    var changes = JArr(j, "changes").Select(c => (Path: DisplayPath(JStr(c, "path"), sel), Text: JStr(c, "text"))).ToList();
                    if (changes.Count == 0)
                    { StStatus(T($"Import ST: nothing to change - {what} is the same as the project.", $"ST importieren: nichts zu ändern - {what} entspricht dem Projekt.")); return; }
                    if (!StPreview(sel, what, changes, Warnings(j))) return;
                    keep = true;
                    var pid = Process.GetCurrentProcess().Id.ToString();
                    RunTcAgentAsync(StArgs("import", sel, objs, "--from", folder, "--attach", pid), (code2, output2) =>
                    {
                        try
                        {
                            var m = Regex.Match(output2 ?? "", @"(\d+) step\(s\) done, (\d+) failed");
                            int failed = m.Success ? int.Parse(m.Groups[2].Value) : (code2 == 0 ? 0 : -1);
                            if (code2 == 0 && failed == 0)
                                StStatus(T($"Imported {changes.Count} object(s) - not saved yet: check, save and build.",
                                           $"{changes.Count} Objekt(e) importiert - noch nicht gespeichert: prüfen, speichern und erstellen."));
                            else
                            {
                                var lines = (output2 ?? "").Replace("\r", "").Split('\n').Where(l => l.Contains(": ERROR ") || l.StartsWith("ERROR")).Select(l => l.Trim()).ToList();
                                StError(title, failed > 0
                                    ? T($"{failed} step(s) of the import failed. The others are in the project (not saved).", $"{failed} Schritt(e) des Imports sind fehlgeschlagen. Die anderen sind im Projekt (nicht gespeichert).")
                                    : T("The import failed.", "Der Import ist fehlgeschlagen."), output2, lines);
                            }
                        }
                        finally { done?.Invoke(); }
                    }, T("Importing ST ...", "Importiere ST ..."));
                }
                catch (Exception ex) { StError(title, Inner(ex), output); }
                finally { if (!keep) done?.Invoke(); }
            }, T("Reading the .st files ...", "Lese die .st-Dateien ..."));
        }

        /// <summary>The changes before the import: Import / Cancel (Esc and Enter cancel - the project changes).</summary>
        bool StPreview(StSelection sel, string what, List<(string Path, string Text)> changes, List<string> warnings)
        {
            var w = KnowledgeControl.Dialog(T("Import ST - check the changes", "ST importieren - Änderungen prüfen"), 520, fixedSize: false);
            w.Width = 640; w.Height = Math.Min(560, 260 + 22 * (changes.Count + warnings.Count));
            var root = new DockPanel { Margin = new Thickness(14, 10, 14, 12) };
            var head = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) };
            head.Inlines.Add(new System.Windows.Documents.Run(T($"{changes.Count} object(s) change in the open project", $"{changes.Count} Objekt(e) ändern sich im offenen Projekt")) { FontWeight = FontWeights.SemiBold });
            head.Inlines.Add(new System.Windows.Documents.Run(" – " + what) { Foreground = Brushes.Gray });
            DockPanel.SetDock(head, Dock.Top); root.Children.Add(head);
            var note = new TextBlock
            {
                TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0), Opacity = 0.8,
                Text = T("Only these parts are replaced or created; other objects stay as they are, nothing is deleted. The project is not saved - check it, then save and build.",
                         "Nur diese Teile werden ersetzt oder angelegt; andere Objekte bleiben, nichts wird gelöscht. Das Projekt wird nicht gespeichert - prüfen, dann speichern und erstellen.")
            };
            var import = new Button { Content = T("Import", "Importieren"), MinWidth = 86, Margin = new Thickness(0, 0, 6, 0) };
            var cancel = new Button { Content = T("Cancel", "Abbrechen"), MinWidth = 86, IsCancel = true, IsDefault = true };
            import.Click += (s, e) => { w.DialogResult = true; };
            var bar = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
            bar.Children.Add(import); bar.Children.Add(cancel);
            DockPanel.SetDock(bar, Dock.Bottom); root.Children.Add(bar);
            DockPanel.SetDock(note, Dock.Bottom); root.Children.Add(note);
            var list = new StackPanel();
            foreach (var c in changes)
            {
                var line = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 1, 0, 1) };
                bool isNew = c.Text.StartsWith("new ");
                line.Inlines.Add(new System.Windows.Documents.Run(isNew ? "+ " : "✎ ") { Foreground = isNew ? Brushes.SeaGreen : Brushes.DarkOrange });
                line.Inlines.Add(new System.Windows.Documents.Run(c.Path) { FontWeight = FontWeights.SemiBold });
                line.Inlines.Add(new System.Windows.Documents.Run("  " + ChangeText(c.Text)) { Foreground = Brushes.Gray });
                list.Children.Add(line);
            }
            foreach (var wn in warnings)
                list.Children.Add(new TextBlock { Text = "⚠ " + wn, TextWrapping = TextWrapping.Wrap, Foreground = Brushes.DarkOrange, Margin = new Thickness(0, 4, 0, 0) });
            root.Children.Add(new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
            w.Content = root;
            w.Loaded += (s, e) => cancel.Focus();
            return w.ShowDialog() == true;
        }

        /// <summary>"changed FB_Motor (declaration), Run (implementation); new Reset" in the language of the window.</summary>
        static string ChangeText(string t)
        {
            if (!fmtGerman) return t;
            return (t ?? "").Replace("changed ", "geändert: ").Replace("new POU", "neue POU").Replace("new GVL", "neue GVL").Replace("new DUT", "neuer DUT")
                            .Replace("new interface", "neues Interface").Replace("new ", "neu: ").Replace("(declaration)", "(Deklaration)").Replace("(implementation)", "(Implementierung)");
        }

        // ---- a folder, the PLC project or several nodes: the tree dialog
        sealed class StNode
        {
            public string Name, Path, Kind, Status;              // Path: object path relative to the PLC project (null for a folder)
            public readonly List<StNode> Kids = new List<StNode>();
            public CheckBox Box;
            public StNode Parent;
            public IEnumerable<StNode> Objects => Path != null ? new[] { this } : Kids.SelectMany(k => k.Objects);
        }

        void StTreeDialog(StSelection sel, bool import)
        {
            var title = import ? T("Import ST", "ST importieren") : T("Export ST", "ST exportieren");
            var w = KnowledgeControl.Dialog(title + " - " + sel.Label, 560, fixedSize: false);
            w.Width = 680; w.Height = 600;
            var root = new DockPanel { Margin = new Thickness(14, 10, 14, 12) };

            var head = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) };
            head.Inlines.Add(new System.Windows.Documents.Run(import ? T("Choose the .st files to take into the open project", "Wähle die .st-Dateien, die ins offene Projekt übernommen werden")
                                                                     : T("Choose the objects to write as .st files", "Wähle die Objekte, die als .st-Dateien geschrieben werden")) { FontWeight = FontWeights.SemiBold });
            head.Inlines.Add(new System.Windows.Documents.Run(import
                ? T(" – only changed parts are replaced, new objects are created, nothing is deleted. You see the changes before anything is written.",
                    " – nur geänderte Teile werden ersetzt, neue Objekte angelegt, nichts gelöscht. Vor dem Schreiben siehst du die Änderungen.")
                : T(" – one file per object in <text folder>\\" + sel.Stem + "\\<folder>\\<name>.st; only changed files are written.",
                    " – eine Datei pro Objekt in <Textordner>\\" + sel.Stem + "\\<Ordner>\\<Name>.st; nur geänderte Dateien werden geschrieben.")) { Foreground = Brushes.Gray });
            DockPanel.SetDock(head, Dock.Top); root.Children.Add(head);

            // text folder + Browse ...
            var folderRow = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            var lbl = new TextBlock { Text = T("Text folder:", "Textordner:"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
            var browse = new Button { Content = T("Browse …", "Durchsuchen …"), Margin = new Thickness(6, 0, 0, 0), Padding = new Thickness(8, 1, 8, 1) };
            var folderBox = new TextBox { Text = DefaultStFolder(sel), Padding = new Thickness(3, 2, 3, 2), VerticalContentAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(lbl, Dock.Left); DockPanel.SetDock(browse, Dock.Right);
            folderRow.Children.Add(lbl); folderRow.Children.Add(browse); folderRow.Children.Add(folderBox);
            DockPanel.SetDock(folderRow, Dock.Top); root.Children.Add(folderRow);

            // buttons and status at the bottom
            var status = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0), Opacity = 0.85 };
            var progress = new ProgressBar { IsIndeterminate = true, Height = 3, Margin = new Thickness(0, 4, 0, 0), Visibility = Visibility.Collapsed };
            var all = new Button { Content = T("Select all", "Alle auswählen"), Padding = new Thickness(8, 1, 8, 1), Margin = new Thickness(0, 0, 6, 0) };
            var none = new Button { Content = T("Select none", "Keine auswählen"), Padding = new Thickness(8, 1, 8, 1), Margin = new Thickness(0, 0, 6, 0) };
            var changed = new Button { Content = import ? T("Changed and new", "Geänderte und neue") : T("Changed only", "Nur geänderte"), Padding = new Thickness(8, 1, 8, 1) };
            var openAfter = new CheckBox { Content = T("Open the folder afterwards", "Ordner danach öffnen"), Margin = new Thickness(0, 8, 0, 0), Visibility = import ? Visibility.Collapsed : Visibility.Visible };
            var ok = new Button { Content = import ? T("Import …", "Importieren …") : T("Export", "Exportieren"), MinWidth = 96, IsDefault = true, Margin = new Thickness(0, 0, 6, 0) };
            var cancel = new Button { Content = T("Cancel", "Abbrechen"), MinWidth = 86, IsCancel = true };
            var left = new StackPanel { Orientation = Orientation.Horizontal };
            left.Children.Add(all); left.Children.Add(none); left.Children.Add(changed);
            var right = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            right.Children.Add(ok); right.Children.Add(cancel);
            var bar = new DockPanel { Margin = new Thickness(0, 10, 0, 0) };
            DockPanel.SetDock(left, Dock.Left); bar.Children.Add(left); bar.Children.Add(right);
            var bottom = new StackPanel();
            bottom.Children.Add(progress); bottom.Children.Add(status); bottom.Children.Add(openAfter); bottom.Children.Add(bar);
            DockPanel.SetDock(bottom, Dock.Bottom); root.Children.Add(bottom);

            var tree = new TreeView { MinHeight = 200 };
            tree.SetResourceReference(Control.BackgroundProperty, ThemedDialogColors.WindowPanelBrushKey);
            tree.SetResourceReference(Control.ForegroundProperty, ThemedDialogColors.WindowPanelTextBrushKey);
            var empty = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(8), Opacity = 0.75, Visibility = Visibility.Collapsed };
            var mid = new Grid(); mid.Children.Add(tree); mid.Children.Add(empty);
            root.Children.Add(mid);
            w.Content = root;

            StNode top = null;
            bool busy = false, updating = false;
            void UpdateButtons()
            {
                int n = top?.Objects.Count(o => o.Box?.IsChecked == true) ?? 0;
                ok.IsEnabled = !busy && n > 0 && folderBox.Text.Trim().Length > 0;
                all.IsEnabled = none.IsEnabled = changed.IsEnabled = !busy && top != null;
                if (!busy && top != null)
                {
                    var objs = top.Objects.ToList();
                    int ch = objs.Count(o => o.Status == "differs" || o.Status == "new" || o.Status == "missing");
                    status.Text = import
                        ? T($"{n} of {objs.Count} file(s) checked · {ch} changed or new · {objs.Count - ch} unchanged",
                            $"{n} von {objs.Count} Datei(en) ausgewählt · {ch} geändert oder neu · {objs.Count - ch} unverändert")
                        : T($"{n} of {objs.Count} object(s) checked · {ch} will change a file · {objs.Count - ch} unchanged",
                            $"{n} von {objs.Count} Objekt(en) ausgewählt · {ch} ändern eine Datei · {objs.Count - ch} unverändert");
                }
            }
            void SetChecked(StNode nd, bool? v)
            {
                if (nd.Box != null) nd.Box.IsChecked = v;
                foreach (var k in nd.Kids) SetChecked(k, v);
            }
            void Refresh(StNode nd)       // folder boxes: checked, unchecked or mixed from their objects
            {
                foreach (var k in nd.Kids) Refresh(k);
                if (nd.Path == null && nd.Box != null && nd.Kids.Count > 0)
                {
                    var objs = nd.Objects.ToList();
                    int c = objs.Count(o => o.Box.IsChecked == true);
                    nd.Box.IsChecked = c == 0 ? false : c == objs.Count ? (bool?)true : null;
                }
            }
            void Check(Func<StNode, bool> pick)
            {
                if (top == null) return;
                updating = true;
                foreach (var o in top.Objects) o.Box.IsChecked = pick(o);
                Refresh(top); updating = false; UpdateButtons();
            }
            all.Click += (s, e) => Check(o => true);
            none.Click += (s, e) => Check(o => false);
            changed.Click += (s, e) => Check(o => o.Status != "same");

            TreeViewItem Item(StNode nd)
            {
                var row = new StackPanel { Orientation = Orientation.Horizontal };
                nd.Box = new CheckBox { IsThreeState = false, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 4, 0) };
                row.Children.Add(nd.Box);
                row.Children.Add(new TextBlock { Text = nd.Path == null ? "📁" : KindIcon(nd.Kind), Margin = new Thickness(0, 0, 4, 0), VerticalAlignment = VerticalAlignment.Center });
                row.Children.Add(new TextBlock { Text = nd.Name, VerticalAlignment = VerticalAlignment.Center });
                if (nd.Path != null)
                {
                    var (sym, word, brush) = StatusWord(nd.Status, import);
                    var st = new TextBlock { Text = "   " + sym + " " + word, VerticalAlignment = VerticalAlignment.Center, Foreground = brush };
                    row.Children.Add(st);
                    row.ToolTip = nd.Path;
                }
                nd.Box.Click += (s, e) =>
                {
                    if (updating) return;
                    updating = true;
                    var v = nd.Box.IsChecked == true;
                    SetChecked(nd, v);
                    Refresh(top);
                    updating = false;
                    UpdateButtons();
                };
                var ti = new TreeViewItem { Header = row, IsExpanded = true };
                foreach (var k in nd.Kids) ti.Items.Add(Item(k));
                return ti;
            }

            void Load()
            {
                try { LoadCore(); }
                catch (Exception ex) { busy = false; progress.Visibility = Visibility.Collapsed; empty.Text = Inner(ex); empty.Visibility = Visibility.Visible; UpdateButtons(); }
            }
            void LoadCore()
            {
                var folder = folderBox.Text.Trim();
                if (folder.Length == 0) return;
                busy = true; progress.Visibility = Visibility.Visible; tree.Items.Clear(); top = null; empty.Visibility = Visibility.Collapsed;
                status.Text = T("Comparing the project with the text folder …", "Vergleiche das Projekt mit dem Textordner …");
                UpdateButtons();
                RunTcAgentAsync(StArgs("check", sel, sel.Only, "--out", folder, "--json"), (code, output) =>
                {
                    busy = false; progress.Visibility = Visibility.Collapsed;
                    var j = JsonLine(output);
                    if (j == null || Errors(j).Count > 0)
                    {
                        status.Text = "";
                        empty.Text = T("Could not read the project: ", "Das Projekt konnte nicht gelesen werden: ") + string.Join("; ", j == null ? new List<string> { Tail(output, 3) } : Errors(j));
                        empty.Visibility = Visibility.Visible; UpdateButtons(); return;
                    }
                    var items = JArr(j, "items").Select(i => (Path: JStr(i, "path"), Kind: JStr(i, "kind"), Status: JStr(i, "status")))
                                                .Where(i => import ? i.Status != "missing" : i.Status != "new").ToList();
                    top = BuildTree(sel, items);
                    if (top.Kids.Count == 0)
                    {
                        empty.Text = import
                            ? T($"No .st files of this part in {ShortPath(Path.Combine(folder, sel.Stem))}. Export it first, or choose the folder with Browse ….",
                                $"Keine .st-Dateien dieses Teils in {ShortPath(Path.Combine(folder, sel.Stem))}. Zuerst exportieren oder den Ordner mit Durchsuchen … wählen.")
                            : T("This part has no code objects (POU, GVL, DUT, interface).", "Dieser Teil hat keine Code-Objekte (POU, GVL, DUT, Interface).");
                        empty.Visibility = Visibility.Visible; status.Text = "";
                        UpdateButtons(); return;
                    }
                    updating = true;
                    foreach (var k in top.Kids) tree.Items.Add(Item(k));
                    foreach (var o in top.Objects) o.Box.IsChecked = !import || o.Status != "same";   // export: all; import: changed and new
                    Refresh(top); updating = false;
                    UpdateButtons();
                });
            }

            browse.Click += (s, e) =>
            {
                using (var dlg = new System.Windows.Forms.FolderBrowserDialog { Description = T("Text folder (the .st files are in <folder>\\" + sel.Stem + "\\...)", "Textordner (die .st-Dateien liegen in <Ordner>\\" + sel.Stem + "\\...)"), ShowNewFolderButton = true })
                {
                    if (Directory.Exists(folderBox.Text.Trim())) dlg.SelectedPath = folderBox.Text.Trim();
                    if (dlg.ShowDialog() == System.Windows.Forms.DialogResult.OK && !string.IsNullOrEmpty(dlg.SelectedPath))
                    {
                        var p = dlg.SelectedPath.TrimEnd('\\');
                        // the PLC project folder itself chosen: its parent is the text folder
                        if (string.Equals(Path.GetFileName(p), sel.Stem, StringComparison.OrdinalIgnoreCase) && !Directory.Exists(Path.Combine(p, sel.Stem))) p = Path.GetDirectoryName(p);
                        folderBox.Text = p;
                        Load();
                    }
                }
            };
            folderBox.KeyDown += (s, e) => { if (e.Key == System.Windows.Input.Key.Enter) { Load(); e.Handled = true; } };
            folderBox.LostFocus += (s, e) => { if (top == null && !busy) Load(); };
            folderBox.TextChanged += (s, e) => UpdateButtons();

            ok.Click += (s, e) => { try { OkClick(); } catch (Exception ex) { StError(title, Inner(ex), null); } };
            void OkClick()
            {
                var folder = folderBox.Text.Trim().TrimEnd('\\');
                var objs = top.Objects.ToList();
                var picked = objs.Where(o => o.Box.IsChecked == true).Select(o => o.Path).ToList();
                // everything checked: the selection itself (short command line)
                IList<string> only = picked.Count == objs.Count ? (IList<string>)sel.Only : picked;
                lastStFolder = folder;
                if (!import)
                {
                    bool open = openAfter.IsChecked == true;
                    w.DialogResult = true;
                    RunTcAgentAsync(StArgs("export", sel, only, "--out", folder, "--json"), (code, output) =>
                    {
                        var j = JsonLine(output);
                        if (code != 0 || j == null) { StError(title, T("The export failed.", "Der Export ist fehlgeschlagen."), output, Errors(j)); return; }
                        var its = JArr(j, "items");
                        int written = its.Count(i => JStr(i, "status") == "written");
                        var warn = Warnings(j);
                        StStatus(T($"Exported {its.Count} object(s): {written} file(s) written, {its.Count - written} unchanged - {ShortPath(Path.Combine(folder, sel.Stem))}",
                                   $"{its.Count} Objekt(e) exportiert: {written} Datei(en) geschrieben, {its.Count - written} unverändert - {ShortPath(Path.Combine(folder, sel.Stem))}") +
                                 (warn.Count > 0 ? T($" - {warn.Count} warning(s), see the log", $" - {warn.Count} Warnung(en), siehe Log") : ""));
                        foreach (var x in warn) Log("ST export warning: " + x);
                        if (open)
                        {
                            var target = Path.Combine(folder, sel.Stem, sel.Only.Count == 1 ? sel.Only[0] : "");
                            try { Process.Start("explorer.exe", "\"" + (Directory.Exists(target) ? target : Path.Combine(folder, sel.Stem)) + "\""); } catch { }
                        }
                    }, T("Exporting ST ...", "Exportiere ST ..."));
                }
                else
                {
                    w.DialogResult = true;
                    StPreviewAndImport(sel, folder, only, T($"{picked.Count} file(s) from {ShortPath(Path.Combine(folder, sel.Stem))}", $"{picked.Count} Datei(en) aus {ShortPath(Path.Combine(folder, sel.Stem))}"), null);
                }
            }

            w.Loaded += (s, e) => Load();
            w.ShowDialog();
        }

        /// <summary>The tree below the selection: folders as nodes, objects as leaves (paths without the PLC project).</summary>
        static StNode BuildTree(StSelection sel, List<(string Path, string Kind, string Status)> items)
        {
            var top = new StNode { Name = sel.Stem };
            // a common folder of the selection is not shown again ("POUs" selected: its content on top)
            string common = sel.Only.Count == 1 && sel.Object == null ? sel.Only[0] : "";
            foreach (var i in items.OrderBy(x => x.Path, StringComparer.OrdinalIgnoreCase))
            {
                var p = i.Path.StartsWith(sel.Stem + "\\", StringComparison.OrdinalIgnoreCase) ? i.Path.Substring(sel.Stem.Length + 1) : i.Path;
                var shown = common.Length > 0 && p.StartsWith(common + "\\", StringComparison.OrdinalIgnoreCase) ? p.Substring(common.Length + 1) : p;
                var parts = shown.Split('\\');
                var cur = top;
                for (int k = 0; k < parts.Length - 1; k++)
                {
                    var f = cur.Kids.FirstOrDefault(x => x.Path == null && string.Equals(x.Name, parts[k], StringComparison.OrdinalIgnoreCase));
                    if (f == null) { f = new StNode { Name = parts[k], Parent = cur }; cur.Kids.Add(f); }
                    cur = f;
                }
                cur.Kids.Add(new StNode { Name = parts[parts.Length - 1], Path = p, Kind = i.Kind, Status = i.Status, Parent = cur });
            }
            // folders first, like the project tree
            void Sort(StNode n) { n.Kids.Sort((a, b) => a.Path == null && b.Path != null ? -1 : a.Path != null && b.Path == null ? 1 : string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase)); foreach (var k in n.Kids) Sort(k); }
            Sort(top);
            return top;
        }

        static string KindIcon(string kind) => kind switch { "POU" => "▣", "GVL" => "🌐", "DUT" => "▤", "ITF" => "◇", _ => "▫" };

        static (string Sym, string Word, Brush Brush) StatusWord(string status, bool import) => status switch
        {
            "same" => ("✓", T("unchanged", "unverändert"), Brushes.Gray),
            "differs" => ("✎", import ? T("changed - will be imported", "geändert - wird importiert") : T("changed - file will be written", "geändert - Datei wird geschrieben"), Brushes.DarkOrange),
            "missing" => ("+", T("no .st file yet - will be written", "noch keine .st-Datei - wird geschrieben"), Brushes.SeaGreen),
            "new" => ("+", T("new object - will be created", "neues Objekt - wird angelegt"), Brushes.SeaGreen),
            _ => ("○", status ?? "", Brushes.Gray)
        };

        /// <summary>"Tests\POUs\FB_Motor.st" → "POUs\FB_Motor" (without the PLC project and the extension).</summary>
        static string DisplayPath(string p, StSelection sel)
        {
            p = p ?? "";
            if (p.StartsWith(sel.Stem + "\\", StringComparison.OrdinalIgnoreCase)) p = p.Substring(sel.Stem.Length + 1);
            return p.EndsWith(".st", StringComparison.OrdinalIgnoreCase) ? p.Substring(0, p.Length - 3) : p;
        }

        // ------------------------------------------------------------------ helpers
        static List<string> StArgs(string sub, StSelection sel, IList<string> only, params string[] more)
        {
            var a = new List<string> { "st", sub, "--solution", sel.Solution, "--plc", sel.Stem };
            if (only != null && only.Count > 0) { a.Add("--only"); a.Add(string.Join(",", only)); }
            a.AddRange(more);
            return a;
        }

        void SaveAllForSt()
        {
            try { (Package.GetGlobalService(typeof(EnvDTE.DTE)) as EnvDTE.DTE)?.ExecuteCommand("File.SaveAll"); }
            catch (Exception ex) { Log("ST: save all: " + ex.Message); }
        }

        static string NewTempDir()
        {
            var d = Path.Combine(Path.GetTempPath(), "tcagent-st-" + Guid.NewGuid().ToString("N").Substring(0, 12));
            Directory.CreateDirectory(d);
            return d;
        }

        static void DeleteTemp(string d) { try { if (d != null && Directory.Exists(d)) Directory.Delete(d, true); } catch { } }

        /// <summary>The JSON line of st ... --json (the last line that starts with '{').</summary>
        Dictionary<string, object> JsonLine(string output)
        {
            var line = (output ?? "").Replace("\r", "").Split('\n').LastOrDefault(l => l.TrimStart().StartsWith("{"));
            if (line == null) return null;
            try { return json.Deserialize<Dictionary<string, object>>(line); } catch { return null; }
        }

        static List<Dictionary<string, object>> JArr(Dictionary<string, object> j, string key) =>
            j != null && j.TryGetValue(key, out var v) && v is IEnumerable a && !(v is string) ? a.OfType<Dictionary<string, object>>().ToList() : new List<Dictionary<string, object>>();

        static List<string> Strings(Dictionary<string, object> j, string key) =>
            j != null && j.TryGetValue(key, out var v) && v is IEnumerable a && !(v is string) ? a.OfType<object>().Select(x => x?.ToString()).Where(x => !string.IsNullOrEmpty(x)).ToList() : new List<string>();

        static List<string> Errors(Dictionary<string, object> j) => Strings(j, "errors");
        static List<string> Warnings(Dictionary<string, object> j) => Strings(j, "warnings");
        static string JStr(Dictionary<string, object> d, string k) => d != null && d.TryGetValue(k, out var v) ? v?.ToString() ?? "" : "";

        static string ShortPath(string p)
        {
            if (string.IsNullOrEmpty(p) || p.Length <= 60) return p;
            var parts = p.Split('\\');
            return parts.Length <= 4 ? p : string.Join("\\", parts.Take(2)) + "\\…\\" + string.Join("\\", parts.Skip(parts.Length - 2));
        }

        /// <summary>Success: one line in the status bar of the IDE (and the log).</summary>
        void StStatus(string text)
        {
            Log("ST: " + text);
            try { (Package.GetGlobalService(typeof(EnvDTE.DTE)) as EnvDTE.DTE).StatusBar.Text = text; } catch { }
        }

        /// <summary>An error: a dialog with the message, the error lines and the log behind "Details".</summary>
        void StError(string title, string message, string log, IList<string> lines = null)
        {
            Log("ST error: " + message + (lines != null && lines.Count > 0 ? " | " + string.Join(" | ", lines) : ""));
            var w = KnowledgeControl.Dialog("TcAgent - " + title, 460, fixedSize: false);
            w.Width = 600; w.SizeToContent = SizeToContent.Height; w.MaxHeight = 620;
            var sp = new StackPanel { Margin = new Thickness(14, 10, 14, 12) };
            sp.Children.Add(new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap, FontWeight = FontWeights.SemiBold });
            if (lines != null)
                foreach (var l in lines.Take(20))
                    sp.Children.Add(new TextBlock { Text = "✗ " + l, TextWrapping = TextWrapping.Wrap, Foreground = Brushes.IndianRed, Margin = new Thickness(0, 4, 0, 0) });
            if (!string.IsNullOrWhiteSpace(log))
            {
                var box = new TextBox { Text = log.Trim(), IsReadOnly = true, TextWrapping = TextWrapping.NoWrap, FontFamily = new FontFamily("Consolas"), MaxHeight = 280,
                                        HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
                sp.Children.Add(new Expander { Header = T("Details", "Details"), Content = box, Margin = new Thickness(0, 10, 0, 0) });
            }
            var ok = new Button { Content = "OK", MinWidth = 86, IsDefault = true, IsCancel = true, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
            ok.Click += (s, e) => w.Close();
            sp.Children.Add(ok);
            w.Content = sp;
            w.ShowDialog();
        }

        /// <summary>Runs TcAgent.exe in the background (the import calls back into this IDE) and calls done on the UI thread.</summary>
        void RunTcAgentAsync(List<string> args, Action<int, string> done, string status = null)
        {
            var exe = TcUnitControl.TcAgentExe() ?? throw new Exception(T("TcAgent.exe not found - is TcAgent installed?", "TcAgent.exe nicht gefunden - ist TcAgent installiert?"));
            var line = string.Join(" ", args.Select(Quote));
            Log("ST: TcAgent.exe " + line);
            if (status != null) try { (Package.GetGlobalService(typeof(EnvDTE.DTE)) as EnvDTE.DTE).StatusBar.Text = status; } catch { }
            var german = fmtGerman;
            System.Threading.Tasks.Task.Run(() =>
            {
                int code; string output;
                try
                {
                    var psi = new ProcessStartInfo(exe, line)
                    {
                        UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true,
                        StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
                    };
                    using (var p = Process.Start(psi))
                    {
                        p.StandardInput.Close();
                        var err = p.StandardError.ReadToEndAsync();
                        var o = p.StandardOutput.ReadToEnd();
                        p.WaitForExit(15 * 60_000);
                        code = p.HasExited ? p.ExitCode : -1;
                        output = (o + err.Result).Trim();
                    }
                }
                catch (Exception ex) { code = -1; output = Inner(ex); }
                Log($"ST: exit {code}");
                ui?.BeginInvoke(new Action(() =>
                {
                    fmtGerman = german;
                    try { if (status != null) (Package.GetGlobalService(typeof(EnvDTE.DTE)) as EnvDTE.DTE).StatusBar.Text = ""; } catch { }
                    try { done(code, output); } catch (Exception ex) { Log("ST: " + Inner(ex)); }
                }));
            });
        }

        static string Quote(string a) =>
            a.Length > 0 && a.IndexOfAny(new[] { ' ', '\t', '"', ',' }) < 0 ? a : "\"" + a.TrimEnd('\\').Replace("\"", "\\\"") + "\"";

        static string Tail(string text, int max = 30)
        {
            var lines = (text ?? "").Replace("\r", "").Split('\n').Where(l => l.Trim().Length > 0).ToList();
            return lines.Count <= max ? string.Join("\n", lines) : $"... ({lines.Count - max} more lines)\n" + string.Join("\n", lines.Skip(lines.Count - max));
        }
    }
}

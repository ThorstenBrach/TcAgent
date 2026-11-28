// TcAgentBridge - "Export ST ..." / "Import ST ..." in the context menu of the project tree (Solution Explorer), next to
// TwinCAT's PLCopenXML import/export: plain-text .st files (docs/PLAINTEXT.md) for a PLC project, a folder or objects.
//
//   Export: saves the solution, asks for the text folder (default <solution folder>\st) and runs
//           TcAgent.exe st export --solution <sln> --plc <PLC project> --only <selection> --out <folder>.
//   Import: saves the solution, asks for the text folder, shows what would change (st import --dry-run on the files) and
//           after Yes writes it through this IDE (st import --attach <pid>): Ids kept, only changed parts replaced, new
//           methods/properties/actions and new files below a selected folder created, nothing deleted. Not saved afterwards.
//
// The selection becomes --only (PlainText.Scope): the path of the folder or object relative to the PLC project, found from
// the file of the project item or, if TwinCAT gives none, from the names of the nodes above it up to the PLC project.
// TcAgent.exe runs outside the UI thread: the import calls back into this IDE through COM.
//
// SPDX-License-Identifier: MIT
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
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
        }

        void AddStMenuCommands(OleMenuCommandService mcs)
        {
            foreach (var (id, import) in new[] { (CmdStExport, false), (CmdStImport, true) })
            {
                var cmd = new OleMenuCommand((s, e) =>
                {
                    try { if (import) StImport(); else StExport(); }
                    catch (Exception ex) { Log("ST " + (import ? "import" : "export") + ": " + Inner(ex)); StMessage("TcAgent - ST " + (import ? "import" : "export"), Inner(ex), true); }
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
        void StExport()
        {
            var sel = ResolveStSelection(out var why);
            if (sel == null) { StMessage("TcAgent - Export ST", why, true); return; }
            SaveAllForSt();
            var folder = AskStFolder(sel, "Export ST: folder for the .st files (they go to <folder>\\" + sel.Stem + "\\...)");
            if (folder == null) return;
            var args = StArgs("export", sel, "--out", folder);
            RunTcAgentAsync(args, (code, output) =>
            {
                var target = Path.Combine(folder, sel.Stem, sel.Only.Count == 1 ? sel.Only[0] : "");
                var ok = code == 0;
                var msg = $"{(ok ? "Exported" : "Export failed")}: {sel.Label}\n\n{Tail(output)}" + (ok ? "\n\nOpen the folder?" : "");
                if (ok && StAsk("TcAgent - Export ST", msg))
                {
                    var open = Directory.Exists(target) ? target : File.Exists(target + ".st") ? target + ".st" : Path.Combine(folder, sel.Stem);
                    try { Process.Start("explorer.exe", File.Exists(open) ? "/select,\"" + open + "\"" : "\"" + open + "\""); } catch { }
                }
                else if (!ok) StMessage("TcAgent - Export ST", msg, true);
            });
        }

        void StImport()
        {
            var sel = ResolveStSelection(out var why);
            if (sel == null) { StMessage("TcAgent - Import ST", why, true); return; }
            SaveAllForSt();
            var folder = AskStFolder(sel, "Import ST: folder with the .st files (read from <folder>\\" + sel.Stem + "\\...)");
            if (folder == null) return;
            // 1) the proposal from the files (fast, nothing written)
            RunTcAgentAsync(StArgs("import", sel, "--from", folder, "--dry-run"), (code, output) =>
            {
                if (code != 0) { StMessage("TcAgent - Import ST", "Nothing was imported:\n\n" + Tail(output), true); return; }
                if (output.Contains("nothing to change")) { StMessage("TcAgent - Import ST", $"Nothing to change - {sel.Label} matches the .st files.\n\n{Tail(output, 12)}", false); return; }
                var proposal = string.Join("\n", output.Replace("\r", "").Split('\n')
                                                       .Where(l => l.StartsWith("  ") && !l.Contains("would write") && !l.Contains("not in the text folder (kept)"))
                                                       .Select(l => l.Trim()));
                if (!StAsk("TcAgent - Import ST", $"Import into the open project ({sel.Label})?\n\n{Tail(proposal, 25)}\n\n" +
                                                  "Only these parts are replaced or created, nothing is deleted. The project is not saved afterwards.")) return;
                // 2) through this IDE (the agent's path of tc_plaintext)
                var pid = Process.GetCurrentProcess().Id.ToString();
                RunTcAgentAsync(StArgs("import", sel, "--from", folder, "--attach", pid), (code2, output2) =>
                {
                    var ok = code2 == 0 && !output2.Contains(": ERROR ");
                    StMessage("TcAgent - Import ST", (ok ? "Imported - check the changes, then save and build.\n\n" : "Import finished with errors:\n\n") + Tail(output2), !ok);
                }, "Importing ST ...");
            }, "Reading the .st files ...");
        }

        static List<string> StArgs(string sub, StSelection sel, params string[] more)
        {
            var a = new List<string> { "st", sub, "--solution", sel.Solution, "--plc", sel.Stem };
            if (sel.Only.Count > 0) { a.Add("--only"); a.Add(string.Join(",", sel.Only)); }
            a.AddRange(more);
            return a;
        }

        void SaveAllForSt()
        {
            try { (Package.GetGlobalService(typeof(EnvDTE.DTE)) as EnvDTE.DTE)?.ExecuteCommand("File.SaveAll"); }
            catch (Exception ex) { Log("ST: save all: " + ex.Message); }
        }

        string AskStFolder(StSelection sel, string description)
        {
            var start = lastStFolder != null && Directory.Exists(lastStFolder) ? lastStFolder : Path.Combine(Path.GetDirectoryName(sel.Solution) ?? "", "st");
            using (var dlg = new System.Windows.Forms.FolderBrowserDialog { Description = description, ShowNewFolderButton = true })
            {
                if (Directory.Exists(start)) dlg.SelectedPath = start;
                else if (Directory.Exists(Path.GetDirectoryName(start))) dlg.SelectedPath = Path.GetDirectoryName(start);
                if (dlg.ShowDialog() != System.Windows.Forms.DialogResult.OK || string.IsNullOrEmpty(dlg.SelectedPath)) return null;
                lastStFolder = dlg.SelectedPath.TrimEnd('\\');
                return lastStFolder;
            }
        }

        /// <summary>Runs TcAgent.exe in the background (the import calls back into this IDE) and calls done on the UI thread.</summary>
        void RunTcAgentAsync(List<string> args, Action<int, string> done, string status = null)
        {
            var exe = TcUnitControl.TcAgentExe() ?? throw new Exception("TcAgent.exe not found - is TcAgent installed?");
            var line = string.Join(" ", args.Select(Quote));
            Log("ST: TcAgent.exe " + line);
            if (status != null) try { (Package.GetGlobalService(typeof(EnvDTE.DTE)) as EnvDTE.DTE).StatusBar.Text = status; } catch { }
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
                    try { (Package.GetGlobalService(typeof(EnvDTE.DTE)) as EnvDTE.DTE).StatusBar.Text = ""; } catch { }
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

        static void StMessage(string title, string text, bool warning)
        {
            var owner = System.Windows.Application.Current?.MainWindow;
            var icon = warning ? System.Windows.MessageBoxImage.Warning : System.Windows.MessageBoxImage.Information;
            if (owner != null) System.Windows.MessageBox.Show(owner, text, title, System.Windows.MessageBoxButton.OK, icon);
            else System.Windows.MessageBox.Show(text, title, System.Windows.MessageBoxButton.OK, icon);
        }

        static bool StAsk(string title, string text)
        {
            var owner = System.Windows.Application.Current?.MainWindow;
            var r = owner != null
                ? System.Windows.MessageBox.Show(owner, text, title, System.Windows.MessageBoxButton.YesNo, System.Windows.MessageBoxImage.Question, System.Windows.MessageBoxResult.No)
                : System.Windows.MessageBox.Show(text, title, System.Windows.MessageBoxButton.YesNo, System.Windows.MessageBoxImage.Question, System.Windows.MessageBoxResult.No);
            return r == System.Windows.MessageBoxResult.Yes;
        }
    }
}

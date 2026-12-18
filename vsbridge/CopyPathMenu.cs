// TcAgentBridge - "Copy Path > Readable / Raw (^) / Relative to terminal" in the context menu of the project tree (Solution Explorer), next to
// Export/Import ST in TwinCAT's PLCopenXML group: the same two forms as the breadcrumbs in the chat (#575).
//   Readable  PLC › PlcProject › POUs › FB_Blinker › Reset
//   Raw (^)   TIPC^PlcProject^PlcProject Project^POUs^FB_Blinker^Reset   (what the agent and the tc_* tools take)
//   Relative  {0}^{0}^{2}   (below an I/O terminal or box only: the positions counted from 0 from the terminal on)
// The path is built from the names of the nodes (TreePaths.FromExplorer). Several selected nodes: one path per line.
// PLC nodes: in TwinCAT's PLCopenXML group; I/O, Motion, System (tasks, TcCOM objects) and C++: a group of our own in the context
// menus of the TwinCAT XAE Base package (TcAgentBridge.vsct, #595).
//
// SPDX-License-Identifier: MIT
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Windows;
using Microsoft.VisualStudio.Shell;
using TcAgent;

namespace TcAgentBridge
{
    public sealed partial class BridgePackage
    {
        const int CmdCopyPathReadable = 0x011A, CmdCopyPathRaw = 0x011B, CmdCopyPathRelative = 0x011D;

        void AddCopyPathCommands(OleMenuCommandService mcs)
        {
            foreach (var id in new[] { CmdCopyPathReadable, CmdCopyPathRaw, CmdCopyPathRelative })
            {
                var cmd = new OleMenuCommand((s, e) =>
                {
                    try { CopySelectedPaths(id); }
                    catch (Exception ex) { Log("Copy path: " + ex); SetStatus("TcAgent: the path could not be copied - " + Inner(ex)); }
                }, new System.ComponentModel.Design.CommandID(CommandSet, id));
                if (id == CmdCopyPathRelative)
                    cmd.BeforeQueryStatus += (s, e) =>
                    {
                        try { cmd.Visible = cmd.Enabled = SelectedPaths().Any(x => TreePaths.RelativeBase(x.Path, ItemTypeOf(x.Project)) > 0); }
                        catch (Exception ex) { cmd.Visible = cmd.Enabled = false; Log("Copy path (relative): " + ex.Message); }
                    };
                mcs.AddCommand(cmd);
            }
        }

        /// <summary>The raw paths of the selected nodes and the project each one is in.</summary>
        static List<(string Path, EnvDTE.Project Project)> SelectedPaths()
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            var dte = Package.GetGlobalService(typeof(EnvDTE.DTE)) as EnvDTE80.DTE2;
            var paths = new List<(string, EnvDTE.Project)>();
            if (dte?.ToolWindows.SolutionExplorer.SelectedItems is Array items)
                foreach (var o in items)
                    if (o is EnvDTE.UIHierarchyItem it && TreePaths.FromExplorer(NodeNames(it)) is string p)
                        paths.Add((p, ProjectOf(it)));
            return paths;
        }

        static EnvDTE.Project ProjectOf(EnvDTE.UIHierarchyItem it)
        {
            var cur = it;
            for (int guard = 0; cur != null && guard < 40; guard++)
            {
                try { if (cur.Object is EnvDTE.Project p) return p; } catch { }
                try { cur = cur.Collection?.Parent as EnvDTE.UIHierarchyItem; } catch { cur = null; }
            }
            return null;
        }

        // the TwinCAT project is the system manager (ITcSysManager); a path that does not exist throws
        static object TreeItem(EnvDTE.Project project, string path)
        {
            try { return project == null ? null : Com(project.Object, "LookupTreeItem", BindingFlags.InvokeMethod, path); } catch { return null; }
        }

        static object Com(object o, string member, BindingFlags how, params object[] args) => o.GetType().InvokeMember(member, how, null, o, args);

        static Func<string, int?> ItemTypeOf(EnvDTE.Project project) => path =>
        {
            var it = TreeItem(project, path);
            return it == null ? (int?)null : Convert.ToInt32(Com(it, "ItemType", BindingFlags.GetProperty));
        };

        static Func<string, IEnumerable<string>> ChildNames(EnvDTE.Project project) => path =>
        {
            var names = new List<string>();
            var it = TreeItem(project, path);
            if (it == null) return names;
            for (int i = 1, n = Convert.ToInt32(Com(it, "ChildCount", BindingFlags.GetProperty)); i <= n; i++)      // 1-based
                names.Add(Com(Com(it, "Child", BindingFlags.GetProperty, i), "Name", BindingFlags.GetProperty) as string);
            return names;
        };

        void CopySelectedPaths(int id)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            var paths = SelectedPaths().Select(x => id == CmdCopyPathRaw ? x.Path
                                                  : id == CmdCopyPathReadable ? TreePaths.Readable(x.Path)
                                                  : TreePaths.Relative(x.Path, ItemTypeOf(x.Project), ChildNames(x.Project)))
                                       .Where(p => p != null).ToList();
            if (paths.Count == 0) { SetStatus("TcAgent: no tree path for this node."); return; }
            var text = string.Join(Environment.NewLine, paths);
            Clipboard.SetText(text);
            SetStatus(paths.Count == 1 ? "TcAgent: path copied - " + text : $"TcAgent: {paths.Count} paths copied.");
        }

        /// <summary>The names of the nodes from the solution down to this node.</summary>
        static List<string> NodeNames(EnvDTE.UIHierarchyItem it)
        {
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
            return names;
        }
    }
}

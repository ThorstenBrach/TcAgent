// TcAgentBridge - "Copy Path > Readable / Raw (^)" in the context menu of the project tree (Solution Explorer), next to
// Export/Import ST in TwinCAT's PLCopenXML group: the same two forms as the breadcrumbs in the chat (#575).
//   Readable  PLC › PlcProject › POUs › FB_Blinker › Reset
//   Raw (^)   TIPC^PlcProject^PlcProject Project^POUs^FB_Blinker^Reset   (what the agent and the tc_* tools take)
// The path is built from the names of the nodes (TreePaths.FromExplorer). Several selected nodes: one path per line.
// PLC nodes: in TwinCAT's PLCopenXML group; I/O, Motion, System (tasks, TcCOM objects) and C++: a group of our own in the context
// menus of the TwinCAT XAE Base package (TcAgentBridge.vsct, #595).
//
// SPDX-License-Identifier: MIT
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using Microsoft.VisualStudio.Shell;
using TcAgent;

namespace TcAgentBridge
{
    public sealed partial class BridgePackage
    {
        const int CmdCopyPathReadable = 0x011A, CmdCopyPathRaw = 0x011B;

        void AddCopyPathCommands(OleMenuCommandService mcs)
        {
            foreach (var (id, raw) in new[] { (CmdCopyPathReadable, false), (CmdCopyPathRaw, true) })
            {
                var cmd = new OleMenuCommand((s, e) =>
                {
                    try { CopySelectedPaths(raw); }
                    catch (Exception ex) { Log("Copy path: " + ex); SetStatus("TcAgent: the path could not be copied - " + Inner(ex)); }
                }, new System.ComponentModel.Design.CommandID(CommandSet, id));
                mcs.AddCommand(cmd);
            }
        }

        void CopySelectedPaths(bool raw)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            var dte = Package.GetGlobalService(typeof(EnvDTE.DTE)) as EnvDTE80.DTE2;
            var paths = new List<string>();
            if (dte?.ToolWindows.SolutionExplorer.SelectedItems is Array items)
                foreach (var o in items)
                    if (o is EnvDTE.UIHierarchyItem it && TreePaths.FromExplorer(NodeNames(it)) is string p)
                        paths.Add(raw ? p : TreePaths.Readable(p));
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

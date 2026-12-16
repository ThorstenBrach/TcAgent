// Loads the program of a PLC into the runtime through the IDE (login + download), leaves it in Stop and logs out again.
// Used after an activation when the boot project autostart is off: the runtime then starts no program and the PLC port
// stays Invalid. TcAgent never switches the autostart itself - the user decides (TcAgent-internal#557, #571).
//
// SPDX-License-Identifier: MIT
namespace TcAgent;

public static class PlcLoader
{
    const string Login = "<TreeItem><IECProjectDef><OnlineSettings><Commands><LoginCmd>true</LoginCmd></Commands></OnlineSettings></IECProjectDef></TreeItem>";
    const string Logout = "<TreeItem><IECProjectDef><OnlineSettings><Commands><LogoutCmd>true</LogoutCmd></Commands></OnlineSettings></IECProjectDef></TreeItem>";

    /// <summary>Online commands of the IDE (login, download) go to the ACTIVE PLC project - the one selected in the Solution
    /// Explorer / the PLC toolbar - not to the item they are written to. Selects the node "&lt;Plc&gt; Project" of plcProjectPath so
    /// the command reaches the right PLC (TcAgent-internal#557). Call on the STA thread. Returns false when not found.</summary>
    public static bool MakeActive(TwinCatSession tc, string plcProjectPath)
    {
        try
        {
            var name = plcProjectPath[(plcProjectPath.LastIndexOf('^') + 1)..];
            var plcName = plcProjectPath.Split('^').ElementAtOrDefault(1) ?? "";
            var sol = tc.RequireDte().ToolWindows.SolutionExplorer;
            EnvDTE.UIHierarchyItem Find(EnvDTE.UIHierarchyItems items, int depth)
            {
                foreach (EnvDTE.UIHierarchyItem x in items)
                {
                    string n; try { n = x.Name ?? ""; } catch { continue; }
                    if (string.Equals(n, name, StringComparison.OrdinalIgnoreCase)) return x;
                    if (depth >= 4) continue;
                    // only descend where the PLC can be: solution, TwinCAT project, "PLC", the PLC itself
                    if (depth >= 2 && !n.Equals("PLC", StringComparison.OrdinalIgnoreCase) && !n.Equals(plcName, StringComparison.OrdinalIgnoreCase)) continue;
                    bool was = false;
                    try { was = x.UIHierarchyItems.Expanded; if (!was) x.UIHierarchyItems.Expanded = true; } catch { continue; }
                    var hit = Find(x.UIHierarchyItems, depth + 1);
                    if (hit != null) return hit;
                    if (!was) try { x.UIHierarchyItems.Expanded = false; } catch { }
                }
                return null;
            }
            var node = Find(sol.UIHierarchyItems, 0);
            if (node == null) return false;
            node.Select(EnvDTE.vsUISelectionType.vsUISelectionTypeSelect);
            return true;
        }
        catch (Exception ex) { Log.Info("active PLC project not selected: " + ex.Message); return false; }
    }

    /// <summary>Selects the PLC as active PLC project, logs in (the IDE's question whether to create and download the
    /// application is answered Yes), waits up to waitSeconds until state() says Stop or Run, logs out. Not on the STA thread.
    /// Returns the last state; throws when the login itself fails.</summary>
    public static string LoadAndStop(TwinCatSession tc, string plcProjectPath, Func<string> state, int waitSeconds = 30)
    {
        var answered = new List<string>();
        int pid = tc.IdePid();
        using var guard = new System.Threading.Timer(_ =>
        {
            try
            {
                foreach (var d in IdeDialogs.Find(pid))
                    if (ToolReports.IsDownloadQuestion(d.Title, d.Text) && IdeDialogs.Click(d, "Yes", "Ja"))
                        lock (answered) answered.Add(d.ToString());
            }
            catch { }
        }, null, pid > 0 ? 500 : System.Threading.Timeout.Infinite, 500);
        tc.Sta.Run(() => { MakeActive(tc, plcProjectPath); ((dynamic)tc.Item(plcProjectPath)).ConsumeXml(Login); return 0; }, 120_000);
        var end = DateTime.Now.AddSeconds(waitSeconds);
        var s = state();
        while (s is not ("Stop" or "Run") && DateTime.Now < end) { Thread.Sleep(500); s = state(); }
        try { tc.Sta.Run(() => { ((dynamic)tc.Item(plcProjectPath)).ConsumeXml(Logout); return 0; }); } catch { }
        if (answered.Count > 0) Log.Info($"load {plcProjectPath}: answered Yes to " + string.Join("; ", answered));
        return s;
    }
}

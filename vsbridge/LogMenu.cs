// TcAgentBridge - Tools > TcAgent logs: open TcAgent's log files from the IDE (TcAgentBridge.vsct, ids 0x0110..0x0115).
// The same four entries are in the "..." menu of the TcAgent Chat (Logs, ChatView.cs: OpenLog).
//
//   Open TcAgent log (today)  newest %LOCALAPPDATA%\TcAgent\logs\tcagent-<date>.log (server: every tool call, pid and client)
//   Open bridge log           %LOCALAPPDATA%\TcAgent\bridge\bridge.log (this extension, all IDEs: "HH:mm:ss.fff [pid] ...")
//   Open IDE exits            %LOCALAPPDATA%\TcAgent\logs\ide-exits.jsonl (one line per end of an attached IDE)
//   Open log folder           Explorer on %LOCALAPPDATA%\TcAgent\logs
//
// Other processes append to these files all the time; the live file in an editor would bring "changed outside the editor -
// reload?" prompts. So the entries open a read-only snapshot copy in %TEMP%\TcAgent-logs ("<name> (snapshot HH-mm-ss).<ext>")
// with the caret at the end, where the newest lines are. Using the entry again opens a fresh snapshot. A missing file gives a
// short message and the folder opens instead. Packaged clients (Store apps) may write their own copy of the logs below
// %LOCALAPPDATA%\Packages\<package>\LocalCache\Local\TcAgent: a newer log there is only mentioned, never merged.
//
// SPDX-License-Identifier: MIT
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.Shell;

namespace TcAgentBridge
{
    public sealed partial class BridgePackage
    {
        const int CmdLogToday = 0x0112, CmdLogBridge = 0x0113, CmdLogIdeExits = 0x0114, CmdLogFolder = 0x0115;

        static string TcAgentData => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TcAgent");
        static string LogsFolder => Path.Combine(TcAgentData, "logs");

        void AddLogMenuCommands(OleMenuCommandService mcs)
        {
            void Add(int id, string what, Action act) =>
                mcs.AddCommand(new System.ComponentModel.Design.MenuCommand((s, e) =>
                {
                    try { fmtGerman = UiGerman(); act(); }
                    catch (Exception ex) { Log("Logs menu (" + what + "): " + Inner(ex)); }
                }, new System.ComponentModel.Design.CommandID(CommandSet, id)));

            Add(CmdLogToday, "TcAgent log", () => OpenLogEntry(LogEntry.Today));
            Add(CmdLogBridge, "bridge log", () => OpenLogEntry(LogEntry.Bridge));
            Add(CmdLogIdeExits, "IDE exits", () => OpenLogEntry(LogEntry.IdeExits));
            Add(CmdLogFolder, "log folder", () => OpenLogEntry(LogEntry.Folder));
        }

        internal enum LogEntry { Today, Bridge, IdeExits, Folder }

        void OpenLogEntry(LogEntry entry)
        {
            switch (entry)
            {
                case LogEntry.Today: OpenLogSnapshot(NewestServerLog(LogsFolder) ?? Path.Combine(LogsFolder, $"tcagent-{DateTime.Now:yyyyMMdd}.log"), true); break;
                case LogEntry.Bridge: OpenLogSnapshot(Path.Combine(TcAgentData, "bridge", "bridge.log"), false); break;
                case LogEntry.IdeExits: OpenLogSnapshot(Path.Combine(LogsFolder, "ide-exits.jsonl"), false); break;
                default: Log("Logs menu: open folder " + LogsFolder); OpenFolder(LogsFolder); break;
            }
        }

        /// <summary>A log entry from the "..." menu of the TcAgent Chat - the same as Tools > TcAgent logs.</summary>
        internal void OpenLog(LogEntry entry)
        {
            try { fmtGerman = UiGerman(); OpenLogEntry(entry); }
            catch (Exception ex) { Log("Logs menu (chat, " + entry + "): " + Inner(ex)); }
        }

        /// <summary>The newest daily server log (tcagent-*.log, not the set-aside .old) in a folder, or null.</summary>
        static string NewestServerLog(string folder)
        {
            try
            {
                if (!Directory.Exists(folder)) return null;
                return new DirectoryInfo(folder).GetFiles("tcagent-*.log")
                    .Where(f => f.Name.EndsWith(".log", StringComparison.OrdinalIgnoreCase))
                    .OrderByDescending(f => f.LastWriteTimeUtc).FirstOrDefault()?.FullName;
            }
            catch { return null; }
        }

        /// <summary>The newest server log that a packaged client (Store app) wrote into its private copy of %LOCALAPPDATA%, or null.</summary>
        static FileInfo NewestPackagedServerLog()
        {
            try
            {
                var packages = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Packages");
                if (!Directory.Exists(packages)) return null;
                return Directory.GetDirectories(packages)
                    .Select(p => Path.Combine(p, "LocalCache", "Local", "TcAgent", "logs"))
                    .Where(Directory.Exists)
                    .Select(NewestServerLog).Where(f => f != null).Select(f => new FileInfo(f))
                    .OrderByDescending(f => f.LastWriteTimeUtc).FirstOrDefault();
            }
            catch { return null; }
        }

        void OpenLogSnapshot(string file, bool serverLog)
        {
            var packaged = serverLog ? NewestPackagedServerLog() : null;
            // only worth a word when this folder has no log of today and the package copy is newer
            bool today = Path.GetFileName(file).Equals($"tcagent-{DateTime.Now:yyyyMMdd}.log", StringComparison.OrdinalIgnoreCase) && File.Exists(file);
            bool packagedNewer = packaged != null && !today && (!File.Exists(file) || packaged.LastWriteTimeUtc > File.GetLastWriteTimeUtc(file));
            string packagedNote = packagedNewer
                ? "\n\n" + T($"A packaged client (Store app) wrote a newer TcAgent log into its own copy of the folder:\n{packaged.FullName}",
                             $"Ein paketierter Client (Store-App) hat ein neueres TcAgent-Log in seine eigene Kopie des Ordners geschrieben:\n{packaged.FullName}")
                : "";

            if (!File.Exists(file))
            {
                Log("Logs menu: no file " + file + (packagedNewer ? " (newer packaged log: " + packaged.FullName + ")" : ""));
                FormatMessage(T("No TcAgent log yet: ", "Noch kein TcAgent-Log: ") + file + packagedNote, false);
                OpenFolder(Path.GetDirectoryName(file));
                return;
            }

            var snapshot = SnapshotCopy(file);
            var dte = Package.GetGlobalService(typeof(EnvDTE.DTE)) as EnvDTE.DTE;
            var window = dte.ItemOperations.OpenFile(snapshot);
            try { ((window?.Document ?? dte.ActiveDocument)?.Selection as EnvDTE.TextSelection)?.EndOfDocument(); } catch { }
            string status = T($"Read-only snapshot of {file} at {DateTime.Now:HH:mm:ss} - choose the entry again to refresh",
                              $"Schreibgeschützte Momentaufnahme von {file} um {DateTime.Now:HH:mm:ss} - Eintrag erneut wählen zum Aktualisieren");
            try { dte.StatusBar.Text = status; } catch { }
            Log("Logs menu: opened snapshot " + snapshot + " of " + file + (packagedNewer ? " (newer packaged log: " + packaged.FullName + ")" : ""));
            if (packagedNewer) FormatMessage(T("Opened: ", "Geöffnet: ") + file + packagedNote, false);
        }

        /// <summary>Copies a file that other processes write into %TEMP%\TcAgent-logs as "name (snapshot HH-mm-ss).ext", read-only.</summary>
        static string SnapshotCopy(string file)
        {
            var folder = Path.Combine(Path.GetTempPath(), "TcAgent-logs");
            Directory.CreateDirectory(folder);
            // snapshots of earlier days are not needed any more
            foreach (var old in new DirectoryInfo(folder).GetFiles().Where(f => f.LastWriteTime < DateTime.Now.AddDays(-1)))
                try { old.IsReadOnly = false; old.Delete(); } catch { }

            var target = Path.Combine(folder, $"{Path.GetFileNameWithoutExtension(file)} (snapshot {DateTime.Now:HH-mm-ss}){Path.GetExtension(file)}");
            if (File.Exists(target)) { var fi = new FileInfo(target) { IsReadOnly = false }; fi.Delete(); }
            using (var src = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var dst = new FileStream(target, FileMode.CreateNew, FileAccess.Write))
                src.CopyTo(dst);
            new FileInfo(target).IsReadOnly = true;
            return target;
        }

        /// <summary>Explorer on a folder; the nearest existing parent when the folder does not exist yet.</summary>
        static void OpenFolder(string folder)
        {
            while (!string.IsNullOrEmpty(folder) && !Directory.Exists(folder)) folder = Path.GetDirectoryName(folder);
            if (string.IsNullOrEmpty(folder)) return;
            Process.Start(new ProcessStartInfo(SystemPrograms.Explorer, "\"" + folder + "\"") { UseShellExecute = false });
        }
    }
}

// Full paths of the Windows programs the extension starts. A bare name would also be looked up in the current directory of the
// IDE, and that is often the folder of the open solution.
//
// SPDX-License-Identifier: MIT
using System;
using System.IO;

namespace TcAgentBridge
{
    static class SystemPrograms
    {
        public static string Explorer => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
        public static string Notepad => Path.Combine(Environment.SystemDirectory, "notepad.exe");
        public static string TaskKill => Path.Combine(Environment.SystemDirectory, "taskkill.exe");
        public static string PowerShell => Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe");
    }
}

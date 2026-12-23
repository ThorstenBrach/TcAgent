// Which IDE a session may (re)connect to (#421). Once a session was connected - by tc_attach, tc_open, tc_new_solution
// or automatically - it stays bound to that target: when the IDE is gone, calls fail with a clear error instead of
// continuing silently in another open IDE (a tc_save there would save a solution the user did not want saved). Only a
// session that was never connected picks "the only open IDE" on its own, and it says so in the answer.
//
// SPDX-License-Identifier: MIT
namespace TcAgent;

public static class AttachRules
{
    /// <summary>The bound target among the running instances: the same process if it still runs, otherwise the same solution
    /// (an IDE the user restarted). A part of a path (tc_attach solution=...) must match exactly one instance. -1 = gone.</summary>
    public static int FindBound(IReadOnlyList<(int Pid, string Solution)> instances, int boundPid, string boundSolution)
    {
        if (boundPid > 0)
            for (int i = 0; i < instances.Count; i++)
                if (instances[i].Pid == boundPid &&
                    (string.IsNullOrEmpty(boundSolution) || SameSolution(instances[i].Solution, boundSolution) || !IsFullPath(boundSolution)))
                    return i;
        if (string.IsNullOrEmpty(boundSolution)) return -1;
        var hits = new List<int>();
        for (int i = 0; i < instances.Count; i++)
        {
            var s = instances[i].Solution ?? "";
            if (IsFullPath(boundSolution) ? SameSolution(s, boundSolution) : s.IndexOf(boundSolution, StringComparison.OrdinalIgnoreCase) >= 0) hits.Add(i);
        }
        return hits.Count == 1 ? hits[0] : -1;
    }

    static bool IsFullPath(string s) => !string.IsNullOrEmpty(s) && s.EndsWith(".sln", StringComparison.OrdinalIgnoreCase) && Path.IsPathRooted(s);

    static bool SameSolution(string a, string b)
    {
        if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b)) return false;
        try { return string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase); }
        catch { return string.Equals(a, b, StringComparison.OrdinalIgnoreCase); }
    }

    /// <summary>expectSolution of a write/save call: the full path of the .sln, its file name (with or without .sln) or the
    /// folder of the solution.</summary>
    public static bool SolutionMatches(string current, string expected)
    {
        if (string.IsNullOrWhiteSpace(expected)) return true;
        if (string.IsNullOrEmpty(current)) return false;
        expected = expected.Trim().Trim('"');
        if (SameSolution(current, expected)) return true;
        var name = Path.GetFileNameWithoutExtension(current);
        if (expected.IndexOfAny(new[] { '\\', '/' }) < 0)
            return string.Equals(expected, name, StringComparison.OrdinalIgnoreCase) || string.Equals(expected, Path.GetFileName(current), StringComparison.OrdinalIgnoreCase);
        try
        {
            var dir = Path.GetFullPath(expected).TrimEnd('\\', '/');
            return string.Equals(dir, Path.GetDirectoryName(Path.GetFullPath(current)), StringComparison.OrdinalIgnoreCase);
        }
        catch { return false; }
    }

    /// <summary>The IDE a question to the user belongs to (TcAgent#10). Attached: that IDE. Not attached yet - a chat backend
    /// that starts a new process per question calls a tool with an explicit target first - the IDE whose TcAgent Chat started
    /// this process (TCAGENT_VS_PID), otherwise the nearest parent process with a TcAgent extension. 0 = none known.</summary>
    public static int QuestionIde(int attachedPid, string chatIdePid, IEnumerable<int> parents, ICollection<int> bridges)
    {
        if (attachedPid > 0) return attachedPid;
        if (int.TryParse(chatIdePid, out var pid) && pid > 0) return pid;
        return parents.FirstOrDefault(bridges.Contains);
    }

    public static string Target(int pid, string solution) =>
        (string.IsNullOrEmpty(solution) ? "" : solution) + (pid > 0 ? (string.IsNullOrEmpty(solution) ? "" : ", ") + "pid " + pid : "");

    /// <summary>The error of every call while the bound IDE is gone.</summary>
    public static string GoneMessage(int pid, string solution, IReadOnlyList<(int Pid, string Solution)> instances) =>
        $"The attached IDE is no longer running ({Target(pid, solution)}). TcAgent does not switch to another IDE on its own - " +
        "nothing was done. Tell the user; to work in another IDE call tc_attach with its pid or solution" +
        (instances.Count == 0 ? " (no IDE is running now)." :
            ". Running now:\n" + string.Join("\n", instances.Select(i => $"  pid={i.Pid}  {(string.IsNullOrEmpty(i.Solution) ? "(no solution)" : i.Solution)}")));

    /// <summary>Added once to the answer of the call that connected automatically.</summary>
    public static string AutoNote(int pid, string solution) =>
        $"\n\n(TcAgent connected automatically to {(string.IsNullOrEmpty(solution) ? "an IDE without a solution" : solution)} (pid {pid}) - " +
        "the only open IDE. This session stays with it; tc_attach chooses another one.)";
}

// Libraries shipped with TcAgent (TcUnit, the PLC library TcAgent): the calls into TwinCAT (library manager) - see
// TcUnitInstall.cs for what and when.
//
// SPDX-License-Identifier: MIT
using TCatSysManagerLib;

namespace TcAgent;

public static partial class TcUnitInstall
{
    /// <summary>Installs TcUnit if needed and (addReference) adds the reference to the PLC project. Call on the STA thread.</summary>
    public static string Ensure(ITcSmTreeItem plc, bool addReference, Func<object, string> describe, string libraryFile = null) =>
        EnsureLibrary(plc, LibraryName, Vendor, BundleRoot, addReference, describe, libraryFile,
                      "tc_library action=ensure_tcunit or action=add name=TcUnit", "install TcUnit with tc_library action=install path=<TcUnit.library>");

    /// <summary>Installs the PLC library TcAgent if it is missing or older than the shipped one and (addReference) adds the
    /// reference. Call on the STA thread - only after the user agreed (the caller asks).</summary>
    public static string EnsureTcAgent(ITcSmTreeItem plc, bool addReference, Func<object, string> describe, string libraryFile = null) =>
        EnsureLibrary(plc, TcAgentLibraryName, TcAgentVendor, TcAgentBundleRoot, addReference, describe, libraryFile,
                      "tc_library action=ensure_tcagent reference=true", "the TcAgent installation is incomplete - reinstall TcAgent or pass path=<TcAgent.library>");

    static string EnsureLibrary(ITcSmTreeItem plc, string name, string vendor, string root, bool addReference, Func<object, string> describe, string libraryFile,
                                string howToReference, string whenMissing)
    {
        var lm = TwinCatSession.Children(plc).FirstOrDefault(c => c is ITcPlcLibraryManager)
                 ?? throw new Exception($"PLC project {plc.Name} has no library manager (References)");
        var o = new System.Text.StringBuilder();

        (Version Version, string File) bundle;
        if (libraryFile != null)
        {
            var f = Path.GetFullPath(libraryFile);
            if (!File.Exists(f)) throw new Exception("library file not found: " + f);
            bundle = (ParseVersion(Path.GetFileName(Path.GetDirectoryName(f))) ?? new Version(0, 0, 0, 0), f);
        }
        else bundle = Bundled(root) ?? throw new Exception($"no shipped {name} library found under {root} - {whenMissing}");

        List<(string Version, string Vendor)> Installed()
        {
            var list = new List<(string, string)>();
            foreach (object r in (System.Collections.IEnumerable)ComCall.Invoke(lm, "ScanLibraries"))
            {
                string n = Prop(r, "Name");
                if (!string.Equals(n, name, StringComparison.OrdinalIgnoreCase)) continue;
                list.Add((Prop(r, "Version"), Prop(r, "Distributor")));
            }
            return list;
        }

        var installed = Installed();
        var shown = installed.Count == 0 ? "none" : string.Join(", ", installed.Select(i => i.Version));
        // a library file of unknown version (libraryFile outside a version folder) is installed only when the library is missing
        var install = bundle.Version == new Version(0, 0, 0, 0) ? installed.Count == 0 : NeedsInstall(installed.Select(i => i.Version), bundle.Version);
        if (install)
        {
            ComCall.Invoke(lm, "InstallLibrary", "System", bundle.File, false);
            installed = Installed();
            if (installed.Count == 0) throw new Exception($"InstallLibrary reported no error, but {name} is still not in the library repositories ({bundle.File})");
            o.AppendLine($"{name} installed: {bundle.Version.ToString(3)} from {bundle.File} (installed before: {shown})");
        }
        else o.AppendLine($"{name} already installed: {shown} (shipped: {bundle.Version.ToString(3)}) - nothing installed");

        var refs = new List<string>();
        foreach (object r in (System.Collections.IEnumerable)ComCall.Get(lm, "References")) refs.Add(describe(r));
        if (IsReferenced(refs, name))
            o.AppendLine($"Reference in {plc.Name}: {refs.First(r => IsReferenced(new[] { r }, name))}");
        else if (addReference)
        {
            var v = installed.Select(i => i.Vendor).FirstOrDefault(x => !string.IsNullOrEmpty(x)) ?? vendor;
            ComCall.Invoke(lm, "AddLibrary", name, "*", v);
            o.AppendLine($"Reference added to {plc.Name}: {name}, * ({v}) - save the project (tc_save) to keep it");
        }
        else o.AppendLine($"No {name} reference in {plc.Name} - add it when the project needs it ({howToReference})");
        return o.ToString().TrimEnd();
    }

    static string Prop(object o, string p)
    {
        try { return Convert.ToString(ComCall.Get(o, p), System.Globalization.CultureInfo.InvariantCulture); } catch { }
        try { return Convert.ToString(o.GetType().InvokeMember(p, System.Reflection.BindingFlags.GetProperty, null, o, null), System.Globalization.CultureInfo.InvariantCulture); } catch { }
        return null;
    }
}

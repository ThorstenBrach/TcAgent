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

        (Version Version, string File)? bundle;
        if (libraryFile != null)
        {
            var f = Path.GetFullPath(libraryFile);
            if (!File.Exists(f)) throw new Exception("library file not found: " + f);
            bundle = (ParseVersion(Path.GetFileName(Path.GetDirectoryName(f))) ?? new Version(0, 0, 0, 0), f);
        }
        else bundle = Bundled(root);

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
        switch (Decide(bundle?.Version, installed.Select(i => i.Version)))
        {
            case EnsureStep.Missing:
                throw new Exception($"no shipped {name} library found under {root} and none installed in the library repositories - {whenMissing}");
            case EnsureStep.UseInstalled when bundle == null:
                // the shipped file is missing (incomplete installation): the installed library is enough (TcAgent-internal#565)
                o.AppendLine($"No shipped {name} library under {root} - using the installed {name} {Newest(installed.Select(i => i.Version))} (installed: {shown})");
                break;
            case EnsureStep.Install:
                ComCall.Invoke(lm, "InstallLibrary", "System", bundle.Value.File, false);
                installed = Installed();
                if (installed.Count == 0) throw new Exception($"InstallLibrary reported no error, but {name} is still not in the library repositories ({bundle.Value.File})");
                o.AppendLine($"{name} installed: {bundle.Value.Version.ToString(3)} from {bundle.Value.File} (installed before: {shown})");
                break;
            default:
                o.AppendLine($"{name} already installed: {shown} (shipped: {bundle.Value.Version.ToString(3)}) - nothing installed");
                break;
        }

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

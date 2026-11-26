// Package identity of this process: a TcAgent started by an MSIX-packaged client (a desktop app from the Store, e.g. an
// AI desktop client) inherits the package of that client. Windows then redirects new files under %LOCALAPPDATA% into
// %LOCALAPPDATA%\Packages\<family>\LocalCache\Local and shows that private copy first when the process opens a file -
// the audit log, lessons, modules.json ... the IDE and the other clients do not see what this process writes there.
//
// SPDX-License-Identifier: MIT
using System.Runtime.InteropServices;
using System.Text;

namespace TcAgent;

public static class PackageIdentity
{
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    static extern int GetCurrentPackageFullName(ref int packageFullNameLength, StringBuilder packageFullName);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    static extern int GetCurrentPackageFamilyName(ref int packageFamilyNameLength, StringBuilder packageFamilyName);

    const int AppModelErrorNoPackage = 15700, ErrorInsufficientBuffer = 122;

    /// <summary>For the tests: pretend a package family (null = ask Windows).</summary>
    public static string FamilyOverride;

    static string Ask(bool family)
    {
        if (!OperatingSystem.IsWindows()) return null;
        try
        {
            int len = 0;
            var rc = family ? GetCurrentPackageFamilyName(ref len, null) : GetCurrentPackageFullName(ref len, null);
            if (rc == AppModelErrorNoPackage || rc != ErrorInsufficientBuffer || len <= 0) return null;
            var sb = new StringBuilder(len);
            rc = family ? GetCurrentPackageFamilyName(ref len, sb) : GetCurrentPackageFullName(ref len, sb);
            return rc == 0 ? sb.ToString() : null;
        }
        catch { return null; }          // older Windows without the API: never packaged
    }

    static readonly Lazy<string> fullName = new(() => Ask(false));
    static readonly Lazy<string> familyName = new(() => Ask(true));

    /// <summary>Full name of the package this process runs in (GetCurrentPackageFullName), null when it runs outside of one.</summary>
    public static string FullName => FamilyOverride ?? fullName.Value;

    /// <summary>Family name (the folder name under %LOCALAPPDATA%\Packages), null outside of a package.</summary>
    public static string FamilyName => FamilyOverride ?? familyName.Value;

    public static bool IsPackaged => FamilyName != null;

    /// <summary>The private copy Windows redirects %LOCALAPPDATA%\TcAgent of this package to.</summary>
    public static string RedirectedRoot(string localAppData, string family) =>
        Path.Combine(localAppData, "Packages", family, "LocalCache", "Local", "TcAgent");
}

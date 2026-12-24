// The text parts of a PLC object. Every access to declaration or implementation goes through these two: Get/Set of an interface
// property offer both interfaces, but already reading their text hung the IDE until it ended (TwinCAT 4026, TcAgent-internal#630).
// SPDX-License-Identifier: MIT
using TCatSysManagerLib;

namespace TcAgent;

static class PlcParts
{
    /// <summary>Get/Set below an interface property (item type 654/655).</summary>
    public static bool IsInterfaceAccessor(this ITcSmTreeItem item)
    {
        try { return item != null && PlcCreateInfo.IsInterfaceAccessor(item.ItemType); } catch { return false; }
    }

    /// <summary>The declaration part, null when the object has none (or none that may be read).</summary>
    public static ITcPlcDeclaration DeclPart(this ITcSmTreeItem item) => item is ITcPlcDeclaration d && !item.IsInterfaceAccessor() ? d : null;

    /// <summary>The implementation part, null when the object has none (or none that may be read).</summary>
    public static ITcPlcImplementation ImplPart(this ITcSmTreeItem item) => item is ITcPlcImplementation i && !item.IsInterfaceAccessor() ? i : null;
}

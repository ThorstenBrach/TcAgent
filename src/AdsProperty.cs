// Properties over ADS (internal#689). A PLC property is code, not memory: the symbol loader reads at the index group/offset
// of the symbol, which for a property means nothing - it gave TRUE or a large number instead of the value. So a property,
// and what lies below one, is neither read nor written there; the IDE has the real value, it calls the Get for its watch list.
// Pure logic (no ADS), so the unit tests link this file.
//
// SPDX-License-Identifier: MIT
namespace TcAgent;

public static class AdsProperty
{
    /// <summary>The property of a path that has no value over ADS, null when there is none. chain: the symbol and everything above it.
    /// With monitoring 'variable' TwinCAT keeps the value in a variable of its own: this one is read as before.</summary>
    public static string In(IEnumerable<(string Path, bool IsProperty, string Monitoring)> chain) =>
        chain.FirstOrDefault(x => x.IsProperty && !string.Equals(x.Monitoring?.Trim().Trim('\''), "variable", StringComparison.OrdinalIgnoreCase)).Path;

    public static string Short(string property) => $"{property} is a property - no reliable value over ADS";

    public static string NotRead(string property) =>
        $"NOT read: {property} is a property. A property is code, not memory, so ADS returns a wrong value for it. " +
        "The IDE shows the right one when the property has {attribute 'monitoring' := 'call'}: tc_watch action=add, then action=list, with the IDE logged in to the PLC. " +
        "Or read the variable behind it.";

    public static string NotWritten(string property) =>
        $"NOT written: {property} is a property. A property is code, not memory, so ADS would write to a wrong address. Write the variable behind it, or call the property in the PLC.";
}

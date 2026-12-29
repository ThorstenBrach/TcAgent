// The check of AdsProperty.cs on the symbols of the ADS library (internal#689).
//
// SPDX-License-Identifier: MIT
using TwinCAT.TypeSystem;

namespace TcAgent;

static class AdsPropertyCheck
{
    /// <summary>The path of the property the symbol is or lies in, null for a variable.</summary>
    public static string Property(this ISymbol symbol)
    {
        var chain = new List<(string, bool, string)>();
        for (var s = symbol; s != null; s = s.Parent)
            chain.Add((s.InstancePath, s.IsProperty, s.IsProperty ? Monitoring(s) : null));
        return AdsProperty.In(chain);
    }

    static string Monitoring(ISymbol s)
    {
        try { return s.Attributes?.FirstOrDefault(a => a.Name.Equals("monitoring", StringComparison.OrdinalIgnoreCase))?.Value; } catch { return null; }
    }
}

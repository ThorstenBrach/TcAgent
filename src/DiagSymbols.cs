// The symbol table of a PLC for the diagnosis role (TcAgent-internal#647). Reading it takes seconds in a large project, and the
// operator chat searches many times for one question: it is read once and again only after a download or an online change.
//
// SPDX-License-Identifier: MIT
using TwinCAT;
using TwinCAT.Ads;
using TwinCAT.Ads.TypeSystem;
using TwinCAT.TypeSystem;

namespace TcAgent;

public static class DiagSymbols
{
    public const uint VersionGroup = 0xF008;         // ADS index group ADSIGRP_SYM_VERSION
    const int MaxSymbols = 300_000;

    static readonly object gate = new();
    static readonly Dictionary<string, (byte Version, List<SymbolSearch.Symbol> List)> cache = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>All symbols down to the fifth level; an array with more than 100 elements counts as one.</summary>
    public static List<SymbolSearch.Symbol> Walk(IEnumerable<ISymbol> roots)
    {
        var l = new List<SymbolSearch.Symbol>();
        void One(ISymbol s, int level)
        {
            if (l.Count >= MaxSymbols || level > 4) return;
            l.Add(new SymbolSearch.Symbol(s.InstancePath, s.TypeName, s.Comment));
            long elements = s is IArrayInstance arr ? arr.Dimensions.ElementCount : 0;
            if (!SymbolFilter.Expand(s.InstancePath, elements, "")) return;
            foreach (ISymbol sub in s.SubSymbols) One(sub, level + 1);
        }
        foreach (var s in roots) One(s, 0);
        return l;
    }

    /// <summary>The symbols of the PLC behind this client, from the memory while its symbol version stays the same.</summary>
    public static List<SymbolSearch.Symbol> List(AdsClient c)
    {
        lock (gate)
        {
            var key = c.Address?.ToString() ?? "";
            var version = c.ReadAny<byte>(VersionGroup, 0);
            if (cache.TryGetValue(key, out var known) && known.Version == version) return known.List;
            var list = Walk(SymbolLoaderFactory.Create(c, new SymbolLoaderSettings(SymbolsLoadMode.VirtualTree)).Symbols);
            cache[key] = (version, list);
            return list;
        }
    }
}

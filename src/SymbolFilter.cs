// Which elements of an array ads_symbols looks at (TcAgent-internal#5). A filter used to walk every element of every array, so one
// ARRAY[1..100000] made the call take minutes. A large array is listed as one symbol; its elements are read only when the filter
// names one of them (e.g. aData[17] or aUnits[3].bReady). Pure logic, linked into the unit tests.
//
// SPDX-License-Identifier: MIT
namespace TcAgent;

public static class SymbolFilter
{
    /// <summary>Arrays up to this size are listed element by element.</summary>
    public const int MaxElements = 100;

    /// <summary>Are the elements of this array walked?</summary>
    public static bool Expand(string arrayPath, long elements, string filter)
    {
        if (elements <= MaxElements) return true;
        var at = (filter ?? "").IndexOf('[');
        while (at >= 0)
        {
            var name = filter[..at];
            if (name.Length > 0 && arrayPath.EndsWith(name, StringComparison.OrdinalIgnoreCase)) return true;
            at = filter.IndexOf('[', at + 1);
        }
        return false;
    }

    /// <summary>Inside a large array: is this element (path with its index at the end) one the filter names? "aData[1" also finds [10].</summary>
    public static bool Wanted(string elementPath, string filter)
    {
        var at = elementPath.LastIndexOf('[');
        if (at < 0) return true;
        var index = elementPath[at..];
        var start = 0;
        for (var i = filter.IndexOf('[', start); i >= 0; i = filter.IndexOf('[', i + 1))
        {
            if (i == 0 || !elementPath[..at].EndsWith(filter[..i], StringComparison.OrdinalIgnoreCase)) continue;
            var rest = filter[i..];
            return rest.Contains(']') ? rest.StartsWith(index, StringComparison.OrdinalIgnoreCase) : index.StartsWith(rest, StringComparison.OrdinalIgnoreCase);
        }
        return false;
    }
}

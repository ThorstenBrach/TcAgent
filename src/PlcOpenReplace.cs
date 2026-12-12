// tc_import kind=plcopen existing=replace (TcAgent-internal#2): TwinCAT imports an object of a PLCopen XML into the folder the
// XML's project structure names - the project root if it names none - and replaces only an object at that place. An object
// that lives in a folder of the project was therefore not replaced but imported a second time as <name>_1 - even with the
// folder named in the XML. Before the import the objects of the XML are moved into the folders of the objects they replace
// (the tool then deletes and re-imports them); after it, copies <name>_<n> are found.
// Pure XML and name logic, no IDE - tested in PlcOpenReplaceTests.
// SPDX-License-Identifier: MIT
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace TcAgent;

public static class PlcOpenReplace
{
    /// <summary>The names of the top-level objects in a PLCopen XML (POUs, DUTs, GVLs ...).</summary>
    public static List<string> ObjectNames(XDocument doc)
    {
        var names = new List<string>();
        foreach (var e in doc.Descendants())
        {
            var kind = e.Name.LocalName;
            bool top = kind is "pou" && e.Parent?.Name.LocalName == "pous"
                       || kind is "dataType" && e.Parent?.Name.LocalName == "dataTypes"
                       || kind is "globalVars" && e.Parent?.Name.LocalName is "data" or "globalVars" or "resource" or "configuration"
                       || kind is "data" && (string)e.Attribute("name") is { } n && n.Contains("/interface", StringComparison.OrdinalIgnoreCase);
            if (!top) continue;
            var name = (string)e.Attribute("name");
            if (kind == "data") name = e.Descendants().FirstOrDefault(x => x.Name.LocalName == "Interface")?.Attribute("name")?.Value;
            if (!string.IsNullOrEmpty(name) && !names.Contains(name, StringComparer.OrdinalIgnoreCase)) names.Add(name);
        }
        return names;
    }

    /// <summary>
    /// The folders (below the PLC project) of each object of the XML that already exists in the project exactly once.
    /// index: Name and tree path of every PLC object; plcProjectPath: tree path of the PLC project (TIPC^Plc^Plc Project).
    /// Objects nested in other objects (methods, actions) and names that exist more than once are left out.
    /// </summary>
    public static Dictionary<string, List<string>> ExistingFolders(IEnumerable<string> names, IEnumerable<(string Name, string Path)> index,
                                                                  string plcProjectPath, Func<string, bool> isFolder)
    {
        var prefix = plcProjectPath.TrimEnd('^') + "^";
        var result = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        var list = index.ToList();
        foreach (var name in names)
        {
            var hits = list.Where(x => string.Equals(x.Name, name, StringComparison.OrdinalIgnoreCase)
                                       && x.Path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)).ToList();
            if (hits.Count != 1) continue;
            var parts = hits[0].Path[prefix.Length..].Split('^').ToList();
            var folders = parts.Take(parts.Count - 1).ToList();
            // every part above the object must be a folder - otherwise it is a method/action of another object
            bool allFolders = true;
            for (int i = 0; i < folders.Count && allFolders; i++)
                allFolders = isFolder(prefix + string.Join("^", parts.Take(i + 1)));
            if (allFolders) result[name] = folders;
        }
        return result;
    }

    /// <summary>
    /// Moves the &lt;Object&gt; entries of the project structure into the folders of the objects they replace. Returns the
    /// names that were moved; false in Item2 when the XML has no project structure (TwinCAT then imports into the root).
    /// </summary>
    public static (List<string> moved, bool hasStructure) PlaceLikeExisting(XDocument doc, IDictionary<string, List<string>> folders)
    {
        var moved = new List<string>();
        var ps = doc.Descendants().FirstOrDefault(e => e.Name.LocalName == "ProjectStructure");
        if (ps == null) return (moved, false);
        var ns = ps.Name.Namespace;
        foreach (var obj in ps.Descendants().Where(e => e.Name.LocalName == "Object" && e.Parent != null
                                                         && e.Parent.Name.LocalName is "ProjectStructure" or "Folder").ToList())
        {
            var name = (string)obj.Attribute("Name");
            if (name == null || !folders.TryGetValue(name, out var target)) continue;
            var current = obj.Ancestors().TakeWhile(a => a.Name.LocalName != "ProjectStructure")
                             .Where(a => a.Name.LocalName == "Folder").Select(a => (string)a.Attribute("Name")).Reverse().ToList();
            if (current.SequenceEqual(target, StringComparer.OrdinalIgnoreCase)) continue;
            obj.Remove();
            XElement parent = ps;
            foreach (var f in target)
            {
                var next = parent.Elements().FirstOrDefault(e => e.Name.LocalName == "Folder" && string.Equals((string)e.Attribute("Name"), f, StringComparison.OrdinalIgnoreCase));
                if (next == null) { next = new XElement(ns + "Folder", new XAttribute("Name", f)); parent.Add(next); }
                parent = next;
            }
            parent.Add(obj);
            moved.Add(name);
        }
        // folders left empty by the move are dropped (TwinCAT would create them)
        foreach (var f in ps.Descendants().Where(e => e.Name.LocalName == "Folder").Reverse().ToList())
            if (!f.Descendants().Any(e => e.Name.LocalName == "Object")) f.Remove();
        return (moved, true);
    }

    /// <summary>The names of the &lt;Object&gt; entries of the project structure (empty if the XML has none).</summary>
    public static List<string> StructureObjects(XDocument doc) =>
        doc.Descendants().FirstOrDefault(e => e.Name.LocalName == "ProjectStructure")?.Descendants()
           .Where(e => e.Name.LocalName == "Object").Select(e => (string)e.Attribute("Name")).Where(n => n != null)
           .Distinct(StringComparer.OrdinalIgnoreCase).ToList() ?? new List<string>();

    /// <summary>Copies TwinCAT made instead of replacing: objects new after the import named &lt;name&gt;_&lt;n&gt; for a name of the XML.</summary>
    public static List<(string Name, string Path)> Copies(IEnumerable<string> names, IEnumerable<(string Name, string Path)> before,
                                                          IEnumerable<(string Name, string Path)> after)
    {
        var old = new HashSet<string>(before.Select(x => x.Path), StringComparer.OrdinalIgnoreCase);
        var set = names.ToList();
        return after.Where(x => !old.Contains(x.Path))
                    .Where(x => set.Any(n => Regex.IsMatch(x.Name, "^" + Regex.Escape(n) + @"_\d+$", RegexOptions.IgnoreCase)))
                    .ToList();
    }
}

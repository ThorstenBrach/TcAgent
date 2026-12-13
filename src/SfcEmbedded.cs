// Embedded step actions of SFC steps (the "active" action inside a step, e.g. _aN010_active), created and linked in the
// PLCopen export of the POU - the Automation Interface offers no call for it (TcAgent-internal#552).
//
// In TwinCAT's PLCopen export (verified on 4026) an embedded step action is
//   - an action object of the POU (<actions><action name="_aN010_active">) whose addData carries
//     <data name="http://www.3s-software.com/plcopenxml/sfc_embedded"><SFCEmbedded value="true"/></data>, and
//   - linked from its step by the element attribute 700a583f-... (MainAction) with the action name as value.
// New action objects also get an ObjectId (addData .../objectid) and an <Object> entry below the POU in the project
// structure, like TwinCAT's own export. tc_sfc write calls this before it re-imports the POU.
//
// SPDX-License-Identifier: MIT
using System.Xml.Linq;

namespace TcAgent;

public static class SfcEmbedded
{
    /// <summary>Step attribute that names the embedded main ("active") action of a step.</summary>
    public const string MainActionGuid = "700a583f-b4d4-43e4-8c14-629c7cd3bec8";
    public const string EmbeddedDataName = "http://www.3s-software.com/plcopenxml/sfc_embedded";
    public const string ObjectIdDataName = "http://www.3s-software.com/plcopenxml/objectid";
    static readonly XNamespace Xhtml = "http://www.w3.org/1999/xhtml";

    /// <summary>What happened to one embedded action: created (new action object), converted (an existing plain action was
    /// marked as embedded step action) or kept (it already was one).</summary>
    public enum Result { Created, Converted, Kept }

    /// <summary>The action object of the POU with this name (case-insensitive), else null.</summary>
    public static XElement FindAction(XElement pou, string name) =>
        pou.Elements().FirstOrDefault(e => e.Name.LocalName == "actions")?.Elements()
           .FirstOrDefault(e => e.Name.LocalName == "action" && string.Equals((string)e.Attribute("name"), name, StringComparison.OrdinalIgnoreCase));

    public static bool IsEmbedded(XElement action) =>
        action.Descendants().Any(e => e.Name.LocalName == "SFCEmbedded" && string.Equals((string)e.Attribute("value"), "true", StringComparison.OrdinalIgnoreCase));

    /// <summary>The value of the MainAction attribute of a step (or of its addData), else null.</summary>
    public static string MainAction(XElement stepOrData) =>
        stepOrData.Descendants().FirstOrDefault(x => x.Name.LocalName == "attribute" &&
                                                     string.Equals((string)x.Attribute("guid"), MainActionGuid, StringComparison.OrdinalIgnoreCase))?.Value.Trim();

    /// <summary>Links an embedded action to a step: sets the MainAction attribute in the step's addData (the attribute list
    /// keeps the namespace of TwinCAT's export). False if the addData has no attribute list.</summary>
    public static bool LinkStep(XElement stepData, string action)
    {
        var at = stepData.Descendants().FirstOrDefault(x => x.Name.LocalName == "attribute" &&
                                                            string.Equals((string)x.Attribute("guid"), MainActionGuid, StringComparison.OrdinalIgnoreCase));
        if (at != null) { at.Value = action; return true; }
        var list = stepData.Descendants().FirstOrDefault(x => x.Name.LocalName == "attributes");
        if (list == null) return false;
        list.Add(new XElement(list.Name.Namespace + "attribute", new XAttribute("guid", MainActionGuid), action));
        return true;
    }

    /// <summary>Makes sure the POU has the action object as an embedded step action: creates it (ST, with the given code or
    /// empty) or marks an existing plain action. Code is only written into a newly created action.</summary>
    public static Result EnsureAction(XElement pou, string name, string code = null)
    {
        var ns = pou.Name.Namespace;
        var action = FindAction(pou, name);
        if (action != null)
        {
            if (IsEmbedded(action)) return Result.Kept;
            Mark(action);
            return Result.Converted;
        }
        var actions = pou.Elements().FirstOrDefault(e => e.Name.LocalName == "actions");
        if (actions == null)
        {
            // PLCopen order inside <pou>: interface, actions, transitions, body, addData
            actions = new XElement(ns + "actions");
            var interf = pou.Elements().FirstOrDefault(e => e.Name.LocalName == "interface");
            if (interf != null) interf.AddAfterSelf(actions);
            else if (pou.Elements().FirstOrDefault(e => e.Name.LocalName is "transitions" or "body" or "addData") is { } next) next.AddBeforeSelf(actions);
            else pou.Add(actions);
        }
        var objectId = Guid.NewGuid().ToString();
        action = new XElement(ns + "action", new XAttribute("name", name),
            new XElement(ns + "body", new XElement(ns + "ST", new XElement(Xhtml + "xhtml", (code ?? "").Replace("\r\n", "\n")))),
            new XElement(ns + "addData",
                new XElement(ns + "data", new XAttribute("name", ObjectIdDataName), new XAttribute("handleUnknown", "discard"),
                    new XElement(ns + "ObjectId", objectId))));
        Mark(action);
        actions.Add(action);
        // the object list of the project structure: <Object Name="FB_Seq"><Object Name="_aN010_active" ObjectId=".."/></Object>
        var pouName = (string)pou.Attribute("name");
        var pouObj = pou.Document?.Descendants().FirstOrDefault(e => e.Name.LocalName == "ProjectStructure")?
                        .Descendants().FirstOrDefault(e => e.Name.LocalName == "Object" && (string)e.Attribute("Name") == pouName);
        pouObj?.Add(new XElement(pouObj.Name.Namespace + "Object", new XAttribute("Name", name), new XAttribute("ObjectId", objectId)));
        return Result.Created;
    }

    /// <summary>Adds the SFCEmbedded marker to the addData of an action (first entry, as TwinCAT writes it).</summary>
    static void Mark(XElement action)
    {
        var ns = action.Name.Namespace;
        var addData = action.Elements().FirstOrDefault(e => e.Name.LocalName == "addData");
        if (addData == null) action.Add(addData = new XElement(ns + "addData"));
        var data = addData.Elements().FirstOrDefault(e => e.Name.LocalName == "data" && (string)e.Attribute("name") == EmbeddedDataName);
        if (data != null) { data.RemoveNodes(); data.Add(new XElement(ns + "SFCEmbedded", new XAttribute("value", "true"))); return; }
        addData.AddFirst(new XElement(ns + "data", new XAttribute("name", EmbeddedDataName), new XAttribute("handleUnknown", "implementation"),
                                      new XElement(ns + "SFCEmbedded", new XAttribute("value", "true"))));
    }
}

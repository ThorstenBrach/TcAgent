// Unit tests: tc_sfc write attaches new embedded step actions in the PLCopen export (TcAgent-internal#552).
// SPDX-License-Identifier: MIT
using System.Xml.Linq;
using TcAgent;
using Xunit;

public class SfcEmbeddedTests
{
    static readonly XNamespace P = "http://www.plcopen.org/xml/tc6_0200";

    // the shape of TwinCAT's export (4026): actions with objectid, a step with its element attributes, project structure
    static XDocument Export(string actions = "<action name=\"Cyclic\"><body><ST><xhtml xmlns=\"http://www.w3.org/1999/xhtml\">x := 1;</xhtml></ST></body>" +
                                             "<addData><data name=\"http://www.3s-software.com/plcopenxml/objectid\" handleUnknown=\"discard\"><ObjectId>9b33</ObjectId></data></addData></action>") =>
        XDocument.Parse(
            "<project xmlns=\"http://www.plcopen.org/xml/tc6_0200\"><types><pous><pou name=\"FB_Seq\" pouType=\"functionBlock\">" +
            "<interface/>" + (actions == null ? "" : "<actions>" + actions + "</actions>") +
            "<body><SFC><step localId=\"0\" initialStep=\"true\" name=\"N000\"><addData><data name=\"http://www.3s-software.com/plcopenxml/sfc/element\" handleUnknown=\"implementation\">" +
            "<attributes xmlns=\"\"><attribute guid=\"38391c6d-6d4a-42f8-8ee7-9f45e5adafa8\">N000</attribute></attributes></data></addData></step></SFC></body>" +
            "</pou></pous></types><addData><data name=\"http://www.3s-software.com/plcopenxml/projectstructure\" handleUnknown=\"discard\"><ProjectStructure>" +
            "<Object Name=\"FB_Seq\" ObjectId=\"63dc\"><Object Name=\"Cyclic\" ObjectId=\"9b33\"/></Object></ProjectStructure></data></addData></project>");

    static XElement Pou(XDocument d) => d.Descendants(P + "pou").Single();
    static XElement StepData(XDocument d) => d.Descendants(P + "step").Single().Element(P + "addData");

    [Fact]
    public void AMissingActionIsCreatedAsEmbeddedStepActionWithObjectEntry()
    {
        var d = Export();
        Assert.Equal(SfcEmbedded.Result.Created, SfcEmbedded.EnsureAction(Pou(d), "_aN000_active", "Motor := TRUE;"));
        var a = SfcEmbedded.FindAction(Pou(d), "_aN000_active");
        Assert.NotNull(a);
        Assert.True(SfcEmbedded.IsEmbedded(a));
        Assert.Equal("Motor := TRUE;", a.Descendants().Single(e => e.Name.LocalName == "xhtml").Value);
        Assert.Equal(P + "action", a.Name);                                     // same namespace as the export, no xmlns=""
        var id = a.Descendants(P + "ObjectId").Single().Value;
        var obj = d.Descendants(P + "Object").Single(o => (string)o.Attribute("Name") == "_aN000_active");
        Assert.Equal(id, (string)obj.Attribute("ObjectId"));
        Assert.Equal("FB_Seq", (string)obj.Parent.Attribute("Name"));
        // marker first, as TwinCAT writes it
        Assert.Equal(SfcEmbedded.EmbeddedDataName, (string)a.Element(P + "addData").Elements().First().Attribute("name"));
    }

    [Fact]
    public void AnExistingPlainActionIsMarkedAndItsCodeKept()
    {
        var d = Export();
        Assert.Equal(SfcEmbedded.Result.Converted, SfcEmbedded.EnsureAction(Pou(d), "cyclic"));
        var a = SfcEmbedded.FindAction(Pou(d), "Cyclic");
        Assert.True(SfcEmbedded.IsEmbedded(a));
        Assert.Equal("x := 1;", a.Descendants().Single(e => e.Name.LocalName == "xhtml").Value);
        Assert.Single(a.Descendants(P + "ObjectId"));                            // objectid stays, no second one
        Assert.Single(d.Descendants(P + "Object").Where(o => (string)o.Attribute("Name") == "Cyclic"));
        // a second call changes nothing
        Assert.Equal(SfcEmbedded.Result.Kept, SfcEmbedded.EnsureAction(Pou(d), "Cyclic"));
        Assert.Single(a.Descendants().Where(e => e.Name.LocalName == "SFCEmbedded"));
    }

    [Fact]
    public void APouWithoutActionsGetsTheListBeforeTheBody()
    {
        var d = Export(actions: null);
        SfcEmbedded.EnsureAction(Pou(d), "_aN000_active");
        var names = Pou(d).Elements().Select(e => e.Name.LocalName).ToList();
        Assert.Equal(new[] { "interface", "actions", "body" }, names);
        Assert.Equal("", SfcEmbedded.FindAction(Pou(d), "_aN000_active").Descendants().Single(e => e.Name.LocalName == "xhtml").Value);
    }

    [Fact]
    public void LinkStepSetsTheMainActionInTheAttributeListOfTheExport()
    {
        var d = Export();
        Assert.Null(SfcEmbedded.MainAction(StepData(d)));
        Assert.True(SfcEmbedded.LinkStep(StepData(d), "_aN000_active"));
        var at = StepData(d).Descendants().Single(e => (string)e.Attribute("guid") == SfcEmbedded.MainActionGuid);
        Assert.Equal(XNamespace.None, at.Name.Namespace);                       // the list is unqualified (xmlns="") in TwinCAT's export
        Assert.Equal("_aN000_active", SfcEmbedded.MainAction(StepData(d)));
        // a second link replaces the value instead of adding a second attribute
        SfcEmbedded.LinkStep(StepData(d), "_aN000_other");
        Assert.Single(StepData(d).Descendants().Where(e => (string)e.Attribute("guid") == SfcEmbedded.MainActionGuid));
        Assert.Equal("_aN000_other", SfcEmbedded.MainAction(StepData(d)));
    }

    [Fact]
    public void LinkStepWithoutAttributeListFails() =>
        Assert.False(SfcEmbedded.LinkStep(new XElement(P + "addData"), "_aN000_active"));
}

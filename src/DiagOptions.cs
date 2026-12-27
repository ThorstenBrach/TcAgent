// What the web Advisor may do and how it runs: the page "Web Advisor" of the settings (TcAgent-internal#654). Only the person
// decides that it may start - the values come from settings.json or the Windows variables, never from an MCP configuration that a
// project can bring along. An option of the command line wins over a setting, except over "not allowed".
//
// Linked into the unit tests.
//
// SPDX-License-Identifier: MIT
using System.Text.Json.Nodes;

namespace TcAgent;

public sealed record DiagOptions(bool Allowed, int Port, string Target, int PlcPort, bool Chat, bool PageEdit, string FrameAncestors, string Language = null, bool Docs = false, string Css = "", bool Code = true, string Languages = "de, en", string DocFolder = "", bool Voice = false, string Phone = "0", string PhoneAddress = "", int PhonePort = 8852)
{
    public const string NotAllowed =
        "The web Advisor is switched off. A person allows it in the TcAgent settings, page Web Advisor (or: TcAgent.exe settings --set TCAGENT_WEB=1).";

    /// <summary>The effective settings of the person.</summary>
    public static DiagOptions Load(string settingsFile)
    {
        var values = SettingsSchema.Show(settingsFile, Array.Empty<string>())["settings"]!.AsArray().OfType<JsonObject>()
                                   .ToDictionary(o => o["key"]!.ToString(), o => o["effective"]?.ToString() ?? "");
        return From(k => values.GetValueOrDefault(k));
    }

    public static DiagOptions From(Func<string, string> value)
    {
        string V(string key) => value(key) is { } v && v.Trim().Length > 0 ? v.Trim() : SettingsSchema.Find(key)!.Default;
        int Port(string key) => int.TryParse(V(key), out var n) && n is > 0 and < 65536 ? n : int.Parse(SettingsSchema.Find(key)!.Default);
        return new DiagOptions(V("TCAGENT_WEB") == "1", Port("TCAGENT_WEB_PORT"), V("TCAGENT_WEB_TARGET"), Port("TCAGENT_WEB_PLC_PORT"),
                               V("TCAGENT_WEB_CHAT") != "0", V("TCAGENT_WEB_PAGE_EDIT") != "0", V("TCAGENT_WEB_FRAME_ANCESTORS"),
                               V("TCAGENT_WEB_LANGUAGE") is { Length: > 0 } l ? l : null, V("TCAGENT_WEB_DOCS") == "1", V("TCAGENT_WEB_CSS"), V("TCAGENT_WEB_CODE") != "0", V("TCAGENT_WEB_LANGUAGES"), V("TCAGENT_WEB_DOC_FOLDER"), V("TCAGENT_WEB_VOICE") == "1", V("TCAGENT_WEB_PHONE"), V("TCAGENT_WEB_PHONE_ADDRESS"), Port("TCAGENT_WEB_PHONE_PORT"));
    }
}

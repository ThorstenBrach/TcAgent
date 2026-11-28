// Manual test steps during a TcUnit run (PLC library TcAgent: ManualCheckFB, UserInputFB) - the operator side.
//
// Runs on its own thread next to TcUnitRun.Monitor (that loop reads the test table and can take longer than the
// library's heartbeat limit): every 250 ms
//   - counts TcAgentManualQueue.Handshake.Heartbeat up while a person can answer (Visual Studio with the TcAgent extension is
//     visible, TCAGENT_CONFIRM and TCAGENT_MANUAL are not off) - without it the FB ends at once as "skipped" (manual)
//   - reads the active request; a new one is shown in a modal dialog in Visual Studio (bridge command oil_show) and
//     ShownId is written, so the PLC starts the timeout of this step
//   - writes the answer (button, comment, values, Windows user, time) and AnswerId last; "Abort test run" also sets
//     AbortRun and AbortRequested - TcUnitRun then stops the run
//   - closes the dialog when the PLC ended the request (timeout, reset, its test ended)
// Every answered step goes into Records (last.json, report.html, JUnit) and the audit log.
// Only this class writes the handshake; ads_write refuses it for AI agents (OilProtocol.IsProtectedSymbol).
//
// SPDX-License-Identifier: MIT
using System.Globalization;
using System.Security.Principal;
using System.Text;
using System.Text.Json.Nodes;
using TwinCAT.Ads;

namespace TcAgent;

public sealed class OilOperator : IDisposable
{
    /// <summary>One manual step as it happened.</summary>
    public sealed class Record
    {
        public uint Id;
        public OilKind Kind;
        public string InstancePath, Test, Title, Instruction, Image, ImageFile, Buttons, Outcome, Answer, Comment, User, Time, Note;
        public readonly List<OilField> Fields = new();
        public readonly List<(string Label, string Value)> Values = new();
        public DateTime Shown, Ended;

        public JsonObject Json()
        {
            var o = new JsonObject
            {
                ["kind"] = Kind == OilKind.UserInput ? "input" : "check", ["id"] = Id, ["test"] = Test, ["instancePath"] = InstancePath,
                ["title"] = Title, ["instruction"] = Instruction, ["image"] = string.IsNullOrEmpty(Image) ? null : Image,
                ["imageFile"] = ImageFile, ["buttons"] = Kind == OilKind.ManualCheck ? Buttons : null,
                ["outcome"] = Outcome, ["answer"] = Answer, ["comment"] = string.IsNullOrEmpty(Comment) ? null : Comment,
                ["user"] = User, ["time"] = Time, ["shown"] = Shown.ToString("s", CultureInfo.InvariantCulture),
                ["seconds"] = Math.Round((Ended - Shown).TotalSeconds, 1), ["note"] = Note
            };
            if (Fields.Count > 0)
                o["fields"] = new JsonArray(Fields.Select(f => (JsonNode)new JsonObject
                {
                    ["label"] = f.Label, ["type"] = f.Type.ToString().ToLowerInvariant(), ["unit"] = string.IsNullOrEmpty(f.Unit) ? null : f.Unit,
                    ["min"] = f.Type == OilFieldType.Number && f.Max > f.Min ? f.Min : null, ["max"] = f.Type == OilFieldType.Number && f.Max > f.Min ? f.Max : null,
                    ["options"] = f.Type == OilFieldType.Selection ? f.Options : null,
                    ["default"] = OilProtocol.Describe(f, new OilValue { Number = f.DefaultNumber, Text = f.DefaultText, Selection = f.DefaultSelection, Checked = f.DefaultChecked })
                }).ToArray());
            if (Values.Count > 0)
                o["values"] = new JsonArray(Values.Select(v => (JsonNode)new JsonObject { ["label"] = v.Label, ["value"] = v.Value }).ToArray());
            return o;
        }
    }

    readonly AmsNetId net;
    readonly int port, idePid;
    readonly string slnDir, plcDir;
    readonly Action<JsonObject> emit;
    readonly Action<string, JsonObject> audit;
    readonly AdsClient c = new();
    readonly Dictionary<string, uint?> handles = new(StringComparer.OrdinalIgnoreCase);
    readonly object gate = new();
    Thread thread;
    volatile bool stop;
    string prefix;

    public readonly List<Record> Records = new();
    /// <summary>The library is in the PLC program (its GVL answers over ADS).</summary>
    public bool LibraryFound { get; private set; }
    /// <summary>A person can answer: the heartbeat runs.</summary>
    public bool OperatorAvailable { get; private set; }
    /// <summary>Why manual steps are reported as skipped (no operator) or not handled at all (library version).</summary>
    public string Problem { get; private set; }
    /// <summary>A manual step shown by this TcAgent waits for its answer: the run's timeout does not count meanwhile (at most
    /// for the step's own time limit plus a minute).</summary>
    public volatile bool Busy;
    /// <summary>The person pressed "Abort test run".</summary>
    public volatile bool AbortRequested;

    public OilOperator(string netId, int port, int idePid, string slnDir, string plcDir, Action<JsonObject> emit, Action<string, JsonObject> audit)
    {
        net = netId == "127.0.0.1.1.1" ? AmsNetId.Local : AmsNetId.Parse(netId);
        this.port = port; this.idePid = idePid; this.slnDir = slnDir; this.plcDir = plcDir;
        this.emit = emit ?? (_ => { }); this.audit = audit ?? ((_, _) => { });
    }

    void Step(string text) => emit(new JsonObject { ["event"] = "step", ["text"] = text });

    /// <summary>Looks for the library in the PLC program and decides whether a person can answer; starts the thread.
    /// Call after the reset of the PLC (the reset sets the handshake back), before the start.</summary>
    public void Start()
    {
        try { c.Connect(net, port); } catch { return; }
        foreach (var p in OilProtocol.GvlPrefixes)
            if (Handle(p + "InterfaceVersion") != null) { prefix = p; break; }
        if (prefix == null) return;                                   // no TcAgent library in this program: nothing to do
        LibraryFound = true;
        var iface = Read<ushort>(prefix + "InterfaceVersion");
        var version = Str(prefix + "LibraryVersion", 15);
        if (iface == null || !OilProtocol.SupportedInterfaceVersions.Contains(iface.Value))
        {
            Problem = $"The PLC library TcAgent {version ?? "?"} has interface version {iface?.ToString() ?? "?"}, this TcAgent {Program.ServerVersion} supports " +
                      $"{string.Join(", ", OilProtocol.SupportedInterfaceVersions)} - manual test steps cannot be answered and end as skipped. " +
                      $"Use the library version shipped with this TcAgent ({OilProtocol.ShippedLibraryVersion}): tc_library action=ensure_tcagent.";
            Step(Problem);
            return;
        }
        bool ready = false;
        if (idePid > 0 && BridgeClient.Available(idePid))
            try { ready = BridgeClient.Call(idePid, "oil_ready", null, 5000)["ready"]?.GetValue<bool>() == true; } catch { }
        Problem = OilProtocol.OperatorUnavailable(Environment.GetEnvironmentVariable("TCAGENT_CONFIRM"), Environment.GetEnvironmentVariable("TCAGENT_MANUAL"), idePid > 0, ready);
        OperatorAvailable = Problem == null;
        Step(OperatorAvailable
            ? $"PLC library TcAgent {version}: manual test steps are shown in Visual Studio - a person answers them."
            : $"PLC library TcAgent {version}: manual test steps end as skipped (manual) - {Problem}.");
        thread = new Thread(Loop) { IsBackground = true, Name = "tcunit-manual-steps" };
        thread.Start();
    }

    // ------------------------------------------------------------------ the loop
    uint activeId, lastHandled, activeTimeoutMs;
    Record active;
    Task<JsonObject> dialog;

    void Loop()
    {
        uint beat = 0;
        while (!stop)
        {
            try
            {
                if (OperatorAvailable) Write(prefix + "Handshake.Heartbeat", ++beat);
                var id = Read<uint>(prefix + "Handshake.RequestId") ?? 0;
                var state = (OilState)(Read<short>(prefix + "Handshake.State") ?? 0);
                bool open = state is OilState.Pending or OilState.Shown;
                if (active != null)
                {
                    if (dialog.IsCompleted) Answer(id);
                    else if (id != activeId || !open) Ended(state == OilState.Timeout ? "timeout" : state == OilState.Aborted ? "aborted" : "ended",
                                                           state == OilState.Timeout ? "no answer within the time limit of the step" : "the PLC ended the request (reset or its test ended)");
                }
                else if (OperatorAvailable && open && id != 0 && id != lastHandled) Show(id);
                // only a step this TcAgent shows pauses the run's timeout, and at most for the step's own time limit (plus a
                // margin): a request left open in the PLC that nobody shows must never hold the run for hours
                Busy = active != null &&
                       (activeTimeoutMs == 0 || DateTime.Now - active.Shown < TimeSpan.FromMilliseconds(activeTimeoutMs) + TimeSpan.FromMinutes(1));
            }
            catch (Exception ex) { Log.Error("Manual test steps: " + ex.Message); }
            for (int i = 0; i < 5 && !stop; i++) Thread.Sleep(50);
        }
    }

    void Show(uint id)
    {
        string P(string f) => prefix + "Handshake." + f;
        var r = new Record
        {
            Id = id, Kind = (OilKind)(Read<short>(P("Kind")) ?? 1), Title = Str(P("Title"), 127), Instruction = Str(P("Instruction"), 1023),
            Image = Str(P("Image"), 255), Buttons = Str(P("Buttons"), 255), InstancePath = Str(P("InstancePath"), 255), Test = Str(P("TestName"), 255),
            Shown = DateTime.Now
        };
        var timeoutMs = Read<uint>(P("TimeoutMs")) ?? 300_000;
        if (r.Kind == OilKind.UserInput)
        {
            int n = Math.Min((int)(Read<byte>(P("FieldCount")) ?? 0), OilProtocol.MaxFields);
            for (int i = 1; i <= n; i++)
            {
                string F(string f) => P($"Fields[{i}].{f}");
                r.Fields.Add(new OilField
                {
                    Type = (OilFieldType)(Read<short>(F("FieldType")) ?? 0), Label = Str(F("Label"), 80), Min = Read<double>(F("Minimum")) ?? 0, Max = Read<double>(F("Maximum")) ?? 0,
                    Unit = Str(F("Unit"), 15), Decimals = Read<byte>(F("Decimals")) ?? 0, MaxLength = Read<ushort>(F("MaxLength")) ?? 0, Options = Str(F("Options"), 255),
                    DefaultNumber = Read<double>(F("DefaultNumber")) ?? 0, DefaultText = Str(F("DefaultText"), 255), DefaultSelection = Read<short>(F("DefaultSelection")) ?? 1,
                    DefaultChecked = Read<bool>(F("DefaultChecked")) ?? false
                });
            }
        }
        r.ImageFile = ResolveImage(r.Image, plcDir, slnDir);
        var req = new JsonObject
        {
            ["id"] = id, ["kind"] = r.Kind == OilKind.UserInput ? "input" : "check", ["title"] = r.Title, ["instruction"] = r.Instruction,
            ["image"] = r.ImageFile, ["imageMissing"] = string.IsNullOrWhiteSpace(r.Image) || r.ImageFile != null ? null : r.Image,
            ["buttons"] = new JsonArray(OilProtocol.Buttons(r.Buttons).Select(b => (JsonNode)b).ToArray()),
            ["timeoutMs"] = timeoutMs, ["test"] = r.Test, ["user"] = UserName(),
            ["fields"] = new JsonArray(r.Fields.Select(f => (JsonNode)new JsonObject
            {
                ["type"] = (int)f.Type, ["label"] = f.Label, ["min"] = f.Min, ["max"] = f.Max, ["unit"] = f.Unit, ["decimals"] = f.Decimals,
                ["maxLength"] = f.MaxLength, ["options"] = f.Options, ["default"] = OilProtocol.DefaultInput(f)
            }).ToArray())
        };
        activeId = id; active = r; activeTimeoutMs = timeoutMs;
        // the dialog is open from here: the PLC starts the time limit of the step
        Write(P("ShownId"), id);
        emit(new JsonObject { ["event"] = "manual", ["state"] = "shown", ["test"] = r.Test, ["title"] = r.Title, ["kind"] = req["kind"]?.ToString(), ["timeoutSec"] = timeoutMs / 1000, ["noTimeLimit"] = timeoutMs == 0 });
        dialog = Task.Run(() => BridgeClient.Call(idePid, "oil_show", req, OilProtocol.DialogWaitMs(timeoutMs)));    // 0 = no time limit
    }

    void Answer(uint plcId)
    {
        var r = active;
        JsonObject a = null;
        string error = null;
        try { a = dialog.Result; } catch (Exception ex) { error = (ex.InnerException ?? ex).Message; }
        if (a == null || a["answered"]?.GetValue<bool>() != true || plcId != activeId)
        {
            // dialog closed without an answer (its own countdown ended, IDE closed): the PLC ends the step by its timeout
            Finish(r, plcId != activeId ? "ended" : "closed", error ?? (string)a?["reason"] ?? "the dialog closed without an answer");
            return;
        }
        string P(string f) => prefix + "Handshake." + f;
        bool abort = a["abort"]?.GetValue<bool>() == true;
        r.Answer = abort ? OilProtocol.AbortAnswer : OilProtocol.Fit((string)a["answer"], 63);
        r.Comment = OilProtocol.Fit((string)a["comment"], 255);
        r.User = OilProtocol.Fit(UserName(), 63);
        r.Time = DateTime.Now.ToString("yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture);
        if (!abort && r.Kind == OilKind.UserInput)
        {
            var typed = (a["values"] as JsonArray)?.Select(v => v?.ToString()).ToList() ?? new List<string>();
            for (int i = 0; i < r.Fields.Count; i++)
            {
                var f = r.Fields[i];
                // checked again here: only a valid, typed value reaches the PLC
                var why = OilProtocol.Validate(f, i < typed.Count ? typed[i] : null, out var v);
                if (why != null) { abort = true; r.Answer = OilProtocol.AbortAnswer; r.Note = $"invalid value for '{f.Label}': {why} - treated as abort"; break; }
                string V(string x) => P($"Values[{i + 1}].{x}");
                switch (f.Type)
                {
                    case OilFieldType.Number: Write(V("Number"), v.Number); break;
                    case OilFieldType.Text: WriteStr(V("Text"), OilProtocol.Fit(v.Text, 255), 255); break;
                    case OilFieldType.Selection: Write(V("Selection"), (short)v.Selection); break;
                    case OilFieldType.Checkbox: Write(V("Checked"), v.Checked); break;
                }
                r.Values.Add((f.Label, OilProtocol.Describe(f, v)));
            }
        }
        WriteStr(P("Answer"), r.Answer, 63);
        WriteStr(P("Comment"), r.Comment, 255);
        WriteStr(P("User"), r.User, 63);
        WriteStr(P("AnsweredAt"), r.Time, 31);
        Write(P("AbortRun"), abort);
        Write(P("AnswerId"), activeId);                 // last: the PLC takes the answer now
        if (abort) AbortRequested = true;
        Finish(r, abort ? "aborted" : "answered", null);
    }

    void Ended(string outcome, string note)
    {
        var r = active;
        try { BridgeClient.Call(idePid, "oil_close", new JsonObject { ["id"] = activeId }, 5000); } catch { }
        Finish(r, outcome, note);
    }

    void Finish(Record r, string outcome, string note)
    {
        r.Outcome = outcome; r.Note ??= note; r.Ended = DateTime.Now;
        lock (gate) Records.Add(r);
        lastHandled = activeId; activeId = 0; active = null; dialog = null;
        var ev = r.Json(); ev["event"] = "manual"; ev["state"] = outcome;
        emit(ev);
        try
        {
            audit("tcunit_manual_step", new JsonObject
            {
                ["test"] = r.Test, ["title"] = r.Title, ["instruction"] = r.Instruction, ["outcome"] = outcome, ["answer"] = r.Answer, ["comment"] = r.Comment,
                ["user"] = r.User, ["time"] = r.Time, ["values"] = r.Values.Count == 0 ? null : string.Join("; ", r.Values.Select(v => v.Label + "=" + v.Value))
            });
        }
        catch { }
    }

    /// <summary>The steps of a test (TcUnit instance path of the suite + test name); call after Dispose.</summary>
    public List<Record> For(string suiteInstance, string test)
    {
        lock (gate)
            return Records.Where(r => string.Equals(r.Test, test, StringComparison.OrdinalIgnoreCase) && OilProtocol.InSuite(r.InstancePath, suiteInstance)).ToList();
    }

    /// <summary>The image of the step: relative to the PLC project folder, then to the solution folder; only image files.</summary>
    public static string ResolveImage(string image, string plcDir, string slnDir)
    {
        if (string.IsNullOrWhiteSpace(image)) return null;
        var ext = Path.GetExtension(image).ToLowerInvariant();
        if (ext is not (".png" or ".jpg" or ".jpeg" or ".bmp" or ".gif")) return null;
        foreach (var dir in new[] { plcDir, slnDir })
        {
            try
            {
                var f = Path.IsPathRooted(image) ? image : dir == null ? null : Path.GetFullPath(Path.Combine(dir, image));
                if (f != null && File.Exists(f)) return f;
            }
            catch { }
        }
        return null;
    }

    static string UserName()
    {
        try { return WindowsIdentity.GetCurrent().Name; } catch { return Environment.UserDomainName + "\\" + Environment.UserName; }
    }

    // ------------------------------------------------------------------ ADS
    uint? Handle(string path)
    {
        if (handles.TryGetValue(path, out var h)) return h;
        try { h = c.CreateVariableHandle(path); } catch { h = null; }
        return handles[path] = h;
    }

    T? Read<T>(string path) where T : struct
    {
        var h = Handle(path);
        if (h == null) return null;
        try { return (T)c.ReadAny(h.Value, typeof(T)); } catch { return null; }
    }

    string Str(string path, int len)
    {
        var h = Handle(path);
        if (h == null) return null;
        try { return c.ReadAnyString(h.Value, len, Encoding.Latin1); } catch { return null; }
    }

    void Write(string path, object value)
    {
        var h = Handle(path) ?? throw new Exception("symbol not found: " + path);
        c.WriteAny(h, value);
    }

    void WriteStr(string path, string value, int len)
    {
        var h = Handle(path) ?? throw new Exception("symbol not found: " + path);
        c.WriteAnyString(h, value ?? "", len, Encoding.Latin1);
    }

    public void Dispose()
    {
        stop = true;
        try { thread?.Join(3000); } catch { }
        if (active != null) Ended("ended", "the test run ended");
        foreach (var h in handles.Values.Where(x => x != null)) try { c.DeleteVariableHandle(h.Value); } catch { }
        try { c.Dispose(); } catch { }
    }
}

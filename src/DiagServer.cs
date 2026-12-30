// TcAgent.exe serve: the web Advisor (ADR 0024, TcAgent-internal#589/#647). A small web server on this PC (localhost only in
// this stage) with one HTML page that a browser or an HMI page (iFrame) shows: the operator chat as the main entry, and next
// to it what needs no AI - live values, a trace, why a condition is FALSE, the Advisor's look at the plant and its findings.
//
//   TcAgent.exe serve --solution <dir|.sln> [--target local|<AmsNetId>] [--plc-port 851] [--port 8851] [--no-chat]
//                     [--frame-ancestors https://hmi-host:1010,...] [--lang <code>] [--langs de,en,..] [--pages <dir>] [--no-page-edit] [--css <file>]
//   TcAgent.exe serve --new-css <file>     writes a CSS file to start with
//
// It only reads. Its own endpoints read over ADS and read files; the chat runs an agent CLI without a window whose only tools
// are a TcAgent MCP server in the diagnosis role (DiagnosisRole.cs: an allow list of reading tools, everything else refused),
// with no built-in tools of the CLI (no shell, no files, no web). The pure parts (request checks, limits, trace evaluation,
// chat events, the system prompt) are in DiagRequests.cs, the saved pages with their building blocks in DiagPages.cs,
// the saved questions in DiagPrompts.cs, the orders for the engineer in DiagAdvice.cs.
//
// The only files it writes are the page descriptions a person saves (JSON, outside the PLC project) and the audit log.
//
//   GET  /, /p/<name>           the page                    GET  /api/health          target, PLC state, project matches PLC
//   GET  /api/symbols?q=        symbols with type, comment  GET  /api/read?s=a;b      values now
//   GET  /api/stream?s=a;b&ms=  live values (SSE)           POST /api/trace           {vars, intervalMs, seconds} -> id
//   GET  /api/trace?id=         evaluation + points         GET  /api/trace.csv?id=   all samples
//   POST /api/trace/stop        {id}                        POST /api/condition       {text, pou, method, instance}
//   GET  /api/advisor           what is wrong now + open findings
//   POST /api/chat              {session, text} -> the answer as SSE (text, tool, error, done); with page: true (and
//                               current: the page now) the agent proposes a page of building blocks -> event page
//   POST /api/chat/add          {session, id, text}: a message into the running answer -> {accepted}; the answer's stream says {read, id}
//   POST /api/chat/stop, /bye   {session}: the person stops the answer (end: true = New chat, the conversation is over); the page closes (the chat ends unless it comes back)
//   GET  /api/pages             the saved pages             GET  /api/page?name=      one page
//   POST /api/page/check        {page} -> errors, symbols that the PLC does not have
//   POST /api/page/save         {name, page, overwrite}     POST /api/page/delete     {name}
//   POST /api/page/translate    {name, lang}
//   POST /api/voice             a recording (16 kHz mono 16-bit PCM) -> {text}; /load gets the recognition ready (DiagStt.cs)
//   POST /api/phone/code        opens the access for phones and gives a code (DiagPhone.cs); GET /api/phone, /remove {id}, /end
//   GET  /api/docs?q=           the reference documents, or the pages with these words; GET /doc/<id> opens one
//   POST /api/doc/save          keeps an answer as a document (a person's button), /change, /delete; GET /pdf/<id> as a PDF
//   GET  /own.css               the look of its own (DiagStyle.cs)   GET /api/style   its stamp: changed = load it again
//   GET  /api/members?s=        members of a structure or array (table block)
//
// SPDX-License-Identifier: MIT
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using TwinCAT;
using TwinCAT.Ads;
using TwinCAT.Ads.TypeSystem;
using TwinCAT.TypeSystem;

namespace TcAgent;

public sealed partial class DiagServer : IDisposable
{
    public const string Usage =
        "  TcAgent.exe serve --solution <dir|.sln> [--target local|<AmsNetId>] [--plc-port 851] [--port 8851] [--no-chat]\n" +
        "                    [--frame-ancestors <origin>,...] [--lang <code>] [--langs de,en,..] [--pages <dir>] [--no-page-edit] [--no-docs] [--no-code] [--css <file>]\n" +
        "  TcAgent.exe serve --new-css <file.css>   writes a CSS file to start with (colours, font, corners)\n" +
        "      Web Advisor: a page on http://localhost:<port>/ for diagnosis at the running machine - operator chat, live values,\n" +
        "      trace, why a condition is FALSE, Advisor findings, own pages of building blocks. Only reads; only this PC can open it (localhost).\n" +
        "      It must be allowed in the TcAgent settings, page Web Advisor; without options the values of that page apply.";

    readonly string solution, target;
    readonly bool voiceOn;
    readonly DiagStt stt;
    readonly DiagOptions set;
    DiagPhone phone;
    readonly int plcPort, port;
    readonly bool chatOn, pageEdit, docsOn, codeOn;
    readonly string pagesDir;
    readonly DiagStyle style;
    readonly List<string> frameAncestors;
    readonly HttpListener listener = new();
    readonly ConcurrentDictionary<int, Plc> plcs = new();
    ProjectIndex index;
    readonly ConcurrentDictionary<string, DiagRequests.Trace> traces = new();
    readonly ConcurrentDictionary<string, DiagChat> chats = new();        // by owner and id, see KeyOf
    readonly DiagConversations conversations;
    readonly HashSet<string> compacting = new();                          // under the lock of chats
    readonly Policy policy = new();
    readonly AdvisorWatch.State advisorState = new();
    volatile bool stopping;

    DiagServer(string solution, string target, int plcPort, int port, bool chatOn, List<string> frameAncestors, string startLang, List<string> langs, string pagesDir, bool pageEdit, bool docsOn, bool codeOn, DiagStyle style, string docFolder, bool voiceOn, DiagOptions set)
    {
        this.solution = solution; this.target = target; this.plcPort = plcPort; this.port = port;
        this.chatOn = chatOn; this.frameAncestors = frameAncestors; this.startLang = startLang; this.langs = langs;
        conversations = new DiagConversations(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TcAgent", "web-advisor", "conversations", solution == null ? "page" : DiagPages.Slug(Path.GetFileName(solution))));
        this.pagesDir = pagesDir; this.pageEdit = pageEdit; this.docsOn = docsOn; this.codeOn = codeOn; this.style = style; this.docFolder = docFolder; this.voiceOn = voiceOn && chatOn; stt = new DiagStt(solution); this.set = set;
    }

    public static int Run(string[] args)
    {
        string O(string n) { var i = Array.FindIndex(args, a => a.Equals(n, StringComparison.OrdinalIgnoreCase)); return i >= 0 && i + 1 < args.Length ? args[i + 1] : null; }
        bool F(string n) => args.Any(a => a.Equals(n, StringComparison.OrdinalIgnoreCase));
        if (F("--help") || F("-h")) { Console.WriteLine(Usage); return Cli.Ok; }
        if (args.Any(a => a.Equals("--bind", StringComparison.OrdinalIgnoreCase) || a.Equals("--host", StringComparison.OrdinalIgnoreCase)))
        { Console.Error.WriteLine("The web Advisor listens on localhost only in this version (ADR 0024: LAN only with TLS and a login, not built yet)."); return Cli.Usage; }
        if (F("--new-css"))
        {
            if (O("--new-css") is not { } css) { Console.Error.WriteLine("--new-css needs a file name"); return Cli.Usage; }
            try { DiagStyle.WriteStarter(css, Resource("diag-style.css")); Console.WriteLine("Written: " + css); return Cli.Ok; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { Console.Error.WriteLine(ex.Message); return Cli.Usage; }
        }
        var set = DiagOptions.Load(Path.Combine(KnowledgeLayers.UserRoot, "settings.json"));
        if (!set.Allowed) { Console.Error.WriteLine(DiagOptions.NotAllowed); return Cli.Usage; }
        var sln = O("--solution");
        if (sln != null && File.Exists(sln)) sln = Path.GetDirectoryName(Path.GetFullPath(sln));
        if (sln != null && !Directory.Exists(sln)) { Console.Error.WriteLine("Solution folder not found: " + sln); return Cli.Usage; }
        sln = sln == null ? null : Path.GetFullPath(sln);
        int Int(string n, int d) => int.TryParse(O(n), out var v) ? v : d;
        var lang = O("--lang") ?? set.Language ?? ToolRegistry.AnswerLanguage() ?? "en";
        var langs = DiagLang.Read(O("--langs") ?? set.Languages, out var noLang);
        if (noLang.Count > 0) Console.Error.WriteLine("Not a language code (like de, en, pl): " + string.Join(", ", noLang));
        var anc = (O("--frame-ancestors") ?? set.FrameAncestors).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        foreach (var a in anc.Where(a => !DiagRequests.IsOrigin(a))) { Console.Error.WriteLine("Not an origin (https://host:port): " + a); return Cli.Usage; }
        // one folder per project, outside the PLC project: the pages of one machine show signals of its program only
        var pages = O("--pages") is { } pd ? Path.GetFullPath(pd)
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TcAgent", "web-advisor", "pages", sln == null ? "page" : DiagPages.Slug(Path.GetFileName(sln)));
        Program.ClientName = "web-advisor";
        using var s = new DiagServer(sln, (O("--target") ?? set.Target).Trim(), Int("--plc-port", set.PlcPort), Int("--port", set.Port), set.Chat && !F("--no-chat"), anc, DiagLang.Start(lang, langs), langs, pages, set.PageEdit && !F("--no-page-edit"), set.Docs && !F("--no-docs"), set.Code && !F("--no-code"), DiagStyle.For(O("--css") ?? set.Css), set.DocFolder, set.Voice, set);
        if (Int("--parent", 0) is > 0 and var parent) s.EndWith(parent);
        return s.Serve();
    }

    /// <summary>Ends the server when the IDE that started it is gone, also after a crash of it.</summary>
    void EndWith(int processId)
    {
        System.Diagnostics.Process p;
        try { p = System.Diagnostics.Process.GetProcessById(processId); }
        catch (ArgumentException) { stopping = true; return; }
        new Thread(() => { try { p.WaitForExit(); } catch { return; } Stop(); }) { IsBackground = true, Name = "parent" }.Start();
    }

    int Serve()
    {
        // streams and chats hold a thread each: enough of them at once, so that other requests do not wait for a new one
        ThreadPool.GetMinThreads(out var workers, out var io);
        ThreadPool.SetMinThreads(Math.Max(workers, DiagRequests.MaxStreams + 20), io);
        listener.Prefixes.Add($"http://localhost:{port}/");
        if (solution != null) new Thread(KeepHistory) { IsBackground = true, Name = "signal history" }.Start();
        try { listener.Start(); }
        catch (Exception ex) { Console.Error.WriteLine($"Port {port} could not be opened: {ex.Message} (another program? --port <n>)"); return Cli.Infra; }
        Audit("start", ok: true, $"localhost:{port}, target {target}:{plcPort}, solution {solution ?? "-"}, chat {(chatOn ? "on" : "off")}");
        Console.WriteLine($"Web Advisor on http://localhost:{port}/  (target {target}, PLC port {plcPort}{(solution != null ? ", project " + Path.GetFileName(solution) : "")})");
        Console.WriteLine($"Pages: {pagesDir}{(pageEdit ? "" : " (not editable, --no-page-edit)")}");
        Console.WriteLine(set.Phone == "0" ? "It only reads. Only this PC can open it. Ctrl+C ends it." : "It only reads. Only this PC can open it, and phones that a person connects in the About window. Ctrl+C ends it.");
        Console.CancelKeyPress += (_, e) => { e.Cancel = true; Stop(); };
        using var sweep = new Timer(_ => Try(EndChats), null, 5000, 5000);
        while (!stopping)
        {
            HttpListenerContext ctx;
            try { ctx = listener.GetContext(); }
            catch { if (stopping) break; continue; }
            ThreadPool.QueueUserWorkItem(_ => Handle(ctx));
        }
        Audit("stop", ok: true, null);
        return Cli.Ok;
    }

    void Stop()
    {
        if (stopping) return;
        stopping = true;
        foreach (var t in traces.Values) t.Stopped = true;
        foreach (var c in chats.Values) c.Dispose();
        stt.Dispose();
        phone?.Dispose();
        try { listener.Stop(); } catch { }
    }

    public void Dispose()
    {
        Stop();
        try { listener.Close(); } catch { }
        foreach (var p in plcs.Values) lock (p.Gate) p.Drop();
    }

    void Audit(string what, bool ok, string detail) =>
        policy.Audit("serve", new JsonObject { ["action"] = what }, ok, detail, 0, "web Advisor (read only)");

    // ------------------------------------------------------------------ HTTP
    void Handle(HttpListenerContext ctx)
    {
        var req = ctx.Request; var res = ctx.Response;
        try
        {
            res.Headers["X-Content-Type-Options"] = "nosniff";
            res.Headers["Referrer-Policy"] = "no-referrer";
            res.Headers["Cache-Control"] = "no-store";
            res.Headers["Cross-Origin-Resource-Policy"] = "same-origin";
            // the Host header is what the client says, the address is where it is: both have to be this PC
            if (!req.IsLocal) { Send(res, 403, "text/plain", "Only from this PC"); return; }
            // only requests for localhost (DNS rebinding) and no other method than GET/POST
            if (!DiagRequests.IsLocalHost(req.Headers["Host"], port)) { Send(res, 421, "text/plain", "Only http://localhost:" + port + "/"); return; }
            if (req.HttpMethod is not ("GET" or "POST")) { Send(res, 405, "text/plain", "GET or POST"); return; }
            if (DiagRequests.ForeignPageRefusal(req.Url!.AbsolutePath, req.Headers["Sec-Fetch-Site"]) is { } foreign) { Json(res, 403, Err(foreign)); return; }
            var fromPhone = req.Headers[DiagPhoneRules.PhoneHeader];      // "view" or "chat", set by the gate only
            var owner = DiagConversations.OwnerOf(fromPhone != null, req.Headers[DiagConversations.DeviceHeader]);      // whose conversations: this PC or this phone
            JsonObject body = null;
            if (req.HttpMethod == "POST" && req.Url!.AbsolutePath == "/api/voice") { Voice(req, res); return; }
            if (req.HttpMethod == "POST")
            {
                if (DiagRequests.PostRefusal(req.ContentType, req.Headers[DiagRequests.RequestHeader], req.ContentLength64) is { } no) { Json(res, 403, Err(no)); return; }
                using var r = new StreamReader(req.InputStream, Encoding.UTF8);
                var buf = new char[DiagRequests.MaxBodyBytes + 1];
                var n = r.ReadBlock(buf, 0, buf.Length);
                if (n > DiagRequests.MaxBodyBytes) { Json(res, 413, Err("request too large")); return; }
                try { body = JsonNode.Parse(new string(buf, 0, n)) as JsonObject ?? new JsonObject(); } catch { Json(res, 400, Err("invalid JSON")); return; }
            }
            var path = req.Url!.AbsolutePath;
            switch (req.HttpMethod + " " + path)
            {
                case "GET /": case "GET /index.html": Page(res); return;
                case "GET /style.css": Asset(res, "diag-style.css", "text/css"); return;
                case "GET /own.css": OwnCss(res); return;
                case "GET /api/style": Json(res, 200, Style() ?? new JsonObject()); return;
                case "GET /blocks.js": Asset(res, "diag-blocks.js", "text/javascript"); return;
                case "GET /app.js": Asset(res, "diag-app.js", "text/javascript"); return;
                case "GET /docs": Page(res); return;
                case "GET /scan.js": Asset(res, "diag-scan.js", "text/javascript"); return;
                case "GET /jsqr.js": Asset(res, "diag-jsqr.js", "text/javascript"); return;
                case "GET /io.js": Asset(res, "diag-io.js", "text/javascript"); return;
                case "GET /pdf.js": Asset(res, "diag-pdf.js", "text/javascript"); return;
                case "GET /pdfjs.mjs": Asset(res, "diag-pdfjs.mjs", "text/javascript"); return;
                case "GET /pdfjs.worker.mjs":        // the worker has a policy of its own: it reads JPEG 2000 pictures with WebAssembly
                    res.Headers["Content-Security-Policy"] = "default-src 'none'; script-src 'self' 'wasm-unsafe-eval'"; Asset(res, "diag-pdfjs.worker.mjs", "text/javascript"); return;
                case "GET /api/phone/certificate": PhoneCertificate(res); return;
                case "GET /qr.js": Asset(res, "diag-qr.js", "text/javascript"); return;
                case "GET /api/phone": Json(res, 200, PhoneNow()); return;
                case "POST /api/phone/code": Json(res, 200, PhoneCode()); return;
                case "POST /api/phone/remove": phone?.Remove(body?["id"]?.ToString()); Json(res, 200, PhoneNow()); return;
                case "POST /api/phone/end": phone?.Dispose(); Json(res, 200, PhoneNow()); return;
                case "GET /texts.js": Asset(res, "diag-texts.js", "text/javascript"); return;
                case "GET /logo.png": Picture(res, "diag-logo.png"); return;
                case "GET /api/pages": { var l = PageList(Lang(req.QueryString["lang"])); if (fromPhone != null) l["edit"] = false; Json(res, 200, l); return; }
                case "GET /api/page": Json(res, 200, PageGet(req.QueryString["name"], Lang(req.QueryString["lang"]))); return;
                case "GET /api/members": Json(res, 200, Members(DiagRequests.Symbols(new[] { req.QueryString["s"] }, 1)[0])); return;
                case "POST /api/page/check": Json(res, 200, PageCheck(body?["page"])); return;
                case "POST /api/page/save": Json(res, 200, PageSave(body)); return;
                case "POST /api/page/translate": Json(res, 200, PageTranslate(body?["name"]?.ToString(), Lang(body?["lang"]?.ToString()))); return;
                case "POST /api/page/delete": Json(res, 200, PageDelete(body?["name"]?.ToString())); return;
                case "GET /api/docs": Json(res, 200, DocSearch(req.QueryString["q"])); return;
                case "GET /api/doc": Json(res, 200, DocGet(req.QueryString["id"])); return;
                case "POST /api/doc/save": Json(res, 200, DocSave(body)); return;
                case "POST /api/doc/change": Json(res, 200, DocChange(body)); return;
                case "POST /api/doc/delete": Json(res, 200, DocDelete(body?["id"]?.ToString())); return;
                case "POST /api/voice/load": ThreadPool.QueueUserWorkItem(_ => Try(() => { if (DiagStt.Now(voiceOn).Off == null) stt.Load(); })); Json(res, 200, new JsonObject()); return;
                case "GET /api/prompts": Json(res, 200, Prompts()); return;
                case "POST /api/prompt/save": Json(res, 200, PromptSave(body)); return;
                case "POST /api/prompt/delete": Json(res, 200, PromptDelete(body?["name"]?.ToString())); return;
                case "GET /api/language": Json(res, 200, Language(req.QueryString["lang"])); return;
                case "POST /api/language": Json(res, 200, LanguageTranslate(Lang(body?["lang"]?.ToString()))); return;
                case "GET /io": Page(res); return;
                case "GET /api/io": Json(res, 200, IoList()); return;
                case "GET /api/io/at": Json(res, 200, IoAt(req.QueryString["symbol"], req.QueryString["terminal"])); return;
                case "GET /signal": Page(res); return;
                case "GET /api/io/formats": { var formats = Formats(out var why); Json(res, 200, new JsonObject { ["formats"] = formats, ["why"] = why }); return; }
                case "POST /api/io/format": Json(res, 200, StickerFormat(body)); return;
                case "POST /api/io/give": Json(res, 200, IoGive(body)); return;
                case "POST /api/io/assign": Json(res, 200, IoAssign(body)); return;
                case "POST /api/io/forget": Json(res, 200, IoForget(body?["id"]?.ToString())); return;
                case "GET /api/signals": Json(res, 200, Signals(req.QueryString["ids"], req.QueryString.GetValues("key"))); return;
                case "GET /api/history": Json(res, 200, history.Of(DiagRequests.Symbols(new[] { req.QueryString["s"] }, DiagRequests.MaxStreamSymbols), DateTimeOffset.UtcNow.ToUnixTimeMilliseconds())); return;
                case "GET /stickers.pdf": StickersPdf(res, req.Url!.Query); return;
                case "GET /stickers.xlsx": StickersTable(res, req.QueryString["ids"]); return;
                case "GET /api/health": Seen(KeyOf(owner, req.QueryString["s"])); Json(res, 200, Health(fromPhone)); return;
                case "GET /api/symbols": Json(res, 200, Symbols(req.QueryString["q"], req.QueryString["refresh"] == "1")); return;
                case "GET /api/read": Json(res, 200, Read(DiagRequests.Symbols(new[] { req.QueryString["s"] }, DiagRequests.MaxReadSymbols))); return;
                case "GET /api/stream": Stream(res, DiagRequests.Symbols(new[] { req.QueryString["s"] }, DiagRequests.MaxStreamSymbols), int.TryParse(req.QueryString["ms"], out var ms) ? ms : 500); return;
                case "POST /api/trace": Json(res, 200, TraceStart(body)); return;
                case "POST /api/trace/stop": Json(res, 200, TraceStop(body?["id"]?.ToString())); return;
                case "GET /api/trace": Json(res, 200, TraceGet(req.QueryString["id"])); return;
                case "GET /api/trace.csv": TraceCsv(res, req.QueryString["id"]); return;
                case "POST /api/condition": Json(res, 200, Condition(body)); return;
                case "GET /api/sequence": Json(res, 200, ChainOf(req.QueryString).ToJson()); return;
                case "GET /api/sequence/live": Json(res, 200, ChainLive(ChainOf(req.QueryString), req.QueryString["step"])); return;
                case "GET /api/sequence/step": Json(res, 200, ChainStep(ChainOf(req.QueryString), req.QueryString["step"])); return;
                case "POST /api/advice": Json(res, 200, AdviceKeep(body)); return;
                case "GET /api/advisor": Json(res, 200, AdvisorNow()); return;
                case "POST /api/chat": Chat(res, body, owner, pageEdit && fromPhone == null); return;
                case "POST /api/rate": Json(res, 200, Rate(body, owner)); return;
                case "POST /api/chat/bye": Goodbye(KeyOf(owner, body?["session"]?.ToString())); Json(res, 200, new JsonObject()); return;
                case "POST /api/chat/add": Json(res, 200, ChatAdd(body, owner)); return;
                case "POST /api/chat/stop": Json(res, 200, ChatStop(body, owner)); return;
                case "GET /api/conversations": Json(res, 200, new JsonObject { ["conversations"] = new JsonArray(conversations.List(owner, req.QueryString["q"]).ToArray<JsonNode>()) }); return;
                case "GET /api/conversation": Json(res, 200, Conversation(owner, req.QueryString["id"])); return;
                case "POST /api/conversation/rename": Json(res, 200, ConversationRename(owner, body)); return;
                case "POST /api/conversation/delete": Json(res, 200, ConversationDelete(owner, body?["id"]?.ToString())); return;
                case "POST /api/conversation/compact": Json(res, 200, ConversationCompact(owner, body?["id"]?.ToString(), Lang(body?["lang"]?.ToString()))); return;
                default:
                    if (req.HttpMethod == "GET" && path.StartsWith("/doc/")) { Document(res, path[5..]); return; }
                    if (req.HttpMethod == "GET" && path.StartsWith("/pdf/")) { DocPdf(res, path[5..], Lang(req.QueryString["lang"])); return; }
                    if (req.HttpMethod == "GET" && path.StartsWith("/print/")) { Page(res); return; }
                    if (req.HttpMethod == "GET" && path.StartsWith("/s/") && DiagLabels.IsId(path[3..])) { Page(res); return; }
                    if (req.HttpMethod == "GET" && path.StartsWith("/p/") && DiagPages.IsName(path[3..])) { Page(res); return; }
                    Send(res, 404, "text/plain", "not found"); return;
            }
        }
        catch (ArgumentException ex) { Try(() => Json(res, 400, Err(ex.Message))); }
        catch (Exception ex) { Log.Error("web Advisor: " + ex); Try(() => Json(res, 500, Err(ex.InnerException?.Message ?? ex.Message))); }
        finally { Try(() => res.Close()); }
    }

    static void Try(Action a) { try { a(); } catch { } }

    static JsonObject Err(string m) => new() { ["error"] = m };

    // the resolver: without it a number added as itself (JsonArray.Add(12.5)) cannot be written, e.g. the edges of a trace
    static readonly JsonSerializerOptions JsonOut = new() { TypeInfoResolver = new System.Text.Json.Serialization.Metadata.DefaultJsonTypeInfoResolver(), Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    static void Send(HttpListenerResponse res, int status, string type, string text)
    {
        var b = Encoding.UTF8.GetBytes(text);
        res.StatusCode = status; res.ContentType = type + "; charset=utf-8"; res.ContentLength64 = b.Length;
        res.OutputStream.Write(b, 0, b.Length);
    }

    static void Json(HttpListenerResponse res, int status, JsonNode o) => Send(res, status, "application/json", o.ToJsonString(JsonOut));

    void Page(HttpListenerResponse res)
    {
        res.Headers["Content-Security-Policy"] = DiagRequests.ContentSecurityPolicy(frameAncestors);
        Asset(res, "diag-index.html", "text/html");
    }

    static void Asset(HttpListenerResponse res, string resource, string type) => Send(res, 200, type, Resource(resource));

    static string Resource(string resource)
    {
        using var st = typeof(DiagServer).Assembly.GetManifestResourceStream(resource) ?? throw new Exception(resource + " missing in the build");
        return new StreamReader(st, Encoding.UTF8).ReadToEnd();
    }

    void OwnCss(HttpListenerResponse res)
    {
        var css = style == null ? "" : style.Read();
        Send(res, css == null ? 503 : 200, "text/css", css ?? "");       // not readable now: the page keeps the last look
    }

    /// <summary>null = the built-in look.</summary>
    JsonObject Style()
    {
        if (style == null) return null;
        var (stamp, error) = style.Look();
        return new JsonObject { ["file"] = style.Name, ["stamp"] = stamp, ["error"] = error };
    }

    static void Picture(HttpListenerResponse res, string resource)
    {
        using var st = typeof(DiagServer).Assembly.GetManifestResourceStream(resource) ?? throw new Exception(resource + " missing in the build");
        res.StatusCode = 200; res.ContentType = "image/png"; res.ContentLength64 = st.Length;
        st.CopyTo(res.OutputStream);
    }

    // ------------------------------------------------------------------ pages of building blocks (DiagPages.cs)
    /// <summary>The language the person chose on the page; without a choice the one of the settings.</summary>
    readonly string startLang; readonly List<string> langs;
    /// <summary>The language a page asks for, when it is one of those to choose from.</summary>
    string Lang(string asked) => langs.Contains(asked) ? asked : startLang;

    JsonObject PageList(string lang)
    {
        var builtIn = ControllerPage(lang);
        var a = new JsonArray();
        foreach (var (name, title, error) in DiagPages.List(pagesDir, lang))
            a.Add(new JsonObject { ["name"] = name, ["title"] = title, ["error"] = error });
        if (!DiagPages.Exists(pagesDir, DiagPages.ControllerPage)) a.Add(new JsonObject { ["name"] = DiagPages.ControllerPage, ["title"] = builtIn["title"]!.ToString(), ["builtIn"] = true });
        return new JsonObject { ["edit"] = pageEdit, ["pages"] = a };
    }

    /// <summary>The built-in page, with a part for each PLC when there are several.</summary>
    JsonObject ControllerPage(string lang) => Texts.Controller(lang, Running().Select(p => (p.Port == plcPort ? (int?)null : p.Port, PlcName(p.Port) ?? "PLC " + p.Port)).ToList());

    JsonObject PageGet(string name, string lang)
    {
        bool builtIn = name == DiagPages.ControllerPage && !DiagPages.Exists(pagesDir, name);
        var page = builtIn ? ControllerPage(lang) : DiagPages.Load(pagesDir, name);
        return new JsonObject { ["name"] = name, ["builtIn"] = builtIn, ["page"] = page, ["shown"] = DiagPages.In(page, lang), ["translate"] = !builtIn && DiagPages.NeedsTranslation(page, langs) };
    }

    readonly SemaphoreSlim translating = new(1, 1);

    DiagTexts texts;
    /// <summary>One folder for all projects: these are the texts of TcAgent, not of a machine.</summary>
    DiagTexts Texts => texts ??= new DiagTexts(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TcAgent", "web-advisor", "languages"), Resource("diag-texts.js"));

    /// <summary>The texts of the page in a language a person added; missing = how many are still English.</summary>
    JsonObject Language(string asked)
    {
        var lang = Lang(asked);
        var file = Texts.Load(lang, out var error);
        return new JsonObject { ["lang"] = lang, ["texts"] = Texts.ForPage(file, lang), ["missing"] = Texts.Missing(file, lang).Count, ["chat"] = chatOn, ["problem"] = error };
    }

    /// <summary>Has the agent translate what is missing. The person allowed that by adding the language in the settings.</summary>
    JsonObject LanguageTranslate(string lang)
    {
        if (DiagTexts.BuiltIn(lang)) throw new ArgumentException("this language is built in");
        if (!chatOn) throw new ArgumentException("the chat is switched off (--no-chat)");
        // two pages may ask at once: the second one waits and finds the work done
        if (!translating.Wait(TimeSpan.FromMinutes(5))) throw new ArgumentException("another translation is still running");
        try
        {
            var file = Texts.Load(lang, out var error);
            if (error != null) throw new ArgumentException(error);           // corrected by hand and broken: never written over
            var missing = Texts.Missing(file, lang);
            if (missing.Count > 0) Audit("page language", ok: true, lang);
            foreach (var part in missing.Chunk(80))
            {
                var english = part.Select(x => x.English).ToList();
                var request = DiagPages.TranslateRequest(file, english, new[] { lang }) + "\n\nThe same texts in German, only to show what is meant:\n" + new JsonArray(part.Select(x => (JsonNode)x.German).ToArray()).ToJsonString();
                file = DiagPages.Translated(file, english, new[] { lang }, AskOnce(request, lang));
                Texts.Save(lang, file);
            }
            return Language(lang);
        }
        finally { translating.Release(); }
    }

    /// <summary>One question to an agent of its own, without the chat of a page.</summary>
    string AskOnce(string request, string lang)
    {
        var answer = new StringBuilder(); string error = null;
        using (var chat = new DiagChat(solution, target, plcPort, lang, null, false, false))
            chat.Ask(request, e => { if (e["kind"]?.ToString() == "text") answer.Append(e["text"]); else if (e["kind"]?.ToString() == "error") error = e["text"]?.ToString(); }, () => { }, () => stopping);
        return error == null ? answer.ToString() : throw new ArgumentException(error);
    }

    /// <summary>Translates the texts of a saved page once and keeps them with it. A conversation of its own, so the one of the person does not know about it.</summary>
    JsonObject PageTranslate(string name, string lang)
    {
        MayEdit();
        if (!chatOn) throw new ArgumentException("the chat is switched off (--no-chat)");
        var before = DiagPages.Load(pagesDir, name);
        var texts = DiagPages.Untranslated(before, langs);
        if (texts.Count == 0) return new JsonObject { ["saved"] = name };
        if (!translating.Wait(0)) throw new ArgumentException(lang == "de" ? "Es wird gerade schon etwas übersetzt." : "Another translation is running right now.");
        try
        {
            Audit("page translate", ok: true, name);
            var answer = AskOnce(DiagPages.TranslateRequest(before, texts, langs), lang);
            lock (pagesGate)
            {
                // the page may have been changed meanwhile: what is new on it has no translation yet and stays as it is
                var now = DiagPages.Load(pagesDir, name);
                DiagPages.Save(pagesDir, name, DiagPages.Translated(now, texts, langs, answer));
            }
            return new JsonObject { ["saved"] = name };
        }
        finally { translating.Release(); }
    }

    /// <summary>errors = the page cannot be used; missing = symbols the PLC does not have (it can be saved, the values stay empty).</summary>
    JsonObject PageCheck(JsonNode page)
    {
        var r = DiagPages.Check(page);
        var o = new JsonObject { ["errors"] = Strings(r.Errors) };
        if (!r.Ok) return o;
        var noChain = r.Chains.Take(40).Select(c => { try { ChainOf(c.Instance, c.Pou, c.Port); return null; } catch (Exception ex) { return c.Instance + ": " + ex.Message; } }).Where(x => x != null).ToList();
        try { o["missing"] = Strings(MissingSymbols(r).Concat(noChain)); }
        catch (Exception ex) { o["missing"] = Strings(noChain); o["notChecked"] = "the PLC could not be asked: " + (ex.InnerException?.Message ?? ex.Message); }
        return o;
    }

    static JsonArray Strings(IEnumerable<string> l) => new(l.Select(x => (JsonNode)x).ToArray());

    List<string> MissingSymbols(DiagPages.Result r)
    {
        var bad = new List<string>();
        foreach (var g in r.Symbols.Take(500).Select(n => (Name: n, Value: true)).Concat(r.Roots.Take(100).Select(n => (Name: n, Value: false)))
                           .Select(x => (x.Name, x.Value, At: DiagRequests.SplitPlc(x.Name))).GroupBy(x => x.At.Port ?? plcPort))
            Ads(g.Key, (c, syms) =>
            {
                foreach (var x in g)
                    if (!syms.TryGetInstance(x.At.Path, out var s)) bad.Add(x.Name + ": not found in the PLC" + (Running().Count > 1 ? $" on port {g.Key}" : ""));
                    else if (x.Value && s.DataType is IStructType or IArrayType) bad.Add(x.Name + ": a structure or an array, name one of its members");
                return 0;
            });
        return bad;
    }

    void MayEdit() { if (!pageEdit) throw new ArgumentException("pages cannot be changed here (--no-page-edit)"); }

    /// <summary>overwrite = replace the page of this name; fresh = a new page, under another name when this one is taken.</summary>
    JsonObject PageSave(JsonObject b)
    {
        MayEdit();
        if (b?["page"] is not JsonObject page) throw new ArgumentException("no page");
        var name = b["name"]?.ToString() is { Length: > 0 } n ? n : DiagPages.Slug(page["title"]?.ToString());
        bool Is(string key) => b[key] is JsonValue v && v.TryGetValue<bool>(out var on) && on;
        var overwrite = Is("overwrite");
        lock (pagesGate)
        {
            if (Is("fresh")) name = DiagPages.FreeName(pagesDir, name);
            if (!overwrite && DiagPages.Exists(pagesDir, name)) return new JsonObject { ["exists"] = name };
            DiagPages.Save(pagesDir, name, page);
        }
        Audit("page save", ok: true, name);
        return new JsonObject { ["saved"] = name };
    }

    JsonObject PageDelete(string name)
    {
        MayEdit();
        lock (pagesGate) DiagPages.Delete(pagesDir, name);
        Audit("page delete", ok: true, name);
        return new JsonObject { ["deleted"] = name };
    }

    readonly object pagesGate = new();

    // the questions a person has kept (DiagPrompts.cs)
    JsonObject Prompts()
    {
        lock (pagesGate)
            return new JsonObject { ["prompts"] = new JsonArray(DiagPrompts.List(pagesDir).Select(p => (JsonNode)new JsonObject { ["name"] = p.Name, ["text"] = p.Text }).ToArray()) };
    }

    JsonObject PromptSave(JsonObject b)
    {
        MayEdit();
        var name = b?["name"]?.ToString();
        lock (pagesGate) DiagPrompts.Save(pagesDir, name, b?["text"]?.ToString());
        Audit("question save", ok: true, name);
        return Prompts();
    }

    JsonObject PromptDelete(string name)
    {
        MayEdit();
        lock (pagesGate) DiagPrompts.Delete(pagesDir, name);
        Audit("question delete", ok: true, name);
        return Prompts();
    }

    /// <summary>The members of a structure or an array that have a value of their own.</summary>
    JsonObject Members(string name)
    {
        var (at, root) = DiagRequests.SplitPlc(name);
        return Ads(at ?? plcPort, (c, syms) => Members(syms, root, at == null ? "" : at + ":"));
    }

    static JsonObject Members(ISymbolCollection<ISymbol> syms, string root, string prefix)
    {
        if (!syms.TryGetInstance(root, out var s)) throw new ArgumentException(root + ": not found in the PLC");
        var a = new JsonArray();
        bool more = false;
        foreach (ISymbol m in s.SubSymbols)
        {
            if (m.DataType is IStructType or IArrayType || m is not IValueSymbol) continue;
            if (a.Count == DiagRequests.MaxMembers) { more = true; break; }
            a.Add(new JsonObject { ["path"] = prefix + m.InstancePath, ["name"] = m.InstancePath.StartsWith(root, StringComparison.OrdinalIgnoreCase) ? m.InstancePath[root.Length..].TrimStart('.') : m.InstanceName,
                                   ["type"] = m.TypeName, ["comment"] = string.IsNullOrWhiteSpace(m.Comment) ? null : m.Comment.Trim() });
        }
        return new JsonObject { ["members"] = a, ["more"] = more };
    }

    // SSE: one "data:" line per event
    static void SseStart(HttpListenerResponse res)
    {
        res.StatusCode = 200; res.ContentType = "text/event-stream; charset=utf-8"; res.SendChunked = true;
        res.Headers["X-Accel-Buffering"] = "no";
    }

    static void SseSend(HttpListenerResponse res, JsonNode o)
    {
        var b = Encoding.UTF8.GetBytes("data: " + o.ToJsonString(JsonOut) + "\n\n");
        res.OutputStream.Write(b, 0, b.Length);
        res.OutputStream.Flush();
    }

    // ------------------------------------------------------------------ ADS (read only)
    /// <summary>The connection to one PLC of the target with its symbol table.</summary>
    sealed class Plc
    {
        public readonly object Gate = new();
        public AdsClient Client;
        public ISymbolCollection<ISymbol> Symbols;
        public List<SymbolSearch.Symbol> List;
        public int Version = -1;
        public void Drop() { try { Client?.Dispose(); } catch { } Client = null; Symbols = null; List = null; }
    }

    /// <summary>The port, or an ArgumentException when it is no PLC of the target.</summary>
    int Allowed(int adsPort) => DiagRequests.PortRefusal(adsPort, plcPort) is { } no ? throw new ArgumentException(no) : adsPort;

    T Ads<T>(int adsPort, Func<Plc, ISymbolCollection<ISymbol>, T> f)
    {
        Allowed(adsPort);
        var p = plcs.GetOrAdd(adsPort, _ => new Plc());
        lock (p.Gate)
        {
            for (int attempt = 0; ; attempt++)
                try
                {
                    if (p.Client == null || !p.Client.IsConnected)
                    {
                        p.Drop();
                        p.Client = new AdsClient { Timeout = 2000 };
                        p.Client.Connect(target.Equals("local", StringComparison.OrdinalIgnoreCase) ? AmsNetId.Local : AmsNetId.Parse(target), adsPort);
                    }
                    // a download or an online change moves the variables: load the symbols again, else a page that stays open
                    // would read the old addresses
                    var version = p.Client.ReadAny<byte>(DiagSymbols.VersionGroup, 0);
                    if (version != p.Version) { p.Symbols = null; p.List = null; p.Version = version; }
                    p.Symbols ??= SymbolLoaderFactory.Create(p.Client, new SymbolLoaderSettings(SymbolsLoadMode.VirtualTree)).Symbols;
                    return f(p, p.Symbols);
                }
                catch (AdsErrorException) when (attempt == 0) { p.Drop(); }
        }
    }

    // ------------------------------------------------------------------ the PLCs of the target
    // A solution can have several PLC projects, each with its own ADS port (851, 852 ...). All that run are read. A symbol of
    // another PLC than the one of the settings is written with its port in front: 852:MAIN.nStep.

    readonly object plcGate = new();
    List<(int Port, string State)> running = new();
    DateTime runningAt, factsAt;
    readonly ConcurrentDictionary<int, string> plcNames = new();
    volatile string codeFact;
    int factsBusy;

    /// <summary>The PLC of the settings first, then every other one that answers. Asked again after ten seconds.</summary>
    List<(int Port, string State)> Running()
    {
        lock (plcGate)
        {
            if (DateTime.Now - runningAt < TimeSpan.FromSeconds(10)) return running;
            using var r = new AdvisorReader(target);
            var l = new List<(int, string)> { (plcPort, r.State(plcPort)) };
            if (!r.State(10000).StartsWith("not readable"))      // else every port would wait for its timeout
                for (int p = DiagRequests.FirstPlcPort; p <= DiagRequests.LastPlcPort; p++)
                    if (p != plcPort && r.State(p) is { } st && !st.StartsWith("not readable")) l.Add((p, st));
            runningAt = DateTime.Now;
            return running = l;
        }
    }

    /// <summary>Names of the PLC projects and "does the project match" need the symbols, which takes seconds in a large project:
    /// once a minute in the background.</summary>
    void RefreshFacts(bool wait = false)
    {
        if (DateTime.Now - factsAt < TimeSpan.FromMinutes(1)) return;
        if (Interlocked.Exchange(ref factsBusy, 1) == 1) return;
        void Work()
        {
            try
            {
                foreach (var (p, _) in Running())
                    Try(() => plcNames[p] = Ads(p, (c, syms) => syms.TryGetInstance("TwinCAT_SystemInfoVarList._AppInfo.ProjectName", out var s) && s is IValueSymbol v ? v.ReadValue()?.ToString() : null) ?? "");
                if (solution != null)
                    using (var r = new AdvisorReader(target))
                    {
                        var all = Running().Select(p => { try { return AdvisorCode.Check(r, p.Port, solution); } catch (Exception ex) { return "not checked: " + ex.Message; } }).ToList();
                        codeFact = all.FirstOrDefault(x => x.StartsWith("CODE MAY NOT MATCH")) ?? all[0];
                    }
            }
            finally { factsAt = DateTime.Now; factsBusy = 0; }
        }
        if (wait) Work(); else System.Threading.Tasks.Task.Run(() => Try(Work));
    }

    string PlcName(int p) => plcNames.TryGetValue(p, out var n) && n.Length > 0 ? n : null;

    /// <summary>The PLCs in one line for the agent, or null when there is only one.</summary>
    string PlcsForAgent()
    {
        var l = Running();
        if (l.Count < 2) return null;
        Try(() => RefreshFacts(wait: true));
        return string.Join(", ", l.Select(p => $"{PlcName(p.Port) ?? "PLC"} on ADS port {p.Port}"));
    }

    JsonNode VoiceNow()
    {
        if (!voiceOn) return null;
        var v = DiagStt.Now(true);
        return new JsonObject { ["off"] = v.Off, ["leaves"] = v.Leaves, ["autoSend"] = v.AutoSend, ["maxSeconds"] = DiagVoice.MaxSeconds };
    }

    /// <summary>A recording of the page (16 kHz, mono, 16 bit) -> its text. Nothing of it is written to a file, the text neither.</summary>
    void Voice(HttpListenerRequest req, HttpListenerResponse res)
    {
        if (DiagVoice.Refusal(req.ContentType, req.Headers[DiagRequests.RequestHeader], req.ContentLength64) is { } no) { Json(res, 403, Err(no)); return; }
        if (DiagStt.Now(voiceOn).Off is { } off) { Json(res, 403, Err(off)); return; }
        using var m = new MemoryStream();
        var buf = new byte[81920];
        for (int n; (n = req.InputStream.Read(buf, 0, buf.Length)) > 0; m.Write(buf, 0, n))
            if (m.Length + n > DiagVoice.MaxBytes) { Json(res, 413, Err($"at most {DiagVoice.MaxSeconds} s")); return; }
        var pcm = m.ToArray(); var seconds = Math.Round(SpeechCore.Seconds(pcm), 1);
        if (seconds < 0.3) throw new ArgumentException("the recording is too short");
        var text = stt.Text(pcm[..(pcm.Length & ~1)]);
        Audit("voice input", ok: true, seconds + " s");
        Json(res, 200, new JsonObject { ["text"] = text });
    }

    // ------------------------------------------------------------------ phones (DiagPhone.cs)
    JsonObject PhoneNow()
    {
        var o = phone is { Ended: false } p ? p.State() : new JsonObject { ["open"] = false };
        o["allowed"] = set.Phone != "0";
        return o;
    }

    /// <summary>For a phone that shall not warn. Only here at the PC: over the connection it is meant to secure, somebody could put his own in its place.</summary>
    void PhoneCertificate(HttpListenerResponse res)
    {
        if (phone is not { Ended: false } p) throw new ArgumentException("the access for phones is not open");
        res.Headers["Content-Disposition"] = "attachment; filename=\"tcagent-web-advisor.crt\"";
        res.StatusCode = 200; res.ContentType = "application/x-x509-ca-cert"; res.ContentLength64 = p.Authority.Length; res.OutputStream.Write(p.Authority);
    }

    /// <summary>A person pressed Connect a phone: opens the gate if it is closed, and a new code.</summary>
    JsonObject PhoneCode()
    {
        if (set.Phone == "0") throw new ArgumentException("phones are switched off (TcAgent settings, page Web Advisor)");
        lock (stt)
            if (phone is not { Ended: false }) phone = new DiagPhone(port, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TcAgent", "web-advisor", "phone-certificate.pfx"), set.PhoneAddress, set.PhonePort, set.Phone == "chat", (what, detail) => Audit(what, ok: true, detail));
        var o = phone.NewCode();
        foreach (var (k, v) in PhoneNow()) o[k] = v?.DeepClone();
        return o;
    }

    JsonObject Health(string fromPhone = null)
    {
        var o = Facts();
        o["phone"] = fromPhone; o["phones"] = fromPhone == null && set.Phone != "0";
        if (fromPhone != null) { o["orders"] = false; if (fromPhone == "view") { o["chat"] = false; o["chatOff"] = "views only (phone)"; o["docs"] = false; o["voice"] = null; } }
        return o;
    }

    JsonObject Facts()
    {
        RefreshFacts();
        var all = Running();
        using var r = new AdvisorReader(target);
        return new JsonObject
        {
            ["version"] = Program.ServerVersion, ["target"] = target, ["plcPort"] = plcPort, ["readOnly"] = true,
            ["project"] = solution == null ? null : Path.GetFileName(solution), ["language"] = startLang, ["languages"] = new JsonArray(langs.Select(l => (JsonNode)new JsonObject { ["code"] = l, ["name"] = DiagLang.Own(l) }).ToArray()),
            ["io"] = solution != null, ["docs"] = docsOn, ["voice"] = VoiceNow(), ["style"] = Style(), ["chat"] = chatOn && CliAdvisor.Resolve("claude") != null, ["chatOff"] = !chatOn ? "switched off (--no-chat)" : CliAdvisor.Resolve("claude") == null ? "Claude Code (claude) not found in PATH" : null,
            ["runtime"] = r.State(10000), ["plc"] = r.State(plcPort), ["code"] = codeFact,
            ["plcs"] = new JsonArray(all.Select(p => (JsonNode)new JsonObject { ["port"] = p.Port, ["state"] = p.Port == plcPort ? r.State(p.Port) : p.State, ["name"] = PlcName(p.Port) }).ToArray())
        };
    }

    JsonObject Symbols(string q, bool refresh)
    {
        var (only, words) = DiagRequests.SplitPlc(q ?? "");
        var found = new List<(int Port, SymbolSearch.Symbol Symbol)>();
        int total = 0; bool full = false; Exception failed = null;
        var asked = only is { } o ? new List<int> { o } : Running().Select(p => p.Port).ToList();
        foreach (var p in asked)
            try
            {
                var list = Ads(p, (c, syms) => c.List != null && !refresh ? c.List : c.List = DiagSymbols.Walk(syms));
                var r = SymbolSearch.Find(list, words, DiagRequests.MaxSymbolHits);
                total += list.Count;
                if (r.Hits.Count == 0 || r.Partial && full) continue;
                if (!r.Partial && !full) { found.Clear(); full = true; }       // a full match in one PLC beats parts in another
                found.AddRange(r.Hits.Select(x => (p, x)));
            }
            catch (Exception ex) { failed = ex; }
        if (total == 0 && failed != null) throw failed;
        var hits = found.OrderBy(x => x.Symbol.Path.Count(c => c == '.')).Take(DiagRequests.MaxSymbolHits).Select(x => (JsonNode)new JsonObject
        {
            ["path"] = (x.Port == plcPort ? "" : x.Port + ":") + x.Symbol.Path, ["type"] = x.Symbol.Type,
            ["comment"] = string.IsNullOrWhiteSpace(x.Symbol.Comment) ? null : x.Symbol.Comment.Trim(), ["plc"] = asked.Count > 1 ? PlcName(x.Port) ?? x.Port.ToString() : null
        }).ToArray();
        return new JsonObject { ["total"] = total, ["hits"] = new JsonArray(hits) };
    }

    /// <summary>The values in the order of the names. A PLC that does not answer costs only its own values; when none answers, it throws.</summary>
    JsonObject Read(List<string> names)
    {
        var values = new JsonObject[names.Count];
        var groups = names.Select((n, i) => (Index: i, At: DiagRequests.SplitPlc(n))).GroupBy(x => x.At.Port ?? plcPort).ToList();
        int failed = 0;
        foreach (var g in groups)
            try { Ads(g.Key, (c, syms) => { foreach (var x in g) values[x.Index] = ReadOne(syms, names[x.Index], x.At.Path); return 0; }); }
            catch (Exception ex) when (++failed < groups.Count)
            {
                foreach (var x in g) values[x.Index] = new JsonObject { ["path"] = names[x.Index], ["error"] = $"PLC on port {g.Key}: {ex.InnerException?.Message ?? ex.Message}" };
            }
        return new JsonObject { ["time"] = DateTime.Now.ToString("HH:mm:ss.fff"), ["values"] = new JsonArray(values) };
    }

    static JsonObject ReadOne(ISymbolCollection<ISymbol> syms, string name, string path)
    {
        var j = new JsonObject { ["path"] = name };
        try
        {
            if (syms.TryGetInstance(path, out var s) && s is IValueSymbol v)
            {
                if (s.Property() is { } p) { j["error"] = AdsProperty.Short(p); return j; }
                var val = v.ReadValue();
                if (s.DataType is IEnumType et && val != null)
                    foreach (var ev in et.EnumValues) if (Convert.ToInt64(ev.Primitive) == Convert.ToInt64(val)) { val = ev.Name; break; }
                j["value"] = DiagRequests.Value(val); j["type"] = s.TypeName;
                if (!string.IsNullOrWhiteSpace(s.Comment)) j["comment"] = s.Comment.Trim();
            }
            else j["error"] = "not found in the PLC";
        }
        catch (Exception ex) { j["error"] = ex.Message; }
        return j;
    }

    void Stream(HttpListenerResponse res, List<string> names, int ms)
    {
        ms = DiagRequests.StreamInterval(ms, names.Count);
        // each open stream holds a thread and reads from the PLC
        if (Interlocked.Increment(ref streams) > DiagRequests.MaxStreams)
        {
            Interlocked.Decrement(ref streams);
            Json(res, 503, Err($"at most {DiagRequests.MaxStreams} live views at a time - close another page"));
            return;
        }
        try
        {
            SseStart(res);
            while (!stopping)
            {
                JsonObject e;
                try { e = Read(names); }
                catch (Exception ex) { e = Err(ex.InnerException?.Message ?? ex.Message); }     // PLC away: the page says so, and it goes on when it is back
                SseSend(res, e);
                Thread.Sleep(e["error"] != null ? Math.Max(ms, 2000) : ms);
            }
        }
        catch (HttpListenerException) { }       // the page closed the stream
        catch (IOException) { }
        finally { Interlocked.Decrement(ref streams); }
    }

    int streams;

    // ------------------------------------------------------------------ traces (polling; cycle-exact with ADS notifications: #551)
    JsonObject TraceStart(JsonObject b)
    {
        if (traces.Values.Count(t => !t.Done) >= DiagRequests.MaxParallelTraces) throw new ArgumentException($"at most {DiagRequests.MaxParallelTraces} traces at a time");
        var vars = b?["vars"] is JsonArray a ? a.Select(x => x?.ToString()) : new[] { b?["vars"]?.ToString() };
        int? I(string k) => b?[k] is JsonValue v && v.TryGetValue<int>(out var i) ? i : null;
        var (names, interval, seconds) = DiagRequests.TraceSettings(vars, I("intervalMs"), I("seconds"));
        foreach (var n in names) Allowed(DiagRequests.SplitPlc(n).Port ?? plcPort);
        var t = new DiagRequests.Trace { Id = "T-" + Guid.NewGuid().ToString("N")[..8], Names = names, IntervalMs = interval, Seconds = seconds, Started = DateTime.Now };
        traces[t.Id] = t;
        foreach (var old in traces.Values.Where(x => x.Done).OrderByDescending(x => x.Started).Skip(10).ToList()) traces.TryRemove(old.Id, out _);
        Audit("trace", ok: true, $"{t.Id}: {string.Join(", ", names)}, {interval} ms, {seconds} s");
        new Thread(() => Record(t)) { IsBackground = true, Name = "trace " + t.Id }.Start();
        return new JsonObject { ["id"] = t.Id };
    }

    void Record(DiagRequests.Trace t)
    {
        var clients = new List<AdsClient>();        // of its own, so a trace does not wait for the live values
        try
        {
            var vs = new IValueSymbol[t.Names.Count];
            foreach (var g in t.Names.Select((n, i) => (Index: i, At: DiagRequests.SplitPlc(n))).GroupBy(x => x.At.Port ?? plcPort))
            {
                var c = new AdsClient { Timeout = 2000 };
                clients.Add(c);
                c.Connect(target.Equals("local", StringComparison.OrdinalIgnoreCase) ? AmsNetId.Local : AmsNetId.Parse(target), g.Key);
                var syms = SymbolLoaderFactory.Create(c, new SymbolLoaderSettings(SymbolsLoadMode.VirtualTree)).Symbols;
                foreach (var x in g) vs[x.Index] = syms.TryGetInstance(x.At.Path, out var s) && s.Property() == null ? s as IValueSymbol : null;
            }
            if (vs.All(v => v == null)) throw new Exception("none of the symbols was found in the PLC");
            var sw = Stopwatch.StartNew();
            long next = 0;
            while (!t.Stopped && !stopping && sw.ElapsedMilliseconds < t.Seconds * 1000L)
            {
                var row = new double[vs.Length + 1];
                row[0] = sw.ElapsedMilliseconds;
                for (int i = 0; i < vs.Length; i++)
                {
                    try { row[i + 1] = vs[i] == null ? double.NaN : DiagRequests.Number(vs[i].ReadValue()); } catch { row[i + 1] = double.NaN; }
                }
                lock (t.Rows) t.Rows.Add(row);
                next += t.IntervalMs;
                var wait = next - sw.ElapsedMilliseconds;
                if (wait > 0) Thread.Sleep((int)wait); else next = sw.ElapsedMilliseconds;
            }
        }
        catch (Exception ex) { t.Error = ex.InnerException?.Message ?? ex.Message; }
        finally { t.Done = true; foreach (var c in clients) Try(c.Dispose); }
    }

    DiagRequests.Trace TraceOf(string id) => id != null && traces.TryGetValue(id, out var t) ? t : throw new ArgumentException("no such trace: " + id);

    JsonObject TraceStop(string id) { TraceOf(id).Stopped = true; return new JsonObject { ["id"] = id, ["stopped"] = true }; }

    JsonObject TraceGet(string id)
    {
        var t = TraceOf(id);
        var o = DiagRequests.Evaluate(t);
        o["names"] = new JsonArray(t.Names.Select(n => (JsonNode)n).ToArray());
        o["points"] = DiagRequests.Points(t, 1500);
        return o;
    }

    void TraceCsv(HttpListenerResponse res, string id)
    {
        var t = TraceOf(id);
        res.Headers["Content-Disposition"] = $"attachment; filename=\"tcagent-trace-{t.Started:yyyyMMdd-HHmmss}.csv\"";
        Send(res, 200, "text/csv", DiagRequests.Csv(t));
    }

    // ------------------------------------------------------------------ condition and Advisor
    JsonObject Condition(JsonObject b)
    {
        var text = b?["text"]?.ToString();
        if (string.IsNullOrWhiteSpace(text) || text.Length > 2000) throw new ArgumentException("the condition (at most 2000 characters)");
        string S(string k) => b?[k]?.ToString() is { Length: > 0 } v ? v.Trim() : null;
        if (S("pou") != null && solution == null) throw new ArgumentException("a POU needs the project: start with --solution");
        index ??= solution != null ? SymbolResolve.Index(solution) : new ProjectIndex();
        // which PLC: the property port, else a port in front of the instance (852:MAIN.fbStation) or of the condition
        var (at, instance) = S("instance") is { } i ? DiagRequests.SplitPlc(i) : (null, null);
        var (front, condition) = DiagRequests.SplitPlc(text.Trim());
        int port = b["port"] is JsonValue pv && pv.TryGetValue<int>(out var pn) && pn is > 0 and < 65536 ? pn : at ?? front ?? plcPort;
        using var w = new ConditionWatch(condition, index, S("pou"), S("method"), instance, target, Allowed(port));
        return w.Cycle();
    }

    // ------------------------------------------------------------------ step chains (DiagSequence.cs)
    /// <summary>A chain that is looked at: its chart from the project file, and a thread that notes which step is active while a page
    /// asks. It goes on for ten minutes after the last question, so a page that is opened again still knows the way.</summary>
    sealed class Chain
    {
        public DiagSequence Chart; public SeqHistory History;
        public string File, Instance; public int Port; public DateTime Written, Asked = DateTime.Now;
        public string Error, Unknown, Source; public bool Follows, Looked;
        public string Key => Port + ":" + Instance;
        public JsonObject ToJson() => new() { ["pou"] = Chart.Pou, ["instance"] = Instance, ["port"] = Port, ["initial"] = Chart.Initial, ["chart"] = Chart.ToJson() };
    }

    const int MaxChains = 12;
    static readonly TimeSpan ChainRests = TimeSpan.FromMinutes(10);
    readonly Dictionary<string, Chain> chains = new(StringComparer.OrdinalIgnoreCase);

    Chain ChainOf(System.Collections.Specialized.NameValueCollection q) => ChainOf(q["instance"], q["pou"], int.TryParse(q["port"], out var p) ? p : null);

    Chain ChainOf(string name, string pou, int? askedPort)
    {
        if (solution == null) throw new ArgumentException("a step chain needs the project: start with --solution");
        var (at, instance) = DiagRequests.SplitPlc(DiagRequests.Symbols(new[] { name }, 1)[0]);
        int port = Allowed(askedPort ?? at ?? plcPort);
        lock (chains)
        {
            var key = port + ":" + instance;
            if (chains.TryGetValue(key, out var c))
            {
                if (File.Exists(c.File) && File.GetLastWriteTimeUtc(c.File) == c.Written && (string.IsNullOrEmpty(pou) || pou.Equals(c.Chart.Pou, StringComparison.OrdinalIgnoreCase))) { c.Asked = DateTime.Now; return c; }
                chains.Remove(key); index = null;             // the program was changed: read it again
            }
            foreach (var old in chains.Values.Where(x => DateTime.Now - x.Asked > ChainRests).ToList()) chains.Remove(old.Key);
            if (chains.Count >= MaxChains) chains.Remove(chains.Values.OrderBy(x => x.Asked).First().Key);
        }
        index ??= SymbolResolve.Index(solution);
        // the type of the instance: named by the page, a PROGRAM is its own, else the PLC knows it best (two projects can have the same names)
        var types = new List<string>();
        if (!string.IsNullOrWhiteSpace(pou)) types.Add(pou.Trim());
        else
        {
            if (!instance.Contains('.')) types.Add(instance);
            else try { types.Add(Ads(port, (cl, syms) => syms.TryGetInstance(instance, out var s) ? s.TypeName : null)); } catch { }      // no PLC: the declarations have to do
            types.Add(SymbolResolve.TypeOf(index, instance));
        }
        foreach (var type in types.Where(t => t != null).Select(t => t.Split('.').Last()).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (!type.All(ch => char.IsLetterOrDigit(ch) || ch == '_')) continue;
            foreach (var f in Directory.EnumerateFiles(solution, type + ".TcPOU", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, MatchCasing = MatchCasing.CaseInsensitive }))
            {
                var written = File.GetLastWriteTimeUtc(f);
                if (DiagSequence.Parse(File.ReadAllText(f)) is not { } chart) continue;
                var c = new Chain { Chart = chart, History = new SeqHistory(chart), File = f, Written = written, Instance = instance, Port = port };
                lock (chains) return chains.TryGetValue(c.Key, out var there) ? there : chains[c.Key] = c;
            }
        }
        throw new ArgumentException(types.Any(t => t != null) ? $"{types.First(t => t != null)} is not a step chain in SFC of this project" : "no function block with this path in the project");
    }

    bool Kept(Chain c) { lock (chains) return !stopping && DateTime.Now - c.Asked < ChainRests && chains.TryGetValue(c.Key, out var now) && now == c; }

    /// <summary>Which step is active, twenty times a second: the flag SFCCurrentStep, or the step variables (N10.x) when the PLC
    /// shows them - these name all steps of parallel branches.</summary>
    void Follow(Chain c)
    {
        AdsClient client = null;
        try
        {
            while (Kept(c))
                try
                {
                    client = new AdsClient { Timeout = 2000 };
                    client.Connect(target.Equals("local", StringComparison.OrdinalIgnoreCase) ? AmsNetId.Local : AmsNetId.Parse(target), c.Port);
                    var version = client.ReadAny<byte>(DiagSymbols.VersionGroup, 0);
                    var syms = SymbolLoaderFactory.Create(client, new SymbolLoaderSettings(SymbolsLoadMode.VirtualTree)).Symbols;
                    IValueSymbol Sym(string member) => syms.TryGetInstance(c.Instance + "." + member, out var s) ? s as IValueSymbol : null;
                    var flag = Sym("SFCCurrentStep");
                    var bits = flag == null || c.Chart.HasParallel ? c.Chart.Steps.Select(s => (s.Name, X: Sym(s.Name + ".x"))).Where(s => s.X != null).ToList() : new();
                    if (bits.Count < c.Chart.Steps.Count) bits.Clear();
                    c.Source = bits.Count > 0 ? "steps" : flag != null ? "flag" : null;
                    c.Looked = true;
                    if (c.Source == null)
                    {
                        c.Error = null;
                        for (int i = 0; i < 100 && Kept(c); i++) Thread.Sleep(100);          // perhaps it is switched on and loaded meanwhile
                        client.Dispose(); continue;
                    }
                    for (int n = 0; Kept(c); n++)
                    {
                        if (n % 40 == 0 && client.ReadAny<byte>(DiagSymbols.VersionGroup, 0) != version) { lock (c.History) c.History.Lost(); break; }
                        var on = bits.Count > 0 ? bits.Where(b => b.X.ReadValue() is true).Select(b => b.Name).ToList()
                                                : flag.ReadValue() is string { Length: > 0 } s ? new List<string> { s.Trim() } : new List<string>();
                        c.Unknown = on.FirstOrDefault(x => c.Chart.Step(x) == null);
                        lock (c.History) c.History.Seen(DateTime.Now, on);
                        c.Error = null;
                        Thread.Sleep(bits.Count > 0 ? 200 : 50);
                    }
                    client.Dispose();
                }
                catch (Exception ex)
                {
                    c.Error = ex.InnerException?.Message ?? ex.Message;
                    lock (c.History) c.History.Lost();
                    Try(() => client?.Dispose());
                    for (int i = 0; i < 20 && Kept(c); i++) Thread.Sleep(100);
                }
        }
        finally { Try(() => client?.Dispose()); lock (chains) c.Follows = false; }
    }

    JsonObject ChainLive(Chain c, string step)
    {
        lock (chains)
            if (!c.Follows) { c.Follows = true; new Thread(() => Follow(c)) { IsBackground = true, Name = "chain " + c.Key }.Start(); }
        JsonObject o;
        lock (c.History) o = c.History.ToJson(DateTime.Now, step);
        o["error"] = c.Error; o["unknown"] = c.Unknown; o["source"] = c.Looked ? c.Source ?? "none" : null;
        o["file"] = c.Written.Ticks.ToString();                                        // another one: the page draws the chart again
        return o;
    }

    /// <summary>One step in detail: for each way out what must be TRUE and what is missing now, its code with the values.</summary>
    JsonObject ChainStep(Chain c, string name)
    {
        var step = c.Chart.Step(name ?? "") ?? throw new ArgumentException("no step of this name");
        index ??= SymbolResolve.Index(solution);
        var o = new JsonObject { ["name"] = step.Name, ["title"] = DiagSequence.Title(step), ["codeOn"] = codeOn };
        var blocks = new List<(string Kind, string Name, string Code)>();
        foreach (var (kind, action) in new[] { ("entry", step.Entry), ("action", step.Action), ("exit", step.Exit) })
            if (action != null && c.Chart.Actions.TryGetValue(action, out var code)) blocks.Add((kind, action, code));
        var ways = c.Chart.Ways(step.Name).Select(w => (Way: w, Text: c.Chart.Expression(w.Transition), Wait: c.Chart.WaitsFor(step, w.Transition))).ToList();
        var looks = ways.Select(_ => (JsonObject)null).ToList(); var holds = new List<bool?>(); var vars = new JsonArray();
        try
        {
            Ads(c.Port, (client, syms) =>
            {
                JsonObject Cycle(string text)
                {
                    try { using var w = new ConditionWatch(text, index, c.Chart.Pou, null, c.Instance, client.Client, syms); return w.Cycle(); }
                    catch (Exception ex) when (ex is not AdsErrorException) { return Err(ex.Message); }
                }
                holds.Clear(); vars.Clear();
                for (int i = 0; i < ways.Count; i++)
                {
                    looks[i] = Cycle(ways[i].Wait.Condition);
                    var self = ways[i].Wait.Derived ? Cycle(ways[i].Text) : looks[i];
                    holds.Add(self["result"] is JsonValue v && v.TryGetValue<bool>(out var on) ? on : null);
                }
                if (!codeOn) return 0;
                using var look = new ConditionWatch("TRUE", index, c.Chart.Pou, null, c.Instance, client.Client, syms);
                foreach (var op in blocks.Select(b => b.Code).Concat(ways.Select(w => w.Text)).Where(t => t != null)
                                         .SelectMany(t => { try { return SymbolResolve.Operands(index, c.Chart.Pou, null, c.Instance, t); } catch (StSyntaxException) { return new List<ResolvedOperand>(); } })
                                         .Where(x => x.Path != null && !x.Constant).GroupBy(x => x.Text, StringComparer.OrdinalIgnoreCase).Select(g => g.First()).Take(80))
                {
                    if (syms.TryGetInstance(op.Path, out var s) && s.DataType is IStructType or IArrayType) continue;       // a whole structure has no value to show
                    var j = look.Look(op, out _);
                    if (j["error"] == null && j["whole"] == null) { j["path"] = (c.Port == plcPort ? "" : c.Port + ":") + j["path"]; vars.Add(j); }
                }
                return 0;
            });
        }
        catch (Exception ex) { o["error"] = ex.InnerException?.Message ?? ex.Message; }
        // the parts that hold the step, to mark their lines
        var holding = looks.Where(l => l?["missing"] is JsonArray { Count: > 0 })
            .SelectMany(l => l["missing"][0].AsArray().Select(m => l["atoms"][(int)m["atom"]]["text"].ToString())).Distinct().ToList();
        o["ways"] = new JsonArray(ways.Select((w, i) => (JsonNode)new JsonObject
        {
            ["to"] = new JsonArray(w.Way.To.Select(t => (JsonNode)new JsonObject { ["name"] = t, ["title"] = c.Chart.Step(t) is { } s ? DiagSequence.Title(s) : t }).ToArray()),
            ["jump"] = w.Way.Jump, ["id"] = w.Way.Transition.Id, ["text"] = w.Text, ["condition"] = w.Wait.Condition, ["derived"] = w.Wait.Derived,
            ["holds"] = i < holds.Count ? holds[i] : null, ["look"] = looks[i]
        }).ToArray());
        if (!codeOn) return o;
        var names = vars.Select(v => v["text"].ToString()).ToList();
        o["vars"] = vars;
        o["code"] = new JsonArray(blocks.Select(b => (JsonNode)new JsonObject { ["kind"] = b.Kind, ["name"] = b.Name, ["lines"] = b.Code == null ? null : DiagSequence.Lines(b.Code, names, holding) })
            .Concat(ways.Select(w => (JsonNode)new JsonObject { ["kind"] = "way", ["name"] = w.Way.Transition.Id, ["lines"] = DiagSequence.Lines(DiagSequence.Spread(w.Text), names, holding) })).ToArray());
        return o;
    }

    /// <summary>What the agent needs to explain a step or a chain: the chart, the step with its code, what it waits for and since when.</summary>
    string ChainFacts(JsonObject about)
    {
        int? port = about["port"] is JsonValue v && v.TryGetValue<int>(out var p) ? p : null;
        var c = ChainOf(about["instance"]?.ToString(), about["pou"]?.ToString(), port);
        JsonObject live;
        lock (c.History) live = c.History.ToJson(DateTime.Now);
        // for one step also what is missing right now, with the values
        var missing = new List<string>();
        if (c.Chart.Step(about["step"]?.ToString() ?? "") is { } step)
            foreach (var w in ChainStep(c, step.Name)["ways"].AsArray())
                if (w["look"]?["operands"] is JsonArray { Count: > 0 } ops)
                    missing.Add($"now, on to {string.Join(" + ", w["to"].AsArray().Select(t => t["name"]))}: " + string.Join(", ", ops.Where(o => o["constant"] == null)
                        .Select(o => $"{o["text"]}{(o["comment"] != null ? $" ({o["comment"]})" : "")} = {(o["error"] != null ? "not readable" : o["value"]?.ToJsonString(JsonOut))}").Distinct()));
        return c.Chart.Facts(c.Instance, c.Port, about["step"]?.ToString(), live, missing) + "\n";
    }

    JsonObject AdvisorNow()
    {
        var o = new JsonObject();
        var plugins = new List<(string, string)>();
        try { if (solution != null) plugins = Plugins.Usable(solution).Where(p => p.Ready).Select(p => (p.Id, p.Folder)).ToList(); } catch { }
        var signals = solution != null ? AdvisorWatch.Load(solution, plugins).signals : new List<AdvisorWatch.Signal>();
        using var r = new AdvisorReader(target);
        var ports = signals.Select(s => s.Port).Concat(Running().Select(p => p.Port)).Distinct().ToList();
        lock (advisorState)
            o["now"] = new JsonArray(AdvisorLook.Look(r, ports, signals, advisorState, DateTime.Now)
                .Select(f => (JsonNode)new JsonObject { ["text"] = f.Text, ["details"] = new JsonArray(f.Details.Select(d => (JsonNode)d).ToArray()) }).ToArray());
        o["signals"] = signals.Count;
        if (solution != null)
            try { o["open"] = new JsonArray(Advisor.Load(solution).Where(i => i.State == "open").OrderByDescending(i => i.Time).Take(20).Select(i => (JsonNode)Advisor.ToJson(i)).ToArray()); }
            catch (Exception ex) { o["openError"] = ex.Message; }
        return o;
    }

    /// <summary>An order from the chat becomes an advice of the project - because a person pressed the button.</summary>
    JsonObject AdviceKeep(JsonObject b)
    {
        if (solution == null) throw new ArgumentException("the order belongs to a project: start with --solution");
        var it = Advisor.Record(solution, DiagAdvice.ForHandOver(DiagAdvice.Read(b)));
        Audit("order handed over", ok: true, it.Id + " " + it.Finding);
        return new JsonObject { ["id"] = it.Id };
    }

    // ------------------------------------------------------------------ the reference documents (DiagDocs.cs)
    readonly object docsGate = new();
    readonly string docFolder;
    sealed record Doc(string Path, string Category, DiagNotes.Note Note)
    {
        public string Name => Note?.Title ?? System.IO.Path.GetFileName(Path);
    }
    Dictionary<string, Doc> docs = new();
    DateTime docsAt;
    string NotesFolder => DiagNotes.Folder(docFolder, solution, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TcAgent"));

    /// <summary>The registered documents by id; looked at again after a minute (a folder can be a slow network drive).</summary>
    Dictionary<string, Doc> Docs()
    {
        if (!docsOn) throw new ArgumentException("the reference documents are switched off (TcAgent settings, page Web Advisor)");
        lock (docsGate)
        {
            if (DateTime.Now - docsAt > TimeSpan.FromMinutes(1))
            {
                docs = Knowledge.DocumentsIn(solution).Where(d => DiagDocs.ForPeople(d.Value.Path)).ToDictionary(d => d.Key, d => new Doc(d.Value.Path,
                    DiagNotes.CategoryOf(d.Value.Path, d.Value.Root, OwnFolder(d.Value.Root)), DiagNotes.IsNote(d.Value.Path) ? DiagNotes.Read(d.Value.Path) : null));
                docsAt = DateTime.Now;
            }
            return docs;
        }
    }

    /// <summary>The folder for kept documents, or the knowledge folder of a project: its name says nothing about a document.</summary>
    bool OwnFolder(string root) => string.Equals(Path.GetFileName(root.TrimEnd('\\', '/')), "knowledge", StringComparison.OrdinalIgnoreCase)
        || string.Equals(Path.GetFullPath(root).TrimEnd('\\', '/'), Path.GetFullPath(NotesFolder).TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase);

    Doc DocOf(string id) => id != null && Docs().TryGetValue(id, out var d) && File.Exists(d.Path) ? d : throw new ArgumentException("no such document");

    void DocsChanged() { lock (docsGate) docsAt = default; }

    JsonObject DocJson(string id, Doc d) => new()
    {
        ["id"] = id, ["name"] = d.Name, ["category"] = d.Category, ["note"] = d.Note != null, ["checked"] = d.Note?.Checked?.ToString("s"), ["created"] = d.Note?.Created.ToString("s")
    };

    JsonObject DocGet(string id)
    {
        var d = DocOf(id); var o = DocJson(id, d);
        if (d.Note == null) return o;
        var n = DiagNotes.Read(d.Path);          // it may have been corrected in an editor
        o["text"] = WithDocNames(n.Text); o["question"] = n.Question;
        return o;
    }

    string WithDocNames(string text) => DiagDocs.WithNames(text, x => Docs().TryGetValue(x, out var f) ? f.Name : null);

    /// <summary>An answer of the chat becomes a document: only by the button of a person.</summary>
    JsonObject DocSave(JsonObject b)
    {
        MayEdit(); Docs();
        string S(string k) => b?[k]?.ToString();
        var f = DiagNotes.Save(NotesFolder, S("category"), S("title"), S("question"), S("text"), DateTime.Now);
        Audit("document save", ok: true, Path.GetFileName(f));
        return Changed(f);
    }

    /// <summary>What the list says about a file after a change; its id belongs to the path as the list writes it.</summary>
    JsonObject Changed(string path)
    {
        DocsChanged();
        var d = Docs().FirstOrDefault(x => string.Equals(Path.GetFullPath(x.Value.Path), Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase));
        return d.Key == null ? throw new ArgumentException("kept, but not in the list: " + Path.GetFileName(path)) : DocJson(d.Key, d.Value);
    }

    JsonObject DocChange(JsonObject b)
    {
        MayEdit();
        var id = b?["id"]?.ToString(); var d = DocOf(id); var path = d.Path;
        if (d.Note == null) throw new ArgumentException("only documents kept from the chat can be changed here");
        if (b?["title"] != null || b?["checked"] != null) DiagNotes.Change(d.Path, b["title"]?.ToString(), b["checked"] is JsonValue v && v.TryGetValue<bool>(out var c) ? c : null, DateTime.Now);
        if (b?["category"]?.ToString() is { } category) path = DiagNotes.Move(d.Path, NotesFolder, category);
        Audit("document change", ok: true, d.Name);
        return Changed(path);
    }

    JsonObject DocDelete(string id)
    {
        MayEdit();
        var d = DocOf(id);
        if (d.Note == null) throw new ArgumentException("only documents kept from the chat can be deleted here");
        File.Delete(d.Path);
        Audit("document delete", ok: true, d.Name);
        DocsChanged();
        return new JsonObject { ["deleted"] = id };
    }

    (string Key, DateTime At, byte[] Pdf) lastPdf;

    void DocPdf(HttpListenerResponse res, string id, string lang)
    {
        var d = DocOf(id);
        if (d.Note == null) throw new ArgumentException("only documents kept from the chat become a PDF");
        // the page asks once to see that it works and shows the same one then
        var key = id + "|" + lang + "|" + File.GetLastWriteTimeUtc(d.Path).Ticks;
        var last = lastPdf;
        if (last.Key != key || DateTime.UtcNow - last.At > TimeSpan.FromMinutes(5))
        {
            lastPdf = last = (key, DateTime.UtcNow, DiagPdf.Print($"http://localhost:{port}/print/{id}?lang={lang}"));
            Audit("document pdf", ok: true, d.Name);
        }
        var pdf = last.Pdf;
        res.Headers["Content-Security-Policy"] = DiagRequests.FrameAncestors(frameAncestors);
        res.Headers["Content-Disposition"] = DiagDocs.Disposition(DiagPages.Slug(d.Name) + ".pdf", false);
        res.StatusCode = 200; res.ContentType = "application/pdf"; res.ContentLength64 = pdf.Length;
        try { res.OutputStream.Write(pdf); } catch (HttpListenerException) { }
    }

    readonly SemaphoreSlim docSearch = new(1, 1);

    /// <summary>Without words the list of the documents, else the best pages.</summary>
    JsonObject DocSearch(string query)
    {
        var known = Docs();
        JsonObject Hit(string id, Doc d, int page, string text) { var o = DocJson(id, d); o["page"] = page; o["text"] = d.Note == null || text == null ? text : System.Text.RegularExpressions.Regex.Replace(text, @"^.*?checked: .*? --- ", ""); return o; }
        if (string.IsNullOrWhiteSpace(query))
            return new JsonObject { ["count"] = known.Count, ["hits"] = new JsonArray(known.OrderBy(d => d.Value.Name, StringComparer.CurrentCultureIgnoreCase).Take(500).Select(d => (JsonNode)Hit(d.Key, d.Value, 0, null)).ToArray()) };
        if (query.Length > DiagDocs.MaxQueryChars) throw new ArgumentException($"at most {DiagDocs.MaxQueryChars} characters");
        if (!docSearch.Wait(0)) throw new ArgumentException("a search is still running");       // the first one reads every document
        try
        {
            var (hits, note) = Knowledge.SearchPages(known.Values.Select(d => d.Path), query);
            return new JsonObject { ["count"] = known.Count, ["hits"] = new JsonArray(hits.Select(h => (JsonNode)Hit(DiagDocs.IdOf(h.Path), known[DiagDocs.IdOf(h.Path)], h.Page, h.Snippet)).ToArray()), ["note"] = note };
        }
        finally { docSearch.Release(); }
    }

    /// <summary>One document for the viewer of the browser. The address holds the id, never a path; an id is only known when
    /// its document is in a registered folder right now.</summary>
    void Document(HttpListenerResponse res, string id)
    {
        if (!Docs().TryGetValue(id, out var doc) || !File.Exists(doc.Path)) { Send(res, 404, "text/plain", "no such document"); return; }
        var path = doc.Path; var (type, download) = DiagDocs.ContentOf(path);
        res.Headers["Content-Security-Policy"] = (type == "application/pdf" ? "" : "default-src 'none'; ") + DiagRequests.FrameAncestors(frameAncestors);
        res.Headers["Content-Disposition"] = DiagDocs.Disposition(path, download);
        Audit("document", ok: true, Path.GetFileName(path));
        if (type == "text/plain") { Send(res, 200, type, Knowledge.DocumentText(path)); return; }
        using var f = Knowledge.Open(path);
        res.StatusCode = 200; res.ContentType = type; res.ContentLength64 = f.Length;
        try { f.CopyTo(res.OutputStream); } catch (HttpListenerException) { }       // closed before it was loaded
    }

    // ------------------------------------------------------------------ the operator chat
    void Chat(HttpListenerResponse res, JsonObject b, string owner, bool pageEdit)
    {
        if (!chatOn) throw new ArgumentException("the chat is switched off (--no-chat)");
        var text = b?["text"]?.ToString()?.Trim();
        if (string.IsNullOrEmpty(text)) throw new ArgumentException("no question");
        if (text.Length > DiagRequests.MaxChatQuestionChars) throw new ArgumentException($"at most {DiagRequests.MaxChatQuestionChars} characters");
        var lang = Lang(b?["lang"]?.ToString());
        var id = b?["session"]?.ToString() is { } s && DiagConversations.IsId(s) ? s : throw new ArgumentException("session id missing");
        var key = KeyOf(owner, id);
        EndChats();
        DiagChat chat, quiet = null; bool started = false; JsonObject before = null;
        lock (chats)        // two requests at once would start a process too many
        {
            if (compacting.Contains(key)) throw new ArgumentException(Compacting(lang));
            if (!chats.TryGetValue(key, out chat))
            {
                if (chats.Count >= DiagRequests.MaxChatSessions)
                {
                    // the one that was quiet longest makes room; its page says so with the next question
                    var old = chats.Where(c => c.Value.Users == 0).OrderByDescending(c => c.Value.IdleFor).FirstOrDefault();
                    if (old.Value == null) throw new ArgumentException(lang == "de" ? $"Es werden gerade schon {DiagRequests.MaxChatSessions} andere Fragen beantwortet. Bitte gleich noch einmal versuchen."
                                                                              : $"{DiagRequests.MaxChatSessions} other questions are being answered right now. Please try again in a moment.");
                    chats.TryRemove(old.Key, out quiet);
                }
                chats[key] = chat = new DiagChat(solution, target, plcPort, lang, PlcsForAgent(), pageEdit, docsOn, Resumable(before = conversations.Get(owner, id)));
                started = true;
            }
            chat.Users++; chat.SeenNow();
        }
        quiet?.Dispose();
        try { ChatAnswer(res, b, owner, id, chat, text, lang, started, before, pageEdit); }
        finally { lock (chats) { chat.Users--; chat.SeenNow(); } }
    }

    static string KeyOf(string owner, string id) => id == null ? null : (owner ?? "?") + "/" + id;

    static string Compacting(string lang) => lang == "de" ? "Diese Konversation wird gerade komprimiert. Bitte gleich noch einmal versuchen." : "This conversation is being compacted. Please try again in a moment.";

    /// <summary>The session of Claude Code a saved conversation goes on with; null when Claude Code does not have it any more.</summary>
    static string Resumable(JsonObject c) => DiagConversations.Agents(c).LastOrDefault() is { } a && DiagConversations.AgentFiles(DiagConversations.ClaudeFolder, a).Count > 0 ? a : null;

    void ChatAnswer(HttpListenerResponse res, JsonObject b, string owner, string id, DiagChat chat, string text, string lang, bool started, JsonObject before, bool pageEdit)
    {
        string asked = text, key = KeyOf(owner, id); var place = conversations.Asked(owner, id, text, DateTime.Now);
        chat.NewQuestion();
        // the button Change of a view names it; else the agent finds out from the question whether a view is wanted, and which
        string Known(string name) => DiagPages.IsName(name) && (name == DiagPages.ControllerPage || DiagPages.Exists(pagesDir, name)) ? name : null;
        var changes = Known(b["change"]?.ToString());
        bool wantsPage = changes != null;
        if (wantsPage) MayEdit();
        string Guided(string name)
        {
            JsonObject current = null;
            if (name != null) Try(() => current = (JsonObject)PageGet(name, lang)["page"]);
            return DiagPages.AgentGuide(lang, current, plcPort, PlcsForAgent(), langs) + asked;
        }
        if (wantsPage) text = Guided(changes);
        else if (pageEdit)
        {
            var fact = DiagPages.PagesFact(DiagPages.List(pagesDir).Where(p => p.Error == null).Select(p => (p.Name, p.Title)), Known(b["view"]?.ToString()));
            if (fact != chat.PagesFact) { chat.PagesFact = fact; text = fact + text; }
        }
        // a button of a step chain names the chain and the step: the agent gets them with their code instead of searching them
        if (b["about"] is JsonObject about) text = ChainFacts(about) + text;
        if (started && chat.Resumed == null) text = DiagConversations.Recall(before) + text;
        Audit(wantsPage ? "chat (page)" : "chat", ok: true, asked.Length > 300 ? asked[..300] + "..." : asked);
        SseStart(res);
        if (started && before == null && b["goesOn"] is JsonValue g && g.TryGetValue<bool>(out var on) && on) Try(() => SseSend(res, new JsonObject { ["kind"] = "fresh" }));
        if (chat.Lang != lang)
        {
            chat.Lang = lang;      // switched during the conversation
            text = DiagRequests.LanguageSwitch(lang) + text;
        }
        var answer = new StringBuilder(); var tools = new Dictionary<string, int>(); var since = DateTime.Now;
        // the same answer as the page shows it, to be shown again later
        var parts = new List<JsonObject>(); var said = new StringBuilder(); JsonObject part = null;
        void Part(string question) { said.Clear(); parts.Add(part = new JsonObject { ["q"] = question }); }
        void List(string name, JsonNode what) { if (part[name] is not JsonArray a) part[name] = a = new JsonArray(); a.Add(what); }
        void Said(JsonObject e, string kind)
        {
            if (kind == "read" && chat.TextOf(e["id"]?.ToString()) is { } more) { if (part.Count == 1 && said.Length == 0) part["a"] = ""; Part(more); }
            else if (kind == "text") part["a"] = said.Append(said.Length > 0 ? "\n\n" : "").Append(e["text"]).ToString();
            else if (kind == "tool") { part["look"] = said.Length; List("tools", (e["tool"] + " " + e["input"]).Trim()); }
            else if (kind == "error") part["error"] = e["text"]?.ToString();
            else if (kind == "advice") List("advice", e["advice"]?.DeepClone());
            else if (kind == "page" && e["page"]?["title"]?.ToString() is { } title) List("views", title);
        }
        Part(asked);
        void Out(JsonObject e)
        {
            var kind = e["kind"]?.ToString();
            Said(e, kind);
            if (kind == "read" && chat.TextOf(e["id"]?.ToString()) is { } added) asked = ChatHistory.WithAdded(asked, added);
            if (kind == "text") answer.Append(answer.Length > 0 ? "\n\n" : "").Append(e["text"]);
            else if (kind == "page") answer.Append(answer.Length > 0 ? "\n\n" : "").Append("[view] ").Append(e["page"]?["title"]);
            else if (kind == "tool" && e["tool"]?.ToString() is { Length: > 0 } t) tools[t] = tools.GetValueOrDefault(t) + 1;
            else if (kind == "error") answer.Clear();
            else if (kind == "done" && answer.Length > 0 && !stopping)
            {
                var turn = Rateable(new(DiagRatings.NewTurn(since), asked, answer.ToString(), Math.Round((DateTime.Now - since).TotalSeconds, 1), tools));
                part["turn"] = turn; part["seconds"] = Math.Round((DateTime.Now - since).TotalSeconds, 1);
                SseSend(res, new JsonObject { ["kind"] = "turn", ["id"] = turn });
            }
            SseSend(res, e);
        }
        try { AskWithPage(chat, text, changes, wantsPage || !pageEdit ? null : n => (Known(n), Guided(Known(n))), Out, () => SsePing(res)); }
        catch (Exception ex) when (ex is HttpListenerException or IOException or ObjectDisposedException) { }     // the page was closed or loaded again
        catch (Exception ex) { Try(() => SseSend(res, new JsonObject { ["kind"] = "error", ["text"] = ex.Message })); Try(() => SseSend(res, new JsonObject { ["kind"] = "done" })); }
        finally
        {
            if (chat.Stopped) part["stopped"] = true;
            try { conversations.Answered(owner, id, place, parts, chat.Session, DateTime.Now); } catch (Exception ex) { Log.Error("web Advisor: the answer was not saved: " + ex.Message); }
            // its earlier session did not open: the next question starts a new one with the last answers in front
            var lost = chat.Resumed != null && !chat.Ready && !chat.Stopped;
            if (lost) Try(() => conversations.ForgetAgents(owner, id));
            if (chat.Broken || lost) Forget(key, chat);
        }
    }

    // ------------------------------------------------------------------ the saved conversations (DiagConversations.cs)
    /// <summary>One conversation for the page; without a file an empty one, e.g. before the first question.</summary>
    JsonObject Conversation(string owner, string id)
    {
        var c = conversations.Get(owner, id) ?? new JsonObject();
        return new JsonObject { ["id"] = id, ["title"] = c["title"]?.ToString(), ["items"] = c["items"]?.DeepClone() ?? new JsonArray() };
    }

    JsonObject ConversationRename(string owner, JsonObject b)
    {
        if (!conversations.Rename(owner, b?["id"]?.ToString(), b?["title"]?.ToString())) throw new ArgumentException("no such conversation");
        return new JsonObject { ["title"] = conversations.Get(owner, b["id"]!.ToString())?["title"]?.ToString() };
    }

    /// <summary>Takes a conversation out of the running ones, so that nobody writes to it; false while an answer runs.</summary>
    bool TakeOut(string key, bool compact)
    {
        DiagChat chat;
        lock (chats)
        {
            if (compacting.Contains(key) || chats.TryGetValue(key, out chat) && chat.Users > 0) return false;
            chats.TryRemove(key, out chat);
            if (compact) compacting.Add(key);
        }
        chat?.Dispose();
        return true;
    }

    JsonObject ConversationDelete(string owner, string id)
    {
        if (!TakeOut(KeyOf(owner, id) ?? "", false)) throw new ArgumentException("an answer is still running in this conversation");
        var c = conversations.Delete(owner, id) ?? throw new ArgumentException("no such conversation");
        // what Claude Code has kept of it goes, too
        foreach (var f in DiagConversations.Agents(c).SelectMany(a => DiagConversations.AgentFiles(DiagConversations.ClaudeFolder, a))) Try(() => File.Delete(f));
        Audit("conversation delete", ok: true, null);
        return new JsonObject { ["deleted"] = id };
    }

    JsonObject ConversationCompact(string owner, string id, string lang)
    {
        if (!chatOn) throw new ArgumentException("the chat is switched off (--no-chat)");
        var c = conversations.Get(owner, id) ?? throw new ArgumentException("no such conversation");
        // without its session the next question starts a new one with the last answers only: there is nothing to make smaller
        var agent = Resumable(c) ?? throw new ArgumentException(lang == "de" ? "Hier gibt es nichts mehr zu komprimieren: Claude Code hat diese Konversation nicht mehr, sie geht mit den letzten Antworten weiter." : "Nothing left to compact: Claude Code no longer has this conversation, it goes on with the last answers.");
        var key = KeyOf(owner, id);
        if (!TakeOut(key, true)) throw new ArgumentException(lang == "de" ? "In dieser Konversation läuft gerade noch etwas." : "Something is still running in this conversation.");
        try
        {
            conversations.Compacted(owner, id, DiagChat.Compact(agent, () => stopping), DateTime.Now);
            Audit("conversation compact", ok: true, null);
        }
        finally { lock (chats) compacting.Remove(key); }
        return new JsonObject { ["compacted"] = id };
    }

    // ------------------------------------------------------------------ 👍 / 👎 (DiagRatings.cs)
    readonly Queue<DiagRatings.Answer> answers = new();      // the last ones given; only these can be rated

    string Rateable(DiagRatings.Answer a)
    {
        lock (answers) { answers.Enqueue(a); while (answers.Count > 100) answers.Dequeue(); }
        return a.Turn;
    }

    /// <summary>A person rates an answer. Only the id comes from the page, the texts are the ones this server sent.</summary>
    JsonObject Rate(JsonObject b, string owner)
    {
        lock (answers)        // one after the other: the last click counts
        {
            string turn = b?["turn"]?.ToString(), id = b?["session"]?.ToString();
            var a = answers.FirstOrDefault(x => x.Turn == turn) ?? Kept(owner, id, turn) ?? throw new ArgumentException("this answer can no longer be rated");
            var meta = DiagRatings.Meta(b, a, solution);
            Feedback.KeepRating(meta);
            var value = meta["value"]!.ToString();
            if (value == "down") DiagRatings.Keep(DiagRatings.Folder, a, DateTime.Now); else DiagRatings.Forget(DiagRatings.Folder, a.Turn);
            Try(() => conversations.Rated(owner, id, turn, value == "clear" ? null : value));
            Audit("rating", ok: true, a.Turn + " " + value);
        }
        return new JsonObject();
    }

    /// <summary>An answer of a saved conversation, of this owner only.</summary>
    DiagRatings.Answer Kept(string owner, string id, string turn)
    {
        if (DiagConversations.ItemOf(conversations.Get(owner, id), turn) is not { } i) return null;
        var tools = (i["tools"] as JsonArray ?? new JsonArray()).Select(t => t!.ToString().Split(' ')[0]).GroupBy(t => t).ToDictionary(g => g.Key, g => g.Count());
        return new(turn, i["q"]?.ToString(), i["a"]?.ToString() ?? "", i["seconds"]?.GetValue<double>() ?? 0, tools);
    }

    /// <summary>The person stops the answer. The conversation goes on with the next question; only when Claude Code does not
    /// stop in time it ends, and the next question starts a new one (goesOn = false).</summary>
    JsonObject ChatStop(JsonObject b, string owner)
    {
        var key = KeyOf(owner, b?["session"]?.ToString()) ?? "";
        bool there = chats.TryGetValue(key, out var chat), goesOn = there && !(b["end"] is JsonValue v && v.TryGetValue<bool>(out var end) && end) && chat.Stop();        // end: New chat
        if (there && !goesOn) Forget(key, chat);
        if (there) Audit("chat stop", ok: true, goesOn ? "" : "the conversation ended");
        return new JsonObject { ["stopped"] = there, ["goesOn"] = goesOn };
    }

    /// <summary>A message while the answer is still running (#681). accepted = false: the answer is just over or this Claude Code
    /// takes none; the page then sends it as the next question.</summary>
    JsonObject ChatAdd(JsonObject b, string owner)
    {
        if (!chatOn) throw new ArgumentException("the chat is switched off (--no-chat)");
        var text = b?["text"]?.ToString()?.Trim();
        if (string.IsNullOrEmpty(text)) throw new ArgumentException("no message");
        if (text.Length > DiagRequests.MaxChatQuestionChars) throw new ArgumentException($"at most {DiagRequests.MaxChatQuestionChars} characters");
        if (!Guid.TryParseExact(b["id"]?.ToString(), "D", out var id)) throw new ArgumentException("message id missing");
        var ok = chats.TryGetValue(KeyOf(owner, b["session"]?.ToString()) ?? "", out var chat) && chat.Add(id.ToString(), text);
        if (ok) Audit("chat (added)", ok: true, text.Length > 300 ? text[..300] + "..." : text);
        return new JsonObject { ["accepted"] = ok };
    }

    /// <summary>Ends the chats nobody can see any more, with their processes.</summary>
    void EndChats()
    {
        List<DiagChat> over;
        lock (chats)
        {
            var list = chats.Where(c => DiagRequests.ChatIsOver(c.Value.Users > 0, c.Value.IdleFor, c.Value.UnseenFor, c.Value.GoneFor)).ToList();
            foreach (var c in list) chats.TryRemove(c);
            over = list.Select(c => c.Value).ToList();
        }
        foreach (var c in over) { c.Dispose(); Audit("chat end", ok: true, "its page was closed or not used any more"); }
    }

    void Seen(string key) { if (key != null && chats.TryGetValue(key, out var c)) c.SeenNow(); }

    void Goodbye(string key) { if (key != null && chats.TryGetValue(key, out var c)) c.Goodbye(); }

    void Forget(string key, DiagChat chat)
    {
        chats.TryRemove(new KeyValuePair<string, DiagChat>(key, chat));
        chat.Dispose();
    }

    /// <summary>Keeps the connection alive and notices a page that is gone while the agent works.</summary>
    static void SsePing(HttpListenerResponse res)
    {
        res.OutputStream.Write(": ping\n\n"u8);
        res.OutputStream.Flush();
    }

    /// <summary>One question. A page the agent proposes is taken out of the text, checked, and sent as an event of its own; with
    /// errors the agent gets them back once. Nothing is saved here: the page in the browser does that with /api/page/save, where
    /// the page is checked again. changes = the saved page this one replaces.
    /// The person asks for a page like for anything else: the agent then answers with a marker only, and gets the wish again with
    /// the description of the building blocks (guided; null = it has it already, or pages cannot be changed here).</summary>
    void AskWithPage(DiagChat chat, string text, string changes, Func<string, (string Changes, string Text)> guided, Action<JsonObject> send, Action ping)
    {
        for (int round = 0; ; round++)
        {
            JsonNode page = null; string broken = null; JsonObject done = null; bool wish = false; string wished = null;
            chat.Ask(text, e =>
            {
                if (e["kind"]?.ToString() == "done") { done = e; return; }
                if (e["kind"]?.ToString() == "text")
                {
                    if (guided != null && DiagPages.IsPageWish(e["text"]?.ToString(), out var name)) { wish = true; wished = name; return; }
                    var (t, p, err) = DiagPages.Extract(e["text"]?.ToString());
                    if (p != null || err != null) { page = p; broken = err; }
                    var (rest, orders) = DiagAdvice.Extract(t);
                    if (!string.IsNullOrWhiteSpace(rest)) { e["text"] = docsOn ? WithDocNames(rest) : rest; send(e); }
                    foreach (var o in orders) send(new JsonObject { ["kind"] = "advice", ["advice"] = o });
                    return;
                }
                send(e);
            }, ping, () => stopping);
            if (wish && page == null && broken == null && !stopping && !chat.Broken && !chat.Stopped)
            {
                send(new JsonObject { ["kind"] = "building" });
                (changes, text) = guided(wished); guided = null; round = -1;
                continue;
            }
            if ((page != null || broken != null) && !chat.Stopped)
            {
                var check = broken != null ? new JsonObject { ["errors"] = Strings(new[] { broken }), ["missing"] = new JsonArray() } : PageCheck(page);
                var problems = ((JsonArray)check["errors"]).Concat(check["missing"] as JsonArray ?? new JsonArray()).Select(x => x!.ToString()).ToList();
                if (problems.Count > 0 && round == 0 && !stopping)
                {
                    send(new JsonObject { ["kind"] = "repair", ["count"] = problems.Count });
                    text = DiagPages.RepairRequest(problems);
                    continue;
                }
                send(new JsonObject { ["kind"] = "page", ["name"] = changes, ["page"] = page?.DeepClone(), ["check"] = check });
            }
            send(done ?? new JsonObject { ["kind"] = "done" });
            return;
        }
    }
}

/// <summary>One conversation of the operator chat: Claude Code without a window, open over several questions (stream-json), with
/// only the MCP server of the diagnosis role and none of its built-in tools.</summary>
public sealed class DiagChat : IDisposable
{
    readonly Process proc;
    readonly BlockingCollection<string> lines = new();
    readonly string mcpFile, workDir;
    readonly object turn = new();
    DateTime last = DateTime.Now;
    volatile bool disposed;

    /// <summary>The saved pages as this conversation knows them.</summary>
    public string PagesFact = "";

    /// <summary>true when an answer was left before its end: what is still to come would be taken for the answer of the next question.</summary>
    public bool Broken { get; private set; }


    // messages into the running answer and Stop (#681)
    readonly InjectedMessages injected = new();
    readonly ConcurrentDictionary<string, string> added = new();
    readonly object writing = new();
    volatile bool stopped;

    /// <summary>The person stopped the answer: no further round for the same question.</summary>
    public bool Stopped => stopped;

    /// <summary>The next question begins: an earlier Stop counts no longer.</summary>
    public void NewQuestion()
    {
        if (!Monitor.TryEnter(turn)) return;        // one is still being answered
        stopped = false; added.Clear();
        Monitor.Exit(turn);
    }

    public string TextOf(string id) => id != null && added.TryGetValue(id, out var t) ? t : null;

    void Write(string line)
    {
        lock (writing) { proc.StandardInput.WriteLine(line); proc.StandardInput.Flush(); }
    }

    /// <summary>A message into the running answer; Claude Code reads it after its current step. false: there is none, or this
    /// Claude Code takes no messages in between.</summary>
    public bool Add(string id, string text)
    {
        // a new conversation: Claude Code has not said anything yet, so it is not known whether it reports what it reads
        for (int i = 0; i < 100 && injected.Supported == null && Users > 0 && !disposed; i++) Thread.Sleep(100);
        if (stopped || disposed) return false;
        added[id] = text;
        if (!injected.Add(id)) { added.TryRemove(id, out _); return false; }
        SeenNow();
        try { Write(DiagRequests.ClaudeUserLine(InjectedMessages.Note + "\n\n[Message]\n" + text, id)); }
        catch (Exception ex) when (ex is IOException or InvalidOperationException) { }        // Claude Code has ended: the answer ends with that
        return true;
    }

    /// <summary>Ends the running answer; true: the conversation can go on.</summary>
    public bool Stop()
    {
        stopped = true;
        if (Monitor.TryEnter(turn)) { Monitor.Exit(turn); return !Broken && !disposed; }
        try { Write(DiagRequests.ClaudeStopLines(injected.Unread())); } catch (Exception ex) when (ex is IOException or InvalidOperationException) { return false; }
        if (!Monitor.TryEnter(turn, 8000)) return false;
        Monitor.Exit(turn);
        return !Broken && !disposed;
    }

    /// <summary>The language of the answers, unless the person writes in another one.</summary>
    public string Lang { get; set; }

    public TimeSpan IdleFor => DateTime.Now - last;

    // the page of this chat: it asks for the state every few seconds, and says goodbye when it closes
    DateTime seen = DateTime.Now; DateTime? gone;
    public int Users;                                   // questions being answered; under the lock of the list of chats
    public TimeSpan UnseenFor => DateTime.Now - seen;
    public TimeSpan? GoneFor => DateTime.Now - gone;
    public void SeenNow() { gone = null; seen = DateTime.Now; }
    public void Goodbye() => gone = DateTime.Now;

    public DiagChat(string solution, string target, int plcPort, string lang, string plcs, bool pages, bool docs, string resume = null)
    {
        Lang = lang; Resumed = Session = resume;
        var claude = CliAdvisor.Resolve("claude") ?? throw new Exception("Claude Code (claude) not found in PATH - the chat needs it (signed in)");
        // a folder of its own for the configuration, see also WorkFolder
        workDir = Path.Combine(Path.GetTempPath(), "tcagent-web-advisor", Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(workDir);
        mcpFile = Path.Combine(workDir, "mcp.json");
        var env = new JsonObject { ["TCAGENT_ROLE"] = DiagnosisRole.Name, ["TCAGENT_MODE"] = "ask", ["TCAGENT_ADVISOR"] = "web", ["TCAGENT_CLIENT"] = "web-advisor", [DiagnosisRole.TargetEnvName] = target, [DiagnosisRole.DocsEnvName] = docs ? "1" : "0" };
        if (solution != null) env["TCAGENT_SOLUTION"] = solution;
        File.WriteAllText(mcpFile, new JsonObject { ["mcpServers"] = new JsonObject { ["tcagent"] = new JsonObject { ["command"] = Environment.ProcessPath, ["args"] = new JsonArray(), ["env"] = env } } }.ToJsonString());
        var args = DiagRequests.ClaudeArgs(mcpFile, DiagRequests.OperatorPrompt(lang, solution, target, plcPort, plcs, pages, docs), resume);
        proc = Start(claude, args);
        proc.OutputDataReceived += (_, e) => { if (e.Data != null) lines.Add(e.Data); };
        proc.ErrorDataReceived += (_, e) => { if (!string.IsNullOrWhiteSpace(e.Data)) Log.Info("web Advisor chat: " + e.Data); };
        proc.Exited += (_, _) => lines.Add(null);
        proc.EnableRaisingEvents = true;
        proc.BeginOutputReadLine(); proc.BeginErrorReadLine();
    }

    /// <summary>The session of Claude Code this conversation runs in, and the one it went on with (null: a new one).</summary>
    public string Session { get; private set; }
    public string Resumed { get; }
    public bool Ready { get; private set; }

    static Process Start(string claude, string args)
    {
        var psi = claude.EndsWith(".cmd", StringComparison.OrdinalIgnoreCase)
            ? new ProcessStartInfo(Programs.Cmd, $"/d /c \"\"{claude}\" {args}\"")
            : new ProcessStartInfo(claude, args);
        psi.UseShellExecute = false; psi.CreateNoWindow = true;
        // always the same empty folder: the CLI finds no project files there, and it looks for the session of an earlier conversation
        // under the folder that one ran in
        psi.WorkingDirectory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TcAgent", "web-advisor", "work");
        Directory.CreateDirectory(psi.WorkingDirectory);
        psi.RedirectStandardInput = true; psi.RedirectStandardOutput = true; psi.RedirectStandardError = true;
        psi.StandardOutputEncoding = new UTF8Encoding(false); psi.StandardErrorEncoding = new UTF8Encoding(false);
        psi.StandardInputEncoding = new UTF8Encoding(false);
        psi.EnvironmentVariables["TCAGENT_CLIENT"] = "web-advisor";
        return Process.Start(psi)!;
    }

    /// <summary>Compacts a session that no process has open: /compact in a short run of its own, because the chat runs without
    /// commands. Returns the session to go on with.</summary>
    public static string Compact(string session, Func<bool> cancelled)
    {
        var claude = CliAdvisor.Resolve("claude") ?? throw new Exception("Claude Code (claude) not found in PATH - the chat needs it (signed in)");
        using var p = Start(claude, DiagRequests.ClaudeCompactArgs(session));
        var said = new BlockingCollection<string>(); string error = null, last = null; var done = false;
        p.OutputDataReceived += (_, e) => said.Add(e.Data);         // null: the end
        p.ErrorDataReceived += (_, e) => { if (!string.IsNullOrWhiteSpace(e.Data)) last = e.Data; };
        p.BeginOutputReadLine(); p.BeginErrorReadLine();
        try
        {
            p.StandardInput.WriteLine(DiagRequests.ClaudeUserLine("/compact")); p.StandardInput.Flush();
            for (var until = DateTime.Now.AddMinutes(5); ;)
            {
                if (cancelled() || DateTime.Now > until) throw new Exception("compacting took too long");
                if (!said.TryTake(out var line, 500)) continue;
                if (line == null) break;
                var r = DiagRequests.CompactLine(line);
                session = Guid.TryParseExact(r.Session, "D", out _) ? r.Session : session; done |= r.Done; error ??= r.Error;
                if (r.Over) break;
            }
            try { p.StandardInput.Close(); p.WaitForExit(5000); } catch (Exception ex) when (ex is IOException or InvalidOperationException) { }      // it writes its session to the end
        }
        catch (IOException) { }                                     // it has ended before it read the command
        finally { try { if (!p.HasExited) p.Kill(true); } catch { } }
        return error == null && done ? session : throw new ArgumentException(error ?? last ?? "Claude Code did not compact the conversation");
    }

    /// <summary>One question; every event of the answer goes to send until "done". One question at a time per conversation.</summary>
    public void Ask(string text, Action<JsonObject> send, Action ping, Func<bool> cancelled)
    {
        if (!Monitor.TryEnter(turn)) throw new Exception("the previous question is still being answered");
        bool finished = false;
        try
        {
            last = DateTime.Now;
            if (stopped) { finished = true; send(new JsonObject { ["kind"] = "done" }); return; }       // between two rounds of one question
            while (lines.TryTake(out _)) { }                         // leftovers of an earlier turn
            if (proc.HasExited) throw new Exception("the chat has ended - reload the page");
            injected.Begin();
            Write(DiagRequests.ClaudeUserLine(text, Guid.NewGuid().ToString()));
            if (stopped) Write(DiagRequests.ClaudeStopLines(Array.Empty<string>()));                     // stopped just now
            var until = DateTime.Now.AddMinutes(10);
            while (!cancelled() && !disposed && DateTime.Now < until)
            {
                if (!lines.TryTake(out var line, 1000)) { ping(); continue; }
                if (disposed) break;
                if (line == null) { send(new JsonObject { ["kind"] = "error", ["text"] = "Claude Code ended (signed in? claude auth login)" }); break; }
                if (DiagRequests.ClaudeLifecycle(line) is var (id, state))
                {
                    injected.Lifecycle(id, state, out var read, out var over);
                    if (read) { until = DateTime.Now.AddMinutes(10); send(new JsonObject { ["kind"] = "read", ["id"] = id }); }
                    if (over) { finished = true; send(new JsonObject { ["kind"] = "done" }); return; }
                    continue;
                }
                foreach (var e in DiagRequests.ClaudeEvents(line))
                {
                    if (e.Kind == "ready") { Ready = true; Session = e.Text ?? Session; }
                    if (e.Kind == "ready" || e.Kind == "error" && stopped) continue;        // the "error" of a stopped answer
                    // a message that came too late for this answer gets one of its own: go on until that is there too
                    if (e.Kind == "done" && !injected.Result()) continue;
                    var j = new JsonObject { ["kind"] = e.Kind };
                    if (e.Text != null) j["text"] = e.Text;
                    if (e.Tool != null) { j["tool"] = e.Tool; j["input"] = e.Input; }
                    if (e.Cost != null) j["cost"] = e.Cost;
                    send(j);
                    if (e.Kind == "done") { finished = true; return; }
                }
            }
            send(new JsonObject { ["kind"] = "done" });
        }
        finally { injected.End(); Broken |= !finished; last = DateTime.Now; Monitor.Exit(turn); }
    }

    public void Dispose()
    {
        disposed = true;
        try { if (!proc.HasExited) proc.Kill(true); } catch { }
        try { proc.Dispose(); } catch { }
        try { Directory.Delete(workDir, true); } catch { }
    }
}

// The web search services of tc_docs (TcAgent-internal#592). A service is data, not code: how to ask it and where its answer
// holds title, link and text stands in a JSON file, so another provider, another address or a changed answer needs no new TcAgent.
//
// TcAgent names no provider: it ships one dummy "User-defined" with an address of example.com, the user fills it in.
//
//   src/search-services.json (in TcAgent.exe)               the dummy
//   %LOCALAPPDATA%\TcAgent\search-services.json             the user's services in the same format; the same id replaces the dummy
//   %LOCALAPPDATA%\TcAgent\search-keys.json                 the API keys, encrypted for this Windows user (DPAPI)
//   %LOCALAPPDATA%\TcAgent\usage\searches-<yyyy-MM>.jsonl   one line per request (read by the usage statistics, UsageStats.cs)
//
//   TCAGENT_SEARCH = <id> or <id>:<address>                 the service in use: user-defined, or the id of another own service
//   key: stored with `TcAgent.exe search key <id>`, else the environment variable named by "keyVar" (pipelines)
//
// Placeholders in url, headers and body: {key}, {address}, {query}, {querySites} (the query with site:a OR site:b), {count},
// {domains} (as a whole value: the list of the hosts of the reference sources) and {domain} (one host: one request per host).
// "results", "title", "link", "text" are paths in the answer ("web.results"); a text that is a list is joined.
//
// The services file and the keys are read from the user's own folder only - a project cannot bring along an address that
// would receive the key.
//
// SPDX-License-Identifier: MIT
using System.Globalization;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace TcAgent;

public static class SearchServices
{
    public static string RootOverride;      // tests
    static string Root => RootOverride ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TcAgent");
    public static string UserFile => Path.Combine(Root, "search-services.json");
    static string KeyFile => Path.Combine(Root, "search-keys.json");
    static string UsageDir => Path.Combine(Root, "usage");

    static readonly JsonSerializerOptions Pretty = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    static readonly JsonDocumentOptions Relaxed = new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };

    // no automatic redirects: a header with the key must not travel to another host
    static readonly HttpClient Http = new(new HttpClientHandler { AutomaticDecompression = DecompressionMethods.All, UseProxy = true, AllowAutoRedirect = false })
    {
        Timeout = TimeSpan.FromSeconds(20)
    };

    public sealed record Result(string Title, string Url, string Text);

    /// <summary>A request ready to send: what the definition of a service makes of a query.</summary>
    public sealed record Call(string Method, string Url, List<(string Name, string Value)> Headers, string Body);

    // ------------------------------------------------------------------ the definitions
    public sealed class Service
    {
        public string Id, Name, KeyUrl, Docs, KeyVar, Method, Url, Results, Title, Link, Text;
        public int? FreePerMonth;
        public List<(string Name, string Value)> Headers = new();
        public JsonNode Body;
        public string Json;                 // the definition as written, for the preview in the settings
        public bool Own;                    // from the user's file
        public bool Hidden;                 // Legacy: works, but is not offered

        /// <summary>Still the example address (example.com is reserved for examples): nothing is sent, no key is asked for.</summary>
        public bool Dummy => Uri.TryCreate(Url, UriKind.Absolute, out var u) && (u.Host.Equals("example.com", StringComparison.OrdinalIgnoreCase) || u.Host.EndsWith(".example.com", StringComparison.OrdinalIgnoreCase));

        string All => Url + " " + string.Join(" ", Headers.Select(h => h.Value)) + " " + Body?.ToJsonString(Pretty);
        public bool NeedsKey => All.Contains("{key}");
        public bool NeedsAddress => All.Contains("{address}");
        public bool OnePerDomain => All.Contains("{domain}");
    }

    static string BuiltInJson()
    {
        using var s = typeof(SearchServices).Assembly.GetManifestResourceStream("search-services.json") ?? throw new Exception("search-services.json is missing in TcAgent.exe");
        using var r = new StreamReader(s, Encoding.UTF8);
        return r.ReadToEnd();
    }

    public static List<Service> Parse(string json, bool own)
    {
        var list = new List<Service>();
        if (JsonNode.Parse(json, null, Relaxed)?["services"] is not JsonArray a) throw new Exception("no list \"services\"");
        foreach (var o in a.OfType<JsonObject>())
        {
            string S(string k) => o[k]?.ToString()?.Trim() is { Length: > 0 } v ? v : null;
            var id = S("id")?.ToLowerInvariant();
            if (id == null || !Regex.IsMatch(id, @"^[a-z0-9_\-]+$")) throw new Exception($"id '{id}': letters, digits, - and _ only");
            var s = new Service
            {
                Id = id, Name = S("name") ?? id, KeyUrl = S("keyUrl"), Docs = S("docs"),
                KeyVar = S("keyVar"), Method = (S("method") ?? "GET").ToUpperInvariant(), Url = S("url") ?? throw new Exception($"{id}: \"url\" is missing"),
                Results = S("results") ?? "results", Title = S("title") ?? "title", Link = S("link") ?? "url", Text = S("text") ?? "content",
                FreePerMonth = int.TryParse(S("freePerMonth"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) && n > 0 ? n : null,
                Body = o["body"]?.DeepClone(), Own = own, Json = o.ToJsonString(Pretty)
            };
            if (s.Method is not ("GET" or "POST")) throw new Exception($"{id}: \"method\" is GET or POST");
            if (o["headers"] is JsonObject h) s.Headers = h.Select(kv => (kv.Key, kv.Value?.ToString() ?? "")).ToList();
            list.Add(s);
        }
        return list;
    }

    /// <summary>The dummy and the user's services; error: why the user's file could not be read.</summary>
    public static List<Service> Load(out string error)
    {
        error = null;
        var list = Parse(BuiltInJson(), false);
        list.Add(Legacy());
        if (File.Exists(UserFile))
            try
            {
                foreach (var s in Parse(File.ReadAllText(UserFile), true))
                {
                    var i = list.FindIndex(x => x.Id == s.Id);
                    if (i >= 0) list[i] = s; else list.Add(s);
                }
            }
            catch (Exception ex) { error = $"{UserFile}: {ex.Message}"; }
        return list;
    }

    /// <summary>Writes one definition into the user's file (an entry with the same id is replaced); returns its id.
    /// The other entries stay; comments of a file edited by hand do not, so the file before is kept as .bak.</summary>
    public static string SaveOwn(string json)
    {
        JsonNode n;
        try { n = JsonNode.Parse(json, null, Relaxed); } catch (JsonException ex) { throw new ArgumentException("not valid JSON: " + ex.Message); }
        if (n is not JsonObject o) throw new ArgumentException("one service as a JSON object { ... } is needed");
        Service s;
        try { s = Parse(new JsonObject { ["services"] = new JsonArray(o.DeepClone()) }.ToJsonString(), true)[0]; } catch (Exception ex) { throw new ArgumentException(ex.Message); }
        if (!s.NeedsAddress && !(Uri.TryCreate(s.Url, UriKind.Absolute, out var u) && u.Scheme is "https" or "http")) throw new ArgumentException("\"url\" is not a web address");
        if (s.Dummy) throw new ArgumentException("\"url\" is still the example address - enter the address of your search service");
        o["id"] = s.Id;
        ChangeOwn(a => { var i = IndexOf(a, s.Id); if (i >= 0) a[i] = o.DeepClone(); else a.Add(o.DeepClone()); });
        return s.Id;
    }

    /// <summary>Removes an own definition; for user-defined the dummy is back.</summary>
    public static void RemoveOwn(string id) =>
        ChangeOwn(a => { var i = IndexOf(a, id); if (i < 0) throw new ArgumentException($"{id} is not in {UserFile}"); a.RemoveAt(i); });

    static int IndexOf(JsonArray a, string id) => a.ToList().FindIndex(x => string.Equals((x as JsonObject)?["id"]?.ToString()?.Trim(), id, StringComparison.OrdinalIgnoreCase));

    static void ChangeOwn(Action<JsonArray> change)
    {
        JsonObject root = new() { ["services"] = new JsonArray() };
        var exists = File.Exists(UserFile);
        if (exists)
        {
            // a file that cannot be read is never overwritten
            try { root = JsonNode.Parse(File.ReadAllText(UserFile), null, Relaxed) as JsonObject ?? throw new Exception("no JSON object"); }
            catch (Exception ex) { throw new Exception($"{UserFile} cannot be read, correct it first: {ex.Message}"); }
            if (root["services"] == null) root["services"] = new JsonArray();
        }
        change(root["services"] as JsonArray ?? throw new Exception($"{UserFile}: \"services\" is not a list"));
        Directory.CreateDirectory(Root);
        if (exists) File.Copy(UserFile, UserFile + ".bak", true);
        var tmp = UserFile + ".tmp";
        File.WriteAllText(tmp, root.ToJsonString(Pretty) + "\n", new UTF8Encoding(false));
        File.Move(tmp, UserFile, true);
    }

    /// <summary>TCAGENT_SEARCH=searxng:&lt;address&gt; of an own server, as older versions knew it: keeps working, is not offered.</summary>
    static Service Legacy() => new()
    {
        Id = "searxng", Name = "SearXNG", Method = "GET", Url = "{address}/search?format=json&q={querySites}", Results = "results", Title = "title", Link = "url", Text = "content", Hidden = true
    };

    /// <summary>The value of TCAGENT_SEARCH: "id" or "id:https://...".</summary>
    public static (string Id, string Address) Split(string setting)
    {
        setting = (setting ?? "").Trim();
        var i = setting.IndexOf(':');
        return i < 0 ? (setting.ToLowerInvariant(), "") : (setting[..i].Trim().ToLowerInvariant(), setting[(i + 1)..].Trim().TrimEnd('/'));
    }

    // ------------------------------------------------------------------ request and answer (pure)
    public static Call Build(Service s, string query, IReadOnlyList<string> hosts, string domain, int count, string key, string address)
    {
        var sites = domain != null ? new[] { domain } : hosts;
        var values = new Dictionary<string, string>
        {
            ["{key}"] = key ?? "", ["{address}"] = address ?? "", ["{query}"] = query, ["{domain}"] = domain ?? "", ["{count}"] = count.ToString(CultureInfo.InvariantCulture),
            ["{querySites}"] = sites.Count == 0 ? query : query + " " + string.Join(" OR ", sites.Select(h => "site:" + h))
        };
        // one pass over the template, so a placeholder inside the query stays text
        string Fill(string t, Func<string, string> esc) =>
            Regex.Replace(t, @"\{(key|address|query|querySites|domain|count)\}", m => m.Value == "{address}" ? values[m.Value] : esc(values[m.Value]));
        JsonNode Node(JsonNode n) => n switch
        {
            JsonObject o => new JsonObject(o.Select(kv => KeyValuePair.Create(kv.Key, Node(kv.Value)))),
            JsonArray a => new JsonArray(a.Select(Node).ToArray()),
            JsonValue v when v.TryGetValue<string>(out var t) =>
                t == "{domains}" ? new JsonArray(hosts.Select(h => (JsonNode)h).ToArray()) : t == "{count}" ? JsonValue.Create(count) : JsonValue.Create(Fill(t, x => x)),
            null => null,
            _ => n.DeepClone()
        };
        return new Call(s.Method, Fill(s.Url, Uri.EscapeDataString), s.Headers.Select(h => (h.Name, Fill(h.Value, x => x))).ToList(),
                        s.Method == "POST" ? (Node(s.Body) ?? new JsonObject()).ToJsonString() : null);
    }

    static JsonNode At(JsonNode n, string path)
    {
        foreach (var p in path.Split('.')) n = n is JsonObject o ? o[p] : null;
        return n;
    }

    static string TextAt(JsonNode n, string path) => At(n, path) switch
    {
        null => "",
        JsonArray a => string.Join(" ... ", a.Select(x => x?.ToString())),
        var x => x.ToString()
    };

    public static List<Result> Read(Service s, string json)
    {
        var list = new List<Result>();
        if (At(JsonNode.Parse(json), s.Results) is not JsonArray a) return list;
        foreach (var r in a)
        {
            var url = TextAt(r, s.Link);
            if (url.Length == 0) continue;
            var text = Regex.Replace(TextAt(r, s.Text), @"\s+", " ").Trim();
            list.Add(new Result(TextAt(r, s.Title), url, text.Length > 400 ? text[..400] + " ..." : text));
        }
        return list;
    }

    /// <summary>Why a request failed, for the statistics: quota (free searches or credit used up, too many requests), auth or other.</summary>
    public static string ErrorKind(int status) => status is 402 or 429 or 432 or 433 ? "quota" : status is 401 or 403 ? "auth" : "other";

    // ------------------------------------------------------------------ search
    /// <summary>Asks the service; hosts: the web sites of the reference sources. Throws with a text for the user, never with the key in it.</summary>
    public static List<Result> Search(string setting, string query, IReadOnlyList<string> hosts, int count, string solution)
    {
        var (id, address) = Split(setting);
        var services = Load(out var fileError);
        var s = services.FirstOrDefault(x => x.Id == id) ?? throw new Exception(
            (id == "google" ? "Google ends its Custom Search JSON API on 2027-01-01, TCAGENT_SEARCH=google:... no longer works." : $"'{id}' is not a known search service.") +
            " Known: " + string.Join(", ", services.Where(x => !x.Hidden).Select(x => x.Id)) + $" - choose one in Settings > Web search, or empty the setting.{(fileError == null ? "" : " " + fileError)}");
        if (s.Dummy) throw new Exception($"{s.Name} still has the example address: enter your search service in Settings > Web search.");
        var key = s.NeedsKey ? Key(s) : null;
        if (s.NeedsKey && string.IsNullOrEmpty(key)) throw new Exception($"{s.Name} needs an API key: Settings > Web search.");
        if (s.NeedsAddress && address.Length == 0) throw new Exception($"{s.Name} needs its address: TCAGENT_SEARCH={s.Id}:https://...");
        var all = new List<Result>();
        foreach (var domain in s.OnePerDomain ? hosts.Take(3).DefaultIfEmpty("") : new string[] { null })
            all.AddRange(Send(s, Build(s, query, hosts, domain, count, key, address), key, solution));
        return all;
    }

    static List<Result> Send(Service s, Call c, string key, string solution)
    {
        if (!Uri.TryCreate(c.Url, UriKind.Absolute, out var u) || u.Scheme is not ("https" or "http")) throw new Exception($"{s.Name}: not a web address");
        if (key != null && u.Scheme != "https" && !u.IsLoopback) throw new Exception($"{s.Name}: the key is sent over https only");
        string error = null; int? hits = null; bool sent = false;
        try
        {
            using var rq = new HttpRequestMessage(new HttpMethod(c.Method), u);
            if (c.Body != null) rq.Content = new StringContent(c.Body, Encoding.UTF8, "application/json");
            rq.Headers.TryAddWithoutValidation("Accept", "application/json");
            rq.Headers.TryAddWithoutValidation("User-Agent", "TcAgent");
            foreach (var (n, v) in c.Headers) rq.Headers.TryAddWithoutValidation(n, v);
            error = "other";
            using var rs = Http.Send(rq);
            sent = true;
            using var body = new StreamReader(rs.Content.ReadAsStream(), Encoding.UTF8);
            var text = body.ReadToEnd();
            if (!rs.IsSuccessStatusCode)
            {
                error = ErrorKind((int)rs.StatusCode);
                var why = error == "quota" ? "the free searches or the credit are used up, or too many requests at once" : error == "auth" ? "the API key is not accepted" : "the request failed";
                throw new Exception($"{s.Name}: {why} (HTTP {(int)rs.StatusCode}). {Regex.Replace(text, @"\s+", " ").Trim() switch { var t when t.Length > 200 => t[..200] + " ...", var t => t }}");
            }
            var list = Read(s, text);
            hits = list.Count; error = null;
            return list;
        }
        catch (Exception ex)
        {
            var msg = ex is TaskCanceledException ? $"{s.Name}: no answer within {Http.Timeout.TotalSeconds:0} s" : ex.Message;
            if (!string.IsNullOrEmpty(key)) msg = msg.Replace(key, "***").Replace(Uri.EscapeDataString(key), "***");
            throw new Exception(msg);
        }
        finally { if (sent) Count(s.Id, error, hits, solution, DateTime.Now); }
    }

    // ------------------------------------------------------------------ how many searches
    static readonly object writeLock = new();

    /// <summary>One line per answered request. The format is read by UsageStats.cs (usage statistics of the chat, #620).</summary>
    public static void Count(string id, string error, int? hits, string solution, DateTime at)
    {
        try
        {
            var o = new JsonObject { ["t"] = at.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture), ["provider"] = id, ["ok"] = error == null };
            if (error != null) o["error"] = error;
            if (hits != null) o["results"] = hits;
            o["client"] = ClientName; o["solution"] = solution;
            lock (writeLock)
            {
                Directory.CreateDirectory(UsageDir);
                File.AppendAllText(CountFile(at), o.ToJsonString() + "\n", new UTF8Encoding(false));
            }
        }
        catch { }       // the count must never break a search
    }

    public static string ClientName = "";       // set by Program (the unit tests do not link it)
    static string CountFile(DateTime t) => Path.Combine(UsageDir, "searches-" + t.ToString("yyyy-MM", CultureInfo.InvariantCulture) + ".jsonl");

    /// <summary>Requests per service in the month of the given time, made by TcAgent on this PC.</summary>
    public static Dictionary<string, int> Used(DateTime month)
    {
        var d = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        try
        {
            if (!File.Exists(CountFile(month))) return d;
            using var f = new FileStream(CountFile(month), FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var r = new StreamReader(f);
            while (r.ReadLine() is { } line)
                try { if (JsonNode.Parse(line)?["provider"]?.ToString() is { Length: > 0 } p) d[p] = d.GetValueOrDefault(p) + 1; } catch { }
        }
        catch { }
        return d;
    }

    /// <summary>A sentence once most of the free searches of this month are used, else null - the agent passes it on.</summary>
    public static string QuotaNote(string setting, DateTime now)
    {
        var s = Load(out _).FirstOrDefault(x => x.Id == Split(setting).Id);
        if (s?.FreePerMonth is not > 0) return null;
        var used = Used(now).GetValueOrDefault(s.Id);
        return used < s.FreePerMonth * 0.9 ? null : $"Tell the user: {used} of {s.FreePerMonth} free searches of {s.Name} are used this month (counted by TcAgent on this PC).";
    }

    // ------------------------------------------------------------------ keys
    /// <summary>The key of a service: the stored one, else the environment variable of the definition.</summary>
    static string Key(Service s) => StoredKey(s.Id) ?? (s.KeyVar == null ? null : Environment.GetEnvironmentVariable(s.KeyVar)?.Trim());

    static string KeyFrom(Service s) => StoredKey(s.Id) != null ? "stored" : s.KeyVar != null && !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(s.KeyVar)) ? "variable" : "none";

    static JsonObject KeyStore()
    {
        try { if (File.Exists(KeyFile) && JsonNode.Parse(File.ReadAllText(KeyFile)) is JsonObject o) return o; } catch { }
        return new JsonObject();
    }

    static string StoredKey(string id)
    {
        try { return KeyStore()[id]?.ToString() is { Length: > 0 } v ? Encoding.UTF8.GetString(Protect(Convert.FromBase64String(v), false)) : null; }
        catch { return null; }      // another Windows user or PC: enter it again
    }

    /// <summary>Stores the key encrypted for this Windows user; empty: removes it.</summary>
    public static void SetKey(string id, string key)
    {
        var o = KeyStore();
        key = key?.Trim() ?? "";
        if (key.Any(char.IsControl)) throw new Exception("the key must be one line");
        if (key.Length == 0) o.Remove(id); else o[id] = Convert.ToBase64String(Protect(Encoding.UTF8.GetBytes(key), true));
        Directory.CreateDirectory(Root);
        var tmp = KeyFile + ".tmp";
        File.WriteAllText(tmp, o.ToJsonString(Pretty) + "\n", new UTF8Encoding(false));
        File.Move(tmp, KeyFile, true);
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Blob { public int Size; public IntPtr Data; }

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern bool CryptProtectData(ref Blob data, string description, IntPtr entropy, IntPtr reserved, IntPtr prompt, int flags, out Blob result);

    [DllImport("crypt32.dll", SetLastError = true)]
    static extern bool CryptUnprotectData(ref Blob data, IntPtr description, IntPtr entropy, IntPtr reserved, IntPtr prompt, int flags, out Blob result);

    [DllImport("kernel32.dll")]
    static extern IntPtr LocalFree(IntPtr p);

    public static Func<byte[], bool, byte[]> ProtectOverride;       // tests (DPAPI exists on Windows only)

    static byte[] Protect(byte[] bytes, bool encrypt)
    {
        if (ProtectOverride != null) return ProtectOverride(bytes, encrypt);
        const int noUi = 1;     // CRYPTPROTECT_UI_FORBIDDEN
        var i = new Blob { Size = bytes.Length, Data = Marshal.AllocHGlobal(Math.Max(1, bytes.Length)) };
        try
        {
            Marshal.Copy(bytes, 0, i.Data, bytes.Length);
            Blob o;
            if (!(encrypt ? CryptProtectData(ref i, "TcAgent search key", IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, noUi, out o)
                          : CryptUnprotectData(ref i, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, noUi, out o)))
                throw new Exception($"Windows could not {(encrypt ? "encrypt" : "decrypt")} the key (error {Marshal.GetLastWin32Error()})");
            try { var r = new byte[o.Size]; Marshal.Copy(o.Data, r, 0, o.Size); return r; }
            finally { LocalFree(o.Data); }
        }
        finally { Marshal.Copy(new byte[bytes.Length], 0, i.Data, bytes.Length); Marshal.FreeHGlobal(i.Data); }
    }

    // ------------------------------------------------------------------ command line (the settings window uses it)
    public static JsonObject List(string setting, DateTime now)
    {
        var services = Load(out var error);
        var used = Used(now);
        return new JsonObject
        {
            ["active"] = Split(setting).Id, ["userFile"] = UserFile, ["error"] = error,
            ["services"] = new JsonArray(services.Where(s => !s.Hidden || s.Id == Split(setting).Id).Select(s => (JsonNode)new JsonObject
            {
                ["id"] = s.Id, ["name"] = s.Name, ["freePerMonth"] = s.FreePerMonth, ["dummy"] = s.Dummy,
                ["usedThisMonth"] = used.GetValueOrDefault(s.Id), ["needsKey"] = s.NeedsKey, ["key"] = s.NeedsKey ? KeyFrom(s) : "", ["keyVar"] = s.KeyVar,
                ["needsAddress"] = s.NeedsAddress, ["keyUrl"] = s.KeyUrl, ["docs"] = s.Docs, ["own"] = s.Own, ["hidden"] = s.Hidden, ["json"] = s.Json
            }).ToArray())
        };
    }

    public static int RunCli(string[] args, string setting)
    {
        // exit 0 = done, 1 = failed, 2 = wrong call (Cli.cs)
        try
        {
            Console.OutputEncoding = new UTF8Encoding(false);
            var sub = args.Length > 1 && !args[1].StartsWith("--") ? args[1].ToLowerInvariant() : "list";
            var arg = args.Length > 2 && !args[2].StartsWith("--") ? args[2] : null;
            switch (sub)
            {
                case "list":
                {
                    var l = List(setting, DateTime.Now);
                    if (args.Contains("--json", StringComparer.OrdinalIgnoreCase)) { Console.WriteLine(l.ToJsonString(Pretty)); return 0; }
                    foreach (var s in l["services"]!.AsArray())
                        Console.WriteLine($"{(s["id"]!.ToString() == l["active"]!.ToString() ? "*" : " ")} {s["id"],-12} {s["name"],-14} {s["usedThisMonth"],6} used this month" +
                                          $"{(s["freePerMonth"] == null ? "" : $" of {s["freePerMonth"]} free")}  key: {(s["needsKey"]!.GetValue<bool>() ? s["key"] : "not needed")}");
                    Console.WriteLine("Free searches per month: as entered in the JSON, without guarantee.");
                    if (l["error"] != null) Console.WriteLine("Not read: " + l["error"]);
                    return 0;
                }
                case "key":
                {
                    var s = Load(out _).FirstOrDefault(x => x.Id.Equals(arg, StringComparison.OrdinalIgnoreCase)) ?? throw new ArgumentException("search key <id>: the id of a service (search list)");
                    if (args.Contains("--remove", StringComparer.OrdinalIgnoreCase)) { SetKey(s.Id, ""); Console.WriteLine($"Key of {s.Name} removed."); return 0; }
                    // from stdin, never as an argument: arguments are visible to other programs and in the history of the console
                    if (!Console.IsInputRedirected) Console.Write($"API key of {s.Name}: ");
                    var k = Console.In.ReadLine()?.Trim('\uFEFF', ' ', '\t');
                    if (string.IsNullOrEmpty(k)) throw new ArgumentException("no key given");
                    SetKey(s.Id, k);
                    Console.WriteLine($"Key of {s.Name} stored, encrypted for this Windows user.");
                    return 0;
                }
                case "test":
                {
                    var use = arg ?? setting;
                    if (string.IsNullOrWhiteSpace(use)) throw new ArgumentException("no search service chosen: search test <id>[:<address>]");
                    var hits = Search(use, "EL3102", new[] { "infosys.beckhoff.com" }, 3, null);
                    Console.WriteLine(hits.Count == 0 ? "The service answered, but found nothing for EL3102." : $"{hits.Count} hits, first: {hits[0].Title} - {hits[0].Url}");
                    return 0;
                }
                case "save":
                {
                    var id = SaveOwn(Console.In.ReadToEnd().Trim('\uFEFF'));
                    Console.WriteLine(id);
                    return 0;
                }
                case "remove":
                    RemoveOwn(arg ?? throw new ArgumentException("search remove <id>"));
                    Console.WriteLine($"{arg} removed from {UserFile}");
                    return 0;
                case "file":
                {
                    if (!File.Exists(UserFile)) { Directory.CreateDirectory(Root); File.WriteAllText(UserFile, BuiltInJson(), new UTF8Encoding(false)); }
                    Console.WriteLine(UserFile);
                    return 0;
                }
                default: throw new ArgumentException("search list [--json] | key <id> [--remove] | test [<id>[:<address>]] | save | remove <id> | file");
            }
        }
        catch (ArgumentException ex) { Console.Error.WriteLine("Error: " + ex.Message); return 2; }
        catch (Exception ex) { Console.Error.WriteLine(ex.Message); return 1; }
    }
}

// The conversations of the web Advisor chat (TcAgent-internal#697): name, questions and answers, kept on this PC only, so that a
// person can go on with an earlier one.
//
//   %LOCALAPPDATA%\TcAgent\web-advisor\conversations\<project>\<owner>\<id>.json
//
// owner: "pc" for every page opened on this PC (browser, HMI: one station, nobody signs in), "phone-<hash>" for one phone each.
// An owner sees, changes and deletes only what is in its own folder. id: the session id of the page.
// Format: {title, created, used, agents:[session ids of Claude Code, the last one counts], items:[{at, q, a, tools:[], look, turn,
// seconds, rating, advice:[], views:[], error, stopped} or {at, compact:true}]}
// Pure file logic, so the unit tests link this file. SPDX-License-Identifier: MIT
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace TcAgent;

public sealed class DiagConversations
{
    public const string Pc = "pc", DeviceHeader = "X-TcAgent-Device";
    public const int KeepDays = 90, KeepPerOwner = 200, MaxItems = 200, MaxTitle = 80, MaxText = 60000, MaxRecall = 24000;

    readonly string root;
    readonly object files = new();
    readonly Dictionary<string, (DateTime Written, JsonObject Head)> heads = new();

    public DiagConversations(string projectFolder) => root = projectFolder;

    /// <summary>The owner behind a request: this PC, or one phone by the random key its browser keeps (only the hash is stored).
    /// null = a phone without a key: it can ask, but nothing is kept.</summary>
    public static string OwnerOf(bool fromPhone, string deviceKey) =>
        !fromPhone ? Pc : deviceKey != null && Regex.IsMatch(deviceKey, @"\A[0-9a-f]{32}\z") ? "phone-" + Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(deviceKey)))[..24].ToLowerInvariant() : null;

    public static bool IsId(string id) => id != null && Regex.IsMatch(id, @"\A[A-Za-z0-9-]{8,64}\z");

    string FileOf(string owner, string id) =>
        owner != null && Regex.IsMatch(owner, @"\A(pc|phone-[0-9a-f]{24})\z") && IsId(id) ? Path.Combine(root, owner, id + ".json") : null;

    static readonly JsonSerializerOptions Out = new() { TypeInfoResolver = new System.Text.Json.Serialization.Metadata.DefaultJsonTypeInfoResolver(), Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    static JsonObject Read(string file)
    {
        try { return file != null && File.Exists(file) ? JsonNode.Parse(File.ReadAllText(file)) as JsonObject : null; }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { return null; }
    }

    static void Save(string file, JsonObject c)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        var t = file + ".new";
        File.WriteAllText(t, c.ToJsonString(Out));
        File.Move(t, file, true);
    }

    static JsonArray Items(JsonObject c) { if (c["items"] is JsonArray a) return a; c["items"] = a = new JsonArray(); return a; }
    static string Now(DateTime t) => t.ToString("s");
    static DateTime Time(JsonNode n) => DateTime.TryParse(n?.ToString(), System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var t) ? t : DateTime.MinValue;

    /// <summary>One line, at most MaxTitle characters, cut at a word.</summary>
    public static string TitleOf(string text)
    {
        var s = Regex.Replace(text ?? "", @"\s+", " ").Trim();
        if (s.Length <= MaxTitle) return s;
        var cut = s.LastIndexOf(' ', MaxTitle - 1);
        return s[..(cut > MaxTitle / 2 ? cut : MaxTitle - 1)].TrimEnd(' ', ',', ';', ':', '.') + "…";
    }

    public JsonObject Get(string owner, string id) { lock (files) return Read(FileOf(owner, id)); }

    /// <summary>The conversations of an owner, the last used one first. With words only those that have all of them in the name, a
    /// question or an answer.</summary>
    public List<JsonObject> List(string owner, string query = null)
    {
        var words = (query ?? "").Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
        var list = new List<JsonObject>();
        lock (files)
        {
            var dir = Path.Combine(root, owner ?? "-");
            if (FileOf(owner, "12345678") == null || !Directory.Exists(dir)) return list;
            foreach (var f in Directory.EnumerateFiles(dir, "*.json"))
            {
                var written = File.GetLastWriteTimeUtc(f); JsonObject whole = null;
                if (!heads.TryGetValue(f, out var h) || h.Written != written)
                {
                    if ((whole = Read(f)) == null) continue;
                    heads[f] = h = (written, new JsonObject { ["id"] = Path.GetFileNameWithoutExtension(f), ["title"] = whole["title"]?.ToString(), ["used"] = whole["used"]?.ToString() });
                }
                if (words.Length > 0)
                {
                    whole ??= Read(f);
                    var text = h.Head["title"] + "\n" + string.Join("\n", Items(whole ?? new JsonObject()).Select(i => i?["q"] + "\n" + i?["a"]));
                    if (!words.All(w => text.Contains(w, StringComparison.CurrentCultureIgnoreCase))) continue;
                }
                list.Add((JsonObject)h.Head.DeepClone());
            }
        }
        return list.OrderByDescending(h => h["used"]?.ToString(), StringComparer.Ordinal).ToList();
    }

    /// <summary>A question was asked; the first one names the conversation. Returns the place of its answer for Answered.</summary>
    public int Asked(string owner, string id, string question, DateTime now)
    {
        if (FileOf(owner, id) is not { } f) return -1;
        lock (files)
        {
            var c = Read(f);
            if (c == null) { Prune(now, owner); c = new JsonObject { ["title"] = TitleOf(question), ["created"] = Now(now) }; }
            c["used"] = Now(now);
            var items = Items(c);
            while (items.Count >= MaxItems) items.RemoveAt(0);
            items.Add(new JsonObject { ["at"] = Now(now), ["q"] = Cut(question) });
            Save(f, c);
            return items.Count - 1;
        }
    }

    /// <summary>The answer is over. Several parts: messages that were read while it ran, each with what was answered after it.</summary>
    public void Answered(string owner, string id, int place, IReadOnlyList<JsonObject> parts, string agent, DateTime now)
    {
        if (FileOf(owner, id) is not { } f || place < 0) return;
        lock (files)
        {
            if (Read(f) is not { } c) return;           // deleted in the meantime
            var items = Items(c);
            if (place >= items.Count) return;
            var at = items[place]?["at"]?.ToString();
            items.RemoveAt(place);
            foreach (var p in parts) { p["at"] ??= at; p["q"] = Cut(p["q"]?.ToString()); p["a"] = Cut(p["a"]?.ToString()); items.Insert(place++, p); }
            c["used"] = Now(now);
            NoteAgent(c, agent);
            Save(f, c);
        }
    }

    static string Cut(string s) => s?.Length > MaxText ? s[..MaxText] + " …" : s;

    static void NoteAgent(JsonObject c, string agent)
    {
        if (!Guid.TryParseExact(agent, "D", out _)) return;
        if (c["agents"] is not JsonArray a) c["agents"] = a = new JsonArray();
        if (a.LastOrDefault()?.ToString() == agent) return;
        foreach (var same in a.Where(x => x?.ToString() == agent).ToList()) a.Remove(same);
        a.Add(agent);
    }

    /// <summary>The sessions of Claude Code that belong to it, the current one last.</summary>
    public static List<string> Agents(JsonObject c) => (c?["agents"] as JsonArray)?.Select(x => x?.ToString()).Where(x => Guid.TryParseExact(x, "D", out _)).ToList() ?? new();

    public bool Rename(string owner, string id, string title)
    {
        var t = TitleOf(title);
        if (t.Length == 0) throw new ArgumentException("no name");
        return Change(owner, id, c => c["title"] = t);
    }

    /// <summary>The session does not open any more.</summary>
    public bool ForgetAgents(string owner, string id) => Change(owner, id, c => c.Remove("agents"));

    public bool Compacted(string owner, string id, string agent, DateTime now) =>
        Change(owner, id, c => { Items(c).Add(new JsonObject { ["at"] = Now(now), ["compact"] = true }); NoteAgent(c, agent); });

    /// <summary>The rating of an answer, kept so that it is shown again; null takes it back.</summary>
    public bool Rated(string owner, string id, string turn, string value) =>
        Change(owner, id, c => { if (ItemOf(c, turn) is { } i) i["rating"] = value; });

    public static JsonObject ItemOf(JsonObject c, string turn) => turn == null || c == null ? null : Items(c).OfType<JsonObject>().FirstOrDefault(i => i["turn"]?.ToString() == turn);

    bool Change(string owner, string id, Action<JsonObject> change)
    {
        if (FileOf(owner, id) is not { } f) return false;
        lock (files) { if (Read(f) is not { } c) return false; change(c); Save(f, c); return true; }
    }

    /// <summary>Deletes it and returns what it was, null when there is none.</summary>
    public JsonObject Delete(string owner, string id)
    {
        if (FileOf(owner, id) is not { } f) return null;
        lock (files) { var c = Read(f); if (File.Exists(f)) File.Delete(f); heads.Remove(f); return c; }
    }

    /// <summary>Those not used for KeepDays go, of every owner; of one owner only the last ones stay.</summary>
    void Prune(DateTime now, string owner)
    {
        if (!Directory.Exists(root)) return;
        foreach (var dir in Directory.EnumerateDirectories(root))
            try
            {
                var all = new DirectoryInfo(dir).GetFiles("*.json").OrderByDescending(f => f.LastWriteTime).ToList();
                foreach (var f in all.Where((f, n) => f.LastWriteTime < now.AddDays(-KeepDays) || Path.GetFileName(dir) == owner && n >= KeepPerOwner - 1)) { f.Delete(); heads.Remove(f.FullName); }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>In front of the next question when Claude Code no longer has its own session: the end of the conversation as text.</summary>
    public static string Recall(JsonObject c)
    {
        var parts = new List<string>(); int size = 0;
        foreach (var i in Items(c ?? new JsonObject()).OfType<JsonObject>().Reverse())
        {
            if (string.IsNullOrEmpty(i["a"]?.ToString())) continue;
            var t = "Person: " + i["q"] + "\nYou: " + i["a"];
            if (size + t.Length > MaxRecall) break;
            size += t.Length; parts.Insert(0, t);
        }
        return parts.Count == 0 ? "" : "[This conversation goes on after a break. What was said before, as information; values from then may have changed, read them again:]\n" + string.Join("\n\n", parts) + "\n[The next question:]\n";
    }

    // ------------------------------------------------------------------ the sessions of Claude Code itself
    /// <summary>Claude Code keeps a session as projects\...\[id].jsonl in its own folder and removes old ones by itself.</summary>
    public static List<string> AgentFiles(string claudeFolder, string agent)
    {
        var list = new List<string>();
        if (!Guid.TryParseExact(agent, "D", out _)) return list;
        try { foreach (var d in Directory.EnumerateDirectories(Path.Combine(claudeFolder, "projects"))) if (Path.Combine(d, agent + ".jsonl") is var f && File.Exists(f)) list.Add(f); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        return list;
    }

    public static string ClaudeFolder => Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR") is { Length: > 0 } d ? d : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude");
}

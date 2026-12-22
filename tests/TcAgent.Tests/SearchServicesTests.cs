// The web search services of tc_docs (SearchServices.cs): definitions, request, answer, count, keys - against a local server.
using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Xunit;

namespace TcAgent.Tests;

public sealed class SearchServicesTests : IDisposable
{
    readonly string dir = Path.Combine(Path.GetTempPath(), "tcagent-tests-" + Guid.NewGuid().ToString("N")[..8]);
    static readonly string[] Hosts = { "infosys.beckhoff.com", "example.com" };

    public SearchServicesTests()
    {
        Directory.CreateDirectory(dir);
        SearchServices.RootOverride = dir;
        SearchServices.ProtectOverride = (b, _) => b.Select(x => (byte)(x ^ 0x5A)).ToArray();
    }

    public void Dispose()
    {
        SearchServices.RootOverride = null; SearchServices.ProtectOverride = null;
        try { Directory.Delete(dir, true); } catch { }
    }

    static SearchServices.Service Get(string id) => SearchServices.Load(out _).Single(s => s.Id == id);

    /// <summary>Two services as a user would describe them: POST with a list of sites, GET with site: in the query.</summary>
    const string Post = """{"id":"p","name":"P","url":"https://p.test/search","method":"POST","headers":{"x-api-key":"{key}"},"body":{"query":"{query}","n":"{count}","sites":"{domains}","contents":{"highlights":true}},"text":"highlights"}""";
    const string Query = """{"id":"g","url":"https://g.test/s?q={querySites}&count={count}","headers":{"T":"{key}"},"results":"web.results","text":"description"}""";
    static SearchServices.Service Def(string json) => SearchServices.Parse("{\"services\":[" + json + "]}", true).Single();

    static List<JsonNode> Listed(string setting) => SearchServices.List(setting, DateTime.Now)["services"]!.AsArray().Select(x => x!).ToList();

    [Fact]
    public void Only_a_dummy_is_shipped()
    {
        var s = Assert.Single(Listed(""));
        Assert.Equal("user-defined", s["id"]!.ToString());
        Assert.True(s["dummy"]!.GetValue<bool>());
        Assert.Null(s["freePerMonth"]);
        Assert.Contains("example address", Assert.ThrowsAny<Exception>(() => SearchServices.Search("user-defined", "x", Hosts, 5, null)).Message);
        Assert.Contains("example address", Assert.Throws<ArgumentException>(() => SearchServices.SaveOwn(s["json"]!.ToString())).Message);
        // filled in: the same entry, no dummy any more
        Assert.Equal("user-defined", SearchServices.SaveOwn(s["json"]!.ToString().Replace("search.example.com", "search.test")));
        s = Assert.Single(Listed(""));
        Assert.False(s["dummy"]!.GetValue<bool>()); Assert.True(s["own"]!.GetValue<bool>());
        SearchServices.RemoveOwn("user-defined");
        Assert.True(Get("user-defined").Dummy);
    }

    [Fact]
    public void The_value_of_older_versions_still_works()
    {
        var c = SearchServices.Build(Get("searxng"), "x", Array.Empty<string>(), null, 5, null, "https://search.company.test");
        Assert.Equal("https://search.company.test/search?format=json&q=x", c.Url);
        Assert.Contains("needs its address", Assert.ThrowsAny<Exception>(() => SearchServices.Search("searxng", "x", Hosts, 5, null)).Message);
        Assert.Equal(2, Listed("searxng:https://search.company.test").Count);
    }

    [Fact]
    public void Post_body_gets_query_number_and_list()
    {
        var c = SearchServices.Build(Def(Post), "EL3102 \"range\" {key}", Hosts, null, 10, "secret", "");
        var b = JsonNode.Parse(c.Body)!;
        Assert.Equal("EL3102 \"range\" {key}", b["query"]!.ToString());      // a placeholder in the query stays text
        Assert.Equal(10, b["n"]!.GetValue<int>());
        Assert.Equal(Hosts, b["sites"]!.AsArray().Select(x => x!.ToString()));
        Assert.True(b["contents"]!["highlights"]!.GetValue<bool>());
        Assert.Contains(("x-api-key", "secret"), c.Headers);
        Assert.DoesNotContain("secret", c.Body + c.Url);
    }

    [Fact]
    public void Get_address_is_escaped_and_has_the_sites()
    {
        var c = SearchServices.Build(Def(Query), "a&b", Hosts, null, 5, "k", "");
        Assert.Null(c.Body);
        Assert.Contains("q=a%26b%20site%3Ainfosys.beckhoff.com%20OR%20site%3Aexample.com&count=5", c.Url);
    }

    [Fact]
    public void Answer_is_read_by_path_and_lists_are_joined()
    {
        var r = SearchServices.Read(Def(Query), """{"web":{"results":[{"title":"T","url":"https://e/1","description":"a\n  b"},{"title":"no link"}]}}""");
        Assert.Equal(new[] { new SearchServices.Result("T", "https://e/1", "a b") }, r);
        r = SearchServices.Read(Def(Post), """{"results":[{"title":"T","url":"https://e/1","highlights":["a","b"]}]}""");
        Assert.Equal("a ... b", r.Single().Text);
        Assert.Empty(SearchServices.Read(Def(Post), """{"other":1}"""));
    }

    [Fact]
    public void One_own_service_is_saved_and_removed_the_others_stay()
    {
        File.WriteAllText(SearchServices.UserFile, "{ // by hand\n \"services\": [ {\"id\":\"one\",\"url\":\"https://one.test\"} ] }");
        Assert.Equal("p", SearchServices.SaveOwn(Post.Replace("\"id\":\"p\"", "\"id\":\"P\"")));
        Assert.Equal("P", Get("p").Name); Assert.True(Get("one").Own);
        Assert.Contains("// by hand", File.ReadAllText(SearchServices.UserFile + ".bak"));
        SearchServices.SaveOwn(Post.Replace("\"P\"", "\"Again\""));
        Assert.Equal("Again", Get("p").Name);
        Assert.Equal(new[] { "user-defined", "one", "p" }, Listed("").Select(x => x["id"]!.ToString()));
        SearchServices.RemoveOwn("p");
        Assert.Throws<ArgumentException>(() => SearchServices.RemoveOwn("p"));
        Assert.True(Get("one").Own);
    }

    [Fact]
    public void What_cannot_work_is_not_saved()
    {
        foreach (var bad in new[] { "{", "[]", "{\"id\":\"a b\",\"url\":\"https://e.test\"}", "{\"id\":\"a\"}", "{\"id\":\"a\",\"url\":\"file:///c:/x\"}" })
            Assert.Throws<ArgumentException>(() => SearchServices.SaveOwn(bad));
        Assert.False(File.Exists(SearchServices.UserFile));
        File.WriteAllText(SearchServices.UserFile, "{ broken");
        Assert.Contains("correct it first", Assert.ThrowsAny<Exception>(() => SearchServices.SaveOwn(Post)).Message);
        Assert.Equal("{ broken", File.ReadAllText(SearchServices.UserFile));
        Assert.True(SearchServices.Load(out var error).Single(s => !s.Hidden).Dummy);
        Assert.Contains("search-services.json", error);
    }

    [Fact]
    public void Key_is_stored_encrypted_and_can_be_removed()
    {
        SearchServices.SaveOwn(Post);
        SearchServices.SetKey("p", " my-secret ");
        Assert.DoesNotContain("my-secret", File.ReadAllText(Path.Combine(dir, "search-keys.json")));
        string State() => SearchServices.List("p", DateTime.Now)["services"]!.AsArray().Single(s => s!["id"]!.ToString() == "p")!["key"]!.ToString();
        Assert.Equal("stored", State());
        Assert.DoesNotContain("my-secret", SearchServices.List("p", DateTime.Now).ToJsonString());
        SearchServices.SetKey("p", "");
        Assert.NotEqual("stored", State());
    }

    [Fact]
    public void Google_and_missing_things_are_explained()
    {
        Assert.Contains("2027-01-01", Assert.ThrowsAny<Exception>(() => SearchServices.Search("google:k:id", "x", Hosts, 5, null)).Message);
        File.WriteAllText(SearchServices.UserFile, """{"services":[{"id":"nokey","url":"https://e.test","headers":{"k":"{key}"}}]}""");
        Assert.Contains("needs an API key", Assert.ThrowsAny<Exception>(() => SearchServices.Search("nokey", "x", Hosts, 5, null)).Message);
    }

    /// <summary>A local server that answers once per given status.</summary>
    static (string Url, Task<List<string>> Seen) Serve(params (int Status, string Body)[] answers)
    {
        var port = Random.Shared.Next(20000, 50000);
        var l = new HttpListener(); l.Prefixes.Add($"http://127.0.0.1:{port}/"); l.Start();
        return ($"http://127.0.0.1:{port}", Task.Run(() =>
        {
            var seen = new List<string>();
            foreach (var (status, body) in answers)
            {
                var c = l.GetContext();
                using var r = new StreamReader(c.Request.InputStream);
                seen.Add($"{c.Request.HttpMethod} {c.Request.Headers["X-Key"]} {r.ReadToEnd()}");
                c.Response.StatusCode = status;
                if (status == 302) c.Response.RedirectLocation = "http://127.0.0.1:1/";
                c.Response.OutputStream.Write(Encoding.UTF8.GetBytes(body)); c.Response.Close();
            }
            l.Stop();
            return seen;
        }));
    }

    [Fact]
    public async Task Searches_are_sent_counted_and_errors_never_show_the_key()
    {
        var (url, seen) = Serve((200, """{"results":[{"title":"T","url":"https://infosys.beckhoff.com/x","content":"c"}]}"""), (429, "limit for key s3cret"), (401, "bad"), (302, ""));
        File.WriteAllText(SearchServices.UserFile, $$"""{"services":[{"id":"own","freePerMonth":4,"method":"POST","url":"{{url}}/s","headers":{"X-Key":"{key}"},"body":{"q":"{query}"} }]}""");
        SearchServices.SetKey("own", "s3cret");
        Assert.Equal("T", SearchServices.Search("own", "EL3102", Hosts, 5, "Machine").Single().Title);
        Assert.Null(SearchServices.QuotaNote("own", DateTime.Now));
        var quota = Assert.ThrowsAny<Exception>(() => SearchServices.Search("own", "x", Hosts, 5, null)).Message;
        Assert.Contains("used up", quota); Assert.DoesNotContain("s3cret", quota);
        Assert.Contains("not accepted", Assert.ThrowsAny<Exception>(() => SearchServices.Search("own", "x", Hosts, 5, null)).Message);
        Assert.ThrowsAny<Exception>(() => SearchServices.Search("own", "x", Hosts, 5, null));       // a redirect is not followed with the key
        Assert.Equal("POST s3cret {\"q\":\"EL3102\"}", (await seen)[0]);

        Assert.Equal(4, SearchServices.Used(DateTime.Now)["own"]);
        Assert.Contains("4 of 4 free searches", SearchServices.QuotaNote("own", DateTime.Now));
        var lines = File.ReadAllLines(Directory.GetFiles(Path.Combine(dir, "usage")).Single()).Select(x => JsonNode.Parse(x)!).ToList();
        Assert.Equal("Machine", lines[0]["solution"]!.ToString()); Assert.Equal(1, lines[0]["results"]!.GetValue<int>());
        Assert.Equal(new[] { null, "quota", "auth", "other" }, lines.Select(x => x["error"]?.ToString()));
    }

    [Fact]
    public void Key_goes_over_https_only()
    {
        File.WriteAllText(SearchServices.UserFile, """{"services":[{"id":"own","url":"http://search.test/","headers":{"X-Key":"{key}"}}]}""");
        SearchServices.SetKey("own", "k");
        Assert.Contains("https only", Assert.ThrowsAny<Exception>(() => SearchServices.Search("own", "x", Hosts, 5, null)).Message);
        Assert.Empty(SearchServices.Used(DateTime.Now));
    }
}

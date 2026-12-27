// The way from a phone to the web Advisor (TcAgent-internal#653, first version to try the idea; what is missing for a plant is in
// #672). The server itself stays on localhost. A person opens this gate at the PC: it listens on ONE address of the PC, speaks TLS
// only, lets in who has scanned the code (random, once, two minutes), and closes by itself after an hour. What a phone may ask is
// a list; everything else - changing views and documents, orders, opening the gate - is refused here, before the server sees it.
//
//   phone  --TLS-->  gate (this file)  --http-->  localhost:<port> (DiagServer.cs), marked with PhoneHeader
//
// The certificate is kept for a year (DiagPhoneCertificate), so the phone warns the first time only; the PC shows its fingerprint.
// SPDX-License-Identifier: MIT
using System.Collections.Concurrent;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace TcAgent;

/// <summary>What a phone may ask and how a request of it looks. Pure rules, no network.</summary>
public static class DiagPhoneRules
{
    public const string PhoneHeader = "X-TcAgent-Phone", Cookie = "__Host-tcagent";
    public const int MaxHead = 16 * 1024;

    static readonly HashSet<string> view = new(StringComparer.Ordinal)
    {
        "GET /", "GET /index.html", "GET /style.css", "GET /own.css", "GET /blocks.js", "GET /app.js", "GET /texts.js", "GET /qr.js", "GET /io.js", "GET /pdf.js", "GET /logo.png", "GET /api/style", "GET /api/pages", "GET /api/page",
        "GET /api/members", "GET /api/language", "GET /api/health", "GET /api/read", "GET /api/stream", "POST /api/trace", "POST /api/trace/stop", "GET /api/trace", "GET /api/trace.csv", "POST /api/condition",
        "GET /api/sequence", "GET /api/sequence/live", "GET /api/sequence/step", "GET /api/advisor", "GET /api/signals", "GET /api/io/at", "GET /api/history"
    };
    static readonly HashSet<string> chat = new(StringComparer.Ordinal)
    {
        "GET /docs", "GET /pdfjs.mjs", "GET /pdfjs.worker.mjs", "GET /api/docs", "GET /api/doc", "GET /api/prompts", "GET /api/symbols", "POST /api/chat", "POST /api/chat/bye", "POST /api/chat/stop", "POST /api/voice", "POST /api/voice/load"
    };

    /// <summary>A new address of the server is closed for phones until it is in the list.</summary>
    public static bool Allowed(string method, string path, bool withChat)
    {
        var r = method + " " + path;
        if (view.Contains(r) || withChat && chat.Contains(r)) return true;
        return method == "GET" && (Regex.IsMatch(path, @"\A/(p/[a-z0-9-]{1,60}|s/[SK][1-9][0-9]{0,5})\z") || withChat && Regex.IsMatch(path, @"\A/(doc|pdf)/[0-9a-f]{16}\z"));
    }

    public sealed record Head(string Method, string Target, string Path, List<(string Name, string Value)> Fields)
    {
        public string this[string name] => Fields.FirstOrDefault(f => f.Name.Equals(name, StringComparison.OrdinalIgnoreCase)).Value;
        public long Length => long.TryParse(this["Content-Length"], out var n) && n >= 0 ? n : 0;
    }

    static readonly Regex Field = new(@"\A[A-Za-z0-9!#$%&'*+.^_`|~-]{1,64}\z", RegexOptions.CultureInvariant);

    /// <summary>The head of a request; null = not a request we understand. Strict on purpose: two programs that read one request
    /// differently are how somebody gets past a gate.</summary>
    public static Head Parse(string text)
    {
        var lines = text.Split("\r\n");
        var m = Regex.Match(lines[0], @"\A(GET|POST) (/[!-~]*) HTTP/1\.1\z");
        if (!m.Success) return null;
        var fields = new List<(string Name, string Value)>();
        foreach (var l in lines.Skip(1))
        {
            if (l.Length == 0) continue;
            var i = l.IndexOf(':');
            if (i < 1 || !Field.IsMatch(l[..i]) || l.Any(c => c < ' ' && c != '\t' || c == 127)) return null;
            fields.Add((l[..i], l[(i + 1)..].Trim()));
        }
        int Count(string n) => fields.Count(f => f.Name.Equals(n, StringComparison.OrdinalIgnoreCase));
        if (Count("Host") != 1 || Count("Transfer-Encoding") > 0 || Count("Content-Length") > 1) return null;
        if (fields.FirstOrDefault(f => f.Name.Equals("Content-Length", StringComparison.OrdinalIgnoreCase)).Value is { } n && !Regex.IsMatch(n, @"\A\d{1,9}\z")) return null;
        var target = m.Groups[2].Value; var path = target.Split('?')[0];
        if (path.Contains('%') || path.Contains("//") || path.Contains("..") || path.Contains('\\') || target.Contains('#')) return null;      // none of our addresses has them
        return new Head(m.Groups[1].Value, target, path, fields);
    }

    static readonly HashSet<string> passed = new(StringComparer.OrdinalIgnoreCase) { "Accept", "Accept-Language", "Content-Type", "Content-Length", "User-Agent", "Sec-Fetch-Site", "Sec-Fetch-Mode", "Sec-Fetch-Dest", DiagRequests.RequestHeader };

    /// <summary>The request for the server: only the fields it needs, marked as one of a phone - whatever the phone wrote there.</summary>
    public static string Forward(Head h, int port, bool withChat)
    {
        var sb = new StringBuilder($"{h.Method} {h.Target} HTTP/1.1\r\nHost: localhost:{port}\r\nConnection: close\r\n{PhoneHeader}: {(withChat ? "chat" : "view")}\r\n");
        foreach (var (n, v) in h.Fields.Where(f => passed.Contains(f.Name))) sb.Append(n).Append(": ").Append(v).Append("\r\n");
        if (h.Method == "POST" && h["Content-Length"] == null) sb.Append("Content-Length: 0\r\n");
        return sb.Append("\r\n").ToString();
    }

    public static string CookieOf(Head h) => (h["Cookie"] ?? "").Split(';').Select(c => c.Trim()).FirstOrDefault(c => c.StartsWith(Cookie + "=", StringComparison.Ordinal))?[(Cookie.Length + 1)..];

    public static string NameOf(string agent) => agent == null ? "?" : agent.Contains("iPhone") ? "iPhone" : agent.Contains("iPad") ? "iPad" : agent.Contains("Android") ? Regex.Match(agent, @"Android [\d.]+; ([A-Za-z0-9 _-]{1,30})") is { Success: true } m && m.Groups[1].Value.Trim() is { Length: > 1 } n ? "Android, " + n : "Android" : agent.Contains("Windows") ? "Windows" : agent.Contains("Mac") ? "Mac" : "?";
}

public sealed class DiagPhone : IDisposable
{
    public static readonly TimeSpan Open = TimeSpan.FromHours(1), CodeLife = TimeSpan.FromMinutes(2);
    const int MaxPhones = 5, MaxConnections = 60, MaxWrong = 10;

    sealed class Phone { public string Id, Name; public DateTime Since, Seen; public string From; }

    readonly int serverPort;
    readonly bool withChat;
    readonly IPAddress address;
    readonly int port;
    readonly X509Certificate2 certificate;
    /// <summary>What a phone installs to trust this PC, without any key.</summary>
    public byte[] Authority { get; }
    readonly TcpListener listener;
    readonly CancellationTokenSource end = new();
    readonly ConcurrentDictionary<string, Phone> phones = new();        // hash of the cookie -> phone
    readonly SemaphoreSlim places = new(MaxConnections, MaxConnections);
    readonly DateTime until = DateTime.Now + Open;
    readonly object gate = new();
    readonly Action<string, string> audit;
    readonly Timer over;
    string code; DateTime codeUntil; int wrong;

    string Site => port == 443 ? address.ToString() : $"{address}:{port}";
    public bool Ended => end.IsCancellationRequested;

    public DiagPhone(int serverPort, string certificateFile, string wantedAddress, int port, bool withChat, Action<string, string> audit)
    {
        this.serverPort = serverPort; this.port = port; this.withChat = withChat; this.audit = audit;
        address = AddressOf(wantedAddress);
        (certificate, Authority) = DiagPhoneCertificate.For(address, Addresses(), certificateFile, DateTimeOffset.Now);
        listener = new TcpListener(address, port);
        try { listener.Start(); }
        catch (SocketException ex) { certificate.Dispose(); throw new ArgumentException($"{address}:{port} could not be opened: {ex.Message}"); }
        over = new Timer(_ => Dispose(), null, Open, Timeout.InfiniteTimeSpan);
        audit("phone access on", $"{address}:{port}, {(withChat ? "with chat" : "views")}, until {until:HH:mm}");
        _ = Task.Run(Accept);
    }

    /// <summary>The addresses this PC has in a network, the ones with a way out first.</summary>
    public static List<IPAddress> Addresses() =>
        NetworkInterface.GetAllNetworkInterfaces().Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
            .Select(n => n.GetIPProperties()).OrderBy(p => p.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any)) ? 0 : 1)
            .SelectMany(p => p.UnicastAddresses).Select(a => a.Address).Where(a => a.AddressFamily == AddressFamily.InterNetwork && !a.ToString().StartsWith("169.254.")).ToList();

    /// <summary>https://address:port as phones see it, also while the access is closed: it stands in the QR codes of the I/Os.</summary>
    public static string SiteOf(string wanted, int port) => "https://" + AddressOf(wanted) + (port == 443 ? "" : ":" + port);

    static IPAddress AddressOf(string wanted)
    {
        var all = Addresses();
        if (string.IsNullOrWhiteSpace(wanted)) return all.FirstOrDefault() ?? throw new ArgumentException("this PC is in no network");
        return IPAddress.TryParse(wanted.Trim(), out var a) && all.Contains(a) ? a : throw new ArgumentException($"this PC does not have the address {wanted.Trim()} (it has: {string.Join(", ", all)})");
    }

    static string Random() => Convert.ToHexString(RandomNumberGenerator.GetBytes(24)).ToLowerInvariant();
    static string Hash(string s) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(s)));

    /// <summary>A new code; the one before is worth nothing any more. It is behind the #, so no program on the way writes it down.</summary>
    public JsonObject NewCode()
    {
        lock (gate) { code = Random(); codeUntil = DateTime.UtcNow + CodeLife; wrong = 0; return new JsonObject { ["url"] = $"https://{Site}/#{code}", ["seconds"] = (int)CodeLife.TotalSeconds }; }
    }

    public JsonObject State() => new()
    {
        ["open"] = !Ended, ["address"] = Site, ["port"] = port, ["minutes"] = Math.Max(0, (int)Math.Ceiling((until - DateTime.Now).TotalMinutes)), ["chat"] = withChat,
        ["fingerprint"] = string.Join(" ", certificate.GetCertHashString(HashAlgorithmName.SHA256).Chunk(4).Select(c => new string(c))),
        ["phones"] = new JsonArray(phones.Values.OrderBy(p => p.Since).Select(p => (JsonNode)new JsonObject { ["id"] = p.Id, ["name"] = p.Name, ["from"] = p.From, ["since"] = p.Since.ToString("s"), ["seen"] = p.Seen.ToString("s") }).ToArray())
    };

    public void Remove(string id)
    {
        foreach (var p in phones.Where(p => p.Value.Id == id)) if (phones.TryRemove(p.Key, out _)) audit("phone removed", p.Value.Name);
    }

    async Task Accept()
    {
        while (!Ended)
        {
            TcpClient c;
            try { await places.WaitAsync(end.Token); c = await listener.AcceptTcpClientAsync(end.Token); }
            catch (Exception ex) when (ex is OperationCanceledException or SocketException or ObjectDisposedException) { if (Ended) return; continue; }
            _ = Task.Run(async () =>
            {
                try { using (c) await Serve(c); }
                catch (Exception ex) when (ex is IOException or AuthenticationException or OperationCanceledException or SocketException or ObjectDisposedException or InvalidOperationException) { }
                catch (Exception ex) { Log.Error("web Advisor, phone: " + ex); }
                finally { places.Release(); }
            });
        }
    }

    async Task Serve(TcpClient c)
    {
        c.NoDelay = true;
        var from = (c.Client.RemoteEndPoint as IPEndPoint)?.Address.ToString();
        using var start = CancellationTokenSource.CreateLinkedTokenSource(end.Token); start.CancelAfter(TimeSpan.FromSeconds(15));      // who sends nothing takes no place
        await using var tls = new SslStream(c.GetStream());
        await tls.AuthenticateAsServerAsync(new SslServerAuthenticationOptions { ServerCertificate = certificate, EnabledSslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13, ClientCertificateRequired = false }, start.Token);
        var buf = new byte[DiagPhoneRules.MaxHead]; int n = 0, headEnd = -1;
        while (headEnd < 0)
        {
            if (n == buf.Length) { await Answer(tls, 431, "text/plain", "too large"); return; }
            var got = await tls.ReadAsync(buf.AsMemory(n), start.Token);
            if (got == 0) return;
            n += got; headEnd = buf.AsSpan(0, n).IndexOf("\r\n\r\n"u8);
        }
        var h = DiagPhoneRules.Parse(Encoding.Latin1.GetString(buf, 0, headEnd));
        if (h == null) { await Answer(tls, 400, "text/plain", "bad request"); return; }
        if (h["Host"] != Site) { await Answer(tls, 421, "text/plain", "wrong address"); return; }
        var body = buf.AsMemory(headEnd + 4, n - headEnd - 4);
        if (h.Method == "GET" && h.Length > 0 || body.Length > h.Length || h.Length > (h.Path == "/api/voice" ? DiagVoice.MaxBytes : h.Path == "/pair" ? 1024 : DiagRequests.MaxBodyBytes)) { await Answer(tls, 413, "text/plain", "too large"); return; }

        if (h.Method == "POST" && h.Path == "/pair") { await Pair(tls, h, body, from, start.Token); return; }
        var phone = DiagPhoneRules.CookieOf(h) is { } cookie && phones.TryGetValue(Hash(cookie), out var known) ? known : null;
        if (phone == null)
        {
            if (h.Method == "GET" && (h.Path is "/" or "/docs" || h.Path.StartsWith("/p/") || h.Path.StartsWith("/s/"))) await Answer(tls, 200, "text/html", PairPage(out var nonce), $"Content-Security-Policy: default-src 'none'; style-src 'nonce-{nonce}'; script-src 'nonce-{nonce}'; connect-src 'self'; frame-ancestors 'none'; base-uri 'none'; form-action 'none'\r\n");
            else await Answer(tls, 401, "application/json", "{\"error\":\"not connected any more - scan a new code / nicht mehr verbunden - bitte neuen Code scannen\"}");
            return;
        }
        phone.Seen = DateTime.Now;
        if (!DiagPhoneRules.Allowed(h.Method, h.Path, withChat)) { await Answer(tls, 403, "application/json", "{\"error\":\"not from a phone / nicht vom Handy aus\"}"); return; }
        await Pass(tls, h, body, start, phone);
    }

    async Task Pair(SslStream tls, DiagPhoneRules.Head h, Memory<byte> first, string from, CancellationToken stop)
    {
        if (h["Content-Type"] != "application/json" || h[DiagRequests.RequestHeader] != "1") { await Answer(tls, 403, "application/json", "{}"); return; }
        var b = new byte[h.Length]; first.CopyTo(b); await tls.ReadExactlyAsync(b.AsMemory(first.Length), stop);
        string given; try { given = JsonNode.Parse(b)?["code"]?.ToString() ?? ""; } catch (JsonException) { given = ""; }
        lock (gate)
        {
            var ok = code != null && DateTime.UtcNow < codeUntil && phones.Count < MaxPhones && CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(Hash(given)), Encoding.UTF8.GetBytes(Hash(code)));
            if (ok) code = null; else { if (++wrong >= MaxWrong) code = null; given = null; }
        }
        if (given == null) { audit("phone refused", from); await Answer(tls, 403, "application/json", "{}"); return; }
        var cookie = Random();
        var p = new Phone { Id = Random()[..12], Name = DiagPhoneRules.NameOf(h["User-Agent"]), From = from, Since = DateTime.Now, Seen = DateTime.Now };
        phones[Hash(cookie)] = p;
        audit("phone connected", $"{p.Name}, {from}");
        await Answer(tls, 200, "application/json", "{\"ok\":true}", $"Set-Cookie: {DiagPhoneRules.Cookie}={cookie}; Path=/; Secure; HttpOnly; SameSite=Strict; Max-Age={(int)Open.TotalSeconds}\r\n");
    }

    async Task Pass(SslStream tls, DiagPhoneRules.Head h, Memory<byte> first, CancellationTokenSource start, Phone phone)
    {
        using var inner = new TcpClient { NoDelay = true };
        await inner.ConnectAsync(IPAddress.Loopback, serverPort, start.Token);
        await using var s = inner.GetStream();
        await s.WriteAsync(Encoding.Latin1.GetBytes(DiagPhoneRules.Forward(h, serverPort, withChat)), start.Token);
        await s.WriteAsync(first, start.Token);
        start.CancelAfter(TimeSpan.FromSeconds(60));
        var buf = new byte[32768];
        for (var left = h.Length - first.Length; left > 0;)
        {
            var got = await tls.ReadAsync(buf.AsMemory(0, (int)Math.Min(left, buf.Length)), start.Token);
            if (got == 0) return;
            await s.WriteAsync(buf.AsMemory(0, got), start.Token); left -= got;
        }
        start.CancelAfter(Timeout.InfiniteTimeSpan);
        // the phone goes away or is removed: the answer (a live view, a chat) ends at once
        using var gone = CancellationTokenSource.CreateLinkedTokenSource(end.Token);
        var watch = Task.Run(async () => { try { await tls.ReadAsync(new byte[1], gone.Token); } catch { } gone.Cancel(); });
        using var removed = new Timer(_ => { if (!phones.Values.Contains(phone)) try { gone.Cancel(); } catch (ObjectDisposedException) { } }, null, 1000, 1000);
        try { for (int got; (got = await s.ReadAsync(buf, gone.Token)) > 0;) { await tls.WriteAsync(buf.AsMemory(0, got), gone.Token); await tls.FlushAsync(gone.Token); } }
        finally { gone.Cancel(); await watch; }
        await tls.ShutdownAsync();
    }

    static async Task Answer(SslStream tls, int status, string type, string text, string more = "")
    {
        var b = Encoding.UTF8.GetBytes(text);
        await tls.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 {status} {(status == 200 ? "OK" : "No")}\r\nContent-Type: {type}; charset=utf-8\r\nContent-Length: {b.Length}\r\nCache-Control: no-store\r\nX-Content-Type-Options: nosniff\r\nReferrer-Policy: no-referrer\r\nConnection: close\r\n{more}\r\n"));
        await tls.WriteAsync(b); await tls.FlushAsync(); await tls.ShutdownAsync();
    }

    /// <summary>All that a phone without a session gets to see.</summary>
    static string PairPage(out string nonce)
    {
        nonce = Random();
        return $$"""
        <!doctype html><html lang="en"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1"><title>TcAgent Web Advisor</title>
        <style nonce="{{nonce}}">body{font:17px/1.5 system-ui,sans-serif;margin:0;min-height:100vh;display:grid;place-items:center;background:#EEF0F2;color:#1E2227}main{padding:24px;max-width:420px;text-align:center}h1{font-size:21px}</style></head>
        <body><main><h1>TcAgent Web Advisor</h1><p id="t">...</p></main><script nonce="{{nonce}}">
        // a scanned signal is opened after the phone is connected, also in another tab of it
        const keep = v => { try { if (v) localStorage.setItem("tcagent-next", v + " " + Date.now()); else { const [p, t] = (localStorage.getItem("tcagent-next") || "").split(" "); localStorage.removeItem("tcagent-next"); return /^\/s\/[SK]\d+$/.test(p) && Date.now() - t < 900000 ? p : "/"; } } catch { return "/"; } };
        const signal = /^\/s\/([SK]\d+)$/.exec(location.pathname);
        const de = /^de/i.test(navigator.language), say = (d, e) => { document.getElementById("t").textContent = de ? d : e; }, code = location.hash.slice(1);
        history.replaceState(null, "", location.pathname);
        const no = () => say("Der Code gilt nicht oder nicht mehr. Bitte am PC im About-Fenster einen neuen Code anzeigen und scannen.", "The code is not valid (any more). Please show a new code in the About window at the PC and scan it.");
        if (!code && signal) { keep(signal[0]); say("Signal " + signal[1] + ": Dieses Handy ist noch nicht verbunden. Bitte am PC im Web Advisor das Bild oben links antippen, den Code anzeigen und scannen. Danach \u00f6ffnet sich das Signal.", "Signal " + signal[1] + ": this phone is not connected yet. At the PC, press the picture at the top left of the web Advisor, show the code and scan it. Then the signal opens."); }
        else if (!code) no(); else { say("Verbinde ...", "Connecting ...");
          fetch("/pair", { method:"POST", headers:{ "Content-Type":"application/json", "X-TcAgent-Request":"1" }, body:JSON.stringify({ code }) }).then(r => r.ok ? location.replace(keep()) : no(), no); }
        </script></body></html>
        """;
    }

    public void Dispose()
    {
        lock (gate) { if (Ended) return; end.Cancel(); code = null; }
        try { listener.Stop(); } catch (SocketException) { }
        phones.Clear(); over?.Dispose(); audit("phone access off", null);
    }
}

/// <summary>The certificate of the access and the authority that signed it. The key of the authority exists only while it signs this
/// one certificate and is never written: whoever installs the authority on a phone trusts these addresses of this PC and nothing else.</summary>
public static class DiagPhoneCertificate
{
    public static (X509Certificate2 Certificate, byte[] Authority) For(IPAddress address, IEnumerable<IPAddress> addresses, string file, DateTimeOffset now)
    {
        if (Kept(file, address, now) is { } kept) return kept;
        using var rootKey = ECDsa.Create(ECCurve.NamedCurves.nistP256); using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var root = new CertificateRequest($"CN=TcAgent Web Advisor {Regex.Replace(Environment.MachineName, "[^A-Za-z0-9-]", "")} {now:yyyy-MM-dd}", rootKey, HashAlgorithmName.SHA256);
        root.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, true, 0, true));
        root.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign, true));
        root.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(root.PublicKey, false));
        using var authority = root.CreateSelfSigned(now.AddDays(-1), now.AddDays(397));

        var r = new CertificateRequest("CN=TcAgent Web Advisor", key, HashAlgorithmName.SHA256);
        var names = new SubjectAlternativeNameBuilder(); foreach (var a in addresses.Append(address).Distinct()) names.AddIpAddress(a);
        r.CertificateExtensions.Add(names.Build());
        r.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
        r.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature, true));
        r.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(new OidCollection { new("1.3.6.1.5.5.7.3.1") }, false));
        r.CertificateExtensions.Add(X509AuthorityKeyIdentifierExtension.CreateFromCertificate(authority, true, false));
        using var signed = r.Create(authority, now.AddDays(-1), now.AddDays(396), RandomNumberGenerator.GetBytes(16));
        using var mine = signed.CopyWithPrivateKey(key); var open = authority.Export(X509ContentType.Cert); using var plain = new X509Certificate2(open);
        var pfx = new X509Certificate2Collection { mine, plain }.Export(X509ContentType.Pfx);
        try { Directory.CreateDirectory(Path.GetDirectoryName(file)); File.WriteAllBytes(file, pfx); if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(file, UnixFileMode.UserRead | UnixFileMode.UserWrite); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }        // not kept: the phone warns again next time
        return Read(pfx).Value;
    }

    /// <summary>The kept one while it is good for this address and for two more weeks.</summary>
    static (X509Certificate2, byte[])? Kept(string file, IPAddress address, DateTimeOffset now)
    {
        try
        {
            if (!File.Exists(file) || Read(File.ReadAllBytes(file)) is not { } k) return null;
            if (k.Certificate.MatchesHostname(address.ToString()) && k.Certificate.NotAfter > now.LocalDateTime.AddDays(14)) return k;
            k.Certificate.Dispose();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CryptographicException) { }
        return null;
    }

    /// <summary>From the file format and not from memory only: Windows takes no other key for TLS.</summary>
    static (X509Certificate2 Certificate, byte[] Authority)? Read(byte[] pfx)
    {
        var all = new X509Certificate2Collection(); all.Import(pfx);
        var mine = all.FirstOrDefault(c => c.HasPrivateKey); var root = all.FirstOrDefault(c => !c.HasPrivateKey);
        return mine == null || root == null || mine.Issuer != root.Subject ? null : (mine, root.Export(X509ContentType.Cert));
    }
}

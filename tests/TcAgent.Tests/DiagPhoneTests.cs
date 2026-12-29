// The rules of the way from a phone to the web Advisor (TcAgent-internal#653).
// SPDX-License-Identifier: MIT
using System.Net;
using System.Security.Cryptography.X509Certificates;
using TcAgent;
using Xunit;

public class DiagPhoneTests
{
    const string Host = "\r\nHost: 192.168.1.20:8852\r\n";

    [Theory]
    [InlineData("GET", "/", true, true)]
    [InlineData("GET", "/p/station-3", true, true)]
    [InlineData("GET", "/api/stream", true, true)]
    [InlineData("POST", "/api/chat", false, true)]
    [InlineData("POST", "/api/voice", false, true)]
    [InlineData("GET", "/api/conversations", false, true)]
    [InlineData("POST", "/api/conversation/delete", false, true)]
    [InlineData("GET", "/pdf/0123456789abcdef", false, true)]
    [InlineData("GET", "/pdfjs.mjs", false, true)]
    [InlineData("GET", "/api/phone/certificate", false, false)]
    [InlineData("GET", "/pdf/../../secret", false, false)]
    [InlineData("POST", "/api/page/save", false, false)]
    [InlineData("POST", "/api/page/delete", false, false)]
    [InlineData("POST", "/api/doc/save", false, false)]
    [InlineData("POST", "/api/prompt/save", false, false)]
    [InlineData("POST", "/api/advice", false, false)]
    [InlineData("GET", "/api/phone", false, false)]
    [InlineData("POST", "/api/phone/code", false, false)]
    [InlineData("POST", "/", false, false)]
    [InlineData("GET", "/API/health", false, false)]
    [InlineData("GET", "/something/new", false, false)]
    public void A_phone_gets_only_what_is_in_the_list(string method, string path, bool views, bool chat)
    {
        Assert.Equal(views, DiagPhoneRules.Allowed(method, path, withChat: false));
        Assert.Equal(chat, DiagPhoneRules.Allowed(method, path, withChat: true));
    }

    [Theory]
    [InlineData("GET /api/health HTTP/1.0" + Host)]
    [InlineData("PUT /api/health HTTP/1.1" + Host)]
    [InlineData("GET http://localhost:8851/ HTTP/1.1" + Host)]
    [InlineData("GET /p/../api/phone HTTP/1.1" + Host)]
    [InlineData("GET /api/%70hone HTTP/1.1" + Host)]
    [InlineData("GET //api/phone HTTP/1.1" + Host)]
    [InlineData("GET / HTTP/1.1\r\n")]
    [InlineData("GET / HTTP/1.1" + Host + "Host: localhost\r\n")]
    [InlineData("POST /api/chat HTTP/1.1" + Host + "Transfer-Encoding: chunked\r\n")]
    [InlineData("POST /api/chat HTTP/1.1" + Host + "Content-Length: 2\r\ncontent-length: 40\r\n")]
    [InlineData("POST /api/chat HTTP/1.1" + Host + "Content-Length: +2\r\n")]
    [InlineData("GET / HTTP/1.1" + Host + "X-A: 1\r\n X-TcAgent-Phone: chat\r\n")]
    [InlineData("GET / HTTP/1.1" + Host + "X-A: 1\nX-B: 2\r\n")]
    [InlineData("GET / HTTP/1.1" + Host + "X-A : 1\r\n")]
    public void What_two_programs_could_read_differently_is_no_request(string head) => Assert.Null(DiagPhoneRules.Parse(head));

    [Fact]
    public void The_server_gets_only_known_fields_and_our_own_mark()
    {
        var h = DiagPhoneRules.Parse("POST /api/chat?x=1 HTTP/1.1" + Host + "Cookie: a=b; __Host-tcagent=secret\r\nx-tcagent-phone: chat\r\nX-Forwarded-For: 1.2.3.4\r\nContent-Type: application/json\r\nContent-Length: 12\r\n");
        Assert.Equal("secret", DiagPhoneRules.CookieOf(h));
        Assert.Equal(12, h.Length);
        Assert.Equal("POST /api/chat?x=1 HTTP/1.1\r\nHost: localhost:8851\r\nConnection: close\r\nX-TcAgent-Phone: view\r\nContent-Type: application/json\r\nContent-Length: 12\r\n\r\n",
            DiagPhoneRules.Forward(h, 8851, withChat: false));
    }

    [Fact]
    public void The_certificate_is_kept_for_its_address_and_its_authority_has_no_key()
    {
        var file = Path.Combine(Path.GetTempPath(), "tcagent-phone-" + Guid.NewGuid().ToString("N"), "c.pfx");
        try
        {
            IPAddress one = IPAddress.Parse("192.168.1.20"), other = IPAddress.Parse("10.0.0.5"), later = IPAddress.Parse("192.168.1.21"); var now = DateTimeOffset.Now;
            var a = DiagPhoneCertificate.For(one, new[] { one, other }, file, now);
            Assert.Equal(a.Certificate.Thumbprint, DiagPhoneCertificate.For(one, new[] { one }, file, now).Certificate.Thumbprint);
            Assert.Equal(a.Certificate.Thumbprint, DiagPhoneCertificate.For(other, new[] { other }, file, now).Certificate.Thumbprint);
            Assert.True(a.Certificate.HasPrivateKey);

            using var root = new X509Certificate2(a.Authority); Assert.False(root.HasPrivateKey);
            using var chain = new X509Chain(); chain.ChainPolicy.TrustMode = X509ChainTrustMode.CustomRootTrust; chain.ChainPolicy.CustomTrustStore.Add(root); chain.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
            Assert.True(chain.Build(a.Certificate));
            var all = new X509Certificate2Collection(); all.Import(file);
            Assert.Single(all, c => c.HasPrivateKey);        // the file has the key of the access only

            Assert.NotEqual(a.Certificate.Thumbprint, DiagPhoneCertificate.For(one, new[] { one }, file, now.AddDays(390)).Certificate.Thumbprint);
            var b = DiagPhoneCertificate.For(later, new[] { later }, file, now); Assert.NotEqual(a.Certificate.Thumbprint, b.Certificate.Thumbprint);
            File.WriteAllText(file, "broken"); Assert.True(DiagPhoneCertificate.For(later, new[] { later }, file, now).Certificate.HasPrivateKey);
        }
        finally { Directory.Delete(Path.GetDirectoryName(file), true); }
    }
}

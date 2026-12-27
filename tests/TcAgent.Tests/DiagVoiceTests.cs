using TcAgent;
using Xunit;

public class DiagVoiceTests
{
    static DiagVoice.State Of(string voice, bool allowed = true, SpeechCore.VoicePolicy policy = null, bool installed = true) =>
        DiagVoice.Of(allowed, DiagVoice.Settings("{\"voiceInput\":{" + voice + "}}"), policy, installed);

    [Fact]
    public void Whisper_and_a_service_work_Windows_does_not()
    {
        Assert.Null(Of("\"enabled\":true").Off);
        Assert.Null(Of("\"enabled\":true,\"engine\":\"api\",\"apiUrl\":\"https://stt.example.com\"").Off);
        Assert.Contains("Windows", Of("\"enabled\":true,\"engine\":\"windows\"").Off);
    }

    [Fact]
    public void It_is_off_until_somebody_allows_it()
    {
        Assert.NotNull(Of("\"enabled\":true", allowed: false).Off);
        Assert.NotNull(Of("").Off);
        Assert.NotNull(Of("\"enabled\":true", installed: false).Off);
        Assert.NotNull(Of("\"enabled\":true,\"engine\":\"api\"").Off);                    // no address
        Assert.NotNull(Of("\"enabled\":true", policy: new() { Enabled = false, EnabledBy = "company" }).Off);
        Assert.NotNull(Of("\"enabled\":true,\"engine\":\"api\",\"apiUrl\":\"http://x\"", policy: new() { Api = false, ApiBy = "team" }).Off);
        Assert.NotNull(DiagVoice.Of(true, DiagVoice.Settings("{ broken"), null, true).Off);
        Assert.False(DiagOptions.From(_ => null).Voice);
    }

    [Theory]
    [InlineData("https://stt.example.com", true)]
    [InlineData("http://127.0.0.1:8080", false)]
    public void The_page_says_when_the_sound_leaves_the_PC(string url, bool leaves) =>
        Assert.Equal(leaves, Of("\"enabled\":true,\"engine\":\"api\",\"apiUrl\":\"" + url + "\"").Leaves);

    [Fact]
    public void The_request_has_the_values_of_the_settings()
    {
        var v = DiagVoice.Settings("""{"voiceInput":{"enabled":true,"gpu":false,"keepLoadedMinutes":3,"language":"de"}}""");
        var r = DiagVoice.Request(v, "m.bin", new byte[] { 1, 2 }, "MAIN");
        Assert.Equal(("transcribe", "whisper", "m.bin", "de", "AQI=", "MAIN"), (r["op"]!.ToString(), r["engine"]!.ToString(), r["model"]!.ToString(), r["language"]!.ToString(), r["pcm"]!.ToString(), r["prompt"]!.ToString()));
        Assert.False(r["gpu"]!.GetValue<bool>());
        Assert.Equal(3, r["keepMinutes"]!.GetValue<int>());
        Assert.Equal("auto", SpeechCore.Language(DiagVoice.Request(DiagVoice.Settings("{}"), "m", new byte[2], null)["language"]!.ToString()));
    }

    [Fact]
    public void Only_the_own_page_sends_sound_and_not_too_much()
    {
        Assert.Null(DiagVoice.Refusal("application/octet-stream", "1", 32000));
        Assert.NotNull(DiagVoice.Refusal("text/plain", "1", 32000));
        Assert.NotNull(DiagVoice.Refusal("application/octet-stream", null, 32000));
        Assert.NotNull(DiagVoice.Refusal("application/octet-stream", "1", DiagVoice.MaxBytes + 1));
    }
}

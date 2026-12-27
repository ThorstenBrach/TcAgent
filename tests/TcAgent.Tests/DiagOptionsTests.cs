// SPDX-License-Identifier: MIT
using TcAgent;
using Xunit;

public class DiagOptionsTests
{
    static DiagOptions From(params (string Key, string Value)[] v) => DiagOptions.From(k => v.FirstOrDefault(x => x.Key == k).Value);

    [Fact]
    public void It_is_off_until_a_person_allows_it()
    {
        Assert.False(From().Allowed);
        Assert.False(From(("TCAGENT_WEB", "0")).Allowed);
        Assert.False(From(("TCAGENT_WEB", "yes")).Allowed);
        Assert.True(From(("TCAGENT_WEB", "1")).Allowed);
        Assert.All(SettingsSchema.All.Where(s => s.Page == "webadvisor"), s => Assert.True(s.UserOnly));   // a project cannot allow it
    }

    [Fact]
    public void Without_settings_the_defaults_apply_and_a_port_that_is_none_is_ignored()
    {
        Assert.Equal(new DiagOptions(false, DiagRequests.DefaultPort, "local", 851, true, true, ""), From());
        var o = From(("TCAGENT_WEB_PORT", "99999"), ("TCAGENT_WEB_PLC_PORT", "852"), ("TCAGENT_WEB_CHAT", "0"), ("TCAGENT_WEB_PAGE_EDIT", "0"));
        Assert.Equal("de", From(("TCAGENT_WEB_LANGUAGE", "de")).Language);
        Assert.Equal((DiagRequests.DefaultPort, 852, false, false), (o.Port, o.PlcPort, o.Chat, o.PageEdit));
    }

    [Fact]
    public void The_settings_file_of_the_person_counts()
    {
        var f = Path.GetTempFileName();
        try
        {
            File.WriteAllText(f, "{\"env\":{\"TCAGENT_WEB\":\"1\",\"TCAGENT_WEB_PORT\":\"9000\"}}");
            Assert.Equal((true, 9000), (DiagOptions.Load(f).Allowed, DiagOptions.Load(f).Port));
        }
        finally { File.Delete(f); }
    }

    [Theory]
    [InlineData("de, en", "de,en", "")]
    [InlineData("FR;de de", "fr,de", "")]
    [InlineData("en, Polski!", "en", "polski!")]
    [InlineData("", "de,en", "")]
    [InlineData("de, en, -pl, pt-BR", "de,en,pt-br", "")]
    [InlineData("-de", "de,en", "")]
    public void LanguagesOfThePage(string list, string langs, string unknown)
    {
        Assert.Equal(langs, string.Join(",", DiagLang.Read(list, out var no)));
        Assert.Equal(unknown, string.Join(",", no));
    }

    [Theory]
    [InlineData("German", "de,en", "de")]
    [InlineData("fr-CH", "de,fr", "fr")]
    [InlineData("it", "de,en", "en")]
    [InlineData("Polish", "de,pl", "pl")]
    [InlineData(null, "de,fr", "de")]
    public void StartsWithOneOfTheLanguages(string wanted, string among, string start) => Assert.Equal(start, DiagLang.Start(wanted, among.Split(',')));
}

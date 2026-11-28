// Classification of error list entries that are not compiler messages (Guards.IsFileWriteMessage).
//
// SPDX-License-Identifier: MIT
using Xunit;

namespace TcAgent.Tests;

public class ErrorListTests
{
    [Theory]
    [InlineData("Writing file 'D:\\x\\POUs\\FB_A.TcPOU' failed")]
    [InlineData("writing file D:\\x\\FB_A.TcPOU failed: the process cannot access the file")]
    [InlineData("Schreiben der Datei 'FB_A.TcPOU' fehlgeschlagen")]
    public void SaveFailuresAreFileMessages(string text) => Assert.True(Guards.IsFileWriteMessage(text));

    [Theory]
    [InlineData("C0035: Program name, function or function block instance expected instead of 'x'")]
    [InlineData("ambiguous use of name 'TEST'")]
    [InlineData("Writing to the output failed")]
    [InlineData(null)]
    public void CompilerMessagesAreNot(string text) => Assert.False(Guards.IsFileWriteMessage(text));
}

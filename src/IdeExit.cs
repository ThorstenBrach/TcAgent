// What the exit code of the IDE process says: closed, or crashed (IdeWatch.cs). Pure logic, so the unit tests link this file.
//
// SPDX-License-Identifier: MIT
namespace TcAgent;

public static class IdeExit
{
    /// <summary>The exit code in words; crash = the process ended through an exception, not by closing it.</summary>
    public static (string Text, bool Crash) Meaning(long? code) => code switch
    {
        null => ("exit code not readable", false),
        0 => ("closed normally", false),
        1 => ("ended with exit code 1 (closed by the user, by Task Manager or after an error dialog)", false),
        // the IDE ended with 255 when it hung in a call of the Automation Interface and went away (2026-12-24, internal#630)
        255 => ("exit code 255: the IDE ended abnormally (it does not end like this when it is closed)", true),
        0xC0000005 => ("access violation: the IDE crashed", true),
        0xC0000409 => ("fail-fast / stack buffer overrun: the IDE crashed", true),
        0xC00000FD => ("stack overflow: the IDE crashed", true),
        0xC0000374 => ("heap corruption: the IDE crashed", true),
        0xE0434352 => ("unhandled .NET exception: the IDE crashed", true),
        0x80131506 => ("fatal .NET runtime error: the IDE crashed", true),
        0xC000041D => ("unhandled exception in a user callback: the IDE crashed", true),
        0xCFFFFFFF => ("application hang: Windows ended the IDE after it stopped responding", true),
        _ when (code.Value & 0xC0000000) == 0xC0000000 => ($"system error 0x{code.Value:X8}: the IDE crashed", true),
        _ => ($"ended with exit code {code}", false)
    };
}

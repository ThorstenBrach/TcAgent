// TcAgent extension - a wish of the user as a new issue on GitHub: the link of the issue form with title, labels and body
// filled in. The browser opens it; the user checks the text and sends it there - TcAgent sends nothing itself and needs no
// token. Used by the formatter ("Wish a rule or feature", FormatSettings.cs) and the Sound settings ("Suggest a sound",
// ChatSoundsDialog.cs). Linked into the unit tests.
//
// SPDX-License-Identifier: MIT
using System;

namespace TcAgentBridge
{
    internal static class GitHubIssue
    {
        /// <summary>The issue form of the public TcAgent repository.</summary>
        public const string NewIssueUrl = "https://github.com/ThorstenBrach/TcAgent/issues/new";

        /// <summary>Browsers and GitHub cut longer links; a longer body goes through the clipboard instead.</summary>
        public const int MaxUrlLength = 7500;

        /// <summary>The link of a new issue with labels (comma separated), title and body. If it would be too long, the link
        /// leaves the body out and bodyLeftOut is true: the caller puts the body into the clipboard.</summary>
        public static string Link(string labels, string title, string body, out bool bodyLeftOut, string url = NewIssueUrl)
        {
            var head = url + "?labels=" + Uri.EscapeDataString(labels ?? "") + "&title=" + Uri.EscapeDataString(title ?? "");
            var full = head + "&body=" + Uri.EscapeDataString(body ?? "");
            bodyLeftOut = full.Length > MaxUrlLength;
            return bodyLeftOut ? head : full;
        }

        /// <summary>The body of a sound wish: the fields to fill in, and the version and voice language as context.</summary>
        public static string SoundRequestBody(string version, string language) =>
            "### What kind of sound?\n\n(voice line / effect / character)\n\n" +
            "### When should it play?\n\n(e.g. when the agent has a question, while it works, when the tests are green)\n\n" +
            "### Example wording or description\n\n(the sentence it should say, or what the effect should sound like)\n\n" +
            "### Language\n\n(English, German, another language)\n\n" +
            "### Context\n\nTcAgent " + version + "; voice language: " + language + "\n";
    }
}

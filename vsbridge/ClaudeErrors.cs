// TcAgent Chat - the errors Claude Code reports in its output (TcAgent#12). An error of the API or of the
// sign-in comes as an assistant message of the model "<synthetic>" with the field "error", followed by a result with
// "is_error": true - the text looks like an answer, but it is none ("Not logged in - Please run /login").
// Pure logic (no WPF), linked into the unit tests.
//
// SPDX-License-Identifier: MIT
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;

namespace TcAgentBridge
{
    internal sealed class ClaudeError
    {
        public string Text;
        public bool SignIn;             // not signed in or the login has expired

        /// <summary>The error of an assistant event, null for an answer of the model.</summary>
        public static ClaudeError OfAssistant(Dictionary<string, object> e)
        {
            var code = Str(e, "error");
            if (code == null || !(Get(e, "message") is Dictionary<string, object> m) || Str(m, "model") != "<synthetic>") return null;
            var text = string.Join("\n", ((Get(m, "content") as IEnumerable)?.OfType<Dictionary<string, object>>() ?? Enumerable.Empty<Dictionary<string, object>>())
                                         .Select(c => Str(c, "text")).Where(t => t != null)).Trim();
            return new ClaudeError { Text = text.Length > 0 ? text : code, SignIn = code == "authentication_failed" };
        }

        /// <summary>The error of a result event; <paramref name="known"/> is the one its assistant event already named.</summary>
        public static ClaudeError OfResult(Dictionary<string, object> e, ClaudeError known)
        {
            if (!(Get(e, "is_error") is bool b && b)) return null;
            if (known != null) return known;
            var text = Str(e, "result");
            if (string.IsNullOrWhiteSpace(text))
                text = string.Join("\n", (Get(e, "errors") as IEnumerable)?.OfType<string>() ?? Enumerable.Empty<string>());
            if (string.IsNullOrWhiteSpace(text)) text = Str(e, "subtype") ?? "error";
            return new ClaudeError { Text = text.Trim(), SignIn = Get(e, "api_error_status") is int status && status == 401 };
        }

        static object Get(Dictionary<string, object> d, string key) => d.TryGetValue(key, out var v) ? v : null;
        static string Str(Dictionary<string, object> d, string key) => Get(d, key) as string;
    }
}

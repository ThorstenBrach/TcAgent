// Proxy for the command-line clients the TcAgent Chat starts (TcAgent-internal#569).
//
// The CLIs (Copilot, Claude Code, Gemini, Codex, OpenCode) do not use the Windows proxy: they read HTTPS_PROXY / HTTP_PROXY /
// NO_PROXY from their environment, and the chat starts them with the environment of the IDE. An old value there (a local proxy
// helper that no longer runs) breaks them although the same CLI works in a terminal - Copilot CLI then blocks every own MCP
// server: "1 MCP server was blocked by policy: 'tcagent' (Could not fetch the MCP registry policy)".
//
// TCAGENT_PROXY (settings.json, user only):
//   empty      inherit - the CLI gets what the IDE has (as before)
//   system     the Windows proxy (Internet options, also a PAC script) as it applies to https://api.github.com
//   none       no proxy - the proxy variables are removed for the CLI
//   <address>  this proxy, e.g. http://proxy.example.com:8080
// TCAGENT_NO_PROXY: hosts without proxy (default localhost,127.0.0.1,::1), only used with system or an address.
// Only the environment of the started process changes - nothing on the PC, nothing in Windows.
//
// SPDX-License-Identifier: MIT
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Threading.Tasks;

namespace TcAgentBridge
{
    internal static class ChatProxy
    {
        internal const string DefaultNoProxy = "localhost,127.0.0.1,::1";
        static readonly string[] Vars = { "HTTPS_PROXY", "HTTP_PROXY", "NO_PROXY" };
        static readonly Uri Probe = new Uri("https://api.github.com/");

        /// <summary>What a setting means: Inherit = leave the environment alone; Proxy = the address ("" = no proxy).</summary>
        internal sealed class Plan
        {
            public bool Inherit;
            public string Proxy;       // null with Inherit; "" = direct
            public string NoProxy;
            public string Source;      // in words, for the test and the hint
        }

        internal static Plan Resolve(string setting, string noProxy)
        {
            var s = (setting ?? "").Trim();
            var np = string.IsNullOrWhiteSpace(noProxy) ? DefaultNoProxy : noProxy.Trim();
            if (s.Length == 0)
            {
                var inherited = Environment.GetEnvironmentVariable("HTTPS_PROXY") ?? Environment.GetEnvironmentVariable("HTTP_PROXY") ?? "";
                return new Plan { Inherit = true, Proxy = inherited.Trim(), NoProxy = Environment.GetEnvironmentVariable("NO_PROXY"),
                                  Source = inherited.Trim().Length > 0 ? "inherited from the IDE (HTTPS_PROXY)" : "inherited from the IDE (no proxy variable set)" };
            }
            if (s.Equals("none", StringComparison.OrdinalIgnoreCase) || s.Equals("direct", StringComparison.OrdinalIgnoreCase))
                return new Plan { Proxy = "", NoProxy = np, Source = "none (direct connection)" };
            if (s.Equals("system", StringComparison.OrdinalIgnoreCase))
            {
                var p = SystemProxy();
                return new Plan { Proxy = p, NoProxy = np, Source = p.Length > 0 ? "Windows proxy" : "Windows proxy (direct for api.github.com)" };
            }
            return new Plan { Proxy = Normalize(s), NoProxy = np, Source = "TcAgent setting" };
        }

        /// <summary>"proxy:8080" -> "http://proxy:8080" (the CLIs need a scheme).</summary>
        internal static string Normalize(string address)
        {
            var a = address.Trim().TrimEnd('/');
            return a.IndexOf("://", StringComparison.Ordinal) > 0 ? a : "http://" + a;
        }

        /// <summary>The Windows proxy for https://api.github.com ("" = direct). WebRequest.GetSystemWebProxy evaluates a PAC script too.</summary>
        internal static string SystemProxy()
        {
            try
            {
                var wp = WebRequest.GetSystemWebProxy();
                if (wp.IsBypassed(Probe)) return "";
                var u = wp.GetProxy(Probe);
                return u == null || u.Host.Equals(Probe.Host, StringComparison.OrdinalIgnoreCase) ? "" : u.GetLeftPart(UriPartial.Authority);
            }
            catch { return ""; }
        }

        internal static Plan Current() => Resolve(ChatControl.TcSetting("TCAGENT_PROXY"), ChatControl.TcSetting("TCAGENT_NO_PROXY"));

        /// <summary>Sets the proxy variables for one CLI process (ChatWindow.Psi). Inherit changes nothing.</summary>
        internal static void Apply(ProcessStartInfo psi)
        {
            Plan plan;
            try { plan = Current(); } catch { return; }
            if (plan.Inherit) return;
            // ProcessStartInfo.EnvironmentVariables ignores case on Windows: one key covers https_proxy too
            foreach (var v in Vars) psi.EnvironmentVariables.Remove(v);
            if (plan.Proxy.Length == 0) return;
            psi.EnvironmentVariables["HTTPS_PROXY"] = plan.Proxy;
            psi.EnvironmentVariables["HTTP_PROXY"] = plan.Proxy;
            psi.EnvironmentVariables["NO_PROXY"] = plan.NoProxy;
        }

        /// <summary>One line with the proxy a CLI gets now, for the hint in the chat.</summary>
        internal static string Describe()
        {
            try
            {
                var p = Current();
                return (p.Proxy.Length > 0 ? "proxy " + p.Proxy : "no proxy") + " - " + p.Source;
            }
            catch (Exception e) { return "proxy unknown: " + e.Message; }
        }

        /// <summary>Text a CLI prints when it could not reach GitHub's MCP policy (Copilot CLI fails closed then).</summary>
        internal static bool IsPolicyBlock(string text) =>
            !string.IsNullOrEmpty(text) &&
            (text.IndexOf("blocked by policy", StringComparison.OrdinalIgnoreCase) >= 0 ||
             text.IndexOf("MCP registry policy", StringComparison.OrdinalIgnoreCase) >= 0);

        /// <summary>Settings > Test: GET https://api.github.com through the proxy a CLI would get with this (not yet saved) value.</summary>
        internal static Task<(bool Ok, string Text)> Test(string setting, string noProxy) => Task.Run(() =>
        {
            Plan plan;
            try { plan = Resolve(setting, noProxy); } catch (Exception e) { return (false, e.Message); }
            var via = plan.Proxy.Length > 0 ? plan.Proxy : "direct";
            var sw = Stopwatch.StartNew();
            try
            {
                // TLS: Visual Studio sets the process-wide protocols itself (ServicePointManager is banned in the extension)
                var rq = (HttpWebRequest)WebRequest.Create(Probe);
                rq.Method = "GET";
                rq.UserAgent = "TcAgent-proxy-test";
                rq.Timeout = 15000; rq.ReadWriteTimeout = 15000;
                rq.Proxy = plan.Proxy.Length > 0
                    ? new WebProxy(new Uri(plan.Proxy), true, (plan.NoProxy ?? "").Split(',').Select(h => h.Trim()).Where(h => h.Length > 0).Select(h => System.Text.RegularExpressions.Regex.Escape(h)).ToArray())
                    : null;
                using (var r = (HttpWebResponse)rq.GetResponse())
                    return (true, $"OK - api.github.com answered {(int)r.StatusCode} in {sw.ElapsedMilliseconds} ms via {via} ({plan.Source}).");
            }
            catch (WebException e) when (e.Response is HttpWebResponse hr)
            {
                var code = (int)hr.StatusCode;
                if (code == 407)
                    return (false, $"The proxy {via} wants a sign-in (407). The CLIs cannot sign in to a proxy with Windows credentials - use a local proxy helper, or a proxy address without sign-in.");
                // api.github.com answered (e.g. 403 rate limit): the way through the proxy works
                return (code < 500, $"api.github.com answered {code} in {sw.ElapsedMilliseconds} ms via {via} ({plan.Source})" + (code < 500 ? " - the connection works." : "."));
            }
            catch (Exception e)
            {
                var msg = e.InnerException != null ? e.Message + " " + e.InnerException.Message : e.Message;
                return (false, $"No connection to api.github.com via {via} ({plan.Source}): {msg}");
            }
        });
    }
}

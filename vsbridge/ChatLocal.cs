// TcAgent Chat - a local model for the OpenCode backend (internal#438, docs/OFFLINE.md).
//
// TcAgent settings (page General, settings.json "env" or Windows environment):
//   TCAGENT_LOCAL_LLM_URL      the OpenAI-compatible server: Ollama http://127.0.0.1:11434/v1, LM Studio http://127.0.0.1:1234/v1,
//                              another PC http://gpu-pc:1234/v1 ("/v1" is added when the address has no path)
//   TCAGENT_LOCAL_LLM_MODEL    the model id as the server names it (e.g. qwen3-8b, qwen3:8b)
//   TCAGENT_LOCAL_LLM_KEY_VAR  only for a server that needs a key: the NAME of a Windows environment variable that holds it -
//                              the key itself is never written into a file
// With an address set, the chat writes %LOCALAPPDATA%\TcAgent\opencode-local.json (a provider "tcagent-local" with that address
// and model, the model as default) and starts OpenCode with OPENCODE_CONFIG pointing to it. OpenCode merges it over its own
// global configuration; the model drop-down then offers "tcagent-local/<model>". OpenCode 2.x and 1.x write providers in
// different shapes - the version is read once from "opencode --version".
// Without an address nothing is written: OpenCode uses its own configuration (and finds a local Ollama by itself).
//
// SPDX-License-Identifier: MIT
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace TcAgentBridge
{
    public sealed partial class ChatControl
    {
        const string LocalProvider = "tcagent-local";
        static int? openCodeMajor;

        static bool OpenCodeInstalled()
        {
            try { Resolve("opencode"); return true; } catch { return false; }
        }

        // OpenCode's model list mixes local servers with its own and other cloud providers: local ones first, the others marked
        static readonly string[] LocalPrefixes = { LocalProvider + "/", "lmstudio/", "ollama/" };

        static List<PickOption> LocalFirst(List<PickOption> models)
        {
            if (models == null) return null;
            bool Local(PickOption o) => LocalPrefixes.Any(p => o.Value.StartsWith(p, StringComparison.OrdinalIgnoreCase));
            return models.Where(Local).Select(o => new PickOption { Value = o.Value, Name = o.Name, Description = o.Description, Group = "Local models" })
                .Concat(models.Where(o => !Local(o)).Select(o => new PickOption
                {
                    Value = o.Value, Name = o.Name, Short = o.Name + " (cloud)", Group = "Cloud models", Detail = "cloud",
                    Description = "Not local: the questions go over the internet to " + o.Value.Split('/')[0]
                                  + (string.IsNullOrEmpty(o.Description) || o.Description == o.Name ? "" : " - " + o.Description)
                }))
                .ToList();
        }

        // ------------------------------------------------------------------ details of local models for the menu
        // Only what the server itself reports: LM Studio /api/v0/models (state, loaded and maximum context, quantization),
        // Ollama /api/tags (size, quantization) and /api/ps (loaded, context). Read again at most every 20 s.
        static readonly Dictionary<string, (DateTime At, Dictionary<string, (string Detail, string Tip)> Models)> serverInfo =
            new Dictionary<string, (DateTime, Dictionary<string, (string, string)>)>();

        static async Task LocalDetails(List<PickOption> models)
        {
            var local = TcSetting("TCAGENT_LOCAL_LLM_URL");
            string localHost = null;
            if (!string.IsNullOrWhiteSpace(local) && Uri.TryCreate(local.Contains("://") ? local : "http://" + local, UriKind.Absolute, out var lu))
                localHost = lu.GetLeftPart(UriPartial.Authority);
            var hosts = new List<(string Prefix, string Host)> { ("lmstudio/", "http://127.0.0.1:1234"), ("ollama/", "http://127.0.0.1:11434") };
            if (localHost != null) hosts.Add((LocalProvider + "/", localHost));
            foreach (var (prefix, host) in hosts)
            {
                var mine = models.Where(o => o.Value.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)).ToList();
                if (mine.Count == 0) continue;
                var info = await Task.Run(() => ServerInfo(host));
                foreach (var o in mine)
                {
                    var id = o.Value.Substring(prefix.Length);
                    if (info.TryGetValue(id, out var d) || info.TryGetValue(id + ":latest", out d))
                    {
                        o.Detail = d.Detail;
                        if (!string.IsNullOrEmpty(d.Tip) && (o.Description == null || !o.Description.Contains(d.Tip)))
                            o.Description = (string.IsNullOrEmpty(o.Description) || o.Description == o.Name ? "" : o.Description + "\n") + d.Tip;
                    }
                }
            }
        }

        static Dictionary<string, (string Detail, string Tip)> ServerInfo(string host)
        {
            lock (serverInfo)
                if (serverInfo.TryGetValue(host, out var c) && (DateTime.UtcNow - c.At).TotalSeconds < 20) return c.Models;
            var result = new Dictionary<string, (string, string)>(StringComparer.OrdinalIgnoreCase);
            var ser = new JavaScriptSerializer();
            string K(object n) { try { return Math.Round(Convert.ToDouble(n) / 1024) + "k"; } catch { return null; } }
            string S(Dictionary<string, object> d, string k) => d != null && d.TryGetValue(k, out var v) && v != null ? Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture) : null;
            // LM Studio
            if (Get(host + "/api/v0/models") is string lm && ser.DeserializeObject(lm) is Dictionary<string, object> lj && lj.TryGetValue("data", out var data) && data is object[] arr)
                foreach (var m in arr.OfType<Dictionary<string, object>>())
                {
                    var id = S(m, "id"); if (id == null || S(m, "type") == "embeddings") continue;
                    var loaded = S(m, "state") == "loaded";
                    var ctx = loaded && m.TryGetValue("loaded_context_length", out var lc) ? K(lc) : m.TryGetValue("max_context_length", out var mc) ? K(mc) : null;
                    var detail = loaded ? "loaded" + (ctx != null ? " · " + ctx + " context" : "") : (ctx != null ? "up to " + ctx + " context" : "not loaded");
                    var tip = "LM Studio: " + string.Join(", ", new[] { loaded ? "loaded" : "not loaded", S(m, "quantization"), S(m, "arch"),
                                  m.TryGetValue("max_context_length", out var mx) ? "max. context " + K(mx) : null,
                                  m.TryGetValue("capabilities", out var cap) && cap is object[] ca && ca.Contains("tool_use") ? "tool use" : null }.Where(x => x != null));
                    result[id] = (detail, tip);
                }
            // Ollama
            else if (Get(host + "/api/tags") is string ol && ser.DeserializeObject(ol) is Dictionary<string, object> oj && oj.TryGetValue("models", out var om) && om is object[] oa)
            {
                var running = new Dictionary<string, Dictionary<string, object>>(StringComparer.OrdinalIgnoreCase);
                if (Get(host + "/api/ps") is string ps && ser.DeserializeObject(ps) is Dictionary<string, object> pj && pj.TryGetValue("models", out var pm) && pm is object[] pa)
                    foreach (var r in pa.OfType<Dictionary<string, object>>()) if (S(r, "name") is string n) running[n] = r;
                foreach (var m in oa.OfType<Dictionary<string, object>>())
                {
                    var id = S(m, "name"); if (id == null) continue;
                    var det = m.TryGetValue("details", out var dd) ? dd as Dictionary<string, object> : null;
                    var size = S(det, "parameter_size"); var quant = S(det, "quantization_level");
                    running.TryGetValue(id, out var run);
                    var ctx = run != null && run.TryGetValue("context_length", out var cl) ? K(cl) : null;
                    var detail = run != null ? "loaded" + (ctx != null ? " · " + ctx + " context" : "") : size;
                    result[id] = (detail, "Ollama: " + string.Join(", ", new[] { run != null ? "loaded" : "not loaded", size, quant, S(det, "family") }.Where(x => x != null)));
                }
            }
            lock (serverInfo) serverInfo[host] = (DateTime.UtcNow, result);
            return result;
        }

        static string Get(string url)
        {
            try
            {
                var rq = (System.Net.HttpWebRequest)System.Net.WebRequest.Create(url);
                rq.Timeout = 1200; rq.ReadWriteTimeout = 1200; rq.Proxy = null;
                using (var rs = rq.GetResponse())
                using (var sr = new StreamReader(rs.GetResponseStream(), Encoding.UTF8)) return sr.ReadToEnd();
            }
            catch { return null; }
        }

        static bool IsOpenCode(Backend be) =>
            be != null && (be.Key == "opencode" || Regex.IsMatch(Path.GetFileNameWithoutExtension(be.Exe ?? ""), @"^opencode$", RegexOptions.IgnoreCase));

        /// <summary>A TcAgent setting: the Windows environment wins over settings.json "env" (like SettingsSchema.cs).</summary>
        internal static string TcSetting(string key)
        {
            var v = Environment.GetEnvironmentVariable(key);
            if (!string.IsNullOrWhiteSpace(v)) return v.Trim();
            try
            {
                var f = Path.Combine(Dir, "settings.json");
                if (!File.Exists(f)) return null;
                var js = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(File.ReadAllText(f));
                if (js.TryGetValue("env", out var e) && e is Dictionary<string, object> env && env.TryGetValue(key, out var s) && s is string str && str.Trim().Length > 0)
                    return str.Trim();
            }
            catch { }
            return null;
        }

        /// <summary>"http://gpu-pc:1234" -> "http://gpu-pc:1234/v1"; an address with a path stays as it is.</summary>
        internal static string LocalBaseUrl(string url)
        {
            if (string.IsNullOrWhiteSpace(url)) return null;
            url = url.Trim();
            if (!Regex.IsMatch(url, @"^https?://", RegexOptions.IgnoreCase)) url = "http://" + url;
            if (!Uri.TryCreate(url, UriKind.Absolute, out var u)) return null;
            return u.AbsolutePath == "/" ? url.TrimEnd('/') + "/v1" : url.TrimEnd('/');
        }

        /// <summary>The OpenCode configuration for the local model; null without an address.</summary>
        internal static string LocalConfigJson(string url, string model, string keyVar, int major)
        {
            var baseUrl = LocalBaseUrl(url);
            if (baseUrl == null) return null;
            var settings = new Dictionary<string, object> { ["baseURL"] = baseUrl };
            if (!string.IsNullOrWhiteSpace(keyVar) && Regex.IsMatch(keyVar.Trim(), @"^[A-Za-z_][A-Za-z0-9_]*$")) settings["apiKey"] = "{env:" + keyVar.Trim() + "}";
            var models = new Dictionary<string, object>();
            if (!string.IsNullOrWhiteSpace(model)) models[model.Trim()] = new Dictionary<string, object> { ["name"] = model.Trim() + " (local)" };
            var provider = major >= 2
                ? new Dictionary<string, object> { ["name"] = "Local model", ["package"] = "@opencode/ai/providers/openai-compatible", ["settings"] = settings, ["models"] = models }
                : new Dictionary<string, object> { ["name"] = "Local model", ["npm"] = "@ai-sdk/openai-compatible", ["options"] = settings, ["models"] = models };
            var cfg = new Dictionary<string, object> { ["$schema"] = "https://opencode.ai/config.json" };
            cfg[major >= 2 ? "providers" : "provider"] = new Dictionary<string, object> { [LocalProvider] = provider };
            if (models.Count > 0) cfg["model"] = LocalProvider + "/" + model.Trim();
            return Indent(new JavaScriptSerializer().Serialize(cfg));
        }

        /// <summary>The major version of the OpenCode CLI (2 if it cannot be read: the current line).</summary>
        static int OpenCodeMajor(string file, string prefix)
        {
            if (openCodeMajor != null) return openCodeMajor.Value;
            try
            {
                var psi = new ProcessStartInfo(file, (prefix + " --version").Trim()) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
                using (var p = Process.Start(psi))
                {
                    var o = p.StandardOutput.ReadToEnd();
                    p.WaitForExit(10000);
                    var m = Regex.Match(o ?? "", @"(\d+)\.\d+");
                    openCodeMajor = m.Success ? int.Parse(m.Groups[1].Value) : 2;
                }
            }
            catch { openCodeMajor = 2; }
            return openCodeMajor.Value;
        }

        /// <summary>For the OpenCode backend with an address in the TcAgent settings: writes the configuration and points OpenCode to it.</summary>
        static void LocalModelEnv(ProcessStartInfo psi, Backend be)
        {
            if (!IsOpenCode(be)) return;
            var url = TcSetting("TCAGENT_LOCAL_LLM_URL");
            if (url == null) return;
            try
            {
                var (file, prefix) = Resolve(be.Exe);
                var json = LocalConfigJson(url, TcSetting("TCAGENT_LOCAL_LLM_MODEL"), TcSetting("TCAGENT_LOCAL_LLM_KEY_VAR"), OpenCodeMajor(file, prefix));
                if (json == null) { BridgePackage.Instance?.LogLine("Chat: TCAGENT_LOCAL_LLM_URL is not an address: " + url); return; }
                var f = Path.Combine(Dir, "opencode-local.json");
                Directory.CreateDirectory(Dir);
                File.WriteAllText(f, json, new UTF8Encoding(false));
                psi.EnvironmentVariables["OPENCODE_CONFIG"] = f;
            }
            catch (Exception ex) { BridgePackage.Instance?.LogLine("Chat: local model configuration not written - " + ex.Message); }
        }
    }
}

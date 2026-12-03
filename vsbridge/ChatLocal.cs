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
                    Value = o.Value, Name = o.Name + " (cloud)", Group = "Cloud models",
                    Description = "Not local: the questions go over the internet to " + o.Value.Split('/')[0]
                                  + (string.IsNullOrEmpty(o.Description) || o.Description == o.Name ? "" : " - " + o.Description)
                }))
                .ToList();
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

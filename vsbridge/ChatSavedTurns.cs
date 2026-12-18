// TcAgent Chat - the answers of a saved conversation get their action bar too (TcAgent-internal#579): what the conversation file
// knows about each question - its id, the tool calls, the workflow, the skills and lessons it used - for a rating given later and
// for the question before Regenerate. Pure logic (no WPF), linked into the unit tests.
//
// SPDX-License-Identifier: MIT
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using TcAgent;

namespace TcAgentBridge
{
    /// <summary>One question of a saved conversation, in the order of Conversation.Pairs().</summary>
    internal sealed class SavedTurn
    {
        public string Id, Workflow, Step;
        public bool Stopped;
        public bool HadContext;         // the place in the editor or attachments went along: not kept, Regenerate sends the text only
        public bool ActionsKnown = true;   // false: calls saved before TcAgent 0.62.40, without the action of a tool
        public readonly List<KeyValuePair<string, string>> Calls = new List<KeyValuePair<string, string>>();
        public List<string> Skills = new List<string>(), Lessons = new List<string>(), Earlier = new List<string>();
        public readonly Dictionary<string, object> Hashes = new Dictionary<string, object>();

        public static List<SavedTurn> From(ChatHistory.Conversation c)
        {
            var list = new List<SavedTurn>();
            var known = new ChatTurnActions.Knowledge();
            var hashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            string session = null, question = null, answer = null;
            SavedTurn t = null;
            void End()
            {
                if (t == null) return;
                known.EndTurn(question, answer);
                t.Skills = known.Skills.ToList(); t.Lessons = known.Lessons.ToList(); t.Earlier = known.Earlier.ToList();
                foreach (var k in t.Skills.Select(s => "skills/" + s).Concat(t.Lessons.Select(l => "lessons/" + l)))
                    if (hashes.TryGetValue(k, out var h) && h != null) t.Hashes[k] = h;
            }
            foreach (var e in c.Entries)
            {
                if (e.Type == "question")
                {
                    End();
                    known.NewTurn();
                    question = e.S("text"); answer = null;
                    t = new SavedTurn { Id = e.S("turn"), HadContext = !string.IsNullOrEmpty(e.S("where")) || e.Data.TryGetValue("attachments", out var a) && a is IEnumerable };
                    list.Add(t);
                }
                if (t == null) continue;
                switch (e.Type)
                {
                    case "session":
                        // another session of the agent does not know what the one before loaded
                        if (session != null && e.S("id") != session) known.Loaded.Clear();
                        session = e.S("id");
                        break;
                    case "tool":
                        if (!e.Data.ContainsKey("action")) t.ActionsKnown = false;
                        t.Calls.Add(new KeyValuePair<string, string>(e.S("name") ?? "tool", string.IsNullOrEmpty(e.S("action")) ? "" : "action=" + e.S("action")));
                        break;
                    case "answer": answer = e.S("text"); t.Workflow = e.S("workflow"); t.Step = e.S("step"); break;
                    case "stopped": t.Stopped = true; break;
                    case "knowledge":
                        foreach (var part in (e.S("loaded") ?? "").Split(';'))
                        {
                            var at = part.IndexOf('=');
                            if (at <= 0) continue;
                            var key = part.Substring(0, at); var name = key.Substring(key.IndexOf('/') + 1);
                            hashes[key] = at + 1 < part.Length ? part.Substring(at + 1) : null;
                            var to = key.StartsWith("skills/", StringComparison.OrdinalIgnoreCase) ? known.Skills : known.Lessons;
                            if (!to.Contains(name, StringComparer.OrdinalIgnoreCase)) to.Add(name);
                        }
                        break;
                }
            }
            End();
            return list;
        }

        /// <summary>What to ask before Regenerate, null: nothing to ask.</summary>
        public static string RegenerateQuestion(IList<KeyValuePair<string, string>> calls, bool actionsKnown, bool hadContext)
        {
            var parts = new List<string>();
            var writes = ChatTurnActions.WritingLines(calls);
            if (writes.Count > 0) parts.Add("This answer changed things: " + string.Join(", ", writes) + ".");
            else if (!actionsKnown && calls.Any(x => x.Key.StartsWith("tc_", StringComparison.OrdinalIgnoreCase) || x.Key.StartsWith("ads_", StringComparison.OrdinalIgnoreCase) || x.Key.StartsWith("x_", StringComparison.OrdinalIgnoreCase)))
                parts.Add("This answer may have changed things (" + string.Join(", ", calls.Select(x => x.Key).Distinct().Take(6)) + ").");
            if (parts.Count > 0) parts.Add("Regenerating does not undo them - the changes stay and the agent works on the current state.");
            if (hadContext) parts.Add("The place in the editor and the attachments of that question are not sent again.");
            return parts.Count == 0 ? null : string.Join(" ", parts);
        }
    }
}

// TcAgent Chat - answers to question cards that nobody collected (TcAgent-internal#680): tc_ask_user returns PENDING after a
// while, because the AI clients abort long calls. If the agent then ends its turn, the card is still open and the user answers
// it, but no call waits for the answer any more. The chat keeps such an answer and sends it to the agent as the next message.
//   asked     the card of a question with an id is shown (only questions of the chat's own agent have one here)
//   answered  the user answered it
//   taken     TcAgent.exe has handed the answer to the agent (command "ask_taken") - nothing left to do
// Pure logic (no WPF), linked into the unit tests. Confirmations are never kept here: a late click there is no.
//
// SPDX-License-Identifier: MIT
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace TcAgentBridge
{
    internal sealed class LateAnswers
    {
        sealed class Item { public string Id; public List<KeyValuePair<string, string>> Answers; }

        readonly object gate = new object();
        readonly List<Item> items = new List<Item>();      // in the order they were asked

        /// <summary>A question card with an id is shown.</summary>
        public void Asked(string id)
        {
            if (string.IsNullOrEmpty(id)) return;
            lock (gate) if (items.All(i => i.Id != id)) items.Add(new Item { Id = id });
        }

        /// <summary>The card is still known here: its answer reaches the agent, whoever collects it.</summary>
        public bool Knows(string id) { lock (gate) return items.Any(i => i.Id == id); }

        /// <summary>The user answered the card; null or only empty answers (Skip, Stop, New chat): nothing to pass on.</summary>
        public void Answered(string id, IEnumerable<KeyValuePair<string, object>> answers)
        {
            var list = answers?.Select(a => new KeyValuePair<string, string>(a.Key, (a.Value?.ToString() ?? "").Trim())).Where(a => a.Value.Length > 0).ToList();
            lock (gate)
            {
                var item = items.FirstOrDefault(i => i.Id == id);
                if (item == null) return;
                if (list == null || list.Count == 0) items.Remove(item);
                else item.Answers = list;
            }
        }

        /// <summary>The agent got the answer from its tool call.</summary>
        public void Taken(string id) { lock (gate) items.RemoveAll(i => i.Id == id); }

        /// <summary>Stop: the answers given so far are dropped (true if there were any), open cards stay.</summary>
        public bool DropAnswered() { lock (gate) return items.RemoveAll(i => i.Answers != null) > 0; }

        /// <summary>New chat, end of the session.</summary>
        public void Clear() { lock (gate) items.Clear(); }

        /// <summary>The message with the answers nobody collected, null if there are none. They count as passed on afterwards.</summary>
        public string TakeMessage()
        {
            lock (gate)
            {
                var open = items.Where(i => i.Answers != null).ToList();
                if (open.Count == 0) return null;
                items.RemoveAll(i => i.Answers != null);
                var all = open.SelectMany(i => i.Answers).ToList();
                var sb = new StringBuilder(all.Count == 1 ? "My answer to your question:" : "My answers to your questions:");
                foreach (var a in all) sb.Append("\n- ").Append(a.Key).Append(" → ").Append(a.Value);
                return sb.ToString();
            }
        }
    }
}

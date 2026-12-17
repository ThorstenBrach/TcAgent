// TcAgent Chat - the cards that wait for the user's answer (TcAgent-internal#580): confirmation, question, choice and
// permission cards. The chat shows their number in a thought bubble at the bottom of the conversation and in the tab caption;
// a click jumps to the oldest open card, Ctrl+Alt+N cycles through them. Pure logic (no WPF), linked into the unit tests.
// A card is added when it is shown and removed when it is answered, cancelled (Stop, New chat) or its session ends.
//
// SPDX-License-Identifier: MIT
using System;
using System.Collections.Generic;
using System.Linq;

namespace TcAgentBridge
{
    internal sealed class PendingCards
    {
        public sealed class Card
        {
            public long Id;
            public string Label;
            public DateTime Shown;
        }

        readonly object gate = new object();
        readonly List<Card> cards = new List<Card>();     // oldest first
        long nextId = 1;
        long lastJump;                                      // the card the last jump went to (Next goes on after it)

        /// <summary>Raised after every change (on the thread of the change).</summary>
        public event Action Changed;

        /// <summary>A card is shown: its id (never 0).</summary>
        public long Add(string label, DateTime shown)
        {
            long id;
            lock (gate)
            {
                id = nextId++;
                cards.Add(new Card { Id = id, Label = string.IsNullOrWhiteSpace(label) ? "Card" : label.Trim(), Shown = shown });
            }
            Raise();
            return id;
        }

        /// <summary>A card is answered, cancelled or gone (an unknown or second call: false, harmless).</summary>
        public bool Remove(long id)
        {
            bool removed;
            lock (gate) removed = cards.RemoveAll(c => c.Id == id) > 0;
            if (removed) Raise();
            return removed;
        }

        public int Count { get { lock (gate) return cards.Count; } }

        /// <summary>The open cards, oldest first (a copy).</summary>
        public IReadOnlyList<Card> Items { get { lock (gate) return cards.Select(c => new Card { Id = c.Id, Label = c.Label, Shown = c.Shown }).ToList(); } }

        /// <summary>The oldest open card (the click on the bubble), null if none is open.</summary>
        public long? Oldest() { lock (gate) { if (cards.Count == 0) return null; lastJump = cards[0].Id; return lastJump; } }

        /// <summary>The next open card after the one of the last jump, from the oldest again after the newest (Ctrl+Alt+N).</summary>
        public long? Next()
        {
            lock (gate)
            {
                if (cards.Count == 0) return null;
                var after = cards.FirstOrDefault(c => c.Id > lastJump) ?? cards[0];
                lastJump = after.Id;
                return lastJump;
            }
        }

        /// <summary>The text of the bubble: "1 card waiting for you", "2 cards waiting for you" (empty for none).</summary>
        public static string Summary(int count) => count <= 0 ? "" : count == 1 ? "1 card waiting for you" : count + " cards waiting for you";

        /// <summary>The tab caption with the number of open cards: "TcAgent Chat (2)".</summary>
        public static string Caption(string caption, int count) => count > 0 ? caption + " (" + count + ")" : caption;

        /// <summary>A short label of a card from its title or first line (at most 60 characters).</summary>
        public static string Label(string title, string text)
        {
            var s = !string.IsNullOrWhiteSpace(title) ? title : (text ?? "").Replace("\r", "").Split('\n').FirstOrDefault(l => l.Trim().Length > 0) ?? "";
            s = s.Trim();
            if (s.StartsWith("TcAgent - ", StringComparison.Ordinal)) s = s.Substring(10);
            return s.Length > 60 ? s.Substring(0, 59) + "…" : s;
        }

        void Raise() { try { Changed?.Invoke(); } catch { } }
    }
}

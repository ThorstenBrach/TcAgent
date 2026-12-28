// Messages the person sends while Claude Code still works (TcAgent-internal#681). Claude Code takes further user messages on
// stdin during a turn and reads them after the current step (a tool call). It reports each one by the uuid it was sent with:
//   {"type":"command_lifecycle","command_uuid":"..","state":"queued" | "started" | "completed" | "cancelled"}
//   {"type":"result", ..., "user_message_uuids":["..", ".."]}
// started = the model has read it. A message that comes too late for the running answer starts a second one by itself, with a
// "result" of its own. So a turn of the chat is over only when a result has come AND no message is still on its way -
// otherwise the second answer would be taken for the answer to the next question.
//
// An older Claude Code reports nothing: Supported stays false, and the chat keeps the messages until the answer is there.
//
// Shared by the chat of the extension (.NET Framework) and the web Advisor; no dependencies besides the base library.
//
// SPDX-License-Identifier: MIT
using System.Collections.Generic;
using System.Linq;

namespace TcAgent
{
    internal sealed class InjectedMessages
    {
        readonly object gate = new object();
        readonly List<string> unread = new List<string>();       // sent, not read yet
        readonly List<string> reading = new List<string>();      // read, its result is still to come
        bool running, ended;                                     // ended: the last thing that came was a result

        /// <summary>true: this Claude Code reports what it reads; false: it does not; null: not known yet (nothing has come).</summary>
        public bool? Supported { get; private set; }

        /// <summary>A question is sent: the turn begins.</summary>
        public void Begin() { lock (gate) { unread.Clear(); reading.Clear(); running = true; ended = false; } }

        /// <summary>A message is about to be written into the running turn; false: the turn is over or takes none.</summary>
        public bool Add(string id)
        {
            lock (gate)
            {
                if (!running || Supported != true) return false;
                unread.Add(id);
                return true;
            }
        }

        /// <summary>A command_lifecycle event. read: the model has read this message now; over: the turn is over with it.</summary>
        public void Lifecycle(string id, string state, out bool read, out bool over)
        {
            read = over = false;
            lock (gate)
            {
                Supported = true;
                if (state == "started")
                {
                    ended = false;
                    read = unread.Remove(id);
                    if (read) reading.Add(id);
                }
                else if (state == "cancelled")
                {
                    unread.Remove(id);
                    over = Over();
                }
            }
        }

        /// <summary>A result event; true: the turn is over.</summary>
        public bool Result()
        {
            lock (gate)
            {
                if (Supported == null) Supported = false;
                reading.Clear();
                ended = true;
                return Over();
            }
        }

        bool Over()
        {
            if (!running || !ended || unread.Count > 0 || reading.Count > 0) return false;
            running = false;
            return true;
        }

        /// <summary>The messages the model has not read.</summary>
        public List<string> Unread() { lock (gate) return unread.ToList(); }

        /// <summary>The turn is over in any case (the session ended).</summary>
        public void End() { lock (gate) { running = false; unread.Clear(); reading.Clear(); } }

        /// <summary>In front of a message that goes into a running answer.</summary>
        public const string Note =
            "[Added while you work] The user adds the message below to the request you are working on. Take it into account from now on: " +
            "go on with the work accordingly and answer it in your text; if the work is already done, treat it as the next request. " +
            "It is not an answer to a question or confirmation that is still open.";
    }
}

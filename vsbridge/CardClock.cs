// TcAgent Chat - how long a card is valid (TcAgent-internal#685): the countdown in its lower right corner. A click on the
// countdown, and typing or choosing on a question card, starts the time again. When it is over the card is closed ("expired").
//   valid  seconds from the last start, 0 = never expires (no countdown)
//   max    seconds from the first moment, 0 = no limit; restarts never go beyond it. Confirmations have one: a runtime action must
//          not run long after it was asked for, when the client has given up the call.
// Pure logic (no WPF), linked into the unit tests.
//
// SPDX-License-Identifier: MIT
using System;
using System.Globalization;

namespace TcAgentBridge
{
    internal sealed class CardClock
    {
        readonly int valid;
        readonly DateTime? limit;
        DateTime end;

        public CardClock(int validSeconds, int maxSeconds, DateTime now)
        {
            valid = validSeconds > 0 ? validSeconds : Math.Max(0, maxSeconds);
            if (maxSeconds > 0) limit = now.AddSeconds(maxSeconds);
            Restart(now);
        }

        /// <summary>The clock of a card the agent CLI asks for itself (permission, its own question). Its request has no time limit, so
        /// there is no maximum and 0 really means never.</summary>
        /// <param name="setting">TCAGENT_CONFIRM_WAIT or TCAGENT_ASK_WAIT; not set or not a number = the default.</param>
        public static CardClock ForAgent(string setting, int defaultSeconds, DateTime now) =>
            new CardClock(int.TryParse(setting, out var s) && s >= 0 ? s : defaultSeconds, 0, now);

        /// <summary>False: the card never expires.</summary>
        public bool Runs => valid > 0;

        public void Restart(DateTime now)
        {
            end = now.AddSeconds(valid);
            if (limit is DateTime l && end > l) end = l;
        }

        /// <summary>Whole seconds left, rounded up; 0 = expired.</summary>
        public int Left(DateTime now) => !Runs ? int.MaxValue : (int)Math.Max(0, Math.Ceiling((end - now).TotalSeconds));

        public bool Expired(DateTime now) => Runs && now >= end;

        /// <summary>"0:07", "12:34", "1:02:03".</summary>
        public static string Text(int seconds)
        {
            var t = TimeSpan.FromSeconds(Math.Max(0, seconds));
            return t.TotalHours >= 1 ? ((int)t.TotalHours).ToString(CultureInfo.InvariantCulture) + t.ToString(@"\:mm\:ss", CultureInfo.InvariantCulture)
                                     : t.ToString(@"m\:ss", CultureInfo.InvariantCulture);
        }
    }
}

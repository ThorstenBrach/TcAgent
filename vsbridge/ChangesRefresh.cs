// TcAgentBridge - when and in which pieces the window TcAgent Changes draws (TcAgent-internal#641). No UI types: tested in
// tests/TcAgent.Tests.
//
// SPDX-License-Identifier: MIT
using System;
using System.Collections.Generic;

namespace TcAgentBridge
{
    /// <summary>Bundles the file events of several agent writes into one refresh: due when nothing was written for
    /// <see cref="Quiet"/>, at the latest <see cref="Longest"/> after the first write not shown yet.</summary>
    internal sealed class RefreshGate
    {
        internal static readonly TimeSpan Quiet = TimeSpan.FromMilliseconds(700), Longest = TimeSpan.FromSeconds(3);
        readonly object sync = new object();
        DateTime? first, last;

        /// <summary>Something was written (any thread).</summary>
        internal void Touch(DateTime now) { lock (sync) { if (first == null) first = now; last = now; } }

        internal bool Due(DateTime now) { lock (sync) return first != null && (now - last.Value >= Quiet || now - first.Value >= Longest); }

        /// <summary>A refresh starts: it shows everything written up to now.</summary>
        internal void Taken() { lock (sync) first = last = null; }
    }

    internal static class DiffPieces
    {
        internal const int PieceRows = 60;

        /// <summary>Cuts the rows of a diff into pieces of about <see cref="PieceRows"/> rows, so only the visible ones are drawn.
        /// <paramref name="mayCut"/>: whether a piece may start at this row.</summary>
        internal static List<(int Start, int Count)> Cut(int rows, Func<int, bool> mayCut = null)
        {
            var res = new List<(int, int)>();
            int start = 0;
            for (int r = PieceRows; r < rows; r++)
            {
                if (r - start < PieceRows || rows - r < PieceRows / 4 || (mayCut != null && !mayCut(r))) continue;
                res.Add((start, r - start)); start = r;
            }
            if (rows > start) res.Add((start, rows - start));
            return res;
        }

        /// <summary>Whether a (* comment *) is open after this line - the same rules as the highlighting of the line.</summary>
        internal static bool CommentAfter(string line, bool inComment)
        {
            int i = 0, n = line?.Length ?? 0;
            while (i < n)
            {
                if (inComment)
                {
                    int end = line.IndexOf("*)", i, StringComparison.Ordinal);
                    if (end < 0) return true;
                    i = end + 2; inComment = false; continue;
                }
                if (i + 1 < n && line[i] == '/' && line[i + 1] == '/') return false;
                if (i + 1 < n && line[i] == '(' && line[i + 1] == '*') { inComment = true; continue; }
                if (line[i] == '\'' || line[i] == '"')
                {
                    int end = line.IndexOf(line[i], i + 1);
                    i = end < 0 ? n : end + 1; continue;
                }
                i++;
            }
            return inComment;
        }
    }
}

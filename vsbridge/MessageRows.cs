// TcAgent Chat - which messages are laid out again after the width of the chat changed, and in which order
// (TcAgent-internal#682). No UI types: tested in tests/TcAgent.Tests.
//
// SPDX-License-Identifier: MIT
using System;
using System.Collections.Generic;
using System.Linq;

namespace TcAgentBridge
{
    internal static class MessageRows
    {
        /// <summary>A resize goes on: the last change of the width ended less than this ago.</summary>
        internal static readonly TimeSpan Resizing = TimeSpan.FromMilliseconds(400);
        /// <summary>The width rests: the text follows now.</summary>
        internal static readonly TimeSpan Settled = TimeSpan.FromMilliseconds(150);
        /// <summary>Up to this cost (ms) the visible messages follow every step of a resize, above it only when the width rests.</summary>
        internal const double LiveCost = 40;
        /// <summary>How long (ms) one slice of the messages outside the view may take.</summary>
        internal const double Slice = 25;

        /// <summary>In the view, or at most half a view above or below it.</summary>
        internal static bool Near(double top, double height, double viewTop, double viewHeight) =>
            top + height > viewTop - viewHeight / 2 && top < viewTop + viewHeight * 1.5;

        /// <summary>The rows from the view outwards, so scrolling a little already finds them finished.</summary>
        internal static List<int> ByDistance(IList<(double Top, double Height)> rows, double viewTop, double viewHeight) =>
            Enumerable.Range(0, rows.Count)
                      .OrderBy(i => Math.Max(0, Math.Max(viewTop - (rows[i].Top + rows[i].Height), rows[i].Top - (viewTop + viewHeight))))
                      .ToList();

        /// <summary>The first row that is in the view (its end is below the upper edge); -1: none.</summary>
        internal static int First(IList<(double Top, double Height)> rows, double viewTop)
        {
            for (int i = 0; i < rows.Count; i++) if (rows[i].Top + rows[i].Height > viewTop) return i;
            return -1;
        }
    }
}

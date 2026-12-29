// The scale and the colors of the bar charts (BarChart.cs): the end of the axis and the heatmap (TcAgent-internal#684).
// Pure, no WPF (tested in BarScaleTests.cs).
//
// SPDX-License-Identifier: MIT
using System;
using System.Collections.Generic;
using System.Linq;

namespace TcAgentBridge
{
    internal static class BarScale
    {
        /// <summary>The end of the axis: a round number above the largest value - or, where a few values are far larger than the
        /// others, above those others; the few are then drawn cut off, so they do not press all others flat.
        /// step: the smallest unit of a label (1 = whole numbers, 0.01 = cents); half of the result is a multiple of it.</summary>
        public static double Top(IEnumerable<double> values, double step)
        {
            var v = values.Where(x => x > 0 && !double.IsNaN(x) && !double.IsInfinity(x)).OrderBy(x => x).ToList();
            if (v.Count == 0) return 0;
            var max = v[v.Count - 1];
            var usual = v[(int)(0.9 * (v.Count - 1))];             // from 3 values on not the largest one
            return Round(v.Count >= 5 && max > 2.5 * usual ? 1.2 * usual : max, step);
        }

        static double Round(double x, double step)
        {
            var ten = Math.Pow(10, Math.Floor(Math.Log10(x)));
            var top = 10 * ten;
            foreach (var f in new[] { 1, 1.2, 1.5, 2, 2.5, 3, 4, 5, 6, 8 })
                if (f * ten >= x * (1 - 1e-9)) { top = f * ten; break; }
            return Math.Max(1, Math.Ceiling(top / (2 * step) - 1e-6)) * 2 * step;
        }

        /// <summary>The color of the heatmap for a share 0..1: amber, orange, dark red - readable on light and dark themes.</summary>
        public static (byte R, byte G, byte B) Heat(double share)
        {
            var t = double.IsNaN(share) ? 0 : Math.Max(0, Math.Min(1, share));
            var i = t < 0.5 ? 0 : 1;
            var f = (t - i * 0.5) * 2;
            byte C(int k) => (byte)Math.Round(Stops[i][k] + (Stops[i + 1][k] - Stops[i][k]) * f);
            return (C(0), C(1), C(2));
        }

        static readonly int[][] Stops = { new[] { 242, 182, 60 }, new[] { 232, 117, 42 }, new[] { 183, 28, 28 } };
    }
}

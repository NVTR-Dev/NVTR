// NVTR - Copyright (C) 2026 Exostenza and Brian (indep-arg). Technical information by m_w_h.
// SPDX-License-Identifier: GPL-3.0-only (with additional terms, see NOTICE)
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace NvidiaTelemetryReducer
{
    // What an edit did to a text, short enough to show. Goes only by the text before and after, so it can't say
    // something the edit didn't do. The patterns here just pick how much to show around it.
    internal static class TextChanges
    {
        // Every edit swaps one of these for another (a number, a word, an address).
        private static readonly Regex Token = new(@"[\w.]+|\s+|.", RegexOptions.Singleline);

        // The name in front of a value: "name": 4, "name" value="4" or -l 4.
        private static readonly Regex NameBefore = new(
            @"(?:""[^""]*""\s*:\s*""?|""[^""]*""\s+\w+\s*=\s*""|(?<=^|[\s""])-\w+\s+)\z", RegexOptions.RightToLeft);

        private const int NameWindow = 200;

        // Edits change something inside a line or add a new line, never remove one. So lines pair up in order, and
        // only a file that got longer can have an added one.
        public static List<PreviewValue> Between(string before, string after)
        {
            var changes = new List<PreviewValue>();
            var old = Lines(before);
            var now = Lines(after);
            int i = 0, j = 0;
            while (i < old.Count && j < now.Count)
            {
                var (o, n) = (old[i], now[j]);
                if (o.Text == n.Text || SameButSpaces(o.Text, n.Text))
                {
                    i++;
                    j++;
                }
                else if (now.Count - j > old.Count - i && Alike(o.Text, now[j + 1].Text) > Alike(o.Text, n.Text))
                {
                    changes.Add(new PreviewValue(null, n.Text));
                    j++;
                }
                else
                {
                    AddLineChanges(changes, before, o, n);
                    i++;
                    j++;
                }
            }
            for (; j < now.Count; j++)
            {
                if (now[j].Text.Length > 0) changes.Add(new PreviewValue(null, now[j].Text));
            }
            for (; i < old.Count; i++)
            {
                if (old[i].Text.Length > 0) changes.Add(new PreviewValue(old[i].Text, null));
            }
            return changes;
        }

        // Not a regex: with thousands of spaces in a row it took seconds.
        public static string OneLine(string text) => string.Join(' ', text.Trim().Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0));

        private readonly record struct Line(string Text, int Start);

        // Without indentation or the comma at the end: adding a line after the last one gives that one a comma,
        // and that's not a change anybody cares about.
        private static List<Line> Lines(string text)
        {
            var lines = new List<Line>();
            for (int start = 0; start <= text.Length;)
            {
                int end = text.IndexOf('\n', start);
                if (end < 0) end = text.Length;
                string line = text[start..end];
                string trimmed = line.TrimStart();
                lines.Add(new Line(trimmed.TrimEnd().TrimEnd(',').TrimEnd(), start + line.Length - trimmed.Length));
                start = end + 1;
            }
            return lines;
        }

        // The JSON edit also tidies up the spaces of the line it adds one after.
        private static bool SameButSpaces(string a, string b) =>
            a.Where(c => !char.IsWhiteSpace(c)).SequenceEqual(b.Where(c => !char.IsWhiteSpace(c)));

        // How much of the line is the same from both ends.
        private static int Alike(string a, string b)
        {
            if (a == b) return int.MaxValue;
            int max = Math.Min(a.Length, b.Length), head = 0, tail = 0;
            while (head < max && a[head] == b[head]) head++;
            while (tail < max - head && a[^(tail + 1)] == b[^(tail + 1)]) tail++;
            return head + tail;
        }

        private static void AddLineChanges(List<PreviewValue> changes, string before, Line old, Line now)
        {
            var a = Token.Matches(old.Text);
            var b = Token.Matches(now.Text);
            var whole = new PreviewValue(old.Text, now.Text);
            if (a.Count != b.Count)
            {
                changes.Add(whole);
                return;
            }

            bool wholeAdded = false;
            foreach (var (x, y) in a.Zip(b).Where(p => p.First.Value != p.Second.Value))
            {
                // An address says enough on its own.
                if (char.IsLetter(x.Value[0]) && x.Value.Contains('.', StringComparison.Ordinal))
                {
                    changes.Add(new PreviewValue(x.Value, y.Value));
                    continue;
                }

                // Looks back in the whole text because arguments.txt has -l and its number on separate lines.
                int start = old.Start + x.Index;
                string name = NameBefore.Match(before[Math.Max(0, start - NameWindow)..start]).Value;
                if (name.Length > 0)
                {
                    int end = x.Index + x.Length;
                    string quote = name[^1] == '"' && end < old.Text.Length && old.Text[end] == '"' ? "\"" : "";
                    changes.Add(new PreviewValue(OneLine(name + x.Value + quote), OneLine(name + y.Value + quote)));
                }
                else if (!wholeAdded)
                {
                    changes.Add(whole);
                    wholeAdded = true;
                }
            }
        }
    }
}

// NVTR - Copyright (C) 2026 Exostenza and Brian (indep-arg). Technical information by m_w_h.
// SPDX-License-Identifier: GPL-3.0-only (with additional terms, see NOTICE)
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using NvidiaTelemetryReducer.Views;

namespace NVTR.Tests.Views;

// Text sits in the middle of its box: as much room over the capitals as under the line they stand on.
[Collection("Window")]
public class CenterTests
{
    // In pixels of the screen
    private sealed record Off(string Text, double Above, double Below)
    {
        public double Pixels => Math.Abs(Above - Below);
        public override string ToString() => FormattableString.Invariant($"'{Text}' has {Above:0.#} above and {Below:0.#} below");
    }

    private static double Capitals(FontFamily font, FontWeight weight, double size) =>
        new Typeface(font, FontStyles.Normal, weight, FontStretches.Normal).CapsHeight * size;

    // The closest thing around it that can be seen: a border with a line or a background of its own.
    private static Border? BoxOf(DependencyObject from)
    {
        if (from is TextBox t && t.Template.FindName("Root", t) is Border own) return own;
        for (var e = VisualTreeHelper.GetParent(from); e != null; e = VisualTreeHelper.GetParent(e))
        {
            if (e is Border { ActualHeight: > 0 } b && (b.BorderThickness != default || b.Background is SolidColorBrush { Color.A: > 0 })) return b;
        }
        return null;
    }

    private static IEnumerable<Off> Measure(Drawn d, double scale)
    {
        // Everything that stands on its own in a box. With several lines, from the first one to the last.
        var lines = d.Lines().Where(l => l.Element.TextWrapping == TextWrapping.NoWrap)
            .Select(l => (l.Text, Top: l.Baseline - Capitals(l.Element.FontFamily, l.Element.FontWeight, l.Element.FontSize), l.Baseline, Element: (FrameworkElement)l.Element))
            .Concat(d.All<TextBox>().Where(b => b.ActualHeight is > 0 and < 60 && b.Text.Length > 0).Select(b =>
            {
                var at = b.TranslatePoint(b.GetRectFromCharacterIndex(0).TopLeft, (UIElement)d.Root);
                double baseline = at.Y + b.FontFamily.Baseline * b.FontSize;
                return (b.Text, Top: baseline - Capitals(b.FontFamily, b.FontWeight, b.FontSize), Baseline: baseline, Element: (FrameworkElement)b);
            }));
        var boxed = from line in lines
                    let around = BoxOf(line.Element)
                    where around != null
                    let left = line.Element.TranslatePoint(default, (UIElement)d.Root).X
                    // Lines that start at about the same place go together, and so do the ones that stand on the same pixel.
                    group (Line: line, Left: left) by around;
        foreach (var inBox in boxed)
        foreach (var group in inBox.GroupBy(l => inBox.Where(o => Math.Abs(o.Left - l.Left) < 3 || Math.Abs(o.Line.Baseline - l.Line.Baseline) < 0.1).Min(o => o.Left)))
        {
            var box = d.Box(inBox.Key!);
            var line = inBox.Key!.BorderThickness;
            // The letters stand on a whole pixel and a line is at least one. What's left are the empty rows of pixels.
            // With a paragraph right over or under, it isn't in the middle of anything
            if (d.All<TextBlock>().Where(t => t.TextWrapping != TextWrapping.NoWrap && Inspector.IsSeen(t) && t.Text.Length > 0 && BoxOf(t) == inBox.Key).Select(d.Box)
                .Any(p => group.Any(g => p.Left < d.Box(g.Line.Element).Right && d.Box(g.Line.Element).Left < p.Right)
                    && (p.Bottom <= group.Min(g => g.Line.Top) || p.Top >= group.Max(g => g.Line.Baseline)))) continue;
            double Pixels(double units) => Math.Round(units * scale, MidpointRounding.AwayFromZero);
            double top = group.Min(g => Pixels(g.Line.Baseline) - Pixels(g.Line.Baseline - g.Line.Top)), bottom = group.Max(g => Pixels(g.Line.Baseline));
            string text = string.Join(" / ", group.Select(g => g.Line.Text));
            yield return new Off(text.Length > 44 ? text[..44] : text, top - box.Top * scale - Pixels(line.Top), box.Bottom * scale - Pixels(line.Bottom) - bottom);
        }
    }

    // These have other things around, they aren't in the middle of anything.
    private static bool Counts(Off o) => o.Above is > 0 and < 60 && o.Below is > 0 and < 60;

    [Theory]
    [InlineData(1)]
    [InlineData(1.1)]
    [InlineData(1.25)]
    [InlineData(1.375)]
    [InlineData(1.5)]
    [InlineData(1.65)]
    [InlineData(1.75)]
    [InlineData(1.875)]
    [InlineData(2)]
    [InlineData(2.25)]
    [InlineData(3)]
    public void Text_is_in_the_middle_of_its_box(double scale)
    {
        var off = new List<string>();
        int measured = 0;
        void Check(Drawn d, string where)
        {
            var all = Measure(d, scale).Where(Counts).ToList();
            measured += all.Count;
            off.AddRange(all.Where(o => o.Pixels > 1.01).Select(o => $"{where}: {o}"));
        }
        foreach (var (name, make) in SampleData.Looks()) Drawn.Run(make(), d => Check(d, name), height: SampleData.Tall, scale: scale);
        foreach (var (name, make) in SampleData.Windows()) Drawn.RunWindow(make, d => Check(d, name), scale: scale);
        Assert.True(measured > 100, $"Only found {measured} texts");
        Assert.True(off.Count == 0, string.Join("\n", off.Distinct()));
    }
}

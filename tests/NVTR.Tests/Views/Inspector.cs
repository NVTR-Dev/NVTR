// NVTR - Copyright (C) 2026 Exostenza and Brian (indep-arg). Technical information by m_w_h.
// SPDX-License-Identifier: GPL-3.0-only (with additional terms, see NOTICE)
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Shapes;
using NvidiaTelemetryReducer.Views;

namespace NVTR.Tests.Views;

// Goes over a window like someone picky would: things that are almost in the middle, almost in line, almost as far apart
// as the others, or on top of each other. "Almost" is the point: a big difference is there on purpose, a pixel or two isn't.
internal static class Inspector
{
    // Ink is what's really drawn, in pixels of the screen. Letters count from the line they stand on to the top of the capitals.
    internal sealed record Part(string Name, FrameworkElement Element, Rect Ink, double Left, bool IsText)
    {
        public double Middle => (Ink.Top + Ink.Bottom) / 2;
    }

    internal static List<string> Look(Drawn d, double scale)
    {
        var parts = Parts(d, scale).ToList();
        return [.. NotInTheMiddle(d, scale, parts), .. CrookedRows(parts), .. CrookedEnds(scale * d.Text, parts), .. AlmostInLine(d, scale, parts), .. UnevenGaps(parts), .. OnTop(parts)];
    }

    internal static IEnumerable<Part> Parts(Drawn d, double scale)
    {
        var seen = AllParts(d, scale).Where(p => InView(d, p, scale)).ToList();
        // An icon made of several pieces is one thing
        foreach (var icon in seen.Where(p => p.Element.Parent is Canvas).GroupBy(p => p.Element.Parent))
        {
            var ink = icon.Select(p => p.Ink).Aggregate(Rect.Union);
            yield return new Part("icon", icon.First().Element, ink, ink.Left, false);
        }
        foreach (var part in seen.Where(p => p.Element.Parent is not Canvas)) yield return part;
    }

    // Not scrolled out of sight
    private static bool InView(Drawn d, Part part, double scale)
    {
        for (var e = VisualTreeHelper.GetParent(part.Element); e != null; e = VisualTreeHelper.GetParent(e))
        {
            if (e is ScrollContentPresenter view && !Rect.Inflate(Scaled(d.Box(view), scale), 1, 1).Contains(part.Ink)) return false;
        }
        return true;
    }

    private static IEnumerable<Part> AllParts(Drawn d, double scale)
    {
        var root = (UIElement)d.Root;
        double big = scale * d.Text;
        foreach (var e in d.All<FrameworkElement>().Where(IsSeen))
        {
            if (e is TextBlock { Text.Length: > 0 } text && text.ActualWidth > 0)
            {
                bool icon = text.FontFamily.Source.Contains("Icons", StringComparison.Ordinal);
                var face = new Typeface(text.FontFamily, text.FontStyle, text.FontWeight, text.FontStretch);
                var letters = new FormattedText(text.Text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, face, text.FontSize, Brushes.Black, big);
                var ink = letters.BuildGeometry(default).Bounds;
                if (ink.IsEmpty) continue;
                var at = text.TranslatePoint(new Point(text.Padding.Left, text.Padding.Top), root);
                double baseline = Math.Round(at.Y * scale + text.BaselineOffset * big), left = at.X * scale + ink.Left * big;
                double right = at.X * scale + Math.Min(ink.Right, text.ActualWidth) * big;
                if (icon) yield return new Part(Short(text.Text), text, new Rect(left, baseline + (ink.Top - letters.Baseline) * big, right - left, ink.Height * big), at.X * scale, false);
                else yield return new Part(Short(text.Text), text, new Rect(left, baseline - Math.Round(face.CapsHeight * text.FontSize * big), right - left, Math.Round(face.CapsHeight * text.FontSize * big)), at.X * scale, true);
            }
            else if (e is Shape { Visibility: Visibility.Visible } shape && e.ActualWidth > 0 && shape.TemplatedParent is not (ScrollBar or Thumb or RepeatButton or ProgressBar))
            {
                var ink = shape.RenderedGeometry.GetRenderBounds(shape.Stroke == null ? null : new Pen(shape.Stroke, shape.StrokeThickness));
                if (ink.IsEmpty) continue;
                var box = shape.TransformToAncestor(d.Root).TransformBounds(ink);
                yield return new Part($"{shape.GetType().Name} {shape.Name}", shape, Scaled(box, scale), box.Left * scale, false);
            }
        }
    }

    // More than half a pixel off, or a third of a unit on the sharpest screens, but not so far that it's clearly not meant to be in the middle.
    private static IEnumerable<string> NotInTheMiddle(Drawn d, double scale, List<Part> parts)
    {
        double big = scale * d.Text, least = Math.Max(1.1, 0.7 * big);
        foreach (var part in parts)
        {
            if (BoxOf(d, part.Element) is not { } around) continue;
            var box = Scaled(d.Box(around), scale);
            var line = around is Border b ? b.BorderThickness : default;
            double Pixels(double units) => Math.Round(units * big, MidpointRounding.AwayFromZero);
            box = new Rect(new Point(box.Left + Pixels(line.Left), box.Top + Pixels(line.Top)), new Point(box.Right - Pixels(line.Right), box.Bottom - Pixels(line.Bottom)));
            double left = part.Ink.Left - box.Left, right = box.Right - part.Ink.Right, above = part.Ink.Top - box.Top, below = box.Bottom - part.Ink.Bottom;
            // A small box with a color of its own and one thing in it: that one goes in the middle, however far it is
            bool own = around is Border { ActualWidth: < 160, Background: SolidColorBrush { Color.A: > 0 } } && parts.Count(o => box.Contains(o.Ink)) == 1;
            if (own && Math.Abs(left - right) > least) yield return FormattableString.Invariant($"middle: '{part.Name}' has {left:0.0} left and {right:0.0} right, alone in its box");
            else if (part.Element is not TextBlock { TextWrapping: not TextWrapping.NoWrap } && Almost(left - right, least, 8 * big) && left < 40 * big) yield return FormattableString.Invariant($"middle: '{part.Name}' has {left:0.0} left and {right:0.0} right");
            if (Almost(above - below, least, 8 * big) && above < 40 * big && Alone(part, parts, box)) yield return FormattableString.Invariant($"middle: '{part.Name}' has {above:0.0} above and {below:0.0} below");
        }
    }

    // Nothing else above or below it in the same box
    private static bool Alone(Part part, List<Part> parts, Rect box) =>
        parts.All(o => o == part || !box.Contains(new Point(o.Ink.Left + 1, o.Middle)) || Math.Abs(o.Middle - part.Middle) < part.Ink.Height);

    // Neighbours in a row have the same middle, or stand on the same line if both are text.
    private static IEnumerable<string> CrookedRows(List<Part> parts)
    {
        foreach (var a in parts)
        foreach (var b in parts.Where(b => b != a && b.Ink.Left >= a.Ink.Right && b.Ink.Left - a.Ink.Right < 60 && b.Ink.Top < a.Ink.Bottom && a.Ink.Top < b.Ink.Bottom))
        {
            if (a.IsText && b.IsText && Math.Abs(a.Ink.Bottom - b.Ink.Bottom) < 0.1) continue;
            // Text only stands on whole pixels, so an icon next to it can be up to one off
            if (Math.Abs(a.Middle - b.Middle) > (a.IsText && b.IsText ? 0.76 : 0.95)) yield return FormattableString.Invariant($"row: '{b.Name}' is {b.Middle - a.Middle:0.0} lower than '{a.Name}'");
        }
    }

    // Left sides that miss each other by a hair
    private static IEnumerable<string> AlmostInLine(Drawn d, double scale, List<Part> parts)
    {
        var sides = parts.Where(p => p.IsText && p.Element.TemplatedParent is not (Button or RadioButton or MenuItem) && p.Element.Parent is not InkCentered && !parts.Any(o => o != p && o.Ink.Right <= p.Ink.Left && o.Ink.Top < p.Ink.Bottom && p.Ink.Top < o.Ink.Bottom && BoxOf(d, o.Element) == BoxOf(d, p.Element))).Select(p => (p.Name, p.Left))
            .Concat(d.All<Border>().Where(b => IsSeen(b) && b.TemplatedParent is not Button && b.ActualHeight > 12 && b.BorderThickness.Left > 0 && b.BorderBrush is SolidColorBrush { Color.A: > 0 }).Select(b => (Name: FormattableString.Invariant($"box {b.Name} of {b.TemplatedParent?.GetType().Name} {b.ActualWidth:0}x{b.ActualHeight:0}"), Left: d.Box(b).Left * scale)))
            .OrderBy(s => s.Left).ToList();
        for (int i = 1; i < sides.Count; i++)
        {
            if (Almost(sides[i].Left - sides[i - 1].Left, 0.6, 3.1 * scale * d.Text)) yield return FormattableString.Invariant($"side: '{sides[i].Name}' starts {sides[i].Left - sides[i - 1].Left:0.0} right of '{sides[i - 1].Name}'");
        }
    }

    // Lines of text one under the other, in the same column: distances that are nearly the same should be the same.
    private static IEnumerable<string> UnevenGaps(List<Part> parts)
    {
        foreach (var column in parts.Where(p => p.IsText).GroupBy(p => (Math.Round(p.Left), p.Element.Parent)))
        {
            var lines = column.OrderBy(p => p.Ink.Top).ToList();
            var gaps = lines.Zip(lines.Skip(1), (a, b) => (From: a.Name, To: b.Name, Gap: b.Ink.Bottom - a.Ink.Bottom)).ToList();
            foreach (var gap in gaps)
            {
                var other = gaps.FirstOrDefault(o => Almost(o.Gap - gap.Gap, 1.01, 3.1));
                if (other.From != null && gap.Gap < other.Gap) yield return FormattableString.Invariant($"gap: {gap.Gap:0.0} from '{gap.From}' to '{gap.To}', {other.Gap:0.0} from '{other.From}' to '{other.To}'");
            }
        }
    }

    private static IEnumerable<string> OnTop(List<Part> parts)
    {
        for (int i = 0; i < parts.Count; i++)
        for (int j = i + 1; j < parts.Count; j++)
        {
            var both = Rect.Intersect(parts[i].Ink, parts[j].Ink);
            if (both is { IsEmpty: false, Width: > 0.5, Height: > 0.5 }) yield return $"on top: '{parts[i].Name}' and '{parts[j].Name}'";
        }
    }

    // The two ends of a bar, like the tabs and the graphics card. Inside a page there are columns that have nothing to do with each other.
    private static IEnumerable<string> CrookedEnds(double scale, List<Part> parts)
    {
        var outside = parts.Where(p => p.IsText && !IsInPage(p.Element)).ToList();
        foreach (var a in outside)
        foreach (var b in outside.Where(b => b.Ink.Left - a.Ink.Right >= 60 && IsInTasks(a.Element) == IsInTasks(b.Element)))
        {
            if (Almost(a.Middle - b.Middle, 0.95, 5 * scale)) yield return FormattableString.Invariant($"row: '{b.Name}' is {b.Middle - a.Middle:0.0} lower than '{a.Name}', at the other end");
        }
    }

    // Its top part doesn't scroll, but it still has nothing to do with the sidebar.
    private static bool IsInTasks(DependencyObject part) => IsInside(part, e => e is TaskListView);

    private static bool IsInPage(DependencyObject part) => IsInside(part, e => e is ScrollContentPresenter or SettingsView);

    private static bool IsInside(DependencyObject part, Func<DependencyObject, bool> wanted)
    {
        for (var e = VisualTreeHelper.GetParent(part); e != null; e = VisualTreeHelper.GetParent(e))
        {
            if (wanted(e)) return true;
        }
        return false;
    }

    private static bool Almost(double off, double from, double to) => Math.Abs(off) >= from && Math.Abs(off) <= to;

    private static Rect Scaled(Rect r, double by) => new(r.X * by, r.Y * by, r.Width * by, r.Height * by);

    private static string Short(string text) => text.Length > 36 ? text[..36] : text;

    internal static bool IsSeen(UIElement e)
    {
        for (DependencyObject? p = e; p != null; p = VisualTreeHelper.GetParent(p))
        {
            if (p is UIElement { Visibility: not Visibility.Visible } or UIElement { Opacity: 0 }) return false;
        }
        return true;
    }

    // The mark of a check isn't inside its box but over it.
    private static FrameworkElement? BoxOf(Drawn d, FrameworkElement part)
    {
        if (part.TemplatedParent is CheckBox check && part is Shape) return check.Template.FindName("Box", check) as FrameworkElement;
        for (var e = VisualTreeHelper.GetParent(part); e != null; e = VisualTreeHelper.GetParent(e))
        {
            if (e is Border { ActualHeight: > 0 } b && (b.BorderThickness != default || b.Background is SolidColorBrush { Color.A: > 0 } || b.TemplatedParent is MenuItem or ComboBoxItem)) return b;
        }
        return null;
    }
}

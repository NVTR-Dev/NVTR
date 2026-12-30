// NVTR - Copyright (C) 2026 Exostenza and Brian (indep-arg). Technical information by m_w_h.
// SPDX-License-Identifier: GPL-3.0-only (with additional terms, see NOTICE)
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using NvidiaTelemetryReducer.Views;

namespace NVTR.Tests.Views;

[Collection("Window")]
public class InspectorTests
{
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
    public void Nothing_looks_off(double scale)
    {
        var found = new List<string>();
        void See(string place, int least, Drawn d)
        {
            int parts = Inspector.Parts(d, scale).Count();
            Assert.True(parts >= least, $"Only sees {parts} things in {place}");
            found.AddRange(Inspector.Look(d, scale).Select(f => $"{place}, {f}"));
        }
        // Tasks is the only one with more than what's in sight
        foreach (var (name, make) in SampleData.Looks())
            Drawn.Run(make(), d => See(name, 25, d), height: name.StartsWith("Tasks", StringComparison.Ordinal) ? SampleData.Tall : SampleData.Height, scale: scale);
        Drawn.Run(SampleData.Model(ShellPage.Tasks), d => See("Tasks as it opens", 25, d), scale: scale);
        foreach (var (name, make) in SampleData.Windows()) Drawn.RunWindow(make, d => See(name, 4, d), scale: scale);
        Assert.True(found.Count == 0, string.Join("\n", found.Distinct()));
    }

    [Theory]
    [InlineData(1, 1.1)]
    [InlineData(1, 1.25)]
    [InlineData(1, 1.5)]
    [InlineData(1.5, 1.1)]
    [InlineData(1.5, 1.25)]
    [InlineData(1.5, 1.5)]
    public void Nothing_looks_off_with_bigger_text(double scale, double text)
    {
        var found = new List<string>();
        void See(string place, Drawn d) => found.AddRange(Inspector.Look(d, scale).Select(f => $"{place}, {f}"));
        foreach (var (name, make) in SampleData.Looks())
            Drawn.Run(make(), d => See(name, d), width: SampleData.Width * text, height: SampleData.Tall * text, scale: scale, text: text);
        foreach (var (name, make) in SampleData.Windows()) Drawn.RunWindow(make, d => See(name, d), scale: scale, text: text);
        Assert.True(found.Count == 0, string.Join("\n", found.Distinct()));
    }

    // It has to notice each kind of mistake, or the test above says nothing.
    [Theory]
    [InlineData("middle", 0, 2, 0)]
    [InlineData("middle", 2, 0, 0)]
    [InlineData("row", 0, 0, 2)]
    [InlineData("on top", 0, 0, -30)]
    public void It_notices_a_couple_of_pixels(string kind, double right, double down, double other)
    {
        static TextBlock Word(string text, double x, double y) => new()
        {
            Text = text, FontSize = 14, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            RenderTransform = new TranslateTransform(x, y)
        };
        Drawn.RunWindow(() => new Window
        {
            Width = 216,
            Height = 139,
            Content = new StackPanel
            {
                Children =
                {
                    new Border { Width = 80, Height = 34, BorderThickness = new Thickness(1), BorderBrush = Brushes.Gray, Child = Word("HEH", right, down) },
                    new StackPanel
                    {
                        Orientation = Orientation.Horizontal,
                        Children =
                        {
                            new Rectangle { Width = 16, Height = 10, Fill = Brushes.Gray, Margin = new Thickness(4) },
                            other < 0 ? Word("HEH", other, 0) : Word("HEH", 0, other)
                        }
                    }
                }
            }
        }, d => Assert.Contains(Inspector.Look(d, 1), f => f.StartsWith(kind, StringComparison.Ordinal)));
    }
}

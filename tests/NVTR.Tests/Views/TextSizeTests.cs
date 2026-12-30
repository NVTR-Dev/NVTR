// NVTR - Copyright (C) 2026 Exostenza and Brian (indep-arg). Technical information by m_w_h.
// SPDX-License-Identifier: GPL-3.0-only (with additional terms, see NOTICE)
using System.Windows;
using System.Windows.Controls;
using NvidiaTelemetryReducer.Views;

namespace NVTR.Tests.Views;

// The other tests draw at any text size, but the windows were always made at 100%. Questions didn't open at the other ones.
[Collection("Window")]
public class TextSizeTests
{
    [Fact]
    public void Every_window_opens_at_every_text_size()
    {
        foreach (int size in Theme.TextSizes)
        foreach (var (name, make) in SampleData.Windows())
        {
            Drawn.OnStaThread(() =>
            {
                Theme.TextScale = size / 100.0;
                try
                {
                    double width = make().Width - 16, at100 = name is "question" or "warning" ? 480 : 804;
                    double expected = Math.Min(at100 * Theme.TextScale, SystemParameters.WorkArea.Width - 16);
                    Assert.True(Math.Abs(width - expected) < 0.01, $"{name} at {size}% is {width} wide, not {expected}");
                }
                finally
                {
                    Theme.TextScale = 1;
                }
            });
        }
    }

    // Half a pixel less and the last button loses its bottom line.
    [Fact]
    public void The_space_around_grows_with_the_text_and_questions_are_whole_pixels_high()
    {
        foreach (double scale in new[] { 1, 1.25, 1.5, 1.75, 2 })
        foreach (double text in Theme.TextSizes.Select(s => s / 100.0))
        foreach (var (name, make) in SampleData.Windows())
        {
            Drawn.RunWindow(make, d =>
            {
                string where = $"{name}, {scale:0%} in Windows, {text:0%} text";
                double height = d.Height;
                if (name is "question" or "warning")
                {
                    // These are as high as what's inside
                    var content = (FrameworkElement)((Border)d.Root).Child;
                    content.Measure(new Size(d.Width, double.PositiveInfinity));
                    height = content.DesiredSize.Height;
                    Assert.True(Math.Abs(height * scale - Math.Round(height * scale)) < 0.01, $"{where}: {height * scale:0.00} pixels high");
                    ((Border)d.Root).Height = height;
                    d.Settle();
                }
                var last = d.All<Button>().Where(b => b.ActualHeight > 30).Select(b => d.Box(b)).MaxBy(b => b.Right);
                double expected = 16 * text * scale, right = (d.Width - last.Right) * scale, below = (height - last.Bottom) * scale;
                Assert.True(Math.Abs(right - expected) < 1.1, $"{where}: {right:0.0} pixels on the right, not {expected:0.0}");
                Assert.True(Math.Abs(below - expected) < 1.1, $"{where}: {below:0.0} pixels below, not {expected:0.0}");
            }, scale: scale, text: text);
        }
    }

    [Theory]
    [InlineData(1.1)]
    [InlineData(1.5)]
    public void No_size_goes_below_zero(double by) => Assert.Equal(new Size(0, 0), ThemedWindow.Scaled(new Size(0, 0), by));
}

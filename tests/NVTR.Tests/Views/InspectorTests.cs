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
        foreach (var (page, applied, folder) in new[]
        {
            (ShellPage.Basic, false, ""), (ShellPage.Basic, true, ""), (ShellPage.Tasks, false, ""), (ShellPage.Tasks, true, ""),
            (ShellPage.Installer, false, ""), (ShellPage.Installer, false, @"C:\NVIDIA"), (ShellPage.Log, false, "")
        })
        {
            var model = SampleData.Model(page, applied);
            model.InstallerFolder = folder;
            Drawn.Run(model, d => See($"{page} {folder}", page == ShellPage.Log ? 12 : 15, d), scale: scale);
        }
        foreach (var (name, make) in SampleData.Windows()) Drawn.RunWindow(make, d => See(name, 4, d), scale: scale);
        foreach (string menu in new[] { "File", "Tools", "Help", "Theme" })
        {
            Drawn.Run(SampleData.Model(), d =>
            {
                d.OpenMenu(menu);
                See($"{menu} menu", 3, d);
            }, scale: scale);
        }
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
        foreach (var page in Enum.GetValues<ShellPage>())
            Drawn.Run(SampleData.Model(page), d => See($"{page}", d), width: 1080 * text, height: 740 * text, scale: scale, text: text);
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

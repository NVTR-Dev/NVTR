// NVTR - Copyright (C) 2026 Exostenza and Brian (indep-arg). Technical information by m_w_h.
// SPDX-License-Identifier: GPL-3.0-only (with additional terms, see NOTICE)
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using NvidiaTelemetryReducer;
using NvidiaTelemetryReducer.Views;

namespace NVTR.Tests.Views;

// The numbers come from the design. If one of these fails, something moved.
[Collection("Window")]
public class WindowLayoutTests
{
    private static void Same(double x, double y, double w, double h, Rect box) =>
        Assert.True(Math.Abs(box.X - x) < 1 && Math.Abs(box.Y - y) < 1 && Math.Abs(box.Width - w) < 1 && Math.Abs(box.Height - h) < 1,
            $"Expected {x},{y} {w}x{h} but it's at {box}");

    private static void At(Drawn d, string text, double left, double baseline)
    {
        var line = d.LineOf(text);
        Assert.True(Math.Abs(line.Left - left) < 1 && Math.Abs(line.Baseline - baseline) < 1,
            $"'{text}' expected at {left},{baseline} but it's at {line.Left:0.0},{line.Baseline:0.0}");
    }

    [Fact]
    public void Basic_mode_matches_the_design() => Drawn.Run(SampleData.Model(), d =>
    {
        Same(16, 85, 1048, 563, d.Box("Panel"));
        Same(49, 192, 730, 208, d.Box("SummaryBox"));
        Same(49, 416, 730, 72, d.Box("OptionsBox"));
        Same(843, 112, 188, 188, d.Box("LogoBox"));
        Same(876, 660, 188, 34, d.Box("PrimaryButton"));
        Same(723.4, 660, 144.6, 34, d.Box("UndoButton"));
        At(d, "Turn down NVIDIA's logging and telemetry", 49, 138);
        At(d, "Uses the recommended settings. It doesn't delete anything, and you can undo it.", 49, 165);
        At(d, "Graphics card", 843, 333);
        At(d, "GeForce RTX 3070", 843, 353);
        At(d, "Never", 843, 500);
    });

    [Fact]
    public void Tasks_match_the_design() => Drawn.Run(SampleData.Model(ShellPage.Tasks), d =>
    {
        Same(16, 85, 1048, 521, d.Box("Panel"));
        Same(16, 618, 1048, 30, d.Box("PathBox"));
        foreach (var (text, left) in new[] { ("File or registry key", 69.0), ("Now", 485), ("After", 735), ("Status", 949) })
        {
            Assert.Equal(left, d.LineOf(text).Left, 0.6);
        }
        Assert.Equal(69, d.LineOf("messagebus.conf").Left, 0.6);
        Assert.Equal(485, d.LineOf("\"LogLevel\": 4").Left, 0.6);
    });

    public static TheoryData<string, bool, double, bool> EveryLook()
    {
        var data = new TheoryData<string, bool, double, bool>();
        foreach (string page in Enum.GetNames<ShellPage>())
        foreach (bool applied in new[] { false, true })
        foreach (double scale in new[] { 1, 1.25, 1.5, 2 })
        foreach (bool small in new[] { false, true })
        {
            data.Add(page, applied, scale, small);
        }
        return data;
    }

    [Theory]
    [MemberData(nameof(EveryLook))]
    public void No_text_gets_cut_off(string page, bool applied, double scale, bool small)
    {
        double width = small ? 960 : 1080;
        Drawn.Run(SampleData.Model(Enum.Parse<ShellPage>(page), applied), d =>
        {
            foreach (var line in d.Lines())
            {
                var needed = new TextBlock
                {
                    Text = line.Text, FontFamily = line.Element.FontFamily, FontSize = line.Element.FontSize,
                    FontWeight = line.Element.FontWeight, Padding = line.Element.Padding
                };
                needed.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                bool wraps = line.Element.TextWrapping != TextWrapping.NoWrap;
                Assert.True(wraps || line.Element.ActualWidth >= needed.DesiredSize.Width - 1.5, $"'{line.Text}' is cut off");
                Assert.True(line.Left >= 0 && line.Left <= width, $"'{line.Text}' is outside the window");
            }
        }, width: width, height: small ? 640 : 740, scale: scale);
    }

    // The ones the made-up PC doesn't have: two files with the same name, a task that found nothing and a missing setting.
    [Theory]
    [InlineData(960)]
    [InlineData(1080)]
    public void Folders_and_empty_tasks_fit_too(double width)
    {
        var model = SampleData.Model(ShellPage.Tasks);
        model.Tasks.Groups =
        [
            new TaskGroup { Id = "2", Title = "JSON files", Description = "Log levels in NVIDIA App" },
            new TaskGroup { Id = "1", Title = "CONF files" }.Add(
                new ChangeRow { Name = "messagebus.conf", Folder = "FrameViewSDK", State = RowState.Unexpected, WhatIsMissing = "No log level" },
                new ChangeRow { Name = "messagebus.conf", Folder = @"NVIDIA App, " + new string('x', 200) },
                new ChangeRow { Name = "other.conf" })
        ];
        Drawn.Run(model, d =>
        {
            double status = d.LineOf("Status").Left;
            Assert.Equal(status, d.LineOf("Nothing found").Left, 0.6);
            Assert.Equal(status, d.LineOf("No log level").Left, 0.6);
            foreach (string text in new[] { "Nothing found", "No log level", "FrameViewSDK" })
            {
                var block = d.LineOf(text).Element;
                double shown = block.ActualWidth;
                block.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                Assert.True(shown >= block.DesiredSize.Width - block.Margin.Left - block.Margin.Right - 1.5, $"'{text}' is cut off");
            }
            var tooLong = d.Lines().Single(l => l.Text.EndsWith("xx", StringComparison.Ordinal));
            Assert.True(tooLong.Left + tooLong.Width <= d.LineOf("Now").Left - 12, "The folder runs into the next column");
        }, width: width);
    }

    [Fact]
    public void Long_texts_use_the_whole_width() => Drawn.RunWindow(() => new UserGuideWindow(), d =>
    {
        var box = d.All<RichTextBox>().Single();
        double right = 0;
        for (var p = box.Document.ContentStart; p != null; p = p.GetNextInsertionPosition(LogicalDirection.Forward))
        {
            right = Math.Max(right, p.GetCharacterRect(LogicalDirection.Forward).X);
        }
        Assert.True(right > 600, $"It wraps at {right:0}");
    });

    public static TheoryData<string> SmallWindows() => [.. SampleData.Windows().Select(w => w.Name)];

    // Same rule as the main window: 16 around, and the buttons in one row at the bottom right.
    [Theory]
    [MemberData(nameof(SmallWindows))]
    public void Small_windows_line_up(string name) => Drawn.RunWindow(SampleData.Windows().First(w => w.Name == name).Make, d =>
    {
        var buttons = d.All<Button>().Where(b => b.Content is string && b.ActualHeight == 34).Select(d.Box).ToList();
        Assert.True(buttons.Count > 1);
        Assert.Single(buttons.Select(b => b.Y).Distinct());
        Assert.Equal(d.Width - 16, buttons.Max(b => b.Right), 0.5);
        Assert.Equal(d.Height - 16, buttons[0].Bottom, 0.5);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Text_has_enough_contrast(bool light) => Drawn.Run(SampleData.Model(ShellPage.Tasks), d =>
    {
        Color Of(string key) => ((SolidColorBrush)d.Resource(key)).Color;
        foreach (string back in new[] { "Ui.Chrome", "Ui.List", "Ui.Band", "Ui.Selected" })
        foreach (string text in new[] { "Ui.Text", "Ui.Soft", "Ui.New", "Ui.Warn" })
        {
            double ratio = Contrast(Of(text), Of(back));
            Assert.True(ratio >= 4.5, $"{text} on {back} is {ratio:0.00}");
        }
        Assert.True(Contrast(Of("Ui.OnGreen"), Of("Ui.Green")) >= 4.5);
    }, light);

    [Fact]
    public void Every_theme_has_every_color() => Drawn.OnStaThread(() =>
    {
        static IEnumerable<string> Keys(ResourceDictionary colors) => colors.Keys.Cast<string>().Order();
        var dark = Keys(Theme.Load("Dark"));
        Assert.Equal(dark, Keys(Theme.Load("Light")));
        Assert.Equal(dark, Keys(Theme.HighContrast()));
    });

    private static double Contrast(Color a, Color b)
    {
        static double Part(byte c)
        {
            double v = c / 255.0;
            return v <= 0.04045 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
        }
        static double Light(Color c) => 0.2126 * Part(c.R) + 0.7152 * Part(c.G) + 0.0722 * Part(c.B);
        double x = Light(a), y = Light(b);
        return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
    }
}

// NVTR - Copyright (C) 2026 Exostenza and Brian (indep-arg). Technical information by m_w_h.
// SPDX-License-Identifier: GPL-3.0-only (with additional terms, see NOTICE)
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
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
        Same(49, 416, 730, 92, d.Box("OptionsBox"));
        Same(843, 112, 188, 188, d.Box("LogoBox"));
        Same(876, 660, 188, 34, d.Box("PrimaryButton"));
        Same(723.4, 660, 144.6, 34, d.Box("UndoButton"));
        At(d, "Reduce NVIDIA's logging and telemetry", 49, 138);
        At(d, "One click does all of this. Nothing gets deleted, and you can undo it any time.", 49, 165);
        At(d, "Graphics card", 843, 333);
        At(d, "GeForce RTX 3070", 843, 353);
        At(d, "Never", 843, 500);
    });

    [Fact]
    public void Tasks_match_the_design() => Drawn.Run(SampleData.Model(ShellPage.Tasks), d =>
    {
        Same(16, 85, 1048, 563, d.Box("Panel"));
        Same(17, 613, 1046, 34, d.Box("PathBox"));
        foreach (var (text, left) in new[] { ("File or registry key", 69.0), ("Now", 485), ("After", 735), ("Status", 949) })
        {
            Assert.Equal(left, d.LineOf(text).Left, 0.6);
        }
        Assert.Equal(69, d.LineOf("messagebus.conf").Left, 0.6);
        Assert.Equal(485, d.LineOf("\"LogLevel\": 4").Left, 0.6);
    });

    // The picked tab opens into its page, so there's one color from one to the other and no line in between.
    [Theory]
    [InlineData("Dark")]
    [InlineData("Light")]
    [InlineData("Onyx")]
    public void The_tab_and_its_page_are_one_piece(string theme)
    {
        var model = SampleData.Model(ShellPage.Basic);
        Drawn.Run(model, d =>
        {
            foreach (var (page, folder) in new[] { (ShellPage.Basic, ""), (ShellPage.Tasks, ""), (ShellPage.Installer, ""), (ShellPage.Installer, @"C:\NVIDIA"), (ShellPage.Log, "") })
            {
                (model.Page, model.InstallerFolder) = (page, folder);
                d.Settle();
                var tab = d.Box(page + "Tab");
                var strip = new int[20];
                // Next to the edge of the tab, where there are no letters above or below
                d.Pixels().CopyPixels(new Int32Rect((int)tab.Left + 5, (int)tab.Bottom - 12, 1, strip.Length), strip, 4, 0);
                Assert.True(strip.Distinct().Count() == 1, $"{page} {folder}: {string.Join(" ", strip)}");
            }
        }, theme);
    }

    // The window can be any number of pixels high, and some of them round differently.
    public static TheoryData<double, int> Heights()
    {
        var data = new TheoryData<double, int>();
        foreach (double scale in new[] { 1, 1.25, 1.5, 1.75, 2 })
        for (int extra = 0; extra < 4; extra++) data.Add(scale, extra);
        return data;
    }

    [Theory]
    [MemberData(nameof(Heights))]
    public void Nothing_moves_when_the_tab_changes(double scale, int extraPixels)
    {
        var model = SampleData.Model(ShellPage.Basic);
        double height = (Math.Round(740 * scale) + extraPixels) / scale;
        Drawn.Run(model, d =>
        {
            Dictionary<string, Rect> Places()
            {
                d.Settle();
                var places = new[] { "MenuBar", "BasicTab", "TasksTab", "InstallerTab", "LogTab", "Panel", "RestorePointBox", "UndoButton", "PrimaryButton", "CoffeeButton" }
                    .ToDictionary(name => name, d.Box);
                foreach (var tab in d.All<RadioButton>())
                {
                    var label = (TextBlock)tab.Template.FindName("Label", tab);
                    places[$"'{label.Text}'"] = d.Box(label);
                }
                return places;
            }
            var basic = Places();
            foreach (var (page, folder) in new[] { (ShellPage.Tasks, ""), (ShellPage.Installer, ""), (ShellPage.Installer, @"C:\NVIDIA"), (ShellPage.Log, "") })
            {
                (model.Page, model.InstallerFolder) = (page, folder);
                foreach (var (name, place) in Places()) Assert.True(place == basic[name], $"{name} goes from {basic[name]} to {place} in {page}");
            }
        }, height: height, scale: scale);
    }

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

    // The text starts 17 from the edge of its box (16 and the line), with some room above.
    [Theory]
    [InlineData("about")]
    [InlineData("guide")]
    [InlineData("folders")]
    public void Every_window_starts_its_text_in_the_same_place(string name) =>
        Drawn.RunWindow(SampleData.Windows().First(w => w.Name == name).Make, StartsWhereItShould);

    [Fact]
    public void So_does_the_log() => Drawn.Run(SampleData.Model(ShellPage.Log), StartsWhereItShould);

    private static void StartsWhereItShould(Drawn d)
    {
        var box = d.All<ScrollViewer>().Where(v => v.ActualHeight > 100).Select(d.Box).First();
        Rect first = d.All<RichTextBox>().FirstOrDefault() is { } rich
            ? new Rect(rich.TranslatePoint(rich.Document.ContentStart.GetInsertionPosition(LogicalDirection.Forward).GetCharacterRect(LogicalDirection.Forward).TopLeft, (UIElement)d.Root), default(Size))
            : d.All<TextBox>().Where(t => t.ActualHeight > 0).Select(t => new Rect(t.TranslatePoint(t.GetRectFromCharacterIndex(0).TopLeft, (UIElement)d.Root), default(Size)))
                .Concat(d.Lines().Select(l => d.Box(l.Element))).Where(r => r.Top > box.Top).MinBy(r => r.Top);
        Assert.Equal(16, first.Left - box.Left, 1.0);
        Assert.InRange(first.Top - box.Top, 11, 15);
    }

    // Nobody should notice a change of window: same sizes for the letters and the short buttons.
    [Fact]
    public void Every_window_uses_the_same_sizes()
    {
        string[] fromMenus = ["about", "guide", "report", "folders"];
        var sizes = new System.Collections.Concurrent.ConcurrentBag<Size>();
        foreach (var (name, make) in SampleData.Windows())
        {
            Drawn.RunWindow(make, d =>
            {
                if (fromMenus.Contains(name)) sizes.Add(new Size(d.Width, d.Height));
                foreach (var button in d.All<Button>().Where(b => b.Content is string && b.ActualHeight == 34)) Assert.True(button.ActualWidth >= 88, $"{name}: {button.Content}");
                SameLetters(name, d);
            });
        }
        Assert.Equal(fromMenus.Length, sizes.Count);
        Assert.Single(sizes.Distinct());
        foreach (var page in Enum.GetValues<ShellPage>()) Drawn.Run(SampleData.Model(page), d => SameLetters(page.ToString(), d));

        static void SameLetters(string name, Drawn d)
        {
            double[] allowed = [12.5, 13, 14, 25];
            foreach (var line in d.Lines().Where(l => !l.Element.FontFamily.Source.Contains("Icons", StringComparison.Ordinal)))
                Assert.True(allowed.Contains(line.Element.FontSize), $"{name}: {line.Text} is {line.Element.FontSize}");
        }
    }

    [Fact]
    public void The_report_fits_without_scrolling() => Drawn.RunWindow(SampleData.Windows().First(w => w.Name == "report").Make, d =>
        Assert.Equal(0, d.All<ScrollViewer>().First(v => v.ActualHeight > 300).ScrollableHeight, 0.5));

    [Theory]
    [InlineData("Dark")]
    [InlineData("Light")]
    [InlineData("Onyx")]
    public void Text_has_enough_contrast(string theme) => Drawn.Run(SampleData.Model(ShellPage.Tasks), d =>
    {
        Color Of(string key) => ((SolidColorBrush)d.Resource(key)).Color;
        foreach (string back in new[] { "Ui.Chrome", "Ui.List", "Ui.Band", "Ui.Selected" })
        foreach (string text in new[] { "Ui.Text", "Ui.Soft", "Ui.New", "Ui.Warn", "Ui.Bad" })
        {
            double ratio = Contrast(Of(text), Of(back));
            Assert.True(ratio >= 4.5, $"{text} on {back} is {ratio:0.00}");
        }
        Assert.True(Contrast(Of("Ui.OnGreen"), Of("Ui.Green")) >= 4.5);
        // The menu item under the mouse: easy to read and easy to tell from the rest
        Assert.True(Contrast(Of("Ui.OnMenuPick"), Of("Ui.MenuPick")) >= 4.5);
        Assert.True(Contrast(Of("Ui.MenuPick"), Of("Ui.Chrome")) >= 1.25);
        // What tells a checkbox that's off from the background
        foreach (string back in new[] { "Ui.Chrome", "Ui.List", "Ui.Band" }) Assert.True(Contrast(Of("Ui.Soft"), Of(back)) >= 3);
    }, theme);

    [Fact]
    public void Onyx_is_really_black() => Drawn.Run(SampleData.Model(), d =>
    {
        foreach (string key in new[] { "Ui.Chrome", "Ui.List" }) Assert.Equal(Colors.Black, ((SolidColorBrush)d.Resource(key)).Color);
    }, "Onyx");

    // The dropdown decides what After says, so it goes above those values and in line with them.
    [Theory]
    [InlineData(960)]
    [InlineData(1080)]
    [InlineData(1500)]
    public void The_dropdown_lines_up_with_its_column(double width) => Drawn.Run(SampleData.Model(ShellPage.Tasks), d =>
    {
        var picked = d.LineOf("Don't load them");
        Assert.Equal(d.LineOf("Doesn't load").Left, picked.Left, 0.1);
        Assert.Equal(d.LineOf("After").Left, picked.Left, 0.1);
        Assert.Equal(d.LineOf("Telemetry plugins").Baseline, picked.Baseline, 0.1);
        var combo = d.All<ComboBox>().Single(b => b.ActualWidth > 0);
        var frame = d.Box((FrameworkElement)combo.Template.FindName("Frame", combo));
        var band = d.Box((FrameworkElement)VisualTreeHelper.GetParent(combo));
        Assert.Equal((152, 26), (frame.Width, frame.Height));
        Assert.Equal(frame.Top - band.Top, band.Bottom - frame.Bottom, 0.1);
        Assert.True(frame.Right < d.LineOf("Status").Left - 12);
    }, width: width);

    [Fact]
    public void Off_has_an_x_only_in_the_list()
    {
        var model = SampleData.Model(ShellPage.Tasks);
        model.RestorePointFirst = false;
        Drawn.Run(model, d =>
        {
            string Look(CheckBox box)
            {
                bool Shown(string part) => ((UIElement)box.Template.FindName(part, box)).Visibility == Visibility.Visible;
                var fill = ((SolidColorBrush)((Border)box.Template.FindName("Box", box)).Background).Color;
                return (fill == ((SolidColorBrush)d.Resource("Ui.Green")).Color ? "green" : "empty") +
                    (Shown("Mark") ? " check" : "") + (Shown("Some") ? " dash" : "") + (Shown("Cross") ? " x" : "");
            }
            CheckBox In(string name) => d.All<CheckBox>().First(b => System.Windows.Automation.AutomationProperties.GetName(b) == name);
            Assert.Equal("green check", Look(In("CONF files")));
            Assert.Equal("empty x", Look(In("AI server (MCP)")));
            Assert.Equal("green dash", Look(In("All tasks")));
            Assert.Equal("empty", Look((CheckBox)d.Named("RestorePointBox")));
        });
    }

    // 125% in NVTR has to come out as sharp as 125% in Windows. Something right between two pixels can go either way, so
    // it may be one pixel off, but a blurry line would have a color that isn't around there in the other picture.
    // The round corners always have a few of those, a line has a lot more.
    [Theory]
    [InlineData("Basic", 1.1)]
    [InlineData("Tasks", 1.1)]
    [InlineData("Tasks", 1.25)]
    [InlineData("Installer", 1.25)]
    [InlineData("Tasks", 1.5)]
    public void Bigger_text_is_as_sharp_as_scaling_in_Windows(string page, double size)
    {
        int across = 0, down = 0;
        byte[] Bytes(Drawn d)
        {
            var picture = d.Pixels();
            (across, down) = (picture.PixelWidth, picture.PixelHeight);
            var bytes = new byte[across * down * 4];
            picture.CopyPixels(bytes, across * 4, 0);
            return bytes;
        }
        byte[] windows = [], ours = [];
        var model = SampleData.Model(Enum.Parse<ShellPage>(page));
        Drawn.Run(model, d => windows = Bytes(d), scale: size);
        Drawn.Run(model, d => ours = Bytes(d), width: 1080 * size, height: 740 * size, text: size);
        Assert.Equal(windows.Length, ours.Length);

        bool Same(int x, int y, int x2, int y2)
        {
            int a = (y * across + x) * 4, b = (y2 * across + x2) * 4;
            return Enumerable.Range(0, 3).All(i => Math.Abs(ours[a + i] - windows[b + i]) <= 8);
        }
        int blurry = 0;
        for (int y = 1; y < down - 1; y++)
        for (int x = 1; x < across - 1; x++)
        {
            if (Same(x, y, x, y)) continue;
            bool near = false;
            for (int dy = -1; dy <= 1 && !near; dy++)
            for (int dx = -1; dx <= 1 && !near; dx++) near = Same(x, y, x + dx, y + dy);
            if (!near) blurry++;
        }
        Assert.True(blurry < 200, $"{blurry} pixels are different");
    }

    [Theory]
    [InlineData(1)]
    [InlineData(1.1)]
    [InlineData(1.25)]
    [InlineData(1.5)]
    public void Columns_line_up_at_every_size(double text)
    {
        foreach (double scale in new[] { 1, 1.25, 1.5, 1.75, 2 })
        foreach (double width in new[] { 960, 1080, 1333 })
        {
            Drawn.Run(SampleData.Model(ShellPage.Tasks), d =>
            {
                foreach (var (header, values) in new[]
                {
                    ("Now", new[] { "\"LogLevel\": 4", "Loads" }), ("After", ["Doesn't load", "Don't load them", "-l 0"]), ("Status", ["Will change"])
                })
                foreach (string value in values)
                {
                    double off = Math.Abs(d.LineOf(value).Left - d.LineOf(header).Left) * scale;
                    Assert.True(off < 0.1, $"'{value}' is {off:0.00} pixels off '{header}' at {width} wide, {scale:0%} in Windows");
                }
                Assert.Equal(d.LineOf("Telemetry plugins").Baseline, d.LineOf("Don't load them").Baseline, 0.1);

                var combo = d.All<ComboBox>().Single(b => b.ActualWidth > 0);
                for (DependencyObject e = (DependencyObject)combo.Template.FindName("Frame", combo); e is not TaskListView; e = VisualTreeHelper.GetParent(e))
                {
                    if (e is not FrameworkElement part || part is ScrollContentPresenter) continue;
                    Assert.True(LayoutInformation.GetLayoutClip(part) == null, $"{part.GetType().Name} ({part.RenderSize}) cuts the dropdown off to {LayoutInformation.GetLayoutClip(part)?.Bounds} at {width} wide, {scale:0%} in Windows");
                }

                var boxes = d.All<CheckBox>().Where(b => b.ActualWidth > 0 && b.IsEnabled && b.Content == null).Select(b => Math.Round(d.Box(b).Left * scale, 1)).Distinct();
                Assert.Single(boxes);
            }, width: width * text, height: 740 * text, scale: scale, text: text);
        }
    }

    // It used to be in two menus, with a different name in each.
    [Fact]
    public void Nothing_is_in_the_menus_twice() => Drawn.Run(SampleData.Model(ShellPage.Log), d =>
    {
        static IEnumerable<MenuItem> All(ItemsControl menu) => menu.Items.OfType<MenuItem>().SelectMany(m => All(m).Prepend(m));
        var names = All((Menu)d.Named("MainMenu")).Select(m => ((string)m.Header).Replace("_", "", StringComparison.Ordinal)).ToList();
        Assert.Equal(names.Distinct(StringComparer.OrdinalIgnoreCase), names);
        Assert.Equal([(string)((Button)d.Named("LogReportButton")).Content], names.Where(n => n.Contains("report", StringComparison.OrdinalIgnoreCase)));
    });

    [Fact]
    public void Only_text_sizes_that_fit_the_screen_can_be_picked()
    {
        var least = new Size(976, 679);
        int Biggest(int asked, double width, double height) => ThemedWindow.BiggestThatFits(least, asked, new Size(width, height));
        Assert.Equal((150, 125, 100), (Biggest(150, 1920, 1040), Biggest(125, 1920, 1040), Biggest(100, 1920, 1040)));
        Assert.Equal((110, 110), (Biggest(150, 1536, 816), Biggest(125, 1536, 816)));
        Assert.Equal((100, 100), (Biggest(150, 1280, 680), Biggest(150, 800, 500)));
        // Something odd in settings.json
        Assert.Equal((100, 100, 110, 150), (Biggest(0, 1920, 1040), Biggest(-5, 1920, 1040), Biggest(115, 1920, 1040), Biggest(9999, 1920, 1040)));
    }

    [Fact]
    public void The_theme_follows_Windows_until_someone_picks_one()
    {
        Assert.Equal(("Light", "Dark"), (Theme.FileFor(ThemeChoice.Windows, true), Theme.FileFor(ThemeChoice.Windows, false)));
        Assert.Equal(("Light", "Dark", "Onyx"), (Theme.FileFor(ThemeChoice.Light, false), Theme.FileFor(ThemeChoice.Dark, true), Theme.FileFor(ThemeChoice.Onyx, true)));
        Assert.Equal(ThemeChoice.Onyx, Theme.ParseChoice("Onyx"));
        foreach (string? odd in new[] { null, "", "Sepia", "9" }) Assert.Equal(ThemeChoice.Windows, Theme.ParseChoice(odd));
    }

    [Fact]
    public void Every_address_in_the_guide_is_a_link() => Drawn.RunWindow(() => new UserGuideWindow(), d =>
    {
        static IEnumerable<Hyperlink> Links(DependencyObject from) => LogicalTreeHelper.GetChildren(from).OfType<DependencyObject>()
            .SelectMany(child => child is Hyperlink link ? [link] : Links(child));
        var links = Links(d.All<RichTextBox>().Single().Document).ToList();
        Assert.Equal(UserGuideWindow.UserGuideText.Split("https://").Length - 1, links.Count);
        Assert.Contains(links, l => l.NavigateUri.AbsoluteUri == "https://github.com/sponsors/Exostenza");
    });

    [Fact]
    public void Every_theme_has_every_color() => Drawn.OnStaThread(() =>
    {
        static IEnumerable<string> Keys(ResourceDictionary colors) => colors.Keys.Cast<string>().Order();
        var dark = Keys(Theme.Load("Dark"));
        Assert.Equal(dark, Keys(Theme.Load("Light")));
        Assert.Equal(dark, Keys(Theme.Load("Onyx")));
        Assert.Equal(dark, Keys(Theme.HighContrast()));
    });

    internal static double Contrast(Color a, Color b)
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

// NVTR - Copyright (C) 2026 Exostenza and Brian (indep-arg). Technical information by m_w_h.
// SPDX-License-Identifier: GPL-3.0-only (with additional terms, see NOTICE)
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using NvidiaTelemetryReducer.Views;

namespace NVTR.Tests.Views;

[Collection("Window")]
public class KeyboardTests
{
    private static string Name(IInputElement? e) => e switch
    {
        FrameworkElement f when AutomationProperties.GetName(f) is { Length: > 0 } name => name,
        ContentControl { Content: string text } => text,
        FrameworkElement f => f.Name.Length > 0 ? f.Name : f.GetType().Name,
        _ => "nothing"
    };

    private static List<string> TabThrough()
    {
        var stops = new List<string>();
        var first = Keyboard.FocusedElement;
        do
        {
            stops.Add(Name(Keyboard.FocusedElement));
            ((UIElement)Keyboard.FocusedElement!).MoveFocus(new TraversalRequest(FocusNavigationDirection.Next));
        }
        while (Keyboard.FocusedElement != null && Keyboard.FocusedElement != first && stops.Count < 60);
        return stops;
    }

    private static void Press(HwndSource source, Key key)
    {
        var args = new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, key) { RoutedEvent = Keyboard.PreviewKeyDownEvent }; // WPF turns it into KeyDown too
        InputManager.Current.ProcessInput(args);
    }

    [Theory]
    [InlineData("Basic", "Basic Mode > User guide > Report an issue > GitHub > Guru3D > App data > Backups > m_w_h's guide > Restart services > " +
        "Create restore point > System Protection... > I use Automatic Tuning in NVIDIA App > Enable Basic Settings > Undo All Changes (3) > Customize in Tasks > Buy us a coffee > Basic Mode")]
    [InlineData("Tasks", "Tasks > User guide > Report an issue > GitHub > Guru3D > App data > Backups > m_w_h's guide > Restart services > Undo All Changes (3) > Apply 11 Changes > " +
        "Installed > Enable all > Disable all > Defaults > Create restore point > System Protection... > #1 CONF files > What #1 does > #2 JSON files > What #2 does > #3 NVI files > What #3 does > " +
        "#4 Display.NvContainer arguments.txt > What #4 does > #5 NVIDIA App AI server (MCP) > What #5 does > #6 Driver telemetry plugins > What #6 does > Don't load them > I use Automatic Tuning in NVIDIA App > " +
        "#9 Log levels in the registry > What #9 does > #10 Telemetry endpoint > What #10 does > Buy us a coffee > Tasks")]
    [InlineData("Targets", "Targets & Services > User guide > Report an issue > GitHub > Guru3D > App data > Backups > m_w_h's guide > Check again > Restart services > " +
        "Installed NVIDIA folders found > Extracted driver folders found > Settings > Log file > This session's backups > Buy us a coffee > Targets & Services")]
    [InlineData("Log", "Activity Log > User guide > Report an issue > GitHub > Guru3D > App data > Backups > m_w_h's guide > Open log file > Clear > Copy > Activity Log > Buy us a coffee > Activity Log")]
    [InlineData("Settings", "Settings & About > User guide > Report an issue > GitHub > Guru3D > App data > Backups > m_w_h's guide > " +
        "Reset to defaults > Same as Windows > 100% > Make a restore point first, once per session > reddit.com/r/nvidia > github.com/NVTR-Dev/NVTR > forums.guru3d.com > License > Buy us a coffee > Settings & About")]
    public void Tab_goes_the_way_it_reads(string page, string expected)
    {
        var model = SampleData.Model(Enum.Parse<ShellPage>(page));
        model.UndoCount = 3;
        Drawn.Run(model, d =>
        {
            using var source = d.Attach();
            d.Settle();
            d.Named(page + "Nav").Focus();
            var stops = TabThrough();
            Assert.Equal(expected, string.Join(" > ", stops.Append(stops[0])));
        });
    }

    // Going back up with Shift+Tab, a button came into view with the box it's in cut off.
    [Theory]
    [InlineData("Basic", "RestorePointButton", "RestorePointBox", 1)]
    [InlineData("Basic", "RestorePointButton", "RestorePointBox", 1.5)]
    public void The_whole_box_comes_into_view(string page, string button, string box, double text)
    {
        Drawn.Run(SampleData.Model(Enum.Parse<ShellPage>(page)), d =>
        {
            using var source = d.Attach();
            d.Settle();
            var scroll = d.All<ScrollViewer>().First(s => s.IsVisible && s.IsAncestorOf(d.Named(box)));
            scroll.ScrollToEnd();
            d.Settle();
            Assert.True(d.Box(box).Top < d.Box("Header").Bottom);
            d.Named(button).Focus();
            d.Settle();
            Assert.InRange(d.Box(box).Top, d.Box("Header").Bottom + 11 * text, d.Box(scroll).Bottom);
            Assert.True(d.Box(box).Bottom <= d.Box(scroll).Bottom);
        }, width: SampleData.SmallWidth * text, height: SampleData.SmallHeight * text, text: text);
    }

    [Fact]
    public void A_task_opens_and_stays_open_when_the_PC_is_looked_at_again()
    {
        var model = SampleData.Model(ShellPage.Tasks);
        Drawn.Run(model, d =>
        {
            using var source = d.Attach();
            d.Settle();
            var first = model.Tasks.Groups[0];
            bool Reads() => d.Lines().Any(l => l.Text == first.Text);
            Assert.False(Reads());
            var arrow = d.All<ToggleButton>().First(b => Name(b) == "What #1 does");
            arrow.IsChecked = true;
            d.Settle();
            Assert.True(Reads() && first.IsOpen);
            model.Tasks.Groups = SampleData.Groups();
            d.Settle();
            Assert.Equal(["1"], model.Tasks.Groups.Where(g => g.IsOpen).Select(g => g.Id));
            // The line works like its arrow
            void Click(string text) => d.LineOf(text).Element.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = Mouse.MouseUpEvent });
            Click("CONF files");
            Assert.False(model.Tasks.Groups[0].IsOpen);
            Click("Log levels, added where they're missing");
            Assert.True(model.Tasks.Groups[1].IsOpen);
        });
    }

    [Fact]
    public void Arrows_change_pages()
    {
        var model = SampleData.Model();
        Drawn.Run(model, d =>
        {
            using var source = d.Attach();
            d.Settle();
            d.Named("BasicNav").Focus();
            Press(source, Key.Down);
            Assert.Equal((ShellPage.Tasks, "Tasks"), (model.Page, Name(Keyboard.FocusedElement)));
            Press(source, Key.Up);
            Press(source, Key.Up);
            Assert.Equal((ShellPage.Settings, "Settings & About"), (model.Page, Name(Keyboard.FocusedElement)));
        });
    }

    // Tab only stops at the one that's on, the arrows get to the others.
    [Fact]
    public void Arrows_reach_the_other_choices()
    {
        Drawn.Run(SampleData.Model(ShellPage.Tasks), d =>
        {
            using var source = d.Attach();
            d.Settle();
            Go("Installed", "Extracted", "Both");
            Go("Don't load them", "Delete the DLLs", "Both");

            void Go(params string[] choices)
            {
                d.All<RadioButton>().First(r => Name(r) == choices[0]).Focus();
                foreach (string next in choices[1..].Append(choices[^1]))
                {
                    Press(source, Key.Right);
                    Assert.Equal(next, Name(Keyboard.FocusedElement));
                }
                foreach (string next in choices.Reverse().Skip(1))
                {
                    Press(source, Key.Left);
                    Assert.Equal(next, Name(Keyboard.FocusedElement));
                }
            }
        });
        Drawn.Run(SampleData.Model(ShellPage.Settings), d =>
        {
            using var source = d.Attach();
            d.Settle();
            d.All<RadioButton>().First(r => Name(r) == "100%").Focus();
            Press(source, Key.Right);
            Assert.Equal("110%", Name(Keyboard.FocusedElement));
        });
    }

    // The line around what has the focus was missing its bottom where the row is shorter than the line.
    [Theory]
    [InlineData("Basic")]
    [InlineData("Tasks")]
    [InlineData("Settings")]
    public void The_line_around_the_focus_is_whole(string page)
    {
        Drawn.Run(SampleData.Model(Enum.Parse<ShellPage>(page)), d =>
        {
            using var source = d.Attach();
            d.Settle();
            int seen = 0;
            foreach (var c in d.All<Control>().Where(c => c.Focusable && c.IsVisible && c.FocusVisualStyle != null).ToList())
            {
                var line = new Control { Style = c.FocusVisualStyle };
                line.Measure(c.RenderSize);
                line.Arrange(new Rect(c.RenderSize));
                if (System.Windows.Media.VisualTreeHelper.GetChildrenCount(line) == 0) continue;
                var drawn = (FrameworkElement)System.Windows.Media.VisualTreeHelper.GetChild(line, 0);
                Assert.True(System.Windows.Controls.Primitives.LayoutInformation.GetLayoutClip(drawn) == null, $"{Name(c)}: {c.ActualHeight} high, the line is {drawn.ActualHeight}");
                seen++;
            }
            Assert.True(seen > 10);
        });
    }

    [Fact]
    public void No_checkbox_can_be_changed_while_it_works()
    {
        var model = SampleData.Model(ShellPage.Tasks);
        model.Busy = true;
        Drawn.Run(model, d => Assert.DoesNotContain(d.All<CheckBox>(), c => c.IsEnabled && Inspector.IsSeen(c)));
        Drawn.Run(model, d => Assert.DoesNotContain(d.All<RadioButton>().Where(b => !b.Name.EndsWith("Nav", StringComparison.Ordinal)), b => b.IsEnabled && Inspector.IsSeen(b)));
    }

    [Fact]
    public void A_typed_folder_is_used_once()
    {
        var model = SampleData.Model(ShellPage.Tasks, target: Target.Extracted);
        Drawn.Run(model, d =>
        {
            var page = d.All<TaskListView>().Single();
            var typed = new List<string>();
            page.FolderTyped += typed.Add;
            var box = (TextBox)d.Named("FolderBox");
            using var source = d.Attach();
            void Raise(RoutedEventArgs e) => box.RaiseEvent(e);
            void Enter() => Raise(new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, Key.Enter) { RoutedEvent = Keyboard.KeyDownEvent });
            void Leave() => Raise(new KeyboardFocusChangedEventArgs(Keyboard.PrimaryDevice, 0, box, null) { RoutedEvent = Keyboard.LostKeyboardFocusEvent });

            box.Text = @"C:\Windows";
            Enter();
            Leave();
            Assert.Single(typed);
            Enter();
            Assert.Equal(2, typed.Count);
            box.Text = @"C:\Drivers";
            Leave();
            Assert.Equal(@"C:\Drivers", typed[^1]);

            // Accepted, cleared and typed again: it counts again
            model.InstallerFolder = @"C:\Drivers";
            model.InstallerFolder = "";
            Assert.Equal("", box.Text);
            typed.Clear();
            box.Text = @"C:\Drivers";
            Leave();
            Assert.Single(typed);

            // One that can't be used stays there to fix it, even if there was another before
            model.InstallerFolder = @"C:\Drivers";
            box.Text = @"C:\Driver";
            Leave();
            model.InstallerFolder = "";
            Assert.Equal(@"C:\Driver", box.Text);
            d.All<Button>().Single(b => (string)b.Content == "Clear" && b.IsVisible).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            Assert.Equal(("", ""), (box.Text, typed[^1]));
        });
    }
}

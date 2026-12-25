// NVTR - Copyright (C) 2026 Exostenza and Brian (indep-arg). Technical information by m_w_h.
// SPDX-License-Identifier: GPL-3.0-only (with additional terms, see NOTICE)
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using NvidiaTelemetryReducer.Views;

namespace NVTR.Tests.Views;

[Collection("Window")]
public class KeyboardTests
{
    private static string Name(IInputElement? e) => e switch
    {
        ListBoxItem { DataContext: ChangeRow row } => row.Name,
        FrameworkElement f when AutomationProperties.GetName(f) is { Length: > 0 } name => name,
        ContentControl { Content: string text } => text,
        MenuItem m => (string)m.Header,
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
    [InlineData("Basic", "Basic Mode > I use Automatic Tuning in NVIDIA App > See each change in Tasks > " +
        "Make a restore point first > Undo All Changes (3) > Enable Basic Settings > Buy us a coffee > _File")]
    [InlineData("Tasks", "Tasks > All tasks > CONF files > JSON files > NVI files > arguments.txt > Telemetry plugins > " +
        "How to stop the plugins > _NvTopps > Registry > Telemetry endpoint > AI server (MCP) > Full path of the selected row > " +
        "Make a restore point first > Undo All Changes (3) > Apply 11 Changes > Buy us a coffee > _File")]
    [InlineData("Installer", "Extracted installer > Installer folder > Browse... > Undo All Changes (3) > Buy us a coffee > _File")]
    [InlineData("Log", "Activity Log > Activity Log > Report an issue > Open file > Clear > Copy > Buy us a coffee > _File")]
    public void Tab_goes_the_way_it_reads(string page, string expected)
    {
        var model = SampleData.Model(Enum.Parse<ShellPage>(page));
        model.UndoCount = 3;
        Drawn.Run(model, d =>
        {
            using var source = d.Attach();
            d.Settle();
            d.Named(page + "Tab").Focus();
            Assert.StartsWith(expected, string.Join(" > ", TabThrough()));
        });
    }

    [Fact]
    public void Arrows_reach_every_line_of_the_list()
    {
        var model = SampleData.Model(ShellPage.Tasks);
        Drawn.Run(model, d =>
        {
            using var source = d.Attach();
            d.Settle();
            d.All<CheckBox>().First(c => AutomationProperties.GetName(c) == "All tasks").Focus();
            foreach (object line in model.Tasks.Lines)
            {
                Press(source, Key.Down);
                Assert.Equal(line is TaskGroup g ? g.Title : ((ChangeRow)line).Name, Name(Keyboard.FocusedElement));
                if (line is ChangeRow row) Assert.Equal(row.FullPath, model.SelectedPath);
            }
            Press(source, Key.Home);
            Assert.Equal("CONF files", Name(Keyboard.FocusedElement));
            Press(source, Key.Down);
            Press(source, Key.Up);
            Assert.Equal("CONF files", Name(Keyboard.FocusedElement));
        });
    }

    [Fact]
    public void Space_turns_NvTopps_off_but_not_while_working()
    {
        var model = SampleData.Model(ShellPage.Tasks);
        Drawn.Run(model, d =>
        {
            using var source = d.Attach();
            d.Settle();
            var row = model.Tasks.Rows.Single(r => r.HasOwnCheck);
            d.All<ListBoxItem>().Single(i => i.DataContext == row).Focus();
            Press(source, Key.Space);
            Assert.False(row.IsOn);
            model.Busy = true;
            Press(source, Key.Space);
            Assert.False(row.IsOn);
        });
    }

    [Fact]
    public void Arrows_change_tabs()
    {
        var model = SampleData.Model();
        Drawn.Run(model, d =>
        {
            using var source = d.Attach();
            d.Settle();
            d.Named("BasicTab").Focus();
            Press(source, Key.Right);
            Assert.Equal((ShellPage.Tasks, "Tasks"), (model.Page, Name(Keyboard.FocusedElement)));
            Press(source, Key.Left);
            Press(source, Key.Left);
            Assert.Equal(ShellPage.Log, model.Page);
        });
    }

    [Fact]
    public void No_checkbox_can_be_changed_while_it_works()
    {
        var model = SampleData.Model(ShellPage.Tasks);
        model.Busy = true;
        Drawn.Run(model, d => Assert.DoesNotContain(d.All<CheckBox>(), c => c.IsEnabled && c.IsVisible));
    }

    [Fact]
    public void A_typed_folder_is_used_once()
    {
        var model = SampleData.Model(ShellPage.Installer);
        Drawn.Run(model, d =>
        {
            var page = d.All<InstallerView>().Single();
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
        });
    }
}

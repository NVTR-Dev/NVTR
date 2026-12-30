// NVTR - Copyright (C) 2026 Exostenza and Brian (indep-arg). Technical information by m_w_h.
// SPDX-License-Identifier: GPL-3.0-only (with additional terms, see NOTICE)
using Microsoft.Win32;
using NvidiaTelemetryReducer;
using NvidiaTelemetryReducer.Views;

namespace NVTR.Tests.Views;

public class PreviewRowsTests
{
    private const string Service = @"HKLM\SYSTEM\CurrentControlSet\Services\NVDisplay.ContainerLocalSystem";

    private static PreviewItem File(string id, PreviewState state, string path, params PreviewValue[] values) =>
        new(id, PreviewTarget.File, state, path) { Values = values };

    private static PreviewItem Plugin(string under, string name, PreviewState state) =>
        new("6", PreviewTarget.Registry, state, $@"{Service}{under}\{name}")
        {
            ValueName = "DisableLoad", AfterKind = RegistryValueKind.DWord,
            Values = [new(state == PreviewState.AlreadySet ? "1" : null, "1")]
        };

    private static List<TaskGroup> Build(PreviewItem[] items, TargetScope scope = TargetScope.AfterInstallOnly,
        PluginCleanupMode mode = PluginCleanupMode.DisableLoadOnly, bool stopNvTopps = true) =>
        PreviewRows.Build(new PreviewResult(items, new RunCounts(), [], null), TaskCatalog.CreateDefaultTasks(), scope, mode, stopNvTopps);

    [Theory]
    [InlineData(0, "1,2,3,4,5,6,9,10")]
    [InlineData(1, "1,2,3,4,7,10")]
    [InlineData(2, "1,2,3,4,5,6,7,9,10")]
    public void Only_tasks_that_do_something_there_show_up(int scope, string ids)
    {
        Assert.Equal(ids, string.Join(',', Build([], (TargetScope)scope).Select(g => g.Id)));
    }

    [Fact]
    public void Tasks_can_be_picked_before_the_folder_is()
    {
        var groups = PreviewRows.WithoutFolder(TaskCatalog.CreateDefaultTasks(), TargetScope.PreInstallOnly, PluginCleanupMode.DisableLoadOnly);
        Assert.Equal(["1", "2", "3", "4", "7", "10"], groups.Select(g => g.Id));
        // Nothing was looked at, so it can't say it found nothing
        Assert.All(groups, g => Assert.Equal((g.IsOn ? "" : "Off", 0), (g.Result, g.Rows.Count)));
    }

    [Fact]
    public void What_a_real_PC_has_can_be_told_apart()
    {
        var groups = Build(
        [
            File("1", PreviewState.WillChange, @"C:\Program Files (x86)\NVIDIA Corporation\NVIDIA App\MessageBus\messagebus.conf", new PreviewValue("4", "0")),
            File("1", PreviewState.WillChange, @"C:\Program Files\NVIDIA Corporation\NVIDIA App\MessageBus\messagebus.conf", new PreviewValue("4", "0")),
            File("1", PreviewState.AlreadySet, @"C:\Program Files\NVIDIA Corporation\FrameViewSDK\messagebus.conf", new PreviewValue("0", "0")),
            File("3", PreviewState.WillChange, @"C:\a\MessageBus.nvi",
                new PreviewValue("\"LogLevel\" value=\"4\"", "\"LogLevel\" value=\"0\""), new PreviewValue("\"LogLevel\" value=\"4\"", "\"LogLevel\" value=\"0\""))
        ]);
        Assert.Equal(["x86", "NVIDIA App", "FrameViewSDK"], groups.Single(g => g.Id == "1").Rows.Select(r => r.Folder));
        var nvi = groups.Single(g => g.Id == "3").Rows.Single();
        Assert.Equal(("value=\"4\" (+1)", "value=\"0\" (+1)"), (nvi.Before, nvi.After));
    }

    [Fact]
    public void Every_task_shows_up_somewhere()
    {
        Assert.Equal(TaskCatalog.CreateDefaultTasks().Select(t => t.Id).Order(), Build([], TargetScope.Both).Select(g => g.Id).Order());
    }

    [Fact]
    public void A_plugin_is_one_row_but_counts_every_value()
    {
        var groups = Build(
        [
            Plugin("", "_NvTopps", PreviewState.WillChange),
            Plugin("", "_NvGSTPlugin", PreviewState.WillChange),
            Plugin(@"\Parameters\LocalSystem", "_NvGSTPlugin", PreviewState.AlreadySet),
            Plugin(@"\Parameters\Session", "_NvGSTPlugin", PreviewState.WillChange),
            Plugin("", "_DisplayDriverRAS", PreviewState.AlreadySet)
        ]);
        var rows = groups.Single(g => g.Id == "6").Rows;

        Assert.Equal(["_NvGSTPlugin", "_DisplayDriverRAS", "_NvTopps"], rows.Select(r => r.Name));
        Assert.Equal((RowState.WillChange, 2, "Loads", "Doesn't load"), (rows[0].State, rows[0].Values, rows[0].Before, rows[0].After));
        Assert.Equal((RowState.AlreadySet, "Doesn't load"), (rows[1].State, rows[1].Before));
        Assert.True(rows[2].CanBeKept);
        Assert.Equal(3, new TaskListModel { Groups = groups }.PendingValues);
    }

    [Fact]
    public void NvTopps_starts_off_when_it_is_kept_running()
    {
        var group = Build([Plugin("", "_NvTopps", PreviewState.WillChange)], stopNvTopps: false).Single(g => g.Id == "6");
        Assert.Equal((false, "Kept", "", true), (group.Rows[0].IsOn, group.Rows[0].Status, group.Rows[0].SecondValue, group.UsesAutomaticTuning));
        group.UsesAutomaticTuning = false;
        Assert.Equal((true, "Will change"), (group.Rows[0].IsOn, group.Rows[0].Status));
    }

    [Fact]
    public void Deleting_the_plugins_says_so()
    {
        var group = Build([Plugin("", "_NvGSTPlugin", PreviewState.WillChange),
            File("6", PreviewState.WillChange, @"C:\x\_NvGSTPlugin.dll", new PreviewValue("_NvGSTPlugin.dll", null))],
            mode: PluginCleanupMode.Both).Single(g => g.Id == "6");
        Assert.Equal("Both", group.Modes.Single(m => m.IsPicked).Text);
        Assert.Equal(("Deleted", 2), (group.Rows.Single().After, group.Rows.Single().Values));
    }

    [Fact]
    public void Values_read_well()
    {
        var watchdog = new PreviewItem("9", PreviewTarget.Registry, PreviewState.WillChange, Service + @"\Parameters\LocalSystem\Watchdog\Session")
        {
            ValueName = "Parameters", AfterKind = RegistryValueKind.String, Values = [new("-r -l 3 -p 30000", "-r -l 0 -p 30000")]
        };
        var level = new PreviewItem("9", PreviewTarget.Registry, PreviewState.WillChange, Service + @"\Parameters\LocalSystem\Watchdog")
        {
            ValueName = "LogLevel", AfterKind = RegistryValueKind.DWord, Values = [new(null, "0")]
        };
        var groups = Build([
            File("2", PreviewState.WillChange, @"C:\a\b.json", new("\"level\": \"debug\"", "\"level\": \"error\""), new(null, "\"logLevel\": 0")),
            level, watchdog,
            File("5", PreviewState.WillChange, @"C:\a\NvAppMcpServer.exe", new PreviewValue("NvAppMcpServer.exe", null))]);
        string Text(string id, int i = 0)
        {
            var r = groups.Single(g => g.Id == id).Rows[i];
            return $"{r.Name}|{r.Before}|{r.After}";
        }

        Assert.Equal("b.json|\"level\": \"debug\" (+1)|\"level\": \"error\" (+1)", Text("2"));
        Assert.Equal("Watchdog|Not set|LogLevel = 0", Text("9"));
        Assert.Equal(@"Watchdog\Session|-l 3|-l 0", Text("9", 1));
        Assert.Equal("NvAppMcpServer.exe|Installed|Deleted", Text("5"));
    }

    [Fact]
    public void Rows_with_the_same_name_say_which_one_they_are()
    {
        const string app = @"C:\Program Files\NVIDIA Corporation\";
        const string driver = @"C:\Windows\System32\DriverStore\FileRepository\nv_dispi.inf_amd64\Display.NvContainer\";
        string Folders(params string[] paths) => string.Join(" | ",
            Build([.. paths.Select(p => File("1", PreviewState.AlreadySet, p))]).Single(g => g.Id == "1").Rows.Select(r => r.Folder ?? "-"));

        Assert.Equal("FrameViewSDK | - | Driver",
            Folders(app + @"FrameViewSDK\plugins\messagebus.conf", app + @"FrameViewSDK\client.conf", driver + "messagebus.conf"));
        Assert.Equal(@"NVIDIA App, one\x | NVIDIA App, two\x | Driver",
            Folders(app + @"NVIDIA App\one\x\a.conf", app + @"NVIDIA App\two\x\A.conf", driver + "a.conf"));
        Assert.Equal("Display.Driver | GFExperience", Folders(@"D:\610.1\Display.Driver\a.conf", @"D:\610.1\GFExperience\a.conf"));
    }

    [Fact]
    public void A_file_without_the_setting_does_not_look_like_a_missing_file()
    {
        var groups = Build([
            File("1", PreviewState.Unexpected, @"C:\a\a.conf"), File("10", PreviewState.Unexpected, @"C:\a\NvTelemetry.json"),
            new("6", PreviewTarget.Registry, PreviewState.Unexpected, Service),
            new("9", PreviewTarget.Registry, PreviewState.Unexpected, Service + @"\Watchdog\Session") { ValueName = "Parameters" }]);
        string Status(string id) => groups.Single(g => g.Id == id).Rows.Single().Status;
        Assert.Equal(("No log level", "No endpoint", "Not found", "No log level"), (Status("1"), Status("10"), Status("6"), Status("9")));
        Assert.Contains("without the setting", groups[0].Rows[0].Details);

        var row = groups[0].Rows[0];
        Assert.True(row.NeedsALook);
        groups[0].IsOn = false;
        Assert.Equal(("Off", false), (row.Status, row.NeedsALook));
    }

    [Fact]
    public void After_a_run_each_row_says_what_really_happened()
    {
        var v = new PreviewValue("4", "0");
        var done = new PreviewValue("0", "0");
        var shown = Build([File("1", PreviewState.WillChange, "a", v), File("1", PreviewState.WillChange, "b", v),
            File("2", PreviewState.CantRead, "c"), File("2", PreviewState.AlreadySet, "d", done),
            File("5", PreviewState.WillChange, "e", new PreviewValue("e", null))]);
        shown.Single(g => g.Id == "5").IsOn = true;

        PreviewRows.ShowResult(shown, Build([File("1", PreviewState.AlreadySet, "A", done), File("1", PreviewState.WillChange, "b", v),
            File("2", PreviewState.AlreadySet, "c", done), File("2", PreviewState.AlreadySet, "d", done)]));

        Assert.Equal([RowState.Changed, RowState.Failed, RowState.Changed, RowState.AlreadySet, RowState.Changed],
            shown.SelectMany(g => g.Rows).Select(r => r.State));
    }

    [Fact]
    public void A_task_that_was_off_is_left_alone_after_a_run()
    {
        PreviewItem[] items = [File("5", PreviewState.WillChange, "e", new PreviewValue("e", null))];
        var shown = Build(items);
        PreviewRows.ShowResult(shown, Build(items));
        Assert.Equal(("Off", RowState.WillChange), (shown.Single(g => g.Id == "5").Rows[0].Status, shown.Single(g => g.Id == "5").Rows[0].State));
    }

    [Fact]
    public void A_locked_file_can_still_be_tried()
    {
        var model = new ShellModel { Page = ShellPage.Tasks };
        model.Tasks.Groups = Build([File("1", PreviewState.CantRead, "a")]);
        Assert.Equal(("Try Again", true, false, "See Tasks"), (model.PrimaryText, model.Primary.Enabled, model.BasicDone, model.FilesResult));
    }

    [Fact]
    public void Each_task_says_what_it_found_in_a_couple_of_words()
    {
        var v = new PreviewValue("4", "0");
        var groups = Build([File("1", PreviewState.WillChange, "a", v), File("1", PreviewState.WillChange, "b", v), File("2", PreviewState.AlreadySet, "c", v),
            File("3", PreviewState.CantRead, "d"), File("4", PreviewState.Unexpected, "e"), File("5", PreviewState.WillChange, "f", new PreviewValue("f", null)),
            Plugin("", "_NvTopps", PreviewState.WillChange), Plugin("", "_NvGSTPlugin", PreviewState.WillChange)]);
        string Of(string id) => groups.Single(g => g.Id == id).Result;
        Assert.Equal(("2 to change", "Already set", "Can't read", "No log level", "Off", "2 to change", "Nothing found"),
            (Of("1"), Of("2"), Of("3"), Of("4"), Of("5"), Of("6"), Of("10")));

        var plugins = groups.Single(g => g.Id == "6");
        plugins.UsesAutomaticTuning = true;
        Assert.Equal("1 to change", plugins.Result);
        foreach (var row in plugins.Rows.Where(r => r.WillChange)) row.State = RowState.Changed;
        Assert.Equal("1 changed", plugins.Result);
        groups[0].Rows[1].State = RowState.Failed;
        Assert.Equal("1 failed", groups[0].Result);
    }

    [Fact]
    public void Only_one_way_to_stop_the_plugins_is_picked()
    {
        var group = Build([Plugin("", "_NvGSTPlugin", PreviewState.WillChange)]).Single(g => g.Id == "6");
        var asked = new List<int>();
        group.ModeChanged += asked.Add;
        group.Modes[1].IsPicked = true;
        // The button that was on turns itself off, and that doesn't pick anything.
        group.Modes[0].IsPicked = false;
        Assert.Equal([false, true, false], group.Modes.Select(m => m.IsPicked));
        Assert.Equal([(int)PluginCleanupMode.DeleteDllsOnly], asked);
    }
}

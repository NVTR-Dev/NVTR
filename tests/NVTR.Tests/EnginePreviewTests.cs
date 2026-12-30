// NVTR - Copyright (C) 2026 Exostenza and Brian (indep-arg). Technical information by m_w_h.
// SPDX-License-Identifier: GPL-3.0-only (with additional terms, see NOTICE)
using System.Text;
using Microsoft.Win32;
using NvidiaTelemetryReducer;

namespace NVTR.Tests;

// The preview has to say exactly what a run does, and not touch anything to find out. "Installed" files live in a temp
// folder and HKLM is a throwaway key. Execute is only used with the pre-install scope: the rest would stop services.
public sealed class EnginePreviewTests : IDisposable
{
    private const string Service = @"SYSTEM\CurrentControlSet\Services\NVDisplay.ContainerLocalSystem";
    private const string Local = Service + @"\Parameters\LocalSystem";
    private const string Conf = "{ \"LogLevel\": 4 }";

    private static readonly string[] AllTasks = { "1", "2", "3", "4", "5", "6", "7", "9", "10" };

    private readonly TempDir _tmp = new();
    private readonly LedgerStore _ledger;
    private readonly List<string> _log = new();
    private readonly string _hivePath = @"Software\NVTR-preview-tests-" + Guid.NewGuid().ToString("N");
    private readonly RegistryKey _hive;
    private Action _onLiveRoots = () => { };

    public EnginePreviewTests()
    {
        _ledger = new LedgerStore(_tmp.Combine("data", "changes.json"));
        _hive = Registry.CurrentUser.CreateSubKey(_hivePath, writable: true);
        Directory.CreateDirectory(_tmp.Combine("live"));
    }

    public void Dispose()
    {
        _tmp.Dispose();
        _hive.Dispose();
        Registry.CurrentUser.DeleteSubKeyTree(_hivePath, throwOnMissingSubKey: false);
    }

    private void Log(string message, LogSeverity severity) => _log.Add($"{severity}: {message}");

    private TelemetryEngine NewEngine() => new(_tmp.Combine("data", "backups"), _ledger,
        _ => throw new InvalidOperationException("no TI here"),
        () => new UndoTargets(_tmp.Combine("data", "backups"), new[] { _tmp.Combine("live") }, new[] { _tmp.Combine("Windows") }),
        isAdmin: () => false, hive: _hive,
        afterInstallRoots: () =>
        {
            _onLiveRoots();
            return new List<string> { _tmp.Combine("live") };
        });

    private RunOptions Options(TargetScope scope, params string[] ids) => new()
    {
        Scope = scope,
        PreInstallPath = _tmp.Combine("extracted"),
        PluginMode = PluginCleanupMode.Both,
        SelectedTasks = ids.Select(id => new TaskItem { Id = id }).ToList()
    };

    private PreviewResult Preview(params string[] ids) => NewEngine().Preview(Options(TargetScope.Both, ids));

    // One task for real, without the services part of Execute.
    private (RunCounts Counts, List<TrackedChange> Changes) Run(string id)
    {
        var engine = NewEngine();
        int before = _ledger.Load().Changes.Count;
        var run = new RunContext(engine.Writer, Options(TargetScope.Both, id), null);
        engine.Writer.ActiveTaskId = id;
        engine.RunTask(run, id, engine.GetActiveRoots(run), Log);
        return (engine.Writer.Counts, _ledger.Load().Changes.Skip(before).ToList());
    }

    private void Set(string key, string name, object value, RegistryValueKind kind = RegistryValueKind.DWord)
    {
        using var k = _hive.CreateSubKey(key, writable: true);
        k.SetValue(name, value, kind);
    }

    private static (int, int, int, int) All(RunCounts c) => (c.Changed, c.AlreadySet, c.Failed, c.Unexpected);

    private static (int, int, int, int) Tally(IReadOnlyList<PreviewItem> items) => (
        items.Count(i => i.State == PreviewState.WillChange), items.Count(i => i.State == PreviewState.AlreadySet),
        items.Count(i => i.State == PreviewState.CantRead), items.Count(i => i.State == PreviewState.Unexpected));

    // Something for every task: to change, already set and not where expected.
    private void WriteEverything()
    {
        foreach (string root in new[] { "live", "extracted" })
        {
            _tmp.WriteFile(root + @"\a.conf", Conf);
            _tmp.WriteFile(root + @"\b.conf", "{ \"LogLevel\": 0 }");
            _tmp.WriteFile(root + @"\App\NvTelemetry.json", "{\n  \"logSizeLimit\": 10,\n  \"u\": \"prod.otel.kaizen.nvidia.com/v1\"\n}\n");
            _tmp.WriteFile(root + @"\Old\NvTelemetry.json", "{ \"other\": 1 }");
            _tmp.WriteFile(root + @"\App\product-config.json", "{ \"level\": \"debug\" }");
            _tmp.WriteFile(root + @"\www\assets\config\config.json", "{ \"collectorUrl\": \"https://0.0.0.0/x\" }");
            _tmp.WriteFile(root + @"\NvContainerUser.nvi", "<x/>");
            _tmp.WriteFile(root + @"\ShadowPlay.nvi", "<x/>");
            _tmp.WriteFile(root + @"\Display.NvContainer\arguments.txt", "-l\r\n4\r\n");
        }
        _tmp.WriteFile(@"extracted\Display.Driver\nv.inf", "HKR,,LogLevel,%REG_DWORD%,0x00000004\r\n");
        _tmp.WriteFile(@"live\Plugins\aiuser\McpServerPlugin.dll", "MZ");
        _tmp.WriteFile(@"live\other\McpServerPlugin.dll", "MZ");
        _tmp.WriteFile(@"live\McpServer\NvAppMcpServer.exe", "MZ");
        _tmp.WriteFile(@"live\plugins\_NvGSTPlugin.dll", "MZ");
        _tmp.WriteFile(@"live\plugins\_NvTopps.dll", "MZ");

        Set(Service + @"\_NvGSTPlugin", "DisableLoad", 1);
        Set(Service + @"\_NvTopps", "DisableLoad", "1", RegistryValueKind.String); // right number, wrong type
        Set(Local + @"\_NvTopps", "DisableLoad", 0);
        Set(Local + @"\Watchdog", "LogLevel", 3);
        Set(Local + @"\Watchdog\Session", "Parameters", @"-f %ProgramData%\x.log -r -l 3 -p 100", RegistryValueKind.ExpandString);
    }

    // Every file, folder and registry value, with dates.
    private List<string> Snapshot()
    {
        var all = new List<string>();
        foreach (string path in Directory.EnumerateFileSystemEntries(_tmp.Path, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            string content = File.Exists(path) ? Convert.ToHexString(File.ReadAllBytes(path)) : "folder";
            all.Add($"{path}|{File.GetAttributes(path)}|{File.GetCreationTimeUtc(path).Ticks}|{File.GetLastWriteTimeUtc(path).Ticks}|{content}");
        }
        AddKey(_hive, "");
        return all;

        void AddKey(RegistryKey key, string name)
        {
            all.Add(name);
            foreach (string value in key.GetValueNames())
            {
                object? data = key.GetValue(value, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
                all.Add($"{name}|{value}|{key.GetValueKind(value)}|{data}");
            }
            foreach (string sub in key.GetSubKeyNames())
            {
                using var child = key.OpenSubKey(sub)!;
                AddKey(child, name + "\\" + sub);
            }
        }
    }

    [Fact]
    public void Nothing_is_touched()
    {
        WriteEverything();
        var before = Snapshot();

        var preview = Preview(AllTasks);

        Assert.True(preview.Counts.Changed > 0);
        Assert.Equal(before, Snapshot());
        Assert.False(Directory.Exists(_tmp.Combine("data")));
    }

    [Fact]
    public void Broken_history_is_not_set_aside()
    {
        WriteEverything();
        _tmp.WriteFile(@"data\changes.json", "not json");
        var before = Snapshot();

        Assert.True(Preview(AllTasks).Counts.Changed > 0);

        Assert.Equal(before, Snapshot());
        Assert.Null(_ledger.LastSetAside);
    }

    [Theory]
    [InlineData("1")]
    [InlineData("2")]
    [InlineData("3")]
    [InlineData("4")]
    [InlineData("5")]
    [InlineData("6")]
    [InlineData("7")]
    [InlineData("9")]
    [InlineData("10")]
    public void Each_task_does_what_the_preview_said_and_then_it_says_already_set(string id)
    {
        WriteEverything();
        var preview = Preview(id);

        var (counts, changes) = Run(id);

        Assert.Equal(All(counts), All(preview.Counts));
        Assert.Equal(All(counts), Tally(preview.Items));
        Assert.All(preview.Items, i => Assert.Equal(id, i.TaskId));
        AssertSameChanges(preview.Items, changes);

        var again = Preview(id);
        Assert.Equal(0, again.Counts.Changed);
        Assert.Equal(preview.Counts.Unexpected, again.Counts.Unexpected);
        // What got deleted isn't there to be "already set".
        Assert.Equal(preview.Counts.Changed + preview.Counts.AlreadySet - changes.Count(c => c.Kind == ChangeKind.FileDeleted),
            again.Counts.AlreadySet);
    }

    // The ledger says what a run really did.
    private void AssertSameChanges(IReadOnlyList<PreviewItem> items, List<TrackedChange> changes)
    {
        var announced = items.Where(i => i.State == PreviewState.WillChange).ToList();
        Assert.Equal(changes.Select(c => c.TaskId), announced.Select(i => i.TaskId));
        foreach (var (item, change) in announced.Zip(changes))
        {
            if (change.Kind == ChangeKind.RegistryValueSet)
            {
                Assert.Equal((PreviewTarget.Registry, @"HKLM\" + change.RegistrySubKey, change.RegistryValueName),
                    (item.Target, item.Path, item.ValueName));
                Assert.Equal(new PreviewValue(change.PreviousValueData, change.NewValueData), Assert.Single(item.Values));
                Assert.Equal((change.PreviousValueKind, change.NewValueKind), (item.BeforeKind?.ToString(), item.AfterKind?.ToString()));
                using var key = _hive.OpenSubKey(change.RegistrySubKey!)!;
                object now = key.GetValue(item.ValueName, null, RegistryValueOptions.DoNotExpandEnvironmentNames)!;
                Assert.Equal(item.Values[0].After, RegistryValues.Serialize(now, key.GetValueKind(item.ValueName)));
                continue;
            }

            Assert.Equal((PreviewTarget.File, change.TargetPath), (item.Target, item.Path));
            if (change.Kind == ChangeKind.FileDeleted)
            {
                Assert.Equal(new PreviewValue(Path.GetFileName(item.Path), null), Assert.Single(item.Values));
                Assert.False(File.Exists(item.Path));
                continue;
            }
            string before = TextChanges.OneLine(File.ReadAllText(change.BackupPath!));
            string after = TextChanges.OneLine(File.ReadAllText(item.Path));
            Assert.NotEmpty(item.Values);
            Assert.All(item.Values, v =>
            {
                Assert.Contains(v.After!, after, StringComparison.Ordinal);
                if (v.Before != null) Assert.Contains(v.Before, before, StringComparison.Ordinal);
            });
        }
    }

    [Fact]
    public void All_tasks_together_add_up_to_what_the_run_counts()
    {
        WriteEverything();
        var preview = Preview(AllTasks);

        var runs = AllTasks.Select(Run).ToList();

        Assert.Equal(All(preview.Counts), (runs.Sum(r => r.Counts.Changed), runs.Sum(r => r.Counts.AlreadySet),
            runs.Sum(r => r.Counts.Failed), runs.Sum(r => r.Counts.Unexpected)));
        AssertSameChanges(preview.Items, runs.SelectMany(r => r.Changes).ToList());
        // #2 and #10 both change it, and both count.
        Assert.Equal(new[] { "2", "10" }, preview.Items
            .Where(i => i.Path == _tmp.Combine(@"live\App\NvTelemetry.json")).Select(i => i.TaskId));
    }

    [Fact]
    public void Whole_pre_install_run_matches_its_preview()
    {
        WriteEverything();
        var engine = NewEngine();
        var options = Options(TargetScope.PreInstallOnly, AllTasks);
        var preview = engine.Preview(options);

        var summary = engine.Execute(options, Log);

        Assert.Equal(All(summary.Counts), All(preview.Counts));
        Assert.Equal(new[] { "5", "6", "9" }, preview.SkippedTasks);
        Assert.Equal(summary.TasksSkipped, preview.SkippedTasks.Count);
        AssertSameChanges(preview.Items, _ledger.Load().Changes);
        Assert.All(preview.Items, i => Assert.StartsWith(_tmp.Combine("extracted"), i.Path, StringComparison.Ordinal));
        Assert.Equal(0, engine.Preview(options).Counts.Changed);
    }

    [Fact]
    public void Registry_values_come_raw_with_their_kind()
    {
        WriteEverything();

        var items = Preview("6", "9").Items.Where(i => i.Target == PreviewTarget.Registry).ToList();

        PreviewItem One(string key, string name) => Assert.Single(items, i => i.Path == @"HKLM\" + key && i.ValueName == name);
        var parameters = One(Local + @"\Watchdog\Session", "Parameters");
        Assert.Equal(new PreviewValue(@"-f %ProgramData%\x.log -r -l 3 -p 100", @"-f %ProgramData%\x.log -r -l 0 -p 100"), Assert.Single(parameters.Values));
        Assert.Equal((RegistryValueKind.ExpandString, RegistryValueKind.ExpandString), (parameters.BeforeKind, parameters.AfterKind));

        var absent = One(Local + @"\NvcDispCorePlugin", "LogLevel");
        Assert.Equal((PreviewState.WillChange, null, new PreviewValue(null, "0")), (absent.State, absent.BeforeKind, absent.Values[0]));

        var set = One(Service + @"\_NvGSTPlugin", "DisableLoad");
        Assert.Equal((PreviewState.AlreadySet, new PreviewValue("1", "1")), (set.State, set.Values[0]));
    }

    [Theory]
    [InlineData("-r -l 0 -p 1", true)]
    [InlineData("--log=3", false)]
    public void Watchdog_parameters_with_nothing_to_change(string parameters, bool isSet)
    {
        Set(Local + @"\Watchdog\Session", "Parameters", parameters, RegistryValueKind.String);

        var item = Assert.Single(Preview("9").Items, i => i.ValueName == "Parameters");

        Assert.Equal(isSet ? PreviewState.AlreadySet : PreviewState.Unexpected, item.State);
        Assert.Equal(isSet ? new[] { new PreviewValue(parameters, parameters) } : [], item.Values);
        Assert.Equal(All(Run("9").Counts), (2, isSet ? 1 : 0, 0, isSet ? 0 : 1));
    }

    [Fact]
    public void Without_the_NVIDIA_service_the_missing_key_is_unexpected()
    {
        var preview = Preview("6", "9");

        Assert.Equal((0, 0, 0, 2), All(preview.Counts));
        Assert.Equal(new[] { ("6", @"HKLM\" + Service), ("9", @"HKLM\" + Local) }, preview.Items.Select(i => (i.TaskId, i.Path)));
        Assert.All(preview.Items, i => Assert.Equal((PreviewState.Unexpected, null), (i.State, i.ValueName)));
        Assert.Equal(new[] { "9" }, preview.SkippedTasks);
        Assert.Equal((0, 0, 0, 1), All(Run("6").Counts));
        Assert.Equal((0, 0, 0, 1), All(Run("9").Counts));
    }

    [Fact]
    public void Setting_missing_from_every_file_is_one_problem_with_all_the_paths()
    {
        string[] files = { _tmp.WriteFile(@"live\a.conf", "{ }"), _tmp.WriteFile(@"live\b.conf", "{ }") };

        var preview = Preview("1");

        var item = Assert.Single(preview.Items);
        Assert.Equal((PreviewState.Unexpected, 0), (item.State, item.Values.Count));
        Assert.Equal(files, new[] { item.Path }.Concat(item.OtherPaths).Order(StringComparer.Ordinal));
        Assert.Equal(All(Run("1").Counts), All(preview.Counts));
    }

    [Fact]
    public void Already_set_shows_the_current_value()
    {
        _tmp.WriteFile(@"live\a.conf", "{\r\n  \"LogLevel\" : 0,\r\n}");
        _tmp.WriteFile(@"live\product-config.json", "{ \"level\": \"error\" }");
        _tmp.WriteFile(@"live\ShadowPlay.nvi", "<x name=\"LogLevel\" value=\"0\"/>");
        _tmp.WriteFile(@"live\Display.NvContainer\arguments.txt", "-f\r\n-l\r\n0\r\n");
        _tmp.WriteFile(@"extracted\Display.Driver\nv.inf", "HKR,,LogLevel,%REG_DWORD%,0x00000000\r\n");
        _tmp.WriteFile(@"live\NvTelemetry.json", "{ \"logLevel\": 0, \"u\": \"https://0.0.0.0/v1\" }");

        var items = Preview("1", "2", "3", "4", "7", "10").Items;

        Assert.All(items, i => Assert.Equal(PreviewState.AlreadySet, i.State));
        Assert.Equal(new[]
        {
            "\"LogLevel\" : 0", "\"logLevel\": 0", "\"level\": \"error\"", "\"LogLevel\" value=\"0\"", "-l 0",
            "LogLevel,%REG_DWORD%,0x00000000", "0.0.0.0"
        }.Order(StringComparer.Ordinal), items.Select(i => i.Values.Single().After).Order(StringComparer.Ordinal));
        Assert.All(items, i => Assert.Equal(i.Values[0].Before, i.Values[0].After));
    }

    public static TheoryData<byte[]> Encodings => new()
    {
        { new UTF8Encoding(true).GetPreamble() },
        { new UnicodeEncoding(false, true).GetPreamble() },
        { new UnicodeEncoding(true, true).GetPreamble() },
        { [0xE9] } // ANSI e-acute, not valid UTF-8
    };

    [Theory]
    [MemberData(nameof(Encodings))]
    public void Other_encodings_read_the_same(byte[] start)
    {
        Encoding encoding = start switch
        {
            [0xFF, ..] => Encoding.Unicode,
            [0xFE, ..] => Encoding.BigEndianUnicode,
            _ => Encoding.ASCII
        };
        string path = _tmp.WriteFile(@"live\a.conf", "");
        File.WriteAllBytes(path, [.. start, .. encoding.GetBytes("{\r\n  \"LogLevel\": 4\r\n}\r\n")]);

        Assert.Equal(new PreviewValue("\"LogLevel\": 4", "\"LogLevel\": 0"), Assert.Single(Assert.Single(Preview("1").Items).Values));

        Assert.Equal((1, 0, 0, 0), All(Run("1").Counts));
        Assert.Equal([.. start, .. encoding.GetBytes("{\r\n  \"LogLevel\": 0\r\n}\r\n")], File.ReadAllBytes(path));
    }

    [Fact]
    public void Locked_files_cannot_be_read_and_the_rest_goes_on()
    {
        string conf = _tmp.WriteFile(@"live\a.conf", Conf);
        string dll = _tmp.WriteFile(@"live\Plugins\aiuser\McpServerPlugin.dll", "MZ");
        _tmp.WriteFile(@"live\b.conf", Conf);
        using var heldConf = File.Open(conf, FileMode.Open, FileAccess.Read, FileShare.None);
        using var heldDll = File.Open(dll, FileMode.Open, FileAccess.Read, FileShare.None);

        var preview = Preview("1", "5");

        Assert.Equal((1, 0, 2, 0), All(preview.Counts));
        var failed = preview.Items.Where(i => i.State == PreviewState.CantRead).ToList();
        Assert.Equal(new[] { conf, dll }, failed.Select(i => i.Path));
        Assert.All(failed, i => Assert.False(string.IsNullOrEmpty(i.Error)));
        Assert.Equal((1, 0, 1, 0), All(Run("1").Counts));
        Assert.Equal((0, 0, 1, 0), All(Run("5").Counts));
    }

    [Fact]
    public void File_a_service_has_open_for_writing_can_still_be_read()
    {
        string conf = _tmp.WriteFile(@"live\a.conf", Conf);
        using var held = File.Open(conf, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite);

        Assert.Equal((1, 0, 0, 0), All(Preview("1").Counts));
    }

    [Fact]
    public void Task_that_stops_does_not_stop_the_others()
    {
        _tmp.WriteFile(@"live\a.conf", Conf);
        int calls = 0;
        // The first time is for the folders all tasks share, the second is #5 asking for its own.
        _onLiveRoots = () => { if (++calls == 2) throw new IOException("gone"); };

        var preview = Preview("5", "1");

        Assert.Equal((1, 0, 1, 0), All(preview.Counts));
        Assert.Equal(("5", PreviewTarget.Task, PreviewState.CantRead, "", "gone"),
            (preview.Items[0].TaskId, preview.Items[0].Target, preview.Items[0].State, preview.Items[0].Path, preview.Items[0].Error));
        Assert.Equal(("1", PreviewState.WillChange), (preview.Items[1].TaskId, preview.Items[1].State));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Refused_folder_shows_why_and_nothing_else(bool both)
    {
        var scope = both ? TargetScope.Both : TargetScope.PreInstallOnly;
        _tmp.WriteFile(@"live\a.conf", Conf);
        _tmp.WriteFile(@"data\a.conf", Conf);
        var options = new RunOptions { Scope = scope, PreInstallPath = _tmp.Combine("data"), SelectedTasks = Options(scope, "1").SelectedTasks };
        var engine = NewEngine();

        var preview = engine.Preview(options);

        Assert.Equal(engine.WhyPreInstallRefused(_tmp.Combine("data")), preview.PreInstallRefusal);
        Assert.NotNull(preview.PreInstallRefusal);
        Assert.Empty(preview.Items);
        if (!both) Assert.Equal(All(engine.Execute(options, Log).Counts), All(preview.Counts));
        Assert.Equal((0, 0, 1, 0), All(preview.Counts));
    }

    [Fact]
    public void Folder_is_not_checked_when_the_scope_does_not_use_it()
    {
        _tmp.WriteFile(@"live\a.conf", Conf);
        var options = new RunOptions
        {
            Scope = TargetScope.AfterInstallOnly, PreInstallPath = _tmp.Path, SelectedTasks = Options(TargetScope.Both, "1").SelectedTasks
        };

        var preview = NewEngine().Preview(options);

        Assert.Null(preview.PreInstallRefusal);
        Assert.Equal(1, preview.Counts.Changed);
    }

    [Theory]
    [InlineData(0)] // before it starts
    [InlineData(1)] // between tasks
    [InlineData(2)] // in the middle of #5, which must not take it for a failure
    public void Cancelling_stops_it(int when)
    {
        _tmp.WriteFile(@"live\Plugins\aiuser\McpServerPlugin.dll", "MZ");
        using var cancel = new CancellationTokenSource();
        int calls = 0;
        _onLiveRoots = () => { if (++calls == when) cancel.Cancel(); };
        if (when == 0) cancel.Cancel();

        Assert.Throws<OperationCanceledException>(() =>
            NewEngine().Preview(Options(TargetScope.AfterInstallOnly, "5"), cancel.Token));

        Assert.Equal(when, calls);
    }

    [Fact]
    public void Preview_with_other_options_in_the_middle_of_a_run_changes_nothing_about_it()
    {
        WriteEverything();
        var engine = NewEngine();
        var previews = new List<PreviewResult>();

        var summary = engine.Execute(Options(TargetScope.PreInstallOnly, "1", "2", "6"), (_, _) =>
            previews.Add(engine.Preview(Options(TargetScope.AfterInstallOnly, "1", "6"))));

        // A run with the live scope would have done #6, and tracked the files as part of the installed driver.
        Assert.Equal((2, 1, false), (summary.TasksExecuted, summary.TasksSkipped, summary.LiveSystemModified));
        Assert.All(_ledger.Load().Changes, c => Assert.False(c.IsLiveSystem));
        Assert.Equal(summary.Counts.Changed, _ledger.Load().Changes.Count);
        Assert.Equal(new[] { "1", "2", "2" }, _ledger.Load().Changes.Select(c => c.TaskId));

        Assert.True(previews.Count > 3);
        Assert.All(previews, p => Assert.Equal(All(previews[0].Counts), All(p.Counts)));
        Assert.All(previews[0].Items.Where(i => i.Target == PreviewTarget.File), i =>
            Assert.StartsWith(_tmp.Combine("live"), i.Path, StringComparison.Ordinal));
        Assert.False(engine.RunTask6DriverTelemetryPlugins(Log)); // still set to pre-install only
    }

    [Fact]
    public void Plugin_options_come_from_the_preview_itself()
    {
        WriteEverything();
        var tasks = Options(TargetScope.AfterInstallOnly, "6").SelectedTasks;

        int Count(PluginCleanupMode mode, bool stopNvTopps, PreviewTarget target) => NewEngine().Preview(new RunOptions
        {
            Scope = TargetScope.AfterInstallOnly, PluginMode = mode, StopNvTopps = stopNvTopps, SelectedTasks = tasks
        }).Items.Count(i => i.Target == target);

        Assert.Equal((9, 0), (Count(PluginCleanupMode.DisableLoadOnly, true, PreviewTarget.Registry), Count(PluginCleanupMode.DisableLoadOnly, true, PreviewTarget.File)));
        Assert.Equal((0, 2), (Count(PluginCleanupMode.DeleteDllsOnly, true, PreviewTarget.Registry), Count(PluginCleanupMode.DeleteDllsOnly, true, PreviewTarget.File)));
        Assert.Equal((6, 1), (Count(PluginCleanupMode.Both, false, PreviewTarget.Registry), Count(PluginCleanupMode.Both, false, PreviewTarget.File)));
    }
}

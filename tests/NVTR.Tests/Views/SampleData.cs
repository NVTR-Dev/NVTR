// NVTR - Copyright (C) 2026 Exostenza and Brian (indep-arg). Technical information by m_w_h.
// SPDX-License-Identifier: GPL-3.0-only (with additional terms, see NOTICE)
using NvidiaTelemetryReducer;
using NvidiaTelemetryReducer.Views;

namespace NVTR.Tests.Views;

// Made-up PC for drawing the window. Paths and values look like the real ones, nothing is read from anywhere.
internal static class SampleData
{
    private const string App = @"C:\Program Files\NVIDIA Corporation\NVIDIA App\";
    private const string Service = @"HKLM\SYSTEM\CurrentControlSet\Services\NVDisplay.ContainerLocalSystem\";
    private const string Endpoint = "prod.otel.kaizen.nvidia.com";
    private const string Data = @"C:\Users\Someone\AppData\Local\NvidiaTelemetryReducer\";

    public const string Folder = @"D:\Drivers\621.47-desktop-win10-win11-64bit-international-dch-whql";

    public static ShellModel Model(ShellPage page = ShellPage.Basic, bool applied = false, Target target = Target.Installed, string folder = "", bool restart = false)
    {
        var model = new ShellModel
        {
            GraphicsCard = "GeForce RTX 3070",
            Driver = "621.47",
            DriverService = "Running",
            AppService = "Not installed",
            InstalledFolders = "C:\\ProgramData\\NVIDIA Corporation\nC:\\Program Files\\NVIDIA Corporation\nC:\\Windows\\System32\\DriverStore\\FileRepository\\nv_dispi.inf_amd64_c04e95b1b45b2592",
            ExtractedFolders = folder.Length == 0 ? "No installer folder picked" : folder + @"\Display.Driver",
            SettingsFile = Data + "settings.json",
            LogFile = Data + "nvtr.log",
            SessionBackup = Data + @"backups\20261224_223255",
            Page = page,
            Target = target,
            InstallerFolder = folder,
            RestartNeeded = restart
        };
        model.Tasks.Groups = Groups();
        model.Installer.Groups = folder.Length == 0
            ? PreviewRows.WithoutFolder(TaskCatalog.CreateDefaultTasks(), target == Target.Both ? TargetScope.Both : TargetScope.PreInstallOnly, PluginCleanupMode.DisableLoadOnly)
            : target == Target.Both ? [.. Groups()[..^2], Inf(), .. Groups()[^2..]] : [.. Groups().Where(g => g.Id is "1" or "2" or "3" or "4"), Inf(), Groups()[^1]];
        foreach (var entry in Log) model.Log.Add(entry);
        if (applied) Apply(model);
        return model;
    }

    // Everything the main window can look like, for the tests that go over all of it.
    public static (string Name, Func<ShellModel> Make)[] Looks() =>
    [
        ("Basic", () => Model()),
        ("Basic after a run", () => Model(applied: true, restart: true)),
        ("Tasks", () => Model(ShellPage.Tasks)),
        ("Tasks explained", () => Opened(Model(ShellPage.Tasks, target: Target.Both, folder: Folder))),
        ("Tasks after a run", () => Model(ShellPage.Tasks, applied: true, restart: true)),
        ("Tasks without a folder", () => Model(ShellPage.Tasks, target: Target.Extracted)),
        ("Tasks for an installer", () => Model(ShellPage.Tasks, target: Target.Extracted, folder: Folder)),
        ("Tasks for both", () => Model(ShellPage.Tasks, target: Target.Both, folder: Folder)),
        ("Targets", () => Model(ShellPage.Targets)),
        ("Log", () => Model(ShellPage.Log)),
        ("Settings", () => Model(ShellPage.Settings))
    ];

    private static ShellModel Opened(ShellModel model)
    {
        foreach (var task in model.List.Groups) task.IsOpen = true;
        return model;
    }

    // Inside the window, at its usual size and at its smallest. Tall is for seeing a whole page without scrolling.
    public const double Width = 1140, Height = 712, SmallWidth = 1060, SmallHeight = 640, Tall = 1900;

    // The real window fills these in.
    public static void FillSettings(SettingsView page)
    {
        if (page.ThemeChoices.Children.Count > 0) return;
        SettingsView.Choices(page.ThemeChoices, [("Same as Windows", 0), ("Dark", 1), ("Light", 2), ("Onyx", 3)], () => 0, _ => { }, _ => true);
        SettingsView.Choices(page.TextSizeChoices, Theme.TextSizes.Select(s => ($"{s}%", s)), () => 100, _ => { }, _ => true);
    }

    public static void Apply(ShellModel model)
    {
        foreach (var row in model.Tasks.Rows.Where(r => r.WillChange).ToList()) row.State = RowState.Changed;
        model.Tasks.AfterRun = true;
        model.UndoCount = 11;
        model.LastRun = "Today, 10:33 p. m.";
        model.RunText = "Last run at 10:33 p. m.";
        model.RestorePointAt = "10:33 p. m.";
        model.Status = "11 changed, 1 already set, 0 failed";
    }

    public static (string Name, Func<System.Windows.Window> Make)[] Windows() =>
    [
        ("guide", () => new UserGuideWindow()),
        ("report", () => new IssueReportWindow(null!, TargetScope.AfterInstallOnly, "", PluginCleanupMode.DisableLoadOnly, "")),
        ("question", () => new AskWindow("Files or registry values changed.\n\nRestart the NVIDIA services now?", "Restart NVIDIA services",
            System.Windows.MessageBoxButton.YesNo, System.Windows.MessageBoxImage.Question)),
        ("warning", () => new AskWindow("The restore point wasn't created.\n\nRun anyway without one?", "No restore point",
            System.Windows.MessageBoxButton.YesNo, System.Windows.MessageBoxImage.Warning))
    ];

    private static readonly LogEntry[] Log =
    [
        new("14:32:05", "Session started", LogSeverity.Header),
        new("14:32:06", "[CONF] Updated: " + App + "messagebus.conf", LogSeverity.Success),
        new("14:32:06", "Summary: 1 .CONF file(s) updated, 0 already set, 0 failed.", LogSeverity.Info),
        new("14:32:07", "[WARN] _NvTopps is still stopped from an earlier run.", LogSeverity.Warning),
        new("14:32:08", "[ERROR] Access denied.", LogSeverity.Error)
    ];

    public static List<TaskGroup> Groups() =>
    [
        Group("1",
            Row("messagebus.conf", "\"LogLevel\": 4", "\"LogLevel\": 0", App + "messagebus.conf")),
        Group("2",
            Row("product-config.json", "\"level\": \"debug\"", "\"level\": \"error\"", App + "product-config.json"),
            Row("NvTelemetry.json", "Not set", "\"logLevel\": 0", App + "NvTelemetry.json")),
        Group("3",
            Row("ShadowPlay.nvi", "value=\"3\"", "value=\"0\"", App + "ShadowPlay.nvi")),
        Group("4",
            Row("arguments.txt", "-l 3", "-l 0", @"C:\Windows\System32\DriverStore\FileRepository\nv_dispi.inf_amd64\Display.NvContainer\arguments.txt")),
        Off(Group("5",
            Row("McpServerPlugin.dll", "Installed", "Deleted", App + @"Plugins\aiuser\McpServerPlugin.dll"),
            Row("NvAppMcpServer.exe", "Installed", "Deleted", App + @"McpServer\NvAppMcpServer.exe"))),
        Group("6",
            Row("_NvGSTPlugin", "Loads", "Doesn't load", Service + "_NvGSTPlugin"),
            Row("_DisplayDriverRAS", "Loads", "Doesn't load", Service + "_DisplayDriverRAS"),
            new ChangeRow
            {
                Name = "_NvTopps", Before = "Loads", After = "Doesn't load", FullPath = Service + "_NvTopps",
                CanBeKept = true, Note = "Automatic Tuning might not work"
            }).WithModes(PreviewRows.PluginModes, 0),
        Group("9",
            Row("NvcDispCorePlugin", "LogLevel = 3", "LogLevel = 0", Service + @"Parameters\LocalSystem\NvcDispCorePlugin"),
            Row(@"Watchdog\Session", "-r -l 0 -p", "-r -l 0 -p", Service + @"Parameters\LocalSystem\Watchdog\Session", RowState.AlreadySet)),
        Group("10",
            Row("NvTelemetry.json", Endpoint, "0.0.0.0", App + "NvTelemetry.json"),
            Row("config.json", Endpoint, "0.0.0.0", App + @"www\assets\config\config.json"))
    ];

    private static TaskGroup Inf() => Group("7",
        Row("nv_dispi.inf", "LogLevel = 3", "LogLevel = 0", Folder + @"\Display.Driver\nv_dispi.inf"));

    // With the app's own texts, so the tests measure what people see.
    private static TaskGroup Group(string id, params ChangeRow[] rows)
    {
        var task = TaskCatalog.CreateDefaultTasks().First(t => t.Id == id);
        task.Enabled = true;
        return PreviewRows.Group(PreviewRows.Tasks.First(t => t.Id == id), task).Add(rows);
    }

    private static TaskGroup Off(TaskGroup group)
    {
        group.IsOn = false;
        return group;
    }

    private static ChangeRow Row(string name, string before, string after, string path, RowState state = RowState.WillChange) =>
        new() { Name = name, Before = before, After = after, FullPath = path, Details = path, State = state };
}

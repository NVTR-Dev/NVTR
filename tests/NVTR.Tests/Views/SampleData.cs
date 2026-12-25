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

    public static ShellModel Model(ShellPage page = ShellPage.Basic, bool applied = false)
    {
        var model = new ShellModel
        {
            GraphicsCard = "GeForce RTX 3070",
            Driver = "621.47",
            Services = "Running",
            Page = page
        };
        model.Tasks.Groups = Groups();
        foreach (var entry in Log) model.Log.Add(entry);
        if (applied) Apply(model);
        return model;
    }

    public static void Apply(ShellModel model)
    {
        foreach (var row in model.Tasks.Rows.Where(r => r.WillChange).ToList()) row.State = RowState.Changed;
        model.Tasks.AfterRun = true;
        model.UndoCount = 11;
        model.LastRun = "Just now";
        model.Status = "11 changed, 1 already set, 0 failed";
    }

    public static (string Name, Func<System.Windows.Window> Make)[] Windows() =>
    [
        ("about", () => new AboutWindow()),
        ("guide", () => new UserGuideWindow()),
        ("report", () => new IssueReportWindow(null!, TargetScope.AfterInstallOnly, "", PluginCleanupMode.DisableLoadOnly, "")),
        ("folders", () => new FoldersWindow(
        [
            new("Installed driver and NVIDIA App", [App.TrimEnd('\\'), @"C:\Windows\System32\DriverStore\FileRepository\nv_dispi.inf_amd64"], ""),
            new("Extracted installer", [], "No folder picked."),
            new("Settings", [@"C:\Users\Someone\AppData\Local\NvidiaTelemetryReducer\settings.json"], "")
        ], () => { }, () => { })),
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
        new TaskGroup
        {
            Id = "6", Title = Band("6").Title, Description = Band("6").Description,
            Modes = ["Don't load them", "Delete their files", "Do both"]
        }.Add(
            Row("_NvGSTPlugin", "Loads", "Doesn't load", Service + "_NvGSTPlugin"),
            Row("_DisplayDriverRAS", "Loads", "Doesn't load", Service + "_DisplayDriverRAS"),
            new ChangeRow
            {
                Name = "_NvTopps", Before = "Loads", After = "Doesn't load", FullPath = Service + "_NvTopps",
                HasOwnCheck = true, Note = "Automatic Tuning might not work"
            }),
        Group("9",
            Row("NvcDispCorePlugin", "LogLevel = 3", "LogLevel = 0", Service + @"Parameters\LocalSystem\NvcDispCorePlugin"),
            Row(@"Watchdog\Session", "-r -l 0 -p", "-r -l 0 -p", Service + @"Parameters\LocalSystem\Watchdog\Session", RowState.AlreadySet)),
        Group("10",
            Row("NvTelemetry.json", Endpoint, "0.0.0.0", App + "NvTelemetry.json"),
            Row("config.json", Endpoint, "0.0.0.0", App + @"www\assets\config\config.json")),
        Off(Group("5",
            Row("McpServerPlugin.dll", "Installed", "Deleted", App + @"Plugins\aiuser\McpServerPlugin.dll"),
            Row("NvAppMcpServer.exe", "Installed", "Deleted", App + @"McpServer\NvAppMcpServer.exe")))
    ];

    // With the app's own names, so the tests measure what people see.
    private static (string Id, string Title, string Description) Band(string id) => PreviewRows.Bands.First(b => b.Id == id);

    private static TaskGroup Group(string id, params ChangeRow[] rows) =>
        new TaskGroup { Id = id, Title = Band(id).Title, Description = Band(id).Description }.Add(rows);

    private static TaskGroup Off(TaskGroup group)
    {
        group.IsOn = false;
        return group;
    }

    private static ChangeRow Row(string name, string before, string after, string path, RowState state = RowState.WillChange) =>
        new() { Name = name, Before = before, After = after, FullPath = path, State = state };
}

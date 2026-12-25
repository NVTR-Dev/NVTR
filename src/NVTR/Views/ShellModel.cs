// NVTR - Copyright (C) 2026 Exostenza and Brian (indep-arg). Technical information by m_w_h.
// SPDX-License-Identifier: GPL-3.0-only (with additional terms, see NOTICE)
using System.Collections.ObjectModel;
using System.Globalization;

namespace NvidiaTelemetryReducer.Views
{
    internal enum ShellPage
    {
        Basic,
        Tasks,
        Targets,
        Log,
        Settings
    }

    // What the tasks change.
    internal enum Target
    {
        Installed,
        Extracted,
        Both
    }

    // Everything the window shows. It knows nothing about files, services or the registry: MainWindow fills it in
    // and listens to the commands, so the window can be drawn in a test without touching the PC.
    internal sealed class ShellModel : Observable
    {
        private static readonly string[] FileTasks = ["1", "2", "3", "4"];

        public const string NotFound = "Not found";

        private ShellPage _page;
        private bool _busy;
        private bool _restorePointFirst = true;
        private int _undoCount;
        private string _status = "Nothing changed yet";
        private string _graphicsCard = "";
        private string _driver = "";
        private string _driverService = "";
        private string _appService = "";
        private string _lastRun = "Never";
        private string _runText = "Not run yet this session";
        private string _restorePointAt = "";
        private bool _restartNeeded;
        private string _installerFolder = "";
        private string _installedFolders = "";
        private string _extractedFolders = "";
        private Target _target;

        public ShellModel()
        {
            Primary = new Command(() => PrimaryPressed?.Invoke(Page));
            Undo = new Command(() => UndoPressed?.Invoke());
            SeeTasks = new Command(() => Page = ShellPage.Tasks);
            RestartServices = new Command(() => RestartPressed?.Invoke());
            MakeRestorePoint = new Command(() => RestorePointPressed?.Invoke());
            OpenProtection = new Command(() => ProtectionPressed?.Invoke());
            Tasks.Changed += Refresh;
            Recommended.Changed += Refresh;
            Installer.Changed += Refresh;
            Refresh();
        }

        public event Action<ShellPage>? PrimaryPressed;
        public event Action? UndoPressed;
        public event Action? RestartPressed;
        public event Action? RestorePointPressed;
        public event Action? ProtectionPressed;

        public TaskListModel Tasks { get; } = new();
        public TaskListModel Installer { get; } = new();

        // What Basic Mode would do. Empty when Tasks already has the same rows, which is unless the plugins get deleted.
        public TaskListModel Recommended { get; } = new();

        public ObservableCollection<LogEntry> Log { get; } = [];

        public Command Primary { get; }
        public Command Undo { get; }
        public Command SeeTasks { get; }
        public Command RestartServices { get; }
        public Command MakeRestorePoint { get; }
        public Command OpenProtection { get; }

        public ShellPage Page
        {
            get => _page;
            set
            {
                if (Set(ref _page, value)) Refresh();
            }
        }

        public bool Busy
        {
            get => _busy;
            set
            {
                if (!Set(ref _busy, value)) return;
                Tasks.CanEdit = !value;
                Installer.CanEdit = !value;
                Refresh();
            }
        }

        public int UndoCount
        {
            get => _undoCount;
            set
            {
                if (Set(ref _undoCount, value)) Refresh();
            }
        }

        public bool RestorePointFirst { get => _restorePointFirst; set => Set(ref _restorePointFirst, value); }
        public string Status { get => _status; set => Set(ref _status, value); }
        public string DriverService { get => _driverService; set => Set(ref _driverService, value); }
        public string AppService { get => _appService; set => Set(ref _appService, value); }
        public string LastRun { get => _lastRun; set => Set(ref _lastRun, value); }
        public string RunText { get => _runText; set => Set(ref _runText, value); }
        public string GraphicsCard { get => _graphicsCard; set => SetPc(ref _graphicsCard, value); }
        public string Driver { get => _driver; set => SetPc(ref _driver, value); }
        public string InstalledFolders { get => _installedFolders; set => Set(ref _installedFolders, value); }
        public string ExtractedFolders { get => _extractedFolders; set => Set(ref _extractedFolders, value); }
        public string SettingsFile { get; init; } = "";
        public string LogFile { get; init; } = "";
        public string SessionBackup { get; init; } = "";
        public bool IsAdmin { get; init; } = true;

        private void SetPc(ref string field, string value)
        {
            if (Set(ref field, value)) Raise(nameof(PcText));
        }

        // When the last one was made in this session.
        public string RestorePointAt
        {
            get => _restorePointAt;
            set
            {
                if (Set(ref _restorePointAt, value)) Raise(nameof(RestorePointText));
            }
        }

        public string RestorePointText => RestorePointAt.Length > 0 ? $"Restore point made at {RestorePointAt}" : "No restore point made this session yet";

        // Something changed and NVIDIA's services are still running with what they read before.
        public bool RestartNeeded
        {
            get => _restartNeeded;
            set
            {
                if (Set(ref _restartNeeded, value)) Refresh();
            }
        }

        public Target Target
        {
            get => _target;
            set
            {
                if (Set(ref _target, value)) Refresh();
            }
        }

        public bool IsInstalled { get => Target == Target.Installed; set => Pick(value, Target.Installed); }
        public bool IsExtracted { get => Target == Target.Extracted; set => Pick(value, Target.Extracted); }
        public bool IsBoth { get => Target == Target.Both; set => Pick(value, Target.Both); }

        private void Pick(bool yes, Target target)
        {
            if (yes) Target = target;
        }

        public string InstallerFolder
        {
            get => _installerFolder;
            set
            {
                if (Set(ref _installerFolder, value)) Refresh();
            }
        }

        public bool HasInstallerFolder => InstallerFolder.Length > 0;
        public bool CanEdit => !Busy;
        public bool UsesFolder => Target != Target.Installed;
        public TaskListModel List => UsesFolder ? Installer : Tasks;

        // A restore point doesn't cover an extracted folder. After a run, what's left to do goes in its place.
        public bool AskForRestorePoint => !RestartNeeded && (Page == ShellPage.Basic || Target != Target.Extracted);

        public string PageTitle => Page switch
        {
            ShellPage.Basic => "Basic Mode",
            ShellPage.Tasks => "Tasks",
            ShellPage.Targets => "Targets & Services",
            ShellPage.Log => "Activity Log",
            _ => "Settings & About"
        };

        public string PageText => Page switch
        {
            ShellPage.Basic => "Safe defaults in one click",
            ShellPage.Tasks => List.Groups.Count > 0 ? $"{List.Groups.Count(g => g.IsOn)} of {List.Groups.Count} tasks on" : "Checking...",
            ShellPage.Targets => "What NVTR found on this PC",
            ShellPage.Log => "Clear doesn't touch nvtr.log",
            _ => "Settings save on their own. Reset doesn't undo changes."
        };

        // Empty until it's been looked up.
        public string PcText => string.Join(", ", new[] { GraphicsCard, Driver.Length == 0 ? "" : Driver == NotFound ? "no driver found" : $"driver {Driver}" }.Where(s => s.Length > 0 && s != NotFound));

        public string PrimaryText { get; private set; } = "";

        private IReadOnlyList<TaskGroup> BasicGroups => Recommended.Groups.Count > 0 ? Recommended.Groups : Tasks.Groups;

        // Basic Mode is the recommended tasks, whatever is ticked in Tasks.
        private IEnumerable<ChangeRow> BasicRows(params string[] ids) =>
            BasicGroups.Where(g => ids.Length == 0
                    ? TaskCatalog.GetDefaultTaskEnabledMap().GetValueOrDefault(g.Id)
                    : ids.Contains(g.Id))
                .SelectMany(g => g.Rows)
                .Where(r => r.IsOn);

        private static int Pending(IEnumerable<ChangeRow> rows) =>
            rows.Where(r => r.State == RowState.WillChange).Sum(r => r.Values);

        private static bool CanBeTried(IEnumerable<ChangeRow> rows) =>
            Pending(rows) > 0 || rows.Any(r => r.State is RowState.CantRead or RowState.Failed);

        // Finding nothing at all isn't the same as having nothing left to do.
        private static bool AllSet(List<ChangeRow> rows) =>
            rows.Count > 0 && rows.TrueForAll(r => r.State is RowState.Changed or RowState.AlreadySet);

        public bool BasicDone => !Tasks.Checking && AllSet([.. BasicRows()]);

        public string FilesResult => ResultText(FileTasks);
        public string PluginsResult => ResultText("6");
        public string RegistryResult => ResultText("9");
        public string EndpointResult => ResultText("10");

        private string ResultText(params string[] ids)
        {
            if (Tasks.Checking || Tasks.Groups.Count == 0) return "Checking...";
            var rows = BasicRows(ids).ToList();
            if (Pending(rows) is > 0 and var n) return $"{n.ToString(CultureInfo.CurrentCulture)} to change";
            return rows.Count == 0 ? "Not found" : AllSet(rows) ? "Done" : "See Tasks";
        }

        // The same question as in Tasks, for the lists that are there.
        public bool UsesAutomaticTuning
        {
            get => NvTopps is { IsOn: false };
            set
            {
                foreach (var row in Tasks.Rows.Concat(Recommended.Rows).Where(r => r.CanBeKept)) row.IsOn = !value;
                Raise();
            }
        }

        private ChangeRow? NvTopps => BasicGroups.SelectMany(g => g.Rows).FirstOrDefault(r => r.CanBeKept);

        // Turning it on doesn't start a plugin that's already stopped, only undo does.
        public bool CanChangeTuning => !Busy && NvTopps is { State: not (RowState.Changed or RowState.AlreadySet) };

        public string UndoText => $"Undo All Changes ({UndoCount.ToString(CultureInfo.CurrentCulture)})";

        public string UndoHelp => $"Puts back the {Count(UndoCount, "change")} NVTR recorded, newest first. " +
            "Anything that changed since NVTR wrote it (new driver, manual edit) is skipped, not overwritten.";

        // What you get and what you lose either way. Which one is worth it is up to whoever uses the PC.
        public string TuningText => NvTopps is { State: RowState.Changed or RowState.AlreadySet }
            ? "_NvTopps is stopped, so Automatic Tuning might not work. To change this, undo all changes first."
            : "Unchecked, Automatic Tuning might not work. Checked, _NvTopps and its telemetry keep loading.";

        public static string Count(int n, string what) =>
            $"{n.ToString(CultureInfo.CurrentCulture)} {what}{(n == 1 ? "" : "s")}";

        private void Refresh()
        {
            bool ready;
            if (Busy)
            {
                (PrimaryText, ready) = ("Working...", false);
            }
            else if (Page == ShellPage.Basic)
            {
                ready = !Tasks.Checking && CanBeTried([.. BasicRows()]);
                PrimaryText = Tasks.Checking ? "Checking..." : ready ? "Enable Basic Settings" : BasicDone ? "Already enabled" : "Nothing to apply";
            }
            else if (UsesFolder && !HasInstallerFolder)
            {
                (PrimaryText, ready) = ("Pick a folder first", false);
            }
            else if (List.Checking)
            {
                (PrimaryText, ready) = ("Checking...", false);
            }
            else
            {
                int n = List.PendingValues;
                ready = n > 0 || List.HasUnread;
                PrimaryText = n > 0 ? $"Apply {Count(n, "Change")}" : ready ? "Try Again" : "Nothing to apply";
            }

            Primary.Enabled = ready;
            Undo.Enabled = !Busy && UndoCount > 0;
            RestartServices.Enabled = MakeRestorePoint.Enabled = !Busy;
            Raise();
        }
    }
}

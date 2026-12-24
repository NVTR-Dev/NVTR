// NVTR - Copyright (C) 2026 Exostenza and Brian (indep-arg). Technical information by m_w_h.
// SPDX-License-Identifier: GPL-3.0-only (with additional terms, see NOTICE)
using System.Globalization;

namespace NvidiaTelemetryReducer.Ui
{
    internal enum ShellPage
    {
        Basic,
        Tasks,
        Installer
    }

    // Everything the window shows. It knows nothing about files, services or the registry: MainWindow fills it in
    // and listens to the commands, so the window can be drawn in a test without touching the PC.
    internal sealed class ShellModel : Observable
    {
        private static readonly string[] LoggingTasks = ["1", "2", "3", "4", "9"];

        private ShellPage _page;
        private bool _busy;
        private bool _restorePointFirst = true;
        private int _undoCount;
        private string _status = "Nothing changed yet";
        private string _graphicsCard = "";
        private string _driver = "";
        private string _services = "";
        private string _lastRun = "Never";
        private string _installerFolder = "";
        private bool _alsoInstalled;

        public ShellModel()
        {
            Primary = new Command(() => PrimaryPressed?.Invoke(Page));
            Undo = new Command(() => UndoPressed?.Invoke());
            SeeTasks = new Command(() => Page = ShellPage.Tasks);
            Tasks.Changed += Refresh;
            Installer.Changed += Refresh;
            Refresh();
        }

        public event Action<ShellPage>? PrimaryPressed;
        public event Action? UndoPressed;

        public TaskListModel Tasks { get; } = new();
        public TaskListModel Installer { get; } = new();

        public Command Primary { get; }
        public Command Undo { get; }
        public Command SeeTasks { get; }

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
        public string Services { get => _services; set => Set(ref _services, value); }
        public string LastRun { get => _lastRun; set => Set(ref _lastRun, value); }
        public bool AlsoInstalled { get => _alsoInstalled; set => Set(ref _alsoInstalled, value); }

        public string GraphicsCard
        {
            get => _graphicsCard;
            set
            {
                if (Set(ref _graphicsCard, value)) Raise(nameof(PcText));
            }
        }

        public string Driver
        {
            get => _driver;
            set
            {
                if (Set(ref _driver, value)) Raise(nameof(PcText));
            }
        }

        public string InstallerFolder
        {
            get => _installerFolder;
            set
            {
                if (Set(ref _installerFolder, value)) Refresh();
            }
        }

        public string PcText => $"{GraphicsCard}, driver {Driver}";
        public bool HasInstallerFolder => InstallerFolder.Length > 0;
        public bool CanEdit => !Busy;
        public string SelectedPath => (Page == ShellPage.Installer ? Installer : Tasks).SelectedPath;
        public bool ShowPath => Page == ShellPage.Tasks || (Page == ShellPage.Installer && HasInstallerFolder);

        public string PrimaryText { get; private set; } = "";

        // Basic Mode is the recommended tasks, whatever is ticked in Tasks.
        private IEnumerable<ChangeRow> BasicRows(params string[] ids) =>
            Tasks.Groups.Where(g => ids.Length == 0
                    ? TaskCatalog.GetDefaultTaskEnabledMap().GetValueOrDefault(g.Id)
                    : ids.Contains(g.Id))
                .SelectMany(g => g.Rows)
                .Where(r => r.IsOn);

        private static int Pending(IEnumerable<ChangeRow> rows) =>
            rows.Where(r => r.State == RowState.WillChange).Sum(r => r.Values);

        public bool BasicDone => Tasks.Groups.Count > 0 && !Tasks.Checking && Pending(BasicRows()) == 0 &&
            !BasicRows().Any(r => r.State is RowState.CantRead or RowState.Failed);

        public string BasicTitle => BasicDone
            ? "NVIDIA's logging and telemetry are turned down"
            : "Turn down NVIDIA's logging and telemetry";

        public string BasicText => BasicDone && UndoCount > 0
            ? "Run NVTR again after updating the driver or NVIDIA App. You can undo everything from here."
            : "Uses the recommended settings. It doesn't delete anything, and you can undo it.";

        public string LoggingResult => ResultText(LoggingTasks);
        public string PluginsResult => ResultText("6");
        public string ReportsResult => ResultText("10");

        private string ResultText(params string[] ids)
        {
            if (Tasks.Checking || Tasks.Groups.Count == 0) return "Checking...";
            int n = Pending(BasicRows(ids));
            if (n > 0) return Count(n, "change");
            return BasicRows(ids).Any(r => r.State is RowState.CantRead or RowState.Failed) ? "See Tasks" : "Done";
        }

        // The same thing as the _NvTopps checkbox in Tasks, asked the way people think about it.
        public bool UsesAutomaticTuning
        {
            get => NvTopps is { IsOn: false };
            set
            {
                if (NvTopps is { } row) row.IsOn = !value;
                Raise();
            }
        }

        private ChangeRow? NvTopps => Tasks.Rows.FirstOrDefault(r => r.HasOwnCheck);

        // Turning it on doesn't start a plugin that's already stopped, only undo does.
        public bool CanChangeTuning => !Busy && NvTopps is { State: not (RowState.Changed or RowState.AlreadySet) };

        public string TuningText => NvTopps is { State: RowState.Changed or RowState.AlreadySet }
            ? "To change this, undo all changes first."
            : "NVTR leaves _NvTopps on, because Automatic Tuning doesn't load without it.";

        public static string Count(int n, string what) =>
            $"{n.ToString(CultureInfo.CurrentCulture)} {what}{(n == 1 ? "" : "s")}";

        private void Refresh()
        {
            bool ready;
            if (Busy)
            {
                (PrimaryText, ready) = ("Working...", false);
            }
            else if (Page == ShellPage.Installer && !HasInstallerFolder)
            {
                (PrimaryText, ready) = ("Pick a folder first", false);
            }
            else if ((Page == ShellPage.Installer ? Installer : Tasks).Checking)
            {
                (PrimaryText, ready) = ("Checking...", false);
            }
            else if (Page == ShellPage.Basic)
            {
                ready = !BasicDone;
                PrimaryText = ready ? "Enable Basic Settings" : "Already enabled";
            }
            else
            {
                var list = Page == ShellPage.Installer ? Installer : Tasks;
                int n = list.PendingValues;
                ready = n > 0 || list.HasUnread;
                PrimaryText = n > 0 ? $"Apply {Count(n, "Change")}" : ready ? "Try Again" : "Nothing to apply";
            }

            Primary.Enabled = ready;
            Undo.Enabled = !Busy && UndoCount > 0;
            Raise();
        }
    }
}

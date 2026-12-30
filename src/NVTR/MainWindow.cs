// NVTR - Copyright (C) 2026 Exostenza and Brian (indep-arg). Technical information by m_w_h.
// SPDX-License-Identifier: GPL-3.0-only (with additional terms, see NOTICE)
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using NvidiaTelemetryReducer.Views;

namespace NvidiaTelemetryReducer
{
    // Joins the window with the engine. What runs and what it asks is in MainWindow.Actions.cs.
    internal sealed partial class MainWindow : ThemedWindow
    {
        private readonly TelemetryEngine _engine = new();
        private readonly ShellModel _model;
        private readonly ShellView _view;

        private string _preInstallPath;
        private PluginCleanupMode _pluginMode;
        private bool _stopNvTopps;
        private bool _isBusy;
        private bool _restorePointCreated;
        private bool _following = true;
        private bool _launched;
        private readonly bool _checkOldHistory;
        private readonly string? _lastVersion;
        private string? _lastDriver;
        private int _lastCheck;
        private ThemeChoice _theme;
        private int _textSize;

        private static readonly Size Least = new(1076, 679);
        private static readonly string[] Services = ["NVDisplay.ContainerLocalSystem", "NvContainerLocalSystem"];

        // Set by App when the startup diagnostics found changes.json damaged and parked it.
        internal string? StartupLedgerSetAside { get; set; }

        public MainWindow(string? initialPreInstallPath)
        {
            _model = new ShellModel
            {
                IsAdmin = Elevation.IsAdmin(),
                SettingsFile = SettingsStore.GetSettingsFilePath(),
                LogFile = LogFile.GetDefaultLogFilePath(),
                SessionBackup = _engine.SessionBackup
            };
            Title = $"{AppInfo.AppName} {AppInfo.AppVersion}";
            WindowStartupLocation = WindowStartupLocation.CenterScreen;

            var saved = SettingsStore.LoadSettings(out bool existedOnDisk, out string? loadWarning);
            (_theme, _textSize) = (Theme.ParseChoice(saved.Theme), saved.TextSize);
            // It may have been picked on a bigger screen.
            Theme.Pick(_theme, BiggestThatFits(Least, _textSize, SystemParameters.WorkArea.Size));
            // 1140x712 inside, plus what Windows adds around.
            SetSize(1156, 751, Least.Width, Least.Height);

            _lastVersion = existedOnDisk ? saved.LastAppVersion : null;
            // Settings that couldn't be read don't say which version it was, and saving now would replace them.
            _checkOldHistory = string.IsNullOrWhiteSpace(loadWarning) && CleanStart.ShouldCheck(_lastVersion, AppInfo.AppVersion);
            _engine.ApplyTaskStates(saved.TaskEnabledStates);
            _pluginMode = saved.PluginMode;
            _stopNvTopps = !saved.KeepNvTopps;
            _lastDriver = saved.LastDriver;
            _preInstallPath = Clean(saved.PreInstallPath);
            _model.RestorePointFirst = saved.RestorePointFirst;

            bool fromArgument = !string.IsNullOrWhiteSpace(initialPreInstallPath) && Directory.Exists(initialPreInstallPath);
            if (fromArgument) _preInstallPath = Path.GetFullPath(initialPreInstallPath!);
            if (Directory.Exists(_preInstallPath)) _model.InstallerFolder = _preInstallPath;
            // Without the folder there's nothing to do there, so it opens like the first time.
            if (fromArgument || (saved.Scope != TargetScope.AfterInstallOnly && _model.HasInstallerFolder))
            {
                _model.Target = saved.Scope == TargetScope.Both && !fromArgument ? Target.Both : Target.Extracted;
                _model.Page = ShellPage.Tasks;
            }

            _view = new ShellView(_model);
            Content = _view;
            ConnectModel();
            ConnectButtons();

            if (!string.IsNullOrWhiteSpace(loadWarning))
            {
                AppendLog($"[WARN] {loadWarning}", LogSeverity.Warning);
            }
            else if (existedOnDisk)
            {
                AppendLog($"Loaded saved settings from {SettingsStore.GetSettingsFilePath()} (Scope: {CurrentScope}, Task #6 Mode: {_pluginMode}).", LogSeverity.Info);
            }
            else
            {
                AppendLog($"Initialized default settings ({AppInfo.AppVersion}; Task #6 Default: ON, DisableLoadOnly).", LogSeverity.Info);
            }

            MigrateLegacyBackups();
            ShowLastRun();
            UpdateUndoButton();
            _model.Tasks.Checking = true;
        }

        protected override string TitleBarColor => "Ui.Side";

        // What Tasks changes. Basic Mode is always for what's installed.
        private TargetScope CurrentScope => _model.HasInstallerFolder ? FolderScope : TargetScope.AfterInstallOnly;

        private TargetScope FolderScope => _model.Target switch
        {
            Target.Extracted => TargetScope.PreInstallOnly,
            Target.Both => TargetScope.Both,
            _ => TargetScope.AfterInstallOnly
        };

        private static string Clean(string? path) => (path ?? "").Trim().Trim('"');

        private void ConnectModel()
        {
            _model.PrimaryPressed += OnPrimary;
            _model.UndoPressed += UndoAll;
            _model.RestartPressed += async () =>
            {
                if (!_isBusy) await RestartServicesAsync();
            };
            _model.RestorePointPressed += async () =>
            {
                if (!_isBusy) await CreateRestorePointAsync();
            };
            _model.ProtectionPressed += OpenSystemProtection;
            _model.Tasks.Changed += () => Follow(_model.Tasks);
            _model.Installer.Changed += () => Follow(_model.Installer);
            _model.Recommended.Changed += () => Follow(_model.Recommended);
            _model.PropertyChanged += OnModelChanged;
            _view.TasksPage.PickFolder += PickInstallerFolder;
            _view.TasksPage.FolderTyped += path => _ = UseInstallerFolderAsync(path);
            _view.TasksPage.DefaultsPressed += UseDefaultTasks;
        }

        private Target _targetShown;
        private bool _restorePointFirstShown;

        private void OnModelChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (_model.RestorePointFirst != _restorePointFirstShown)
            {
                _restorePointFirstShown = _model.RestorePointFirst;
                SaveSettings();
            }
            if (_model.Target != _targetShown)
            {
                _targetShown = _model.Target;
                SaveSettings();
                if (!_isBusy) _ = CheckAsync();
            }
        }

        private void ConnectButtons()
        {
            (_targetShown, _restorePointFirstShown) = (_model.Target, _model.RestorePointFirst);
            _view.GuideButton.Click += (_, _) => new UserGuideWindow { Owner = this }.ShowDialog();
            _view.IssueButton.Click += (_, _) => ReportIssue();
            _view.GitHubButton.Click += (_, _) => Open(AppInfo.GitHubUrl);
            _view.ThreadButton.Click += (_, _) => Open(AppInfo.Guru3DUrl);
            _view.DataButton.Click += (_, _) => OpenData();
            _view.BackupsButton.Click += (_, _) => OpenBackups();
            _view.SourceButton.Click += (_, _) => Open(AppInfo.SourceCreditUrl);
            _view.CoffeeButton.Click += (_, _) => Open(AppInfo.SupportUrl);
            _view.SettingsPage.LinkPressed += Open;
            _view.ResetButton.Click += (_, _) => ResetEverything();
            _view.CheckButton.Click += async (_, _) =>
            {
                if (_isBusy) return;
                await CheckAsync();
                _model.Status = "Checked again";
            };
            _view.LogFileButton.Click += (_, _) => OpenLogFile();
            _view.LogClearButton.Click += (_, _) =>
            {
                _model.Log.Clear();
                _model.Status = "Cleared here, not in nvtr.log";
            };
            _view.LogCopyButton.Click += (_, _) => CopyLog();
            ConnectLook();
        }

        private Action _showLook = () => { };

        private void ConnectLook()
        {
            var page = _view.SettingsPage;
            var themes = SettingsView.Choices(page.ThemeChoices,
                [("Same as Windows", ThemeChoice.Windows), ("Dark", ThemeChoice.Dark), ("Light", ThemeChoice.Light), ("Onyx", ThemeChoice.Onyx)],
                () => _theme, choice => PickLook(choice, _textSize), _ => true);
            var sizes = SettingsView.Choices(page.TextSizeChoices, Theme.TextSizes.Select(s => ($"{s}%", s)),
                () => BiggestThatFits(Least, _textSize, Screen().Size), size => PickLook(_theme, size),
                size => size == 100 || Fits(Least, size, Screen().Size));
            _showLook = () =>
            {
                themes();
                sizes();
            };
            // The window may be on another screen by now, where other sizes fit.
            page.IsVisibleChanged += (_, _) => _showLook();
        }

        private void PickLook(ThemeChoice theme, int textSize)
        {
            (_theme, _textSize) = (theme, textSize);
            SaveSettings();
            // Once the click is done: the window may move, with the mouse still on the button.
            Dispatcher.BeginInvoke(() =>
            {
                Theme.Pick(_theme, BiggestThatFits(Least, _textSize, Screen().Size));
                _showLook();
            });
        }

        // There's one set of tasks behind the lists, so a checkbox in one of them moves the same one in the others.
        private void Follow(TaskListModel list)
        {
            if (!_following) return;
            bool changed = false;
            foreach (var group in list.Groups)
            {
                var task = _engine.Tasks.First(t => t.Id == group.Id);
                // Basic Mode has its own rows only for showing them, its tasks always count as on.
                if (list == _model.Recommended || task.Enabled == group.IsOn) continue;
                task.Enabled = group.IsOn;
                changed = true;
            }
            if (list.Rows.FirstOrDefault(r => r.CanBeKept) is { } nvTopps && nvTopps.IsOn != _stopNvTopps)
            {
                _stopNvTopps = nvTopps.IsOn;
                changed = true;
            }
            if (!changed) return;
            ShowTaskStates();
            SaveSettings();
        }

        private void ShowTaskStates()
        {
            _following = false;
            try
            {
                foreach (var list in new[] { _model.Tasks, _model.Installer, _model.Recommended })
                {
                    foreach (var group in list.Groups) group.IsOn = _engine.Tasks.First(t => t.Id == group.Id).Enabled;
                    foreach (var row in list.Rows.Where(r => r.CanBeKept)) row.IsOn = _stopNvTopps;
                }
            }
            finally
            {
                _following = true;
            }
        }

        private void SetPluginMode(int mode)
        {
            if (!_following || _isBusy || _pluginMode == (PluginCleanupMode)mode) return;
            _pluginMode = (PluginCleanupMode)mode;
            SaveSettings();
            // After the click is done: this replaces the list it's in.
            Dispatcher.BeginInvoke(() => _ = CheckAsync());
        }

        private void UseDefaultTasks()
        {
            if (_isBusy) return;
            _engine.ApplyBasicDefaults();
            _pluginMode = PluginCleanupMode.DisableLoadOnly;
            _stopNvTopps = true;
            ShowTaskStates();
            SaveSettings();
            _ = CheckAsync();
            _model.Status = "Tasks are back to the defaults";
        }

        private void ResetEverything()
        {
            if (_isBusy) return;
            UseDefaultTasks();
            _model.RestorePointFirst = true;
            PickLook(ThemeChoice.Windows, 100);
            _model.Status = "Back to the defaults";
        }

        private void SaveSettings()
        {
            var settings = new AppSettings
            {
                Scope = CurrentScope,
                PreInstallPath = _preInstallPath,
                PluginMode = _pluginMode,
                KeepNvTopps = !_stopNvTopps,
                LastDriver = _lastDriver,
                Theme = _theme.ToString(),
                TextSize = _textSize,
                RestorePointFirst = _model.RestorePointFirst,
                TaskEnabledStates = _engine.SnapshotTaskStates()
            };
            if (!SettingsStore.SaveSettings(settings, out string? error) && !string.IsNullOrWhiteSpace(error))
            {
                AppendLog($"[WARN] {error}", LogSeverity.Warning);
            }
        }

        private void PickInstallerFolder()
        {
            var dialog = new OpenFolderDialog { Title = "Select Extracted NVIDIA Driver / App Root Folder" };
            if (Directory.Exists(_preInstallPath)) dialog.InitialDirectory = _preInstallPath;
            if (dialog.ShowDialog(this) == true) _ = UseInstallerFolderAsync(dialog.FolderName);
        }

        private async Task UseInstallerFolderAsync(string path)
        {
            path = Clean(path);
            if (_isBusy || string.Equals(path, _model.InstallerFolder, StringComparison.OrdinalIgnoreCase)) return;
            if (path.Length > 0)
            {
                bool exists = Directory.Exists(path);
                string? refusal = null;
                if (exists)
                {
                    // Reads the DriverStore folder list, so off the UI thread. Busy meanwhile, or Apply would run on the one before.
                    SetBusy(true, "Checking the folder...");
                    try { refusal = await Task.Run(() => _engine.WhyPreInstallRefused(path)); }
                    finally { SetBusy(false, "Ready"); }
                }
                if (!exists || refusal != null)
                {
                    // Nothing is picked then: the box shows what was typed, and that's not what would get changed.
                    bool hadOne = _model.HasInstallerFolder;
                    _model.InstallerFolder = "";
                    _model.Status = "That folder doesn't exist";
                    if (refusal != null)
                    {
                        _model.Status = "That folder can't be used";
                        ShowRefusedFolder(refusal);
                    }
                    if (hadOne) await CheckAsync();
                    return;
                }
                path = Path.GetFullPath(path);
            }
            _preInstallPath = path;
            _model.InstallerFolder = path;
            SaveSettings();
            await CheckAsync();
        }

        private void ShowRefusedFolder(string refusal)
        {
            AppendLog($"[ERROR] Pre-install folder refused: {refusal}.", LogSeverity.Error);
            AskWindow.Show(this,
                $"That folder can't be used: {refusal}. Pick the folder you extracted the NVIDIA installer to.",
                "Wrong folder", MessageBoxButton.OK, MessageBoxImage.Warning);
        }

        // Without this, going through the choices quickly left a search of the whole folder running for each one.
        private Action _stopChecking = () => { };

        private sealed record Checked(string? Card, string? Driver, string DriverService, string AppService, string InstalledFolders, string ExtractedFolders,
            List<TaskGroup> Installed, List<TaskGroup> Recommended, List<TaskGroup> Folder, string? Refusal);

        // Reads what's on the PC and fills in the lists. After a run it keeps the rows and shows what happened to each.
        private async Task CheckAsync(TargetScope? ranOn = null)
        {
            // Only the newest one counts, whatever order they finish in.
            int mine = ++_lastCheck;
            _stopChecking();
            var stopping = new CancellationTokenSource();
            _stopChecking = stopping.Cancel;
            var stop = stopping.Token;
            foreach (var list in new[] { _model.Tasks, _model.Installer }) list.Checking = true;

            string folder = _model.InstallerFolder;
            // Read even when it's not what Tasks is showing, so picking it later is quick.
            var scope = _model.Target == Target.Both ? TargetScope.Both : TargetScope.PreInstallOnly;
            var (mode, stopNvTopps) = (_pluginMode, _stopNvTopps);
            try
            {
                var found = await Task.Run(() => Look(folder, scope, mode, stopNvTopps, stop), stop);
                if (mine != _lastCheck) return;
                Show(found, ranOn);
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested)
            {
                // A newer one took over
                return;
            }
            catch (Exception ex)
            {
                AppendLog($"[WARN] Couldn't check the PC: {ex.Message}", LogSeverity.Warning);
                LogFile.TryAppendCrashLog("CheckAsync", ex);
                _model.Status = "Couldn't check the PC, see the Activity Log";
            }
            if (mine != _lastCheck) return;
            foreach (var list in new[] { _model.Tasks, _model.Installer }) list.Checking = false;
            UpdateUndoButton();
        }

        private Checked Look(string folder, TargetScope folderScope, PluginCleanupMode mode, bool stopNvTopps, CancellationToken stop)
        {
            var tasks = _engine.Tasks.ToList();
            PreviewResult Preview(TargetScope scope, PluginCleanupMode how) => _engine.Preview(new RunOptions
            {
                Scope = scope, PreInstallPath = folder, PluginMode = how, StopNvTopps = true, SelectedTasks = tasks
            }, stop);

            var installed = Preview(TargetScope.AfterInstallOnly, mode);
            var recommended = mode == PluginCleanupMode.DisableLoadOnly ? null : Preview(TargetScope.AfterInstallOnly, PluginCleanupMode.DisableLoadOnly);
            var picked = folder.Length == 0 ? null : Preview(folderScope, mode);

            string? driver = SystemInfo.ReadNvidiaDriverVersion();
            return new Checked(SystemInfo.ReadNvidiaCards(), driver == null ? null : DriverUpdate.ShortVersion(driver), ServiceText(Services[0]), ServiceText(Services[1]),
                Lines(NvidiaPaths.GetAfterInstallRoots(), "None found"),
                folder.Length == 0 ? "No installer folder picked" : Lines(NvidiaPaths.GetPreInstallDisplayDriverDirs(folder), $"No Display.Driver folder under {folder}"),
                PreviewRows.Build(installed, tasks, TargetScope.AfterInstallOnly, mode, stopNvTopps),
                recommended == null ? [] : PreviewRows.Build(recommended, tasks, TargetScope.AfterInstallOnly, PluginCleanupMode.DisableLoadOnly, stopNvTopps),
                picked == null ? PreviewRows.WithoutFolder(tasks, folderScope, mode) : PreviewRows.Build(picked, tasks, folderScope, mode, stopNvTopps),
                picked?.PreInstallRefusal);
        }

        private void Show(Checked found, TargetScope? ranOn)
        {
            _model.GraphicsCard = found.Card ?? ShellModel.NotFound;
            _model.Driver = found.Driver ?? ShellModel.NotFound;
            (_model.DriverService, _model.AppService) = (found.DriverService, found.AppService);
            (_model.InstalledFolders, _model.ExtractedFolders) = (found.InstalledFolders, found.ExtractedFolders);

            _following = false;
            try
            {
                Fill(_model.Tasks, found.Installed, ranOn == TargetScope.AfterInstallOnly);
                Fill(_model.Installer, found.Folder, ranOn is TargetScope.PreInstallOnly or TargetScope.Both);
                Fill(_model.Recommended, found.Recommended, false);
            }
            finally
            {
                _following = true;
            }
            // Something may have been ticked while this was reading.
            ShowTaskStates();

            if (found.Refusal != null)
            {
                AppendLog($"[ERROR] Pre-install folder refused: {found.Refusal}.", LogSeverity.Error);
                _model.InstallerFolder = "";
                _model.Status = "The installer folder can't be used, see the Activity Log";
            }
        }

        private void Fill(TaskListModel list, List<TaskGroup> groups, bool afterRun)
        {
            if (afterRun && list.Groups.Count > 0)
            {
                PreviewRows.ShowResult(list.Groups, groups);
                list.AfterRun = true;
                return;
            }
            foreach (var group in groups) group.ModeChanged += SetPluginMode;
            list.AfterRun = false;
            list.Groups = groups;
        }

        private static string ServiceText(string name) =>
            NvidiaServiceControl.GetServiceStatus(name) is var status && status == "Not Installed" ? "Not installed" : status;

        private static string Lines(List<string> paths, string whenEmpty) =>
            paths.Count == 0 ? whenEmpty : string.Join("\n", paths);

        private void ShowLastRun()
        {
            try
            {
                var last = _engine.Ledger.Load().Changes.LastOrDefault();
                if (last != null && DateTime.TryParse(last.TimestampLocal, CultureInfo.InvariantCulture, DateTimeStyles.None, out var when))
                {
                    _model.LastRun = when.ToString("g", CultureInfo.CurrentCulture);
                }
            }
            catch
            {
                // The undo button and the launch questions already say what's wrong with the ledger.
            }
        }

        private static string TimeNow() => DateTime.Now.ToString("t", CultureInfo.CurrentCulture);

        private void SetBusy(bool busy, string status)
        {
            _isBusy = busy;
            _model.Busy = busy;
            UpdateUndoButton();
            _model.Status = status;
        }

        private void UpdateUndoButton()
        {
            try
            {
                _model.UndoCount = _engine.Ledger.Counts().Pending;
            }
            catch (Exception ex)
            {
                _model.UndoCount = 0;
                AppendLog($"[WARN] Couldn't read the change ledger: {ex.Message}", LogSeverity.Warning);
            }
        }

        private void AppendLog(string message, LogSeverity severity)
        {
            LogFile.TryAppendRawLogLine(message);

            Dispatcher.BeginInvoke(() =>
            {
                // UI text: user's own clock format
                var entry = new LogEntry(DateTime.Now.ToString("HH:mm:ss", CultureInfo.CurrentCulture), message, severity);
                _model.Log.Add(entry);
                if (_isBusy) _model.Status = message;
            });
        }

        private void CopyLog()
        {
            if (_model.Log.Count == 0) return;
            try
            {
                Clipboard.SetText(string.Join(Environment.NewLine, _model.Log));
                _model.Status = "Activity Log copied";
            }
            catch (Exception ex)
            {
                _model.Status = $"Could not copy the Activity Log: {ex.Message}";
            }
        }

        private void OpenBackups()
        {
            string dir = Directory.Exists(_engine.SessionBackup) ? _engine.SessionBackup : _engine.BackupRoot;
            Directory.CreateDirectory(dir);
            Open(dir);
        }

        private void OpenData()
        {
            Directory.CreateDirectory(DataPaths.DataRoot);
            Open(DataPaths.DataRoot);
        }

        private void OpenLogFile()
        {
            if (File.Exists(LogFile.GetDefaultLogFilePath())) Open(LogFile.GetDefaultLogFilePath());
            else OpenData();
        }

        private void ReportIssue()
        {
            var dialog = new IssueReportWindow(
                _engine,
                CurrentScope,
                _preInstallPath,
                _pluginMode,
                string.Join(Environment.NewLine, _model.Log))
            {
                Owner = this
            };

            if (dialog.ShowDialog() == true && !string.IsNullOrWhiteSpace(dialog.SavedReportPath))
            {
                _model.Status = $"Report saved: {dialog.SavedReportPath}";
            }
        }
    }
}

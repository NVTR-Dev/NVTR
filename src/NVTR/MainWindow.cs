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
        private readonly ShellModel _model = new();
        private readonly ShellView _view;

        private string _preInstallPath;
        private PluginCleanupMode _pluginMode;
        private bool _stopNvTopps;
        private bool _isBusy;
        private bool _restorePointCreated;
        private bool _following = true;
        private bool _launched;
        private bool _restartNeeded;
        private readonly bool _checkOldHistory;
        private readonly string? _lastVersion;
        private string? _lastDriver;
        private int _lastCheck;
        private ThemeChoice _theme;
        private int _textSize;

        private static readonly Size Least = new(976, 679);

        // Set by App when the startup diagnostics found changes.json damaged and parked it.
        internal string? StartupLedgerSetAside { get; set; }

        public MainWindow(string? initialPreInstallPath)
        {
            Title = $"{AppInfo.AppName} {AppInfo.AppVersion}";
            WindowStartupLocation = WindowStartupLocation.CenterScreen;

            var saved = SettingsStore.LoadSettings(out bool existedOnDisk, out string? loadWarning);
            (_theme, _textSize) = (Theme.ParseChoice(saved.Theme), saved.TextSize);
            // It may have been picked on a bigger screen.
            Theme.Pick(_theme, BiggestThatFits(Least, _textSize, SystemParameters.WorkArea.Size));
            // 1080x740 inside, plus what Windows adds around.
            SetSize(1096, 779, Least.Width, Least.Height);

            _lastVersion = existedOnDisk ? saved.LastAppVersion : null;
            // Settings that couldn't be read don't say which version it was, and saving now would replace them.
            _checkOldHistory = string.IsNullOrWhiteSpace(loadWarning) && CleanStart.ShouldCheck(_lastVersion, AppInfo.AppVersion);
            _engine.ApplyTaskStates(saved.TaskEnabledStates);
            _pluginMode = saved.PluginMode;
            _stopNvTopps = !saved.KeepNvTopps;
            _lastDriver = saved.LastDriver;
            _preInstallPath = Clean(saved.PreInstallPath);
            _model.AlsoInstalled = saved.Scope == TargetScope.Both;

            bool fromArgument = !string.IsNullOrWhiteSpace(initialPreInstallPath) && Directory.Exists(initialPreInstallPath);
            if (fromArgument)
            {
                _preInstallPath = Path.GetFullPath(initialPreInstallPath!);
                _model.AlsoInstalled = false;
            }
            if (Directory.Exists(_preInstallPath)) _model.InstallerFolder = _preInstallPath;
            if (fromArgument || (saved.Scope != TargetScope.AfterInstallOnly && _model.HasInstallerFolder)) _model.Page = ShellPage.Installer;

            _view = new ShellView(_model);
            Content = _view;
            ConnectModel();
            ConnectMenus();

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

        // Basic Mode and Tasks change what's installed. Extracted installer changes the folder, and both when asked to.
        private TargetScope CurrentScope =>
            _model.Page != ShellPage.Installer || !_model.HasInstallerFolder ? TargetScope.AfterInstallOnly : InstallerScope;

        private TargetScope InstallerScope => _model.AlsoInstalled ? TargetScope.Both : TargetScope.PreInstallOnly;

        private static string Clean(string? path) => (path ?? "").Trim().Trim('"');

        private void ConnectModel()
        {
            _model.PrimaryPressed += OnPrimary;
            _model.UndoPressed += UndoAll;
            _model.Tasks.Changed += () => Follow(_model.Tasks);
            _model.Installer.Changed += () => Follow(_model.Installer);
            _model.Recommended.Changed += () => Follow(_model.Recommended);
            _model.PropertyChanged += OnModelChanged;
            _view.InstallerPage.PickFolder += PickInstallerFolder;
            _view.InstallerPage.FolderTyped += path => _ = UseInstallerFolderAsync(path);
        }

        private bool _alsoInstalledShown;
        private ShellPage _pageShown;

        private void OnModelChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (_model.Page != _pageShown)
            {
                _pageShown = _model.Page;
                SaveSettings();
            }
            if (_model.AlsoInstalled != _alsoInstalledShown)
            {
                _alsoInstalledShown = _model.AlsoInstalled;
                SaveSettings();
                if (!_isBusy) _ = CheckAsync();
            }
        }

        private void ConnectMenus()
        {
            (_pageShown, _alsoInstalledShown) = (_model.Page, _model.AlsoInstalled);
            _view.BackupsItem.Click += (_, _) => OpenBackups();
            _view.FoldersItem.Click += (_, _) => ShowFolders();
            _view.ReportItem.Click += (_, _) => ReportIssue();
            _view.ExitItem.Click += (_, _) => Close();
            _view.CheckItem.Click += async (_, _) =>
            {
                if (_isBusy) return;
                await CheckAsync();
                _model.Status = "Checked again";
            };
            _view.ServicesItem.Click += async (_, _) =>
            {
                if (!_isBusy) await RestartServicesAsync();
            };
            _view.RestorePointItem.Click += async (_, _) =>
            {
                if (!_isBusy) await CreateRestorePointAsync();
            };
            _view.ProtectionItem.Click += (_, _) => OpenSystemProtection();
            _view.DefaultsItem.Click += (_, _) => ResetDefaults();
            _view.GuideItem.Click += (_, _) => new UserGuideWindow { Owner = this }.ShowDialog();
            _view.SourceItem.Click += (_, _) => Open(AppInfo.SourceCreditUrl);
            _view.IssueItem.Click += (_, _) => ReportIssue();
            _view.GitHubItem.Click += (_, _) => Open(AppInfo.GitHubUrl);
            _view.ThreadItem.Click += (_, _) => Open(AppInfo.Guru3DUrl);
            _view.AboutItem.Click += (_, _) => new AboutWindow { Owner = this }.ShowDialog();
            _view.CoffeeItem.Click += (_, _) => Open(AppInfo.SupportUrl);
            _view.CoffeeButton.Click += (_, _) => Open(AppInfo.SupportUrl);
            _view.LogReportButton.Click += (_, _) => ReportIssue();
            _view.LogFileButton.Click += (_, _) => OpenLogFile();
            _view.LogClearButton.Click += (_, _) =>
            {
                _model.Log.Clear();
                _model.Status = "Cleared here, not in nvtr.log";
            };
            _view.LogCopyButton.Click += (_, _) => CopyLog();
            ConnectLook();
        }

        private void ConnectLook()
        {
            Choices(_view.ThemeItem, [("Same as Windows", ThemeChoice.Windows), ("Light", ThemeChoice.Light), ("Dark", ThemeChoice.Dark), ("Onyx", ThemeChoice.Onyx)],
                () => _theme, choice => _theme = choice, _ => true);
            Choices(_view.TextSizeItem, Theme.TextSizes.Select(s => ($"{s}%", s)),
                () => BiggestThatFits(Least, _textSize, Screen().Size), size => _textSize = size,
                size => size == 100 || Fits(Least, size, Screen().Size));
        }

        private void Choices<T>(MenuItem menu, IEnumerable<(string Text, T Value)> choices, Func<T> current, Action<T> pick, Func<T, bool> canPick)
        {
            var items = choices.Select(c => (Item: new MenuItem { Header = c.Text, IsCheckable = true }, c.Value)).ToList();
            bool marking = false;
            void Mark()
            {
                marking = true;
                foreach (var (item, value) in items)
                {
                    item.IsChecked = Equals(value, current());
                    item.IsEnabled = canPick(value);
                }
                marking = false;
            }
            foreach (var (item, value) in items)
            {
                menu.Items.Add(item);
                // Not Click: a screen reader ticks the item without clicking it.
                item.Checked += (_, _) =>
                {
                    if (marking) return;
                    pick(value);
                    Mark();
                    SaveSettings();
                    // Once the menu is closed: the window may move, and the menu wouldn't.
                    Dispatcher.BeginInvoke(() => Theme.Pick(_theme, BiggestThatFits(Least, _textSize, Screen().Size)));
                };
                // One of them is always on.
                item.Unchecked += (_, _) =>
                {
                    if (!marking) Mark();
                };
            }
            Mark();
            menu.SubmenuOpened += (_, _) => Mark();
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
            if (list.Rows.FirstOrDefault(r => r.HasOwnCheck) is { } nvTopps && nvTopps.IsOn != _stopNvTopps)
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
                    foreach (var row in list.Rows.Where(r => r.HasOwnCheck)) row.IsOn = _stopNvTopps;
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
            // After the dropdown is done closing: this replaces the row it's in.
            Dispatcher.BeginInvoke(() => _ = CheckAsync());
        }

        private void ResetDefaults()
        {
            if (_isBusy) return;
            _engine.ApplyBasicDefaults();
            _pluginMode = PluginCleanupMode.DisableLoadOnly;
            _stopNvTopps = true;
            ShowTaskStates();
            SaveSettings();
            _ = CheckAsync();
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
            if (_isBusy || (path.Length > 0 && string.Equals(path, _model.InstallerFolder, StringComparison.OrdinalIgnoreCase))) return;
            if (path.Length > 0)
            {
                if (!Directory.Exists(path))
                {
                    _model.Status = "That folder doesn't exist";
                    return;
                }
                _model.Status = "Ready";
                // Reads the DriverStore folder list, so off the UI thread.
                if (await Task.Run(() => _engine.WhyPreInstallRefused(path)) is { } refusal)
                {
                    ShowRefusedFolder(refusal);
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

        private sealed record Checked(string? Card, string? Driver, string Services,
            List<TaskGroup> Installed, List<TaskGroup> Recommended, List<TaskGroup> Folder, string? Refusal);

        // Reads what's on the PC and fills in the lists. After a run it keeps the rows and shows what happened to each.
        private async Task CheckAsync(TargetScope? ranOn = null)
        {
            // Only the newest one counts, whatever order they finish in.
            int mine = ++_lastCheck;
            foreach (var list in new[] { _model.Tasks, _model.Installer }) list.Checking = true;

            string folder = _model.InstallerFolder;
            var (scope, mode, stopNvTopps) = (InstallerScope, _pluginMode, _stopNvTopps);
            try
            {
                var found = await Task.Run(() => Look(folder, scope, mode, stopNvTopps));
                if (mine != _lastCheck) return;
                Show(found, ranOn);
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

        private Checked Look(string folder, TargetScope folderScope, PluginCleanupMode mode, bool stopNvTopps)
        {
            var tasks = _engine.Tasks.ToList();
            PreviewResult Preview(TargetScope scope, PluginCleanupMode how) => _engine.Preview(new RunOptions
            {
                Scope = scope, PreInstallPath = folder, PluginMode = how, StopNvTopps = true, SelectedTasks = tasks
            });

            var installed = Preview(TargetScope.AfterInstallOnly, mode);
            var recommended = mode == PluginCleanupMode.DisableLoadOnly ? null : Preview(TargetScope.AfterInstallOnly, PluginCleanupMode.DisableLoadOnly);
            var picked = folder.Length == 0 ? null : Preview(folderScope, mode);

            string? driver = SystemInfo.ReadNvidiaDriverVersion();
            return new Checked(SystemInfo.ReadNvidiaCards(), driver == null ? null : DriverUpdate.ShortVersion(driver), ServicesText(),
                PreviewRows.Build(installed, tasks, TargetScope.AfterInstallOnly, mode, stopNvTopps),
                recommended == null ? [] : PreviewRows.Build(recommended, tasks, TargetScope.AfterInstallOnly, PluginCleanupMode.DisableLoadOnly, stopNvTopps),
                picked == null ? [] : PreviewRows.Build(picked, tasks, folderScope, mode, stopNvTopps),
                picked?.PreInstallRefusal);
        }

        private void Show(Checked found, TargetScope? ranOn)
        {
            _model.GraphicsCard = found.Card ?? ShellModel.NotFound;
            _model.Driver = found.Driver ?? ShellModel.NotFound;
            _model.Services = _restartNeeded ? "Restart needed" : found.Services;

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

        private static string ServicesText()
        {
            string driver = NvidiaServiceControl.GetServiceStatus("NVDisplay.ContainerLocalSystem");
            string app = NvidiaServiceControl.GetServiceStatus("NvContainerLocalSystem");
            return driver == app ? driver : $"Driver: {driver}\nNVIDIA App: {app}";
        }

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

        private void ShowFolders()
        {
            string[] services = ["NVDisplay.ContainerLocalSystem", "NvContainerLocalSystem"];
            new FoldersWindow(
            [
                new("Installed driver and NVIDIA App", NvidiaPaths.GetAfterInstallRoots(), "No installed NVIDIA folders found."),
                new("Extracted installer", NvidiaPaths.GetPreInstallDisplayDriverDirs(_preInstallPath),
                    _preInstallPath.Length == 0 ? "No folder picked." : $"No Display.Driver folder under {_preInstallPath}."),
                new("NVIDIA services", [.. services.Select(s => $"{s}: {NvidiaServiceControl.GetServiceStatus(s)}")], ""),
                new("Backup of this session", [_engine.SessionBackup], ""),
                new("Settings", [SettingsStore.GetSettingsFilePath()], ""),
                new("Log file", [LogFile.GetDefaultLogFilePath()], "")
            ], OpenData, OpenBackups) { Owner = this }.ShowDialog();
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

// NVTR - Copyright (C) 2026 Exostenza and Brian (indep-arg). Technical information by m_w_h.
// SPDX-License-Identifier: GPL-3.0-only (with additional terms, see NOTICE)
using System.ComponentModel;
using System.IO;
using System.Windows;
using NvidiaTelemetryReducer.Views;

namespace NvidiaTelemetryReducer
{
    // Runs, undo, services and restore points, with everything that gets asked around them.
    internal sealed partial class MainWindow
    {
        protected override void OnContentRendered(EventArgs e)
        {
            base.OnContentRendered(e);
            if (_launched) return;
            _launched = true;

            // The startup diagnostics normally park it first; the engine's own load is the fallback.
            string? aside = StartupLedgerSetAside;
            string? message = NewerLedgerMessage();
            string title = message == null ? "Undo history set aside" : "Newer NVTR needed";
            if (message != null)
            {
                // Already in the log, the startup diagnostics put it there.
            }
            else if (aside != null)
            {
                message = StartupDiagnostics.FormatLedgerSetAsideWarning(aside, DataPaths.BackupRoot);
            }
            else if (_engine.Ledger.LastSetAside is { } late)
            {
                message = StartupDiagnostics.FormatLedgerSetAsideWarning(late, DataPaths.BackupRoot);
                AppendLog("[WARN] " + message, LogSeverity.Warning);
            }
            Dispatcher.BeginInvoke(() => AskOnLaunch(message, title));
        }

        // One at a time, and the services first: until they run, parts of NVIDIA's software don't work.
        private async void AskOnLaunch(string? ledgerMessage, string title)
        {
            // Looking at the PC can take a while with an installer folder on a slow disk.
            _ = CheckAsync();
            await OfferServiceStartAsync();
            while (_model.Tasks.Checking) await Task.Delay(50);

            if (ledgerMessage != null) AskWindow.Show(this, ledgerMessage, title, MessageBoxButton.OK, MessageBoxImage.Warning);
            else if (_checkOldHistory) OfferCleanStart();
            else OfferReapply();
        }

        // Two questions can be open at once, one over the other, and by the time the one below gets its answer the other one's
        // work may have started. Two of these at the same time would stop and start the same services.
        private bool AlreadyWorking()
        {
            if (!_isBusy) return false;
            AppendLog("[WARN] Something else was still running, so that didn't start. Try again when it's done.", LogSeverity.Warning);
            return true;
        }

        private async Task OfferServiceStartAsync()
        {
            if (_isBusy || !Elevation.IsAdmin()) return;
            try
            {
                var left = NvidiaServiceControl.FindLeftStopped();
                if (left.Count == 0) return;

                AppendLog($"[WARN] Still stopped since an earlier run: {string.Join(", ", left)}.", LogSeverity.Warning);
                var answer = AskWindow.Show(this, StoppedServices.Question(left), "NVIDIA services stopped",
                    MessageBoxButton.YesNo, MessageBoxImage.Warning);
                if (answer != MessageBoxResult.Yes)
                {
                    NvidiaServiceControl.ForgetLeftStopped();
                    return;
                }

                bool running = false;
                if (AlreadyWorking()) return;
                SetBusy(true, "Starting NVIDIA services...");
                try
                {
                    running = await Task.Run(() => NvidiaServiceControl.StartNvidiaServices(AppendLog, left));
                }
                finally
                {
                    SetBusy(false, running ? "NVIDIA services started." : "Some NVIDIA services didn't start.");
                    await CheckAsync();
                }
                if (!running)
                {
                    AskWindow.Show(this, "Some services didn't start, the Activity Log says which ones. Restarting Windows usually fixes it.",
                        "NVIDIA services stopped", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            }
            catch (Exception ex)
            {
                AppendLog($"[WARN] Couldn't check if NVIDIA services were left stopped: {ex.Message}", LogSeverity.Warning);
                LogFile.TryAppendCrashLog("OfferServiceStartAsync", ex);
            }
        }

        private async void OfferCleanStart()
        {
            if (_isBusy) return;
            try
            {
                SetBusy(true, "Checking changes from the older version...");
                HistoryReport report;
                try
                {
                    report = await Task.Run(_engine.CheckHistory);
                }
                finally
                {
                    SetBusy(false, "Ready");
                }

                foreach (var item in report.Items.Where(i => i.State == HistoryState.Problem))
                {
                    AppendLog($"[WARN] #{item.Entry.Sequence} can't be undone: {item.Why} ('{item.Target}').", LogSeverity.Warning);
                }

                // Saves the new version number, so this only comes up once whatever the answer is.
                SaveSettings();

                if (CleanStart.Question(report) is { } question)
                {
                    var answer = AskWindow.Show(this, question, "Start clean?", MessageBoxButton.YesNo, MessageBoxImage.Question);
                    if (answer == MessageBoxResult.Yes && await ReadyToUndoAsync())
                    {
                        await RunUndoAsync("\n\nNow pick your tasks and apply them again.");
                    }
                }
                else if (CleanStart.UntrackedNote(_lastVersion, report) is { } note)
                {
                    AskWindow.Show(this, note, "Updated from an older NVTR", MessageBoxButton.OK, MessageBoxImage.Information);
                }
            }
            catch (Exception ex)
            {
                AppendLog($"[WARN] Couldn't check the changes from the older version: {ex.Message}", LogSeverity.Warning);
                LogFile.TryAppendCrashLog("OfferCleanStart", ex);
            }
        }

        private async void OfferReapply()
        {
            if (_isBusy) return;
            try
            {
                string? driver = SystemInfo.ReadNvidiaDriverVersion();
                if (DriverUpdate.Question(_lastDriver, driver, DriverUpdate.TasksToReapply(_engine.Tasks)) is not { } question) return;

                AppendLog($"NVIDIA driver changed since the last run: {_lastDriver} -> {driver}.", LogSeverity.Info);
                var answer = AskWindow.Show(this, question, "NVIDIA driver changed", MessageBoxButton.YesNo, MessageBoxImage.Question);
                if (answer == MessageBoxResult.Yes)
                {
                    // A finished run saves the new driver. If this one gets cancelled, it asks again next time.
                    await ExecuteSelectedTasksAsync("Reapply", TargetScope.AfterInstallOnly, reapply: true);
                    return;
                }
                _lastDriver = driver;
                SaveSettings();
            }
            catch (Exception ex)
            {
                AppendLog($"[WARN] Couldn't offer to apply your tasks again: {ex.Message}", LogSeverity.Warning);
                LogFile.TryAppendCrashLog("OfferReapply", ex);
            }
        }

        private string? NewerLedgerMessage()
        {
            try
            {
                _engine.Ledger.Load();
            }
            catch (NewerLedgerException ex)
            {
                return ex.Message;
            }
            catch
            {
                // Anything else shows up where the ledger actually gets used.
            }
            return null;
        }

        protected override void OnClosing(CancelEventArgs e)
        {
            // Closing now would kill the run before it starts NVIDIA's services again.
            if (_isBusy)
            {
                e.Cancel = true;
                // Once it's done not closing, a window in the middle of that can't open another one.
                Dispatcher.BeginInvoke(() => AskWindow.Show(this,
                    "NVTR is still working. It'll finish in a moment and start NVIDIA's services again.",
                    "Still working",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information));
                return;
            }

            base.OnClosing(e);
        }

        private async void OnPrimary(ShellPage page)
        {
            if (_isBusy) return;
            if (page == ShellPage.Basic)
            {
                // The recommended settings, except for _NvTopps: that one has its own question on the same page.
                _pluginMode = PluginCleanupMode.DisableLoadOnly;
                _engine.ApplyBasicDefaults();
                if (_model.Recommended.Groups.Count > 0)
                {
                    var recommended = _model.Recommended.Groups;
                    _model.Recommended.Groups = [];
                    _model.Tasks.AfterRun = false;
                    _model.Tasks.Groups = recommended;
                }
                ShowTaskStates();
                SaveSettings();

                if (!Elevation.IsAdmin())
                {
                    AskWindow.Show(this,
                        "Your settings are saved, but applying them needs admin rights. Run NVTR as administrator and click Enable Basic Settings again.",
                        "Admin rights needed",
                        MessageBoxButton.OK,
                        MessageBoxImage.Warning);
                    return;
                }
                await ExecuteSelectedTasksAsync("Basic Mode", TargetScope.AfterInstallOnly);
                return;
            }
            await ExecuteSelectedTasksAsync(page.ToString(), CurrentScope);
        }

        // reapply only touches what's installed, even with an extracted installer picked.
        private async Task ExecuteSelectedTasksAsync(string sourceLabel, TargetScope scope, bool reapply = false)
        {
            var selected = reapply
                ? DriverUpdate.TasksToReapply(_engine.Tasks)
                : _engine.Tasks.Where(t => t.Enabled && PreviewRows.AppliesTo(t, scope)).ToList();
            if (selected.Count == 0)
            {
                AskWindow.Show(this, "Turn on at least one task first.", "Nothing selected",
                    MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            // Checked here so nobody answers all the other questions first. Execute checks it again.
            if (NewerLedgerMessage() is { } newer)
            {
                AppendLog("[ERROR] Not running: " + newer, LogSeverity.Error);
                AskWindow.Show(this, newer, "Newer NVTR needed", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            string prePath = _preInstallPath;
            if (scope == TargetScope.PreInstallOnly && (string.IsNullOrWhiteSpace(prePath) || !Directory.Exists(prePath)))
            {
                AskWindow.Show(this, "Pick the extracted installer folder first.",
                    "No folder picked", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (scope is TargetScope.PreInstallOnly or TargetScope.Both &&
                !string.IsNullOrWhiteSpace(prePath) && Directory.Exists(prePath))
            {
                // Reads the DriverStore folder list, so off the UI thread. Busy meanwhile, or a double click would run it twice.
                string? refusal;
                if (AlreadyWorking()) return;
                SetBusy(true, "Checking the folder...");
                try { refusal = await Task.Run(() => _engine.WhyPreInstallRefused(prePath)); }
                finally { SetBusy(false, "Ready"); }
                if (refusal != null)
                {
                    AppendLog($"[ERROR] Pre-install folder refused: {refusal}.", LogSeverity.Error);
                    AskWindow.Show(this,
                        $"That folder can't be used: {refusal}. Pick the folder you extracted the NVIDIA installer to.",
                        "Wrong folder", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
            }

            bool needsAdmin = selected.Any(t =>
                t.RequiresAdmin && (scope != TargetScope.PreInstallOnly || t.IsPostInstallOnly));

            if (needsAdmin && !Elevation.IsAdmin())
            {
                AskWindow.Show(this,
                    "Some of the selected tasks need admin rights. Run NVTR as administrator, or turn those tasks off.",
                    "Admin rights needed", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (scope != TargetScope.PreInstallOnly && !await WaitForNvidiaAppsClosedAsync())
            {
                return;
            }

            if (AlreadyWorking()) return;
            // Pre-install only edits an extracted folder, a restore point wouldn't cover anything there.
            if (_model.RestorePointFirst && !_restorePointCreated && scope != TargetScope.PreInstallOnly)
            {
                var rp = await CreateRestorePointAsync();
                if (!rp.Success)
                {
                    var goOn = AskWindow.Show(this,
                        $"The restore point wasn't created:\n{rp.Message}\n\nRun anyway without one?",
                        "No restore point",
                        MessageBoxButton.YesNo,
                        MessageBoxImage.Warning);
                    if (goOn != MessageBoxResult.Yes) return;
                }
            }

            var options = new RunOptions
            {
                Scope = scope,
                PreInstallPath = prePath,
                PluginMode = _pluginMode,
                StopNvTopps = _stopNvTopps,
                SelectedTasks = selected
            };

            if (AlreadyWorking()) return;
            SetBusy(true, $"Running {sourceLabel} tasks...");

            RunSummary? summary = null;
            try
            {
                summary = await Task.Run(() => _engine.Execute(options, AppendLog));
                if (summary.ServicesRestarted) _model.RestartNeeded = false;
            }
            catch (Exception ex)
            {
                AppendLog($"[ERROR] Unhandled failure: {ex.Message}", LogSeverity.Error);
                LogFile.TryAppendCrashLog($"ExecuteSelectedTasksAsync ({sourceLabel})", ex);
                AskWindow.Show(this, ex.Message, "The run stopped", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                SetBusy(false, summary == null ? "Stopped by an error, see the Activity Log." : $"{summary.Counts}");
                await CheckAsync(scope);
            }

            if (summary == null) return;

            var counts = summary.Counts;
            _model.LastRun = $"Today, {TimeNow()}";
            _model.RunText = $"Last run at {TimeNow()}";
            if (scope != TargetScope.PreInstallOnly && counts.Changed + counts.AlreadySet > 0 &&
                SystemInfo.ReadNvidiaDriverVersion() is { } driver)
            {
                _lastDriver = driver;
                SaveSettings();
            }

            if (counts.ProblemText() is { } problems)
            {
                AskWindow.Show(this, problems, "Finished with problems", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            if (summary.LiveSystemModified && !summary.ServicesRestarted)
            {
                await OfferServiceRestartAsync();
            }
        }

        // Asks until they're closed or the user gives up. We don't kill them: the user might have unsaved stuff open.
        private async Task<bool> WaitForNvidiaAppsClosedAsync()
        {
            var open = NvidiaApps.FindOpenNvidiaApps();
            while (true)
            {
                if (open.Count == 0) return true;

                var answer = AskWindow.Show(this,
                    $"Please close {string.Join(" and ", open)} first.\n\n" +
                    "NVTR changes files they use, and while they're open they can lock them or write their own settings back over the changes.\n\n" +
                    "Close them, then click OK. Cancel stops here.",
                    "Close NVIDIA apps first",
                    MessageBoxButton.OKCancel,
                    MessageBoxImage.Information);

                if (answer != MessageBoxResult.OK)
                {
                    AppendLog($"Stopped: {string.Join(" and ", open)} still open.", LogSeverity.Warning);
                    return false;
                }

                if (AlreadyWorking()) return false;
                // Busy while waiting, so a second click can't start another run meanwhile.
                SetBusy(true, "Waiting for NVIDIA apps to close...");
                try { open = await NvidiaApps.WaitForNvidiaAppsToClose(TimeSpan.FromSeconds(5)); }
                finally { SetBusy(false, "Ready"); }
            }
        }

        private async Task OfferServiceRestartAsync()
        {
            var result = AskWindow.Show(this,
                "Files or registry values changed.\n\nRestart the NVIDIA services now?",
                "Restart NVIDIA services",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);

            if (result == MessageBoxResult.Yes)
            {
                await RestartServicesAsync();
            }
            else
            {
                _model.RestartNeeded = true;
                _model.Status = "Not finished until NVIDIA's services restart";
            }
        }

        private async void UndoAll()
        {
            if (_isBusy) return;

            int pending = _engine.Ledger.Counts().Pending;
            if (pending == 0 || !await ReadyToUndoAsync()) return;

            var confirm = AskWindow.Show(this,
                "Files and registry values go back to how they were before NVTR changed them, newest first. " +
                "Anything that changed since NVTR wrote it (a new driver, a manual edit) is skipped, not overwritten.",
                $"Undo {ShellModel.Count(pending, "change")}?",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);
            if (confirm != MessageBoxResult.Yes) return;

            await RunUndoAsync();
        }

        private async Task<bool> ReadyToUndoAsync()
        {
            if (!Elevation.IsAdmin())
            {
                AskWindow.Show(this,
                    "Undo changes NVIDIA files and registry values, so it needs admin rights. Run NVTR as administrator and try again.",
                    "Admin rights needed", MessageBoxButton.OK, MessageBoxImage.Warning);
                return false;
            }
            return await WaitForNvidiaAppsClosedAsync();
        }

        private async Task RunUndoAsync(string whatNext = "")
        {
            if (AlreadyWorking()) return;
            SetBusy(true, "Undoing tracked changes...");

            UndoSummary? summary = null;
            try
            {
                summary = await Task.Run(() => _engine.UndoAllTrackedChanges(AppendLog));
                if (summary.ServicesRestarted) _model.RestartNeeded = false;
            }
            catch (Exception ex)
            {
                AppendLog($"[ERROR] Undo failed: {ex.Message}", LogSeverity.Error);
                LogFile.TryAppendCrashLog("RunUndoAsync", ex);
                AskWindow.Show(this, ex.Message, "Undo stopped", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                SetBusy(false, "Undo finished.");
                await CheckAsync();
            }

            if (summary == null) return;

            // Undone on purpose, so the next driver update has nothing to offer.
            _lastDriver = null;
            SaveSettings();

            int notRestored = summary.SkippedExternal + summary.Failed;
            _model.LastRun = $"Undone today, {TimeNow()}";
            _model.RunText = $"Undone at {TimeNow()}";
            _model.Status = $"{summary.Restored} restored, {summary.SkippedExternal} skipped, {summary.Failed} failed";
            string result = $"Restored {summary.Restored}. Already original {summary.AlreadyOriginal}. " +
                            $"Skipped {summary.SkippedExternal} (changed since NVTR wrote them). Failed {summary.Failed}.";
            if (notRestored > 0)
            {
                result += "\n\nThe Activity Log has the details for each one.";
            }
            AskWindow.Show(this, result + whatNext, "Undo finished", MessageBoxButton.OK,
                summary.Failed > 0 ? MessageBoxImage.Warning : MessageBoxImage.Information);

            if (summary.LiveSystemModified && !summary.ServicesRestarted)
            {
                await OfferServiceRestartAsync();
            }
        }

        private async Task<RestorePointResult> CreateRestorePointAsync()
        {
            SetBusy(true, "Making a restore point, Windows can take a minute...");

            RestorePointResult result;
            try
            {
                result = await Task.Run(() => RestorePoint.Create(AppendLog));
            }
            finally
            {
                SetBusy(false, "Restore point step finished.");
            }

            if (result.Success)
            {
                _restorePointCreated = true;
                _model.RestorePointAt = TimeNow();
                _model.Status = result.Message;
                return result;
            }

            _model.Status = $"Couldn't make a restore point. {result.Message}";

            if (result.ProtectionDisabled)
            {
                var open = AskWindow.Show(this,
                    "System Protection looks turned off for the system drive, so Windows can't create a restore point.\n\n" +
                    "Open System Protection settings to turn it on?",
                    "System Protection is off",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Warning);
                if (open == MessageBoxResult.Yes)
                {
                    OpenSystemProtection();
                }
            }

            return result;
        }

        private void OpenSystemProtection()
        {
            try
            {
                RestorePoint.OpenSystemProtectionDialog();
            }
            catch (Exception ex)
            {
                AppendLog($"[RP] Could not open System Protection settings: {ex.Message}", LogSeverity.Warning);
                AskWindow.Show(this, ex.Message, "Couldn't open System Protection", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private async Task RestartServicesAsync()
        {
            if (AlreadyWorking()) return;
            SetBusy(true, "Restarting NVIDIA services...");
            bool running = false;
            try
            {
                running = await Task.Run(() => NvidiaServiceControl.RestartNvidiaServices(AppendLog));
                if (running) _model.RestartNeeded = false;
            }
            finally
            {
                SetBusy(false, running ? "Service restart finished." : "Some NVIDIA services didn't restart, see the Activity Log.");
                await CheckAsync();
            }
        }

        private void MigrateLegacyBackups()
        {
            try
            {
                int copied = DataPaths.MigrateLegacyTempBackups();
                if (copied > 0)
                {
                    AppendLog($"[INFO] Copied {copied} backup session(s) from an older NVTR version to {DataPaths.BackupRoot}. " +
                              "These runs can't be undone automatically, but the original files are in that folder.", LogSeverity.Info);
                }
            }
            catch (Exception ex)
            {
                // Old backups stay where they are, so a failed copy loses nothing. It just retries next launch.
                AppendLog($"[WARN] Could not copy old backups from {DataPaths.LegacyTempBackupRoot}: {ex.Message}", LogSeverity.Warning);
            }
        }
    }
}

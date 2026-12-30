// NVTR - Copyright (C) 2026 Exostenza and Brian (indep-arg). Technical information by m_w_h.
// SPDX-License-Identifier: GPL-3.0-only (with additional terms, see NOTICE)
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using Microsoft.Win32;

namespace NvidiaTelemetryReducer
{
    // What the tasks need to know about one run or preview. Each one gets its own, so a preview can't mix up a run.
    internal sealed record RunContext(
        IChangeWriter Writer,
        TargetScope Scope = TargetScope.AfterInstallOnly,
        string PreInstallPath = "",
        PluginCleanupMode PluginMode = PluginCleanupMode.DisableLoadOnly,
        bool StopNvTopps = false,
        string? PreInstallRefusal = null)
    {
        public RunContext(IChangeWriter writer, RunOptions options, string? preInstallRefusal)
            : this(writer, options.Scope, options.PreInstallPath, options.PluginMode, options.StopNvTopps, preInstallRefusal) { }
    }

    internal sealed class TelemetryEngine
    {
        public string SessionId { get; } = DateTime.Now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
        public string BackupRoot { get; }
        public string SessionBackup { get; }

        public List<TaskItem> Tasks { get; } = TaskCatalog.CreateDefaultTasks();

        public LedgerStore Ledger { get; }

        internal ChangeWriter Writer { get; }

        private RunContext _run;

        private readonly Func<UndoTargets> _undoTargets;
        private readonly Func<List<string>> _afterInstallRoots;
        private readonly string _driverStoreRoot;
        private readonly RegistryKey _hive;
        private readonly UndoRunner _undo;

        public TelemetryEngine() : this(DataPaths.BackupRoot, new LedgerStore(DataPaths.LedgerPath)) { }

        internal TelemetryEngine(
            string backupRoot,
            LedgerStore ledger,
            Func<Action<string, LogSeverity>, ITrustedInstallerScope>? enterTrustedInstaller = null,
            Func<UndoTargets>? undoTargets = null,
            string? driverStoreRoot = null,
            Func<bool>? isAdmin = null,
            RegistryKey? hive = null,
            Func<List<string>>? afterInstallRoots = null)
        {
            BackupRoot = backupRoot;
            SessionBackup = Path.Combine(BackupRoot, SessionId);
            Ledger = ledger;
            _undoTargets = undoTargets ?? DefaultUndoTargets;
            _driverStoreRoot = Path.GetFullPath(driverStoreRoot ?? Path.Combine(Environment.SystemDirectory, "DriverStore", "FileRepository"));
            _hive = hive ?? Registry.LocalMachine;
            _afterInstallRoots = afterInstallRoots ?? NvidiaPaths.GetAfterInstallRoots;
            var enterTi = enterTrustedInstaller ?? TrustedInstallerScope.TryEnter;
            Writer = new ChangeWriter(SessionId, SessionBackup, Ledger, enterTi,
                IsDriverStorePath, IsLiveSystemPath, isAdmin ?? Elevation.IsAdmin, _hive);
            _run = new RunContext(Writer);
            _undo = new UndoRunner(Ledger, enterTi, _undoTargets, IsDriverStorePath, _hive);
        }

        private UndoTargets DefaultUndoTargets()
        {
            // Static NVIDIA folders whether they exist right now or not (undo may need to recreate a deleted file),
            // plus the DriverStore packages that are NVIDIA display drivers today.
            var live = NvidiaPaths.NvidiaStaticDirs()
                .Concat(NvidiaPaths.GetAfterInstallRoots().Where(IsDriverStorePath))
                .Where(p => !string.IsNullOrWhiteSpace(p))
                .Select(Path.GetFullPath)
                .ToList();

            var protectedRoots = new[]
            {
                Environment.SpecialFolder.Windows,
                Environment.SpecialFolder.ProgramFiles,
                Environment.SpecialFolder.ProgramFilesX86,
                Environment.SpecialFolder.CommonApplicationData
            }.Select(Environment.GetFolderPath).Where(p => !string.IsNullOrWhiteSpace(p)).ToList();

            string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            return new UndoTargets(Path.GetFullPath(BackupRoot), live, protectedRoots,
                string.IsNullOrWhiteSpace(profile) ? null : Path.GetDirectoryName(profile), profile);
        }

        // Why the pre-install folder can't be patched, or null if it can. The data folder is the parent of the backups.
        internal string? WhyPreInstallRefused(string path) =>
            UndoPlanner.WhyPreInstallRootRefused(path, _undoTargets(),
                Path.GetDirectoryName(Path.GetFullPath(BackupRoot)) ?? BackupRoot);

        public void ApplyTaskStates(Dictionary<string, bool> states)
        {
            var defaults = TaskCatalog.GetDefaultTaskEnabledMap();
            foreach (var task in Tasks)
            {
                if (states.TryGetValue(task.Id, out bool saved))
                {
                    task.Enabled = saved;
                }
                else if (defaults.TryGetValue(task.Id, out bool def))
                {
                    task.Enabled = def;
                }
            }
        }

        public void ApplyBasicDefaults()
        {
            ApplyTaskStates(TaskCatalog.GetDefaultTaskEnabledMap());
        }

        public Dictionary<string, bool> SnapshotTaskStates()
        {
            return Tasks.ToDictionary(t => t.Id, t => t.Enabled);
        }

        // By prefix against the real DriverStore, both as written and where the path really lands: a path that
        // merely contains "\System32\DriverStore\..." (say, under a user-writable NVIDIA folder), or one whose
        // junction leads into or out of DriverStore, must never get TrustedInstaller rights.
        private bool IsDriverStorePath(string path) =>
            UndoPlanner.IsReallyUnder(path, _driverStoreRoot, PathResolver.FinalPath);

        public RunSummary Execute(RunOptions options, Action<string, LogSeverity> log)
        {
            Writer.BeginRun();
            string? refusal = PreInstallRefusal(options);
            var run = _run = new RunContext(Writer, options, refusal);

            var summary = new RunSummary { Counts = Writer.Counts };

            // Before anything else, so a refused folder never gets as far as stopping a service.
            if (refusal != null)
            {
                log($"[ERROR] Not running: the pre-install folder '{options.PreInstallPath}' was refused, {refusal}.", LogSeverity.Error);
                summary.Counts.Failed++;
                return summary;
            }

            // Also before anything gets touched: if the ledger can't be used, none of this run could be undone.
            Ledger.Load();

            var roots = GetActiveRoots(run);

            log($"Session started — {AppInfo.AppName} {AppInfo.AppVersion} (Scope: {options.Scope}, Task #6 Mode: {options.PluginMode}, _NvTopps: {(options.StopNvTopps ? "stopped" : "kept running")})", LogSeverity.Header);
            log($"Backup directory: {SessionBackup}", LogSeverity.Info);

            bool touchLiveSystem = options.Scope is TargetScope.AfterInstallOnly or TargetScope.Both;
            List<string> stoppedServices = new();

            if (touchLiveSystem && Elevation.IsAdmin())
            {
                // Running NVIDIA services can lock driver/container files during modification.
                stoppedServices = NvidiaServiceControl.StopNvidiaServices(log);
            }

            try
            {
                foreach (var t in options.SelectedTasks)
                {
                    log($"--- Running #{t.Id}: {t.Name} ---", LogSeverity.Header);
                    Writer.ActiveTaskId = t.Id;
                    try
                    {
                        bool? ran = RunTask(run, t.Id, roots, log);
                        if (ran == true) summary.TasksExecuted++;
                        else if (ran == false) summary.TasksSkipped++;
                    }
                    // Not for a failed TrustedInstaller revert: if Windows can't drop the rights, better not to ask for them again.
                    catch (Exception ex) when (ex is not TrustedInstallerRevertException)
                    {
                        Writer.Counts.Failed++;
                        log($"[ERROR] Task #{t.Id} stopped: {ex.Message}", LogSeverity.Error);
                    }
                }
            }
            finally
            {
                Writer.ActiveTaskId = "";
                if (stoppedServices.Count > 0)
                {
                    summary.ServicesRestarted = NvidiaServiceControl.StartNvidiaServices(log, stoppedServices);
                }
            }

            summary.LiveSystemModified = Writer.LiveSystemModified;
            log($"{(summary.Counts.HasProblems ? "Finished with problems" : "Completed")}: {summary.Counts}. " +
                $"Tasks run: {summary.TasksExecuted}, skipped: {summary.TasksSkipped}. Backups: {SessionBackup}",
                summary.Counts.HasProblems ? LogSeverity.Warning : LogSeverity.Header);
            if (summary.LiveSystemModified)
            {
                log("Heads up: a driver or NVIDIA App update puts these files back. Run NVTR again after updating either.", LogSeverity.Info);
            }
            if (options.StopNvTopps && options.Scope != TargetScope.PreInstallOnly && options.SelectedTasks.Any(t => t.Id == "6"))
            {
                log("Heads up: with _NvTopps stopped (#6), NVIDIA App's Automatic Tuning might not work and the Performance tab can take about 10 seconds to show its numbers. If you'd rather keep Automatic Tuning, undo all changes, check \"I use Automatic Tuning in NVIDIA App\" on Basic Mode or in Tasks and apply again.", LogSeverity.Info);
            }
            return summary;
        }

        // What Execute would do with these options right now. Goes through the same tasks, but with a writer that can
        // only read. Services stay up, and nothing gets backed up, tracked or logged. Fine to call from any thread.
        public PreviewResult Preview(RunOptions options, CancellationToken cancel = default)
        {
            var writer = new PreviewWriter(_hive, cancel);
            string? refusal = PreInstallRefusal(options);
            if (refusal != null)
            {
                writer.Counts.Failed++;
                return new PreviewResult(writer.Items, writer.Counts, Array.Empty<string>(), refusal);
            }

            cancel.ThrowIfCancellationRequested();
            var run = new RunContext(writer, options, refusal);
            var roots = GetActiveRoots(run);
            var skipped = new List<string>();
            foreach (var t in options.SelectedTasks)
            {
                cancel.ThrowIfCancellationRequested();
                writer.ActiveTaskId = t.Id;
                try
                {
                    if (RunTask(run, t.Id, roots, (_, _) => { }) == false) skipped.Add(t.Id);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    writer.TaskFailed(ex);
                }
            }
            return new PreviewResult(writer.Items, writer.Counts, skipped, null);
        }

        // true: it ran, false: skipped, null: no such task.
        internal bool? RunTask(RunContext run, string id, List<string> roots, Action<string, LogSeverity> log)
        {
            switch (id)
            {
                case "1":  RunTask1Conf(run, roots, log); return true;
                case "2":  RunTask2Json(run, roots, log); return true;
                case "3":  RunTask3Nvi(run, roots, log); return true;
                case "4":  RunTask4ArgumentsTxt(run, roots, log); return true;
                case "5":  return RunTask5McpServer(run, log);
                case "6":  return RunTask6DriverTelemetryPlugins(run, log);
                case "7":  return RunTask7InfPatch(run, log);
                case "9":  return RunTask9PostInstallRegistry(run, log);
                case "10": RunTask10TelemetryEndpoint(run, roots, log); return true;
                default:   return null;
            }
        }

        // null when these options don't use the folder, or it isn't there.
        private string? PreInstallRefusal(RunOptions options) =>
            options.Scope is TargetScope.PreInstallOnly or TargetScope.Both &&
            !string.IsNullOrWhiteSpace(options.PreInstallPath) && Directory.Exists(options.PreInstallPath)
                ? WhyPreInstallRefused(options.PreInstallPath)
                : null;

        internal List<string> GetActiveRoots(RunContext run)
        {
            var roots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            if (run.Scope is TargetScope.PreInstallOnly or TargetScope.Both)
            {
                if (!string.IsNullOrWhiteSpace(run.PreInstallPath) && Directory.Exists(run.PreInstallPath) &&
                    run.PreInstallRefusal == null)
                {
                    roots.Add(Path.GetFullPath(run.PreInstallPath));
                }
            }

            if (run.Scope is TargetScope.AfterInstallOnly or TargetScope.Both)
            {
                foreach (string r in _afterInstallRoots())
                {
                    roots.Add(r);
                }
            }

            return roots.ToList();
        }

        private bool IsLiveSystemPath(string filePath) => IsLiveSystemPath(filePath, _run.Scope, _run.PreInstallPath);

        internal static bool IsLiveSystemPath(string filePath, TargetScope scope, string preInstallPath)
        {
            // The UI passes whatever is still in the pre-install box, even when this run doesn't use it.
            if (scope == TargetScope.AfterInstallOnly) return true;

            string full = Path.GetFullPath(filePath);
            if (!string.IsNullOrWhiteSpace(preInstallPath) && Directory.Exists(preInstallPath))
            {
                string preFull = Path.GetFullPath(preInstallPath).TrimEnd('\\') + "\\";
                if (full.StartsWith(preFull, StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }
            }
            return true;
        }

        public UndoSummary UndoAllTrackedChanges(Action<string, LogSeverity> log)
        {
            bool touchesLiveSystem = Ledger.Load().Changes.Any(c => !c.Reverted && c.IsLiveSystem);
            List<string> stoppedServices = new();
            if (touchesLiveSystem && Elevation.IsAdmin())
            {
                // Same reason as apply: the containers keep some of these files locked.
                stoppedServices = NvidiaServiceControl.StopNvidiaServices(log);
            }

            var summary = new UndoSummary();
            try
            {
                summary = UndoEntries(log);
            }
            finally
            {
                if (stoppedServices.Count > 0)
                {
                    summary.ServicesRestarted = NvidiaServiceControl.StartNvidiaServices(log, stoppedServices);
                }
            }
            return summary;
        }

        public HistoryReport CheckHistory() => _undo.CheckEntries();

        internal UndoSummary UndoEntries(Action<string, LogSeverity> log) => _undo.UndoEntries(log);

        // Edits every file and says how it went. When a file (or all of them, for the types where some file always
        // has it) doesn't have the setting at all, that's worth a warning: it's how a rename by NVIDIA looks from here.
        // usuallyHasIt narrows down which files count for that second case.
        private static void EditFiles(IChangeWriter writer, string tag, string what, IEnumerable<string> files, Func<string, string, string> edit,
            Func<string, string, string?> current, Func<string, bool>? shouldHaveIt, Action<string, LogSeverity> log, string? note = null,
            Func<string, bool>? usuallyHasIt = null)
        {
            int changed = 0, already = 0, failed = 0;
            var notThere = new List<string>();
            var missing = new List<string[]>();
            foreach (string f in files)
            {
                switch (writer.EditTextFile(f, txt => edit(txt, f), txt => current(txt, f), log))
                {
                    case EditResult.Changed:
                        changed++;
                        log($"[{tag}] Updated: {f}", LogSeverity.Success);
                        break;
                    case EditResult.AlreadySet:
                        already++;
                        break;
                    case EditResult.Failed:
                        failed++;
                        break;
                    default:
                        if (usuallyHasIt?.Invoke(f) != false) notThere.Add(f);
                        if (shouldHaveIt?.Invoke(f) == true)
                        {
                            missing.Add([f]);
                            log($"[WARN] '{f}' doesn't have the setting NVTR looks for, NVIDIA may have changed it.", LogSeverity.Warning);
                        }
                        break;
                }
            }

            if (shouldHaveIt == null && notThere.Count > 0 && changed + already + failed == 0)
            {
                missing.Add([.. notThere]);
                log($"[WARN] None of the {notThere.Count} {what} file(s) has the setting NVTR looks for, NVIDIA may have changed it.", LogSeverity.Warning);
            }
            foreach (string[] paths in missing) writer.FilesUnexpected(paths);

            log($"Summary: {changed} {what} file(s) updated, {already} already set, {failed} failed.{note}",
                failed > 0 || note != null ? LogSeverity.Warning : LogSeverity.Info);
        }

        // With whatever the last run was set to.
        internal void RunTask1Conf(List<string> roots, Action<string, LogSeverity> log) => RunTask1Conf(_run, roots, log);
        internal void RunTask2Json(List<string> roots, Action<string, LogSeverity> log) => RunTask2Json(_run, roots, log);
        internal bool RunTask6DriverTelemetryPlugins(Action<string, LogSeverity> log) => RunTask6DriverTelemetryPlugins(_run, log);
        internal bool RunTask9PostInstallRegistry(Action<string, LogSeverity> log) => RunTask9PostInstallRegistry(_run, log);
        internal void RunTask10TelemetryEndpoint(List<string> roots, Action<string, LogSeverity> log) => RunTask10TelemetryEndpoint(_run, roots, log);

        private static void RunTask1Conf(RunContext run, List<string> roots, Action<string, LogSeverity> log) =>
            EditFiles(run.Writer, "CONF", ".CONF", NvidiaPaths.EnumerateFilesSafe(roots, "*.conf"),
                (txt, _) => TextEdits.Conf(txt), (txt, _) => TextEdits.ConfCurrent(txt), null, log);

        private static void RunTask2Json(RunContext run, List<string> roots, Action<string, LogSeverity> log) =>
            EditFiles(run.Writer, "JSON", ".JSON", NvidiaPaths.EnumerateFilesSafe(roots, "*.json"),
                TextEdits.Json, TextEdits.JsonCurrent, TextEdits.JsonShouldHaveIt, log);

        private static void RunTask3Nvi(RunContext run, List<string> roots, Action<string, LogSeverity> log) =>
            EditFiles(run.Writer, "NVI", ".NVI", NvidiaPaths.EnumerateFilesSafe(roots, "*.nvi"),
                (txt, _) => TextEdits.Nvi(txt), (txt, _) => TextEdits.NviCurrent(txt), null, log,
                usuallyHasIt: TextEdits.NviUsuallyHasIt);

        private static void RunTask4ArgumentsTxt(RunContext run, List<string> roots, Action<string, LogSeverity> log) =>
            EditFiles(run.Writer, "ARGS", "arguments.txt", NvidiaPaths.EnumerateFilesSafe(roots, "arguments.txt")
                    .Where(f => f.Contains("Display.NvContainer", StringComparison.OrdinalIgnoreCase)),
                (txt, _) => TextEdits.Arguments(txt), (txt, _) => TextEdits.ArgumentsCurrent(txt), null, log);

        private bool RunTask5McpServer(RunContext run, Action<string, LogSeverity> log)
        {
            if (run.Scope == TargetScope.PreInstallOnly)
            {
                log("[SKIP] Task 5 applies post-install only.", LogSeverity.Warning);
                return false;
            }

            var postRoots = _afterInstallRoots();
            int removed = 0;

            foreach (string f in NvidiaPaths.EnumerateFilesSafe(postRoots, "McpServerPlugin.dll"))
            {
                string parent = Path.GetDirectoryName(f) ?? "";
                if (parent.EndsWith(@"Plugins\aiuser", StringComparison.OrdinalIgnoreCase) && run.Writer.TryDeleteFile(f, log))
                {
                    removed++;
                    log($"[MCP] Removed: {f}", LogSeverity.Success);
                }
            }

            foreach (string f in NvidiaPaths.EnumerateFilesSafe(postRoots, "NvAppMcpServer.exe"))
            {
                string parent = Path.GetDirectoryName(f) ?? "";
                if (parent.EndsWith(@"\McpServer", StringComparison.OrdinalIgnoreCase) && run.Writer.TryDeleteFile(f, log))
                {
                    removed++;
                    log($"[MCP] Removed: {f}", LogSeverity.Success);
                }
            }

            log($"Summary: {removed} MCP file(s) removed.", LogSeverity.Info);
            return true;
        }

        private bool RunTask6DriverTelemetryPlugins(RunContext run, Action<string, LogSeverity> log)
        {
            if (run.Scope == TargetScope.PreInstallOnly)
            {
                log("[SKIP] Task 6 applies post-install only.", LogSeverity.Warning);
                return false;
            }

            string[] baseNames = PluginRegistry.PluginsToStop(run.StopNvTopps);
            if (!run.StopNvTopps && NvToppsIsStopped())
            {
                log("[WARN] _NvTopps is still stopped from an earlier run. " +
                    "To get it running again, undo all changes and then apply again.", LogSeverity.Warning);
            }

            if (run.PluginMode is PluginCleanupMode.DisableLoadOnly or PluginCleanupMode.Both)
            {
                using var serviceKey = _hive.OpenSubKey(PluginRegistry.ContainerServiceKey);
                if (serviceKey == null)
                {
                    log($"[WARN] Service key HKLM\\{PluginRegistry.ContainerServiceKey} not found.", LogSeverity.Warning);
                    run.Writer.RegistryUnexpected(PluginRegistry.ContainerServiceKey, null);
                }
                else
                {
                    foreach (string regRoot in PluginRegistry.PluginRegistryRoots)
                    {
                        // Session isn't there on a stock install, so it gets created; the other two always exist
                        // when the driver is installed, and if they don't something's off, so skip them.
                        using var parentKey = _hive.OpenSubKey(regRoot);
                        if (parentKey == null && regRoot != PluginRegistry.SessionConfigKey) continue;

                        foreach (string name in baseNames)
                        {
                            run.Writer.SetTrackedRegistryValue($@"{regRoot}\{name}", "DisableLoad", 1, RegistryValueKind.DWord, log);
                        }
                    }
                }
            }

            if (run.PluginMode is PluginCleanupMode.DeleteDllsOnly or PluginCleanupMode.Both)
            {
                var postRoots = _afterInstallRoots();
                int deleted = 0;
                foreach (string name in baseNames)
                {
                    foreach (string f in NvidiaPaths.EnumerateFilesSafe(postRoots, $"{name}.dll"))
                    {
                        if (run.Writer.TryDeleteFile(f, log))
                        {
                            deleted++;
                            log($"[DLL] Removed: {f}", LogSeverity.Success);
                        }
                    }
                }
                log($"Summary: {deleted} optional telemetry DLL(s) removed.", LogSeverity.Info);
            }

            return true;
        }

        private bool NvToppsIsStopped() => PluginRegistry.PluginRegistryRoots.Any(root =>
        {
            using var key = _hive.OpenSubKey($@"{root}\_NvTopps");
            return key?.GetValue("DisableLoad") is 1;
        });

        private bool RunTask7InfPatch(RunContext run, Action<string, LogSeverity> log)
        {
            if (run.Scope == TargetScope.AfterInstallOnly || string.IsNullOrWhiteSpace(run.PreInstallPath))
            {
                log("[SKIP] Task 7 applies pre-install only. Set a Pre-Install folder first.", LogSeverity.Warning);
                return false;
            }

            var driverDirs = NvidiaPaths.GetPreInstallDisplayDriverDirs(run.PreInstallPath);
            if (driverDirs.Count == 0)
            {
                log($"[WARN] No Display.Driver folder found under '{run.PreInstallPath}'.", LogSeverity.Warning);
                return false;
            }

            // The search follows junctions, so a Display.Driver found inside the folder can lead anywhere.
            // Each one gets the same check as the pre-install folder itself.
            driverDirs = driverDirs.Where(dir =>
            {
                string? why = WhyPreInstallRefused(dir);
                if (why != null) log($"[WARN] Skipped '{dir}': {why}.", LogSeverity.Warning);
                return why == null;
            }).ToList();
            if (driverDirs.Count == 0) return false;

            EditFiles(run.Writer, "INF", ".INF", NvidiaPaths.EnumerateFilesSafe(driverDirs, "*.inf"),
                (txt, _) => TextEdits.Inf(txt), (txt, _) => TextEdits.InfCurrent(txt), null, log,
                " NOTE: NV_DISP.CAT must be re-signed for signed driver loading.");
            return true;
        }

        private bool RunTask9PostInstallRegistry(RunContext run, Action<string, LogSeverity> log)
        {
            if (run.Scope == TargetScope.PreInstallOnly)
            {
                log("[SKIP] Task 9 applies post-install only.", LogSeverity.Warning);
                return false;
            }

            const string localSystemBase = @"SYSTEM\CurrentControlSet\Services\NVDisplay.ContainerLocalSystem\Parameters\LocalSystem";
            using var baseKey = _hive.OpenSubKey(localSystemBase);
            if (baseKey == null)
            {
                log($"[WARN] Registry base HKLM\\{localSystemBase} not found.", LogSeverity.Warning);
                run.Writer.RegistryUnexpected(localSystemBase, null);
                return false;
            }

            string[] subNames = { "NvcDispCorePlugin", "Watchdog" };
            foreach (string name in subNames)
            {
                run.Writer.SetTrackedRegistryValue($@"{localSystemBase}\{name}", "LogLevel", 0, RegistryValueKind.DWord, log);
            }

            string sessionSubKey = $@"{localSystemBase}\Watchdog\Session";
            string? currentParams = null;
            var paramKind = RegistryValueKind.String;
            using (var sessionKey = _hive.OpenSubKey(sessionSubKey, writable: false))
            {
                // DoNotExpand matters: if it's REG_EXPAND_SZ we want the raw %vars%, not the expanded paths.
                if (sessionKey?.GetValue("Parameters", null, RegistryValueOptions.DoNotExpandEnvironmentNames) is string raw)
                {
                    currentParams = raw;
                    paramKind = sessionKey.GetValueKind("Parameters");
                }
            }

            if (currentParams != null)
            {
                string updatedParams = TextEdits.WatchdogParameters(currentParams);
                if (!string.Equals(currentParams, updatedParams, StringComparison.Ordinal))
                {
                    run.Writer.SetTrackedRegistryValue(sessionSubKey, "Parameters", updatedParams, paramKind, log);
                }
                else if (TextEdits.WatchdogIsSet(currentParams))
                {
                    run.Writer.RegistryAlreadySet(sessionSubKey, "Parameters", currentParams, paramKind);
                    log($"[REG] Already set: HKLM\\{sessionSubKey}\\Parameters has -l 0", LogSeverity.Info);
                }
                else
                {
                    run.Writer.RegistryUnexpected(sessionSubKey, "Parameters");
                    log($"[WARN] HKLM\\{sessionSubKey}\\Parameters doesn't have the -l setting NVTR looks for, NVIDIA may have changed it.", LogSeverity.Warning);
                }
            }

            return true;
        }

        private static void RunTask10TelemetryEndpoint(RunContext run, List<string> roots, Action<string, LogSeverity> log) =>
            EditFiles(run.Writer, "URL", "telemetry endpoint", NvidiaPaths.EnumerateFilesSafe(roots, "NvTelemetry.json")
                    .Concat(NvidiaPaths.EnumerateFilesSafe(roots, "config.json").Where(TextEdits.IsAppWebConfig)),
                (txt, _) => TextEdits.TelemetryEndpoint(txt), (txt, _) => TextEdits.EndpointCurrent(txt),
                f => !TextEdits.IsAppWebConfig(f), log);
    }
}
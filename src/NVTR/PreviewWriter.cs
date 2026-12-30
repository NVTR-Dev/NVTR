// NVTR - Copyright (C) 2026 Exostenza and Brian (indep-arg). Technical information by m_w_h.
// SPDX-License-Identifier: GPL-3.0-only (with additional terms, see NOTICE)
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using Microsoft.Win32;

namespace NvidiaTelemetryReducer
{
    internal enum PreviewState
    {
        WillChange,
        AlreadySet,
        CantRead,
        Unexpected // not where NVTR expected it, same cases a run warns about
    }

    internal enum PreviewTarget
    {
        File,
        Registry,
        Task // the whole task stopped, so there's no path
    }

    // Before null: it isn't there yet. After null: it goes away. Both the same: already set.
    internal sealed record PreviewValue(string? Before, string? After);

    // One item is one in the run's counts.
    internal sealed record PreviewItem(string TaskId, PreviewTarget Target, PreviewState State, string Path)
    {
        // Registry only, and null when it's the key itself that's missing.
        public string? ValueName { get; init; }

        // In file order. Empty for CantRead and Unexpected.
        public IReadOnlyList<PreviewValue> Values { get; init; } = Array.Empty<PreviewValue>();

        // Registry only. BeforeKind is null when the value isn't there yet.
        public RegistryValueKind? BeforeKind { get; init; }
        public RegistryValueKind? AfterKind { get; init; }

        // When none of a task's files has the setting that's one problem, not one per file. These are the rest of them.
        public IReadOnlyList<string> OtherPaths { get; init; } = Array.Empty<string>();

        // Why it couldn't be read, as Windows says it.
        public string? Error { get; init; }
    }

    // PreInstallRefusal: a run with these options would refuse the folder and do nothing. Counts as one failed, no items.
    internal sealed record PreviewResult(
        IReadOnlyList<PreviewItem> Items,
        RunCounts Counts,
        IReadOnlyList<string> SkippedTasks,
        string? PreInstallRefusal);

    // Read only on purpose: nothing in here can write a file, the registry, a backup or the ledger. Keep it that way.
    internal sealed class PreviewWriter(RegistryKey hive, CancellationToken cancel) : IChangeWriter
    {
        private readonly List<PreviewItem> _items = new();

        public IReadOnlyList<PreviewItem> Items => _items;
        public RunCounts Counts { get; } = new();
        public string ActiveTaskId { get; set; } = "";

        public EditResult EditTextFile(string path, Func<string, string> edit, Func<string, string?> current, Action<string, LogSeverity> log)
        {
            cancel.ThrowIfCancellationRequested();
            try
            {
                string? now = null;
                var plan = TextPlan.Make(ReadFile(path), edit, txt => (now = current(txt)) != null);
                if (plan.Result == EditResult.Changed)
                {
                    Add(PreviewTarget.File, PreviewState.WillChange, path, TextChanges.Between(plan.Raw, plan.Updated));
                }
                else if (plan.Result == EditResult.AlreadySet)
                {
                    string value = TextChanges.OneLine(now!);
                    Add(PreviewTarget.File, PreviewState.AlreadySet, path, [new(value, value)]);
                }
                return plan.Result;
            }
            catch (Exception ex)
            {
                Failed(PreviewTarget.File, path, null, ex);
                return EditResult.Failed;
            }
        }

        public bool TryDeleteFile(string path, Action<string, LogSeverity> log)
        {
            cancel.ThrowIfCancellationRequested();
            try
            {
                // A run reads it for the backup before deleting it.
                using (OpenRead(path)) { }
                Add(PreviewTarget.File, PreviewState.WillChange, path, [new(Path.GetFileName(path), null)]);
                return true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Failed(PreviewTarget.File, path, null, ex);
                return false;
            }
        }

        public bool SetTrackedRegistryValue(string subKeyPath, string valueName, object newValue, RegistryValueKind newKind, Action<string, LogSeverity> log)
        {
            cancel.ThrowIfCancellationRequested();
            try
            {
                var plan = RegistryPlan.Make(hive, subKeyPath, valueName, newValue, newKind);
                Add(new PreviewItem(ActiveTaskId, PreviewTarget.Registry,
                    plan.AlreadySet ? PreviewState.AlreadySet : PreviewState.WillChange, FullKey(subKeyPath))
                {
                    ValueName = valueName,
                    Values = [new(plan.Data, plan.NewData)],
                    BeforeKind = plan.Kind,
                    AfterKind = newKind
                });
                return !plan.AlreadySet;
            }
            catch (Exception ex)
            {
                Failed(PreviewTarget.Registry, FullKey(subKeyPath), valueName, ex);
                return false;
            }
        }

        public void FilesUnexpected(string[] paths) =>
            Add(new PreviewItem(ActiveTaskId, PreviewTarget.File, PreviewState.Unexpected, paths[0]) { OtherPaths = paths[1..] });

        public void RegistryUnexpected(string subKeyPath, string? valueName) =>
            Add(new PreviewItem(ActiveTaskId, PreviewTarget.Registry, PreviewState.Unexpected, FullKey(subKeyPath)) { ValueName = valueName });

        public void RegistryAlreadySet(string subKeyPath, string valueName, string data, RegistryValueKind kind) =>
            Add(new PreviewItem(ActiveTaskId, PreviewTarget.Registry, PreviewState.AlreadySet, FullKey(subKeyPath))
            {
                ValueName = valueName,
                Values = [new(data, data)],
                BeforeKind = kind,
                AfterKind = kind
            });

        public void TaskFailed(Exception ex) => Failed(PreviewTarget.Task, "", null, ex);

        private static string FullKey(string subKeyPath) => @"HKLM\" + subKeyPath;

        private void Failed(PreviewTarget target, string path, string? valueName, Exception ex) =>
            Add(new PreviewItem(ActiveTaskId, target, PreviewState.CantRead, path) { ValueName = valueName, Error = ex.Message });

        private void Add(PreviewTarget target, PreviewState state, string path, IReadOnlyList<PreviewValue> values) =>
            Add(new PreviewItem(ActiveTaskId, target, state, path) { Values = values });

        private void Add(PreviewItem item)
        {
            _items.Add(item);
            switch (item.State)
            {
                case PreviewState.WillChange: Counts.Changed++; break;
                case PreviewState.AlreadySet: Counts.AlreadySet++; break;
                case PreviewState.CantRead:   Counts.Failed++; break;
                case PreviewState.Unexpected: Counts.Unexpected++; break;
            }
        }

        // NVIDIA's services keep running during a preview, so this can't get in their way: they can still write to
        // the file or delete it while it's open here.
        private static FileStream OpenRead(string path) =>
            new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);

        private static byte[] ReadFile(string path)
        {
            using var stream = OpenRead(path);
            using var bytes = new MemoryStream();
            stream.CopyTo(bytes);
            return bytes.ToArray();
        }
    }
}

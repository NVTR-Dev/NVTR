// NVTR - Copyright (C) 2026 Exostenza and Brian (indep-arg). Technical information by m_w_h.
// SPDX-License-Identifier: GPL-3.0-only (with additional terms, see NOTICE)
using System;
using System.Text;
using Microsoft.Win32;

namespace NvidiaTelemetryReducer
{
    // Everything a task can do. ChangeWriter does it for real, PreviewWriter only says what would happen.
    internal interface IChangeWriter
    {
        // current gives the setting when it's already right, null when the file doesn't have it.
        EditResult EditTextFile(string path, Func<string, string> edit, Func<string, string?> current, Action<string, LogSeverity> log);

        bool TryDeleteFile(string path, Action<string, LogSeverity> log);

        bool SetTrackedRegistryValue(string subKeyPath, string valueName, object newValue, RegistryValueKind newKind, Action<string, LogSeverity> log);

        // For what a task finds out without asking for a change. One problem per call, even with several files.
        void FilesUnexpected(string[] paths);
        void RegistryUnexpected(string subKeyPath, string? valueName);
        void RegistryAlreadySet(string subKeyPath, string valueName, string data, RegistryValueKind kind);
    }

    // What has to happen to a file or a registry value. Both writers go by these, so they can't disagree.
    internal sealed record TextPlan(EditResult Result, string Raw, string Updated, Encoding Encoding)
    {
        public static TextPlan Make(byte[] original, Func<string, string> edit, Func<string, bool> isSet)
        {
            string raw = ChangeWriter.DecodeText(original, out Encoding encoding);
            string updated = edit(raw);
            var result = !string.Equals(raw, updated, StringComparison.Ordinal) ? EditResult.Changed
                : isSet(raw) ? EditResult.AlreadySet
                : EditResult.NotThere;
            return new TextPlan(result, raw, updated, encoding);
        }
    }

    // Kind and Data are null when the value isn't there.
    internal sealed record RegistryPlan(bool KeyExists, RegistryValueKind? Kind, string? Data, string NewData, bool AlreadySet)
    {
        public static RegistryPlan Make(RegistryKey hive, string subKeyPath, string valueName, object newValue, RegistryValueKind newKind)
        {
            using var key = hive.OpenSubKey(subKeyPath, writable: false);
            RegistryValueKind? kind = null;
            string? data = null;
            if (key?.GetValue(valueName, null, RegistryValueOptions.DoNotExpandEnvironmentNames) is { } value)
            {
                kind = key.GetValueKind(valueName);
                data = RegistryValues.Serialize(value, kind.Value);
            }

            string newData = RegistryValues.Serialize(newValue, newKind);
            return new RegistryPlan(key != null, kind, data, newData,
                kind == newKind && string.Equals(data, newData, StringComparison.Ordinal));
        }
    }
}

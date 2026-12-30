// NVTR - Copyright (C) 2026 Exostenza and Brian (indep-arg). Technical information by m_w_h.
// SPDX-License-Identifier: GPL-3.0-only (with additional terms, see NOTICE)
namespace NvidiaTelemetryReducer.Views
{
    internal enum RowState
    {
        WillChange,
        AlreadySet,
        Changed,
        Failed,
        CantRead,
        Unexpected
    }

    // A task with its checkbox, what it does and what it found.
    internal sealed class TaskGroup : Observable
    {
        private bool _isOn = true;
        private bool _canEdit = true;
        private bool _afterRun;
        private bool _isOpen;
        private int _mode;

        public string Id { get; init; } = "";
        public string Title { get; init; } = "";
        public string Short { get; init; } = "";
        public string Where { get; init; } = "";
        public string Text { get; init; } = "";
        public string? Warning { get; init; }
        public bool LookedAt { get; set; } = true;
        public List<ChangeRow> Rows { get; } = [];

        public string Number => $"#{Id}";
        public string AccessibleName => $"{Number} {Title}";
        public string OpenName => $"What {Number} does";
        public bool HasWarning => Warning != null;
        // What someone should know before stopping _NvTopps.
        public string? Note => Rows.Find(r => r is { Active: true, Note: not null })?.Note;
        public bool HasNote => Note != null;

        // With what it does in sight.
        public bool IsOpen
        {
            get => _isOpen;
            set => Set(ref _isOpen, value);
        }

        // Only the plugins can be stopped in more than one way.
        public IReadOnlyList<TaskMode> Modes { get; private set; } = [];
        public bool HasModes => Modes.Count > 0;

        public int Mode
        {
            get => _mode;
            set
            {
                if (!Set(ref _mode, value)) return;
                foreach (var mode in Modes) mode.Refresh();
                ModeChanged?.Invoke(value);
            }
        }

        public event Action? Toggled;
        public event Action<int>? ModeChanged;

        public bool IsOn
        {
            get => _isOn;
            set
            {
                if (!Set(ref _isOn, value)) return;
                foreach (var row in Rows) row.Refresh();
                Raise();
                Toggled?.Invoke();
            }
        }

        public bool CanEdit
        {
            get => _canEdit;
            set
            {
                if (Set(ref _canEdit, value)) Raise();
            }
        }

        public bool AfterRun
        {
            get => _afterRun;
            set
            {
                if (!Set(ref _afterRun, value)) return;
                foreach (var row in Rows) row.Refresh();
                Raise();
            }
        }

        private ChangeRow? NvTopps => Rows.Find(r => r.CanBeKept);
        public bool HasTuning => NvTopps != null;

        public static string TuningHelp =>
            "With _NvTopps stopped, Automatic Tuning never finishes loading and the Performance tab takes about 10 seconds to show its numbers " +
            "(our tests, RTX 3070, driver 621.47). m_w_h's guide stops it, and so does NVTR unless you check \"I use Automatic Tuning in NVIDIA App\". " +
            "If you already applied it, undo all changes, check it and apply again. " +
            "If you keep _NvTopps, leave #10 on for its telemetry. The guide also says it has caused high CPU use and too many disk writes in the past.";

        // The same question as on Basic Mode: _NvTopps keeps loading for whoever uses Automatic Tuning.
        public bool UsesAutomaticTuning
        {
            get => NvTopps is { IsOn: false };
            set
            {
                if (NvTopps is { } row) row.IsOn = !value;
            }
        }

        // Turning it on doesn't start a plugin that's already stopped, only undo does.
        public bool CanChangeTuning => CanEdit && NvTopps is { State: not (RowState.Changed or RowState.AlreadySet) };

        // All of its rows in a couple of words, on the right of the title.
        public string Result
        {
            get
            {
                if (!LookedAt) return IsOn ? "" : "Off";
                if (Rows.Count == 0) return "Nothing found";
                if (!IsOn && !Rows.Exists(r => r.State == RowState.Changed)) return "Off";
                int Values(RowState state) => Rows.Where(r => r.State == state && (r.Active || state == RowState.Changed)).Sum(r => r.Values);
                if (Values(RowState.Failed) is > 0 and var failed) return $"{failed} failed";
                if (Values(RowState.CantRead) > 0) return "Can't read";
                if (Values(RowState.WillChange) is > 0 and var pending) return $"{pending} to change";
                if (Values(RowState.Changed) is > 0 and var changed) return $"{changed} changed";
                return Rows.Find(r => r is { Active: true, State: RowState.Unexpected })?.WhatIsMissing ?? "Already set";
            }
        }

        public bool HasNews => IsOn && Rows.Exists(r => r.Active && r.State is RowState.WillChange or RowState.Changed);
        public bool NeedsALook => Rows.Exists(r => r.NeedsALook || (r.Active && r.State == RowState.Failed));

        public TaskGroup Add(params ChangeRow[] rows)
        {
            foreach (var row in rows)
            {
                row.Group = this;
                Rows.Add(row);
            }
            return this;
        }

        public TaskGroup WithModes(string[] texts, int picked)
        {
            _mode = picked;
            Modes = [.. texts.Select((text, i) => new TaskMode(this, i, text))];
            return this;
        }

        internal void RowToggled()
        {
            Raise();
            Toggled?.Invoke();
        }

        internal void RowChanged() => Raise();
    }

    // One of the ways to do a task.
    internal sealed class TaskMode(TaskGroup group, int index, string text) : Observable
    {
        public string Text { get; } = text;
        public TaskGroup Group { get; } = group;

        public bool IsPicked
        {
            get => Group.Mode == index;
            set
            {
                if (value) Group.Mode = index;
            }
        }

        internal void Refresh() => Raise();
    }

    // One file, or one registry key (a plugin has up to three of those, Values says how many).
    internal sealed class ChangeRow : Observable
    {
        private bool _isOn = true;
        private RowState _state;

        public TaskGroup? Group { get; set; }
        // What it's matched by after a run.
        public string Key { get; init; } = "";
        public string Name { get; init; } = "";
        public string FullPath { get; init; } = "";
        // Only when another row of the task has the same name.
        public string? Folder { get; init; }
        public string Before { get; init; } = "";
        public string After { get; init; } = "";
        public string? Details { get; init; }
        public string? Note { get; init; }
        // _NvTopps, the only one that can stay as it is with its task on.
        public bool CanBeKept { get; init; }
        // What Unexpected means here: the file or key is missing, or it's there without the setting.
        public string WhatIsMissing { get; init; } = "Not found";
        public int Values { get; init; } = 1;

        public RowState State
        {
            get => _state;
            set
            {
                if (!Set(ref _state, value)) return;
                Refresh();
                Group?.RowChanged();
            }
        }

        public bool IsOn
        {
            get => _isOn;
            set
            {
                if (!Set(ref _isOn, value)) return;
                Refresh();
                Group?.RowToggled();
            }
        }

        public bool Active => IsOn && Group?.IsOn != false;
        public bool WillChange => Active && State == RowState.WillChange;
        public bool Dimmed => !Active && State != RowState.Changed;
        public bool ShowFolder => Folder != null;
        public bool NeedsALook => Active && State is (RowState.CantRead or RowState.Unexpected);

        public string SecondValue
        {
            get
            {
                if (State == RowState.Changed || WillChange) return After;
                return Group?.AfterRun == true ? Before : "";
            }
        }

        public string Status => State switch
        {
            RowState.Changed => "Changed",
            RowState.AlreadySet => "Already set",
            _ when !Active => Group?.IsOn == true ? "Kept" : "Off",
            RowState.WillChange => "Will change",
            RowState.Failed => "Failed",
            RowState.CantRead => "Can't read",
            _ => WhatIsMissing
        };

        internal void Refresh() => Raise();
    }
}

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

    // One band of the list: a task with its checkbox.
    internal sealed class TaskGroup : Observable
    {
        private bool _isOn = true;
        private bool _canEdit = true;
        private int _mode;

        public string Id { get; init; } = "";
        public string Title { get; init; } = "";
        public string Description { get; init; } = "";
        public string? Help { get; init; }
        public List<ChangeRow> Rows { get; } = [];
        public bool CanSelect { get; }

        // Only the plugins can be stopped in more than one way.
        public IReadOnlyList<string> Modes { get; init; } = [];
        public bool HasModes => Modes.Count > 0;
        public bool IsEmpty => Rows.Count == 0;

        public int Mode
        {
            get => _mode;
            set
            {
                // -1 is the dropdown going away with its row, not a choice.
                if (value >= 0 && Set(ref _mode, value)) ModeChanged?.Invoke(value);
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
                Toggled?.Invoke();
            }
        }

        public bool CanEdit
        {
            get => _canEdit;
            set => Set(ref _canEdit, value);
        }

        public TaskGroup Add(params ChangeRow[] rows)
        {
            foreach (var row in rows)
            {
                row.Group = this;
                Rows.Add(row);
            }
            return this;
        }

        internal void RowToggled() => Toggled?.Invoke();
    }

    // One file, or one registry key (a plugin has up to three of those, Values says how many).
    internal sealed class ChangeRow : Observable
    {
        private bool _isOn = true;
        private bool _afterRun;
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
        public string? NoteHelp { get; init; }
        public bool HasOwnCheck { get; init; }
        // What Unexpected means here: the file or key is missing, or it's there without the setting.
        public string WhatIsMissing { get; init; } = "Not found";
        public int Values { get; init; } = 1;
        public bool CanSelect { get; } = true;

        public RowState State
        {
            get => _state;
            set
            {
                if (Set(ref _state, value)) Refresh();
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

        // The two value columns read "Now, After" until something is applied, then "Before, Now".
        public bool AfterRun
        {
            get => _afterRun;
            set
            {
                if (Set(ref _afterRun, value)) Refresh();
            }
        }

        public bool Active => IsOn && Group?.IsOn != false;
        public bool WillChange => Active && State == RowState.WillChange;
        public bool Dimmed => !Active && State != RowState.Changed;
        public bool ShowFolder => Folder != null;
        public bool ShowNote => Note != null && Active;
        public bool NeedsALook => Active && State is (RowState.CantRead or RowState.Unexpected);

        public string SecondValue
        {
            get
            {
                if (State == RowState.Changed || WillChange) return After;
                return AfterRun ? Before : "";
            }
        }

        public string Status => State switch
        {
            RowState.Changed => "Changed",
            RowState.AlreadySet => "Already set",
            _ when !Active => "Off",
            RowState.WillChange => "Will change",
            RowState.Failed => "Failed",
            RowState.CantRead => "Can't read",
            _ => WhatIsMissing
        };

        internal void Refresh() => Raise();
    }
}

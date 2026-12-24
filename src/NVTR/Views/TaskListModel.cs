// NVTR - Copyright (C) 2026 Exostenza and Brian (indep-arg). Technical information by m_w_h.
// SPDX-License-Identifier: GPL-3.0-only (with additional terms, see NOTICE)
namespace NvidiaTelemetryReducer.Views
{
    // The list in Tasks, and the same one in Extracted installer.
    internal sealed class TaskListModel : Observable
    {
        private IReadOnlyList<TaskGroup> _groups = [];
        private object? _selected;
        private bool _afterRun;
        private bool _checking;
        private bool _settingAll;
        private bool _canEdit = true;

        public event Action? Changed;

        public IReadOnlyList<TaskGroup> Groups
        {
            get => _groups;
            set
            {
                foreach (var g in _groups) g.Toggled -= OnToggled;
                _groups = value;
                foreach (var g in _groups) g.Toggled += OnToggled;
                Lines = _groups.SelectMany(g => g.Rows.Prepend<object>(g)).ToList();
                foreach (var g in _groups) g.CanEdit = _canEdit;
                foreach (var row in Rows) row.AfterRun = _afterRun;
                _selected = null;
                Raise();
                Changed?.Invoke();
            }
        }

        // Bands and rows one after the other, which is how the list draws them.
        public IReadOnlyList<object> Lines { get; private set; } = [];

        public IEnumerable<ChangeRow> Rows => _groups.SelectMany(g => g.Rows);

        public int PendingValues => Rows.Where(r => r.WillChange).Sum(r => r.Values);

        // NVIDIA's services can have a file locked right now. A run stops them first, so it may still work.
        public bool HasUnread => Rows.Any(r => r is { Active: true, State: RowState.CantRead or RowState.Failed });

        public object? Selected
        {
            get => _selected;
            set
            {
                Set(ref _selected, value as ChangeRow);
                Raise(nameof(SelectedPath));
            }
        }

        public string SelectedPath => (_selected as ChangeRow)?.FullPath ?? "Select a row to see its full path";

        public bool Checking
        {
            get => _checking;
            set
            {
                if (Set(ref _checking, value)) Changed?.Invoke();
            }
        }

        public bool AfterRun
        {
            get => _afterRun;
            set
            {
                if (!Set(ref _afterRun, value)) return;
                foreach (var row in Rows) row.AfterRun = value;
                Raise();
            }
        }

        public string FirstHeader => _afterRun ? "Before" : "Now";
        public string SecondHeader => _afterRun ? "Now" : "After";

        // null when only some are on.
        public bool? AllOn
        {
            get => _groups.All(g => g.IsOn) ? true : _groups.Any(g => g.IsOn) ? null : false;
            set
            {
                _settingAll = true;
                foreach (var g in _groups) g.IsOn = value == true;
                _settingAll = false;
                OnToggled();
            }
        }

        public bool CanEdit
        {
            get => _canEdit;
            set
            {
                foreach (var g in _groups) g.CanEdit = value;
                Set(ref _canEdit, value);
            }
        }

        private void OnToggled()
        {
            if (_settingAll) return;
            Raise(nameof(AllOn));
            Raise(nameof(PendingValues));
            Changed?.Invoke();
        }
    }
}

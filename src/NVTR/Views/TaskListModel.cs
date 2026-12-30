// NVTR - Copyright (C) 2026 Exostenza and Brian (indep-arg). Technical information by m_w_h.
// SPDX-License-Identifier: GPL-3.0-only (with additional terms, see NOTICE)
namespace NvidiaTelemetryReducer.Views
{
    // What Tasks lists: for what's installed, for an extracted installer or for both.
    internal sealed class TaskListModel : Observable
    {
        private IReadOnlyList<TaskGroup> _groups = [];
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
                // The PC gets looked at again all the time, and that shouldn't close what someone is reading.
                var open = _groups.Where(g => g.IsOpen).Select(g => g.Id).ToHashSet();
                foreach (var g in _groups) g.Toggled -= OnToggled;
                _groups = value;
                foreach (var g in _groups)
                {
                    g.Toggled += OnToggled;
                    (g.CanEdit, g.AfterRun, g.IsOpen) = (_canEdit, _afterRun, open.Contains(g.Id));
                }
                Raise();
                Changed?.Invoke();
            }
        }

        public IEnumerable<ChangeRow> Rows => _groups.SelectMany(g => g.Rows);

        public int PendingValues => Rows.Where(r => r.WillChange).Sum(r => r.Values);

        // NVIDIA's services can have a file locked right now. A run stops them first, so it may still work.
        public bool HasUnread => Rows.Any(r => r is { Active: true, State: RowState.CantRead or RowState.Failed });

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
                foreach (var g in _groups) g.AfterRun = value;
                Raise();
            }
        }

        // "Now, After" until something is applied, then "Before, Now".
        public string FirstHeader => _afterRun ? "Before" : "Now";
        public string SecondHeader => _afterRun ? "Now" : "After";

        public bool CanEdit
        {
            get => _canEdit;
            set
            {
                foreach (var g in _groups) g.CanEdit = value;
                Set(ref _canEdit, value);
            }
        }

        public void TurnAll(bool on)
        {
            _settingAll = true;
            foreach (var g in _groups) g.IsOn = on;
            _settingAll = false;
            OnToggled();
        }

        private void OnToggled()
        {
            if (!_settingAll) Changed?.Invoke();
        }
    }
}

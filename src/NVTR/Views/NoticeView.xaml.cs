// NVTR - Copyright (C) 2026 Exostenza and Brian (indep-arg). Technical information by m_w_h.
// SPDX-License-Identifier: GPL-3.0-only (with additional terms, see NOTICE)
using System.Windows;
using System.Windows.Controls;

namespace NvidiaTelemetryReducer.Views
{
    // The box on top of Basic Mode and Tasks.
    internal partial class NoticeView : UserControl
    {
        // On one line, to leave the room to the table in Tasks.
        public static readonly DependencyProperty IsCompactProperty =
            DependencyProperty.Register(nameof(IsCompact), typeof(bool), typeof(NoticeView));

        public NoticeView()
        {
            InitializeComponent();
            // Tabbing to a button scrolls just enough to see the button, and what it's for stayed cut off above it.
            RequestBringIntoView += (_, e) =>
            {
                if (e.OriginalSource == this) return;
                e.Handled = true;
                // And the 12 of room every box has above
                BringIntoView(new Rect(0, -12, ActualWidth, ActualHeight + 12));
            };
        }

        public bool IsCompact
        {
            get => (bool)GetValue(IsCompactProperty);
            set => SetValue(IsCompactProperty, value);
        }
    }
}

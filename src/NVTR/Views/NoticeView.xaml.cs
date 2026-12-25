// NVTR - Copyright (C) 2026 Exostenza and Brian (indep-arg). Technical information by m_w_h.
// SPDX-License-Identifier: GPL-3.0-only (with additional terms, see NOTICE)
using System.Windows;
using System.Windows.Controls;

namespace NvidiaTelemetryReducer.Views
{
    // The box on top of Basic Mode and Tasks.
    internal partial class NoticeView : UserControl
    {
        public NoticeView()
        {
            InitializeComponent();
            ShowAllOf(this);
        }

        // Tabbing to a button scrolls just enough to see the button, and what it's for stayed cut off above it.
        internal static void ShowAllOf(FrameworkElement box) =>
            box.RequestBringIntoView += (_, e) =>
            {
                if (e.OriginalSource == box) return;
                e.Handled = true;
                // And the 12 of room every box has above
                box.BringIntoView(new Rect(0, -12, box.ActualWidth, box.ActualHeight + 12));
            };
    }
}

// NVTR - Copyright (C) 2026 Exostenza and Brian (indep-arg). Technical information by m_w_h.
// SPDX-License-Identifier: GPL-3.0-only (with additional terms, see NOTICE)
using System.Windows;
using System.Windows.Controls;

namespace NvidiaTelemetryReducer.Views
{
    internal partial class TaskListView : UserControl
    {
        private const double NarrowBelow = 1034;

        public TaskListView()
        {
            InitializeComponent();
            SizeChanged += (_, e) =>
            {
                bool narrow = e.NewSize.Width < NarrowBelow;
                Resources["BeforeWidth"] = new GridLength(narrow ? 232 : 250);
                Resources["AfterWidth"] = new GridLength(narrow ? 184 : 214);
                Resources["StatusWidth"] = new GridLength(narrow ? 106 : 112);
            };
        }
    }
}

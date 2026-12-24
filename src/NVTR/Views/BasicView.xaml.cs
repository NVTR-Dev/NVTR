// NVTR - Copyright (C) 2026 Exostenza and Brian (indep-arg). Technical information by m_w_h.
// SPDX-License-Identifier: GPL-3.0-only (with additional terms, see NOTICE)
using System.Windows;
using System.Windows.Controls;

namespace NvidiaTelemetryReducer.Views
{
    internal partial class BasicView : UserControl
    {
        // Below this the page only fits with tighter spacing.
        private const double CompactBelow = 524;

        public static readonly DependencyProperty IsCompactProperty =
            DependencyProperty.Register(nameof(IsCompact), typeof(bool), typeof(BasicView));

        public BasicView()
        {
            InitializeComponent();
            SizeChanged += (_, e) => IsCompact = e.NewSize.Height < CompactBelow;
        }

        public bool IsCompact
        {
            get => (bool)GetValue(IsCompactProperty);
            set => SetValue(IsCompactProperty, value);
        }
    }
}

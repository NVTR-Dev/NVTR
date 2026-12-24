// NVTR - Copyright (C) 2026 Exostenza and Brian (indep-arg). Technical information by m_w_h.
// SPDX-License-Identifier: GPL-3.0-only (with additional terms, see NOTICE)
using System.Windows;
using System.Windows.Controls;

namespace NvidiaTelemetryReducer.Ui
{
    internal partial class InstallerView : UserControl
    {
        public InstallerView()
        {
            InitializeComponent();
            DataContextChanged += (_, e) =>
            {
                if (e.NewValue is not ShellModel model) return;
                model.PropertyChanged += (_, _) => ShowPart(model);
                ShowPart(model);
            };
        }

        private void ShowPart(ShellModel model)
        {
            StepsPage.Visibility = model.HasInstallerFolder ? Visibility.Collapsed : Visibility.Visible;
            ListPage.Visibility = model.HasInstallerFolder ? Visibility.Visible : Visibility.Collapsed;
        }
    }
}

// NVTR - Copyright (C) 2026 Exostenza and Brian (indep-arg). Technical information by m_w_h.
// SPDX-License-Identifier: GPL-3.0-only (with additional terms, see NOTICE)
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;

namespace NvidiaTelemetryReducer.Views
{
    internal partial class ShellView : UserControl
    {
        private readonly ShellModel _model;

        public ShellView(ShellModel model)
        {
            InitializeComponent();
            _model = model;
            DataContext = model;

            BasicTab.Checked += (_, _) => _model.Page = ShellPage.Basic;
            TasksTab.Checked += (_, _) => _model.Page = ShellPage.Tasks;
            InstallerTab.Checked += (_, _) => _model.Page = ShellPage.Installer;

            PropertyChangedEventManager.AddHandler(model, (_, _) => ShowPage(), "");
            PropertyChangedEventManager.AddHandler(model.Tasks, (_, _) => ShowPage(), "");
            PropertyChangedEventManager.AddHandler(model.Installer, (_, _) => ShowPage(), "");
            ShowPage();
        }

        private void ShowPage()
        {
            BasicTab.IsChecked = _model.Page == ShellPage.Basic;
            TasksTab.IsChecked = _model.Page == ShellPage.Tasks;
            InstallerTab.IsChecked = _model.Page == ShellPage.Installer;

            BasicPage.Visibility = Visible(_model.Page == ShellPage.Basic);
            TasksPage.Visibility = Visible(_model.Page == ShellPage.Tasks);
            InstallerPage.Visibility = Visible(_model.Page == ShellPage.Installer);

            // Basic Mode has the card and the driver in its own panel.
            PcLabel.Visibility = Visible(_model.Page == ShellPage.Tasks);
            // A restore point doesn't cover an extracted folder.
            RestorePointBox.Visibility = _model.Page == ShellPage.Installer && !_model.AlsoInstalled ? Visibility.Hidden : Visibility.Visible;
            if (PathText.Text != _model.SelectedPath) PathText.Text = _model.SelectedPath;
        }

        private static Visibility Visible(bool yes) => yes ? Visibility.Visible : Visibility.Collapsed;
    }
}

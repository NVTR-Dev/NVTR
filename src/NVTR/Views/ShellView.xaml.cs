// NVTR - Copyright (C) 2026 Exostenza and Brian (indep-arg). Technical information by m_w_h.
// SPDX-License-Identifier: GPL-3.0-only (with additional terms, see NOTICE)
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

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
            LogTab.Checked += (_, _) => _model.Page = ShellPage.Log;

            PreviewKeyDown += OnPreviewKeyDown;

            PropertyChangedEventManager.AddHandler(model, (_, _) => ShowPage(), "");
            PropertyChangedEventManager.AddHandler(model.Tasks, (_, _) => ShowPage(), "");
            PropertyChangedEventManager.AddHandler(model.Installer, (_, _) => ShowPage(), "");
            ShowPage();
        }

        // Ctrl+Tab from anywhere, and the arrows when a tab has the focus.
        private void OnPreviewKeyDown(object sender, KeyEventArgs e)
        {
            bool ctrlTab = e.Key == Key.Tab && Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
            bool onTabs = Keyboard.FocusedElement is RadioButton;
            int step = ctrlTab ? (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? -1 : 1)
                : onTabs && e.Key == Key.Right ? 1
                : onTabs && e.Key == Key.Left ? -1
                : 0;
            if (step == 0) return;

            RadioButton[] tabs = [BasicTab, TasksTab, InstallerTab, LogTab];
            var next = tabs[((int)_model.Page + step + tabs.Length) % tabs.Length];
            next.IsChecked = true;
            next.Focus();
            e.Handled = true;
        }

        private void ShowPage()
        {
            BasicTab.IsChecked = _model.Page == ShellPage.Basic;
            TasksTab.IsChecked = _model.Page == ShellPage.Tasks;
            InstallerTab.IsChecked = _model.Page == ShellPage.Installer;
            LogTab.IsChecked = _model.Page == ShellPage.Log;

            BasicPage.Visibility = Visible(_model.Page == ShellPage.Basic);
            TasksPage.Visibility = Visible(_model.Page == ShellPage.Tasks);
            InstallerPage.Visibility = Visible(_model.Page == ShellPage.Installer);
            LogPage.Visibility = Visible(_model.Page == ShellPage.Log);

            // The log has its own buttons in the same place.
            ApplyBar.Visibility = _model.Page == ShellPage.Log ? Visibility.Hidden : Visibility.Visible;
            LogBar.Visibility = Visible(_model.Page == ShellPage.Log);

            // Basic Mode has the card and the driver in its own panel.
            PcLabel.Visibility = Visible(_model.Page == ShellPage.Tasks);
            // A restore point doesn't cover an extracted folder.
            RestorePointBox.Visibility = _model.Page == ShellPage.Installer && !_model.AlsoInstalled ? Visibility.Hidden : Visibility.Visible;
            if (PathText.Text != _model.SelectedPath) PathText.Text = _model.SelectedPath;
        }

        private static Visibility Visible(bool yes) => yes ? Visibility.Visible : Visibility.Collapsed;
    }
}

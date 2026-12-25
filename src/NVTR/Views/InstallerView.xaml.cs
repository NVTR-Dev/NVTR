// NVTR - Copyright (C) 2026 Exostenza and Brian (indep-arg). Technical information by m_w_h.
// SPDX-License-Identifier: GPL-3.0-only (with additional terms, see NOTICE)
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace NvidiaTelemetryReducer.Views
{
    internal partial class InstallerView : UserControl
    {
        private string? _tried;

        public InstallerView()
        {
            InitializeComponent();
            BrowseButton.Click += (_, _) => PickFolder?.Invoke();
            ChangeFolderButton.Click += (_, _) => PickFolder?.Invoke();
            ClearFolderButton.Click += (_, _) => FolderTyped?.Invoke("");
            // A path can be pasted too.
            FolderBox.KeyDown += (_, e) =>
            {
                if (e.Key == Key.Enter) UseTyped();
            };
            FolderBox.LostKeyboardFocus += (_, e) =>
            {
                // Not the same one twice: the message saying it can't be used takes the focus away too.
                if (FolderBox.Text.Trim().Length > 0 && FolderBox.Text != _tried && e.NewFocus != BrowseButton) UseTyped();
            };
            DataContextChanged += (_, e) =>
            {
                if (e.NewValue is not ShellModel model) return;
                model.PropertyChanged += (_, _) => ShowPart(model);
                ShowPart(model);
            };
        }

        public event Action? PickFolder;
        public event Action<string>? FolderTyped;

        private void UseTyped()
        {
            _tried = FolderBox.Text;
            FolderTyped?.Invoke(_tried);
        }

        private void ShowPart(ShellModel model)
        {
            if (model.HasInstallerFolder)
            {
                // Empty for when it's cleared, or the same folder couldn't be typed again.
                FolderBox.Clear();
                _tried = null;
            }
            StepsPage.Visibility = model.HasInstallerFolder ? Visibility.Collapsed : Visibility.Visible;
            ListPage.Visibility = model.HasInstallerFolder ? Visibility.Visible : Visibility.Collapsed;
        }
    }
}

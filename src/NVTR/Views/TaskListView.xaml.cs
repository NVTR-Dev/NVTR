// NVTR - Copyright (C) 2026 Exostenza and Brian (indep-arg). Technical information by m_w_h.
// SPDX-License-Identifier: GPL-3.0-only (with additional terms, see NOTICE)
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace NvidiaTelemetryReducer.Views
{
    internal partial class TaskListView : UserControl
    {
        private const double NarrowBelow = 900;

        private ShellModel? _model;
        private string _shown = "";
        // What was typed last. If it can't be used it stays there, to fix it.
        private string? _tried;

        public TaskListView()
        {
            InitializeComponent();
            SizeChanged += (_, e) =>
            {
                // As much as their longest values need, and the rest is for the names
                bool narrow = e.NewSize.Width < NarrowBelow;
                Resources["BeforeWidth"] = new GridLength(narrow ? 232 : 242);
                Resources["AfterWidth"] = new GridLength(narrow ? 150 : 178);
            };
            // The rows are square and the box isn't
            Scroll.SizeChanged += (_, e) => Scroll.Clip = new RectangleGeometry(new Rect(e.NewSize), 3, 3);
            AddHandler(ButtonBase.ClickEvent, new RoutedEventHandler(OnClick));
            // A path can be pasted too.
            FolderBox.KeyDown += (_, e) =>
            {
                if (e.Key == Key.Enter) UseTyped();
            };
            FolderBox.LostKeyboardFocus += (_, e) =>
            {
                // Not the same one twice: the message saying it can't be used takes the focus away too.
                if (FolderBox.Text != _tried && e.NewFocus != BrowseButton && e.NewFocus != ClearFolderButton) UseTyped();
            };
            DataContextChanged += (_, e) =>
            {
                if (e.NewValue is not ShellModel model) return;
                _model = model;
                model.PropertyChanged += (_, _) => ShowFolder(model.InstallerFolder);
                ShowFolder(model.InstallerFolder);
            };
        }

        public event Action? PickFolder;
        public event Action<string>? FolderTyped;
        public event Action? DefaultsPressed;

        // Anywhere on the task's line, not only on its arrow.
        private void OnBandClick(object sender, MouseButtonEventArgs e)
        {
            if (sender is FrameworkElement { DataContext: TaskGroup task }) task.IsOpen = !task.IsOpen;
        }

        private void OnClick(object sender, RoutedEventArgs e)
        {
            switch (e.OriginalSource)
            {
                case Button { Tag: "on" }: _model?.List.TurnAll(true); break;
                case Button { Tag: "off" }: _model?.List.TurnAll(false); break;
                case Button { Tag: "defaults" }: DefaultsPressed?.Invoke(); break;
                case Button b when b == BrowseButton: PickFolder?.Invoke(); break;
                case Button b when b == ClearFolderButton:
                    _tried = null;
                    FolderBox.Clear();
                    FolderTyped?.Invoke("");
                    break;
            }
        }

        private void UseTyped()
        {
            if (FolderBox.IsReadOnly || FolderBox.Text.Trim() == _shown) return;
            _tried = FolderBox.Text;
            FolderTyped?.Invoke(_tried);
        }

        private void ShowFolder(string folder)
        {
            if (folder == _shown) return;
            _shown = folder;
            if (folder.Length == 0 && _tried != null) return;
            _tried = null;
            FolderBox.Text = folder;
        }
    }
}

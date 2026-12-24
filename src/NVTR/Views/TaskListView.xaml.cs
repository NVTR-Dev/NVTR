// NVTR - Copyright (C) 2026 Exostenza and Brian (indep-arg). Technical information by m_w_h.
// SPDX-License-Identifier: GPL-3.0-only (with additional terms, see NOTICE)
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace NvidiaTelemetryReducer.Views
{
    internal partial class TaskListView : UserControl
    {
        private const double NarrowBelow = 1034;

        public TaskListView()
        {
            InitializeComponent();
            List.PreviewKeyDown += OnPreviewKeyDown;
            SizeChanged += (_, e) =>
            {
                bool narrow = e.NewSize.Width < NarrowBelow;
                Resources["BeforeWidth"] = new GridLength(narrow ? 232 : 250);
                Resources["AfterWidth"] = new GridLength(narrow ? 184 : 214);
                Resources["StatusWidth"] = new GridLength(narrow ? 106 : 112);
            };
        }

        // Tab goes from checkbox to checkbox. The arrows go line by line, so the rows without one can be picked too.
        private void OnPreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (Keyboard.FocusedElement is not (CheckBox or ListBoxItem) || Keyboard.FocusedElement is not DependencyObject from) return;
            int at = List.ItemContainerGenerator.IndexFromContainer(List.ContainerFromElement(from) ?? from);
            if (e.Key == Key.Space && from is ListBoxItem { DataContext: ChangeRow { HasOwnCheck: true, Group.CanEdit: true } row })
            {
                row.IsOn = !row.IsOn;
                e.Handled = true;
                return;
            }

            int last = List.Items.Count - 1;
            int to = e.Key switch
            {
                // From the header's checkbox, at is -1.
                Key.Down => Math.Min(at + 1, last),
                Key.Up => at - 1,
                Key.Home => 0,
                Key.End => last,
                _ => -2
            };
            if (to == -2) return;
            e.Handled = true;
            if (to < 0 || to == at || List.ItemContainerGenerator.ContainerFromIndex(to) is not ListBoxItem line) return;
            if (line.DataContext is ChangeRow)
            {
                line.IsSelected = true;
                line.Focus();
            }
            else
            {
                line.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
            }
            line.BringIntoView();
        }
    }
}

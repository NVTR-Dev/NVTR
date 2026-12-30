// NVTR - Copyright (C) 2026 Exostenza and Brian (indep-arg). Technical information by m_w_h.
// SPDX-License-Identifier: GPL-3.0-only (with additional terms, see NOTICE)
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace NvidiaTelemetryReducer.Views
{
    internal partial class ShellView : UserControl
    {
        // Below this the sidebar only fits with a smaller logo.
        private const double ShortBelow = 704;

        private readonly ShellModel _model;
        private readonly RadioButton[] _nav;
        private readonly UIElement[] _pages;

        public ShellView(ShellModel model)
        {
            InitializeComponent();
            _model = model;
            DataContext = model;
            VersionLabel.Text = AppInfo.AppVersion;
            AdminLabel.Text = model.IsAdmin ? "Running as administrator" : "Not running as administrator";
            AdminLabel.SetResourceReference(ForegroundProperty, model.IsAdmin ? "Ui.New" : "Ui.Warn");

            // Same order as ShellPage.
            _nav = [BasicNav, TasksNav, TargetsNav, LogNav, SettingsNav];
            _pages = [BasicPage, TasksPage, TargetsPage, LogPage, SettingsPage];
            foreach (var item in _nav) item.Checked += (_, _) => _model.Page = (ShellPage)Array.IndexOf(_nav, item);

            SizeChanged += (_, e) =>
            {
                bool isShort = e.NewSize.Height < ShortBelow;
                Logo.Width = Logo.Height = isShort ? 96 : 148;
                foreach (var item in _nav) item.Height = isShort ? 38 : 42;
            };
            PreviewKeyDown += OnPreviewKeyDown;
            PropertyChangedEventManager.AddHandler(model, (_, _) => ShowPage(), "");
            ShowPage();
        }

        // Ctrl+Tab from anywhere, and the arrows when a page's name has the focus.
        private void OnPreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key is Key.Left or Key.Right && Keyboard.FocusedElement is RadioButton choice && Array.IndexOf(_nav, choice) < 0)
            {
                e.Handled = FocusChoice(choice, e.Key == Key.Right ? 1 : -1);
                return;
            }
            bool ctrlTab = e.Key == Key.Tab && Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
            bool onNav = Array.IndexOf(_nav, Keyboard.FocusedElement) >= 0;
            int step = ctrlTab ? (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? -1 : 1)
                : onNav && e.Key == Key.Down ? 1
                : onNav && e.Key == Key.Up ? -1
                : 0;
            if (step == 0) return;

            var next = _nav[((int)_model.Page + step + _nav.Length) % _nav.Length];
            next.IsChecked = true;
            next.Focus();
            e.Handled = true;
        }

        // The ScrollViewer around them keeps the arrows for itself, so they never got to the other choices.
        // Space picks the one with the focus.
        private static bool FocusChoice(RadioButton from, int step)
        {
            DependencyObject? group = from;
            while (group != null && KeyboardNavigation.GetTabNavigation(group) != KeyboardNavigationMode.Once) group = VisualTreeHelper.GetParent(group);
            if (group == null) return false;

            var choices = Below(group).OfType<RadioButton>().ToList();
            for (int i = choices.IndexOf(from) + step; i >= 0 && i < choices.Count; i += step)
            {
                if (choices[i].Focus()) break;
            }
            return true;
        }

        private static IEnumerable<DependencyObject> Below(DependencyObject parent)
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            {
                var child = VisualTreeHelper.GetChild(parent, i);
                yield return child;
                foreach (var deeper in Below(child)) yield return deeper;
            }
        }

        private void ShowPage()
        {
            for (int i = 0; i < _nav.Length; i++)
            {
                _nav[i].IsChecked = i == (int)_model.Page;
                _pages[i].Visibility = Visible(i == (int)_model.Page);
            }
            // After a run the green box on these two pages has it
            ServicesButton.Visibility = Visible(_model.Page == ShellPage.Targets || (_model.Page is ShellPage.Basic or ShellPage.Tasks && !_model.RestartNeeded));
            // Basic Mode has its own two, next to what they do.
            UndoButton.Visibility = PrimaryButton.Visibility = Visible(_model.Page == ShellPage.Tasks);
            CheckButton.Visibility = Visible(_model.Page == ShellPage.Targets);
            ResetButton.Visibility = Visible(_model.Page == ShellPage.Settings);
            PcLabel.Visibility = Visible(_model.Page == ShellPage.Basic);
            LogFileButton.Visibility = LogClearButton.Visibility = LogCopyButton.Visibility = Visible(_model.Page == ShellPage.Log);
        }

        private static Visibility Visible(bool yes) => yes ? Visibility.Visible : Visibility.Collapsed;
    }
}

// NVTR - Copyright (C) 2026 Exostenza and Brian (indep-arg). Technical information by m_w_h.
// SPDX-License-Identifier: GPL-3.0-only (with additional terms, see NOTICE)
using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media.Imaging;

namespace NvidiaTelemetryReducer.Views
{
    // What every NVTR window has in common: colors, font and title bar.
    internal abstract class ThemedWindow : Window
    {
        protected ThemedWindow()
        {
            SetResourceReference(BackgroundProperty, "Ui.Chrome");
            SetResourceReference(ForegroundProperty, "Ui.Text");
            SetResourceReference(FontFamilyProperty, "Ui.Font");
            Icon = BitmapFrame.Create(new Uri("pack://application:,,,/NvidiaTelemetryReducer;component/Assets/nvtr.ico"));
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;
            Theme.Changed += PaintTitleBar;
        }

        private void PaintTitleBar() => Theme.PaintTitleBar(this);

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            PaintTitleBar();
        }

        protected override void OnClosed(EventArgs e)
        {
            Theme.Changed -= PaintTitleBar;
            base.OnClosed(e);
        }

        // On a small or very scaled screen the usual size may not fit.
        protected void SetSize(double width, double height, double minWidth, double minHeight)
        {
            var screen = SystemParameters.WorkArea;
            Width = Math.Min(width, screen.Width);
            Height = Math.Min(height, screen.Height);
            MinWidth = Math.Min(minWidth, screen.Width);
            MinHeight = Math.Min(minHeight, screen.Height);
        }

        protected static TextBlock Text(string text, string style = "Ui.Paragraph", double top = 0)
        {
            var block = new TextBlock { Text = text, Margin = new Thickness(0, top, 0, 0) };
            block.SetResourceReference(StyleProperty, style);
            return block;
        }

        protected static TextBlock SoftText(string text, double top = 0)
        {
            var block = Text(text, top: top);
            block.SetResourceReference(TextBlock.ForegroundProperty, "Ui.Soft");
            return block;
        }

        protected static Button MakeButton(string text, Action click, bool main = false)
        {
            var button = new Button { Content = text, Margin = new Thickness(8, 0, 0, 0) };
            button.SetResourceReference(StyleProperty, main ? "Ui.MainButton" : "Ui.PlainButton");
            button.Click += (_, _) => click();
            return button;
        }

        // Read only, but it can still be selected and copied.
        protected static T TextArea<T>(T box, string name) where T : TextBoxBase
        {
            box.SetResourceReference(StyleProperty, "Ui.TextArea");
            AutomationProperties.SetName(box, name);
            return box;
        }

        protected static Border Framed(UIElement child)
        {
            var frame = new Border { BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(4), Child = child };
            frame.SetResourceReference(Border.BorderBrushProperty, "Ui.Frame");
            frame.SetResourceReference(Border.BackgroundProperty, "Ui.List");
            return frame;
        }

        // The same 16 of margin and 12 between things as the main window.
        protected static Grid Page(UIElement body, UIElement? note, params Button[] buttons)
        {
            var page = new Grid { Margin = new Thickness(16) };
            page.RowDefinitions.Add(new RowDefinition());
            page.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            page.Children.Add(body);

            var bar = new DockPanel { Margin = new Thickness(0, 12, 0, 0), Height = 34 };
            var right = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (var button in buttons) right.Children.Add(button);
            DockPanel.SetDock(right, Dock.Right);
            bar.Children.Add(right);
            if (note is FrameworkElement text)
            {
                text.VerticalAlignment = VerticalAlignment.Center;
                bar.Children.Add(text);
            }
            else
            {
                bar.LastChildFill = false;
            }
            Grid.SetRow(bar, 1);
            page.Children.Add(bar);
            return page;
        }

        protected void Open(string target)
        {
            try
            {
                Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, $"Could not open:\n{target}\n\n{ex.Message}", "Open failed",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }
    }
}

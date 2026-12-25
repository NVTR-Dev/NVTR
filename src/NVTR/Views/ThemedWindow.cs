// NVTR - Copyright (C) 2026 Exostenza and Brian (indep-arg). Technical information by m_w_h.
// SPDX-License-Identifier: GPL-3.0-only (with additional terms, see NOTICE)
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace NvidiaTelemetryReducer.Views
{
    // What every NVTR window has in common: colors, font, text size and title bar.
    internal abstract class ThemedWindow : Window
    {
        // What Windows adds around the content
        private const double FrameWidth = 16, FrameHeight = 39;

        private double _scale = Theme.TextScale;
        private Size _least;
        // The size it would have if the screen was big enough, and the one it got
        private Size _wanted, _given;

        protected ThemedWindow()
        {
            SetResourceReference(BackgroundProperty, "Ui.Chrome");
            SetResourceReference(ForegroundProperty, "Ui.Text");
            SetResourceReference(FontFamilyProperty, "Ui.Font");
            Icon = BitmapFrame.Create(new Uri("pack://application:,,,/NvidiaTelemetryReducer;component/Assets/nvtr.ico"));
            // The content does its own rounding. Out here it would round to the pixels of the text size, which aren't real ones.
            UseLayoutRounding = false;
            SnapsToDevicePixels = true;
            Theme.Changed += OnThemeChanged;
        }

        // The same color as what's right under it.
        protected virtual string TitleBarColor => "Ui.Chrome";

        private void OnThemeChanged()
        {
            Theme.PaintTitleBar(this, TitleBarColor);
            Rescale();
        }

        protected override void OnContentChanged(object oldContent, object newContent)
        {
            base.OnContentChanged(oldContent, newContent);
            (newContent as FrameworkElement)?.SetResourceReference(LayoutTransformProperty, "Ui.TextScale");
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            Theme.PaintTitleBar(this, TitleBarColor);
            Theme.RoundToPixels(this);
        }

        // Moved to a monitor with another scale. WPF is still in the middle of it here, so ours goes after.
        protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
        {
            base.OnDpiChanged(oldDpi, newDpi);
            if (_scale != 1) Dispatcher.BeginInvoke(() => Theme.RoundToPixels(this), DispatcherPriority.Loaded);
        }

        protected override void OnClosed(EventArgs e)
        {
            Theme.Changed -= OnThemeChanged;
            base.OnClosed(e);
        }

        // The ones that open from the menus, all the same size.
        protected void OpenOverOwner()
        {
            SetSize(820, 620, 760, 420);
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
        }

        // On a small or very scaled screen the usual size may not fit.
        protected void SetSize(double width, double height, double minWidth, double minHeight)
        {
            _least = new Size(minWidth, minHeight);
            _wanted = Scaled(new Size(width, height), _scale);
            Fit(SystemParameters.WorkArea);
        }

        private void Fit(Rect screen)
        {
            var least = Scaled(_least, _scale);
            // The minimum goes to 0 first, or it wouldn't let the window get smaller.
            MinWidth = MinHeight = 0;
            _given = new Size(Math.Min(_wanted.Width, screen.Width), Math.Min(_wanted.Height, screen.Height));
            (Width, Height) = (_given.Width, _given.Height);
            MinWidth = Math.Min(least.Width, screen.Width);
            MinHeight = Math.Min(least.Height, screen.Height);
        }

        // Only the content grows, the frame is Windows' own. The questions only know their width and send 0 for the height,
        // and a size below zero is an exception.
        internal static Size Scaled(Size window, double by) =>
            new(Math.Max(0, (window.Width - FrameWidth) * by + FrameWidth), Math.Max(0, (window.Height - FrameHeight) * by + FrameHeight));

        internal static bool Fits(Size least, int textSize, Size screen) =>
            Scaled(least, textSize / 100.0) is var size && size.Width <= screen.Width && size.Height <= screen.Height;

        // The biggest one up to the one asked for. 100 always counts as fitting.
        internal static int BiggestThatFits(Size least, int textSize, Size screen) =>
            Theme.TextSizes.LastOrDefault(s => s <= textSize && Fits(least, s, screen), 100);

        // For when the text size changes with the window open.
        private void Rescale()
        {
            double before = _scale;
            _scale = Theme.TextScale;
            if (before == _scale || new WindowInteropHelper(this).Handle == IntPtr.Zero) return;
            Theme.RoundToPixels(this);

            var now = new Size(ActualWidth, ActualHeight);
            // A window that had to be cut to fit the screen goes back to its real size, unless someone resized it since.
            bool same = Math.Abs(now.Width - _given.Width) < 1 && Math.Abs(now.Height - _given.Height) < 1;
            _wanted = Scaled(Scaled(same ? _wanted : now, 1 / before), _scale);
            var screen = Screen();
            var middle = new Point(Left + now.Width / 2, Top + now.Height / 2);
            Fit(screen);
            if (WindowState != WindowState.Normal) return;
            Left = Math.Clamp(Math.Round(middle.X - _given.Width / 2), screen.Left, screen.Right - _given.Width);
            Top = Math.Clamp(Math.Round(middle.Y - _given.Height / 2), screen.Top, screen.Bottom - _given.Height);
        }

        // The part of the screen without the taskbar, on whichever screen the window is.
        protected Rect Screen()
        {
            var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
            var hwnd = new WindowInteropHelper(this).Handle;
            if (PresentationSource.FromVisual(this) is not { CompositionTarget.TransformFromDevice: var toUnits } ||
                !GetMonitorInfo(MonitorFromWindow(hwnd, 2), ref info)) return SystemParameters.WorkArea;
            return new Rect(toUnits.Transform(new Point(info.Left, info.Top)), toUnits.Transform(new Point(info.Right, info.Bottom)));
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MonitorInfo
        {
            public int Size, FullLeft, FullTop, FullRight, FullBottom, Left, Top, Right, Bottom, Flags;
        }

        [DllImport("user32.dll")]
        private static extern IntPtr MonitorFromWindow(IntPtr hwnd, int flags);

        [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);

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

        // Without the margin the cup would be 8 to the right of everything else.
        protected Button CoffeeButton()
        {
            var button = new Button { Margin = new Thickness(-8, 0, 0, 0) };
            button.SetResourceReference(StyleProperty, "Ui.Coffee");
            button.Click += (_, _) => Open(AppInfo.SupportUrl);
            return button;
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

        // Room above and below that scrolls with the text. As padding of the box it would cut the text off before the edge,
        // and as padding of the page the box doesn't look at it.
        internal static Section Roomy(FlowDocument document)
        {
            var inside = new Section { Padding = new Thickness(0, 12, 0, 14) };
            document.PagePadding = new Thickness(0);
            document.Blocks.Add(inside);
            return inside;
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
            var page = new Grid { Margin = new Thickness(16), UseLayoutRounding = true };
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
                if (text is TextBlock) (text.VerticalAlignment, text.Margin) = (VerticalAlignment.Center, new Thickness(0, 0, 0, 1.05));
                bar.Children.Add(text);
            }
            else
            {
                bar.LastChildFill = false;
            }
            Grid.SetRow(bar, 1);
            page.Children.Add(bar);
            // The margin of whatever gets scaled doesn't grow, so it has to be one further in.
            return new Grid { Children = { page }, UseLayoutRounding = false };
        }

        protected void Open(string target)
        {
            try
            {
                Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                AskWindow.Show(this, $"Could not open:\n{target}\n\n{ex.Message}", "Open failed",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }
    }
}

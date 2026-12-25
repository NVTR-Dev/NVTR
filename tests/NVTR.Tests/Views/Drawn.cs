// NVTR - Copyright (C) 2026 Exostenza and Brian (indep-arg). Technical information by m_w_h.
// SPDX-License-Identifier: GPL-3.0-only (with additional terms, see NOTICE)
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using NvidiaTelemetryReducer.Views;

namespace NVTR.Tests.Views;

// Lays the window's content out off screen, at any size and scale, so tests can measure it and save it as a PNG.
internal sealed class Drawn
{
    private readonly Border _root;
    private readonly double _scale, _rounding;

    // What the text size makes of one unit
    public double Text { get; }

    private Drawn(FrameworkElement view, string theme, double width, double height, double scale, double text)
    {
        (_scale, _rounding, Text) = (scale, scale * text, text);
        _root = new Border { Child = view, Width = width, Height = height };
        _root.SetResourceReference(Border.BackgroundProperty, "Ui.Chrome");
        _root.SetResourceReference(TextElement.ForegroundProperty, "Ui.Text");
        _root.SetResourceReference(TextElement.FontFamilyProperty, "Ui.Font");
        _root.UseLayoutRounding = false;
        // The same two things the real window does for the text size
        if (text != 1) view.LayoutTransform = new ScaleTransform(text, text);
        foreach (string file in new[] { theme, "Styles" })
        {
            _root.Resources.MergedDictionaries.Add(new ResourceDictionary
            {
                Source = new Uri($"pack://application:,,,/NvidiaTelemetryReducer;component/Views/Theme/{file}.xaml")
            });
        }
        Settle();
    }

    public static void Run(ShellModel model, Action<Drawn> check, string theme = "Dark", double width = 1080, double height = 740, double scale = 1, double text = 1) =>
        Run(() => new ShellView(model), check, theme, width, height, scale, text: text);

    // The window never gets shown, only what's inside.
    public static void RunWindow(Func<System.Windows.Window> make, Action<Drawn> check, string theme = "Dark", double scale = 1, double text = 1)
    {
        double width = 0, height = 0;
        Run(() =>
        {
            var window = make();
            // The questions are as high as what they say
            (width, height) = ((window.Width - 16) * text, (double.IsNaN(window.Height) ? 170 : window.Height - 39) * text);
            var content = (FrameworkElement)window.Content;
            window.Content = null;
            return content;
        }, check, theme, 0, 0, scale, () => new Size(width, height), text);
    }

    private static void Run(Func<FrameworkElement> make, Action<Drawn> check, string theme, double width, double height, double scale, Func<Size>? size = null, double text = 1)
    {
        OnStaThread(() =>
        {
            var view = make();
            var area = size?.Invoke() ?? new Size(width, height);
            check(new Drawn(view, theme, area.Width, area.Height, scale, text));
        });
    }

    // WPF needs its own kind of thread, and xUnit's aren't.
    public static void OnStaThread(Action run)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                _ = System.IO.Packaging.PackUriHelper.UriSchemePack;
                run();
            }
            catch (Exception ex)
            {
                failure = ex;
            }
            finally
            {
                Dispatcher.CurrentDispatcher.InvokeShutdown();
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure != null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
    }

    public void Settle()
    {
        for (int i = 0; i < 3; i++)
        {
            _root.Measure(new Size(_root.Width, _root.Height));
            _root.Arrange(new Rect(0, 0, _root.Width, _root.Height));
            _root.UpdateLayout();
            // Without this WPF rounds to the pixels of whatever screen the tests run on. The app gets it from its manifest,
            // but here it has to be repeated for whatever the last pass added.
            VisualTreeHelper.SetRootDpi(_root, new DpiScale(_rounding, _rounding));
            Theme.StartOver(_root);
            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.Loaded);
        }
    }

    public Visual Root => _root;
    public double Width => _root.Width;
    public double Height => _root.Height;

    // Gives it a real window, never shown, so the keyboard focus works.
    public HwndSource Attach() => new(new HwndSourceParameters("NVTR tests", (int)_root.Width, (int)_root.Height)
    {
        WindowStyle = unchecked((int)0x80000000)
    }) { RootVisual = _root };

    public void UseHighContrast()
    {
        _root.Resources.MergedDictionaries[0] = Theme.HighContrast();
        Settle();
    }

    // Menus open in a window of their own, so this puts what one would show in place of the page.
    public void OpenMenu(string name)
    {
        var item = AllMenus(All<MenuItem>()).First(m => ((string)m.Header).Replace("_", "", StringComparison.Ordinal) == name);
        if (item.Parent is MenuItem above) OpenMenu(((string)above.Header).Replace("_", "", StringComparison.Ordinal));
        item.ApplyTemplate();
        var popup = (System.Windows.Controls.Primitives.Popup)item.Template.FindName("PART_Popup", item);
        var frame = (Border)popup.Child;
        popup.Child = null;
        // The real window fills in the themes and the sizes
        var items = item.HasItems ? item.Items.Cast<Control>().ToList() : [new MenuItem { Header = "Same as Windows", IsChecked = true }, new MenuItem { Header = "125%" }];
        item.Items.Clear();
        var list = new StackPanel();
        foreach (var one in items)
        {
            if (one is MenuItem) one.SetResourceReference(FrameworkElement.StyleProperty, "Ui.MenuItem");
            list.Children.Add(one);
        }
        frame.Child = list;
        // In the app it gets this from the view it belongs to
        frame.UseLayoutRounding = true;
        _root.Child = frame;
        Settle();
    }

    private static IEnumerable<MenuItem> AllMenus(IEnumerable<MenuItem> menus) =>
        menus.SelectMany(m => AllMenus(m.Items.OfType<MenuItem>()).Prepend(m));

    public object Resource(string key) => _root.FindResource(key);

    public IEnumerable<T> All<T>() where T : DependencyObject => Below(_root).OfType<T>();

    public FrameworkElement Named(string name) =>
        All<FrameworkElement>().First(e => e.Name == name && e.TemplatedParent == null);

    public Rect Box(FrameworkElement e) => e.TransformToAncestor(_root).TransformBounds(new Rect(e.RenderSize));

    public Rect Box(string name) => Box(Named(name));

    public IEnumerable<Line> Lines() =>
        from t in All<TextBlock>()
        where t.Text.Length > 0 && IsShown(t) && t.ActualWidth > 0
        let at = t.TranslatePoint(new Point(t.Padding.Left, t.Padding.Top), _root)
        select new Line(t.Text, at.X, Math.Round((at.Y + t.BaselineOffset * Text) * _scale) / _scale, t.ActualWidth, t);

    public Line LineOf(string text) => Lines().First(l => l.Text == text);

    private static bool IsShown(UIElement e)
    {
        for (DependencyObject? d = e; d != null; d = VisualTreeHelper.GetParent(d))
        {
            if (d is UIElement { Visibility: not Visibility.Visible }) return false;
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

    public BitmapSource Pixels()
    {
        var bitmap = new RenderTargetBitmap((int)Math.Round(_root.Width * _scale), (int)Math.Round(_root.Height * _scale),
            96 * _scale, 96 * _scale, PixelFormats.Pbgra32);
        bitmap.Render(_root);
        return bitmap;
    }

    public void Save(string path)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(Pixels()));
        using var file = File.Create(path);
        encoder.Save(file);
        File.WriteAllLines(Path.ChangeExtension(path, ".txt"), Lines().Select(l =>
            FormattableString.Invariant($"{l.Text}|{l.Left:0.0}|{l.Baseline:0.0}|{l.Width:0.0}|{l.Element.FontSize}")));
    }

    internal sealed record Line(string Text, double Left, double Baseline, double Width, TextBlock Element);
}

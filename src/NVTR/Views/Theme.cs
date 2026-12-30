// NVTR - Copyright (C) 2026 Exostenza and Brian (indep-arg). Technical information by m_w_h.
// SPDX-License-Identifier: GPL-3.0-only (with additional terms, see NOTICE)
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Win32;

namespace NvidiaTelemetryReducer.Views
{
    // These names go in settings.json, so they can't change.
    internal enum ThemeChoice { Windows, Light, Dark, Onyx }

    // The colors and the text size of every window. Unless someone picks a theme, it follows the light or dark setting
    // in Windows, also when it changes with NVTR open.
    internal static class Theme
    {
        internal static readonly int[] TextSizes = [100, 110, 125, 150];

        private static ResourceDictionary? _resources;
        private static ThemeChoice _choice;

        public static event Action? Changed;

        public static bool IsLight { get; private set; }

        // 1 is the normal size
        public static double TextScale { get; internal set; } = 1;

        public static void Start(Application app)
        {
            _resources = app.Resources;
            Use(_resources);
            SystemEvents.UserPreferenceChanged += (_, _) => app.Dispatcher.BeginInvoke(Refresh);
            EventManager.RegisterClassHandler(typeof(ToolTip), ToolTip.OpenedEvent, new RoutedEventHandler((tip, _) => RoundToPixels((Visual)tip)));
        }

        public static void Pick(ThemeChoice choice, int textSize)
        {
            // No app, no colors to change: that's the tests
            if (_resources == null) return;
            (_choice, TextScale) = (choice, textSize / 100.0);
            var scale = new ScaleTransform(TextScale, TextScale);
            scale.Freeze();
            _resources["Ui.TextScale"] = scale;
            Refresh();
        }

        private static void Refresh()
        {
            Use(_resources!);
            Changed?.Invoke();
        }

        // WPF rounds everything to whole pixels, but it only counts the scale set in Windows. With the text size on top,
        // the lines would end up between two pixels and look blurry, so this gives it both.
        internal static void RoundToPixels(Visual inside)
        {
            if (PresentationSource.FromVisual(inside) is not { CompositionTarget.TransformToDevice: var screen, RootVisual: { } root }) return;
            var both = new DpiScale(screen.M11 * TextScale, screen.M22 * TextScale);
            if (VisualTreeHelper.GetDpi(root).Equals(both)) return;
            VisualTreeHelper.SetRootDpi(root, both);
            StartOver(root);
        }

        // Whatever keeps its size would also keep the old rounding.
        internal static void StartOver(DependencyObject from)
        {
            if (from is Border border)
            {
                // It also keeps the pen it drew its line with, thickness included, until the color changes.
                border.SetCurrentValue(Border.BorderBrushProperty, null);
                border.InvalidateProperty(Border.BorderBrushProperty);
            }
            if (from is UIElement element)
            {
                element.InvalidateMeasure();
                element.InvalidateVisual();
            }
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(from); i++) StartOver(VisualTreeHelper.GetChild(from, i));
        }

        internal static ThemeChoice ParseChoice(string? saved) =>
            Enum.TryParse(saved, out ThemeChoice choice) && Enum.IsDefined(choice) ? choice : ThemeChoice.Windows;

        internal static string FileFor(ThemeChoice choice, bool windowsUsesLight) => choice switch
        {
            ThemeChoice.Windows => windowsUsesLight ? "Light" : "Dark",
            _ => choice.ToString()
        };

        private static void Use(ResourceDictionary resources)
        {
            string file = FileFor(_choice, WindowsUsesLight());
            IsLight = SystemParameters.HighContrast ? Luma(SystemColors.WindowColor) > 127 : file == "Light";
            var colors = SystemParameters.HighContrast ? HighContrast() : Load(file);
            if (resources.MergedDictionaries.Count == 0)
            {
                resources.MergedDictionaries.Add(colors);
                resources.MergedDictionaries.Add(Load("Styles"));
            }
            else
            {
                resources.MergedDictionaries[0] = colors;
            }
        }

        internal static ResourceDictionary Load(string name) =>
            new() { Source = new Uri($"pack://application:,,,/NvidiaTelemetryReducer;component/Views/Theme/{name}.xaml") };

        private static bool WindowsUsesLight()
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Themes\Personalize");
                return key?.GetValue("AppsUseLightTheme") is not 0;
            }
            catch
            {
                return false;
            }
        }

        private static double Luma(Color c) => 0.299 * c.R + 0.587 * c.G + 0.114 * c.B;

        // Whoever turns this on picked their own colors, so those are the only ones to use.
        internal static ResourceDictionary HighContrast()
        {
            var colors = new ResourceDictionary();
            void Add(Color color, params string[] keys)
            {
                var brush = new SolidColorBrush(color);
                brush.Freeze();
                foreach (string key in keys) colors["Ui." + key] = brush;
            }
            Add(SystemColors.WindowColor, "Chrome", "Side", "List", "Band", "Hover", "Button", "ButtonHover", "ButtonDown", "WarnBack");
            Add(SystemColors.WindowTextColor, "LogoMask", "LogoLine", "Text", "Soft", "Line", "Frame", "Rule", "ButtonLine", "GreenLine", "New", "Warn", "WarnLine", "Bad");
            Add(SystemColors.HighlightColor, "Green", "GreenHover", "GreenDown", "Amber", "AmberHover", "AmberDown", "NavPick");
            Add(SystemColors.HighlightTextColor, "OnGreen", "OnAmber", "OnNavPick");
            return colors;
        }

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        public static void PaintTitleBar(Window window, string color)
        {
            if (new WindowInteropHelper(window).Handle is var hwnd && hwnd == IntPtr.Zero) return;
            try
            {
                // Title bar colors are cosmetic: an older Windows just ignores them, so the result is dropped.
                int dark = IsLight ? 0 : 1;
                _ = DwmSetWindowAttribute(hwnd, 20, ref dark, sizeof(int));
                if (window.TryFindResource(color) is SolidColorBrush { Color: var c })
                {
                    int bgr = c.R | c.G << 8 | c.B << 16;
                    _ = DwmSetWindowAttribute(hwnd, 35, ref bgr, sizeof(int));
                }
            }
            catch { }
        }
    }
}

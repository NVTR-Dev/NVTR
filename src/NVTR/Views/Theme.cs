// NVTR - Copyright (C) 2026 Exostenza and Brian (indep-arg). Technical information by m_w_h.
// SPDX-License-Identifier: GPL-3.0-only (with additional terms, see NOTICE)
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Win32;

namespace NvidiaTelemetryReducer.Views
{
    // Follows the light or dark setting in Windows, also when it changes with NVTR open.
    internal static class Theme
    {
        public static event Action? Changed;

        public static bool IsLight { get; private set; }

        public static void Start(Application app)
        {
            Use(app.Resources);
            SystemEvents.UserPreferenceChanged += (_, _) => app.Dispatcher.BeginInvoke(() =>
            {
                Use(app.Resources);
                Changed?.Invoke();
            });
        }

        private static void Use(ResourceDictionary resources)
        {
            IsLight = SystemParameters.HighContrast ? Luma(SystemColors.WindowColor) > 127 : WindowsUsesLight();
            var colors = SystemParameters.HighContrast ? HighContrast() : Load(IsLight ? "Light" : "Dark");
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
            Add(SystemColors.WindowColor, "Chrome", "List", "Band", "Hover", "Selected", "Button");
            Add(SystemColors.WindowTextColor, "Text", "Soft", "Line", "Frame", "Rule", "ButtonLine", "New", "Warn", "Bad");
            Add(SystemColors.HighlightColor, "Green");
            Add(SystemColors.HighlightTextColor, "OnGreen");
            return colors;
        }

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        public static void PaintTitleBar(Window window)
        {
            if (new WindowInteropHelper(window).Handle is var hwnd && hwnd == IntPtr.Zero) return;
            try
            {
                // Title bar colors are cosmetic: an older Windows just ignores them, so the result is dropped.
                int dark = IsLight ? 0 : 1;
                _ = DwmSetWindowAttribute(hwnd, 20, ref dark, sizeof(int));
                if (window.TryFindResource("Ui.Chrome") is SolidColorBrush { Color: var c })
                {
                    int bgr = c.R | c.G << 8 | c.B << 16;
                    _ = DwmSetWindowAttribute(hwnd, 35, ref bgr, sizeof(int));
                }
            }
            catch { }
        }
    }
}

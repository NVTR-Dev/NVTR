// NVTR - Copyright (C) 2026 Exostenza and Brian (indep-arg). Technical information by m_w_h.
// SPDX-License-Identifier: GPL-3.0-only (with additional terms, see NOTICE)
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace NvidiaTelemetryReducer.Views
{
    // Letters come with some room at the sides, and an E has more on its left than an s on its right. Centering the text
    // with that included leaves it off to one side, so this centers what's actually drawn.
    internal sealed class InkCentered : Decorator
    {
        protected override Size ArrangeOverride(Size arrangeSize)
        {
            if (Child is TextBlock { Text.Length: > 0 } text)
            {
                var drawn = new FormattedText(text.Text, CultureInfo.CurrentUICulture, text.FlowDirection,
                    new Typeface(text.FontFamily, text.FontStyle, text.FontWeight, text.FontStretch), text.FontSize, Brushes.Black,
                    VisualTreeHelper.GetDpi(text).PixelsPerDip);
                var ink = drawn.BuildGeometry(default).Bounds;
                text.RenderTransform = ink.IsEmpty ? Transform.Identity : new TranslateTransform((drawn.Width - ink.Left - ink.Right) / 2, 0);
            }
            return base.ArrangeOverride(arrangeSize);
        }
    }
}

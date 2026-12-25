// NVTR - Copyright (C) 2026 Exostenza and Brian (indep-arg). Technical information by m_w_h.
// SPDX-License-Identifier: GPL-3.0-only (with additional terms, see NOTICE)
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace NvidiaTelemetryReducer.Views
{
    internal sealed record FolderList(string Title, IReadOnlyList<string> Paths, string WhenEmpty);

    // Where NVTR looks, and where it keeps its own things.
    internal sealed class FoldersWindow : ThemedWindow
    {
        public FoldersWindow(IEnumerable<FolderList> lists, Action openData, Action openBackups)
        {
            Title = "Folders";
            OpenOverOwner();

            var body = new StackPanel { Margin = new Thickness(16, 12, 16, 14) };
            foreach (var list in lists)
            {
                body.Children.Add(Text(list.Title, "Ui.Strong", body.Children.Count == 0 ? 0 : 18));
                if (list.Paths.Count == 0)
                {
                    var none = SoftText(list.WhenEmpty, -2);
                    // As far from the next title as a path would be
                    none.Margin = new Thickness(0, -2, 0, 4);
                    body.Children.Add(none);
                    continue;
                }
                var box = new TextBox { Text = string.Join("\n", list.Paths), IsReadOnly = true, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) };
                AutomationProperties.SetName(box, list.Title);
                box.SetResourceReference(StyleProperty, "Ui.PlainText");
                body.Children.Add(box);
            }

            var scroll = new ScrollViewer { Content = body };
            scroll.SetResourceReference(StyleProperty, "Ui.Scroll");
            var close = MakeButton("Close", Close);
            close.IsCancel = true;
            Content = Page(Framed(scroll), null, MakeButton("Open NVTR's folder", openData), MakeButton("Open backups", openBackups), close);
        }
    }
}

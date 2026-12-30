// NVTR - Copyright (C) 2026 Exostenza and Brian (indep-arg). Technical information by m_w_h.
// SPDX-License-Identifier: GPL-3.0-only (with additional terms, see NOTICE)
using System.Media;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace NvidiaTelemetryReducer.Views
{
    // MessageBox with NVTR's colors, since Windows' own is always white. Same buttons, sounds and answers.
    internal sealed class AskWindow : ThemedWindow
    {
        private MessageBoxResult _answer;

        internal AskWindow(string text, string title, MessageBoxButton buttons, MessageBoxImage image)
        {
            Title = AppInfo.AppName;
            Width = Scaled(new Size(496, 0), Theme.TextScale).Width;
            SizeToContent = SizeToContent.Height;
            MaxHeight = SystemParameters.WorkArea.Height;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;

            var words = new StackPanel();
            var heading = Text(title, "Ui.Strong");
            heading.TextWrapping = TextWrapping.Wrap;
            words.Children.Add(heading);
            words.Children.Add(Text(text, top: 6));

            var icon = new TextBlock
            {
                Text = image switch { MessageBoxImage.Error => "\uE783", MessageBoxImage.Warning => "\uE7BA", MessageBoxImage.Question => "\uE9CE", _ => "\uE946" },
                FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
                FontSize = 20,
                // Level with the title. The triangle is drawn a bit lower than the round ones.
                Margin = new Thickness(0, image == MessageBoxImage.Warning ? 0.45 : 0.65, 14, 0),
                UseLayoutRounding = false,
                VerticalAlignment = VerticalAlignment.Top
            };
            icon.SetResourceReference(TextBlock.ForegroundProperty,
                image switch { MessageBoxImage.Error => "Ui.Bad", MessageBoxImage.Warning => "Ui.Warn", _ => "Ui.Soft" });

            var body = new DockPanel { Margin = new Thickness(0, 4, 0, 8) };
            body.Children.Add(icon);
            body.Children.Add(words);
            var scroll = new ScrollViewer { Content = body };
            scroll.SetResourceReference(StyleProperty, "Ui.Scroll");

            // Closing it any other way counts as the last one.
            (string Text, MessageBoxResult Answer)[] choices = buttons switch
            {
                MessageBoxButton.YesNo => [("Yes", MessageBoxResult.Yes), ("No", MessageBoxResult.No)],
                MessageBoxButton.OKCancel => [("OK", MessageBoxResult.OK), ("Cancel", MessageBoxResult.Cancel)],
                _ => [("OK", MessageBoxResult.OK)]
            };
            _answer = choices[^1].Answer;
            var made = choices.Select((choice, i) =>
            {
                var button = MakeButton(choice.Text, () =>
                {
                    _answer = choice.Answer;
                    Close();
                }, main: i == 0);
                button.IsDefault = i == 0;
                button.IsCancel = i == choices.Length - 1;
                return button;
            }).ToArray();
            Content = Page(scroll, null, made);

            FocusManager.SetFocusedElement(this, made[0]);
            // Works in Windows' own too, and it's handy for reporting an error.
            CommandBindings.Add(new CommandBinding(ApplicationCommands.Copy, (_, _) =>
            {
                try { Clipboard.SetText($"{title}\n\n{text}"); }
                catch { /* Some other program has the clipboard, nothing to do about it */ }
            }));
            Loaded += (_, _) => (image switch
            {
                MessageBoxImage.Error => SystemSounds.Hand,
                MessageBoxImage.Warning => SystemSounds.Exclamation,
                MessageBoxImage.Question => SystemSounds.Question,
                _ => SystemSounds.Asterisk
            }).Play();
        }

        public static MessageBoxResult Show(Window owner, string text, string title, MessageBoxButton buttons, MessageBoxImage image)
        {
            var window = new AskWindow(text, title, buttons, image) { Owner = owner };
            window.ShowDialog();
            return window._answer;
        }
    }
}

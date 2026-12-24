// NVTR - Copyright (C) 2026 Exostenza and Brian (indep-arg). Technical information by m_w_h.
// SPDX-License-Identifier: GPL-3.0-only (with additional terms, see NOTICE)
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace NvidiaTelemetryReducer.Views
{
    internal sealed class AboutWindow : ThemedWindow
    {
        internal const string LicenseText = """
            NVTR - NVIDIA App & Driver Telemetry Reducer
            Copyright (C) 2026 Exostenza and Brian (indep-arg)
            Technical information supplied by m_w_h (Source: https://www.reddit.com/r/nvidia/comments/1ya4riv/game_ready_studio_driver_62147_faqdiscussion/19u49wxxko6w2/)
            GitHub: https://github.com/NVTR-Dev/NVTR
            Official discussion: https://forums.guru3d.com/threads/nvidia-telemetry-logging-reducer.462827/

            This program is free software: you can redistribute it and/or modify it under the terms of the GNU General Public License version 3 as published by the Free Software Foundation (GPL-3.0-only), with the additional terms in the NOTICE file.

            This program is distributed in the hope that it will be useful, but WITHOUT ANY WARRANTY; without even the implied warranty of MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the GNU General Public License for more details: https://www.gnu.org/licenses/gpl-3.0.html

            Additional terms (GPL-3.0 section 7):
            1. Keep the attribution "NVTR by Exostenza and Brian (indep-arg). Technical information by m_w_h" and the source link above.
            2. Modified versions must be clearly marked as modified and must not be presented as the original NVTR or as endorsed by its authors.
            3. No rights are granted to use the names "NVTR", "NVTR Exostenza Edition" or the authors' names for a modified version or to promote one.

            Releases up to v0.0.4 were published under the MIT License and remain available under it.
            """;

        public AboutWindow()
        {
            Title = "About NVTR";
            SetSize(780, 620, 620, 420);
            WindowStartupLocation = WindowStartupLocation.CenterOwner;

            var logo = Framed(new Border
            {
                CornerRadius = new CornerRadius(3),
                Background = new ImageBrush(new BitmapImage(new Uri("pack://application:,,,/NvidiaTelemetryReducer;component/Assets/nvtr_logo.jpg")))
            });
            logo.Width = logo.Height = 132;
            logo.Margin = new Thickness(0, 0, 20, 0);

            var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            words.Children.Add(Text(AppInfo.AppName, "Ui.Title"));
            words.Children.Add(SoftText(AppInfo.AppVersion, 4));
            words.Children.Add(Text($"NVTR by {AppInfo.Developers}. Technical information by {AppInfo.InfoCredit}.", top: 10));
            var source = new Button { Content = $"{AppInfo.InfoCredit}'s guide on Reddit", HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 6, 0, 0) };
            source.SetResourceReference(StyleProperty, "Ui.Link");
            source.Click += (_, _) => Open(AppInfo.SourceCreditUrl);
            words.Children.Add(source);

            var top = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
            top.Children.Add(logo);
            top.Children.Add(words);

            var warning = Text("No warranty, use it at your own risk. Editing .INF files without re-signing NV_DISP.CAT, deleting DLLs or editing the registry can break your driver install, so make a restore point first.");
            warning.Margin = new Thickness(0, 0, 0, 12);

            var terms = new TextBox { Text = LicenseText, IsReadOnly = true, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(16, 12, 16, 14) };
            terms.SetResourceReference(StyleProperty, "Ui.PlainText");
            AutomationProperties.SetName(terms, "License");
            var scroll = new ScrollViewer { Content = terms };
            scroll.SetResourceReference(StyleProperty, "Ui.Scroll");
            var license = Framed(scroll);

            var body = new DockPanel();
            DockPanel.SetDock(top, Dock.Top);
            DockPanel.SetDock(warning, Dock.Top);
            body.Children.Add(top);
            body.Children.Add(warning);
            body.Children.Add(license);

            var close = MakeButton("Close", Close);
            close.IsCancel = true;
            Content = Page(body, CoffeeButton(),
                MakeButton("GitHub", () => Open(AppInfo.GitHubUrl)),
                MakeButton("Guru3D thread", () => Open(AppInfo.Guru3DUrl)),
                close);
        }
    }
}

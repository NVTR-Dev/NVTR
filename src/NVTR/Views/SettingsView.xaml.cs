// NVTR - Copyright (C) 2026 Exostenza and Brian (indep-arg). Technical information by m_w_h.
// SPDX-License-Identifier: GPL-3.0-only (with additional terms, see NOTICE)
using System.Windows;
using System.Windows.Controls;

namespace NvidiaTelemetryReducer.Views
{
    internal partial class SettingsView : UserControl
    {
        internal const string License = """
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

        public SettingsView()
        {
            InitializeComponent();
            CreditText.Text = $"NVTR by {AppInfo.Developers}. Technical information by {AppInfo.InfoCredit}.";
            LicenseText.Text = License;
            foreach (var (link, text, url) in new[]
            {
                (SourceLink, "reddit.com/r/nvidia", AppInfo.SourceCreditUrl),
                (GitHubLink, "github.com/NVTR-Dev/NVTR", AppInfo.GitHubUrl),
                (ThreadLink, "forums.guru3d.com", AppInfo.Guru3DUrl)
            })
            {
                (link.Content, link.ToolTip) = (text, url);
                link.Click += (_, _) => LinkPressed?.Invoke(url);
            }
        }

        public event Action<string>? LinkPressed;

        // One radio button for each. The ones that don't fit on this screen can't be picked, see refresh.
        public static Action Choices<T>(Panel panel, IEnumerable<(string Text, T Value)> choices, Func<T> current, Action<T> pick, Func<T, bool> canPick)
        {
            var items = choices.Select(c => (Item: new RadioButton { Content = c.Text }, c.Value)).ToList();
            bool marking = false;
            void Mark()
            {
                marking = true;
                foreach (var (item, value) in items)
                {
                    item.IsChecked = Equals(value, current());
                    item.IsEnabled = canPick(value);
                }
                marking = false;
            }
            foreach (var (item, value) in items)
            {
                item.SetResourceReference(StyleProperty, "Ui.Radio");
                if (panel.Children.Count > 0) item.Margin = new Thickness(24, 0, 0, 0);
                panel.Children.Add(item);
                // Not Click: a screen reader picks one without clicking it.
                item.Checked += (_, _) =>
                {
                    if (!marking) pick(value);
                };
            }
            Mark();
            return Mark;
        }
    }
}

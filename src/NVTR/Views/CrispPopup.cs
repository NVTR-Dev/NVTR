// NVTR - Copyright (C) 2026 Exostenza and Brian (indep-arg). Technical information by m_w_h.
// SPDX-License-Identifier: GPL-3.0-only (with additional terms, see NOTICE)
using System.Windows.Controls.Primitives;

namespace NvidiaTelemetryReducer.Views
{
    // A popup is a window of its own, so it needs telling about the text size too.
    internal sealed class CrispPopup : Popup
    {
        protected override void OnOpened(EventArgs e)
        {
            if (Child != null) Theme.RoundToPixels(Child);
            base.OnOpened(e);
        }
    }
}

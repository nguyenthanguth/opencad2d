using System;
using System.Collections.Generic;

namespace OpenCAD2D
{
    // What tools show over a drawing for a while (OpenCAD2D.Mgd's TransientManager): drawn by the window over everything
    // of the drawing, and by nothing else, so that it is never saved, picked, snapped, plotted or counted in the extents.
    internal static class CadTransients
    {
        /// <summary>Gives what is shown over a drawing now, the lowest first; null where no tool shows anything.</summary>
        internal static Func<CadDocument, IReadOnlyList<CadTransient>> Shown { get; set; }
    }

    // One thing shown over a drawing.
    internal sealed class CadTransient
    {
        internal IReadOnlyList<DisplayItem2> Items { get; set; }

        /// <summary>Whether it is drawn highlighted, as a selected object is.</summary>
        internal bool Highlight { get; set; }
    }
}

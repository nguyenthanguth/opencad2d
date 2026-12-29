using System;
using System.Collections.Generic;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    // A grip a tool's GripOverrule gave (OpenCAD2D.Mgd): what the window asks of it beside where it is.
    internal abstract class CadToolGrip
    {
        // The base point of its grip edit where it is not the grip itself.
        internal virtual GeoPoint2? BasePoint => null;

        // Whether a click on it opens its menu in place of a grip edit.
        internal virtual bool ClickOpensMenu => false;

        // The words shown with the cursor on it; null for none.
        internal abstract string Tooltip { get; }

        // The cursor has come to rest on it.
        internal abstract void Hovered(CadDocument document);

        // It is clicked: true where the tool has done what the click does, and no grip edit is to start.
        internal abstract bool Clicked(CadDocument document);

        // The items of its menu, its modes and the tool's own; empty for none.
        internal abstract IReadOnlyList<CadToolGripItem> Menu(CadDocument document);

        // What the tool draws in place of the square; null for the square.
        internal abstract IReadOnlyList<DisplayItem2> Picture(
            CadDocument document,
            double unitsPerPixel,
            int gripSize,
            bool hover,
            bool hot
        );
    }

    // One item of a tool grip's menu.
    internal sealed class CadToolGripItem
    {
        internal string Text { get; set; }

        /// <summary>What choosing it does before anything else.</summary>
        internal Action Choose { get; set; }

        /// <summary>Whether a grip edit of the grip follows.</summary>
        internal bool Stretches { get; set; }
    }
}

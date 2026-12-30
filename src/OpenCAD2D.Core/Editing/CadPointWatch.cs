using System.Collections.Generic;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    // What follows the cursor for a tool (OpenCAD2D.Mgd's Editor.PointFilter, PointMonitor and Rollover). While no tool
    // listens, Current is null and the cursor goes its way.
    internal abstract class CadPointWatch
    {
        /// <summary>Gets or sets what watches now; null where nothing does.</summary>
        internal static CadPointWatch Current { get; set; }

        // The cursor moved, or a point is about to be taken.
        internal abstract CadPointSeen See(CadCommandSession session, CadPointAt at);

        // The cursor moved onto another object.
        internal abstract void Rolled(CadCommandSession session, string handle);
    }

    internal sealed class CadPointAt
    {
        /// <summary>Where the cursor is.</summary>
        internal GeoPoint2 Raw { get; set; }

        /// <summary>The point snaps, ortho and polar make of it.</summary>
        internal GeoPoint2 Computed { get; set; }

        internal CadSnapKind Snap { get; set; }

        /// <summary>How near an object must come to be under the cursor, in drawing units; 0 where no view is known.</summary>
        internal double Aperture { get; set; }

        internal double UnitsPerPixel { get; set; }

        /// <summary>Whether the point is taken, not only shown.</summary>
        internal bool Taken { get; set; }

        internal bool Typed { get; set; }
    }

    internal sealed class CadPointSeen
    {
        /// <summary>The point to show or take.</summary>
        internal GeoPoint2 Point { get; set; }

        /// <summary>Whether a point taken is to be asked for again.</summary>
        internal bool Retry { get; set; }

        internal string ToolTip { get; set; }

        /// <summary>What the tool draws until the cursor moves again.</summary>
        internal IReadOnlyList<DisplayItem2> Items { get; set; }
    }
}

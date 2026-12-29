using System;
using System.Collections.Generic;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    // What stands between an entity and how it is drawn: a tool's DrawableOverrule (OpenCAD2D.Mgd). Only the lists that are
    // looked at ask it (screen, plot, pictures); picking, snaps and extents read the lists of the objects themselves. While
    // nothing overrules, Current is null and those lists are the only ones there are.
    internal abstract class CadDrawOverrules
    {
        private static int s_revision;
        private static volatile CadDrawOverrules s_current;

        /// <summary>Gets what overrules now; null where nothing does.</summary>
        internal static CadDrawOverrules Current => s_current;

        /// <summary>Gets a number that changes whenever what overrules does: every list it drew is made again then.</summary>
        internal static int Revision => s_revision;

        /// <summary>Gets or sets what tells that Esc was pressed while an overrule draws, which the window sets; null without one.</summary>
        internal static Func<bool> EscapeAsked { get; set; }

        /// <summary>Puts what overrules now; null where nothing does.</summary>
        internal static void Set(CadDrawOverrules overrules)
        {
            s_current = overrules;
            s_revision++;
        }

        /// <summary>
        /// Gives what is drawn for an entity, in the order it is drawn; null where it is drawn as it is.
        /// </summary>
        internal abstract CadDrawnParts Draw(DxfEntity entity, CadOverruleContext context);
    }

    // What is drawn for an entity, and what is done once it is drawn.
    internal sealed class CadDrawnParts
    {
        internal IReadOnlyList<CadDrawnPart> Parts { get; set; }

        internal Action Done { get; set; }
    }

    // Where an overrule is asked to draw.
    internal sealed class CadOverruleContext
    {
        internal CadDocument Document { get; set; }

        internal DxfDatabase Database { get; set; }

        /// <summary>The transformation of the block the entity stands in; the identity for one of the space.</summary>
        internal Affine2 Model { get; set; }

        internal bool InBlock { get; set; }

        internal bool IsPlot { get; set; }

        /// <summary>Set where Esc stopped the overrule: no other is asked for the rest of the list.</summary>
        internal bool Stopped { get; set; }
    }

    // One thing an overrule draws: an entity (the object itself, a copy of it looking otherwise, or a shape of no drawing),
    // a ring filled in the look of an entity, or a picture.
    internal sealed class CadDrawnPart
    {
        internal DxfEntity Entity { get; set; }

        /// <summary>The transformation in the plane the part is drawn under; null for none.</summary>
        internal Affine2? Under { get; set; }

        /// <summary>The rings the part is clipped by, one within another, in the coordinates of the object: those before <see cref="Under"/>.</summary>
        internal IReadOnlyList<GeoPoint2[]> Clips { get; set; }

        /// <summary>A ring to fill in the look of <see cref="Entity"/>, X and Y in turn; null where the entity is drawn.</summary>
        internal double[] Fill { get; set; }

        /// <summary>The bytes of a picture file to draw, in the look of <see cref="Entity"/>; null where there is none.</summary>
        internal byte[] Picture { get; set; }

        internal string PictureKey { get; set; }

        /// <summary>The corner of the picture and its two sides: x, y, ux, uy, vx, vy.</summary>
        internal double[] Corners { get; set; }
    }
}

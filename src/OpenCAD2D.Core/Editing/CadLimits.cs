using System;
using System.Collections.Generic;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// The limits of a space and the check LIMCHECK makes against them: with $LIMCHECK on, a point given to a command that draws
    /// or places objects outside the limits of the space worked in is refused with <see cref="Outside"/> and the prompt is asked
    /// again, as AutoCAD 2021 refuses it. Model space has the limits of the header (<c>$LIMMIN</c> and <c>$LIMMAX</c>); a layout
    /// has those of its sheet.
    /// </summary>
    internal static class CadLimits
    {
        /// <summary>What AutoCAD writes when a point is outside the limits.</summary>
        internal const string Outside = "**Outside limits";

        // The commands whose points are checked: those that draw, insert, move or copy. A point that only measures, picks or
        // views (DIST, ZOOM, a window of a selection) is never refused.
        private static readonly HashSet<string> Checked = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "LINE",
            "PLINE",
            "RECTANG",
            "CIRCLE",
            "ARC",
            "ELLIPSE",
            "POINT",
            "POLYGON",
            "DONUT",
            "SPLINE",
            "XLINE",
            "RAY",
            "TEXT",
            "-TEXT",
            "DTEXT",
            "MTEXT",
            "-MTEXT",
            "TRACE",
            "MLINE",
            "REVCLOUD",
            "INSERT",
            "-INSERT",
            "MINSERT",
            "MOVE",
            "COPY",
        };

        /// <summary>
        /// Gets the limits of the space a command works in: those of the header in model space, those of the sheet in a layout.
        /// </summary>
        /// <param name="document">The document.</param>
        /// <param name="min">The lower left corner.</param>
        /// <param name="max">The upper right corner.</param>
        /// <returns>False where the space has none to give (a layout of no sheet).</returns>
        internal static bool Of(CadDocument document, out GeoPoint2 min, out GeoPoint2 max)
        {
            CadSpace space = document.WorkingSpace;

            if (space.IsModel || space.Layout == null)
            {
                min = document.Database.Limmin;
                max = document.Database.Limmax;
                return true;
            }

            DisplayBox paper = PaperBox(document, space);
            min = new GeoPoint2(paper.MinX, paper.MinY);
            max = new GeoPoint2(paper.MaxX, paper.MaxY);
            return true;
        }

        /// <summary>
        /// Gets the finite, non-empty paper-space limits box of <paramref name="space"/>: for <c>*Paper_Space</c>,
        /// <c>$PLIMMIN</c>..<c>$PLIMMAX</c> from the drawing header (defaulting to <c>(0, 0)..(12, 9)</c> when absent,
        /// matching AutoCAD 2021 <c>ly2_a3_lim_a3</c> and <c>ly_plim_a3</c>); for other layouts,
        /// <see cref="DxfLayout.Limits"/> (falling back to <c>(0, 0)..(12, 9)</c> when non-positive).
        /// </summary>
        internal static DisplayBox PaperBox(CadDocument document, CadSpace space)
        {
            GeoPoint2 min;
            GeoPoint2 max;

            if (IsPrimaryPaperSpace(space))
            {
                DxfDatabase database = document?.Database
                    ?? space.Layout?.Item?.File?.Database
                    ?? space.Block?.Item?.File?.Database;
                min =
                    database != null && database.GetHeader("$PLIMMIN") != null
                        ? database.Plimmin
                        : new GeoPoint2(0.0, 0.0);
                max =
                    database != null && database.GetHeader("$PLIMMAX") != null
                        ? database.Plimmax
                        : new GeoPoint2(12.0, 9.0);
            }
            else if (space?.Layout != null)
            {
                DxfExtents2d limits = space.Layout.Limits;
                min = limits.MinPoint;
                max = limits.MaxPoint;
            }
            else
            {
                min = new GeoPoint2(0.0, 0.0);
                max = new GeoPoint2(12.0, 9.0);
            }

            return
                Guard.IsFinite(min.X)
                && Guard.IsFinite(min.Y)
                && Guard.IsFinite(max.X)
                && Guard.IsFinite(max.Y)
                && max.X > min.X
                && max.Y > min.Y
                ? new DisplayBox(min.X, min.Y, max.X, max.Y)
                : new DisplayBox(0.0, 0.0, 12.0, 9.0);
        }

        /// <summary>
        /// Writes paper-space limits (<c>$PLIMMIN</c>/<c>$PLIMMAX</c> in the header when <paramref name="space"/> is
        /// <c>*Paper_Space</c>), matching AutoCAD 2021's layout initialization and paper-space <c>LIMMIN</c>/<c>LIMMAX</c>.
        /// </summary>
        internal static void WritePaperLimits(DxfDatabase database, CadSpace space, GeoPoint2? min, GeoPoint2? max)
        {
            if (database == null || !IsPrimaryPaperSpace(space))
            {
                return;
            }

            if (min.HasValue)
            {
                database.SetHeader(
                    "$PLIMMIN",
                    new DxfTypedValue(10, min.Value.X.ToString("R", System.Globalization.CultureInfo.InvariantCulture)),
                    new DxfTypedValue(20, min.Value.Y.ToString("R", System.Globalization.CultureInfo.InvariantCulture))
                );
            }

            if (max.HasValue)
            {
                database.SetHeader(
                    "$PLIMMAX",
                    new DxfTypedValue(10, max.Value.X.ToString("R", System.Globalization.CultureInfo.InvariantCulture)),
                    new DxfTypedValue(20, max.Value.Y.ToString("R", System.Globalization.CultureInfo.InvariantCulture))
                );
            }
        }

        private static bool IsPrimaryPaperSpace(CadSpace space) =>
            space != null
            && !space.IsModel
            && string.Equals(space.Block?.Name, "*Paper_Space", StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// Gets the finite, non-empty limits box of model space (<c>$LIMMIN</c>..<c>$LIMMAX</c>), or
        /// <see cref="DisplayBox.Empty"/> where none is valid.
        /// </summary>
        internal static DisplayBox ModelBox(CadDocument document)
        {
            GeoPoint2 min = document.Database.Limmin;
            GeoPoint2 max = document.Database.Limmax;
            return
                Guard.IsFinite(min.X)
                && Guard.IsFinite(min.Y)
                && Guard.IsFinite(max.X)
                && Guard.IsFinite(max.Y)
                && max.X > min.X
                && max.Y > min.Y
                ? new DisplayBox(min.X, min.Y, max.X, max.Y)
                : DisplayBox.Empty;
        }

        /// <summary>Whether a point is outside the limits and LIMCHECK is on for a command that checks its points.</summary>
        /// <param name="session">The command line the point was given to.</param>
        /// <param name="point">The point, in the world.</param>
        /// <returns>True where it is to be refused.</returns>
        internal static bool Refuses(CadCommandSession session, GeoPoint2 point)
        {
            if (
                session.Current == null
                || !Checked.Contains(session.Current.Name)
                || !session.Document.Database.Limcheck
                || !Of(session.Document, out GeoPoint2 min, out GeoPoint2 max)
            )
            {
                return false;
            }

            double slack = session.Tolerance.EqualPoint;
            return point.X < min.X - slack
                || point.X > max.X + slack
                || point.Y < min.Y - slack
                || point.Y > max.Y + slack;
        }
    }
}

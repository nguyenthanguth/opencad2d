using System;
using System.Collections.Generic;
using System.Globalization;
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
        /// Writes <c>$PLIMMIN</c> and/or <c>$PLIMMAX</c> through <see cref="DxfDatabase.Plimmin"/> and
        /// <see cref="DxfDatabase.Plimmax"/>, ensuring the header variable is written even when the new value matches
        /// GeometryHelper's absent-header fallback (<c>(0, 0)</c> / <c>(420, 297)</c>).
        /// </summary>
        internal static void SetPrimaryPaperLimits(DxfDatabase database, GeoPoint2? min, GeoPoint2? max)
        {
            if (database == null)
            {
                return;
            }

            if (min.HasValue)
            {
                if (min.Value.IsValid && database.GetHeader("$PLIMMIN") == null)
                {
                    database.Plimmin = new GeoPoint2(min.Value.X + 1.0, min.Value.Y + 1.0);
                }

                database.Plimmin = min.Value;
            }

            if (max.HasValue)
            {
                if (max.Value.IsValid && database.GetHeader("$PLIMMAX") == null)
                {
                    database.Plimmax = new GeoPoint2(max.Value.X + 1.0, max.Value.Y + 1.0);
                }

                database.Plimmax = max.Value;
            }
        }

        /// <summary>
        /// Keeps <c>$PLIMMIN</c>/<c>$PLIMMAX</c> in step with the sheet of the primary layout (<c>*Paper_Space</c>)
        /// whenever OpenCAD2D sets that layout's sheet (templates, <c>PAGESETUP</c>, <c>-PLOT</c> and first-visit
        /// default page setup).
        /// </summary>
        internal static void SyncPrimaryPaperLimits(DxfDatabase database, DxfLayout layout)
        {
            if (database == null || !IsPrimaryPaperSpace(layout))
            {
                return;
            }

            DisplayBox sheet = CadSpace.SheetBox(layout);

            if (!sheet.IsEmpty && sheet.Width > 0.0 && sheet.Height > 0.0)
            {
                SetPrimaryPaperLimits(
                    database,
                    new GeoPoint2(sheet.MinX, sheet.MinY),
                    new GeoPoint2(sheet.MaxX, sheet.MaxY)
                );
            }
        }

        /// <summary>
        /// Writes paper-space limits for <paramref name="space"/>: <c>$PLIMMIN</c>/<c>$PLIMMAX</c> for
        /// <c>*Paper_Space</c>, or <c>AcDbLayout</c> groups 10/20/11/21 for any other layout.
        /// </summary>
        internal static void SetPaperLimits(DxfDatabase database, CadSpace space, GeoPoint2? min, GeoPoint2? max)
        {
            if (space == null || space.IsModel)
            {
                return;
            }

            if (IsPrimaryPaperSpace(space))
            {
                SetPrimaryPaperLimits(database, min, max);
            }
            else if (space.Layout != null)
            {
                SetLayoutLimits(space.Layout, min, max);
                space.ForgetPaper();
            }
        }

        /// <summary>
        /// Writes groups 10/20 (<paramref name="min"/>) and/or 11/21 (<paramref name="max"/>) of a layout's
        /// <c>AcDbLayout</c> subclass, keeping <see cref="DxfLayout.Limits"/> in step.
        /// </summary>
        internal static void SetLayoutLimits(DxfLayout layout, GeoPoint2? min, GeoPoint2? max)
        {
            DxfItem item = layout?.Item;

            if (item?.File == null || (!min.HasValue && !max.HasValue))
            {
                return;
            }

            var updates = new List<KeyValuePair<int, string>>(4);

            if (min.HasValue)
            {
                updates.Add(new KeyValuePair<int, string>(10, FormatReal(min.Value.X)));
                updates.Add(new KeyValuePair<int, string>(20, FormatReal(min.Value.Y)));
            }

            if (max.HasValue)
            {
                updates.Add(new KeyValuePair<int, string>(11, FormatReal(max.Value.X)));
                updates.Add(new KeyValuePair<int, string>(21, FormatReal(max.Value.Y)));
            }

            DxfFile file = item.File;
            IReadOnlyList<DxfTypedValue> groups = file.GroupsOf(item);
            List<int> indices = CadLayouts.SubclassGroups(groups, "AcDbLayout", out int markerIndex);

            if (markerIndex < 0)
            {
                return;
            }

            var missing = new List<KeyValuePair<int, string>>();

            foreach (KeyValuePair<int, string> pair in updates)
            {
                bool found = false;

                foreach (int i in indices)
                {
                    if (groups[i].TypeCode == pair.Key)
                    {
                        file.SetValueAt(item, i, pair.Value);
                        found = true;
                        break;
                    }
                }

                if (!found)
                {
                    missing.Add(pair);
                }
            }

            if (missing.Count == 0)
            {
                return;
            }

            groups = file.GroupsOf(item);
            indices = CadLayouts.SubclassGroups(groups, "AcDbLayout", out markerIndex);
            int insertAfter = markerIndex;

            foreach (int i in indices)
            {
                int code = groups[i].TypeCode;

                if (code == 1 || code == 70 || code == 71 || code == 10 || code == 20 || code == 11 || code == 21)
                {
                    insertAfter = i;
                }
            }

            int start = markerIndex + 1;
            List<DxfTypedValue> tail = file.TailOf(item, start);
            int insertAt = insertAfter >= start ? Math.Min(insertAfter - start + 1, tail.Count) : 0;
            var updated = new List<KeyValuePair<int, string>>(tail.Count + missing.Count);

            for (int i = 0; i < tail.Count; i++)
            {
                updated.Add(new KeyValuePair<int, string>(tail[i].TypeCode, tail[i].Value));
            }

            updated.InsertRange(insertAt, missing);
            file.ReplaceTail(item, start, updated);
        }

        private static string FormatReal(double value) => (value + 0.0).ToString("R", CultureInfo.InvariantCulture);

        private static bool IsPrimaryPaperSpace(CadSpace space) =>
            space != null
            && !space.IsModel
            && string.Equals(space.Block?.Name, DxfBlockTableRecord.PaperSpace, StringComparison.OrdinalIgnoreCase);

        internal static bool IsPrimaryPaperSpace(DxfLayout layout) =>
            layout != null
            && !layout.ModelType
            && string.Equals(
                layout.BlockTableRecord?.Name,
                DxfBlockTableRecord.PaperSpace,
                StringComparison.OrdinalIgnoreCase
            );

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

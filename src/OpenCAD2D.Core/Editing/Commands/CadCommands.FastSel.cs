using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>FASTSEL (FS) and FSMODE, the Express Tools commands: the objects touching the one picked selected.</summary>
    internal static partial class CadCommands
    {
        private const string FsModeKey = "fsmode";
        private static readonly string[] FsModes = { "OFf", "ON" };

        private static readonly HashSet<string> FsKinds = new HashSet<string>(StringComparer.Ordinal)
        {
            "LINE",
            "POLYLINE",
            "LWPOLYLINE",
            "CIRCLE",
            "ARC",
            "ATTDEF",
            "TEXT",
            "MTEXT",
            "ELLIPSE",
            "IMAGE",
            "SPLINE",
            "POINT",
            "INSERT",
            "3DFACE",
            "TRACE",
            "SOLID",
        };

        /// <summary>
        /// FASTSEL: the objects that touch the one picked, within three quarters of a pixel, gripped with what was selected
        /// before; with FSMODE ON also what touches those, and so on. Three lines end to end picked at the first give two
        /// objects with FSMODE OFF and three with it ON. 'FASTSEL at "Select objects:" adds them to the objects gathered.
        /// </summary>
        private static IEnumerable<CadPrompt> FastSel(CadCommandContext c)
        {
            bool chain = c.Remembered(FsModeKey, 0.0) != 0.0;
            c.Write(CadTexts.Get("cmd.fast-sel.use-fsmode-to-control-chain-selection"));
            c.Write(CadTexts.Format("cmd.fast-sel.fsmode", (chain ? "ON" : "OFF")));
            DxfEntity picked = null;

            while (picked == null)
            {
                yield return CadPrompt.ForEntity(CadTexts.Get("cmd.fast-sel.select-touching-object"));

                if (c.Input.Kind != CadInputKind.Selection)
                {
                    yield break;
                }

                picked = c.Document.FindEntity(c.Input.Handles[0]);

                if (picked != null && !FsKinds.Contains(picked.DxfName))
                {
                    c.Write(CadTexts.Get("cmd.fast-sel.invalid-must-select-line-polyline-lwpolyline"));
                    picked = null;
                }
            }

            // The aperture is three pixels: a quarter of it is the three quarters of a pixel AutoCAD looks either side.
            double gap = Math.Max(c.Session.PickAperture / 4.0, c.Session.Tolerance.EqualPoint);
            PickIndex index = c.Document.GetPickIndex(c.Document.WorkingSpace);
            var found = new List<string> { picked.Handle };
            var seen = new HashSet<string>(found, StringComparer.OrdinalIgnoreCase);

            for (int at = 0; at < found.Count && (at == 0 || chain); at++)
            {
                foreach (string handle in Touching(c, index, c.Document.FindEntity(found[at]), gap))
                {
                    if (
                        c.Document.FindEntity(handle) is DxfEntity near
                        && FsKinds.Contains(near.DxfName)
                        && IsShownLayer(c, near)
                        && seen.Add(handle)
                    )
                    {
                        found.Add(handle);
                    }
                }
            }

            c.Write(CadTexts.Plural("cmd.fast-sel.object-s-found", found.Count));

            if (c.Session.IsTransparent)
            {
                c.TransparentSelection = found;
                c.Write(CadTexts.Get("cmd.fast-sel.exiting-fastsel"));
                yield break;
            }

            var selected = c.Document.Selection.Handles.ToList();
            selected.AddRange(found.Where(h => !selected.Contains(h, StringComparer.OrdinalIgnoreCase)));
            c.Session.RememberSelection(found);
            c.Document.Selection.Set(selected);
            c.Write(CadTexts.Get("cmd.fast-sel.exiting-fastsel"));
        }

        /// <summary>FSMODE: whether FASTSEL goes on from the objects it touches to what touches them.</summary>
        private static IEnumerable<CadPrompt> FsMode(CadCommandContext c)
        {
            int mode = c.Remembered(FsModeKey, 0.0) != 0.0 ? 1 : 0;
            yield return CadPrompt.ForKeyword(
                CadTexts.Get("cmd.fast-sel.fastsel-chain-selection"),
                FsModes,
                mode == 1 ? "ON" : "OFF"
            );
            mode = Chosen(c, FsModes, mode);

            if (mode >= 0)
            {
                c.Remember(FsModeKey, mode);
            }
        }

        // What a fence round each piece of the object's outline, the gap either side of it, crosses; in fence order.
        private static IEnumerable<string> Touching(CadCommandContext c, PickIndex index, DxfEntity entity, double gap)
        {
            List<GeoPoint2> outline = TouchOutline(c, entity, gap);

            for (int i = 0; i + 1 < outline.Count; i++)
            {
                GeoVector2 along = outline[i + 1] - outline[i];
                double length = along.Length;
                GeoVector2 unit =
                    length > c.Session.Tolerance.EqualPoint
                        ? new GeoVector2(along.X / length, along.Y / length)
                        : new GeoVector2(1.0, 0.0);
                var ahead = new GeoVector2(unit.X * gap, unit.Y * gap);
                var side = new GeoVector2(-ahead.Y, ahead.X);
                GeoPoint2 from = outline[i] - ahead;
                GeoPoint2 to = outline[i + 1] + ahead;
                var round = new[] { from + side, to + side, to - side, from - side, from + side };

                foreach (string handle in index.Fence(round).Concat(index.Fence(new[] { from, to })))
                {
                    yield return handle;
                }
            }
        }

        private static List<GeoPoint2> TouchOutline(CadCommandContext c, DxfEntity entity, double gap)
        {
            if (entity is DxfCurve || entity is DxfDBText || entity is DxfMText)
            {
                List<GeoPoint2> points = ClipItOutline(c, entity, gap / 2.0);
                bool closed =
                    !(entity is DxfCurve curve)
                    || curve.StartPoint.DistanceTo(curve.EndPoint) <= c.Session.Tolerance.EqualPoint;

                if (closed && points.Count > 1)
                {
                    points.Add(points[0]);
                }

                return points;
            }

            GeoAabb3 box = entity.GeometricExtents;
            var low = new GeoPoint2(box.Min.X, box.Min.Y);
            var high = new GeoPoint2(box.Max.X, box.Max.Y);
            return new List<GeoPoint2> { low, new GeoPoint2(high.X, low.Y), high, new GeoPoint2(low.X, high.Y), low };
        }
    }
}

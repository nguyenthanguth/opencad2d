using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>REVCLOUD, as AutoCAD 2021 asks it and stores the cloud (checked against clouds AutoCAD made in its own console).</summary>
    internal static partial class CadCommands
    {
        private static readonly string[] RevCloudOptions =
        {
            "Arc length", // not translated: a keyword
            "Object",
            "Rectangular",
            "Polygonal",
            "Freehand",
            "Style",
            "Modify",
        };

        /// <summary>The bulge of every arc of a cloud, as AutoCAD writes it: an arc of 110 degrees, tan(27.5 degrees).</summary>
        private static readonly double RevCloudBulge = Math.Tan(110.0 / 4.0 * Math.PI / 180.0);

        /// <summary>
        /// REVCLOUD: a cloud of arcs drawn round a rectangle by two corners, a polygon by its points, a path traced with the
        /// cursor, or the outline of an object picked, which it replaces; Modify redraws part of a cloud. The cloud is a
        /// LWPOLYLINE whose vertices lie an arc length apart along the path, each segment an arc of 110 degrees (bulge
        /// 0.52056705) bulging out, a last arc shorter than half an arc length taken into the one before; Calligraphy gives
        /// each arc a width from nought to a tenth of the longest arc, and it carries the data RevcloudProps AutoCAD 2021
        /// marks its clouds with. The approximate arc length is AutoCAD 2021's REVCLOUDAPPROXARCLEN, kept between runs and not
        /// scaled by DIMSCALE, a twentieth of the view's diagonal while it is nought: REVCLOUDARCVARIANCE 1 draws each arc
        /// between two thirds of it and four thirds, 0 each of it. All of it as AutoCAD 2021's console runs it interactively.
        /// </summary>
        private static IEnumerable<CadPrompt> RevCloud(CadCommandContext c)
        {
            string[] types = { "Freehand", "Rectangular", "Polygonal" };
            bool header = true;

            // Run by a routine's command, AutoCAD 2021 asks its older way: freehand only, the minimum and the maximum arc length.
            bool older = c.Session.RunsForLisp;

            while (true)
            {
                double approximate = RevCloudLength(c);
                bool varies = c.Remembered("revcloud.variance", 1.0) != 0.0;
                double least = varies ? approximate * 2.0 / 3.0 : approximate;
                double most = varies ? approximate * 4.0 / 3.0 : approximate;

                if (older)
                {
                    RevCloudOlderLengths(c, out least, out most);
                    approximate = least;
                }

                bool calligraphy = c.Session.RevCloudArcStyle == "Calligraphy";
                int type = older ? 0 : (int)c.Remembered("revcloud.type", 1.0);

                // AutoCAD says the lengths, style and type when the command starts and again when the type is changed, not after
                // Arc length or Style.
                if (header)
                {
                    c.Write(
                        CadTexts.Format(
                            "cmd.revcloud.lengths-style-and-type",
                            Length(c, least),
                            Length(c, most),
                            calligraphy ? "Calligraphy" : "Normal",
                            types[type]
                        )
                    );
                    header = false;
                }

                string ask =
                    older ? CadTexts.Get("cmd.common.specify-start-point")
                    : type == 1 ? CadTexts.Get("cmd.revcloud.specify-first-corner-point")
                    : type == 2 ? CadTexts.Get("cmd.common.specify-start-point")
                    : CadTexts.Get("cmd.common.specify-first-point");
                yield return CadPrompt
                    .ForPoint(ask, null, older ? RevCloudOlderOptions : RevCloudOptions, "Object")
                    .WithoutSnapFromLastPoint();

                if (c.Input.Is("Arc length"))
                {
                    foreach (
                        CadPrompt prompt in older
                            ? RevCloudOlderArcLength(c, least, most)
                            : RevCloudArcLength(c, approximate, true)
                    )
                    {
                        yield return prompt;
                    }

                    continue;
                }

                if (c.Input.Is("Style"))
                {
                    yield return CadPrompt.ForKeyword(
                        CadTexts.Get("cmd.revcloud.select-arc-style"),
                        new[] { "Normal", "Calligraphy" },
                        calligraphy ? "Calligraphy" : "Normal"
                    );

                    if (c.Input.Is("Normal") || c.Input.Is("Calligraphy"))
                    {
                        c.Session.RevCloudArcStyle = c.Input.Is("Calligraphy") ? "Calligraphy" : "Normal";
                        c.Write(c.Input.Text);
                    }

                    continue;
                }

                if (c.Input.Is("Rectangular") || c.Input.Is("Polygonal") || c.Input.Is("Freehand"))
                {
                    int chosen =
                        c.Input.Is("Rectangular") ? 1
                        : c.Input.Is("Polygonal") ? 2
                        : 0;
                    c.Remember("revcloud.type", chosen);
                    header = chosen != type;
                    continue;
                }

                var cloud = new RevCloudLook(least, most, calligraphy, approximate);

                if (c.Input.Is("Object") || c.Input.IsNone)
                {
                    foreach (CadPrompt prompt in RevCloudObject(c, cloud))
                    {
                        yield return prompt;
                    }

                    yield break;
                }

                if (c.Input.Is("Modify"))
                {
                    foreach (CadPrompt prompt in RevCloudModify(c, cloud))
                    {
                        yield return prompt;
                    }

                    yield break;
                }

                if (!c.Input.IsPoint)
                {
                    yield break;
                }

                GeoPoint2 first = c.Input.Point;
                double elevation = PointElevation(c);
                IEnumerable<CadPrompt> drawing =
                    type == 1 ? RevCloudRectangle(c, cloud, first, elevation)
                    : type == 2 ? RevCloudPolygon(c, cloud, first, elevation)
                    : RevCloudFreehand(c, cloud, first, elevation);

                foreach (CadPrompt prompt in drawing)
                {
                    yield return prompt;
                }

                yield break;
            }
        }

        /// <summary>The application AutoCAD 2021 marks the clouds of REVCLOUD with: a style (nought) and the approximate arc length.</summary>
        private const string RevCloudApplication = "RevcloudProps";

        /// <summary>
        /// The share of the view's diagonal AutoCAD 2021 takes for the approximate arc length of the first cloud, while
        /// REVCLOUDAPPROXARCLEN is nought: a twentieth, measured in its console on views of 942 by 534 pixels and smaller ones (a
        /// twentieth of the diagonal of a view 100 high, 10.1392, was 10.1277 there, a tenth of a per cent less).
        /// </summary>
        private const double RevCloudViewShare = 0.05;

        /// <summary>
        /// The approximate arc length a cloud is drawn with: REVCLOUDAPPROXARCLEN where it is set, else a twentieth of the
        /// diagonal of the view in the drawing's units, as AutoCAD 2021 sizes its first cloud (a view 100 units high, 942 by 534
        /// pixels, gives 10.1392); where there is no view, as in a test, 15 in a metric drawing and 0.5 in an imperial one.
        /// </summary>
        private static double RevCloudLength(CadCommandContext c)
        {
            double kept = ReadDrawingRealVariable(
                c.Database,
                "REVCLOUDAPPROXARCLEN",
                0.0,
                c.Remembered("revcloud.approx", 0.0)
            );

            if (kept > 0.0)
            {
                return kept;
            }

            CadView view = c.Session.WorkView;

            if (view != null)
            {
                return RevCloudViewShare
                    * Math.Sqrt(view.Width * view.Width + view.Height * view.Height)
                    / view.PixelsPerUnit;
            }

            return CadHeaderDefaults.MeasurementOf(c.Database) == DxfMeasurementValue.Metric ? 15.0 : 0.5;
        }

        /// <summary>Marks a polyline as a cloud of an approximate arc length, as AutoCAD 2021's REVCLOUD does, so that REVCLOUDPROPERTIES finds it.</summary>
        private static void RevCloudMark(DxfPolyline cloud, double approximate)
        {
            cloud.XData = new[]
            {
                new DxfTypedValue(1001, RevCloudApplication),
                new DxfTypedValue(1070, "0"),
                new DxfTypedValue(1040, approximate.ToString("R", CultureInfo.InvariantCulture)),
            };
        }

        /// <summary>The options of REVCLOUD run by a routine's command, AutoCAD 2021's older prompt: a freehand cloud, one of an object, or the style.</summary>
        // not translated: a keyword
        private static readonly string[] RevCloudOlderOptions = { "Arc length", "Object", "Style" };

        /// <summary>
        /// The shortest and longest arc of a cloud REVCLOUD takes when a routine's command runs it, REVCLOUDMINARCLENGTH and
        /// REVCLOUDMAXARCLENGTH as Arc length last set them; 15 in a metric drawing and 0.5 in an imperial one (AutoCAD 2021's
        /// 0.5000 and 0.5000 in the console's blank drawing) while neither is set.
        /// </summary>
        private static void RevCloudOlderLengths(CadCommandContext c, out double least, out double most)
        {
            least = c.Remembered("revcloud.least", 0.0);
            most = c.Remembered("revcloud.most", 0.0);

            if (!(least > 0.0))
            {
                least = CadHeaderDefaults.MeasurementOf(c.Database) == DxfMeasurementValue.Metric ? 15.0 : 0.5;
            }

            if (!(most >= least))
            {
                most = least;
            }
        }

        /// <summary>
        /// Arc length under a routine's command, as AutoCAD 2021 asks it: "Specify minimum length of arc &lt;0.5000&gt;:", then
        /// "Specify maximum length of arc &lt;10.0000&gt;:" offering the longer of the new minimum and the maximum it had; a maximum
        /// shorter than the minimum is taken as the minimum.
        /// </summary>
        private static IEnumerable<CadPrompt> RevCloudOlderArcLength(CadCommandContext c, double least, double most)
        {
            double minimum;

            while (true)
            {
                yield return CadPrompt.ForDistance(
                    CadTexts.Get("cmd.revcloud.specify-minimum-length-of-arc"),
                    null,
                    null,
                    Length(c, least)
                );
                minimum = c.Input.Kind == CadInputKind.Number ? c.Input.Number : least;

                if (minimum > 0.0)
                {
                    break;
                }

                c.Write(CadTexts.Get("cmd.common.value-positive-nonzero"));
            }

            double offered = Math.Max(minimum, most);
            yield return CadPrompt.ForDistance(
                CadTexts.Get("cmd.revcloud.specify-maximum-length-of-arc"),
                null,
                null,
                Length(c, offered)
            );
            double maximum = c.Input.Kind == CadInputKind.Number ? c.Input.Number : offered;
            c.Remember("revcloud.least", minimum);
            c.Remember("revcloud.most", maximum >= minimum ? maximum : minimum);
        }

        /// <summary>Arc length: "Specify approximate length of arc", above nought, kept as REVCLOUDAPPROXARCLEN, as AutoCAD 2021 asks it.</summary>
        /// <param name="c">The context.</param>
        /// <param name="approximate">The length offered.</param>
        /// <param name="undoable">Whether the length is kept in the undo step of the command, as REVCLOUD does; REVCLOUDPROPERTIES makes a step only where a cloud changes.</param>
        private static IEnumerable<CadPrompt> RevCloudArcLength(CadCommandContext c, double approximate, bool undoable)
        {
            while (true)
            {
                yield return CadPrompt.ForDistance(
                    CadTexts.Get("cmd.revcloud.specify-approximate-length-of-arc"),
                    null,
                    null,
                    Length(c, approximate)
                );
                double length = c.Input.Kind == CadInputKind.Number ? c.Input.Number : approximate;

                if (length > 0.0)
                {
                    RevCloudKeep(c, length, undoable);
                    yield break;
                }

                c.Write(CadTexts.Get("cmd.common.value-positive-nonzero"));
            }
        }

        /// <summary>
        /// Keeps an approximate arc length as REVCLOUDAPPROXARCLEN, and the shortest and longest arc it gives as REVCLOUDMINARCLENGTH
        /// and REVCLOUDMAXARCLENGTH (two thirds of it and four thirds while REVCLOUDARCVARIANCE is on, all of it when off), as
        /// AutoCAD 2021 does at Arc length and REVCLOUDPROPERTIES: 30 gives 20 and 40, or 30 and 30 with the variance off.
        /// </summary>
        /// <param name="c">The context.</param>
        /// <param name="length">The approximate arc length.</param>
        /// <param name="undoable">Whether the variables are kept in the undo step of the command running, so that the drawing is marked modified and U takes them back.</param>
        private static void RevCloudKeep(CadCommandContext c, double length, bool undoable)
        {
            bool varies = c.Remembered("revcloud.variance", 1.0) != 0.0;
            double least = varies ? length * 2.0 / 3.0 : length;
            double most = varies ? length * 4.0 / 3.0 : length;

            if (!undoable)
            {
                WriteDrawingRealVariable(c.Database, "REVCLOUDAPPROXARCLEN", length, v =>
                    c.Remember("revcloud.approx", v)
                );
                c.Remember("revcloud.least", least);
                c.Remember("revcloud.most", most);
                return;
            }

            // The step of the command is open before anything is written, so that the keys kept in memory join it where the drawing
            // cannot hold REVCLOUDAPPROXARCLEN itself.
            c.OpenUndoStep();
            Dictionary<string, double> kept = c.Session.Remembered;
            bool inDrawing = CanWriteDictionaryVariable(c.Database);
            string[] keys = inDrawing
                ? new[] { "revcloud.least", "revcloud.most" }
                : new[] { "revcloud.approx", "revcloud.least", "revcloud.most" };
            double[] now = inDrawing ? new[] { least, most } : new[] { length, least, most };
            var was = new List<double?>();

            foreach (string key in keys)
            {
                was.Add(kept.TryGetValue(key, out double held) ? held : (double?)null);
            }

            WriteDrawingRealVariableStep(c, "REVCLOUDAPPROXARCLEN", length, v => c.Remember("revcloud.approx", v));

            // The shortest and longest arc go back with the arc length when the step is undone, as AutoCAD 2021 puts them.
            c.Document.RecordSetting(
                "REVCLOUD",
                "REVCLOUDMINARCLENGTH",
                () =>
                    string.Join(
                        " ",
                        keys.Select(key =>
                            kept.TryGetValue(key, out double held)
                                ? held.ToString("R", CultureInfo.InvariantCulture)
                                : "-"
                        )
                    ),
                () => Put(kept, keys, was, now, true),
                (document, forward) => Put(kept, keys, was, now, forward),
                false,
                false,
                true
            );
        }

        /// <summary>Puts values kept in memory as they are after a step (forward) or as they were before it, a key that was not kept left out again.</summary>
        private static void Put(
            Dictionary<string, double> kept,
            string[] keys,
            List<double?> was,
            double[] now,
            bool forward
        )
        {
            for (int i = 0; i < keys.Length; i++)
            {
                if (forward)
                {
                    kept[keys[i]] = now[i];
                }
                else if (was[i].HasValue)
                {
                    kept[keys[i]] = was[i].Value;
                }
                else
                {
                    kept.Remove(keys[i]);
                }
            }
        }

        /// <summary>
        /// The first cloud drawn while REVCLOUDAPPROXARCLEN is nought sets it to the length it was drawn with, a twentieth of the
        /// view's diagonal, as AutoCAD 2021 does: the next clouds keep that length whatever the view shows.
        /// </summary>
        private static void RevCloudSettle(CadCommandContext c, double approximate)
        {
            if (
                ReadDrawingRealVariable(c.Database, "REVCLOUDAPPROXARCLEN", 0.0, c.Remembered("revcloud.approx", 0.0))
                <= 0.0
            )
            {
                WriteDrawingRealVariable(c.Database, "REVCLOUDAPPROXARCLEN", approximate, v =>
                    c.Remember("revcloud.approx", v)
                );
            }
        }

        /// <summary>Object: a line, arc, circle, ellipse, polyline or spline picked becomes a cloud along it, in its place.</summary>
        private static IEnumerable<CadPrompt> RevCloudObject(CadCommandContext c, RevCloudLook cloud)
        {
            string handle = null;
            List<GeoPoint2> points = null;

            bool erase = EraseDefiningObjects(c.Session);

            while (handle == null)
            {
                yield return CadPrompt.ForEntity(CadTexts.Get("cmd.common.select-object"));

                if (c.Input.Kind != CadInputKind.Selection || c.Input.Handles.Count == 0)
                {
                    continue;
                }

                DxfEntity entity = c.Document.FindEntity(c.Input.Handles[0]);

                if (!(entity is DxfCurve) || entity is DxfRay || entity is DxfXline || entity is DxfPolyline3d)
                {
                    c.Write(CadTexts.Get("cmd.revcloud.unable-to-convert-object-must-be"));
                    continue;
                }

                if (erase && CadLayerEditor.IsLocked(c.Database, entity.Layer))
                {
                    c.Write(CadTexts.Get("cmd.revcloud.object-on-locked-layer"));
                    continue;
                }

                // Two vertices make a cloud, as AutoCAD's do for a circle of 5 at arcs of 20; one or none is too small, and the
                // object is asked for again.
                var picked = (DxfCurve)entity;
                points = RevCloudAlong(picked, picked.Closed, cloud, out bool tooLarge);

                if (points.Count < 2)
                {
                    c.Write(
                        tooLarge
                            ? CadTexts.Get("cmd.revcloud.unable-to-convert-object-object-is")
                            : CadTexts.Get("cmd.revcloud.unable-to-convert-object-object-is-2")
                    );
                    continue;
                }

                handle = entity.Handle;
            }

            var curve = (DxfCurve)c.Document.FindEntity(handle);

            yield return CadPrompt.ForKeyword(
                CadTexts.Get("cmd.revcloud.reverse-direction"),
                new[] { "Yes", "No" },
                "No"
            );
            bool reverse = c.Input.Is("Yes");
            CadSpace space = c.Document.FindSpace(handle);
            double elevation = curve.StartPoint.Z;
            IReadOnlyList<CadEditRecord> records = erase
                ? new[] { new CadEditRecord(CadEditRecordKind.Erased, handle) }
                : null;
            CadEditResult result = c.Apply(records, s =>
            {
                DxfEntity own = s.Document.FindEntity(handle);
                DxfPolyline made = Current(c, RevCloudPolyline(points, curve.Closed, cloud, reverse));

                if (erase)
                {
                    own.Erase();
                }

                made.Elevation = elevation;
                s.Append(space, made);
            });

            if (result.Succeeded)
            {
                RevCloudSettle(c, cloud.Approximate);
                c.Write(CadTexts.Get("cmd.revcloud.revision-cloud-finished"));
            }
        }

        /// <summary>
        /// Rectangular: a cloud round the rectangle of two corners, from the first along the side of its X to the Y of the second,
        /// as AutoCAD 2021 draws it: the corners (0, 0) and (100, 60) give a cloud going up the left side, across the top and down
        /// the right, clockwise, and the corners (0, 60) and (100, 0) one going down the left side, counter-clockwise.
        /// </summary>
        private static IEnumerable<CadPrompt> RevCloudRectangle(
            CadCommandContext c,
            RevCloudLook cloud,
            GeoPoint2 first,
            double elevation
        )
        {
            CadUcs ucs = c.Session.Ucs;
            GeoPoint2 firstUcs = ucs.ToUcs(first);
            List<GeoPoint2> Corners(GeoPoint2 second)
            {
                GeoPoint2 secondUcs = ucs.ToUcs(second);
                return new List<GeoPoint2>
                {
                    first,
                    ucs.ToWorld(new GeoPoint2(firstUcs.X, secondUcs.Y)),
                    second,
                    ucs.ToWorld(new GeoPoint2(secondUcs.X, firstUcs.Y)),
                };
            }
            yield return CadPrompt
                .ForPoint(CadTexts.Get("cmd.common.specify-opposite-corner"), first)
                .Previewing(
                    RevCloudPreview(c, input => RevCloudOf(cloud, Corners(input.Point), true, false, false, elevation))
                );

            if (!c.Input.IsPoint)
            {
                yield break;
            }

            RevCloudPath(c, cloud, Corners(c.Input.Point), true, false, false, elevation);
        }

        /// <summary>Polygonal: a cloud round the polygon of the points given until Enter; Undo takes the last point back.</summary>
        private static IEnumerable<CadPrompt> RevCloudPolygon(
            CadCommandContext c,
            RevCloudLook cloud,
            GeoPoint2 first,
            double elevation
        )
        {
            var corners = new List<GeoPoint2> { first };

            // The cloud round the corners given and the point at the cursor, once they make a polygon.
            CadPreview shown = RevCloudPreview(c, input =>
                corners.Count < 2
                    ? null
                    : RevCloudOf(cloud, new List<GeoPoint2>(corners) { input.Point }, true, false, true, elevation)
            );

            while (true)
            {
                if (corners.Count < 2)
                {
                    yield return CadPrompt.ForPoint(
                        CadTexts.Get("cmd.common.specify-next-point"),
                        corners[corners.Count - 1]
                    );
                }
                else
                {
                    yield return CadPrompt
                        .ForPoint(
                            CadTexts.Get("cmd.common.specify-next-point"),
                            corners[corners.Count - 1],
                            new[] { "Undo" }
                        )
                        .Previewing(shown);
                }

                if (c.Input.Is("Undo"))
                {
                    corners.RemoveAt(corners.Count - 1);
                    continue;
                }

                if (!c.Input.IsPoint)
                {
                    break;
                }

                corners.Add(c.Input.Point);
            }

            if (corners.Count < 3)
            {
                c.Write(CadTexts.Get("cmd.revcloud.invalid-shape-to-create-revision-cloud"));
                yield break;
            }

            RevCloudPath(c, cloud, corners, true, false, true, elevation);
        }

        /// <summary>
        /// Freehand: the cloud follows the cursor, a vertex put down each time it is an arc length from the last; it closes when
        /// the cursor comes back within an arc length of the start, and Enter ends it open, asking which way it bulges.
        /// </summary>
        private static IEnumerable<CadPrompt> RevCloudFreehand(
            CadCommandContext c,
            RevCloudLook cloud,
            GeoPoint2 first,
            double elevation
        )
        {
            c.Write(CadTexts.Get("cmd.revcloud.guide-crosshairs-along-cloud-path"));
            var vertices = new List<GeoPoint2> { first };
            var random = new Random(0);
            double step = cloud.Next(random);
            bool closed = false;

            while (true)
            {
                yield return CadPrompt
                    .ForPoint(
                        CadTexts.Get("cmd.revcloud.guide-crosshairs-along-cloud-path"),
                        vertices[vertices.Count - 1]
                    )
                    .WithoutColon()
                    .Tracking()
                    .Previewing(
                        RevCloudPreview(c, input =>
                            vertices.Count < 2 ? null : RevCloudPolyline(vertices, false, cloud, false, elevation)
                        )
                    );

                if (!c.Input.IsPoint)
                {
                    break;
                }

                GeoPoint2 at = c.Input.Point;

                if (vertices.Count >= 3 && (at - first).Length <= step)
                {
                    closed = true;
                    break;
                }

                if ((at - vertices[vertices.Count - 1]).Length >= step)
                {
                    vertices.Add(at);
                    step = cloud.Next(random);
                }
            }

            if (vertices.Count < (closed ? 3 : 2))
            {
                c.Write(CadTexts.Get("cmd.revcloud.invalid-shape-to-create-revision-cloud"));
                yield break;
            }

            bool reverse = false;

            if (!closed)
            {
                yield return CadPrompt.ForKeyword(
                    CadTexts.Get("cmd.revcloud.reverse-direction"),
                    new[] { "Yes", "No" },
                    "No"
                );
                reverse = c.Input.Is("Yes");
            }

            RevCloudAdd(c, RevCloudPolyline(vertices, closed, cloud, reverse, elevation), true);
        }

        /// <summary>
        /// Modify: a closed cloud picked is redrawn between where it was picked and where the new path given comes back to it;
        /// the side picked is erased and the new path clouded in its place, one closed cloud again, as AutoCAD 2021 writes it:
        /// beginning at the end of the path, its arcs bulging the way the old cloud's do, or the other way where
        /// "Reverse direction" is Yes. The cloud picked is erased and the new one has a handle of its own, on the old one's layer, with
        /// its RevcloudProps, as AutoCAD 2021 makes it.
        /// </summary>
        private static IEnumerable<CadPrompt> RevCloudModify(CadCommandContext c, RevCloudLook cloud)
        {
            yield return CadPrompt.ForEntity(CadTexts.Get("cmd.revcloud.select-polyline-to-modify"));

            if (c.Input.Kind != CadInputKind.Selection || c.Input.Handles.Count == 0)
            {
                yield break;
            }

            string handle = c.Input.Handles[0];

            if (
                !(c.Document.FindEntity(handle) is DxfPolyline old)
                || !old.Closed
                || Math.Abs(old.Normal.Z - 1.0) > Tolerance.Default.EqualVector
            )
            {
                c.Write(CadTexts.Get("cmd.revcloud.invalid-object-selected"));
                yield break;
            }

            if (!CanChange(c, handle, "modified"))
            {
                yield break;
            }

            GeoPoint2 start = RevCloudOn(old, c.Input.Point);
            yield return CadPrompt.ForPoint(
                CadTexts.Get("cmd.common.specify-next-point"),
                start,
                new[] { "First point" }
            );

            if (c.Input.Is("First point"))
            {
                yield return CadPrompt.ForPoint(CadTexts.Get("cmd.revcloud.specify-a-start-point"));

                if (!c.Input.IsPoint)
                {
                    yield break;
                }

                start = RevCloudOn(old, c.Input.Point);
                yield return CadPrompt.ForPoint(CadTexts.Get("cmd.common.specify-next-point"), start);
            }

            // A first point nearer the start than a little over an arc ends the command, nothing changed and nothing said, as
            // AutoCAD 2021's does (probed through its standard input: at arcs of 20 a point 23.6 from the start ends it and one
            // 23.7 from it goes on; at arcs of 100, 118 and 118.5; of 50, 59 and 59.5; of 7, 8.2 and 8.3).
            if (c.Input.IsPoint && (c.Input.Point - start).Length < RevCloudTiny * cloud.Next(new Random(0)))
            {
                yield break;
            }

            var path = new List<GeoPoint2> { start };

            while (c.Input.IsPoint || c.Input.Is("Undo"))
            {
                if (c.Input.Is("Undo"))
                {
                    if (path.Count > 1)
                    {
                        path.RemoveAt(path.Count - 1);
                    }
                }
                else
                {
                    // A point on the cloud, within the pickbox, ends the path there.
                    GeoPoint2 on = RevCloudOn(old, c.Input.Point);

                    if (path.Count > 1 && (on - c.Input.Point).Length <= c.Session.PickAperture)
                    {
                        path.Add(on);
                        break;
                    }

                    path.Add(c.Input.Point);
                }

                yield return CadPrompt.ForPoint(
                    CadTexts.Get("cmd.common.specify-next-point"),
                    path[path.Count - 1],
                    new[] { "Undo" }
                );
            }

            // Enter ends the command with nothing changed, as AutoCAD 2021 does; a point on the cloud has ended the path.
            if (path.Count < 2 || !c.Input.IsPoint)
            {
                yield break;
            }

            GeoPoint2 end = path[path.Count - 1];
            double from = old.GetParameterAtPoint(old.GetClosestPointTo(P3(start, old.Elevation), false));
            double to = old.GetParameterAtPoint(old.GetClosestPointTo(P3(end, old.Elevation), false));

            double period = old.EndParam;
            double delta = period > 0.0 ? (((to - from) % period) + period) % period : Math.Abs(to - from);

            if (delta <= 1E-9 || (period > 0.0 && Math.Abs(period - delta) <= 1E-9))
            {
                c.Write(CadTexts.Get("cmd.revcloud.invalid-shape-to-create-revision-cloud"));
                yield break;
            }

            yield return CadPrompt.ForPoint(CadTexts.Get("cmd.revcloud.pick-a-side-to-erase"));

            if (!c.Input.IsPoint)
            {
                yield break;
            }

            double picked = old.GetParameterAtPoint(old.GetClosestPointTo(P3(c.Input.Point, old.Elevation), false));
            yield return CadPrompt.ForKeyword(
                CadTexts.Get("cmd.revcloud.reverse-direction"),
                new[] { "Yes", "No" },
                "No"
            );
            bool reverse = c.Input.Is("Yes");

            // The cloud is cut where the new path starts (S) and ends (E) into the way on from S round to E and the way on from E
            // round to S; the one the side picked lies on is erased, the new arcs, laid from S along the path, taking its place.
            // The cloud then starts at E, as AutoCAD 2021 writes it: E, the new arcs, S and the way on from S where the way
            // from E to S was erased; the way from E to S and the new arcs from S on where the way from S to E was.
            bool erasesFromStart = RevCloudWithin(from, to, picked, old.EndParam);
            var line = new DxfPolyline();

            for (int i = 0; i < path.Count; i++)
            {
                line.AddVertexAt(i, path[i], 0.0, 0.0, 0.0);
            }

            List<GeoPoint2> arcs = RevCloudAlong(line, false, cloud, false);

            if (arcs.Count < 2)
            {
                c.Write(CadTexts.Get("cmd.revcloud.invalid-shape-to-create-revision-cloud"));
                yield break;
            }
            List<PeditPoint> kept = erasesFromStart ? RevCloudPart(old, to, from) : RevCloudPart(old, from, to);
            double side = RevCloudSide(old);

            if (side == 0.0)
            {
                // A polyline of lines has no arcs to take the way they bulge from: out of the outline in loop order.
                IEnumerable<GeoPoint2> added = arcs.Skip(1).Take(arcs.Count - 2);
                var outline = kept.Select(p => p.At).Concat(erasesFromStart ? added : added.Reverse()).ToList();
                side = RevCloudArea(outline) > 0.0 ? 1.0 : -1.0;
            }

            double bulge = side * (reverse ? -1.0 : 1.0) * RevCloudBulge;
            CadSpace space = c.Document.FindSpace(handle);
            CadEditResult result = c.Apply(new[] { new CadEditRecord(CadEditRecordKind.Erased, handle) }, s =>
            {
                var own = (DxfPolyline)s.Document.FindEntity(handle);
                var points = new List<PeditPoint>();

                PeditPoint Arc(GeoPoint2 at) =>
                    new PeditPoint
                    {
                        At = at,
                        Bulge = bulge,
                        Start = 0.0,
                        End = cloud.Width,
                    };

                foreach (PeditPoint p in kept)
                {
                    p.Bulge *= reverse ? -1.0 : 1.0;
                }

                if (erasesFromStart)
                {
                    // The way from E to S, its closing vertex S taking the first new arc, then the new arcs from S on.
                    points.AddRange(kept.Take(kept.Count - 1));
                    points.Add(Arc(kept[kept.Count - 1].At));

                    for (int i = 1; i < arcs.Count - 1; i++)
                    {
                        points.Add(Arc(arcs[i]));
                    }
                }
                else
                {
                    // E, the new arcs from the end back to S, then the way from S round to E, its closing vertex E left out.
                    points.Add(Arc(end));

                    for (int i = arcs.Count - 2; i >= 1; i--)
                    {
                        points.Add(Arc(arcs[i]));
                    }

                    points.AddRange(kept.Take(kept.Count - 1));
                }

                var made = new DxfPolyline();
                made.SetPropertiesFrom(own);
                made.Elevation = own.Elevation;
                PeditWrite(made, points, true, DxfPoly2dType.SimplePoly);
                RevCloudMark(made, RevCloudStored(own) ?? cloud.Approximate);
                own.Erase();
                s.Append(space, made);
            });
        }

        /// <summary>The way the arcs of a cloud bulge: above nought where the first arc bulges one way, below where the other; nought for a polyline with no arcs.</summary>
        private static double RevCloudSide(DxfPolyline cloud)
        {
            for (int i = 0; i < cloud.NumberOfVertices; i++)
            {
                double bulge = cloud.GetBulgeAt(i);

                if (bulge != 0.0)
                {
                    return Math.Sign(bulge);
                }
            }

            return 0.0;
        }

        /// <summary>The approximate arc length a cloud was drawn with, as its REVCLOUD data hold it; null for a polyline that is no cloud.</summary>
        private static double? RevCloudStored(DxfEntity entity)
        {
            IReadOnlyList<DxfTypedValue> data = (entity as DxfPolyline)?.GetXDataForApplication(RevCloudApplication);

            if (data == null)
            {
                return null;
            }

            foreach (DxfTypedValue value in data)
            {
                if (
                    value.TypeCode == 1040
                    && double.TryParse(value.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double length)
                    && length > 0.0
                    && !double.IsNaN(length)
                    && !double.IsInfinity(length)
                )
                {
                    return length;
                }
            }

            return null;
        }

        /// <summary>
        /// REVCLOUDPROPERTIES, as AutoCAD 2021 asks it: "Select objects:" for revision clouds (what is no cloud is not counted),
        /// "Select property to change [Arc length]:" and "Specify approximate length of arc &lt;10.0000&gt;:", the length the first
        /// cloud was drawn with. Each cloud selected is drawn again along the polygon of its own vertices from its first, with
        /// arcs of the new length, bulging the way its own do, in place; REVCLOUDAPPROXARCLEN is set to the length. A rectangle
        /// of arcs 10 long, given 20, is the cloud REVCLOUD draws with 20; a polygon cloud is drawn along the chords of its
        /// arcs, which cut its corners, not along the polygon it was drawn round.
        /// </summary>
        private static IEnumerable<CadPrompt> RevCloudProperties(CadCommandContext c)
        {
            foreach (
                CadPrompt prompt in c.SelectObjectsOf(CadTexts.Get("cmd.common.select-objects"), entity =>
                    RevCloudStored(entity).HasValue
                )
            )
            {
                yield return prompt;
            }

            List<DxfPolyline> clouds = c
                .Selected.Select(h => c.Document.FindEntity(h))
                .Where(e => RevCloudStored(e).HasValue)
                .Cast<DxfPolyline>()
                .ToList();

            if (clouds.Count == 0)
            {
                yield break;
            }

            yield return CadPrompt.ForKeyword(
                CadTexts.Get("cmd.revcloud.select-property-to-change"),
                new[] { "Arc length" },
                null
            );

            if (!c.Input.Is("Arc length"))
            {
                yield break;
            }

            foreach (CadPrompt prompt in RevCloudArcLength(c, RevCloudStored(clouds[0]).Value, false))
            {
                yield return prompt;
            }

            double approximate = ReadDrawingRealVariable(
                c.Database,
                "REVCLOUDAPPROXARCLEN",
                0.0,
                c.Remembered("revcloud.approx", 0.0)
            );
            bool varies = c.Remembered("revcloud.variance", 1.0) != 0.0;
            double least = varies ? approximate * 2.0 / 3.0 : approximate;
            double most = varies ? approximate * 4.0 / 3.0 : approximate;
            var updates = new List<(string Handle, List<PeditPoint> Points, bool Closed)>();

            foreach (DxfPolyline old in clouds)
            {
                bool calligraphy = Enumerable.Range(0, old.NumberOfVertices).Any(i => old.GetEndWidthAt(i) > 0.0);
                var look = new RevCloudLook(least, most, calligraphy, approximate);
                var path = new DxfPolyline();

                for (int i = 0; i < old.NumberOfVertices; i++)
                {
                    path.AddVertexAt(i, old.GetPoint2dAt(i), 0.0, 0.0, 0.0);
                }

                path.Closed = old.Closed;
                List<GeoPoint2> along = RevCloudAlong(path, old.Closed, look);

                if (along.Count < (old.Closed ? 3 : 2))
                {
                    continue;
                }

                double bulge = RevCloudSide(old) * RevCloudBulge;
                var points = new List<PeditPoint>(along.Count);

                foreach (GeoPoint2 at in along)
                {
                    points.Add(
                        new PeditPoint
                        {
                            At = at,
                            Bulge = bulge,
                            Start = 0.0,
                            End = look.Width,
                        }
                    );
                }

                updates.Add((old.Handle, points, old.Closed));
            }

            if (updates.Count == 0)
            {
                yield break;
            }

            c.Apply(
                // not translated: the name of an edit, read by programs
                updates.Select(u => new CadEditRecord(CadEditRecordKind.Reshaped, u.Handle, "Arc length")).ToList(),
                s =>
                {
                    foreach (var update in updates)
                    {
                        var own = (DxfPolyline)s.Document.FindEntity(update.Handle);
                        PeditWrite(own, update.Points, update.Closed, DxfPoly2dType.SimplePoly);
                        RevCloudMark(own, approximate);
                    }
                }
            );
        }

        /// <summary>Whether a parameter lies on the way from one to another, forward round a closed polyline of a count of segments.</summary>
        private static bool RevCloudWithin(double from, double to, double at, double count)
        {
            double span = (to - from + count) % count;
            double reach = (at - from + count) % count;
            return reach <= span;
        }

        /// <summary>
        /// The part of a closed polyline from one parameter forward round to another, as vertices: the vertices between, the
        /// arcs at either end cut to the part they keep, the last vertex closing the part.
        /// </summary>
        private static List<PeditPoint> RevCloudPart(DxfPolyline polyline, double from, double to)
        {
            int n = polyline.NumberOfVertices;
            double span = (to - from + n) % n;
            var part = new List<PeditPoint>();
            double at = from;
            double left = span;

            while (left > 1E-12)
            {
                int segment = (int)Math.Floor(at) % n;
                double into = at - Math.Floor(at);
                double reach = Math.Min(1.0 - into, left);
                double bulge = polyline.GetBulgeAt(segment);
                double sweep = 4.0 * Math.Atan(bulge) * reach;
                part.Add(
                    new PeditPoint
                    {
                        At = P2(polyline.GetPointAtParameter(segment + into)),
                        Bulge = Math.Tan(sweep / 4.0),
                        Start = polyline.GetStartWidthAt(segment),
                        End = polyline.GetEndWidthAt(segment),
                    }
                );
                at = (at + reach) % n;
                left -= reach;
            }

            part.Add(new PeditPoint { At = P2(polyline.GetPointAtParameter(to % n)) });
            return part;
        }

        /// <summary>The point of a polyline nearest a point.</summary>
        private static GeoPoint2 RevCloudOn(DxfCurve curve, GeoPoint2 point) =>
            P2(curve.GetClosestPointTo(P3(point, curve.StartPoint.Z), false));

        /// <summary>
        /// A cloud along a path of corners (closed or open), added in the current layer as a new polyline. AutoCAD 2021 draws a
        /// Rectangular cloud of two vertices or more and a Polygonal one of six or more; below six it says "Invalid shape to
        /// create revision cloud.", the Polygonal drawing nothing and the Rectangular leaving the cloud it made (a rectangle 25
        /// by 25 at arcs of 20 is a cloud of 5 vertices and the message; one 5 by 5, of 1, is the message and no cloud).
        /// </summary>
        private static void RevCloudPath(
            CadCommandContext c,
            RevCloudLook cloud,
            List<GeoPoint2> corners,
            bool closed,
            bool reverse,
            bool polygonal,
            double elevation
        )
        {
            DxfPolyline made = RevCloudOf(cloud, corners, closed, reverse, polygonal, elevation);

            if (made != null)
            {
                // Rectangular and Polygonal end with no message, as AutoCAD 2021's do.
                RevCloudAdd(c, made, false);
            }

            if (made == null || made.NumberOfVertices < RevCloudFewest)
            {
                c.Write(CadTexts.Get("cmd.revcloud.invalid-shape-to-create-revision-cloud"));
            }
        }

        /// <summary>
        /// How many arcs long the first segment of a path of Modify must be to go on: 1.1825, which the probes put between 1.18
        /// and 1.185 (the arcs vary at random in AutoCAD, so that with REVCLOUDARCVARIANCE on it is a first arc of this cloud's).
        /// </summary>
        private const double RevCloudTiny = 1.1825;

        /// <summary>The fewest vertices a cloud has before AutoCAD 2021 calls its shape invalid.</summary>
        private const int RevCloudFewest = 6;

        /// <summary>
        /// Our cap on the arcs laid along a revision cloud: AutoCAD 2021 accepted 109.2x109.2 at 0.01 (perimeter / min arc =
        /// 65,520, making 43,690 vertices) and refused 109.3x109.3 (65,580) with "Invalid shape to create revision cloud.".
        /// </summary>
        private const int RevCloudMost = 65535;

        /// <summary>The preview of the cloud the point at the cursor would give, in the current layer as it is added.</summary>
        private static CadPreview RevCloudPreview(CadCommandContext c, Func<CadInput, DxfPolyline> make) =>
            CadPreview.MakingOne(c, input => make(input) is DxfPolyline made ? Current(c, made) : null);

        /// <summary>
        /// The cloud along a path of corners, as it is previewed and made; null where the path is too short for one, under two
        /// vertices, or under six for a polygon.
        /// </summary>
        private static DxfPolyline RevCloudOf(
            RevCloudLook cloud,
            List<GeoPoint2> corners,
            bool closed,
            bool reverse,
            bool polygonal,
            double elevation
        )
        {
            var path = new DxfPolyline();

            for (int i = 0; i < corners.Count; i++)
            {
                path.AddVertexAt(i, corners[i], 0.0, 0.0, 0.0);
            }

            path.Closed = closed;
            List<GeoPoint2> points = RevCloudAlong(path, closed, cloud);
            return points.Count < (polygonal ? RevCloudFewest : 2)
                ? null
                : RevCloudPolyline(points, closed, cloud, reverse, elevation);
        }

        /// <summary>Adds a cloud in the current layer; <paramref name="say"/> whether the command says "Revision cloud finished.", as Object and Freehand do.</summary>
        private static void RevCloudAdd(CadCommandContext c, DxfPolyline cloud, bool say)
        {
            CadEditResult result = c.Apply(null, s => s.Append(c.Space, Current(c, cloud)));

            if (result.Succeeded)
            {
                RevCloudSettle(c, RevCloudStored(cloud) ?? 0.0);
            }

            if (result.Succeeded && say)
            {
                c.Write(CadTexts.Get("cmd.revcloud.revision-cloud-finished"));
            }
        }

        /// <summary>
        /// The vertices of a cloud along a curve: from its start, an arc length apart along it (each drawn between the minimum and
        /// the maximum, the same order every time), the last of a closed curve dropped where less than half the minimum is left
        /// after it; an open curve's last vertex its end. A curve shorter than the longest arc has two vertices, its start and
        /// the point halfway along it, as AutoCAD 2021 gives it (a line 15 long at arcs of 20 is (0, 0) and (7.5, 0), one 20 long
        /// (0, 0) and (20, 0)).
        /// </summary>
        private static List<GeoPoint2> RevCloudAlong(
            DxfCurve curve,
            bool closed,
            RevCloudLook cloud,
            bool halve = true
        ) => RevCloudAlong(curve, closed, cloud, out _, halve);

        private static List<GeoPoint2> RevCloudAlong(
            DxfCurve curve,
            bool closed,
            RevCloudLook cloud,
            out bool tooLarge,
            bool halve = true
        )
        {
            double length = curve.GetDistanceAtParameter(curve.EndParam);
            tooLarge = false;

            if (!(cloud.Least > 0.0) || !(length > 0.0))
            {
                return new List<GeoPoint2>();
            }

            if (length / cloud.Least > RevCloudMost)
            {
                tooLarge = true;
                return new List<GeoPoint2>();
            }

            if (halve && length < cloud.Most)
            {
                return new List<GeoPoint2> { P2(curve.GetPointAtDist(0.0)), P2(curve.GetPointAtDist(length / 2.0)) };
            }

            var points = new List<GeoPoint2>();
            var random = new Random(0);
            double at = 0.0;

            while (length - at >= cloud.Least / 2.0)
            {
                points.Add(P2(curve.GetPointAtDist(at)));
                at += cloud.Next(random);
            }

            if (!closed)
            {
                points.Add(P2(curve.EndPoint));
            }

            return points;
        }

        /// <summary>The cloud of vertices: each segment an arc bulging out of the shape, or into it where reversed.</summary>
        private static DxfPolyline RevCloudPolyline(
            List<GeoPoint2> points,
            bool closed,
            RevCloudLook cloud,
            bool reverse,
            double elevation = 0.0
        )
        {
            // A cloud of two vertices has the positive bulge, as AutoCAD 2021 draws it, whatever the shape.
            bool left = points.Count == 2 || RevCloudArea(points) > 0.0;
            double bulge = left != reverse ? RevCloudBulge : -RevCloudBulge;
            var made = new DxfPolyline();

            // Every vertex is given the bulge, the last of an open cloud too, as AutoCAD writes it.
            for (int i = 0; i < points.Count; i++)
            {
                made.AddVertexAt(i, points[i], bulge, 0.0, cloud.Width);
            }

            made.Closed = closed;

            if (elevation != 0.0)
            {
                made.Elevation = elevation;
            }

            RevCloudMark(made, cloud.Approximate);
            return made;
        }

        /// <summary>The signed area of the polygon of points, above nought where they run counter-clockwise.</summary>
        private static double RevCloudArea(List<GeoPoint2> points)
        {
            if (points.Count < 3)
            {
                return 0.0;
            }

            GeoPoint2 origin = points[0];
            double twice = 0.0;

            for (int i = 0; i < points.Count; i++)
            {
                GeoPoint2 a = points[i];
                GeoPoint2 b = points[(i + 1) % points.Count];
                twice += (a.X - origin.X) * (b.Y - origin.Y) - (b.X - origin.X) * (a.Y - origin.Y);
            }

            return twice / 2.0;
        }

        /// <summary>The arc lengths and style of a cloud, as used.</summary>
        private sealed class RevCloudLook
        {
            public RevCloudLook(double least, double most, bool calligraphy, double approximate)
            {
                Least = least;
                Most = most;
                Width = calligraphy ? most / 10.0 : 0.0;
                Approximate = approximate;
            }

            /// <summary>The approximate arc length the cloud was asked for, which its data keep.</summary>
            public double Approximate { get; }

            public double Least { get; }

            public double Most { get; }

            /// <summary>The width each arc ends with, nought for Normal, a tenth of the longest arc for Calligraphy.</summary>
            public double Width { get; }

            /// <summary>The length of the next arc: the minimum where it is the maximum, else between them.</summary>
            public double Next(Random random) => Most > Least ? Least + (Most - Least) * random.NextDouble() : Least;
        }
    }
}

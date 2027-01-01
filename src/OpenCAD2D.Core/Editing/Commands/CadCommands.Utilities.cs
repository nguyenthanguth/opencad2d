using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// The commands of the Utilities panel and the drawing utilities: SELECTALL, MEASUREGEOM (Distance, Radius, Angle, ARea),
    /// UNITS and -UNITS on the command line, LAYOUT's Rename and Set, SCRIPT, which feeds the lines of a .scr file to the
    /// command line as typed, and CECOLOR, the colour of new objects.
    /// </summary>
    internal static partial class CadCommands
    {
        // Made when UNITS writes them: a text made long before it is written stays English.
        private static string[] LengthFormats =>
            new[]
            {
                CadTexts.Get("cmd.utilities.report-formats-examples"),
                Indented("  ", CadTexts.Get("cmd.utilities.format-scientific")),
                Indented("  ", CadTexts.Get("cmd.utilities.format-decimal")),
                Indented("  ", CadTexts.Get("cmd.utilities.format-engineering")),
                Indented("  ", CadTexts.Get("cmd.utilities.format-architectural")),
                Indented("  ", CadTexts.Get("cmd.utilities.format-fractional")),
            };

        private static string[] AngleFormats =>
            new[]
            {
                CadTexts.Get("cmd.utilities.systems-of-angle-measure-examples"),
                Indented("  ", CadTexts.Get("cmd.utilities.format-decimal-degrees")),
                Indented("  ", CadTexts.Get("cmd.utilities.format-degrees-minutes-seconds")),
                Indented("  ", CadTexts.Get("cmd.utilities.format-grads")),
                Indented("  ", CadTexts.Get("cmd.utilities.format-radians")),
                Indented("  ", CadTexts.Get("cmd.utilities.format-surveyors-units")),
            };

        // A line of a table with the spaces it begins with, which no language file holds.
        private static string Indented(string spaces, string text) => CadTexts.Join(spaces, text);

        /// <summary>SELECTALL (Ctrl+A): every object of the space shown selected, those on frozen or active-viewport-frozen layers left out.</summary>
        private static IEnumerable<CadPrompt> SelectAll(CadCommandContext c)
        {
            List<string> all = c.Session.SelectableWorkingSpaceHandles();
            c.Document.Selection.Set(all);
            c.Write(CadCommandContext.Found(all.Count));
            yield break;
        }

        private static readonly string[] MeasureOptions =
        {
            "Distance",
            "Radius",
            "Angle",
            "ARea",
            "Volume",
            "Quick",
            "Mode",
            "eXit",
        };

        /// <summary>
        /// MEASUREGEOM: one measure after another, as DIST, AREA, Volume and the radius or angle of what is picked, until
        /// eXit, remembering the option last used as the default as AutoCAD 2021 does. Quick measures under the cursor
        /// (<see cref="MeasureQuick"/>); Mode says whether MEASUREGEOM starts there.
        /// </summary>
        private static IEnumerable<CadPrompt> MeasureGeom(CadCommandContext c)
        {
            string offered = "Distance";
            string choice = c.Remembered(QuickFirstKey, 0.0) != 0.0 ? "Quick" : null;

            while (true)
            {
                if (choice == null)
                {
                    yield return CadPrompt.ForKeyword(
                        CadTexts.Get("cmd.common.enter-an-option"),
                        MeasureOptions,
                        offered
                    );
                    choice = c.Input.Kind == CadInputKind.Keyword ? c.Input.Text : "eXit";
                }

                string chosen = choice;
                choice = null;
                IEnumerable<CadPrompt> measure;
                string canonical;

                if (string.Equals(chosen, "Quick", StringComparison.OrdinalIgnoreCase))
                {
                    var next = new Ref<string>();

                    foreach (CadPrompt prompt in MeasureQuick(c, next))
                    {
                        yield return prompt;
                    }

                    if (next.Value == null)
                    {
                        yield break;
                    }

                    choice = next.Value;
                    continue;
                }

                if (string.Equals(chosen, "Mode", StringComparison.OrdinalIgnoreCase))
                {
                    yield return CadPrompt.ForKeyword(
                        CadTexts.Get("cmd.utilities.always-default-to-quick-measure-behavior"),
                        new[] { "Yes", "No" },
                        c.Remembered(QuickFirstKey, 0.0) != 0.0 ? "Yes" : "No"
                    );

                    if (c.Input.Kind == CadInputKind.Keyword)
                    {
                        c.Remember(QuickFirstKey, c.Input.Is("Yes") ? 1.0 : 0.0);
                    }

                    offered = "Mode";
                    continue;
                }

                if (string.Equals(chosen, "Distance", StringComparison.OrdinalIgnoreCase))
                {
                    measure = Dist(c);
                    canonical = "Distance";
                }
                else if (string.Equals(chosen, "Radius", StringComparison.OrdinalIgnoreCase))
                {
                    measure = MeasureRadius(c);
                    canonical = "Radius";
                }
                else if (string.Equals(chosen, "Angle", StringComparison.OrdinalIgnoreCase))
                {
                    measure = MeasureAngle(c);
                    canonical = "Angle";
                }
                else if (string.Equals(chosen, "ARea", StringComparison.OrdinalIgnoreCase))
                {
                    measure = AreaBody(c, true);
                    canonical = "ARea";
                }
                else if (string.Equals(chosen, "Volume", StringComparison.OrdinalIgnoreCase))
                {
                    measure = MeasureVolume(c);
                    canonical = "Volume";
                }
                else
                {
                    yield break;
                }

                foreach (CadPrompt prompt in measure)
                {
                    yield return prompt;
                }

                offered = canonical;
            }
        }

        // Whether MEASUREGEOM starts with Quick, as its Mode option sets (Always default to quick measure behavior).
        private const string QuickFirstKey = "measuregeom.quick";

        /// <summary>
        /// MEASUREGEOM Quick: "Move cursor or [Distance/Radius/Angle/ARea/Volume/Quick/Mode/eXit] &lt;eXit&gt;:", the dimensions of what the
        /// cursor is over drawn beside it (<see cref="CadQuickMeasure"/>) and, at a click, written on the command line: the
        /// length and angle of a line, the radius of a circle, the distance to a parallel line near, the area and perimeter of the
        /// boundary the cursor is in. Enter or eXit ends MEASUREGEOM; another option goes on with that measure, named in
        /// <paramref name="next"/>.
        /// </summary>
        private static IEnumerable<CadPrompt> MeasureQuick(CadCommandContext c, Ref<string> next)
        {
            Func<double, string> angle = a => c.FormatMeasureAngle(c.Session.CountAngle(a));
            Func<double, string> length = c.FormatLength;
            Func<double, string> area = a => c.FormatArea(a);

            while (true)
            {
                double pixel = Math.Max(1E-9, c.Session.SnapAperture / 10.0);
                CadPrompt prompt = CadPrompt
                    .ForPoint(CadTexts.Get("cmd.utilities.move-cursor"), null, MeasureOptions, "eXit")
                    .Previewing(CadPreview.Making(c, input =>
                        {
                            CadQuickMeasure.Reading reading = CadQuickMeasure.Read(
                                c.Document,
                                input.Point,
                                pixel,
                                angle,
                                length,
                                area
                            );
                            return CadQuickMeasure.Entities(reading, 12.0 * pixel);
                        }));
                yield return prompt;

                if (c.Input.IsPoint)
                {
                    CadQuickMeasure.Reading reading = CadQuickMeasure.Read(
                        c.Document,
                        c.Input.Point,
                        pixel,
                        angle,
                        length,
                        area
                    );

                    foreach (string line in reading.Report)
                    {
                        c.Write(line);
                    }

                    continue;
                }

                if (c.Input.Kind != CadInputKind.Keyword || c.Input.Is("eXit"))
                {
                    yield break;
                }

                if (c.Input.Is("Quick"))
                {
                    continue;
                }

                next.Value = c.Input.Text;
                yield break;
            }
        }

        private static IEnumerable<CadPrompt> MeasureVolume(CadCommandContext c)
        {
            yield return CadPrompt.ForPoint(
                CadTexts.Get("cmd.utilities.specify-first-corner-point"),
                null,
                new[] { "Object", "Add volume", "Subtract volume", "eXit" },
                "Object"
            );

            if (c.Input.Is("eXit"))
            {
                yield break;
            }

            if (!c.Input.Is("Add volume") && !c.Input.Is("Subtract volume"))
            {
                foreach (CadPrompt prompt in VolumeOf(c, null, null))
                {
                    yield return prompt;
                }

                yield break;
            }

            double sum = 0.0;
            bool adding = c.Input.Is("Add volume");

            while (true)
            {
                yield return CadPrompt.ForPoint(
                    CadTexts.Get("cmd.utilities.specify-first-corner-point"),
                    null,
                    new[] { "Object", adding ? "Subtract volume" : "Add volume", "eXit" }
                );

                if (c.Input.Is("Add volume") || c.Input.Is("Subtract volume"))
                {
                    adding = c.Input.Is("Add volume");
                    continue;
                }

                if (c.Input.Is("eXit"))
                {
                    // AutoCAD 2021 writes the running total again when eXit leaves Add or Subtract volume.
                    c.Write(CadTexts.Format("cmd.utilities.total-volume", c.FormatVolume(sum)));
                    yield break;
                }

                if (!c.Input.IsPoint && !c.Input.Is("Object"))
                {
                    c.Write(CadTexts.Format("cmd.utilities.total-volume", c.FormatVolume(sum)));
                    yield break;
                }

                foreach (CadPrompt prompt in VolumeOf(c, adding ? "ADD" : "SUBTRACT", volume =>
                    {
                        sum += adding ? volume : -volume;
                        c.Write(CadTexts.Format("cmd.utilities.total-volume", c.FormatVolume(sum)));
                    }))
                {
                    yield return prompt;
                }
            }
        }

        private static IEnumerable<CadPrompt> VolumeOf(CadCommandContext c, string mode, Action<double> measured)
        {
            string before = mode == null ? string.Empty : CadTexts.Join(CadTexts.Format("cmd.inquiry.mode", mode), " ");

            if (c.Input.Is("Object"))
            {
                while (true)
                {
                    yield return CadPrompt.ForEntity(CadTexts.Join(before, CadTexts.Get("cmd.common.select-objects")));

                    if (c.Input.Kind != CadInputKind.Selection)
                    {
                        yield break;
                    }

                    DxfEntity picked = c.Document.FindEntity(c.Input.Handles[0]);

                    if (!TryMeasureObjectArea(picked, out double objectArea))
                    {
                        c.Write(CadTexts.Get("cmd.utilities.selected-object-does-not-have-an"));
                        continue;
                    }

                    yield return CadPrompt.ForDistance(CadTexts.Get("cmd.utilities.specify-height"));

                    if (c.Input.Kind != CadInputKind.Number)
                    {
                        yield break;
                    }

                    double objectVolume = objectArea * c.Input.Number;
                    c.Write(CadTexts.Format("cmd.utilities.volume", c.FormatVolume(objectVolume)));
                    measured?.Invoke(objectVolume);

                    if (mode == null)
                    {
                        yield break;
                    }
                }
            }

            if (!c.Input.IsPoint)
            {
                yield break;
            }

            var points = new List<GeoPoint2>();
            var bulges = new List<double>();
            var closed = new Ref<bool>();
            var ignored = new Ref<double>();

            foreach (
                CadPrompt prompt in TraceMeasurePath(c, c.Input.Point, before, false, points, bulges, closed, ignored)
            )
            {
                yield return prompt;
            }

            if (points.Count < 2)
            {
                yield break;
            }

            MeasureClosedPath(points, bulges, out double area, out _);
            yield return CadPrompt.ForDistance(CadTexts.Get("cmd.utilities.specify-height"));

            if (c.Input.Kind != CadInputKind.Number)
            {
                yield break;
            }

            double volume = area * c.Input.Number;
            c.Write(CadTexts.Format("cmd.utilities.volume", c.FormatVolume(volume)));
            measured?.Invoke(volume);
        }

        private static IEnumerable<CadPrompt> MeasureRadius(CadCommandContext c)
        {
            while (true)
            {
                yield return CadPrompt.ForEntity(CadTexts.Get("cmd.common.select-arc-or-circle"));

                if (c.Input.Kind != CadInputKind.Selection)
                {
                    yield break;
                }

                DxfEntity picked = c.Document.FindEntity(c.Input.Handles[0]);
                double radius =
                    picked is DxfCircle circle ? circle.Radius
                    : picked is DxfArc arc ? arc.Radius
                    : double.NaN;

                if (double.IsNaN(radius))
                {
                    c.Write(CadTexts.Get("cmd.utilities.object-selected-is-not-a-circle"));
                    continue;
                }

                c.Write(CadTexts.Format("cmd.utilities.radius", c.FormatLength(radius)));
                c.Write(CadTexts.Format("cmd.utilities.diameter", c.FormatLength(2.0 * radius)));
                yield break;
            }
        }

        /// <summary>The angle an arc spans, two lines make where they meet (towards their far ends), or three points make at the first.</summary>
        private static IEnumerable<CadPrompt> MeasureAngle(CadCommandContext c)
        {
            yield return CadPrompt.ForEntity(
                CadTexts.Get("cmd.utilities.select-arc-circle-line-or"),
                null,
                "Specify vertex"
            );
            double angle;

            if (c.Input.Kind == CadInputKind.Selection)
            {
                DxfEntity picked = c.Document.FindEntity(c.Input.Handles[0]);

                if (picked is DxfArc arc)
                {
                    angle = CadGrips.Sweep(arc.StartAngle, arc.EndAngle);
                }
                else if (picked is DxfCircle circle)
                {
                    GeoPoint2 center = Flat(circle.Center);
                    GeoPoint2 first =
                        c.Input.IsPickedAt && (c.Input.Point - center).Length > c.Session.Tolerance.EqualPoint
                            ? c.Input.Point
                            : new GeoPoint2(center.X + circle.Radius, center.Y);
                    yield return CadPrompt.ForPoint(
                        CadTexts.Get("cmd.utilities.specify-second-angle-endpoint"),
                        center
                    );

                    if (!c.Input.IsPoint)
                    {
                        yield break;
                    }

                    angle = Between(first - center, c.Input.Point - center);
                }
                else if (picked is DxfLine line)
                {
                    yield return CadPrompt.ForEntity(CadTexts.Get("cmd.common.select-second-line"));

                    if (
                        c.Input.Kind != CadInputKind.Selection
                        || !(c.Document.FindEntity(c.Input.Handles[0]) is DxfLine other)
                        || ReferenceEquals(other, line)
                    )
                    {
                        c.Write(CadTexts.Get("cmd.utilities.object-selected-is-not-a-second"));
                        yield break;
                    }

                    if (!Meet(line, other, c.Session.Tolerance, out GeoPoint2 vertex))
                    {
                        c.Write(CadTexts.Get("cmd.utilities.lines-are-parallel"));
                        yield break;
                    }

                    angle = Between(FarEnd(line, vertex) - vertex, FarEnd(other, vertex) - vertex);
                }
                else
                {
                    c.Write(CadTexts.Get("cmd.utilities.object-selected-is-not-an-arc"));
                    yield break;
                }
            }
            else if (c.Input.IsNone)
            {
                yield return CadPrompt.ForPoint(CadTexts.Get("cmd.common.specify-angle-vertex"));

                if (!c.Input.IsPoint)
                {
                    yield break;
                }

                GeoPoint2 vertex = c.Input.Point;
                yield return CadPrompt.ForPoint(CadTexts.Get("cmd.utilities.specify-first-angle-endpoint"), vertex);

                if (!c.Input.IsPoint)
                {
                    yield break;
                }

                GeoPoint2 first = c.Input.Point;
                yield return CadPrompt.ForPoint(CadTexts.Get("cmd.utilities.specify-second-angle-endpoint"), vertex);

                if (!c.Input.IsPoint)
                {
                    yield break;
                }

                angle = Between(first - vertex, c.Input.Point - vertex);
            }
            else
            {
                yield break;
            }

            // Written as a direction of that many degrees is, counted by ANGBASE and ANGDIR, as AutoCAD 2021 writes it: 30
            // degrees as 60 where angles are counted from north, clockwise; degree sign only in decimal degrees (AUNITS 0).
            c.Write(CadTexts.Format("cmd.utilities.angle", c.FormatMeasureAngle(c.Session.CountAngle(angle))));
        }

        private static GeoPoint2 FarEnd(DxfLine line, GeoPoint2 from)
        {
            var start = new GeoPoint2(line.StartPoint.X, line.StartPoint.Y);
            var end = new GeoPoint2(line.EndPoint.X, line.EndPoint.Y);
            return (start - from).Length > (end - from).Length ? start : end;
        }

        /// <summary>The angle between two ways, nought to pi; nought where either has no length.</summary>
        private static double Between(GeoVector2 u, GeoVector2 v)
        {
            double lengths = u.Length * v.Length;
            return lengths > 0.0 ? Math.Acos(Math.Max(-1.0, Math.Min(1.0, (u.X * v.X + u.Y * v.Y) / lengths))) : 0.0;
        }

        /// <summary>
        /// UNITS: the window's Drawing Units, shown again after Direction Control's pick of two points, its values written to
        /// the header on OK as one undo step; with no window, the prompts of -UNITS.
        /// </summary>
        private static IEnumerable<CadPrompt> Units(CadCommandContext c)
        {
            var request = new CadUnitsRequest(c.Database);

            while (true)
            {
                request.Action = CadDialogAction.Cancel;

                if (!c.Session.Request("UNITS", c.Document, request))
                {
                    foreach (CadPrompt prompt in UnitsTyped(c))
                    {
                        yield return prompt;
                    }

                    yield break;
                }

                if (request.Action != CadDialogAction.SelectObjects)
                {
                    break;
                }

                yield return CadPrompt.ForPoint(CadTexts.Get("cmd.utilities.pick-angle"));

                if (!c.Input.IsPoint)
                {
                    continue;
                }

                GeoPoint2 from = c.Input.Point;
                yield return CadPrompt.ForPoint(CadTexts.Get("cmd.common.specify-second-point"), from);

                if (c.Input.IsPoint && (c.Input.Point - from).Length > 0.0)
                {
                    GeoVector2 way = c.Session.Ucs.ToUcs(c.Input.Point) - c.Session.Ucs.ToUcs(from);
                    double angle = Math.Atan2(way.Y, way.X);
                    request.BaseAngle = angle < 0.0 ? angle + 2.0 * Math.PI : angle;
                }
            }

            if (request.Action != CadDialogAction.Ok)
            {
                yield break;
            }

            DxfDatabase database = c.Database;
            var records = new List<CadEditRecord>();
            Setting(records, "$LUNITS", database.Lunits, request.LengthUnits);
            Setting(records, "$LUPREC", database.Luprec, request.LengthPrecision);
            Setting(records, "$AUNITS", database.Aunits, request.AngleUnits);
            Setting(records, "$AUPREC", database.Auprec, request.AnglePrecision);
            Setting(records, "$ANGBASE", database.Angbase, request.BaseAngle);
            Setting(records, "$ANGDIR", database.Angdir ? 1 : 0, request.Clockwise ? 1 : 0);
            Setting(records, "$INSUNITS", (int)database.Insunits, (int)request.InsertionUnits);

            if (records.Count > 0)
            {
                c.Session.TellingVariables(() => c.Document.KeptReals.Writing(c.Document, () => c.Apply(records, s =>
                        {
                            s.Database.Lunits = request.LengthUnits;
                            s.Database.Luprec = request.LengthPrecision;
                            s.Database.Aunits = request.AngleUnits;
                            s.Database.Auprec = request.AnglePrecision;
                            s.Database.Angbase = request.BaseAngle;
                            s.Database.Angdir = request.Clockwise;

                            if (s.Database.Insunits != request.InsertionUnits)
                            {
                                SetInsunits(s.Database, request.InsertionUnits);
                            }
                        })));
            }
        }

        /// <summary>
        /// -UNITS: how lengths and angles are shown ($LUNITS, $LUPREC, $AUNITS, $AUPREC), the direction of angle nought ($ANGBASE)
        /// and whether angles grow clockwise ($ANGDIR), asked in AutoCAD's words; Enter keeps each, and what changed is set at the
        /// end as one undo step.
        /// </summary>
        private static IEnumerable<CadPrompt> UnitsTyped(CadCommandContext c)
        {
            DxfDatabase database = c.Database;
            var answer = new Ref<int>();

            foreach (string line in LengthFormats)
            {
                c.Write(line);
            }

            foreach (
                CadPrompt prompt in WholeIn(
                    c,
                    CadTexts.Get("cmd.utilities.enter-choice-1-to-5"),
                    1,
                    5,
                    database.Lunits,
                    answer
                )
            )
            {
                yield return prompt;
            }

            int lunits = answer.Value;
            int luprec;

            if (lunits == 4 || lunits == 5)
            {
                c.Write(CadTexts.Get("cmd.utilities.enter-denominator-of-smallest-fraction-to"));

                while (true)
                {
                    foreach (
                        CadPrompt prompt in WholeIn(
                            c,
                            CadTexts.Get("cmd.utilities.1-2-4-8-16-32"),
                            1,
                            256,
                            1 << Math.Max(0, Math.Min(8, database.Luprec)),
                            answer
                        )
                    )
                    {
                        yield return prompt;
                    }

                    if ((answer.Value & (answer.Value - 1)) == 0)
                    {
                        break;
                    }

                    c.Write(CadTexts.Get("cmd.utilities.invalid-choice"));
                }

                luprec = (int)Math.Round(Math.Log(answer.Value, 2.0));
            }
            else
            {
                foreach (
                    CadPrompt prompt in WholeIn(
                        c,
                        CadTexts.Get("cmd.utilities.enter-number-of-digits-to-right"),
                        0,
                        8,
                        database.Luprec,
                        answer
                    )
                )
                {
                    yield return prompt;
                }

                luprec = answer.Value;
            }

            foreach (string line in AngleFormats)
            {
                c.Write(line);
            }

            foreach (
                CadPrompt prompt in WholeIn(
                    c,
                    CadTexts.Get("cmd.utilities.enter-choice-1-to-5"),
                    1,
                    5,
                    database.Aunits + 1,
                    answer
                )
            )
            {
                yield return prompt;
            }

            int aunits = answer.Value - 1;

            int clampedAuprec = Math.Max(0, Math.Min(8, database.Auprec));

            foreach (
                CadPrompt prompt in WholeIn(
                    c,
                    CadTexts.Get("cmd.utilities.enter-number-of-fractional-places-for"),
                    0,
                    8,
                    clampedAuprec,
                    answer
                )
            )
            {
                yield return prompt;
            }

            int auprec = answer.Value;

            bool clockwise = database.Angdir;
            string DirectionText(double ccwRadians, int dimzin = 0) =>
                CadUnits.Angle(CadUnits.FromDirection(ccwRadians, 0.0, clockwise), aunits, auprec, dimzin);

            string zero = DirectionText(0.0);
            c.Write(CadTexts.Format("cmd.utilities.direction-for-angle", zero));
            c.Write(Indented("   ", CadTexts.Format("cmd.utilities.east-3-oclock", zero)));
            c.Write(Indented("   ", CadTexts.Format("cmd.utilities.north-12-oclock", DirectionText(Math.PI / 2.0))));
            c.Write(Indented("   ", CadTexts.Format("cmd.utilities.west-9-oclock", DirectionText(Math.PI))));
            c.Write(Indented("   ", CadTexts.Format("cmd.utilities.south-6-oclock", DirectionText(1.5 * Math.PI))));

            double angbase = database.Angbase;
            string promptZero = DirectionText(0.0, database.Dimzin);
            string shown = DirectionText(angbase, database.Dimzin);

            while (true)
            {
                yield return CadPrompt.ForPoint(
                    CadTexts.Format("cmd.utilities.enter-direction-for-angle", promptZero),
                    null,
                    null,
                    shown,
                    true
                );

                if (c.Input.IsNone)
                {
                    break;
                }

                if (c.Input.IsPoint)
                {
                    GeoPoint2 first = c.Input.Point;
                    yield return CadPrompt.ForPoint(CadTexts.Get("cmd.common.specify-second-point"), first);

                    if (!c.Input.IsPoint)
                    {
                        yield break;
                    }

                    GeoVector2 dir = c.Input.Point - first;

                    if (dir.Length <= c.Session.Tolerance.EqualPoint)
                    {
                        continue;
                    }

                    angbase = CadUnits.NormalizeAngle(c.Session.Ucs.AngleToUcs(Math.Atan2(dir.Y, dir.X)));
                    break;
                }

                if (
                    c.Input.Kind == CadInputKind.Text
                    && CadUnits.TryAngle(c.Input.Text, aunits, out double parsedAngle)
                    && !double.IsNaN(parsedAngle)
                    && !double.IsInfinity(parsedAngle)
                )
                {
                    angbase = CadUnits.NormalizeAngle(CadUnits.ToDirection(parsedAngle, 0.0, clockwise));
                    break;
                }

                c.Write(CadTexts.Get("cmd.utilities.requires-valid-numeric-angle-or-two"));
            }

            yield return CadPrompt.ForKeyword(
                CadTexts.Get("cmd.utilities.measure-angles-clockwise"),
                new[] { "Yes", "No" },
                database.Angdir ? "Yes" : "No"
            );

            if (c.Input.Kind != CadInputKind.Keyword)
            {
                yield break;
            }

            bool angdir = c.Input.Is("Yes");
            var records = new List<CadEditRecord>();
            Setting(records, "$LUNITS", database.Lunits, lunits);
            Setting(records, "$LUPREC", database.Luprec, luprec);
            Setting(records, "$AUNITS", database.Aunits, aunits);
            Setting(records, "$AUPREC", database.Auprec, auprec);
            Setting(records, "$ANGBASE", database.Angbase, angbase);
            Setting(records, "$ANGDIR", database.Angdir ? 1 : 0, angdir ? 1 : 0);

            if (records.Count > 0)
            {
                c.Document.KeptReals.Writing(c.Document, () => c.Apply(records, s =>
                    {
                        s.Database.Lunits = lunits;
                        s.Database.Luprec = luprec;
                        s.Database.Aunits = aunits;
                        s.Database.Auprec = auprec;
                        s.Database.Angbase = angbase;
                        s.Database.Angdir = angdir;
                    }));
            }
        }

        /// <summary>Asks a whole number from <paramref name="low"/> to <paramref name="high"/> until one is given; Enter keeps the one offered.</summary>
        private static IEnumerable<CadPrompt> WholeIn(
            CadCommandContext c,
            string message,
            int low,
            int high,
            int offered,
            Ref<int> result
        )
        {
            result.Value = offered;

            while (true)
            {
                yield return CadPrompt.ForInteger(message, null, offered.ToString(CultureInfo.InvariantCulture));

                if (c.Input.Kind != CadInputKind.Number)
                {
                    yield break;
                }

                if (c.Input.Number >= low && c.Input.Number <= high)
                {
                    result.Value = (int)c.Input.Number;
                    yield break;
                }

                c.Write(
                    CadTexts.Format(
                        "cmd.common.requires-integer-between",
                        low.ToString(CultureInfo.InvariantCulture),
                        high.ToString(CultureInfo.InvariantCulture)
                    )
                );
            }
        }

        /// <summary>
        /// CECOLOR: the colour new objects are drawn in ($CECOLOR), as AutoCAD asks it: ByLayer, ByBlock, a name from red to
        /// white, an index 1 to 255 or a true colour (10,20,30, or after Truecolor), one undo step; Enter keeps it. The colour
        /// books are not here, said on the command line.
        /// </summary>
        private static IEnumerable<CadPrompt> CurrentColor(CadCommandContext c) =>
            CurrentColorAsked(c, CadTexts.Get("cmd.utilities.enter-new-object-color"), ColorShown, true);

        /// <summary>
        /// The prompt of CECOLOR and -COLOR, each in its own words and with its own way of offering the colour; -COLOR takes a
        /// true colour after Truecolor only, as AutoCAD 2021's.
        /// </summary>
        private static IEnumerable<CadPrompt> CurrentColorAsked(
            CadCommandContext c,
            string message,
            Func<DxfColor, string> offered,
            bool trueColorTyped = false
        )
        {
            string shown = offered(c.Database.CurrentColor);
            yield return CadPrompt.ForKeywordOrText(message, new[] { "Truecolor", "COlorbook" }, shown);

            if (c.Input.Is("COlorbook"))
            {
                c.Write(CadTexts.Get("cmd.utilities.color-books-are-not-available-here"));
                yield break;
            }

            DxfColor color;

            if (c.Input.Is("Truecolor"))
            {
                var given = new Ref<DxfColor>();

                foreach (CadPrompt prompt in AskTrueColor(c, given))
                {
                    yield return prompt;
                }

                if (given.Value == null)
                {
                    yield break;
                }

                color = given.Value;
            }
            else
            {
                if (c.Input.Kind != CadInputKind.Text)
                {
                    yield break;
                }

                string error = ParseCurrentColor(c.Input.Text.Trim(), out color);

                if (error == null && color.IsByColor && !trueColorTyped)
                {
                    error = CadTexts.Get("cmd.common.color-number-required");
                }

                if (error != null)
                {
                    c.Write(error);
                    yield break;
                }
            }

            string refused = SetCurrentColor(c, color);

            if (refused != null)
            {
                c.Write(refused);
            }
        }

        /// <summary>Sets the colour of new objects as one undo step; gives the words where the drawing cannot hold it.</summary>
        private static string SetCurrentColor(CadCommandContext c, DxfColor color)
        {
            DxfColor old = c.Database.CurrentColor;

            if (color.Equals(old))
            {
                c.Session.IsVariableGiven = true;
                return null;
            }

            if (color.IsByColor && !c.Database.File.Supports(1018))
            {
                return CadTexts.Get("cmd.utilities.true-colours-need-a-drawing-of");
            }

            c.Apply(
                new[]
                {
                    new CadEditRecord(
                        CadEditRecordKind.SettingChanged,
                        null,
                        "$CECOLOR",
                        ColorShown(old),
                        CadPropertyEditor.ColorName(color)
                    ),
                },
                s => s.Database.CurrentColor = color
            );
            return null;
        }

        private static void Setting(List<CadEditRecord> records, string name, double old, double value)
        {
            if (old != value)
            {
                records.Add(
                    new CadEditRecord(CadEditRecordKind.SettingChanged, null, name, Values(old), Values(value))
                );
            }
        }

        private static CadSpace FindLayout(CadCommandContext c, string name)
        {
            foreach (CadSpace space in c.Document.Spaces)
            {
                if (string.Equals(space.Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    return space;
                }
            }

            return null;
        }

        /// <summary>
        /// SCRIPT: with FILEDIA 1 (when interactive and a window handles GETFILED) opens the Select Script File dialog; with
        /// FILEDIA 0, inside a script/LISP/program call, or without a dialog host, prompts "Enter script file name:". Feeds the
        /// lines once SCRIPT ends as AutoCAD 2021 reads them, appending .scr unless already ending in .scr and printing
        /// "&lt;leaf&gt;": Can't find file. when missing.
        /// </summary>
        private static IEnumerable<CadPrompt> Script(CadCommandContext c)
        {
            string offered = c.Document.HasFile ? Path.ChangeExtension(c.Document.FileName, ".scr") : null;
            string name = null;
            bool asked = false;

            if (
                c.Session.FileDialogs
                && !c.Session.IsScriptRunning
                && !c.Session.IsLispFeeding
                && !c.Session.IsProgramFeeding
            )
            {
                CadUiRequestEventArgs reply = c.Session.Ask(
                    "GETFILED",
                    c.Document,
                    new CadGetFileRequest(
                        CadTexts.Get("cmd.utilities.select-script-file"),
                        offered ?? string.Empty,
                        "scr",
                        4
                    )
                );

                if (reply.Handled)
                {
                    asked = true;
                    name = reply.Answer?.Trim().Trim('"');
                }
            }

            if (!asked)
            {
                yield return CadPrompt.ForString(CadTexts.Get("cmd.utilities.enter-script-file-name"), offered);
                name = c.Input.Kind == CadInputKind.Text ? c.Input.Text.Trim().Trim('"') : offered;
            }

            if (string.IsNullOrEmpty(name))
            {
                yield break;
            }

            string withExt = WithDefaultExtension(name, ".scr", ".scr");
            // A name with no folder is looked for on the support path, not beside the drawing, unless LEGACYCODESEARCH is on.
            string found = c.Session.FindCodeFile(withExt);
            string resolved = found ?? withExt;
            string[] lines = found == null ? null : ReadScriptLines(found, out resolved);

            if (lines == null)
            {
                // A server that does not answer is why, where it is one.
                Unanswered(c, resolved);
                c.Write(CadTexts.Format("cmd.common.file-not-found", SafeLeafName(withExt)));
                yield break;
            }

            c.Session.QueueScript(new List<string>(lines), resolved);
        }

        /// <summary>Reads the lines of a script file.</summary>
        /// <param name="path">The file's full path, as SCRIPT found it.</param>
        /// <param name="resolved">The path the file was looked for at.</param>
        /// <returns>The lines; null where the file cannot be read.</returns>
        internal static string[] ReadScriptLines(string path, out string resolved)
        {
            resolved = path;

            try
            {
                CadShareProbe.Shared.Demand(resolved);
                return File.ReadAllLines(resolved);
            }
            catch (Exception exception)
                when (exception is IOException
                    || exception is UnauthorizedAccessException
                    || exception is ArgumentException
                    || exception is NotSupportedException
                )
            {
                GeometryHelperLog.Debug(
                    "CadCommands: the script " + resolved + " could not be read: " + exception.Message
                );
                return null;
            }
        }

        /// <summary>RSCRIPT: restarts the current or most recently run script from line 1; writes *Invalid* when no script has run yet.</summary>
        private static IEnumerable<CadPrompt> RepeatScript(CadCommandContext c)
        {
            if (!c.Session.QueueRepeatScript())
            {
                c.Write(CadTexts.Get("cmd.common.invalid-mark"));
            }

            yield break;
        }

        /// <summary>DELAY: pauses for 0 to 32767 milliseconds, matching AutoCAD 2021's prompt, range refusal and empty-Enter exit.</summary>
        private static IEnumerable<CadPrompt> Delay(CadCommandContext c)
        {
            string refusal = CadTexts.Get("cmd.utilities.requires-an-integer-between-0-and");

            while (true)
            {
                yield return CadPrompt
                    .ForInteger(CadTexts.Get("cmd.utilities.enter-delay-time-in-milliseconds"))
                    .Refusing(refusal);

                if (c.Input.Kind != CadInputKind.Number)
                {
                    yield break;
                }

                int milliseconds = (int)c.Input.Number;

                if (milliseconds >= 0 && milliseconds <= short.MaxValue)
                {
                    if (milliseconds > 0)
                    {
                        c.Session.WaitDelay(milliseconds);
                    }

                    yield break;
                }

                c.Write(refusal);
            }
        }

        /// <summary>RESUME / 'RESUME: continues a script paused on an error from its next token/line; silent when no script is paused.</summary>
        private static IEnumerable<CadPrompt> ResumeScript(CadCommandContext c)
        {
            c.Session.QueueResumeScript();
            yield break;
        }

        /// <summary>UNDEFINE: disables a built-in command or system variable by exact name so only a leading dot reaches it (or a c: function replaces it).</summary>
        private static IEnumerable<CadPrompt> Undefine(CadCommandContext c) => ToggleDefined(c, undefine: true);

        /// <summary>REDEFINE: restores a built-in command or system variable disabled by UNDEFINE.</summary>
        private static IEnumerable<CadPrompt> Redefine(CadCommandContext c) => ToggleDefined(c, undefine: false);

        private static IEnumerable<CadPrompt> ToggleDefined(CadCommandContext c, bool undefine)
        {
            yield return CadPrompt.ForString(CadTexts.Get("cmd.utilities.enter-command-name"));
            string typed = c.Input.Kind == CadInputKind.Text ? c.Input.Text.Trim() : string.Empty;

            if (typed.Length == 0)
            {
                c.Write(CadTexts.Get("cmd.utilities.unknown-command-name"));
                yield break;
            }

            string stripped = CadCommandSession.StripPrefixes(typed, out _);
            CadCommand command = c.Session.Registry.FindByName(stripped) ?? c.Session.Registry.FindGrouped(stripped);
            CadSystemVariable variable = command == null ? c.Session.Registry.FindVariableByName(stripped) : null;

            if (command == null && variable == null)
            {
                c.Write(CadTexts.Get("cmd.utilities.unknown-command-name"));
                yield break;
            }

            string canonical = command?.Name ?? variable.Name;

            if (undefine)
            {
                c.Session.Undefine(canonical);
            }
            else
            {
                c.Session.Redefine(canonical);
            }
        }

        /// <summary>REINIT: reloads the command aliases of acad.pgp into this drawing's session, as <see cref="ReloadPgp"/> does, and has the window do the same for its other drawings (<see cref="CadCommandSession.PgpReloaded"/>); no Re-initialization dialog is shown and nothing is asked of a window.</summary>
        private static IEnumerable<CadPrompt> Reinit(CadCommandContext c)
        {
            ReloadPgpEverywhere(c);
            yield break;
        }

        /// <summary>Reloads this session's command aliases from acad.pgp and tells the window to do the same for the other drawings (used by <c>RE-INIT</c> bit 16 and <c>REINIT</c>).</summary>
        private static void ReloadPgpEverywhere(CadCommandContext c)
        {
            ReloadPgp(c.Session);
            c.Session.RaisePgpReloaded();
        }

        /// <summary>
        /// Reads the aliases acad.pgp holds that a registry can use, for the files <see cref="CadPgpFile.FilesOf"/> gives, the later
        /// file winning: an alias whose command the registry does not have is left out, and so is one that is the name of another
        /// command (a name wins over an alias, as AutoCAD's DXFOUT, *SAVEAS shows).
        /// </summary>
        /// <param name="registry">The registry.</param>
        /// <param name="files">The files, in order.</param>
        /// <returns>The aliases in alphabetical order; null where a file could not be read (nothing is then to be changed).</returns>
        internal static List<KeyValuePair<string, string>> UsablePgpAliases(
            CadCommandRegistry registry,
            IEnumerable<string> files
        )
        {
            var found = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            foreach (string path in files)
            {
                List<string> lines;

                try
                {
                    lines = CadPgpFile.ReadLines(path);
                }
                catch (Exception exception)
                    when (exception is IOException
                        || exception is UnauthorizedAccessException
                        || exception is ArgumentException
                        || exception is NotSupportedException
                        || exception is System.Security.SecurityException
                    )
                {
                    GeometryHelperLog.Debug("CadCommands: acad.pgp could not be read: " + exception.Message);
                    return null;
                }

                foreach (KeyValuePair<string, string> pair in CadShortcuts.ReadPgp(lines, out _))
                {
                    bool targetKnown =
                        registry.FindByName(pair.Value) != null || registry.FindVariableByName(pair.Value) != null;

                    // A command's own name wins over an alias; skip entries whose alias collides with another command name.
                    bool namesAnother =
                        registry.FindByName(pair.Key) != null
                        && !string.Equals(pair.Key, pair.Value, StringComparison.OrdinalIgnoreCase);

                    if (targetKnown && !namesAnother)
                    {
                        found[pair.Key] = pair.Value;
                    }
                }
            }

            return found.ToList();
        }

        /// <summary>
        /// Reads the command aliases of the user's acad.pgp (<see cref="CadPgpFile.FilesOf"/>) into a session, as AutoCAD's REINIT
        /// does: those it gave before and the file no longer holds are taken back (an alias it replaced is as it was), and those it holds are
        /// set over the session's own. Nothing is changed where a file could not be read.
        /// </summary>
        /// <param name="session">The session.</param>
        /// <returns>Whether a file was read.</returns>
        internal static bool ReloadPgp(CadCommandSession session)
        {
            List<string> files = CadPgpFile.FilesOf(
                session.Document.SupportFolders,
                session.UserPgpPathSource?.Invoke()
            );
            CadCommandRegistry registry = session.Registry;
            List<KeyValuePair<string, string>> usable = UsablePgpAliases(registry, files);

            if (usable == null)
            {
                return false;
            }

            ForgetPgp(registry);

            if (usable.Count > 0)
            {
                var aliases = registry.Shortcuts.Aliases.ToDictionary(
                    p => p.Key,
                    p => p.Value,
                    StringComparer.OrdinalIgnoreCase
                );

                foreach (KeyValuePair<string, string> pair in usable)
                {
                    aliases.TryGetValue(pair.Key, out string before);

                    if (!string.Equals(before, pair.Value, StringComparison.OrdinalIgnoreCase))
                    {
                        registry.PgpApplied[pair.Key] = new CadPgpFile.Applied(pair.Value, before);
                        aliases[pair.Key] = pair.Value;
                    }
                }

                registry.Shortcuts = new CadShortcuts(aliases, registry.Shortcuts.Keys);
            }

            return files.Count > 0;
        }

        /// <summary>Takes back the aliases acad.pgp gave a registry: each is as it was before, or gone where it was new, unless something else has changed it since.</summary>
        private static void ForgetPgp(CadCommandRegistry registry)
        {
            if (registry.PgpApplied.Count == 0)
            {
                return;
            }

            var aliases = registry.Shortcuts.Aliases.ToDictionary(
                p => p.Key,
                p => p.Value,
                StringComparer.OrdinalIgnoreCase
            );

            foreach (KeyValuePair<string, CadPgpFile.Applied> applied in registry.PgpApplied)
            {
                if (
                    aliases.TryGetValue(applied.Key, out string now)
                    && string.Equals(now, applied.Value.Target, StringComparison.OrdinalIgnoreCase)
                )
                {
                    // What it replaced comes back only where its command is still there (a plugin may be unloaded since).
                    if (
                        applied.Value.Replaced == null
                        || (
                            registry.FindByName(applied.Value.Replaced) == null
                            && registry.FindVariableByName(applied.Value.Replaced) == null
                        )
                    )
                    {
                        aliases.Remove(applied.Key);
                    }
                    else
                    {
                        aliases[applied.Key] = applied.Value.Replaced;
                    }
                }
            }

            registry.PgpApplied.Clear();
            registry.Shortcuts = new CadShortcuts(aliases, registry.Shortcuts.Keys);
        }
    }
}

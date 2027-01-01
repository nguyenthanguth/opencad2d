using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>DIM, AutoCAD's one dimension command since 2016: the kind of dimension follows what is picked.</summary>
    /// <remarks>
    /// A click on a line dimensions the line, a click on another line then the angle of the two; a click on a circle its
    /// diameter, on an arc its radius; a click on nothing (or a point typed or snapped) starts a linear dimension from that point. The
    /// options run the commands of their names: Angular DIMANGULAR, Baseline DIMBASELINE, Continue DIMCONTINUE, Ordinate
    /// DIMORDINATE; aliGn puts dimensions on the line of a base one, Distribute spaces them evenly or an offset apart, Layer
    /// sets the layer new dimensions go on (AutoCAD's DIMLAYER) and Undo takes back the last dimension made. DIM asks again
    /// after each one until Enter; the whole run is one undo step.
    /// </remarks>
    internal static partial class CadCommands
    {
        private static IEnumerable<CadPrompt> Dim(CadCommandContext c)
        {
            if (DimStyle(c, null) == null)
            {
                c.Write(CadTexts.Get("cmd.common.no-dimension-style"));
                yield break;
            }

            var undoStack = new List<Action>();
            string[] keywords =
            {
                "Angular",
                "Baseline",
                "Continue",
                "Ordinate",
                "aliGn",
                "Distribute",
                "Layer",
                "Undo",
            };

            while (true)
            {
                GeoPoint2 lastBefore = c.Session.LastPoint;
                yield return CadPrompt
                    .ForPoint(
                        CadTexts.Get("cmd.dimension-dim.select-objects-or-specify-first-extension"),
                        null,
                        keywords
                    )
                    .SnappingFrom(lastBefore);
                IEnumerable<CadPrompt> step;
                bool twoOrigins = false;

                if (c.Input.IsPoint)
                {
                    GeoPoint2 at = c.Input.Point;
                    // A point an object snap gave is an origin, as AutoCAD's DIM takes it, not a pick of the object under it.
                    bool snapped = c.Input.Snap != null && c.Input.Snap.Kind != CadSnapKind.None;
                    PolySide side = null;
                    DxfEntity picked = c.Input.Text == null && !snapped ? Dimensionable(c, at, out side) : null;
                    twoOrigins = picked == null;
                    step = twoOrigins ? DimLine(c, false, at, lastBefore) : DimObject(c, picked, at, side);
                }
                else if (c.Input.Is("Angular"))
                {
                    step = DimAngular(c);
                }
                else if (c.Input.Is("Baseline") || c.Input.Is("Continue"))
                {
                    step = DimChain(c, c.Input.Is("Baseline"), true);
                }
                else if (c.Input.Is("Ordinate"))
                {
                    step = DimOrdinateFrom(c, null, fromDim: true);
                }
                else if (c.Input.Is("aliGn") || c.Input.Is("Distribute"))
                {
                    step = DimAlign(c, c.Input.Is("Distribute"), undo => undoStack.Add(undo));
                }
                else if (c.Input.Is("Layer"))
                {
                    string previousLayer = c.Session.DimLayer;
                    step = DimLayerOption(c, () =>
                    {
                        if (!string.Equals(c.Session.DimLayer, previousLayer, StringComparison.Ordinal))
                        {
                            string restore = previousLayer;
                            undoStack.Add(() => c.Session.DimLayer = restore);
                        }
                    });
                }
                else if (c.Input.Is("Undo"))
                {
                    if (undoStack.Count == 0)
                    {
                        c.Write(CadTexts.Get("cmd.common.nothing-to-undo"));
                    }
                    else
                    {
                        Action undo = undoStack[undoStack.Count - 1];
                        undoStack.RemoveAt(undoStack.Count - 1);
                        undo();
                    }

                    continue;
                }
                else
                {
                    yield break;
                }

                var before = new HashSet<string>(Dimensions(c), StringComparer.OrdinalIgnoreCase);

                foreach (CadPrompt prompt in step)
                {
                    yield return prompt;
                }

                // Enter at DIM's two-origin second-origin or location prompt exits DIM, as AutoCAD 2021 does.
                if (twoOrigins && c.Input.IsNone)
                {
                    yield break;
                }

                // The dimensions the step made, in the order the space holds them, that Undo takes back one at a time.
                foreach (string handle in Dimensions(c))
                {
                    if (!before.Contains(handle))
                    {
                        string eraseHandle = handle;
                        undoStack.Add(() => EraseAll(c, new[] { eraseHandle }));
                    }
                }
            }
        }

        /// <summary>The handles of the dimensions of the current space, in the order it holds them.</summary>
        private static List<string> Dimensions(CadCommandContext c) =>
            c.Space.Block.OfType<DxfDimension>().Where(d => !d.IsErased).Select(d => d.Handle).ToList();

        /// <summary>
        /// The side of a light polyline DIM took as a line or an arc of its own: the polyline and the marker of the side, 1 for
        /// its first, which the dimension's ties name.
        /// </summary>
        private sealed class PolySide
        {
            internal PolySide(DxfPolyline polyline, int marker)
            {
                Polyline = polyline;
                Marker = marker;
            }

            internal DxfPolyline Polyline { get; }

            internal int Marker { get; }

            /// <summary>Whether two sides are the same side of the same polyline (both null are not).</summary>
            internal static bool Same(PolySide one, PolySide other) =>
                one != null
                && other != null
                && string.Equals(one.Polyline.Handle, other.Polyline.Handle, StringComparison.OrdinalIgnoreCase)
                && one.Marker == other.Marker;
        }

        /// <summary>
        /// The line, circle or arc under a point picked, as DIM highlights one under the cursor; null for none. A polyline of the
        /// plan gives the side nearest the point, a line or an arc of its own (a RECTANG's four sides are four lines), with
        /// <paramref name="side"/> saying which side of which polyline; <paramref name="side"/> is null for any other object.
        /// </summary>
        private static DxfEntity Dimensionable(CadCommandContext c, GeoPoint2 at, out PolySide side)
        {
            side = null;
            double equal = c.Session.Tolerance.EqualPoint;

            foreach (string handle in c.Document.GetPickIndex(c.Space).Pick(at.X, at.Y, c.Session.PickAperture))
            {
                DxfEntity entity = c.Document.FindEntity(handle);

                if (entity is DxfPolyline polyline && Flat(polyline))
                {
                    DxfEntity part = SideAt(polyline, at, c.Session.Tolerance, out int segment);

                    if (part is DxfLine || (part is DxfArc partArc && partArc.Radius > equal))
                    {
                        side = new PolySide(polyline, segment + 1);
                        return part;
                    }

                    continue;
                }

                if (
                    entity is DxfLine
                    || (entity is DxfCircle circle && circle.Normal.Z > 0.0 && circle.Radius > equal)
                    || (entity is DxfArc arc && arc.Normal.Z > 0.0 && arc.Radius > equal)
                )
                {
                    return entity;
                }
            }

            return null;
        }

        /// <summary>
        /// DIM on an object picked: a line, then where its dimension goes (linear, or aligned where the point lies beside a
        /// slanting line) or a second line for the angle; a circle's diameter (Radius for its radius); an arc's radius
        /// (Diameter for its diameter, Angular for the angle it spans). Mtext and Text give the words, Text angle turns them, Undo
        /// goes back to DIM's prompt.
        /// </summary>
        private static IEnumerable<CadPrompt> DimObject(
            CadCommandContext c,
            DxfEntity picked,
            GeoPoint2 pickedAt,
            PolySide side
        )
        {
            string text = null;
            double? textAngle = null;
            bool diameter = picked is DxfCircle;
            DxfDimStyleTableRecord Style() =>
                DimStyle(
                    c,
                    picked is DxfLine ? CadDimStyleKind.Linear
                        : diameter ? CadDimStyleKind.Diameter
                        : CadDimStyleKind.Radius
                );

            while (true)
            {
                yield return picked is DxfLine
                    ? CadPrompt.ForPoint(
                        CadTexts.Get("cmd.dimension-dim.specify-dimension-line-location-or-second"),
                        null,
                        DimLineLocationKeywords
                    )
                    : CadPrompt.ForPoint(
                        diameter
                            ? CadTexts.Get("cmd.dimension-dim.specify-diameter-dimension-location")
                            : CadTexts.Get("cmd.dimension-dim.specify-radius-dimension-location"),
                        Center(picked),
                        picked is DxfCircle
                            ? new[] { diameter ? "Radius" : "Diameter", "Mtext", "Text", "text aNgle", "Undo" } // not translated: a keyword
                            : new[]
                            {
                                diameter ? "Radius" : "Diameter",
                                "Angular",
                                "Mtext",
                                "Text",
                                "text aNgle", // not translated: a keyword
                                "Undo",
                            }
                    );

                if (c.Input.Is("Mtext") || c.Input.Is("Text"))
                {
                    double measured =
                        picked is DxfLine pickedLine ? (P2(pickedLine.EndPoint) - P2(pickedLine.StartPoint)).Length
                        : picked is DxfCircle pickedCircle
                            ? (diameter ? 2.0 * pickedCircle.Radius : pickedCircle.Radius)
                        : diameter ? 2.0 * ((DxfArc)picked).Radius
                        : ((DxfArc)picked).Radius;
                    yield return DimTextPrompt(c, Style(), measured);
                    ReadDimText(c, ref text);
                    continue;
                }

                if (c.Input.Is("text aNgle"))
                {
                    yield return DimTextAnglePrompt();
                    ReadDimTextAngle(c, ref textAngle);
                    continue;
                }

                if (c.Input.Is("Radius") || c.Input.Is("Diameter"))
                {
                    diameter = c.Input.Is("Diameter");
                    continue;
                }

                if (c.Input.Is("Angular"))
                {
                    // The angle of the arc asks for its location with Radius and Diameter among its options: answered, they go back to
                    // the radius or the diameter prompt of the arc, keeping the words given.
                    var back = new DimBack { Text = text, TextAngle = textAngle };

                    foreach (CadPrompt prompt in DimAngularFrom(c, picked, null, back, givenSide: side))
                    {
                        yield return prompt;
                    }

                    if (back.Switch == null)
                    {
                        yield break;
                    }

                    diameter = back.Switch == "Diameter";
                    text = back.Text;
                    textAngle = back.TextAngle;
                    continue;
                }

                break;
            }

            if (!c.Input.IsPoint)
            {
                yield break;
            }

            GeoPoint2 at = c.Input.Point;

            DxfDimStyleTableRecord style = Style();

            if (picked is DxfLine line)
            {
                bool snapped = c.Input.Snap != null && c.Input.Snap.Kind != CadSnapKind.None;
                PolySide secondSide = null;
                DxfLine second =
                    c.Input.Text == null && !snapped ? Dimensionable(c, at, out secondSide) as DxfLine : null;

                // The side picked again is no second line: it is where the dimension goes.
                if (second != null && !ReferenceEquals(second, line) && !PolySide.Same(side, secondSide))
                {
                    foreach (
                        CadPrompt prompt in DimAngularFrom(
                            c,
                            line,
                            second,
                            null,
                            fromDim: true,
                            givenSide: side,
                            secondSide: secondSide
                        )
                    )
                    {
                        yield return prompt;
                    }

                    yield break;
                }

                GeoPoint2 p1 = P2(line.StartPoint);
                GeoPoint2 p2 = P2(line.EndPoint);

                if ((p2 - p1).Length <= c.Session.Tolerance.EqualPoint)
                {
                    c.Write(CadTexts.Get("cmd.dimension-dim.invalid-the-line-has-no-length"));
                    yield break;
                }

                CadDimAssociation.Tie(
                    c,
                    MakeLinear(c, style, Beside(c, p1, p2, at), p1, p2, at, text, null, textAngle),
                    side != null
                        ? CadDimAssociation.SideEnds(side.Polyline, line, side.Marker)
                        : CadDimAssociation.LineEnds(line)
                );
                yield break;
            }

            style.Keep(DxfDimVariable.Named("Dimupt"), true);
            GeoPoint2 center = Center(picked);
            double radius = picked is DxfCircle circle ? circle.Radius : ((DxfArc)picked).Radius;
            string handle = MakeRadial(c, style, center, radius, diameter, at, text, textAngle, pickedAt);
            CadDimAssociation.Tie(
                c,
                handle,
                side != null
                    ? CadDimAssociation.PolylineArcCenter(side.Polyline, side.Marker)
                    : CadDimAssociation.CenterOf(picked)
            );

            if (handle != null && !IsExplodedDim(c))
            {
                c.Write(
                    CadTexts.Format(
                        "cmd.common.dimension-text",
                        DimTextDefault(c, style, diameter ? 2.0 * radius : radius, false)
                    )
                );
            }
        }

        private static GeoPoint2 Center(DxfEntity entity) =>
            entity is DxfCircle circle ? P2(circle.Center) : P2(((DxfArc)entity).Center);

        /// <summary>
        /// Whether DIM measures a line along itself: where it slants, in the UCS, and the point lies beside it, square to some
        /// point of it; a level or upright line, or a point past its ends, is measured level or upright, as DIMLINEAR measures.
        /// </summary>
        private static bool Beside(CadCommandContext c, GeoPoint2 p1, GeoPoint2 p2, GeoPoint2 at)
        {
            GeoVector2 way = c.Session.Ucs.ToUcs(p2 - p1);
            double length = way.Length;

            if (
                Math.Abs(way.X) <= c.Session.Tolerance.EqualVector * length
                || Math.Abs(way.Y) <= c.Session.Tolerance.EqualVector * length
            )
            {
                return false;
            }

            double t = ((at - p1).X * (p2 - p1).X + (at - p1).Y * (p2 - p1).Y) / (length * length);
            return t >= 0.0 && t <= 1.0;
        }

        /// <summary>
        /// DIM's aliGn and Distribute: puts dimensions on one line (aliGn), spaces all picked dimensions evenly between
        /// the two outermost (Equal), or places them an offset apart (Offset), as DIMSPACE spaces them.
        /// </summary>
        private static IEnumerable<CadPrompt> DimAlign(
            CadCommandContext c,
            bool distribute,
            Action<Action> onUndo = null
        )
        {
            bool equal = true;

            if (distribute)
            {
                yield return CadPrompt.ForKeyword(
                    CadTexts.Get("cmd.dimension-dim.specify-method-of-distribution"),
                    new[] { "Equal", "Offset" },
                    "Equal"
                );

                if (!c.Input.Is("Equal") && !c.Input.Is("Offset"))
                {
                    yield break;
                }

                equal = c.Input.Is("Equal");
            }

            DxfDimension baseDimension;
            IReadOnlyList<string> handles;
            double? spacing = 0.0;

            if (distribute && equal)
            {
                // AutoCAD 2021 (probe5.utf8.txt sections 3c & 3d): DIM Distribute Equal has no base prompt;
                // every picked dimension, the first included, is spaced evenly between the two outermost.
                yield return CadPrompt.ForSelection(CadTexts.Get("cmd.dimension-dim.select-dimensions-to-distribute"));

                if (c.Input.Kind != CadInputKind.Selection)
                {
                    yield break;
                }

                handles = c.Unlocked(c.Input.Handles);
                baseDimension = handles
                    .Select(h => c.Document.FindEntity(h) as DxfDimension)
                    .FirstOrDefault(d => d != null && IsChained(d));

                if (baseDimension == null)
                {
                    yield break;
                }

                spacing = null;
            }
            else
            {
                yield return CadPrompt.ForEntity(CadTexts.Get("cmd.dimension-dim.select-base-dimension"));

                if (c.Input.Kind != CadInputKind.Selection)
                {
                    yield break;
                }

                baseDimension = c.Document.FindEntity(c.Input.Handles[0]) as DxfDimension;

                if (baseDimension == null || !IsChained(baseDimension))
                {
                    c.Write(CadTexts.Get("cmd.dimension-dim.the-base-dimension-must-be-linear"));
                    yield break;
                }

                yield return CadPrompt.ForSelection(
                    distribute
                        ? CadTexts.Get("cmd.dimension-dim.select-dimensions-to-distribute")
                        : CadTexts.Get("cmd.dimension-dim.select-dimensions-to-align")
                );

                if (c.Input.Kind != CadInputKind.Selection)
                {
                    yield break;
                }

                handles = c.Unlocked(c.Input.Handles);

                if (distribute)
                {
                    yield return CadPrompt.ForDistance(CadTexts.Get("cmd.common.specify-offset-distance"));

                    if (c.Input.Kind != CadInputKind.Number || c.Input.Number < 0.0)
                    {
                        yield break;
                    }

                    spacing = c.Input.Number;
                }
            }

            var moves = new SortedDictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            int apart = spacing.HasValue
                ? Spaced(c, baseDimension, handles, spacing.Value, moves)
                : SpacedEqual(c, baseDimension, handles, moves);

            if (apart > 0)
            {
                c.Write(
                    CadTexts.Plural(
                        "cmd.dimension-dim.dimensions-are-not-parallel-to-the",
                        apart,
                        apart.ToString(CultureInfo.InvariantCulture)
                    )
                );
            }

            List<DxfDimension> dimensions = Changeable(c, moves.Keys.ToList(), "Dimension line position", d => true); // not translated: the name of an edit, read by programs
            var saved = new Dictionary<string, (GeoPoint3 Line, GeoPoint3 Text, bool DefaultText)>(
                StringComparer.OrdinalIgnoreCase
            );

            foreach (DxfDimension d in dimensions)
            {
                GeoPoint3 linePoint =
                    d is DxfRotatedDimension rot ? rot.DimLinePoint
                    : d is DxfAlignedDimension al ? al.DimLinePoint
                    : d is DxfPoint3AngularDimension p3 ? p3.ArcPoint
                    : ((DxfLineAngularDimension2)d).ArcPoint;
                saved[d.Handle] = (linePoint, d.TextPosition, d.UsingDefaultTextPosition);
            }

            CadEditResult applied = ChangeDimensions(
                c,
                dimensions,
                "Dimension line position", // not translated: the name of an edit, read by programs
                spacing.HasValue ? Values(spacing.Value) : "Equal",
                d => ShiftLine(d, baseDimension.Handle, moves[d.Handle], c.Document)
            );

            if (applied != null && applied.Succeeded && onUndo != null)
            {
                List<string> changedHandles = dimensions.Select(d => d.Handle).ToList();
                onUndo(() =>
                {
                    List<DxfDimension> restore = changedHandles
                        .Select(h => c.Document.FindEntity(h) as DxfDimension)
                        .Where(d => d != null && !d.IsErased)
                        .ToList();
                    ChangeDimensions(c, restore, "Dimension line position", "Undo", d => // not translated: the name of an edit, read by programs
                    {
                        var prev = saved[d.Handle];

                        if (d is DxfRotatedDimension rot)
                        {
                            rot.DimLinePoint = prev.Line;
                        }
                        else if (d is DxfAlignedDimension al)
                        {
                            al.DimLinePoint = prev.Line;
                        }
                        else if (d is DxfPoint3AngularDimension p3)
                        {
                            p3.ArcPoint = prev.Line;
                        }
                        else if (d is DxfLineAngularDimension2 l2)
                        {
                            l2.ArcPoint = prev.Line;
                        }

                        d.TextPosition = prev.Text;
                        d.UsingDefaultTextPosition = prev.DefaultText;
                    });
                });
            }
        }

        /// <summary>
        /// DIM's Layer: loops asking for a layer name, an entity pick whose layer is taken, "." for use current,
        /// "?" to list all layers, or eXit/Enter to return to DIM, as AutoCAD 2021 asks it.
        /// </summary>
        private static IEnumerable<CadPrompt> DimLayerOption(CadCommandContext c, Action onChanged = null)
        {
            while (true)
            {
                string shown = "\"" + (c.Session.DimLayer ?? "Use Current") + "\"";
                yield return CadPrompt
                    .ForPoint(
                        CadTexts.Get("cmd.dimension-dim.enter-layer-name-or-select-object"),
                        null,
                        new[] { "?", "eXit" },
                        shown,
                        acceptsText: true
                    )
                    .WithoutOr();

                if (c.Input.Is("?"))
                {
                    List<string> names = LayerNameList(c.Database, "*", true);
                    names.Sort(CompareListedNames);

                    foreach (string layerName in names)
                    {
                        c.Write(layerName);
                    }

                    continue;
                }

                if (c.Input.Is("eXit") || c.Input.IsNone)
                {
                    break;
                }

                if (c.Input.IsPoint)
                {
                    GeoPoint2 at = c.Input.Point;
                    string hit = c
                        .Document.GetPickIndex(c.Space)
                        .Pick(at.X, at.Y, c.Session.PickAperture)
                        .FirstOrDefault();

                    if (hit != null)
                    {
                        DxfEntity entity = c.Document.FindEntity(hit);

                        if (entity != null && !string.IsNullOrEmpty(entity.Layer))
                        {
                            c.Session.DimLayer = entity.Layer;
                        }
                    }

                    continue;
                }

                if (c.Input.Kind == CadInputKind.Text)
                {
                    string name = c.Input.Text.Trim();

                    if (name == ".")
                    {
                        c.Session.DimLayer = null;
                    }
                    else if (name.Length > 0)
                    {
                        c.Session.DimLayer = c.Database.LayerTable.Has(name) ? c.Database.LayerTable[name].Name : name;
                    }
                }
            }

            onChanged?.Invoke();
        }
    }
}

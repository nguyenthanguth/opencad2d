using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// The rows of polylines, ellipses, hatches, dimensions, MTEXTs, block references, viewports and multileaders, set as
    /// AutoCAD 2021's palette sets them.
    /// </summary>
    public static partial class CadPropertyEditor
    {
        private static readonly char[] LineBreaks = { '\r', '\n' };

        /// <summary>Whether an entity has a Current vertex row in the Properties panel.</summary>
        private static bool HasCurrentVertex(DxfEntity entity) =>
            entity is DxfPolyline
            || entity is DxfPolyline2d
            || entity is DxfPolyline3d
            || entity is DxfSolid
            || entity is DxfFace;

        /// <summary>How many vertices an entity with a Current vertex row can step through.</summary>
        private static int VertexLimit(DxfEntity entity)
        {
            switch (entity)
            {
                case DxfPolyline light:
                    return light.NumberOfVertices;
                case DxfPolyline2d poly2d:
                    return CadProperties.VerticesOf(poly2d).Count;
                case DxfPolyline3d poly3d:
                    return CadProperties.VerticesOf(poly3d).Count;
                case DxfSolid _:
                case DxfFace _:
                    return 4;
                default:
                    return 0;
            }
        }

        /// <summary>
        /// Steps the vertex the rows of a polyline, a 2D solid or a 3D face show (Current vertex), which is no edit of the
        /// drawing and no step of undo: 3 shows the third vertex, a number past the last the last.
        /// </summary>
        private static CadEditResult Browse(CadDocument document, List<DxfEntity> shapes, string text)
        {
            if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int vertex) || vertex < 1)
            {
                return CadEditResult.Refuse(CadTexts.Get("error.property-editor.current-vertex-is-a-whole-number"));
            }

            int most = 1;

            foreach (DxfEntity entity in shapes)
            {
                most = Math.Max(most, VertexLimit(entity));
            }

            document.Selection.CurrentVertex = Math.Min(vertex, most);
            return CadEditResult.Done(Array.Empty<CadEditRecord>());
        }

        /// <summary>Works out how a row of the kinds of this file is written: true where the kind has the row, with the reason it cannot be or null and the writer.</summary>
        private static bool More(
            CadDocument document,
            string label,
            string text,
            int vertex,
            DxfEntity entity,
            out Action<DxfEntity> write,
            out string error,
            CadPictureShares shares = null
        )
        {
            write = null;
            DxfDatabase db = document.Database;
            bool number = Number(label, text, out double v);
            string notNumber = CadTexts.Format("cmd.property-editor.is-a-number", label);
            string notPositive = CadTexts.Format("cmd.property-editor.is-a-number-above-nought", label);
            string notNegative = CadTexts.Format("cmd.property-editor.is-a-number-nought-or-more", label);

            if (
                Shapes(db, label, text, vertex, entity, number, v, out write, out error)
                || OtherKinds(document, label, text, entity, number, v, out write, out error)
            )
            {
                return true;
            }

            switch (entity)
            {
                case DxfPolyline polyline:
                {
                    int At(DxfPolyline p) => CadProperties.VertexIndex(vertex, p.NumberOfVertices);

                    switch (label)
                    {
                        case "Vertex X":
                            if (polyline.NumberOfVertices == 0)
                            {
                                error = null;
                                return false;
                            }

                            write = e =>
                            {
                                var p = (DxfPolyline)e;
                                p.SetPointAt(At(p), new GeoPoint2(v, p.GetPoint2dAt(At(p)).Y));
                            };
                            error = number ? null : notNumber;
                            return true;
                        case "Vertex Y":
                            if (polyline.NumberOfVertices == 0)
                            {
                                error = null;
                                return false;
                            }

                            write = e =>
                            {
                                var p = (DxfPolyline)e;
                                p.SetPointAt(At(p), new GeoPoint2(p.GetPoint2dAt(At(p)).X, v));
                            };
                            error = number ? null : notNumber;
                            return true;
                        case "Start segment width":
                            if (polyline.NumberOfVertices == 0)
                            {
                                error = null;
                                return false;
                            }

                            write = e =>
                            {
                                var p = (DxfPolyline)e;
                                p.SetStartWidthAt(At(p), v);
                            };
                            error = number && v >= 0.0 ? null : notNegative;
                            return true;
                        case "End segment width":
                            if (polyline.NumberOfVertices == 0)
                            {
                                error = null;
                                return false;
                            }

                            write = e =>
                            {
                                var p = (DxfPolyline)e;
                                p.SetEndWidthAt(At(p), v);
                            };
                            error = number && v >= 0.0 ? null : notNegative;
                            return true;
                        case "Global width":
                            write = e => ((DxfPolyline)e).ConstantWidth = v;
                            error = number && v >= 0.0 ? null : notNegative;
                            return true;
                        case "Elevation":
                            write = e => ((DxfPolyline)e).Elevation = v;
                            error = number ? null : notNumber;
                            return true;
                        case "Closed":
                            return Flag(
                                text,
                                CadProperties.YesNoChoices,
                                label,
                                (e, on) => ((DxfPolyline)e).Closed = on,
                                out write,
                                out error
                            );
                        case "Linetype generation":
                            return Flag(
                                text,
                                CadProperties.EnabledChoices,
                                label,
                                (e, on) => ((DxfPolyline)e).Plinegen = on,
                                out write,
                                out error
                            );
                    }

                    break;
                }

                case DxfEllipse _:
                    switch (label)
                    {
                        case "Center X":
                            write = e =>
                            {
                                var l = (DxfEllipse)e;
                                l.Center = new GeoPoint3(v, l.Center.Y, l.Center.Z);
                            };
                            error = number ? null : notNumber;
                            return true;
                        case "Center Y":
                            write = e =>
                            {
                                var l = (DxfEllipse)e;
                                l.Center = new GeoPoint3(l.Center.X, v, l.Center.Z);
                            };
                            error = number ? null : notNumber;
                            return true;
                        case "Center Z":
                            write = e =>
                            {
                                var l = (DxfEllipse)e;
                                l.Center = new GeoPoint3(l.Center.X, l.Center.Y, v);
                            };
                            error = number ? null : notNumber;
                            return true;
                        case "Major radius":
                            // The minor radius and the end angles kept, as AutoCAD 2021 keeps them: 20 by 10 given 30 is 30 by 10.
                            double minorNow = ((DxfEllipse)entity).MinorRadius;
                            double grown = v / ((DxfEllipse)entity).MajorRadius;
                            write = e =>
                            {
                                var l = (DxfEllipse)e;
                                l.Set(
                                    l.Center,
                                    l.Normal,
                                    l.MajorAxis * (v / l.MajorRadius),
                                    Math.Min(1.0, l.MinorRadius / v),
                                    l.StartAngle,
                                    l.EndAngle
                                );
                            };
                            error =
                                !(number && v > 0.0) ? notPositive
                                : v < minorNow - Tolerance.Default.EqualPoint
                                    ? CadTexts.Get("error.property-editor.major-radius-is-not-less-than")
                                : !(Guard.IsFinite(grown) && grown > 0.0 && minorNow / v > 0.0) ? notPositive
                                : null;
                            return true;
                        case "Minor radius":
                            write = e =>
                            {
                                var l = (DxfEllipse)e;
                                l.RadiusRatio = Math.Min(1.0, v / l.MajorRadius);
                            };
                            error =
                                number
                                && v > 0.0
                                && ((DxfEllipse)entity).MajorRadius > 0.0
                                && v <= ((DxfEllipse)entity).MajorRadius * (1.0 + 1E-12)
                                    ? null
                                    : CadTexts.Get("error.property-editor.minor-radius-is-a-number-above");
                            return true;
                        case "Radius ratio":
                            write = e => ((DxfEllipse)e).RadiusRatio = v;
                            error =
                                number && v > 0.0 && v <= 1.0
                                    ? null
                                    : CadTexts.Get("error.property-editor.radius-ratio-is-a-number-above");
                            return true;
                        case "Start angle":
                            write = e => ((DxfEllipse)e).StartAngle = Direction(db, v);
                            error = number ? null : notNumber;
                            return true;
                        case "End angle":
                            write = e => ((DxfEllipse)e).EndAngle = Direction(db, v);
                            error = number ? null : notNumber;
                            return true;
                    }

                    break;
                case DxfHatch hatch:
                    return Hatch(document, label, text, hatch, number, v, out write, out error);
                case DxfDimension dimension:
                    return Dimension(db, label, text, dimension, out write, out error, shares);
                case DxfTolerance _:
                    return FrameRow(db, label, text, number, v, out write, out error);
                case DxfDBText dbText:
                    return AnnotativeTextHeight(db, label, dbText, number, v, true, out write, out error);
                case DxfMText mtext:
                    return MText(db, label, text, mtext, number, v, out write, out error);
                case DxfMLeader mleader:
                    return MLeader(document, db, mleader, label, text, number, v, out write, out error);
                case DxfBlockReference insert:
                    return Insert(db, label, text, insert, number, v, out write, out error);
                case DxfViewport _:
                    return Viewport(label, text, number, v, out write, out error);
                case DxfPolyline2d poly2d:
                    return Polyline2d(poly2d, label, text, vertex, number, v, out write, out error);
                case DxfPolyline3d poly3d:
                    return Polyline3d(poly3d, label, text, vertex, number, v, out write, out error);
                case DxfFace _:
                    return Face(label, text, vertex, number, v, out write, out error);
                case DxfRasterImage image when !(image is DxfWipeout):
                    return RasterImage(db, image, label, text, number, v, out write, out error);
                case DxfPdfUnderlay _:
                    return PdfUnderlay(db, label, text, number, v, out write, out error);
            }

            error = null;
            return false;
        }

        private static bool Hatch(
            CadDocument document,
            string label,
            string text,
            DxfHatch hatch,
            bool number,
            double v,
            out Action<DxfEntity> write,
            out string error
        )
        {
            write = null;
            DxfDatabase db = document.Database;
            bool gradient = hatch.IsGradient;
            bool solid = gradient || hatch.IsSolidFill;
            bool user = !solid && hatch.PatternType == DxfHatchPatternType.UserDefined;
            string notPositive = CadTexts.Format("cmd.property-editor.is-a-number-above-nought", label);

            switch (label)
            {
                case "Type":
                {
                    int index = Array.FindIndex(CadProperties.HatchTypeChoices, c =>
                        string.Equals(c, text, StringComparison.OrdinalIgnoreCase)
                    );
                    error =
                        gradient ? CadTexts.Get("error.property-editor.a-gradient-has-no-pattern-type")
                        : index < 0 ? CadTexts.Get("error.property-editor.type-is-user-defined-predefined-or")
                        : null;
                    var type = (DxfHatchPatternType)Math.Max(0, index);

                    // A pattern made by the user is named _USER; one of a file keeps the name it has, ANSI31 where it had none.
                    write = e =>
                    {
                        var h = (DxfHatch)e;

                        if (h.PatternType != type || h.IsSolidFill)
                        {
                            string name =
                                type == DxfHatchPatternType.UserDefined ? "_USER"
                                : h.PatternType == DxfHatchPatternType.UserDefined ? "ANSI31"
                                : h.PatternName;
                            CadHatchSettings.SetPatternLaid(h, document, type, name);
                        }
                    };
                    return true;
                }

                case "Pattern name":
                    error =
                        gradient ? CadTexts.Get("error.property-editor.the-pattern-of-a-gradient-is")
                        : text.Length == 0 || text.IndexOfAny(LineBreaks) >= 0
                            ? CadTexts.Get("error.property-editor.a-pattern-has-a-name-on")
                        : !KnowsPattern(document, hatch, text)
                            ? CadTexts.Get("error.property-editor.unknown-pattern-name")
                        : null;
                    write = e =>
                    {
                        var h = (DxfHatch)e;

                        if (!string.Equals(h.PatternName, text, StringComparison.OrdinalIgnoreCase))
                        {
                            KeepOrigin(
                                h,
                                () =>
                                    CadHatchSettings.SetPatternLaid(
                                        h,
                                        document,
                                        h.PatternType == DxfHatchPatternType.UserDefined
                                        && !string.Equals(text, "_USER", StringComparison.OrdinalIgnoreCase)
                                        && !string.Equals(text, "_U", StringComparison.OrdinalIgnoreCase)
                                            ? DxfHatchPatternType.PreDefined
                                            : h.PatternType,
                                        text
                                    ),
                                document
                            );
                        }
                    };
                    return true;
                case "Angle" when gradient:
                    write = e => ((DxfHatch)e).GradientAngle = Direction(db, v);
                    error = number ? null : CadTexts.Format("error.property-editor.is-a-number", label);
                    return true;
                case "Angle":
                    write = e => KeepOrigin((DxfHatch)e, () => ((DxfHatch)e).PatternAngle = Direction(db, v), document);
                    error =
                        solid ? CadTexts.Get("error.property-editor.a-solid-fill-has-no-angle")
                        : number ? null
                        : CadTexts.Format("error.property-editor.is-a-number", label);
                    return true;
                case "Color 1":
                case "Color 2":
                {
                    int at = label == "Color 1" ? 0 : 1;
                    error =
                        !gradient || hatch.GetGradientColors().Length <= at
                            ? CadTexts.Format("error.property-editor.the-hatch-has-no", label)
                            : ParseColor(text, out DxfColor shade)
                                ?? (
                                    shade.IsByLayer || shade.IsByBlock
                                        ? CadTexts.Get("error.property-editor.a-gradient-takes-no-bylayer-or")
                                        : null
                                );

                    if (error == null)
                    {
                        ParseColor(text, out DxfColor colour);
                        write = e =>
                        {
                            var h = (DxfHatch)e;
                            DxfGradientColor[] colours = h.GetGradientColors();

                            if (colours.Length > at)
                            {
                                colours[at] = new DxfGradientColor(colour, colours[at].Value);
                                h.SetGradientColors(colours);
                            }
                        };
                    }

                    return true;
                }
                case "Centered":
                {
                    bool yes = string.Equals(text, "Yes", StringComparison.OrdinalIgnoreCase);
                    error =
                        !gradient ? CadTexts.Get("error.property-editor.the-hatch-is-no-gradient")
                        : yes || string.Equals(text, "No", StringComparison.OrdinalIgnoreCase) ? null
                        : CadTexts.Format("error.property-editor.is-yes-or-no", label);
                    write = e => ((DxfHatch)e).GradientShift = yes ? 0.0f : 1.0f;
                    return true;
                }
                case "Gradient name":
                {
                    int index = Array.FindIndex(CadProperties.GradientChoices, c =>
                        string.Equals(c, text, StringComparison.OrdinalIgnoreCase)
                    );
                    error =
                        !gradient ? CadTexts.Get("error.property-editor.the-hatch-is-no-gradient")
                        : index < 0
                            ? CadTexts.Format(
                                "error.property-editor.gradient-name-is-one-of",
                                string.Join(", ", CadProperties.GradientChoices)
                            )
                        : null;
                    write = e =>
                        ((DxfHatch)e).SetGradient(
                            DxfGradientPatternType.PreDefinedGradient,
                            CadProperties.GradientNames[Math.Max(0, index)]
                        );
                    return true;
                }
                case "Scale":
                    write = e => KeepOrigin((DxfHatch)e, () => ((DxfHatch)e).PatternScale = v, document);
                    error =
                        solid || user ? CadTexts.Get("error.property-editor.a-solid-fill-and-a-pattern")
                        : number && v > 0.0 ? null
                        : notPositive;
                    return true;
                case "ISO pen width":
                {
                    int index = Array.FindIndex(CadProperties.IsoPenWidthChoices, c =>
                        string.Equals(c, text, StringComparison.OrdinalIgnoreCase)
                    );
                    error =
                        solid || user || !CadProperties.IsIsoPattern(hatch)
                            ? CadTexts.Get("error.property-editor.only-an-iso-pattern-has-a")
                        : index < 0
                            ? CadTexts.Format(
                                "error.property-editor.iso-pen-width-is-one-of",
                                string.Join(", ", CadProperties.IsoPenWidthChoices)
                            )
                        : null;

                    if (error == null)
                    {
                        double scale = double.Parse(text.Split(' ')[0], CultureInfo.InvariantCulture);
                        write = e => KeepOrigin((DxfHatch)e, () => ((DxfHatch)e).PatternScale = scale, document);
                    }

                    return true;
                }
                case "Spacing":
                    write = e => KeepOrigin((DxfHatch)e, () => ((DxfHatch)e).PatternSpace = v, document);
                    error =
                        !user ? CadTexts.Get("error.property-editor.only-a-pattern-made-by-the")
                        : number && v > 0.0 ? null
                        : notPositive;
                    return true;
                case "Double":
                {
                    Flag(
                        text,
                        CadProperties.YesNoChoices,
                        label,
                        (e, on) => KeepOrigin((DxfHatch)e, () => ((DxfHatch)e).PatternDouble = on, document),
                        out write,
                        out string flag
                    );
                    error = user ? flag : CadTexts.Get("error.property-editor.only-a-pattern-made-by-the-2");
                    return true;
                }
                case "Origin X":
                case "Origin Y":
                {
                    bool x = label == "Origin X";
                    error =
                        solid ? CadTexts.Get("error.property-editor.a-solid-fill-has-no-origin")
                        : number ? null
                        : CadTexts.Format("error.property-editor.is-a-number", label);

                    // The pattern's lines moved by as much as its origin moves.
                    write = e =>
                    {
                        var h = (DxfHatch)e;

                        if (h.NumberOfPatternDefinitions == 0)
                        {
                            return;
                        }

                        GeoPoint2 was = CadHatchOrigin.Shown(h, document);
                        var to = new GeoPoint2(x ? v : was.X, x ? was.Y : v);
                        CadHatchOrigin.ShiftLines(h, to.X - was.X, to.Y - was.Y);

                        if (h.IsResident)
                        {
                            CadHatchOrigin.WriteOriginXData(h, to);
                        }
                    };
                    return true;
                }

                case "Elevation":
                    write = e => ((DxfHatch)e).Elevation = v;
                    error = number ? null : CadTexts.Format("error.property-editor.is-a-number", label);
                    return true;
                case "Island detection":
                {
                    int index = Array.FindIndex(CadProperties.IslandChoices, c =>
                        string.Equals(c, text, StringComparison.OrdinalIgnoreCase)
                    );
                    write = e => ((DxfHatch)e).HatchStyle = (DxfHatchStyle)index;
                    error =
                        index < 0 ? CadTexts.Get("error.property-editor.island-detection-is-normal-outer-or") : null;
                    return true;
                }

                case "Background color":
                {
                    DxfColor color = DxfColor.FromColorIndex(DxfColorMethod.None, 0);
                    error = string.Equals(text, "None", StringComparison.OrdinalIgnoreCase)
                        ? null
                        : ParseColor(text, out color);
                    write = e => ((DxfHatch)e).BackgroundColor = color;
                    return true;
                }
            }

            error = null;
            return false;
        }

        /// <summary>
        /// Whether a hatch can be given a pattern of this name: a solid fill, the user's own, the one it has, or one a pattern
        /// file holds, the presenter's or one of its own name on the support path.
        /// </summary>
        private static bool KnowsPattern(CadDocument document, DxfHatch hatch, string name) =>
            new[] { "SOLID", "_SOLID", "_USER", "_U", hatch.PatternName }.Contains(
                name,
                StringComparer.OrdinalIgnoreCase
            ) || CadHatchSettings.KnowsPattern(document, name);

        /// <summary>
        /// A change of a hatch's pattern, angle or scale that keeps its origin where it was, as AutoCAD keeps a hatch's origin
        /// through them: the new lines, which the library turns and scales about the origin of the plane, moved back so that the
        /// origin (<see cref="CadHatchOrigin.Shown"/>) is where it was. ANSI31 at (2, 0) turned to 30 degrees still starts at
        /// (2, 0), and AR-CONC, whose first line starts off its origin, keeps the origin, not that start. A solid fill, a pattern
        /// made by the user, whose lines follow its spacing, and a pattern of no lines have none to keep. The lines laid are turned to
        /// the current UCS (<see cref="CadHatchOrigin.TurnToUcs"/>).
        /// </summary>
        internal static void KeepOrigin(DxfHatch hatch, Action change, CadDocument document = null)
        {
            bool kept = CadHatchOrigin.HasLines(hatch);
            GeoPoint2 was = kept ? CadHatchOrigin.Shown(hatch, document) : default;
            change();

            if (!kept || !CadHatchOrigin.HasLines(hatch))
            {
                CadHatchOrigin.TurnToUcs(hatch, document);
                return;
            }

            GeoPoint2 now = CadHatchOrigin.Shown(hatch, document);
            double dx = was.X - now.X;
            double dy = was.Y - now.Y;

            if (Math.Abs(dx) > Tolerance.Default.EqualPoint || Math.Abs(dy) > Tolerance.Default.EqualPoint)
            {
                CadHatchOrigin.ShiftLines(hatch, dx, dy);
            }

            // Lines laid anew take the angle of the current UCS.
            CadHatchOrigin.TurnToUcs(hatch, document);
        }

        /// <summary>A row of a dimension, written as an override of its variable and the dimension drawn again (see <see cref="Override"/> for a picture it shares).</summary>
        private static bool Dimension(
            DxfDatabase db,
            string label,
            string text,
            DxfDimension dimension,
            out Action<DxfEntity> write,
            out string error,
            CadPictureShares shares = null
        )
        {
            write = null;

            foreach (CadProperties.DimensionRow row in CadProperties.DimensionRows)
            {
                if (row.Label != label || row.Parse == null || !row.IsOn(dimension))
                {
                    continue;
                }

                error = row.Parse(db, text, out Action<DxfDimension> set);

                if (label == "Dim scale overall" && dimension.Annotative == DxfAnnotativeStates.True)
                {
                    error = CadTexts.Get("error.property-editor.the-overall-scale-of-an-annotative");
                    return true;
                }

                if (!row.CanWrite(dimension))
                {
                    error = CadTexts.Format("error.property-editor.is-read-only-as-this-dimension", label);
                    return true;
                }

                write = e =>
                {
                    var d = (DxfDimension)e;

                    // The value it shows already is not written, so that no override is added for nothing. A Dim style given
                    // is always applied: AutoCAD 2021 takes the overrides away for the style the dimension has too.
                    if (
                        row.Label != "Text rotation"
                        && row.Label != "Dim style"
                        && SaysWhatIsShown(db, () => row.Read(d, a => null), text)
                    )
                    {
                        return;
                    }

                    set(d);

                    if (d.DimBlock != null && !SharesPicture(db, d, d.DimBlock, shares))
                    {
                        CadCommands.Redraw(d);
                    }
                };
                return true;
            }

            error = null;
            return false;
        }

        /// <summary>
        /// A row of a TOLERANCE: its dimension style, or one of its variables written as an override of it, as AutoCAD's
        /// palette writes it: Dim line color DIMCLRD, Text color DIMCLRT, Text height DIMTXT.
        /// </summary>
        private static bool FrameRow(
            DxfDatabase db,
            string label,
            string text,
            bool number,
            double v,
            out Action<DxfEntity> write,
            out string error
        )
        {
            write = null;
            error = null;

            switch (label)
            {
                case "Dim style":
                {
                    string name = text.Length > 0 && db.DimStyleTable.Has(text) ? db.DimStyleTable[text].Name : null;
                    write = e => ((DxfTolerance)e).DimensionStyleName = name;
                    error = name != null ? null : CadTexts.Format("cmd.common.dimension-style-not-found", text);
                    return true;
                }

                case "Dim line color":
                case "Text color":
                {
                    error = ParseColor(text, out DxfColor color);
                    string variable = label == "Text color" ? "Dimclrt" : "Dimclrd";
                    write = e => OverrideFrame((DxfTolerance)e, variable, color);
                    return true;
                }

                case "Dim scale overall":
                    write = e => OverrideFrame((DxfTolerance)e, "Dimscale", v);
                    error =
                        number && v > 0.0 ? null : CadTexts.Get("error.property-editor.dim-scale-overall-is-a-number");
                    return true;

                case "Text height":
                    write = e => OverrideFrame((DxfTolerance)e, "Dimtxt", v);
                    error =
                        number && v > 0.0 ? null : CadTexts.Get("error.property-editor.text-height-is-a-number-above");
                    return true;
            }

            return false;
        }

        /// <summary>Writes a variable of a frame as an override of its style, where it is not what the frame reads already.</summary>
        private static void OverrideFrame(DxfTolerance frame, string name, object value)
        {
            DxfDimStyleTableRecord data = frame.GetDimstyleData();
            data.Keep(DxfDimVariable.Named(name), value);
            frame.SetDimstyleData(data);
        }

        /// <summary>
        /// Sets Paper text height (and Model text height where AutoCAD 2021 allows it, i.e. TEXT and ATTDEF, not MTEXT)
        /// of an annotative text entity, scaling its stored height so all scale representations stay consistent.
        /// </summary>
        private static bool AnnotativeTextHeight(
            DxfDatabase db,
            string label,
            DxfEntity entity,
            bool number,
            double v,
            bool modelWritable,
            out Action<DxfEntity> write,
            out string error
        )
        {
            write = null;
            error = null;

            if (label != "Paper text height" && label != "Model text height")
            {
                return false;
            }

            if (
                (label == "Model text height" && !modelWritable)
                || !CadProperties.TryAnnotativeTextHeights(
                    db,
                    entity,
                    out _,
                    out _,
                    out double factor,
                    out double shownRatio
                )
            )
            {
                return false;
            }

            double divisor = label == "Paper text height" ? shownRatio : factor;
            double scaledHeight = number && v > 0.0 && divisor > 0.0 ? v / divisor : double.NaN;
            error =
                number && v > 0.0 && Guard.IsFinite(scaledHeight) && scaledHeight > 0.0
                    ? null
                    : CadTexts.Format("error.property-editor.is-a-number-above-nought", label);
            write = e =>
            {
                double height = v / divisor;

                if (e is DxfMText m)
                {
                    m.TextHeight = height;
                }
                else
                {
                    ((DxfDBText)e).Height = height;
                }
            };
            return true;
        }

        private static bool MText(
            DxfDatabase db,
            string label,
            string text,
            DxfMText mtext,
            bool number,
            double v,
            out Action<DxfEntity> write,
            out string error
        )
        {
            if (AnnotativeTextHeight(db, label, mtext, number, v, false, out write, out error))
            {
                return true;
            }

            write = null;

            switch (label)
            {
                case "Style":
                {
                    bool has = text.Length > 0 && db.TextStyleTable.Has(text);
                    string name = has ? db.TextStyleTable[text].Name : null;
                    write = e => ((DxfMText)e).TextStyleName = name;
                    error = has ? null : CadTexts.Format("cmd.common.no-text-style", text);
                    return true;
                }

                case "Justify":
                {
                    int index = Array.FindIndex(CadProperties.JustifyChoices, c =>
                        string.Equals(c, text, StringComparison.OrdinalIgnoreCase)
                    );
                    write = e => ((DxfMText)e).Attachment = (DxfAttachmentPoint)(index + 1);
                    error =
                        index < 0
                            ? CadTexts.Format(
                                "error.property-editor.justify-is-one-of",
                                string.Join(", ", CadProperties.JustifyChoices)
                            )
                            : null;
                    return true;
                }

                case "Direction":
                {
                    DxfFlowDirection direction =
                        string.Equals(text, "Top to bottom", StringComparison.OrdinalIgnoreCase)
                            ? DxfFlowDirection.TopToBottom
                        : string.Equals(text, "By style", StringComparison.OrdinalIgnoreCase) ? DxfFlowDirection.ByStyle
                        : string.Equals(text, "Left to right", StringComparison.OrdinalIgnoreCase)
                            ? DxfFlowDirection.LeftToRight
                        : DxfFlowDirection.NotSet;
                    write = e => ((DxfMText)e).FlowDirection = direction;
                    error =
                        direction == DxfFlowDirection.NotSet
                            ? CadTexts.Get("error.property-editor.direction-is-left-to-right-top")
                            : null;
                    return true;
                }

                case "Line space factor":
                    write = e => ((DxfMText)e).LineSpacingFactor = v;
                    error =
                        number && v >= 0.25 && v <= 4.0
                            ? null
                            : CadTexts.Get("error.property-editor.line-space-factor-is-a-number");
                    return true;
                case "Line space distance":
                {
                    double factor = v / (mtext.TextHeight * 5.0 / 3.0);
                    write = e => ((DxfMText)e).LineSpaceDistance = v;
                    error =
                        number && factor >= 0.25 - 1E-12 && factor <= 4.0 + 1E-12
                            ? null
                            : CadTexts.Get("error.property-editor.line-space-distance-is-from-a");
                    return true;
                }

                case "Line space style":
                {
                    int index = Array.FindIndex(CadProperties.LineSpaceChoices, c =>
                        string.Equals(c, text, StringComparison.OrdinalIgnoreCase)
                    );
                    write = e => ((DxfMText)e).LineSpacingStyle = (DxfLineSpacingStyle)(index + 1);
                    error = index < 0 ? CadTexts.Get("error.property-editor.line-space-style-is-at-least") : null;
                    return true;
                }

                case "Defined width":
                    write = e => ((DxfMText)e).Width = v;
                    error =
                        number && v >= 0.0
                            ? null
                            : CadTexts.Format("error.property-editor.is-a-number-nought-or-more", label);
                    return true;
                case "Columns":
                {
                    int index = Array.FindIndex(CadProperties.ColumnChoices, c =>
                        string.Equals(c, text, StringComparison.OrdinalIgnoreCase)
                    );
                    error = index < 0 ? CadTexts.Get("error.property-editor.columns-is-none-static-or-dynamic") : null;
                    write = e => Columns((DxfMText)e, (DxfColumnType)index);
                    return true;
                }
            }

            error = null;
            return false;
        }

        /// <summary>
        /// The columns of an MTEXT, as the palette's Columns sets them: each as wide as the MTEXT was where it had none, a
        /// gutter of five times the text height, as AutoCAD's MTEXT editor gives, and static columns two or as many as it had.
        /// </summary>
        private static void Columns(DxfMText mtext, DxfColumnType type)
        {
            if (mtext.ColumnType == type)
            {
                return;
            }

            if (type == DxfColumnType.NoColumns)
            {
                mtext.ColumnType = type;
                return;
            }

            double width =
                mtext.ColumnType == DxfColumnType.NoColumns || !(mtext.ColumnWidth > 0.0)
                    ? (mtext.Width > 0.0 ? mtext.Width : mtext.ActualWidth)
                    : mtext.ColumnWidth;
            width = width > 0.0 ? width : mtext.TextHeight * 20.0;
            double gutter =
                mtext.ColumnType == DxfColumnType.NoColumns ? mtext.TextHeight * 5.0 : mtext.ColumnGutterWidth;

            if (type == DxfColumnType.StaticColumns)
            {
                mtext.SetStaticColumns(width, gutter, Math.Max(2, mtext.ColumnCount));
            }
            else
            {
                mtext.SetDynamicColumns(width, gutter, true);
            }
        }

        /// <summary>
        /// Changes the words of a multileader. Words drawn BYBLOCK are read with no colour, which written back would make them
        /// BYLAYER, so the multileader's text colour goes with them.
        /// </summary>
        internal static void EditWords(DxfMLeader mleader, Action<DxfMText> edit)
        {
            DxfMText words = mleader.MText;
            words.Color = mleader.TextColor;
            edit(words);
            mleader.MText = words;
        }

        private static bool MLeader(
            CadDocument document,
            DxfDatabase db,
            DxfMLeader mleader,
            string label,
            string text,
            bool number,
            double v,
            out Action<DxfEntity> write,
            out string error
        )
        {
            write = null;

            switch (label)
            {
                case "Multileader style":
                {
                    string name = null;

                    foreach (
                        DxfDBDictionaryEntry entry in (IEnumerable<DxfDBDictionaryEntry>)db.MLeaderStyleDictionary
                            ?? Array.Empty<DxfDBDictionaryEntry>()
                    )
                    {
                        if (string.Equals(entry.Key, text, StringComparison.OrdinalIgnoreCase))
                        {
                            name = entry.Key;
                        }
                    }

                    write = e => ((DxfMLeader)e).MLeaderStyle = name;
                    error = name == null ? CadTexts.Format("cmd.common.no-mleader-style", text) : null;
                    return true;
                }

                case "Overall scale":
                    write = e => ((DxfMLeader)e).Scale = v;
                    error =
                        mleader.Annotative == DxfAnnotativeStates.True
                            ? CadTexts.Get("error.property-editor.the-overall-scale-of-an-annotative-2")
                        : number && v > 0.0 ? null
                        : CadTexts.Format("error.property-editor.is-a-number-above-nought", label);
                    return true;
                case "Content type":
                {
                    if (string.Equals(text, "None", StringComparison.OrdinalIgnoreCase))
                    {
                        write = e => ((DxfMLeader)e).ContentType = DxfContentType.NoneContent;
                        error = null;
                        return true;
                    }

                    if (string.Equals(text, "Mtext", StringComparison.OrdinalIgnoreCase))
                    {
                        write = e =>
                        {
                            var m = (DxfMLeader)e;

                            if (m.ContentType != DxfContentType.MTextContent)
                            {
                                if (m.MText != null)
                                {
                                    m.ContentType = DxfContentType.MTextContent;
                                }
                                else
                                {
                                    m.MText = new DxfMText
                                    {
                                        Contents = string.Empty,
                                        TextHeight = m.TextHeight > 0.0 ? m.TextHeight : 2.5,
                                        Location = m.TextLocation,
                                    };
                                }
                            }
                        };
                        error = null;
                        return true;
                    }

                    if (string.Equals(text, "Block", StringComparison.OrdinalIgnoreCase))
                    {
                        if (mleader.BlockContent == null)
                        {
                            error = CadTexts.Get("error.property-editor.set-a-source-block-or-choose");
                            return true;
                        }

                        write = e => ((DxfMLeader)e).ContentType = DxfContentType.BlockContent;
                        error = null;
                        return true;
                    }

                    error = CadTexts.Get("error.property-editor.content-type-is-mtext-block-or");
                    return true;
                }

                case "Leader type":
                {
                    int index = Array.FindIndex(CadProperties.LeaderTypeChoices, c =>
                        string.Equals(c, text, StringComparison.OrdinalIgnoreCase)
                    );
                    write = e => ((DxfMLeader)e).LeaderLineType = (DxfLeaderType)index;
                    error = index < 0 ? CadTexts.Get("error.property-editor.leader-type-is-none-straight-or") : null;
                    return true;
                }

                case "Leader color":
                    error = ParseColor(text, out DxfColor leaderColor);
                    write = e => ((DxfMLeader)e).LeaderLineColor = leaderColor;
                    return true;
                case "Leader lineweight":
                    error = ParseLineWeight(text, out DxfLineWeight leaderWeight);
                    write = e => ((DxfMLeader)e).LeaderLineWeight = leaderWeight;
                    return true;
                case "Arrowhead Size":
                    write = e => ((DxfMLeader)e).ArrowSize = v;
                    error =
                        number && v >= 0.0
                            ? null
                            : CadTexts.Format("error.property-editor.is-a-number-nought-or-more", label);
                    return true;
                case "Horizontal landing":
                    return Flag(
                        text,
                        CadProperties.YesNoChoices,
                        label,
                        (e, on) => ((DxfMLeader)e).EnableDogleg = on,
                        out write,
                        out error
                    );
                case "Landing distance":
                    write = e => ((DxfMLeader)e).DoglegLength = v;
                    error =
                        number && v >= 0.0
                            ? null
                            : CadTexts.Format("error.property-editor.is-a-number-nought-or-more", label);
                    return true;
                case "Extend leader to text":
                    return Flag(
                        text,
                        CadProperties.YesNoChoices,
                        label,
                        (e, on) => ((DxfMLeader)e).ExtendLeaderToText = on,
                        out write,
                        out error
                    );
                case "Contents":
                    if (mleader.ContentType != DxfContentType.MTextContent || mleader.MText == null)
                    {
                        error = null;
                        return false;
                    }

                    write = e => EditWords((DxfMLeader)e, words => words.Contents = text);
                    error =
                        text.Length > 0 ? null : CadTexts.Get("error.property-editor.a-multileaders-text-has-contents");
                    return true;
                case "Text style":
                {
                    if (mleader.ContentType != DxfContentType.MTextContent || mleader.MText == null)
                    {
                        error = null;
                        return false;
                    }

                    bool has = text.Length > 0 && db.TextStyleTable.Has(text);
                    string name = has ? db.TextStyleTable[text].Name : null;
                    write = e => EditWords((DxfMLeader)e, words => words.TextStyleName = name);
                    error = has ? null : CadTexts.Format("cmd.common.no-text-style", text);
                    return true;
                }

                case "Justify":
                {
                    int index = Array.FindIndex(CadProperties.MLeaderAlignmentChoices, c =>
                        string.Equals(c, text, StringComparison.OrdinalIgnoreCase)
                    );
                    write = e => Justify(document, (DxfMLeader)e, (DxfTextAlignmentType)index);
                    error = index < 0 ? CadTexts.Get("error.property-editor.justify-is-left-center-or-right") : null;
                    return true;
                }

                case "Text height":
                    write = e => ((DxfMLeader)e).TextHeight = v;
                    error =
                        number && v > 0.0
                            ? null
                            : CadTexts.Format("error.property-editor.is-a-number-above-nought", label);
                    return true;
                case "Rotation":
                    if (mleader.ContentType != DxfContentType.MTextContent || mleader.MText == null)
                    {
                        error = null;
                        return false;
                    }

                    write = e => EditWords((DxfMLeader)e, words => words.Rotation = Direction(db, v));
                    error = number ? null : CadTexts.Format("error.property-editor.is-a-number", label);
                    return true;
                case "Defined width":
                    if (mleader.ContentType != DxfContentType.MTextContent || mleader.MText == null)
                    {
                        error = null;
                        return false;
                    }

                    write = e => EditWords((DxfMLeader)e, words => words.Width = v);
                    error =
                        number && v >= 0.0
                            ? null
                            : CadTexts.Format("error.property-editor.is-a-number-nought-or-more", label);
                    return true;
                case "Text color":
                    error = ParseColor(text, out DxfColor textColor);
                    DxfColor was = mleader.TextColor;
                    write = e =>
                    {
                        var leader = (DxfMLeader)e;

                        // The setter writes a scale's context only where it changes the colour, and the first one has changed it.
                        if (!was.Equals(textColor) && leader.TextColor.Equals(textColor))
                        {
                            leader.TextColor = was;
                        }

                        leader.TextColor = textColor;
                    };
                    return true;
                case "Text frame":
                    return Flag(
                        text,
                        CadProperties.YesNoChoices,
                        label,
                        (e, on) => ((DxfMLeader)e).EnableFrameText = on,
                        out write,
                        out error
                    );
                case "Landing gap":
                    write = e => ((DxfMLeader)e).LandingGap = v;
                    error =
                        number && v >= 0.0
                            ? null
                            : CadTexts.Format("error.property-editor.is-a-number-nought-or-more", label);
                    return true;
                case "Attachment type":
                    return Flag(
                        text,
                        CadProperties.MLeaderAttachDirectionChoices,
                        label,
                        (e, horizontal) => TurnAttachment(document, (DxfMLeader)e, !horizontal),
                        out write,
                        out error
                    );

                case "Left Attachment":
                case "Right Attachment":
                {
                    bool parsed = CadProperties.TryParseMLeaderSideAttachment(
                        text,
                        out DxfTextAttachmentType attachment
                    );
                    DxfLeaderDirectionType side =
                        label == "Left Attachment"
                            ? DxfLeaderDirectionType.LeftLeader
                            : DxfLeaderDirectionType.RightLeader;
                    write = e => Attach((DxfMLeader)e, attachment, side);
                    error = parsed
                        ? null
                        : CadTexts.Format(
                            "error.property-editor.is-one-of",
                            label,
                            string.Join(", ", CadProperties.MLeaderSideAttachmentChoices)
                        );
                    return true;
                }

                case "Top Attachment":
                case "Bottom Attachment":
                {
                    bool top = label == "Top Attachment";
                    string[] choices = top
                        ? CadProperties.MLeaderTopAttachmentChoices
                        : CadProperties.MLeaderBottomAttachmentChoices;
                    int index = Array.FindIndex(choices, c =>
                        string.Equals(c, text, StringComparison.OrdinalIgnoreCase)
                    );
                    DxfTextAttachmentType attachment =
                        index == 1
                            ? DxfTextAttachmentType.AttachmentLinedCenter
                            : DxfTextAttachmentType.AttachmentCenter;
                    DxfLeaderDirectionType side = top
                        ? DxfLeaderDirectionType.TopLeader
                        : DxfLeaderDirectionType.BottomLeader;
                    write = e => Attach((DxfMLeader)e, attachment, side);
                    error =
                        index < 0
                            ? CadTexts.Format("error.property-editor.is-or", label, choices[0], choices[1])
                            : null;
                    return true;
                }

                case "Source block":
                {
                    bool has =
                        text.Length > 0 && !text.StartsWith("*", StringComparison.Ordinal) && db.BlockTable.Has(text);
                    DxfBlockTableRecord record = has ? db.BlockTable[text] : null;
                    write = e => ((DxfMLeader)e).BlockContent = record;
                    error = has ? null : CadTexts.Format("error.property-editor.the-drawing-has-no-block", text);
                    return true;
                }

                case "Attachment":
                    return Flag(
                        text,
                        CadProperties.MLeaderBlockAttachmentChoices,
                        label,
                        (e, extents) =>
                            ((DxfMLeader)e).BlockConnectionType = extents
                                ? DxfBlockConnectionType.ConnectExtents
                                : DxfBlockConnectionType.ConnectBase,
                        out write,
                        out error
                    );
                case "Block color":
                    error = ParseColor(text, out DxfColor blockColor);
                    write = e => ((DxfMLeader)e).BlockColor = blockColor;
                    return true;
                case "Block scale":
                    write = e => ((DxfMLeader)e).BlockScale = new GeoVector3(v, v, v);
                    error =
                        number && v > 0.0
                            ? null
                            : CadTexts.Format("error.property-editor.is-a-number-above-nought", label);
                    return true;
                case "Block rotation":
                    write = e => ((DxfMLeader)e).BlockRotation = Direction(db, v);
                    error = number ? null : CadTexts.Format("error.property-editor.is-a-number", label);
                    return true;
            }

            error = null;
            return false;
        }

        /// <summary>The rows of a block reference: its place, scales and rotation, and the value of an attribute by its tag.</summary>
        private static bool Insert(
            DxfDatabase db,
            string label,
            string text,
            DxfBlockReference insert,
            bool number,
            double v,
            out Action<DxfEntity> write,
            out string error
        )
        {
            write = null;
            string notNumber = CadTexts.Format("cmd.property-editor.is-a-number", label);

            switch (label)
            {
                case "Position X":
                    write = e => Shift(e, v - ((DxfBlockReference)e).Position.X, 0.0, 0.0);
                    error = number ? null : notNumber;
                    return true;
                case "Position Y":
                    write = e => Shift(e, 0.0, v - ((DxfBlockReference)e).Position.Y, 0.0);
                    error = number ? null : notNumber;
                    return true;
                case "Position Z":
                    write = e => Shift(e, 0.0, 0.0, v - ((DxfBlockReference)e).Position.Z);
                    error = number ? null : notNumber;
                    return true;
                case "Scale X":
                case "Scale Y":
                case "Scale Z":
                {
                    char axis = label[label.Length - 1];
                    write = e =>
                    {
                        var b = (DxfBlockReference)e;
                        GeoVector3 s = b.ScaleFactors;
                        b.ScaleFactors = new GeoVector3(
                            axis == 'X' ? v : s.X,
                            axis == 'Y' ? v : s.Y,
                            axis == 'Z' ? v : s.Z
                        );
                    };
                    error =
                        number && v != 0.0
                            ? null
                            : CadTexts.Format("error.property-editor.is-a-number-other-than-nought", label);
                    return true;
                }

                case "Rotation":
                    write = e => ((DxfBlockReference)e).Rotation = Direction(db, v);
                    error = number ? null : notNumber;
                    return true;
            }

            foreach (DxfAttributeReference attribute in insert.AttributeCollection)
            {
                if (!attribute.IsErased && attribute.Tag == label)
                {
                    write = e =>
                    {
                        foreach (DxfAttributeReference each in ((DxfBlockReference)e).AttributeCollection)
                        {
                            if (!each.IsErased && each.Tag == label)
                            {
                                each.TextString = text;
                                return;
                            }
                        }
                    };
                    error =
                        attribute.IsConstant ? CadTexts.Format("error.property-editor.the-attribute-is-constant", label)
                        : text.IndexOfAny(LineBreaks) >= 0
                            ? CadTexts.Get("error.property-editor.an-attributes-value-is-on-one")
                        : null;
                    return true;
                }
            }

            error = null;
            return false;
        }

        private static bool Viewport(
            string label,
            string text,
            bool number,
            double v,
            out Action<DxfEntity> write,
            out string error
        )
        {
            write = null;
            string notNumber = CadTexts.Format("cmd.property-editor.is-a-number", label);
            string notPositive = CadTexts.Format("cmd.property-editor.is-a-number-above-nought", label);

            switch (label)
            {
                case "Center X":
                    write = e =>
                    {
                        var p = (DxfViewport)e;
                        p.CenterPoint = new GeoPoint3(v, p.CenterPoint.Y, p.CenterPoint.Z);
                    };
                    error = number ? null : notNumber;
                    return true;
                case "Center Y":
                    write = e =>
                    {
                        var p = (DxfViewport)e;
                        p.CenterPoint = new GeoPoint3(p.CenterPoint.X, v, p.CenterPoint.Z);
                    };
                    error = number ? null : notNumber;
                    return true;
                case "Center Z":
                    write = e =>
                    {
                        var p = (DxfViewport)e;
                        p.CenterPoint = new GeoPoint3(p.CenterPoint.X, p.CenterPoint.Y, v);
                    };
                    error = number ? null : notNumber;
                    return true;
                case "Height":
                case "Width":
                {
                    bool height = label == "Height";

                    // The scale kept, as AutoCAD keeps it: the view grows with the viewport.
                    write = e =>
                    {
                        var p = (DxfViewport)e;
                        double scale = p.Height > 0.0 ? p.CustomScale : 0.0;

                        if (height)
                        {
                            p.Height = v;
                        }
                        else
                        {
                            p.Width = v;
                        }

                        if (scale > 0.0)
                        {
                            p.CustomScale = scale;
                        }
                    };
                    error = number && v > 0.0 ? null : notPositive;
                    return true;
                }

                case "On":
                    return Flag(
                        text,
                        CadProperties.YesNoChoices,
                        label,
                        (e, on) => ((DxfViewport)e).On = on,
                        out write,
                        out error
                    );
                case "UCS per viewport":
                    return Flag(
                        text,
                        CadProperties.YesNoChoices,
                        label,
                        (e, on) => ((DxfViewport)e).UcsPerViewport = on,
                        out write,
                        out error
                    );
                case "Shade plot":
                {
                    bool ok = CadProperties.TryParseShadePlot(text, out DxfShadePlotType shadePlot);
                    write = e =>
                    {
                        var vp = (DxfViewport)e;
                        vp.ShadePlot = shadePlot;
                        vp.HiddenLinesRemoved = shadePlot == DxfShadePlotType.Hidden;
                    };
                    error = ok ? null : CadTexts.Get("error.property-editor.shade-plot-is-as-displayed-legacy");
                    return true;
                }
            }

            error = null;
            return false;
        }

        /// <summary>A row of two words, as Yes and No, the first setting the flag.</summary>
        private static bool Flag(
            string text,
            IReadOnlyList<string> words,
            string label,
            Action<DxfEntity, bool> set,
            out Action<DxfEntity> write,
            out string error
        )
        {
            bool on = string.Equals(text, words[0], StringComparison.OrdinalIgnoreCase);
            write = e => set(e, on);
            error =
                on || string.Equals(text, words[1], StringComparison.OrdinalIgnoreCase)
                    ? null
                    : CadTexts.Format("error.property-editor.is-or", label, words[0], words[1]);
            return true;
        }

        /// <summary>An adjustment level (Brightness, Contrast or Fade): a whole number from 0 to 100.</summary>
        private static bool Level(string label, string text, out int level, out string error)
        {
            bool ok =
                int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out level)
                && level >= 0
                && level <= 100;
            error = ok ? null : CadTexts.Format("error.property-editor.is-a-whole-number-from-0", label);
            return ok;
        }

        /// <summary>Edits a 2D polyline's frame or Closed flag, straightening a fitted one first and fitting it back to the same type.</summary>
        private static void Refit2d(DxfPolyline2d polyline, Action<DxfPolyline2d> edit)
        {
            DxfPoly2dType type = polyline.PolyType;

            if (type != DxfPoly2dType.SimplePoly)
            {
                polyline.Straighten();
            }

            edit(polyline);

            if (type != DxfPoly2dType.SimplePoly)
            {
                polyline.ConvertToPolyType(type);
            }
        }

        /// <summary>Edits a 3D polyline's frame or Closed flag, straightening a spline-fitted one first and fitting it back to the same type.</summary>
        private static void Refit3d(DxfPolyline3d polyline, Action<DxfPolyline3d> edit)
        {
            DxfPoly3dType type = polyline.PolyType;

            if (type != DxfPoly3dType.SimplePoly)
            {
                polyline.Straighten();
            }

            edit(polyline);

            if (type != DxfPoly3dType.SimplePoly)
            {
                polyline.ConvertToPolyType(type);
            }
        }

        /// <summary>The rows of a 2D polyline (old-style POLYLINE): its vertices, widths, elevation, Closed, Fit/Smooth and Linetype generation.</summary>
        private static bool Polyline2d(
            DxfPolyline2d poly2d,
            string label,
            string text,
            int vertex,
            bool number,
            double v,
            out Action<DxfEntity> write,
            out string error
        )
        {
            write = null;
            string notNumber = CadTexts.Format("cmd.property-editor.is-a-number", label);
            string notNegative = CadTexts.Format("cmd.property-editor.is-a-number-nought-or-more", label);

            switch (label)
            {
                case "Vertex X":
                case "Vertex Y":
                {
                    int count = CadProperties.VerticesOf(poly2d).Count;
                    write = e => Refit2d((DxfPolyline2d)e, p =>
                        {
                            List<DxfVertex2d> vs = CadProperties.VerticesOf(p);
                            DxfVertex2d at = vs[CadProperties.VertexIndex(vertex, vs.Count)];
                            at.Position = Moved(at.Position, label, v);
                        });
                    error =
                        !number ? notNumber
                        : count == 0 ? CadTexts.Get("error.property-editor.the-2d-polyline-has-no-vertex")
                        : null;
                    return true;
                }

                case "Start segment width":
                case "End segment width":
                {
                    bool start = label == "Start segment width";
                    int count = CadProperties.VerticesOf(poly2d).Count;
                    write = e =>
                    {
                        List<DxfVertex2d> vs = CadProperties.VerticesOf((DxfPolyline2d)e);
                        DxfVertex2d at = vs[CadProperties.VertexIndex(vertex, vs.Count)];

                        if (start)
                        {
                            at.StartWidth = v;
                        }
                        else
                        {
                            at.EndWidth = v;
                        }
                    };
                    error =
                        !(number && v >= 0.0) ? notNegative
                        : count == 0 ? CadTexts.Get("error.property-editor.the-2d-polyline-has-no-vertex-2")
                        : null;
                    return true;
                }

                case "Global width":
                    write = e => ((DxfPolyline2d)e).ConstantWidth = v;
                    error = number && v >= 0.0 ? null : notNegative;
                    return true;
                case "Elevation":
                    write = e => ((DxfPolyline2d)e).Elevation = v;
                    error = number ? null : notNumber;
                    return true;
                case "Closed":
                {
                    Flag(
                        text,
                        CadProperties.YesNoChoices,
                        label,
                        (e, on) => Refit2d((DxfPolyline2d)e, p => p.Closed = on),
                        out write,
                        out error
                    );

                    if (
                        error == null
                        && string.Equals(text, CadProperties.YesNoChoices[0], StringComparison.OrdinalIgnoreCase)
                        && (
                            poly2d.PolyType == DxfPoly2dType.QuadSplinePoly
                            || poly2d.PolyType == DxfPoly2dType.CubicSplinePoly
                        )
                        && CadProperties.VerticesOf(poly2d).Count < 3
                    )
                    {
                        error = CadTexts.Get("error.property-editor.a-closed-spline-fitted-2d-polyline");
                    }

                    return true;
                }
                case "Fit/Smooth":
                {
                    int index = Array.FindIndex(CadProperties.Poly2dFitChoices, c =>
                        string.Equals(c, text, StringComparison.OrdinalIgnoreCase)
                    );
                    DxfPoly2dType type =
                        index == 1 ? DxfPoly2dType.FitCurvePoly
                        : index == 2 ? DxfPoly2dType.QuadSplinePoly
                        : index == 3 ? DxfPoly2dType.CubicSplinePoly
                        : DxfPoly2dType.SimplePoly;
                    int count = CadProperties.VerticesOf(poly2d).Count;
                    int needed =
                        type == DxfPoly2dType.FitCurvePoly ? 2
                        : type != DxfPoly2dType.SimplePoly ? (poly2d.Closed ? 3 : 2)
                        : 0;
                    write = e => ((DxfPolyline2d)e).PolyType = type;
                    error =
                        index < 0 ? CadTexts.Get("error.property-editor.fit-smooth-is-none-curve-fit")
                        : count < needed ? CadTexts.Plural("error.property-editor.a-2d-polyline-needs-at-least", needed)
                        : null;
                    return true;
                }

                case "Linetype generation":
                    return Flag(
                        text,
                        CadProperties.EnabledChoices,
                        label,
                        (e, on) => ((DxfPolyline2d)e).LinetypeGenerationOn = on,
                        out write,
                        out error
                    );
            }

            error = null;
            return false;
        }

        /// <summary>The rows of a 3D polyline: its vertices in space, Closed and Fit/Smooth.</summary>
        private static bool Polyline3d(
            DxfPolyline3d poly3d,
            string label,
            string text,
            int vertex,
            bool number,
            double v,
            out Action<DxfEntity> write,
            out string error
        )
        {
            write = null;
            string notNumber = CadTexts.Format("cmd.property-editor.is-a-number", label);

            switch (label)
            {
                case "Vertex X":
                case "Vertex Y":
                case "Vertex Z":
                {
                    int count = CadProperties.VerticesOf(poly3d).Count;
                    write = e => Refit3d((DxfPolyline3d)e, p =>
                        {
                            List<DxfPolylineVertex3d> vs = CadProperties.VerticesOf(p);
                            DxfPolylineVertex3d at = vs[CadProperties.VertexIndex(vertex, vs.Count)];
                            at.Position = Moved(at.Position, label, v);
                        });
                    error =
                        !number ? notNumber
                        : count == 0 ? CadTexts.Get("error.property-editor.the-3d-polyline-has-no-vertex")
                        : null;
                    return true;
                }

                case "Closed":
                {
                    Flag(
                        text,
                        CadProperties.YesNoChoices,
                        label,
                        (e, on) => Refit3d((DxfPolyline3d)e, p => p.Closed = on),
                        out write,
                        out error
                    );

                    if (
                        error == null
                        && string.Equals(text, CadProperties.YesNoChoices[0], StringComparison.OrdinalIgnoreCase)
                        && poly3d.PolyType != DxfPoly3dType.SimplePoly
                        && CadProperties.VerticesOf(poly3d).Count < 3
                    )
                    {
                        error = CadTexts.Get("error.property-editor.a-closed-spline-fitted-3d-polyline");
                    }

                    return true;
                }
                case "Fit/Smooth":
                {
                    int index = Array.FindIndex(CadProperties.Poly3dFitChoices, c =>
                        string.Equals(c, text, StringComparison.OrdinalIgnoreCase)
                    );
                    DxfPoly3dType type =
                        index == 1 ? DxfPoly3dType.QuadSplinePoly
                        : index == 2 ? DxfPoly3dType.CubicSplinePoly
                        : DxfPoly3dType.SimplePoly;
                    int count = CadProperties.VerticesOf(poly3d).Count;
                    int needed = type == DxfPoly3dType.SimplePoly ? 0 : (poly3d.Closed ? 3 : 2);
                    write = e => ((DxfPolyline3d)e).PolyType = type;
                    error =
                        index < 0 ? CadTexts.Get("error.property-editor.fit-smooth-is-none-quadratic-or")
                        : count < needed ? CadTexts.Plural("error.property-editor.a-3d-polyline-needs-at-least", needed)
                        : null;
                    return true;
                }
            }

            error = null;
            return false;
        }

        /// <summary>The rows of a 3D face: its four corners and the visibility of its four edges.</summary>
        private static bool Face(
            string label,
            string text,
            int vertex,
            bool number,
            double v,
            out Action<DxfEntity> write,
            out string error
        )
        {
            write = null;

            switch (label)
            {
                case "Vertex X":
                case "Vertex Y":
                case "Vertex Z":
                {
                    short at = (short)CadProperties.VertexIndex(vertex, 4);
                    write = e =>
                    {
                        var f = (DxfFace)e;
                        f.SetVertexAt(at, Moved(f.GetVertexAt(at), label, v));
                    };
                    error = number ? null : CadTexts.Format("error.property-editor.is-a-number", label);
                    return true;
                }

                case "Edge 1":
                case "Edge 2":
                case "Edge 3":
                case "Edge 4":
                {
                    short edge = (short)(label[label.Length - 1] - '1');
                    return Flag(
                        text,
                        CadProperties.EdgeVisibilityChoices,
                        label,
                        (e, visible) =>
                        {
                            var f = (DxfFace)e;

                            if (visible)
                            {
                                f.MakeEdgeVisibleAt(edge);
                            }
                            else
                            {
                                f.MakeEdgeInvisibleAt(edge);
                            }
                        },
                        out write,
                        out error
                    );
                }
            }

            error = null;
            return false;
        }

        /// <summary>The rows of a raster image: Image Adjust, Position, Rotation, Width/Height/Scale, Show image, Show clipped and Background transparency.</summary>
        private static bool RasterImage(
            DxfDatabase db,
            DxfRasterImage image,
            string label,
            string text,
            bool number,
            double v,
            out Action<DxfEntity> write,
            out string error
        )
        {
            write = null;
            string notNumber = CadTexts.Format("cmd.property-editor.is-a-number", label);
            string notPositive = CadTexts.Format("cmd.property-editor.is-a-number-above-nought", label);

            switch (label)
            {
                case "Brightness":
                case "Contrast":
                case "Fade":
                {
                    Level(label, text, out int level, out error);
                    write = e =>
                    {
                        var img = (DxfRasterImage)e;

                        if (label == "Brightness")
                        {
                            img.Brightness = (byte)level;
                        }
                        else if (label == "Contrast")
                        {
                            img.Contrast = (byte)level;
                        }
                        else
                        {
                            img.Fade = (byte)level;
                        }
                    };
                    return true;
                }

                case "Position X":
                case "Position Y":
                case "Position Z":
                    write = e =>
                    {
                        var img = (DxfRasterImage)e;
                        GeoPoint3 origin = CadProperties.ImageOrigin(img);
                        GeoPoint3 moved = Moved(origin, label, v);
                        Shift(img, moved.X - origin.X, moved.Y - origin.Y, moved.Z - origin.Z);
                    };
                    error = number ? null : notNumber;
                    return true;
                case "Rotation":
                    write = e => ((DxfRasterImage)e).Rotation = Direction(db, v);
                    error = number ? null : notNumber;
                    return true;
                case "Width":
                case "Height":
                case "Scale":
                {
                    bool byHeight = label == "Height";
                    bool byScale = label == "Scale";
                    double CurrentOf(DxfRasterImage img) =>
                        byHeight ? img.Height
                        : byScale ? CadProperties.ImageScale(db, img)
                        : img.Width;
                    double current = CurrentOf(image);
                    double imgFactor = number && v > 0.0 && current > 0.0 ? v / current : double.NaN;
                    image.GetOrientation(out _, out GeoVector3 curU, out GeoVector3 curV);
                    GeoVector3 nextU = Guard.IsFinite(imgFactor) ? curU.Multiply(imgFactor) : default(GeoVector3);
                    GeoVector3 nextV = Guard.IsFinite(imgFactor) ? curV.Multiply(imgFactor) : default(GeoVector3);
                    write = e =>
                    {
                        var img = (DxfRasterImage)e;
                        img.GetOrientation(out GeoPoint3 origin, out GeoVector3 u, out GeoVector3 vVec);
                        double factor = v / CurrentOf(img);
                        img.SetOrientation(origin, u.Multiply(factor), vVec.Multiply(factor));
                    };
                    error =
                        !(number && v > 0.0) ? notPositive
                        : !(current > 0.0) ? CadTexts.Get("error.property-editor.the-image-has-no-size-to")
                        : !(
                            Guard.IsFinite(imgFactor)
                            && imgFactor > 0.0
                            && Guard.IsFinite(nextU.X)
                            && Guard.IsFinite(nextU.Y)
                            && Guard.IsFinite(nextU.Z)
                            && Guard.IsFinite(nextV.X)
                            && Guard.IsFinite(nextV.Y)
                            && Guard.IsFinite(nextV.Z)
                        )
                            ? notPositive
                        : null;
                    return true;
                }

                case "Show image":
                    return Flag(
                        text,
                        CadProperties.YesNoChoices,
                        label,
                        (e, on) => ((DxfRasterImage)e).ShowImage = on,
                        out write,
                        out error
                    );
                case "Show clipped":
                    return Flag(
                        text,
                        CadProperties.YesNoChoices,
                        label,
                        (e, on) => ((DxfRasterImage)e).IsClipped = on,
                        out write,
                        out error
                    );
                case "Background transparency":
                    return Flag(
                        text,
                        CadProperties.YesNoChoices,
                        label,
                        (e, on) => ((DxfRasterImage)e).ImageTransparency = on,
                        out write,
                        out error
                    );
            }

            error = null;
            return false;
        }

        /// <summary>The rows of a PDF underlay: Contrast, Fade, Monochrome, Adjust colors for background, Position, Rotation, Scale, Show underlay and Show clipped.</summary>
        private static bool PdfUnderlay(
            DxfDatabase db,
            string label,
            string text,
            bool number,
            double v,
            out Action<DxfEntity> write,
            out string error
        )
        {
            write = null;
            string notNumber = CadTexts.Format("cmd.property-editor.is-a-number", label);
            string notPositive = CadTexts.Format("cmd.property-editor.is-a-number-above-nought", label);

            switch (label)
            {
                case "Contrast":
                case "Fade":
                {
                    Level(label, text, out int level, out error);
                    write = e =>
                    {
                        var u = (DxfPdfUnderlay)e;

                        if (label == "Contrast")
                        {
                            u.Contrast = level;
                        }
                        else
                        {
                            u.Fade = level;
                        }
                    };
                    return true;
                }

                case "Monochrome":
                    return Flag(
                        text,
                        CadProperties.YesNoChoices,
                        label,
                        (e, on) => ((DxfPdfUnderlay)e).Monochrome = on,
                        out write,
                        out error
                    );
                case "Adjust colors for background":
                    return Flag(
                        text,
                        CadProperties.YesNoChoices,
                        label,
                        (e, on) => ((DxfPdfUnderlay)e).AdjustColorForBackground = on,
                        out write,
                        out error
                    );
                case "Position X":
                case "Position Y":
                case "Position Z":
                    write = e =>
                    {
                        var u = (DxfPdfUnderlay)e;
                        u.Position = Moved(u.Position, label, v);
                    };
                    error = number ? null : notNumber;
                    return true;
                case "Rotation":
                    write = e => ((DxfPdfUnderlay)e).Rotation = Direction(db, v);
                    error = number ? null : notNumber;
                    return true;
                case "Scale":
                    write = e => ((DxfPdfUnderlay)e).ScaleFactors = new GeoVector3(v, v, v);
                    error = number && v > 0.0 ? null : notPositive;
                    return true;
                case "Show underlay":
                    return Flag(
                        text,
                        CadProperties.YesNoChoices,
                        label,
                        (e, on) => ((DxfPdfUnderlay)e).IsOn = on,
                        out write,
                        out error
                    );
                case "Show clipped":
                    return Flag(
                        text,
                        CadProperties.YesNoChoices,
                        label,
                        (e, on) => ((DxfPdfUnderlay)e).IsClipped = on,
                        out write,
                        out error
                    );
            }

            error = null;
            return false;
        }
    }
}

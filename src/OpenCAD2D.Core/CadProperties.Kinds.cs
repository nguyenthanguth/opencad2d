using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// The rows of a point, a spline, an xline, a ray, a 2D solid, a 3D face, a 2D or 3D polyline, a wipeout, a raster image,
    /// a PDF underlay, a leader and a table, and the rows an attribute definition has beside a text's, as AutoCAD 2021's palette
    /// heads them.
    /// </summary>
    public static partial class CadProperties
    {
        private static readonly string[] LeaderPathChoices = { Word.Straight, Word.Spline };

        /// <summary>What the Constrain row of a helix offers, in the order of <see cref="DxfHelixConstraint"/>.</summary>
        internal static readonly string[] HelixConstraintChoices = { Word.TurnHeight, Word.Turns, Word.Height };

        private static CadPropertyRow Shown(string label, Func<string> value, bool isReadOnly = false) =>
            new CadPropertyRow(label, RowText(label, value), isReadOnly);

        private static CadPropertyRow Chosen(
            string label,
            Func<string> value,
            IReadOnlyList<string> choices,
            bool isReadOnly = false
        ) => new CadPropertyRow(label, RowText(label, value), isReadOnly, choices);

        // AutoCAD 2021's eight rows of Table Breaks; read only where the drawing cannot hold breaks. AutoCAD names the second
        // Direction, as it does the Table group's: a row is set and read by its label here, so it is "Break direction".
        private static List<CadPropertyRow> BreakRows(Formats f, DxfTable table)
        {
            bool old = !f.Database.File.Supports(1021);

            // Read once for a table with no breaks at all, as most are: each getter of the library reads the record again.
            bool none = table.ReadBreaks() == null;

            CadPropertyRow Flag(string label, Func<bool> value) =>
                Chosen(label, () => YesNo(!none && value()), YesNoChoices, old);

            return new List<CadPropertyRow>
            {
                Flag(Word.Enabled, () => table.BreakEnabled),
                Chosen(
                    Word.BreakDirection,
                    () => none ? BreakDirections[0] : table.BreakFlowDirection.ToString(),
                    BreakDirections,
                    old
                ),
                Flag(Word.RepeatTopLabels, () => table.RepeatTopLabels),
                Flag(Word.RepeatBottomLabels, () => table.RepeatBottomLabels),
                Flag(Word.ManualPositions, () => table.AllowManualPositions),
                Flag(Word.ManualHeights, () => table.AllowManualHeights),
                Shown(Word.TableBreakHeight, () => Length(table.TableBreakHeight), old),
                Shown(Word.Spacing, () => Length(table.BreakSpacing), old),
            };
        }

        internal static readonly string[] BreakDirections = { Word.Right, Word.Down, Word.Left };

        // The labels of a point's three rows, put together once a name: joined, the label keeps where the name came from.
        private static readonly ConditionalWeakTable<string, string[]> AxisLabels =
            new ConditionalWeakTable<string, string[]>();

        /// <summary>Three rows of a point's coordinates: "Position X", "Position Y" and "Position Z".</summary>
        private static IEnumerable<CadPropertyRow> Coordinates(string name, Func<GeoPoint3> point, bool isReadOnly)
        {
            string[] labels = AxisLabels.GetValue(name, n =>
                new[] { CadTexts.Join(n, " X"), CadTexts.Join(n, " Y"), CadTexts.Join(n, " Z") }
            );
            yield return Shown(labels[0], () => Length(point().X), isReadOnly);
            yield return Shown(labels[1], () => Length(point().Y), isReadOnly);
            yield return Shown(labels[2], () => Length(point().Z), isReadOnly);
        }

        /// <summary>
        /// The Geometry rows of a helix, named as AutoCAD 2021's <c>dumpallproperties</c> names them: one of radii 30 and 10,
        /// 3 turns and 40 high has a Turn Height of 13.3333 and a Turn Slope of -26.565 degrees.
        /// </summary>
        private static CadPropertyGroup HelixGroup(DxfHelix helix, Formats f)
        {
            var rows = new List<CadPropertyRow>(Coordinates(Word.Position, () => f.Point(helix.AxisBasePoint), false))
            {
                Shown(Word.Height2, () => Length(helix.Height)),
                Shown(Word.Turns2, () => Factor(helix.Turns)),
                Shown(Word.TurnHeight2, () => Length(helix.TurnHeight)),
                Shown(
                    Word.TurnSlope,
                    () => f.Degrees(Math.Atan2(helix.TopRadius - helix.BaseRadius, helix.Height)),
                    true
                ),
                Shown(Word.BaseRadius, () => Length(helix.BaseRadius)),
                Shown(Word.TopRadius, () => Length(helix.TopRadius)),
                Chosen(Word.Counterclockwise, () => YesNo(helix.CounterClockwise), YesNoChoices),
                Chosen(Word.Constrain, () => HelixConstraintChoices[(int)helix.Constrain], HelixConstraintChoices),
                Shown(Word.TotalLength, () => Length(helix.GetDistanceAtParameter(helix.EndParam)), true),
            };
            rows.AddRange(Coordinates(Word.Start, () => f.Point(helix.StartPoint), true));
            rows.AddRange(Coordinates(Word.End, () => f.Point(helix.EndPoint), true));
            return new CadPropertyGroup(Word.Geometry, rows);
        }

        /// <summary>The zero-based index of a one-based vertex number clamped to a vertex count.</summary>
        internal static int VertexIndex(int vertex, int count) => Math.Max(0, Math.Min(vertex, count) - 1);

        /// <summary>The Current vertex row followed by Vertex X, Y and Z.</summary>
        private static List<CadPropertyRow> VertexRows(int at, Func<GeoPoint3> point)
        {
            var rows = new List<CadPropertyRow>
            {
                Shown(Word.CurrentVertex, () => (at + 1).ToString(CultureInfo.InvariantCulture)),
            };
            rows.AddRange(Coordinates(Word.Vertex, point, false));
            return rows;
        }

        /// <summary>The editable frame vertices of a 2D polyline (all vertices for a simple one; the control/frame vertices for a fitted one).</summary>
        internal static List<DxfVertex2d> VerticesOf(DxfPolyline2d polyline)
        {
            var frame = polyline
                .Where(v =>
                    v.VertexType == DxfVertex2dType.SimpleVertex || v.VertexType == DxfVertex2dType.SplineControlVertex
                )
                .ToList();
            return frame.Count > 0 ? frame : polyline.ToList();
        }

        /// <summary>The editable frame vertices of a 3D polyline (all vertices for a simple one; the control vertices for a spline-fitted one).</summary>
        internal static List<DxfPolylineVertex3d> VerticesOf(DxfPolyline3d polyline)
        {
            var frame = polyline
                .Where(v =>
                    v.VertexType == DxfVertex3dType.SimpleVertex || v.VertexType == DxfVertex3dType.ControlVertex
                )
                .ToList();
            return frame.Count > 0 ? frame : polyline.ToList();
        }

        /// <summary>The lower-left insertion point (group 10) of a raster image.</summary>
        internal static GeoPoint3 ImageOrigin(DxfRasterImage image)
        {
            image.GetOrientation(out GeoPoint3 origin, out _, out _);
            return origin;
        }

        /// <summary>The width of a raster image at scale 1 in the drawing's $INSUNITS.</summary>
        internal static double ImageBaseWidth(DxfDatabase database, DxfRasterImage image)
        {
            DxfRasterImageDef definition = image.ImageDef;

            if (definition == null || definition.ResolutionUnits == DxfUnit.None)
            {
                return 1.0;
            }

            GeoVector2 pixels = definition.Size;
            GeoVector2 mm = definition.ResolutionMMPerPixel;
            CadAttachRequest.ImageBaseSize(
                pixels.X,
                pixels.Y,
                mm.X,
                mm.Y,
                CadCommands.ImageUnits(database),
                out double baseWidth,
                out _
            );
            return baseWidth;
        }

        /// <summary>The scale of a raster image: its width over its base width at scale 1 in the drawing's units.</summary>
        internal static double ImageScale(DxfDatabase database, DxfRasterImage image) =>
            image.Width / ImageBaseWidth(database, image);

        // The widths of the ISO pens, in hundredths of a millimetre.
        private static readonly int[] IsoPenWidths = { 13, 18, 25, 35, 50, 70, 100, 140, 200 };

        /// <summary>The widths the ISO pen width of a hatch offers: "0.13 mm" to "2.00 mm".</summary>
        internal static readonly string[] IsoPenWidthChoices = IsoPenWidths
            .Select(w => (w / 100.0).ToString("0.00", CultureInfo.InvariantCulture) + " mm")
            .ToArray();

        /// <summary>Whether a hatch has one of the ISO patterns, ACAD_ISO02W100 and its like.</summary>
        internal static bool IsIsoPattern(DxfHatch hatch) =>
            (hatch.PatternName ?? string.Empty).StartsWith("ACAD_ISO", StringComparison.OrdinalIgnoreCase);

        // AutoCAD 2021's ISOPenWidth is the pattern's scale in hundredths: 100 at a scale of 1, none (empty here) at 0.7005.
        private static string IsoPenWidthText(double scale)
        {
            for (int i = 0; i < IsoPenWidths.Length; i++)
            {
                if (Math.Abs(scale * 100.0 - IsoPenWidths[i]) <= 1E-6)
                {
                    return IsoPenWidthChoices[i];
                }
            }

            return string.Empty;
        }

        /// <summary>AutoCAD's names of the nine gradients, as the palette and HATCH's dialog say them.</summary>
        internal static readonly string[] GradientChoices =
        {
            Word.Linear,
            Word.Cylinder,
            Word.InvertedCylinder,
            Word.Spherical,
            Word.InvertedSpherical,
            Word.Hemispherical,
            Word.InvertedHemispherical,
            Word.Curved,
            Word.InvertedCurved,
        };

        /// <summary>The names a drawing keeps the gradients of <see cref="GradientChoices"/> under, in the same order.</summary>
        internal static readonly string[] GradientNames =
        {
            "LINEAR",
            "CYLINDER",
            "INVCYLINDER",
            "SPHERICAL",
            "INVSPHERICAL",
            "HEMISPHERICAL",
            "INVHEMISPHERICAL",
            "CURVED",
            "INVCURVED",
        };

        // The rows of a gradient fill: its colours (one in one-colour mode where it holds one), whether it is centred, its name.
        private static IEnumerable<CadPropertyRow> GradientRows(DxfHatch hatch)
        {
            DxfGradientColor[] colours = Read(() => hatch.GetGradientColors(), new DxfGradientColor[0]);

            for (int i = 0; i < colours.Length && i < 2; i++)
            {
                int at = i;
                yield return Shown(CadTexts.Format("prop.properties.color", (at + 1)), () =>
                    ColorText(colours[at].Color)
                );
            }

            yield return Chosen(Word.Centered2, () => YesNo(hatch.GradientShift == 0.0f), YesNoChoices);
            yield return Chosen(
                Word.GradientName,
                () =>
                {
                    int index = Array.FindIndex(GradientNames, n =>
                        string.Equals(n, hatch.GradientName, StringComparison.OrdinalIgnoreCase)
                    );
                    return index >= 0 ? GradientChoices[index] : hatch.GradientName;
                },
                GradientChoices
            );
        }

        /// <summary>The groups of the kinds of this file; none for a kind it does not hold.</summary>
        private static IEnumerable<CadPropertyGroup> KindGroups(DxfEntity entity, Formats f)
        {
            switch (entity)
            {
                case DxfDBPoint point:
                    yield return new CadPropertyGroup(
                        Word.Geometry,
                        Coordinates(Word.Position, () => f.Point(point.Position), false).ToList()
                    );
                    break;
                case DxfUnknownEntity unknown when MlineOf(unknown) is DxfMlineBuilder mline:
                    yield return MlineGroup(mline);
                    break;
                case DxfHelix helix:
                    yield return HelixGroup(helix, f);
                    break;
                case DxfSpline spline:
                    yield return new CadPropertyGroup(
                        Word.Geometry,
                        new List<CadPropertyRow>(Coordinates(Word.Start, () => f.Point(spline.StartPoint), true))
                        {
                            Shown(
                                Word.ControlPoints,
                                () => spline.NumControlPoints.ToString(CultureInfo.InvariantCulture),
                                true
                            ),
                            Shown(
                                Word.FitPoints,
                                () => spline.NumFitPoints.ToString(CultureInfo.InvariantCulture),
                                true
                            ),
                            Shown(Word.Degree, () => spline.Degree.ToString(CultureInfo.InvariantCulture), true),
                            Shown(Word.Length, () => Length(spline.GetDistanceAtParameter(spline.EndParam)), true),
                            Shown(Word.EndX, () => Length(f.Point(spline.EndPoint).X), true),
                            Shown(Word.EndY, () => Length(f.Point(spline.EndPoint).Y), true),
                            Shown(Word.EndZ, () => Length(f.Point(spline.EndPoint).Z), true),
                            Shown(Word.Planar, () => YesNo(spline.IsPlanar), true),
                            Shown(Word.Periodic, () => YesNo(spline.IsPeriodic), true),
                        }
                    );
                    yield return SplineGroup(spline);
                    break;
                case DxfXline xline:
                    yield return LineGroup(f, () => xline.BasePoint, () => xline.UnitDir);
                    break;
                case DxfRay ray:
                    yield return LineGroup(f, () => ray.BasePoint, () => ray.UnitDir);
                    break;
                case DxfSolid solid:
                {
                    int at = VertexIndex(f.Vertex, 4);
                    List<CadPropertyRow> rows = VertexRows(at, () => f.Point(solid.GetPointAt((short)at)));
                    rows.Add(Shown(Word.Elevation, () => Length(SolidElevation(solid))));
                    yield return new CadPropertyGroup(Word.Geometry, rows);
                    break;
                }

                case DxfFace face:
                {
                    int at = VertexIndex(f.Vertex, 4);
                    yield return new CadPropertyGroup(
                        Word.Geometry,
                        VertexRows(at, () => f.Point(face.GetVertexAt((short)at)))
                    );
                    yield return new CadPropertyGroup(
                        Word.Misc2,
                        new List<CadPropertyRow>
                        {
                            Chosen(
                                Word.Edge1,
                                () => EdgeVisibilityText(face.IsEdgeVisibleAt(0)),
                                EdgeVisibilityChoices
                            ),
                            Chosen(
                                Word.Edge2,
                                () => EdgeVisibilityText(face.IsEdgeVisibleAt(1)),
                                EdgeVisibilityChoices
                            ),
                            Chosen(
                                Word.Edge3,
                                () => EdgeVisibilityText(face.IsEdgeVisibleAt(2)),
                                EdgeVisibilityChoices
                            ),
                            Chosen(
                                Word.Edge4,
                                () => EdgeVisibilityText(face.IsEdgeVisibleAt(3)),
                                EdgeVisibilityChoices
                            ),
                        }
                    );
                    break;
                }

                case DxfPolyline2d poly2d:
                {
                    List<DxfVertex2d> vertices = Read(() => VerticesOf(poly2d), new List<DxfVertex2d>());
                    int at = VertexIndex(f.Vertex, vertices.Count);
                    yield return new CadPropertyGroup(
                        Word.Geometry,
                        new List<CadPropertyRow>
                        {
                            Shown(Word.CurrentVertex, () => (at + 1).ToString(CultureInfo.InvariantCulture)),
                            Shown(Word.VertexX, () =>
                                Length(
                                    f.Point(
                                        new GeoPoint3(
                                            vertices[at].Position.X,
                                            vertices[at].Position.Y,
                                            poly2d.Elevation
                                        )
                                    ).X
                                )
                            ),
                            Shown(Word.VertexY, () =>
                                Length(
                                    f.Point(
                                        new GeoPoint3(
                                            vertices[at].Position.X,
                                            vertices[at].Position.Y,
                                            poly2d.Elevation
                                        )
                                    ).Y
                                )
                            ),
                            Shown(Word.StartSegmentWidth, () => Length(vertices[at].StartWidth)),
                            Shown(Word.EndSegmentWidth, () => Length(vertices[at].EndWidth)),
                            Shown(Word.GlobalWidth, () => Length(poly2d.ConstantWidth)),
                            Shown(Word.Elevation, () => Length(f.Point(new GeoPoint3(0.0, 0.0, poly2d.Elevation)).Z)),
                            Shown(Word.Vertices, () => vertices.Count.ToString(CultureInfo.InvariantCulture), true),
                            Shown(Word.Length, () => Length(poly2d.Length), true),
                            Shown(Word.Area, () => Factor(poly2d.Area), true),
                        }
                    );
                    yield return new CadPropertyGroup(
                        Word.Misc2,
                        new List<CadPropertyRow>
                        {
                            Chosen(Word.Closed, () => YesNo(poly2d.Closed), YesNoChoices),
                            Chosen(Word.FitSmooth, () => Poly2dFitText(poly2d.PolyType), Poly2dFitChoices),
                            Chosen(
                                Word.LinetypeGeneration,
                                () => poly2d.LinetypeGenerationOn ? Word.Enabled2 : Word.Disabled,
                                EnabledChoices
                            ),
                        }
                    );
                    break;
                }

                case DxfPolyline3d poly3d:
                {
                    List<DxfPolylineVertex3d> vertices = Read(
                        () => VerticesOf(poly3d),
                        new List<DxfPolylineVertex3d>()
                    );
                    int at = VertexIndex(f.Vertex, vertices.Count);
                    List<CadPropertyRow> rows = VertexRows(at, () => f.Point(vertices[at].Position));
                    rows.Add(Shown(Word.Vertices, () => vertices.Count.ToString(CultureInfo.InvariantCulture), true));
                    rows.Add(Shown(Word.Length, () => Length(poly3d.Length), true));
                    yield return new CadPropertyGroup(Word.Geometry, rows);
                    yield return new CadPropertyGroup(
                        Word.Misc2,
                        new List<CadPropertyRow>
                        {
                            Chosen(Word.Closed, () => YesNo(poly3d.Closed), YesNoChoices),
                            Chosen(Word.FitSmooth, () => Poly3dFitText(poly3d.PolyType), Poly3dFitChoices),
                        }
                    );
                    break;
                }

                case DxfWipeout wipeout:
                {
                    var place = Coordinates(Word.Position, () => f.Point(ImageOrigin(wipeout)), false).ToList();
                    place.Add(Shown(Word.Width, () => Length(wipeout.Width)));
                    place.Add(Shown(Word.Height2, () => Length(wipeout.Height)));
                    place.Add(
                        Shown(
                            Word.Vertices,
                            () => BoundaryVertices(wipeout).ToString(CultureInfo.InvariantCulture),
                            true
                        )
                    );
                    yield return new CadPropertyGroup(Word.Geometry, place);
                    yield return new CadPropertyGroup(
                        Word.Misc2,
                        new List<CadPropertyRow>
                        {
                            Shown(Word.Frame, () => YesNo(FramesShown(f.Database)), true),
                            Shown(Word.ShowClipped, () => YesNo(wipeout.IsClipped), true),
                        }
                    );
                    break;
                }

                case DxfRasterImage image:
                {
                    yield return new CadPropertyGroup(
                        Word.ImageAdjust,
                        new List<CadPropertyRow>
                        {
                            Shown(Word.Brightness, () => image.Brightness.ToString(CultureInfo.InvariantCulture)),
                            Shown(Word.Contrast, () => image.Contrast.ToString(CultureInfo.InvariantCulture)),
                            Shown(Word.Fade, () => image.Fade.ToString(CultureInfo.InvariantCulture)),
                        }
                    );
                    var geometry = Coordinates(Word.Position, () => f.Point(ImageOrigin(image)), false).ToList();
                    geometry.Add(Shown(Word.Rotation, () => f.Angle(image.Rotation)));
                    geometry.Add(Shown(Word.Width, () => Length(image.Width)));
                    geometry.Add(Shown(Word.Height2, () => Length(image.Height)));
                    geometry.Add(Shown(Word.Scale, () => Factor(ImageScale(f.Database, image))));
                    yield return new CadPropertyGroup(Word.Geometry, geometry);
                    yield return new CadPropertyGroup(
                        Word.Misc2,
                        new List<CadPropertyRow>
                        {
                            Chosen(Word.ShowImage, () => YesNo(image.ShowImage), YesNoChoices),
                            Chosen(Word.ShowClipped, () => YesNo(image.IsClipped), YesNoChoices),
                            Chosen(Word.BackgroundTransparency, () => YesNo(image.ImageTransparency), YesNoChoices),
                            Shown(Word.Name, () => image.Name ?? string.Empty, true),
                            Shown(Word.Path, () => image.Path ?? string.Empty, true),
                        }
                    );
                    break;
                }

                case DxfPdfUnderlay underlay:
                {
                    PdfPage sheet = Read(
                        () =>
                        {
                            CadDocument document = CadDocument.Showing(f.Database);
                            return CadPdfCache.PageOf(
                                document,
                                document?.DrawingFolder,
                                underlay.Definition,
                                out _,
                                out _,
                                out _
                            );
                        },
                        null
                    );
                    GeoVector3 scale = sheet != null ? underlay.ScaleFactors : default;
                    double pdfWidth = sheet != null ? sheet.WidthInches * scale.X : 0.0;
                    double pdfHeight = sheet != null ? sheet.HeightInches * scale.Y : 0.0;
                    yield return new CadPropertyGroup(
                        Word.UnderlayAdjust,
                        new List<CadPropertyRow>
                        {
                            Shown(Word.Contrast, () => underlay.Contrast.ToString(CultureInfo.InvariantCulture)),
                            Shown(Word.Fade, () => underlay.Fade.ToString(CultureInfo.InvariantCulture)),
                            Chosen(Word.Monochrome, () => YesNo(underlay.Monochrome), YesNoChoices),
                            Chosen(
                                Word.AdjustColorsForBackground,
                                () => YesNo(underlay.AdjustColorForBackground),
                                YesNoChoices
                            ),
                        }
                    );
                    var geometry = Coordinates(Word.Position, () => f.Point(underlay.Position), false).ToList();
                    geometry.Add(Shown(Word.Rotation, () => f.Angle(underlay.Rotation)));
                    geometry.Add(Shown(Word.Scale, () => Factor(underlay.ScaleFactors.X)));
                    geometry.Add(Shown(Word.Width, () => Length(pdfWidth), true));
                    geometry.Add(Shown(Word.Height2, () => Length(pdfHeight), true));
                    yield return new CadPropertyGroup(Word.Geometry, geometry);
                    yield return new CadPropertyGroup(
                        Word.Misc2,
                        new List<CadPropertyRow>
                        {
                            Chosen(Word.ShowUnderlay, () => YesNo(underlay.IsOn), YesNoChoices),
                            Chosen(Word.ShowClipped, () => YesNo(underlay.IsClipped), YesNoChoices),
                            Shown(Word.Name, () => underlay.Name ?? string.Empty, true),
                            Shown(Word.Path, () => underlay.Path ?? string.Empty, true),
                            Shown(Word.PageNumber, () => underlay.NameOfSheet ?? string.Empty, true),
                        }
                    );
                    break;
                }
                case DxfLeader leader:
                    yield return new CadPropertyGroup(
                        Word.Misc2,
                        new List<CadPropertyRow>
                        {
                            Chosen(
                                Word.DimStyle2,
                                () => leader.DimensionStyleName,
                                f.DimStyles(leader.DimensionStyleName)
                            ),
                            Chosen(Word.Type, () => leader.IsSplined ? Word.Spline : Word.Straight, LeaderPathChoices),
                        }
                    );
                    yield return new CadPropertyGroup(
                        Word.LinesArrows2,
                        new List<CadPropertyRow>
                        {
                            Chosen(Word.Arrow, () => CadArrowheads.NameOf(leader.Dimldrblk), CadArrowheads.Names),
                            Shown(Word.ArrowSize2, () => Length(leader.Dimasz)),
                            Shown(Word.DimLineLineweight2, () => LineWeightText(leader.Dimlwd)),
                            Shown(Word.DimLineColor2, () => ColorText(leader.Dimclrd)),
                        }
                    );
                    yield return new CadPropertyGroup(
                        Word.Fit2,
                        new List<CadPropertyRow> { Shown(Word.DimScaleOverall2, () => Factor(leader.Dimscale)) }
                    );
                    yield return new CadPropertyGroup(
                        Word.Text2,
                        new List<CadPropertyRow>
                        {
                            Shown(Word.TextOffset2, () => Length(leader.Dimgap)),
                            Chosen(Word.TextPosVert2, () => VerticalText(leader.Dimtad), VerticalChoices),
                        }
                    );
                    break;
                case DxfTable table:
                    yield return new CadPropertyGroup(
                        Word.Geometry,
                        Coordinates(Word.InsertionPoint, () => f.Point(table.Position), false).ToList()
                    );
                    yield return new CadPropertyGroup(
                        Word.Table,
                        new List<CadPropertyRow>
                        {
                            Chosen(
                                Word.TableStyle,
                                () => table.TableStyleName ?? string.Empty,
                                CadTableStyleEditor.Styles(f.Database)
                            ),
                            Shown(
                                Word.Direction,
                                () => table.FlowDirection == DxfFlowDirection.BottomToTop ? Word.Up : Word.Down,
                                true
                            ),
                            Shown(Word.Rows, () => table.NumRows.ToString(CultureInfo.InvariantCulture), true),
                            Shown(Word.Columns, () => table.NumColumns.ToString(CultureInfo.InvariantCulture), true),
                            Shown(Word.TableWidth, () => Length(table.Width)),
                            Shown(Word.TableHeight, () => Length(table.Height)),
                        }
                    );
                    yield return new CadPropertyGroup(Word.TableBreaks, BreakRows(f, table));
                    break;
            }
        }

        /// <summary>The Geometry group of an xline or a ray: its base point, its second point, one unit along it, and its direction.</summary>
        private static CadPropertyGroup LineGroup(Formats f, Func<GeoPoint3> basePoint, Func<GeoVector3> direction)
        {
            var rows = new List<CadPropertyRow>();
            rows.AddRange(Coordinates(Word.Basepoint, () => f.Point(basePoint()), false));
            rows.AddRange(Coordinates(Word.SecondPoint, () => f.Point(basePoint().Add(direction())), false));
            rows.AddRange(
                Coordinates(
                    Word.DirectionVector,
                    () =>
                    {
                        GeoVector3 d = f.Vector(direction());
                        return new GeoPoint3(d.X, d.Y, d.Z);
                    },
                    false
                )
            );
            return new CadPropertyGroup(Word.Geometry, rows);
        }

        /// <summary>How many corners the boundary of a wipeout has, its closing point not counted again.</summary>
        private static int BoundaryVertices(DxfWipeout wipeout)
        {
            IReadOnlyList<GeoPoint2> corners = wipeout.GetClipBoundary();
            int count = corners.Count;

            return count > 1 && corners[0].DistanceTo(corners[count - 1]) <= Tolerance.Default.EqualPoint
                ? count - 1
                : count;
        }

        /// <summary>Whether the drawing shows the frames of its wipeouts (WIPEOUTFRAME not 0): they are shown where the drawing keeps none.</summary>
        internal static bool FramesShown(DxfDatabase database) => CadCommands.WipeoutFrameOf(database) != 0;

        private static string EdgeVisibilityText(bool visible) => visible ? Word.Visible : Word.Hidden;

        private static string Poly2dFitText(DxfPoly2dType type)
        {
            switch (type)
            {
                case DxfPoly2dType.FitCurvePoly:
                    return Word.CurveFit;
                case DxfPoly2dType.QuadSplinePoly:
                    return Word.Quadratic;
                case DxfPoly2dType.CubicSplinePoly:
                    return Word.Cubic;
                default:
                    return Word.None;
            }
        }

        private static string Poly3dFitText(DxfPoly3dType type)
        {
            switch (type)
            {
                case DxfPoly3dType.QuadSplinePoly:
                    return Word.Quadratic;
                case DxfPoly3dType.CubicSplinePoly:
                    return Word.Cubic;
                default:
                    return Word.None;
            }
        }
    }
}

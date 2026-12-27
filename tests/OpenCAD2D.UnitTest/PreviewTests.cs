using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The previews prompts draw under the cursor, as AutoCAD 2021 drags the object about to be made: at each, the preview
    /// with the cursor at a point is, in geometry, what the command makes when that point is picked.
    /// </summary>
    public class PreviewTests
    {
        /// <summary>The items of a list as text, one line each: its kind and its numbers to a millionth.</summary>
        internal static List<string> Shapes(IEnumerable<DisplayItem2> items)
        {
            var lines = new List<string>();

            foreach (DisplayItem2 item in items)
            {
                var text = new StringBuilder(item.GetType().Name);

                switch (item)
                {
                    case DisplayPolyline2 chain:
                        text.Append(chain.Closed ? " closed" : " open");
                        Numbers(text, chain.Xy);
                        break;
                    case DisplaySegments2 segments:
                        Numbers(text, segments.Xy);
                        break;
                    case DisplayArc2 arc:
                        Numbers(text, new[] { arc.Cx, arc.Cy, arc.Radius, arc.Start, arc.Sweep });
                        break;
                    case DisplayRay2 ray:
                        text.Append(ray.IsBothWays ? " both" : " one");
                        Numbers(text, new[] { ray.X, ray.Y, ray.Dx, ray.Dy });
                        break;
                    case DisplayFill2 fill:
                        foreach (double[] ring in fill.Rings)
                        {
                            text.Append(" |");
                            Numbers(text, ring);
                        }

                        break;
                    case DisplayText2 words:
                        text.Append(' ').Append(words.Text);
                        Numbers(text, new[] { words.X, words.Y, words.Height, words.Rotation });
                        break;
                    default:
                        DisplayBox box = item.Bounds;
                        Numbers(text, new[] { box.MinX, box.MinY, box.MaxX, box.MaxY });
                        break;
                }

                lines.Add(text.ToString());
            }

            return lines;
        }

        private static void Numbers(StringBuilder text, IEnumerable<double> numbers)
        {
            foreach (double n in numbers)
            {
                double rounded = Math.Round(n, 6);
                text.Append(' ')
                    .Append((rounded == 0.0 ? 0.0 : rounded).ToString("0.000000", CultureInfo.InvariantCulture));
            }
        }

        /// <summary>The handles of the entities of model space.</summary>
        private static HashSet<string> Handles(CadDocument document) =>
            new HashSet<string>(
                All<DxfEntity>(document.ModelSpace).Select(e => e.Handle),
                StringComparer.OrdinalIgnoreCase
            );

        /// <summary>
        /// Checks that the prompt waiting previews, with the cursor at a point, what picking the point there (and the inputs
        /// after it) makes: the items of the preview, in geometry, the items model space draws for the entities added.
        /// </summary>
        internal static List<string> PreviewMakes(CadCommandSession session, GeoPoint2 cursor, params object[] after)
        {
            CadDocument document = session.Document;
            CadPreview preview = session.Prompt?.Preview;
            Assert.NotNull(preview);
            List<string> previewed = Shapes(preview.Items(cursor));
            Assert.NotEmpty(previewed);
            HashSet<string> before = Handles(document);
            session.Cursor = cursor;
            Run(session, cursor);
            Run(session, after);
            List<string> made = Shapes(
                document
                    .GetDisplay(document.ModelSpace)
                    .Items.Where(i => i.Handle != null && !before.Contains(i.Handle))
            );
            Assert.Equal(made, previewed);
            return previewed;
        }

        private static CadCommandSession Started(params object[] inputs)
        {
            CadDocument document = Blank();
            CadLayerEditor.Add(document, "Steel");
            CadLayerEditor.SetCurrent(document, "Steel");
            return Run(Session(document), inputs);
        }

        [Fact]
        public void RectangAskingItsOtherCorner_PreviewsTheRectangle_NotALine()
        {
            CadCommandSession session = Started("RECTANG", P(0, 0));
            Assert.Equal("Specify other corner point or [Area/Dimensions/Rotation]:", session.PromptText);
            Assert.False(session.Prompt.Preview.ShowsBand);

            List<string> shapes = PreviewMakes(session, P(30, 20));

            Assert.Equal(
                "DisplayPolyline2 closed 0.000000 0.000000 30.000000 0.000000 30.000000 20.000000 0.000000 20.000000",
                Assert.Single(shapes)
            );
        }

        [Fact]
        public void RectangPreview_IsDrawnInTheCurrentLayersColour()
        {
            CadCommandSession session = Started("RECTANG", P(0, 0));
            DxfLayerTableRecord steel = session.Document.Database.LayerTable["Steel"];
            int made = session.Document.GetDisplay(session.Document.ModelSpace).Items.Count;

            DisplayItem2 item = Assert.Single(session.Prompt.Preview.Items(P(30, 20)));
            Run(session, P(30, 20));

            Assert.Equal(made + 1, session.Document.GetDisplay(session.Document.ModelSpace).Items.Count);
            Assert.Equal(
                session.Document.GetDisplay(session.Document.ModelSpace).Items.Last().Style.Rgb,
                item.Style.Rgb
            );
            Assert.Equal("Steel", item.Layer);
            Assert.NotNull(steel);
        }

        [Fact]
        public void RectangWithTheCornersInALine_PreviewsNothing()
        {
            CadCommandSession session = Started("RECTANG", P(0, 0));

            Assert.Empty(session.Prompt.Preview.Items(P(30, 0)));
        }

        [Fact]
        public void CircleByCentre_PreviewsTheCircleOfTheRadiusAndTheDiameter_WithTheRubberBand()
        {
            CadCommandSession session = Started("CIRCLE", P(10, 10));
            Assert.True(session.Prompt.Preview.ShowsBand);
            PreviewMakes(session, P(13, 14));

            Run(session, "CIRCLE", P(10, 10), "D");
            Assert.Equal("Specify diameter of circle <10.0000>:", session.PromptText);
            Assert.Contains("5.000000", PreviewMakes(session, P(20, 10)).Single());
        }

        [Fact]
        public void CircleByTwoAndThreePoints_PreviewsTheCircleThroughTheCursor()
        {
            CadCommandSession session = Started("CIRCLE", "2P", P(0, 0));
            PreviewMakes(session, P(10, 0));

            Run(session, "CIRCLE", "3P", P(0, 0), P(10, 0));
            Assert.Equal("Specify third point on circle:", session.PromptText);
            PreviewMakes(session, P(5, 5));
        }

        [Fact]
        public void CircleTtrAsksTwoPointsForItsRadius_AndTanTanTanPreviewsTheCircleTouchingTheObjects()
        {
            CadCommandSession session = Started(
                "LINE",
                P(0, 0),
                P(100, 0),
                Enter,
                "LINE",
                P(0, 0),
                P(0, 100),
                Enter,
                "LINE",
                P(100, 0),
                P(0, 100),
                Enter
            );
            Run(session, "CIRCLE", "T", P(50, 0), P(0, 50));
            Assert.StartsWith("Specify radius of circle", session.PromptText);

            // AutoCAD 2021's radius prompt of Ttr has no base point: nothing to preview at the cursor, and a point asks the second.
            Assert.Null(session.Prompt.BasePoint);
            Assert.Null(session.Prompt.Preview);
            Run(session, P(0, 60));
            Assert.Equal(" Specify second point:", session.PromptText);
            Run(session, Esc);

            Run(session, "CIRCLE", "3P", "_tan", P(50, 0), "_tan", P(0, 50), "_tan");
            Assert.Equal("to:", session.PromptText);
            PreviewMakes(session, P(50, 50));
        }

        [Fact]
        public void ArcThroughThreePoints_PreviewsTheArcThroughTheCursor()
        {
            CadCommandSession session = Started("ARC", P(0, 0), P(10, 10));
            Assert.Equal("Specify end point of arc:", session.PromptText);
            Assert.StartsWith("DisplayArc2", PreviewMakes(session, P(20, 0)).Single());
        }

        [Fact]
        public void ArcByStartCentre_PreviewsTheArcToTheEnd_TheAngle_AndTheChord()
        {
            CadCommandSession session = Started("ARC", P(10, 0), "C", P(0, 0));
            PreviewMakes(session, P(0, 10));

            Run(session, "ARC", P(10, 0), "C", P(0, 0), "A");
            PreviewMakes(session, P(-5, 5));

            Run(session, "ARC", P(10, 0), "C", P(0, 0), "L");
            PreviewMakes(session, P(10, 12));

            Run(session, "ARC", "C", P(0, 0), P(10, 0));
            PreviewMakes(session, P(-3, -3));
        }

        [Fact]
        public void ArcByStartEnd_PreviewsTheArcOfTheCentre_TheAngle_TheDirection_AndTheRadius()
        {
            CadCommandSession session = Started("ARC", P(0, 0), "E", P(10, 0));
            Assert.StartsWith("Specify center point of arc", session.PromptText);
            PreviewMakes(session, P(5, -5));

            foreach (string option in new[] { "A", "D", "R" })
            {
                Run(session, "ARC", P(0, 0), "E", P(10, 0), option);
                PreviewMakes(session, P(3, 8));
            }
        }

        [Fact]
        public void ArcContinuedWithEnter_PreviewsTheArcLeavingTheLastLine()
        {
            CadCommandSession session = Started("LINE", P(0, 0), P(10, 0), Enter, "ARC", Enter);
            Assert.StartsWith("Specify end point of arc", session.PromptText);
            PreviewMakes(session, P(20, 10));
        }

        [Fact]
        public void Ellipse_PreviewsTheEllipseOfTheOtherAxis_AndItsRotation()
        {
            CadCommandSession session = Started("ELLIPSE", P(0, 0), P(20, 0));
            Assert.StartsWith("Specify distance to other axis", session.PromptText);
            PreviewMakes(session, P(10, 4));

            Run(session, "ELLIPSE", "C", P(0, 0), P(20, 0), "R");
            PreviewMakes(session, P(10, 10));
        }

        [Fact]
        public void EllipticalArc_PreviewsTheWholeEllipseAtTheStart_AndTheArcAtTheEndAndTheIncludedAngle()
        {
            CadCommandSession session = Started("ELLIPSE", "A", P(0, 0), P(20, 0), "4");
            Assert.StartsWith("Specify start angle", session.PromptText);
            Assert.NotEmpty(session.Prompt.Preview.Items(P(5, 5)));
            Run(session, "30");
            PreviewMakes(session, P(-10, 2));

            Run(session, "ELLIPSE", "A", P(0, 0), P(20, 0), "4", "30", "I");
            PreviewMakes(session, P(-10, -2));
        }

        [Fact]
        public void Polygon_PreviewsThePolygonOfTheRadius_InscribedCircumscribedAndOnAnEdge()
        {
            CadCommandSession session = Started("POLYGON", "6", P(0, 0), "I");
            PreviewMakes(session, P(10, 3));

            Run(session, "POLYGON", "5", P(0, 0), "C");
            PreviewMakes(session, P(10, 3));

            Run(session, "POLYGON", "3", "E", P(0, 0));
            PreviewMakes(session, P(10, 0));
        }

        [Fact]
        public void Donut_PreviewsTheDonutAtTheCursor()
        {
            CadCommandSession session = Started("DONUT", "10", "20");
            Assert.StartsWith("Specify center of donut", session.PromptText);
            PreviewMakes(session, P(50, 50), Enter);
        }

        [Fact]
        public void XlineAndRay_PreviewTheEndlessLineThroughTheCursor()
        {
            CadCommandSession session = Started("XLINE", P(0, 0));
            Assert.StartsWith("DisplayRay2 both", PreviewMakes(session, P(10, 5), Enter).Single());

            Run(session, "XLINE", "H");
            PreviewMakes(session, P(3, 7), Enter);

            Run(session, "XLINE", "B", P(0, 0), P(10, 0));
            PreviewMakes(session, P(0, 10), Enter);

            Run(session, "RAY", P(0, 0));
            Assert.StartsWith("DisplayRay2 one", PreviewMakes(session, P(10, 5), Enter).Single());
        }

        [Fact]
        public void Pline_PreviewsTheNextLine_TheArcLeavingTheLast_AndTheirWidths()
        {
            CadCommandSession session = Started("PLINE", P(0, 0), "W", "2", "4");
            PreviewMakes(session, P(100, 0), Esc);

            Run(session, "PLINE", P(0, 0), "W", "0", "0", "A");
            Assert.StartsWith("DisplayArc2", PreviewMakes(session, P(100, 50), Esc).Single());
        }

        [Fact]
        public void PlineArcOptions_PreviewTheArcSegment()
        {
            CadCommandSession session = Started();

            foreach (
                object[] steps in new[]
                {
                    new object[] { "A", "A", "90" },
                    new object[] { "A", "A", "90", "CE" },
                    new object[] { "A", "CE", P(0, 50) },
                    new object[] { "A", "CE", P(0, 50), "A" },
                    new object[] { "A", "CE", P(0, 50), "L" },
                    new object[] { "A", "D", "90" },
                    new object[] { "A", "R", "60" },
                    new object[] { "A", "R", "60", "A", "90" },
                    new object[] { "A", "S", P(30, 30) },
                }
            )
            {
                Run(session, "PLINE", P(0, 0));
                Run(session, steps);
                PreviewMakes(session, P(40, 20), Esc);
            }
        }

        /// <summary>The ends of the lines of model space, each as text to a millionth, in the order of the handles given.</summary>
        private static List<string> Ends(CadDocument document, IEnumerable<string> handles, Affine2 m)
        {
            var ends = new List<string>();

            foreach (string handle in handles)
            {
                var line = (DxfLine)document.FindEntity(handle);
                var text = new StringBuilder();
                Numbers(
                    text,
                    new[]
                    {
                        m.X(line.StartPoint.X, line.StartPoint.Y),
                        m.Y(line.StartPoint.X, line.StartPoint.Y),
                        m.X(line.EndPoint.X, line.EndPoint.Y),
                        m.Y(line.EndPoint.X, line.EndPoint.Y),
                    }
                );
                ends.Add(text.ToString());
            }

            return ends;
        }

        /// <summary>
        /// Checks that the prompt waiting moves the copies of the one line selected, with the cursor at a point, where picking
        /// the point there (and the inputs after it) leaves the line.
        /// </summary>
        private static void MovesAsMade(CadCommandSession session, string line, GeoPoint2 cursor, params object[] after)
        {
            CadPreview preview = session.Prompt?.Preview;
            Assert.NotNull(preview);
            Assert.Equal(new[] { line }, preview.Handles);
            List<string> previewed = Ends(session.Document, new[] { line }, Assert.Single(preview.Moves(cursor)));
            Run(session, cursor);
            Run(session, after);
            Assert.Equal(previewed, Ends(session.Document, new[] { line }, Affine2.Identity));
        }

        private static CadCommandSession WithALine(out string line)
        {
            CadCommandSession session = Started("LINE", P(10, 0), P(30, 10), Enter);
            line = All<DxfLine>(session.Document.ModelSpace).Single().Handle;
            return session;
        }

        [Fact]
        public void RotateScaleAndMirror_MoveTheGhostAsTheyMoveTheObjects_ByAReferenceToo()
        {
            CadCommandSession session = WithALine(out string line);
            Run(session, "ROTATE", new[] { line }, Enter, P(0, 0));
            MovesAsMade(session, line, P(-3, 5));

            Run(session, "ROTATE", new[] { line }, Enter, P(0, 0), "R", "30");
            Assert.StartsWith("Specify the new angle", session.PromptText);
            MovesAsMade(session, line, P(5, 5));

            Run(session, "SCALE", new[] { line }, Enter, P(0, 0));
            MovesAsMade(session, line, P(2, 0));

            Run(session, "SCALE", new[] { line }, Enter, P(0, 0), "R", "4");
            Assert.StartsWith("Specify new length", session.PromptText);
            MovesAsMade(session, line, P(3, 0));

            Run(session, "MIRROR", new[] { line }, Enter, P(0, 0));
            MovesAsMade(session, line, P(10, 10), "Y");
        }

        [Fact]
        public void RotateInATurnedUcs_TurnsTheGhostByTheAngleItTurnsTheObjects()
        {
            CadCommandSession session = WithALine(out string line);
            Run(session, "UCS", "Z", "30");
            Run(session, "ROTATE", new[] { line }, Enter, P(0, 0));
            MovesAsMade(session, line, P(0, 10));
        }

        [Fact]
        public void RectangularArray_PreviewsEveryCopyWhileItsOptionsAreOffered()
        {
            CadCommandSession session = WithALine(out string line);
            Run(session, "ARRAYRECT", new[] { line }, Enter);
            Assert.StartsWith("Select grip to edit array", session.PromptText);
            IReadOnlyList<Affine2> moves = session.Prompt.Preview.Moves(P(0, 0));
            Assert.Equal(11, moves.Count);
            HashSet<string> before = Handles(session.Document);
            List<string> previewed = moves
                .SelectMany(m => Ends(session.Document, new[] { line }, m))
                .OrderBy(s => s, StringComparer.Ordinal)
                .ToList();

            Run(session, "AS", "N", Enter);

            List<string> made = Ends(
                    session.Document,
                    Handles(session.Document).Where(h => !before.Contains(h)),
                    Affine2.Identity
                )
                .OrderBy(s => s, StringComparer.Ordinal)
                .ToList();
            Assert.Equal(made, previewed);
        }

        [Fact]
        public void DimensionsUnderADimscaleOfTen_PreviewThePictureTheyMake()
        {
            CadCommandSession session = Started("DIMSCALE", "10", "CIRCLE", P(0, 0), "200");
            string circle = All<DxfCircle>(session.Document.ModelSpace).Single().Handle;

            Run(session, "DIMLINEAR", P(0, 0), P(300, 0));
            PreviewMakes(session, P(150, -60));

            Run(session, "DIMRADIUS", new[] { circle });
            PreviewMakes(session, P(300, 300));

            Run(session, "DIMANGULAR", Enter, P(0, 0), P(500, 0), P(0, 500));
            PreviewMakes(session, P(200, 200));

            Run(session, "DIMORDINATE", P(400, 200));
            PreviewMakes(session, P(400, 600));

            Run(session, "DIMLINEAR", P(0, 0), P(100, 0), P(50, 200), "DIMBASELINE");
            PreviewMakes(session, P(400, 0), Esc);
        }

        [Fact]
        public void PolarArray_PreviewsEveryCopy()
        {
            CadCommandSession session = WithALine(out string line);
            Run(session, "ARRAYPOLAR", new[] { line }, Enter, P(0, 0));
            IReadOnlyList<Affine2> moves = session.Prompt.Preview.Moves(P(0, 0));
            Assert.Equal(5, moves.Count);
            HashSet<string> before = Handles(session.Document);
            List<string> previewed = moves
                .SelectMany(m => Ends(session.Document, new[] { line }, m))
                .OrderBy(s => s, StringComparer.Ordinal)
                .ToList();

            Run(session, "AS", "N", Enter);

            List<string> made = Ends(
                    session.Document,
                    Handles(session.Document).Where(h => !before.Contains(h)),
                    Affine2.Identity
                )
                .OrderBy(s => s, StringComparer.Ordinal)
                .ToList();
            Assert.Equal(made, previewed);
        }

        [Fact]
        public void Offset_PreviewsTheCopyOnTheCursorsSide_AtTheDistanceAndThrough()
        {
            CadCommandSession session = WithALine(out string line);
            Run(session, "OFFSET", "5", new[] { line });
            Assert.StartsWith("Specify point on side to offset", session.PromptText);
            PreviewMakes(session, P(10, 20));

            Run(session, Esc, "OFFSET", "T", new[] { line });
            PreviewMakes(session, P(30, -20), Esc);
        }

        [Fact]
        public void Stretch_PreviewsTheObjectsStretched()
        {
            CadCommandSession session = Started(
                "PLINE",
                P(0, 0),
                P(100, 0),
                P(100, 50),
                Enter,
                "LINE",
                P(200, 0),
                P(220, 0),
                Enter
            );
            Run(session, "STRETCH", "C", P(90, -10), P(230, 60), Enter, P(100, 0));
            CadPreview preview = session.Prompt.Preview;

            // The polyline, stretched by its one end in the window, is made anew; the line wholly inside is drawn moved, as MOVE does.
            Assert.Single(preview.Items(P(130, 10)));
            string moved = Assert.Single(preview.Handles);
            Affine2 move = Assert.Single(preview.Moves(P(130, 10)));
            Assert.Equal(30.0, move.E, 9);
            Assert.Equal(10.0, move.F, 9);
            DisplayItem2 whole = Assert.Single(session.Document.GetDisplay(session.Document.ModelSpace).Items, i =>
                string.Equals(i.Handle, moved, StringComparison.OrdinalIgnoreCase)
            );
            List<string> previewed = Shapes(preview.Items(P(130, 10)).Concat(new[] { whole.Moved(move.E, move.F) }))
                .OrderBy(s => s, StringComparer.Ordinal)
                .ToList();
            Assert.Equal(2, previewed.Count);

            Run(session, P(130, 10));

            Assert.Equal(
                Shapes(session.Document.GetDisplay(session.Document.ModelSpace).Items)
                    .OrderBy(s => s, StringComparer.Ordinal)
                    .ToList(),
                previewed
            );
        }

        [Fact]
        public void LinearAndAlignedDimensions_PreviewTheWholeDimensionAtTheCursor()
        {
            CadCommandSession session = Started("DIMLINEAR", P(0, 0), P(100, 30));
            Assert.StartsWith("Specify dimension line location", session.PromptText);
            Assert.Contains(PreviewMakes(session, P(50, 60)), s =>
                s.StartsWith("DisplayText2 100", StringComparison.Ordinal)
            );

            Run(session, "DIMLINEAR", P(0, 0), P(100, 30), "V");
            PreviewMakes(session, P(150, 10));

            Run(session, "DIMALIGNED", P(0, 0), P(100, 30));
            PreviewMakes(session, P(40, 60));
        }

        [Fact]
        public void RadiusDiameterAndAngularDimensions_PreviewTheWholeDimension()
        {
            CadCommandSession session = Started("CIRCLE", P(0, 0), "20");
            string circle = All<DxfCircle>(session.Document.ModelSpace).Single().Handle;

            Run(session, "DIMRADIUS", new[] { circle });
            PreviewMakes(session, P(30, 30));

            Run(session, "DIMDIAMETER", new[] { circle });
            PreviewMakes(session, P(-30, 10));

            Run(session, "DIMANGULAR", Enter, P(0, 0), P(50, 0), P(0, 50));
            Assert.StartsWith("Specify dimension arc line location", session.PromptText);
            PreviewMakes(session, P(20, 20));
        }

        [Fact]
        public void OrdinateContinuedAndBaselineDimensions_PreviewTheNextDimension()
        {
            CadCommandSession session = Started("DIMORDINATE", P(40, 20));
            PreviewMakes(session, P(40, 60));

            Run(session, "DIMLINEAR", P(0, 0), P(100, 0), P(50, 20), "DIMCONTINUE");
            Assert.StartsWith("Specify second extension line origin", session.PromptText);
            PreviewMakes(session, P(160, 0), Esc);

            Run(session, "DIMBASELINE");
            PreviewMakes(session, P(220, 0), Esc);
        }

        [Fact]
        public void MText_PreviewsTheFrameOfTheText()
        {
            CadCommandSession session = Started("MTEXT", P(10, 10));
            Assert.StartsWith("Specify opposite corner", session.PromptText);

            // The sample letters and the arrow drawn inside the frame are read by MTextFramePreviewTests.
            Assert.Contains(
                "DisplayPolyline2 closed 10.000000 10.000000 60.000000 10.000000 60.000000 40.000000 10.000000 40.000000",
                Shapes(session.Prompt.Preview.Items(P(60, 40)))
            );
        }

        [Fact]
        public void Revcloud_PreviewsTheCloudOfTheRectangleAndOfThePolygonSoFar()
        {
            CadCommandSession session = Started("REVCLOUD", "R", P(0, 0));
            Assert.StartsWith("Specify opposite corner", session.PromptText);
            PreviewMakes(session, P(100, 60));

            Run(session, "REVCLOUD", "P", P(0, 0), P(100, 0));
            PreviewMakes(session, P(50, 80), Enter);
        }

        /// <summary>
        /// Checks that the prompt waiting previews, with the cursor at a point, what picking there does to a drawing of nothing
        /// but the objects it changes: the items of the preview, in geometry, every item model space draws after it, and that
        /// the preview writes nothing into the history.
        /// </summary>
        private static List<string> PreviewReshapes(CadCommandSession session, GeoPoint2 cursor, params object[] after)
        {
            int lines = session.History.Count;
            List<string> previewed = Shapes(session.Prompt.Preview.Items(cursor));
            Assert.NotEmpty(previewed);
            Assert.Equal(lines, session.History.Count);
            session.Cursor = cursor;
            Run(session, cursor);
            Run(session, after);
            Assert.Equal(Shapes(session.Document.GetDisplay(session.Document.ModelSpace).Items), previewed);
            return previewed;
        }

        [Fact]
        public void FilletHoveringTheSecondLine_PreviewsBothLinesTrimmedAndTheArc()
        {
            CadCommandSession session = Started(
                "LINE",
                P(-50, 0),
                P(100, 0),
                Enter,
                "LINE",
                P(0, -50),
                P(0, 100),
                Enter
            );
            Run(session, "FILLET", "R", "12", P(60, 0));
            Assert.StartsWith("Select second object", session.PromptText);

            List<string> shapes = PreviewReshapes(session, P(0, 60));

            Assert.Equal(3, shapes.Count);
            Assert.StartsWith("DisplayArc2 12.000000 12.000000 12.000000", shapes[2]);
        }

        [Fact]
        public void FilletHoveringTheSecondSegmentOfAPolyline_PreviewsTheCornerRounded()
        {
            CadCommandSession session = Started("PLINE", P(0, 0), P(100, 0), P(100, 50), Enter);
            Run(session, "FILLET", "R", "10", P(50, 0));

            PreviewReshapes(session, P(100, 25));
        }

        [Fact]
        public void FilletHoveringNothingOrTheFirstLineAgain_PreviewsNothing_AndWritesNothing()
        {
            CadCommandSession session = Started(
                "LINE",
                P(-50, 0),
                P(100, 0),
                Enter,
                "LINE",
                P(0, -50),
                P(0, 100),
                Enter
            );
            Run(session, "FILLET", "R", "12", P(60, 0));
            int lines = session.History.Count;

            Assert.Empty(session.Prompt.Preview.Items(P(60, 60)));
            Assert.Empty(session.Prompt.Preview.Items(P(80, 0)));
            Assert.Equal(lines, session.History.Count);
        }

        [Fact]
        public void ChamferHoveringTheSecondLine_PreviewsBothLinesCutAndTheChamferLine()
        {
            CadCommandSession session = Started(
                "LINE",
                P(-50, 0),
                P(100, 0),
                Enter,
                "LINE",
                P(0, -50),
                P(0, 100),
                Enter
            );
            Run(session, "CHAMFER", "D", "10", "5", P(60, 0));
            Assert.StartsWith("Select second line", session.PromptText);

            List<string> shapes = PreviewReshapes(session, P(0, 60));

            Assert.Equal(3, shapes.Count);
            Assert.Equal("DisplayPolyline2 open 10.000000 0.000000 0.000000 5.000000", shapes[2]);
        }

        /// <summary>The items model space draws for one object.</summary>
        private static List<string> ShapesOf(CadDocument document, string handle) =>
            Shapes(
                document
                    .GetDisplay(document.ModelSpace)
                    .Items.Where(i => string.Equals(i.Handle, handle, StringComparison.OrdinalIgnoreCase))
            );

        [Fact]
        public void QuickTrim_PreviewsThePieceTheCutTakesOut_Faded()
        {
            CadCommandSession session = Started(
                "LINE",
                P(-50, 0),
                P(100, 0),
                Enter,
                "LINE",
                P(0, -50),
                P(0, 100),
                Enter,
                "TRIM"
            );
            Assert.StartsWith("Select object to trim", session.PromptText);
            CadPreview preview = session.Prompt.Preview;
            Assert.True(preview.Fades);
            string first = All<DxfLine>(session.Document.ModelSpace).First().Handle;
            List<string> whole = ShapesOf(session.Document, first);

            List<string> gone = Shapes(preview.Items(P(-25, 0)));
            Run(session, P(-25, 0));

            Assert.Equal("DisplayPolyline2 open -50.000000 0.000000 0.000000 0.000000", Assert.Single(gone));
            Assert.Equal("DisplayPolyline2 open -50.000000 0.000000 100.000000 0.000000", Assert.Single(whole));
            Assert.Equal(
                "DisplayPolyline2 open 0.000000 0.000000 100.000000 0.000000",
                Assert.Single(ShapesOf(session.Document, first))
            );
        }

        [Fact]
        public void QuickTrimOfAnObjectNothingCuts_PreviewsAllOfIt_AsItIsErased()
        {
            CadCommandSession session = Started(
                "LINE",
                P(0, 0),
                P(100, 0),
                Enter,
                "LINE",
                P(0, 50),
                P(100, 50),
                Enter,
                "TRIM"
            );
            string first = All<DxfLine>(session.Document.ModelSpace).First().Handle;
            List<string> whole = ShapesOf(session.Document, first);

            Assert.Equal(whole, Shapes(session.Prompt.Preview.Items(P(40, 0))));
            Run(session, P(40, 0));
            Assert.Null(session.Document.FindEntity(first));
        }

        [Fact]
        public void QuickExtend_PreviewsTheObjectRunOnToTheEdge()
        {
            CadCommandSession session = Started(
                "LINE",
                P(0, 0),
                P(50, 0),
                Enter,
                "LINE",
                P(100, -50),
                P(100, 50),
                Enter,
                "EXTEND"
            );
            Assert.StartsWith("Select object to extend", session.PromptText);
            Assert.False(session.Prompt.Preview.Fades);
            string first = All<DxfLine>(session.Document.ModelSpace).First().Handle;

            List<string> previewed = Shapes(session.Prompt.Preview.Items(P(40, 0)));
            Run(session, P(40, 0));

            Assert.Equal("DisplayPolyline2 open 0.000000 0.000000 100.000000 0.000000", Assert.Single(previewed));
            Assert.Equal(ShapesOf(session.Document, first), previewed);
        }

        [Fact]
        public void StandardTrim_PreviewsThePieceUpToTheCuttingEdgeChosen_AndNothingWhereNoneCuts()
        {
            // Two walls cross the line; only the one at 60 is a cutting edge, so the cut runs from the end to it.
            CadCommandSession session = Started(
                "LINE",
                P(-50, 0),
                P(100, 0),
                Enter,
                "LINE",
                P(0, -50),
                P(0, 100),
                Enter,
                "LINE",
                P(60, -50),
                P(60, 100),
                Enter
            );
            string first = All<DxfLine>(session.Document.ModelSpace).First().Handle;
            string wall = All<DxfLine>(session.Document.ModelSpace).Last().Handle;
            Run(session, "TRIM", "O", "Standard", "T", new[] { wall }, Enter);
            Assert.StartsWith("Select object to trim", session.PromptText);
            CadPreview preview = session.Prompt.Preview;
            Assert.True(preview.Fades);
            int lines = session.History.Count;

            List<string> gone = Shapes(preview.Items(P(-25, 0)));
            Assert.Empty(preview.Items(P(60, 80)));
            Assert.Equal(lines, session.History.Count);
            Run(session, P(-25, 0));

            Assert.Equal("DisplayPolyline2 open -50.000000 0.000000 60.000000 0.000000", Assert.Single(gone));
            Assert.Equal(
                "DisplayPolyline2 open 60.000000 0.000000 100.000000 0.000000",
                Assert.Single(ShapesOf(session.Document, first))
            );
        }

        [Fact]
        public void StandardExtend_PreviewsTheObjectRunOnToTheBoundaryChosen()
        {
            CadCommandSession session = Started(
                "LINE",
                P(0, 0),
                P(50, 0),
                Enter,
                "LINE",
                P(100, -50),
                P(100, 50),
                Enter,
                "LINE",
                P(150, -50),
                P(150, 50),
                Enter
            );
            string first = All<DxfLine>(session.Document.ModelSpace).First().Handle;
            string far = All<DxfLine>(session.Document.ModelSpace).Last().Handle;
            Run(session, "EXTEND", "O", "Standard", "B", new[] { far }, Enter);
            Assert.StartsWith("Select object to extend", session.PromptText);
            Assert.False(session.Prompt.Preview.Fades);

            List<string> previewed = Shapes(session.Prompt.Preview.Items(P(40, 0)));
            Run(session, P(40, 0));

            Assert.Equal("DisplayPolyline2 open 0.000000 0.000000 150.000000 0.000000", Assert.Single(previewed));
            Assert.Equal(ShapesOf(session.Document, first), previewed);
        }

        [Fact]
        public void ShiftHeldInTrim_PreviewsTheExtension_AndInExtendThePieceTrimmed()
        {
            CadCommandSession session = Started(
                "LINE",
                P(0, 0),
                P(50, 0),
                Enter,
                "LINE",
                P(100, -50),
                P(100, 50),
                Enter,
                "TRIM"
            );
            string first = All<DxfLine>(session.Document.ModelSpace).First().Handle;
            CadPreview preview = session.Prompt.Preview;
            Assert.True(preview.Fades);
            preview.Shift = true;
            Assert.False(preview.Fades);

            List<string> previewed = Shapes(preview.Items(P(40, 0)));
            session.Feed(P(40, 0), true);

            Assert.Equal("DisplayPolyline2 open 0.000000 0.000000 100.000000 0.000000", Assert.Single(previewed));
            Assert.Equal(ShapesOf(session.Document, first), previewed);

            // EXTEND with Shift trims: the 50 past the wall, faded.
            session = Started("LINE", P(0, 0), P(150, 0), Enter, "LINE", P(100, -50), P(100, 50), Enter, "EXTEND");
            first = All<DxfLine>(session.Document.ModelSpace).First().Handle;
            preview = session.Prompt.Preview;
            Assert.False(preview.Fades);
            preview.Shift = true;
            Assert.True(preview.Fades);

            List<string> gone = Shapes(preview.Items(P(140, 0)));
            session.Feed(P(140, 0), true);

            Assert.Equal("DisplayPolyline2 open 100.000000 0.000000 150.000000 0.000000", Assert.Single(gone));
            Assert.Equal(
                "DisplayPolyline2 open 0.000000 0.000000 100.000000 0.000000",
                Assert.Single(ShapesOf(session.Document, first))
            );
        }

        [Fact]
        public void LengthenDynamic_PreviewsTheEndRunOnOrCutBackToTheCursor()
        {
            CadCommandSession session = Started("LINE", P(0, 0), P(100, 0), Enter, "LENGTHEN", "DY", P(90, 0));
            Assert.StartsWith("Specify new end point", session.PromptText);

            Assert.Equal(
                "DisplayPolyline2 open 0.000000 0.000000 150.000000 0.000000",
                Assert.Single(PreviewReshapes(session, P(150, 10)))
            );

            Run(session, P(140, 0));
            Assert.Equal(
                "DisplayPolyline2 open 0.000000 0.000000 60.000000 0.000000",
                Assert.Single(PreviewReshapes(session, P(60, -5), Esc))
            );
        }

        [Fact]
        public void HatchPickingPoints_PreviewsTheHatchOfTheAreaUnderTheCursor_WithThosePickedBefore()
        {
            CadCommandSession session = Started(
                "RECTANG",
                P(0, 0),
                P(100, 100),
                "RECTANG",
                P(200, 0),
                P(300, 100),
                "HATCH"
            );
            Assert.StartsWith("Pick internal point", session.PromptText);
            CadPreview preview = session.Prompt.Preview;

            Assert.Empty(preview.Items(P(150, 50)));
            List<string> one = Shapes(preview.Items(P(50, 50)));
            Assert.Equal(one, Shapes(preview.Items(P(60, 40))));
            Run(session, P(50, 50));

            List<string> both = Shapes(session.Prompt.Preview.Items(P(250, 50)));
            Assert.NotEqual(one, both);
            PreviewMakes(session, P(250, 50), Enter);
        }

        [Fact]
        public void TextAskingItsHeightAndRotation_PreviewsTheBoxTheTextStandsIn()
        {
            CadCommandSession session = Started("TEXT", P(10, 10));
            Assert.StartsWith("Specify height", session.PromptText);
            Assert.True(session.Prompt.Preview.ShowsBand);

            Assert.Equal(
                "DisplayPolyline2 closed 10.000000 10.000000 15.000000 10.000000 15.000000 15.000000 10.000000 15.000000",
                Assert.Single(Shapes(session.Prompt.Preview.Items(P(10, 15))))
            );
            Run(session, P(10, 15));
            Assert.StartsWith("Specify rotation angle", session.PromptText);
            Assert.Equal(
                "DisplayPolyline2 closed 10.000000 10.000000 10.000000 15.000000 5.000000 15.000000 5.000000 10.000000",
                Assert.Single(Shapes(session.Prompt.Preview.Items(P(10, 30))))
            );
            Run(session, P(10, 30), "AB", Enter);

            DxfDBText text = Assert.Single(All<DxfDBText>(session.Document.ModelSpace));
            Assert.Equal(5.0, text.Height, 9);
            Assert.Equal(Math.PI / 2.0, text.Rotation, 9);
        }

        [Theory]
        [InlineData("C", "7.500000 10.000000 12.500000 10.000000 12.500000 15.000000 7.500000 15.000000")]
        [InlineData("R", "5.000000 10.000000 10.000000 10.000000 10.000000 15.000000 5.000000 15.000000")]
        [InlineData("M", "7.500000 7.500000 12.500000 7.500000 12.500000 12.500000 7.500000 12.500000")]
        [InlineData("TL", "10.000000 5.000000 15.000000 5.000000 15.000000 10.000000 10.000000 10.000000")]
        [InlineData("TR", "5.000000 5.000000 10.000000 5.000000 10.000000 10.000000 5.000000 10.000000")]
        [InlineData("MC", "7.500000 7.500000 12.500000 7.500000 12.500000 12.500000 7.500000 12.500000")]
        [InlineData("ML", "10.000000 7.500000 15.000000 7.500000 15.000000 12.500000 10.000000 12.500000")]
        [InlineData("BR", "5.000000 10.000000 10.000000 10.000000 10.000000 15.000000 5.000000 15.000000")]
        public void TextJustified_PreviewsTheBoxHeldAtThePointAsTheTextIs(string justify, string box)
        {
            CadCommandSession session = Started("TEXT", "J", justify, P(10, 10));
            Assert.StartsWith("Specify height", session.PromptText);
            Assert.Equal(
                "DisplayPolyline2 closed " + box,
                Assert.Single(Shapes(session.Prompt.Preview.Items(P(10, 15))))
            );
        }

        [Fact]
        public void TextFittedBetweenTwoPoints_PreviewsTheBoxAsLongAsTheyAreApart()
        {
            CadCommandSession session = Started("TEXT", "J", "F", P(10, 10), P(40, 10));
            Assert.StartsWith("Specify height", session.PromptText);
            Assert.Equal(
                "DisplayPolyline2 closed 10.000000 10.000000 40.000000 10.000000 40.000000 15.000000 10.000000 15.000000",
                Assert.Single(Shapes(session.Prompt.Preview.Items(P(10, 15))))
            );
        }

        [Theory]
        [InlineData("L")]
        [InlineData("MC")]
        public void TextAskingItsWords_PreviewsTheWordsTypedSoFar_AsTheLineIsThenMade(string justify)
        {
            CadCommandSession session = Started("TEXT", "J", justify, P(10, 10), "5", "30");
            Assert.StartsWith("Enter text", session.PromptText);
            CadPreview preview = session.Prompt.Preview;
            Assert.Empty(preview.Items(P(0, 0)));

            preview.Typed = "Steel S355";
            int history = session.History.Count;
            List<string> previewed = Shapes(preview.Items(P(0, 0)));
            Assert.NotEmpty(previewed);
            Assert.Equal(history, session.History.Count);
            Assert.Empty(All<DxfDBText>(session.Document.ModelSpace));

            Run(session, "Steel S355");
            Assert.Equal(Shapes(session.Document.GetDisplay(session.Document.ModelSpace).Items), previewed);

            // The next line is previewed below the first, where it is then written.
            session.Prompt.Preview.Typed = "Bolts";
            previewed = Shapes(session.Prompt.Preview.Items(P(0, 0)));
            Run(session, "Bolts", Enter);
            Assert.NotEmpty(previewed);
            List<string> drawn = Shapes(session.Document.GetDisplay(session.Document.ModelSpace).Items);
            Assert.Equal(drawn.Skip(drawn.Count - previewed.Count), previewed);
        }

        [Fact]
        public void TableAskingItsInsertionPoint_PreviewsTheOutlineOfTheTable()
        {
            CadCommandSession session = Started("-TABLE", "3", "2", "W", "40");
            Assert.StartsWith("Specify insertion point", session.PromptText);

            string outline = Assert.Single(Shapes(session.Prompt.Preview.Items(P(10, 20))));
            Run(session, P(10, 20));

            DxfTable table = Assert.Single(All<DxfTable>(session.Document.ModelSpace));
            DisplayBox box = DisplayBox.Empty;

            foreach (
                DisplayItem2 item in session
                    .Document.GetDisplay(session.Document.ModelSpace)
                    .Items.Where(i => i.Handle == table.Handle)
            )
            {
                box = box.Union(item.Bounds);
            }

            var around = new DisplayPolyline2(
                new[] { box.MinX, box.MaxY, box.MaxX, box.MaxY, box.MaxX, box.MinY, box.MinX, box.MinY },
                true,
                null,
                null,
                null
            );
            Assert.Equal(Assert.Single(Shapes(new DisplayItem2[] { around })), outline);
            Assert.StartsWith("DisplayPolyline2 closed 10.000000 20.000000 130.000000 20.000000", outline);
        }

        [Fact]
        public void MLeaderAskingItsLanding_PreviewsTheLeaderAndLanding_AsMadeWithoutTheWords()
        {
            CadDocument document = BlankWithMLeaderStyle();
            CadCommandSession session = Run(Session(document), "MLEADER", P(0, 0));
            Assert.StartsWith("Specify leader landing location", session.PromptText);

            List<string> previewed = Shapes(session.Prompt.Preview.Items(P(30, 20)));
            Run(session, P(30, 20), "B-12");

            DxfMLeader mleader = Assert.Single(All<DxfMLeader>(document.ModelSpace));
            List<string> made = Shapes(
                document
                    .GetDisplay(document.ModelSpace)
                    .Items.Where(i => i.Handle == mleader.Handle && !(i is DisplayText2))
            );
            Assert.NotEmpty(previewed);
            Assert.Equal(made, previewed);
        }

        [Fact]
        public void QuickDimension_PreviewsTheRowAtTheCursor_InEachMode()
        {
            CadCommandSession session = Started(
                "LINE",
                P(0, 0),
                P(100, 0),
                P(100, 50),
                Enter,
                "LINE",
                P(250, 0),
                P(400, 50),
                Enter
            );
            string[] lines = All<DxfLine>(session.Document.ModelSpace).Select(l => l.Handle).ToArray();
            Run(session, "QDIM", lines, Enter);
            Assert.StartsWith("Specify dimension line position", session.PromptText);
            PreviewMakes(session, P(100, -40));

            Run(session, "QDIM", lines, Enter, "B");
            PreviewMakes(session, P(100, -80));
        }

        [Fact]
        public void RotateAndScaleByReferencePoints_MoveTheGhostAtTheSecondPoint()
        {
            CadCommandSession session = WithALine(out string line);
            Run(session, "ROTATE", new[] { line }, Enter, P(0, 0), "R", "30", "P", P(0, 0));
            Assert.StartsWith(" Specify second point", session.PromptText);
            MovesAsMade(session, line, P(-5, 5));

            Run(session, "SCALE", new[] { line }, Enter, P(0, 0), "R", "4", "P", P(0, 0));
            Assert.StartsWith(" Specify second point", session.PromptText);
            MovesAsMade(session, line, P(6, 0));
        }

        /// <summary>
        /// AutoCAD 2021's corner prompt of -ARRAY drags the unit cell alone, a rectangle from the first corner to the cursor,
        /// and no copies; the array is then made of the cell picked.
        /// </summary>
        [Fact]
        public void TypedRectangularArrayByAUnitCell_PreviewsTheRectangleAloneAtTheOppositeCorner()
        {
            CadCommandSession session = WithALine(out string line);
            Run(session, "-ARRAY", new[] { line }, Enter, "R", "2", "3", P(0, 0));
            Assert.StartsWith("Specify opposite corner", session.PromptText);
            CadPreview preview = session.Prompt.Preview;

            Assert.Equal(
                "DisplayPolyline2 closed 0.000000 0.000000 40.000000 0.000000 40.000000 25.000000 0.000000 25.000000",
                Assert.Single(Shapes(preview.Items(P(40, 25))))
            );
            Assert.Empty(preview.Moves(P(40, 25)));

            Run(session, P(40, 25));

            List<DxfLine> lines = All<DxfLine>(session.Document.ModelSpace);
            Assert.Equal(6, lines.Count);
            Assert.Contains(lines, l =>
                Math.Abs(l.StartPoint.X - 90.0) < 1E-9 && Math.Abs(l.StartPoint.Y - 25.0) < 1E-9
            );
        }

        /// <summary>
        /// Checks that the prompt waiting previews, with the cursor at a point, the copies of the one line that the inputs given
        /// then make, and returns how many.
        /// </summary>
        private static int CopiesAsMade(CadCommandSession session, string line, GeoPoint2 cursor, params object[] then)
        {
            CadPreview preview = session.Prompt?.Preview;
            Assert.NotNull(preview);
            IReadOnlyList<Affine2> moves = preview.Moves(cursor);
            HashSet<string> before = Handles(session.Document);
            int history = session.History.Count;
            List<string> previewed = moves
                .SelectMany(m => Ends(session.Document, new[] { line }, m))
                .OrderBy(s => s, StringComparer.Ordinal)
                .ToList();
            Assert.Equal(history, session.History.Count);

            Run(session, then);

            List<string> made = Ends(
                    session.Document,
                    Handles(session.Document).Where(h => !before.Contains(h)),
                    Affine2.Identity
                )
                .OrderBy(s => s, StringComparer.Ordinal)
                .ToList();
            Assert.Equal(made, previewed);
            return moves.Count;
        }

        [Fact]
        public void TypedRectangularArrayWithTheColumnDistanceShownByTwoPoints_PreviewsEveryCopyAtTheSecond()
        {
            CadCommandSession session = WithALine(out string line);
            Run(session, "-ARRAY", new[] { line }, Enter, "R", "2", "3", "25", P(5, 5));
            Assert.StartsWith("Specify second point", session.PromptText);
            Assert.Equal(5, CopiesAsMade(session, line, P(35, 45), P(35, 45)));

            // One row asks the columns alone, and a distance typed there is taken as before.
            Run(session, "-ARRAY", new[] { line }, Enter, "R", "1", "3", P(0, 0));
            Assert.Equal(2, CopiesAsMade(session, line, P(0, 40), P(0, 40)));
            int lines = All<DxfLine>(session.Document.ModelSpace).Count();
            Run(session, "-ARRAY", new[] { line }, Enter, "R", "1", "3", "40");
            Assert.Null(session.Prompt);
            Assert.Equal(lines + 2, All<DxfLine>(session.Document.ModelSpace).Count());
        }

        [Fact]
        public void TypedPolarArray_PreviewsTheCopiesOfTheAngleToFill_TheAngleBetween_AndBeforeTheyAreTurned()
        {
            CadCommandSession session = WithALine(out string line);
            Run(session, "-ARRAY", new[] { line }, Enter, "P", P(0, 0), "4");
            Assert.StartsWith("Specify the angle to fill", session.PromptText);
            Assert.Equal(3, CopiesAsMade(session, line, P(-10, 10), P(-10, 10), Enter));

            Run(session, "-ARRAY", new[] { line }, Enter, "P", P(0, 0), Enter, "180");
            Assert.StartsWith("Angle between items", session.PromptText);
            Assert.Equal(4, CopiesAsMade(session, line, P(10, 10), P(10, 10), Enter));

            Run(session, "-ARRAY", new[] { line }, Enter, "P", P(0, 0), "6", Enter);
            Assert.StartsWith("Rotate arrayed objects", session.PromptText);
            Assert.Equal(5, CopiesAsMade(session, line, P(0, 0), Enter));
        }

        [Fact]
        public void BreakAskingItsSecondPoint_PreviewsThePieceTakenOut_Faded()
        {
            CadCommandSession session = Started("LINE", P(0, 0), P(100, 0), Enter, "BREAK", P(20, 0));
            Assert.StartsWith("Specify second break point", session.PromptText);
            Assert.True(session.Prompt.Preview.Fades);

            Assert.Equal(
                "DisplayPolyline2 open 20.000000 0.000000 60.000000 0.000000",
                Assert.Single(Shapes(session.Prompt.Preview.Items(P(60, 5))))
            );
            Run(session, P(60, 5));

            Assert.Equal(
                new[]
                {
                    "DisplayPolyline2 open 0.000000 0.000000 20.000000 0.000000",
                    "DisplayPolyline2 open 60.000000 0.000000 100.000000 0.000000",
                },
                Shapes(session.Document.GetDisplay(session.Document.ModelSpace).Items)
                    .OrderBy(s => s, StringComparer.Ordinal)
            );
        }

        [Fact]
        public void Align_MovesTheGhostByTheFirstPair_ThenTurnsItByTheSecond()
        {
            CadCommandSession session = WithALine(out string line);
            Run(session, "ALIGN", new[] { line }, Enter, P(10, 0));
            Assert.StartsWith("Specify first destination point", session.PromptText);
            MovesAsMade(session, line, P(50, 50), Enter);

            Run(session, "ALIGN", new[] { line }, Enter, P(50, 50), P(0, 0), P(70, 60));
            Assert.StartsWith("Specify second destination point", session.PromptText);
            MovesAsMade(session, line, P(0, 30), Enter, Enter);
        }
    }
}

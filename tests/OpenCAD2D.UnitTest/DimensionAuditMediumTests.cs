using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Regression tests for the MEDIUM findings of audit7 in the dimension command files
    /// (rows #27-#36 and #38-#52; row #37 matches AutoCAD 2021 and is NOT REAL).
    /// </summary>
    public class DimensionAuditMediumTests
    {
        private sealed class RefusePropertyGate : ICadEditGate
        {
            public bool Allows(CadDocument document, DxfEntity entity, CadEditRecord record, out string reason)
            {
                reason = "Editing is refused in test.";
                return false;
            }
        }

        private static CadCommandSession Start(CadDocument document, params object[] inputs)
        {
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            return Run(session, inputs);
        }

        private static DxfLayerTableRecord LockedLayer(CadDocument document, string name = "LOCKED")
        {
            var layer = new DxfLayerTableRecord { Name = name, IsLocked = true };
            document.Database.LayerTable.Add(layer);
            return layer;
        }

        [Fact]
        public void Row27_Dim_DimensionableSkipsNonDimensionableOverlay_AndSnappedSecondPointDoesNotHijackToAngular()
        {
            // Case 1: Text drawn on top of a line must not hide the line from DIM's pick.
            CadDocument doc1 = Blank();
            CadCommandSession s1 = Start(
                doc1,
                "LINE",
                P(0, 0),
                P(100, 0),
                Enter,
                "TEXT",
                P(50, 0),
                "5",
                "0",
                "OVER",
                Enter
            );

            Run(s1, "DIM", P(50, 0));
            Assert.Equal(
                "Specify dimension line location or second line for angle or [Mtext/Text/text aNgle/Undo]:",
                s1.PromptText
            );
            s1.Escape();

            // Case 2: Snapping to an endpoint of a second line while placing L1's linear dimension must NOT switch to angular.
            CadDocument doc2 = Blank();
            CadCommandSession s2 = Start(doc2, "LINE", P(0, 0), P(100, 0), Enter, "LINE", P(50, 20), P(50, 60), Enter);
            Run(s2, "DIM", P(50, 0));
            s2.Feed(new CadSnapResult(CadSnapKind.Endpoint, P(50, 20), All<DxfLine>(doc2.ModelSpace)[1].Handle), false);
            Assert.IsType<DxfRotatedDimension>(Assert.Single(All<DxfDimension>(doc2.ModelSpace)));
            s2.Escape();
        }

        [Fact]
        public void Row28_WithTextAngle_RotatesNegativeDimgapFrame_AndAngularBreaksArcAroundRotatedText()
        {
            CadDocument document = Blank();
            DxfDimStyleTableRecord style = document.Database.DimStyleTable["Standard"];
            style.Dimgap = -0.625;
            style.Dimtxt = 2.5;
            style.Dimtad = 1;
            StandardCurrent(document.Database);
            CadCommandSession session = Start(document, "CIRCLE", P(0, 0), "30");
            DxfCircle circle = Assert.Single(All<DxfCircle>(document.ModelSpace));

            // DIMRADIUS with Angle 45 must rotate the 4 frame lines to 45/135 deg around the text center.
            Run(session, "DIMRADIUS", new[] { circle.Handle }, "Angle", "45", P(20, 0));
            DxfRadialDimension rad = Assert.Single(All<DxfRadialDimension>(document.ModelSpace));
            DxfMText radText = rad.DimBlock.OfType<DxfMText>().Single();
            List<DxfLine> radFrame = rad
                .DimBlock.OfType<DxfLine>()
                .Where(l =>
                    Math.Abs(l.StartPoint.X - l.EndPoint.X) > 1E-3 && Math.Abs(l.StartPoint.Y - l.EndPoint.Y) > 1E-3
                )
                .ToList();
            AssertRotatedFrame(radFrame, P(radText.Location.X, radText.Location.Y), 45.0);

            // DIMANGULAR with DIMTAD=1 and Angle 45 must rotate the 4 frame lines AND give identical arc breaks at creation and after Redraw.
            Run(session, "DIMANGULAR", Enter, P(100, 0), P(130, 0), P(100, 30), "Angle", "45", P(120, 20));
            DxfPoint3AngularDimension ang = Assert.Single(All<DxfPoint3AngularDimension>(document.ModelSpace));
            DxfMText angText = ang.DimBlock.OfType<DxfMText>().Single();
            List<DxfLine> angFrameBefore = ang
                .DimBlock.OfType<DxfLine>()
                .Where(l =>
                    Math.Abs(l.StartPoint.X - l.EndPoint.X) > 1E-3 && Math.Abs(l.StartPoint.Y - l.EndPoint.Y) > 1E-3
                )
                .ToList();
            AssertRotatedFrame(angFrameBefore, P(angText.Location.X, angText.Location.Y), 45.0);
            List<(double Start, double End)> arcsBefore = ang
                .DimBlock.OfType<DxfArc>()
                .OrderBy(a => a.StartAngle)
                .Select(a => (a.StartAngle, a.EndAngle))
                .ToList();
            Assert.Equal(2, arcsBefore.Count);
            Assert.True(arcsBefore[0].End < arcsBefore[1].Start);

            CadCommands.Redraw(ang);
            List<(double Start, double End)> arcsAfter = ang
                .DimBlock.OfType<DxfArc>()
                .OrderBy(a => a.StartAngle)
                .Select(a => (a.StartAngle, a.EndAngle))
                .ToList();
            Assert.Equal(2, arcsAfter.Count);
            Assert.Equal(arcsBefore[0].Start, arcsAfter[0].Start, 6);
            Assert.Equal(arcsBefore[0].End, arcsAfter[0].End, 6);
            Assert.Equal(arcsBefore[1].Start, arcsAfter[1].Start, 6);
            Assert.Equal(arcsBefore[1].End, arcsAfter[1].End, 6);

            // Also verify positive DIMGAP (+0.625) gives identical arc break positions at creation and after Redraw.
            style.Dimgap = 0.625;
            StandardCurrent(document.Database);
            Run(session, "DIMANGULAR", Enter, P(200, 0), P(230, 0), P(200, 30), "Angle", "45", P(220, 20));
            DxfPoint3AngularDimension angPos = All<DxfPoint3AngularDimension>(document.ModelSpace)
                .Single(d => d.Handle != ang.Handle);
            List<(double Start, double End)> posBefore = angPos
                .DimBlock.OfType<DxfArc>()
                .OrderBy(a => a.StartAngle)
                .Select(a => (a.StartAngle, a.EndAngle))
                .ToList();
            Assert.Equal(2, posBefore.Count);
            CadCommands.Redraw(angPos);
            List<(double Start, double End)> posAfter = angPos
                .DimBlock.OfType<DxfArc>()
                .OrderBy(a => a.StartAngle)
                .Select(a => (a.StartAngle, a.EndAngle))
                .ToList();
            Assert.Equal(2, posAfter.Count);
            Assert.Equal(posBefore[0].Start, posAfter[0].Start, 6);
            Assert.Equal(posBefore[0].End, posAfter[0].End, 6);
            Assert.Equal(posBefore[1].Start, posAfter[1].Start, 6);
            Assert.Equal(posBefore[1].End, posAfter[1].End, 6);
        }

        private static void AssertRotatedFrame(List<DxfLine> frame, GeoPoint2 center, double degrees)
        {
            Assert.Equal(4, frame.Count);
            int along = 0;
            int across = 0;
            double cx = 0.0;
            double cy = 0.0;

            foreach (DxfLine side in frame)
            {
                double ang =
                    Math.Atan2(side.EndPoint.Y - side.StartPoint.Y, side.EndPoint.X - side.StartPoint.X)
                    * 180.0
                    / Math.PI;
                ang = ((ang % 180.0) + 180.0) % 180.0;

                if (Math.Abs(ang - degrees) < 0.01)
                {
                    along++;
                }
                else if (Math.Abs(ang - ((degrees + 90.0) % 180.0)) < 0.01)
                {
                    across++;
                }

                cx += (side.StartPoint.X + side.EndPoint.X) / 2.0;
                cy += (side.StartPoint.Y + side.EndPoint.Y) / 2.0;
            }

            Assert.Equal(2, along);
            Assert.Equal(2, across);
            Assert.Equal(center.X, cx / 4.0, 5);
            Assert.Equal(center.Y, cy / 4.0, 5);
        }

        [Fact]
        public void Row29_DimOrdinate_DrawsFrameForNegativeDimgap_AndRejectsNonFiniteOriginOrRotation()
        {
            // Part 1: DIMGAP < 0 draws the 4-line text frame around ordinate text, matching AutoCAD 2021.
            CadDocument document = Blank();
            DxfDimStyleTableRecord style = document.Database.DimStyleTable["Standard"];
            style.Dimgap = -0.625;
            style.Dimtxt = 2.5;
            StandardCurrent(document.Database);
            Start(document, "DIMORDINATE", P(100, 50), P(100, 100));
            DxfOrdinateDimension ord = Assert.Single(All<DxfOrdinateDimension>(document.ModelSpace));
            // 1 leader line + 4 frame lines = 5 non-Defpoints lines.
            List<DxfLine> lines = ord.DimBlock.OfType<DxfLine>().Where(l => l.Layer != "Defpoints").ToList();
            Assert.Equal(5, lines.Count);

            // Part 3: Extreme Origin/DefiningPoint causing non-finite span must not throw or produce NaN geometry.
            ord.Origin = new GeoPoint3(-1E308, 0.0, 0.0);
            ord.DefiningPoint = new GeoPoint3(1E308, 0.0, 0.0);
            ord.LeaderEndPoint = new GeoPoint3(1E308, 100.0, 0.0);
            CadCommands.Redraw(ord);
            Assert.All(ord.DimBlock.OfType<DxfLine>(), l =>
            {
                Assert.False(double.IsNaN(l.StartPoint.X) || double.IsInfinity(l.StartPoint.X));
                Assert.False(double.IsNaN(l.EndPoint.X) || double.IsInfinity(l.EndPoint.X));
            });
        }

        [Fact]
        public void Row30_LinearPlaceMoved_SetsTailedFlagsSoFlipArrowDoesNotLeaveDuplicateTail()
        {
            CadDocument document = Blank();
            DxfDimStyleTableRecord style = document.Database.DimStyleTable["Standard"];
            style.Dimasz = 2.5;
            style.Dimtxt = 2.5;
            style.Dimgap = 0.625;
            style.Dimtad = 0;
            style.Dimtmove = 2;
            StandardCurrent(document.Database);

            // Place text at (4, 20) to push arrowheads outside on a (0,0)-(100,0) dim at Y=20, then flip arrow 1.
            List<DxfEntity> picture = CadCommands.Linear(
                style,
                1.0,
                2.5,
                P(0, 0),
                P(100, 0),
                P(0, 20),
                P(100, 20),
                "100",
                placed: P(4, 20),
                flipFirst: true
            );

            // Flipping arrow 1 (which was pushed outside at x=0) must NOT leave an outside tail extending to x=-5.
            List<DxfLine> outsideLeft = picture
                .OfType<DxfLine>()
                .Where(l =>
                    Math.Abs(l.StartPoint.Y - 20.0) < 1E-6
                    && Math.Abs(l.EndPoint.Y - 20.0) < 1E-6
                    && Math.Min(l.StartPoint.X, l.EndPoint.X) < -1E-6
                )
                .ToList();
            Assert.Empty(outsideLeft);
        }

        [Fact]
        public void Row31_Dim_UndoReversesAlignDistributeAndLayer()
        {
            CadDocument document = Blank();
            document.Database.LayerTable.Add(new DxfLayerTableRecord { Name = "DIMS" });
            CadCommandSession session = Start(
                document,
                "DLI",
                P(0, 0),
                P(50, 0),
                P(25, 10),
                "DLI",
                P(0, 0),
                P(50, 0),
                P(25, 25)
            );
            List<DxfRotatedDimension> dims = All<DxfRotatedDimension>(document.ModelSpace);

            // DIM -> Layer "DIMS" -> aliGn dims[1] to dims[0] -> Undo (reverses aliGn) -> Undo (reverses Layer).
            Run(session, "DIM", "LA", "DIMS", "G", new[] { dims[0].Handle }, new[] { dims[1].Handle }, Enter);
            Assert.Equal("DIMS", session.DimLayer);
            Assert.Equal(10.0, Entity<DxfRotatedDimension>(document, dims[1].Handle).DimLinePoint.Y, 6);

            Run(session, "U");
            Assert.Equal(25.0, Entity<DxfRotatedDimension>(document, dims[1].Handle).DimLinePoint.Y, 6);

            Run(session, "U");
            Assert.Null(session.DimLayer);
            session.Escape();
        }

        [Fact]
        public void Row32_DimRadialAndDimObject_RejectZeroRadiusCircle_AndDimObjectWritesDimuptAndUsesPickedAt()
        {
            // Zero-radius circle rejected by DIMRADIUS.
            CadDocument doc1 = Blank();
            var zero = new DxfCircle(new GeoPoint3(0, 0, 0), new GeoVector3(0, 0, 1), 0.0);
            doc1.ModelSpace.Block.AppendEntity(zero);
            CadCommandSession s1 = Start(doc1, "DIMRADIUS", new[] { zero.Handle }, P(10, 0));
            Assert.Empty(All<DxfDimension>(doc1.ModelSpace));

            // Under DIMTMOVE=2, DIM picking a circle at 30 deg and placing text at 70 deg keeps chord point at 30 deg and writes DIMUPT=1.
            CadDocument doc2 = Blank();
            DxfDimStyleTableRecord style = doc2.Database.DimStyleTable["Standard"];
            style.Dimtmove = 2;
            StandardCurrent(doc2.Database);
            CadCommandSession s2 = Start(doc2, "CIRCLE", P(0, 0), "30");
            double a30 = 30.0 * Math.PI / 180.0;
            double a70 = 70.0 * Math.PI / 180.0;
            Run(
                s2,
                "DIM",
                P(30.0 * Math.Cos(a30), 30.0 * Math.Sin(a30)),
                P(45.0 * Math.Cos(a70), 45.0 * Math.Sin(a70)),
                Enter
            );

            DxfDiametricDimension dim = Assert.Single(All<DxfDiametricDimension>(doc2.ModelSpace));
            Assert.True(dim.Dimupt);
            double chordAngle = Math.Atan2(dim.ChordPoint.Y, dim.ChordPoint.X);
            Assert.Equal(a30, chordAngle, 2);
        }

        [Fact]
        public void Row35_ArcLengthPicture_NonFinitePoints_DoesNotEmitNaNGeometry()
        {
            CadDocument document = Blank();
            var farBlock = new DxfBlockTableRecord { Name = "*D" };
            document.Database.BlockTable.Add(farBlock);
            var farDim = new DxfArcDimension(
                new GeoPoint3(-1E308, 0, 0),
                new GeoPoint3(1E308, 0, 0),
                new GeoPoint3(0, 10, 0),
                new GeoPoint3(1E308, 1E308, 0),
                string.Empty,
                null
            )
            {
                DimBlock = farBlock,
                DimensionStyle = document.Database.DimStyleTable["Standard"],
            };
            document.ModelSpace.Block.AppendEntity(farDim);
            CadCommands.Redraw(farDim);

            Assert.All(farDim.DimBlock.OfType<DxfLine>(), l =>
            {
                Assert.False(double.IsNaN(l.StartPoint.X) || double.IsInfinity(l.StartPoint.X));
                Assert.False(double.IsNaN(l.EndPoint.X) || double.IsInfinity(l.EndPoint.X));
            });
            Assert.All(farDim.DimBlock.OfType<DxfArc>(), a =>
                Assert.False(double.IsNaN(a.Radius) || double.IsInfinity(a.Radius))
            );
        }

        [Fact]
        public void Row36_DimJog_NonFiniteXData_DoesNotEmitNaNOrInfinityGeometry()
        {
            CadDocument document = Blank();
            Start(document, "DLI", P(0, 0), P(100, 0), P(50, 20));
            DxfRotatedDimension dim = Assert.Single(All<DxfRotatedDimension>(document.ModelSpace));
            dim.XData = new[]
            {
                new DxfTypedValue(1001, "ACAD_DSTYLE_DIMJAG_POSITION"),
                new DxfTypedValue(1070, "387"),
                new DxfTypedValue(1070, "3"),
                new DxfTypedValue(1070, "389"),
                new DxfTypedValue(1010, "20"),
                new DxfTypedValue(1020, "20"),
                new DxfTypedValue(1030, "0"),
            };
            dim.XData = new[]
            {
                new DxfTypedValue(1001, "ACAD_DSTYLE_DIMJAG"),
                new DxfTypedValue(1070, "388"),
                new DxfTypedValue(1040, "Infinity"),
            };

            CadCommands.Redraw(dim);
            Assert.All(dim.DimBlock.OfType<DxfLine>(), l =>
            {
                Assert.False(double.IsNaN(l.StartPoint.X) || double.IsInfinity(l.StartPoint.X));
                Assert.False(double.IsNaN(l.StartPoint.Y) || double.IsInfinity(l.StartPoint.Y));
                Assert.False(double.IsNaN(l.EndPoint.X) || double.IsInfinity(l.EndPoint.X));
                Assert.False(double.IsNaN(l.EndPoint.Y) || double.IsInfinity(l.EndPoint.Y));
            });
        }

        [Fact]
        public void Row38_DimBreak_DirectObjectSelection_RedrawsAnnotativeScaleRepresentations()
        {
            CadDocument document = Blank();
            DxfObjectContextCollection scales = document.Database.ObjectContextManager.GetContextCollection(
                "ACDB_ANNOTATIONSCALES"
            );

            foreach (double d in new[] { 1.0, 50.0, 100.0 })
            {
                scales.AddContext(
                    new DxfAnnotationScale
                    {
                        Name = "1:" + d.ToString("0"),
                        PaperUnits = 1,
                        DrawingUnits = d,
                    }
                );
            }

            var style = new DxfDimStyleTableRecord { Name = "Annotative", Dimscale = 0.0 };
            document.Database.DimStyleTable.Add(style);
            style.Annotative = DxfAnnotativeStates.True;
            document.Database.Dimstyle = "Annotative";
            document.Database.SetDimstyleData(style);
            document.Database.Cannoscale = "1:50";

            CadCommandSession session = Start(document, "DLI", P(0, 0), P(100, 0), P(50, 20));
            DxfRotatedDimension dim = Assert.Single(All<DxfRotatedDimension>(document.ModelSpace));
            Run(session, "-OBJECTSCALE", new[] { dim.Handle }, Enter, "A", "1:100", Enter);
            Run(session, "LINE", P(20, 0), P(20, 30), Enter);
            DxfLine cutter = Assert.Single(All<DxfLine>(document.ModelSpace));

            // Direct selection of the cutter (not Auto).
            Run(session, "DIMBREAK", new[] { dim.Handle }, new[] { cutter.Handle }, Enter);

            // Switch CANNOSCALE to 1:100 and check that the 1:100 representation's dimension line is broken at x=20.
            document.Database.Cannoscale = "1:100";
            DxfBlockTableRecord block100 = document.Database.BlockTable.Single(b =>
                b.Name.StartsWith("*D", StringComparison.Ordinal) && b.Name != dim.DimBlock.Name
            );
            List<DxfLine> onDimLine = block100
                .OfType<DxfLine>()
                .Where(l =>
                    !l.IsErased && Math.Abs(l.StartPoint.Y - 20.0) < 1E-6 && Math.Abs(l.EndPoint.Y - 20.0) < 1E-6
                )
                .ToList();
            Assert.NotEmpty(onDimLine);
            Assert.DoesNotContain(onDimLine, l =>
                Math.Min(l.StartPoint.X, l.EndPoint.X) < 19.9 && Math.Max(l.StartPoint.X, l.EndPoint.X) > 20.1
            );
        }

        [Fact]
        public void Row39_DimBreak_BreaksExtensionLineTouchingArcStartEndpoint()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document, "DLI", P(0, 0), P(50, 0), P(25, 20));
            DxfRotatedDimension dim = Assert.Single(All<DxfRotatedDimension>(document.ModelSpace));
            // Arc centered at (10, 10), R=10, StartAngle=pi (touches x=0 at (0, 10)!), EndAngle=1.5*pi.
            var arc = new DxfArc(new GeoPoint3(10, 10, 0), 10.0, Math.PI, 1.5 * Math.PI);
            document.ModelSpace.Block.AppendEntity(arc);

            Run(session, "DIMBREAK", new[] { dim.Handle }, new[] { arc.Handle }, Enter);

            List<DxfLine> ext1 = Entity<DxfRotatedDimension>(document, dim.Handle)
                .DimBlock.OfType<DxfLine>()
                .Where(l => !l.IsErased && Math.Abs(l.StartPoint.X) < 1E-6 && Math.Abs(l.EndPoint.X) < 1E-6)
                .ToList();
            Assert.Equal(2, ext1.Count);
        }

        [Fact]
        public void Row40_DimBreak_BreaksAtPolylineBulgeArcAndNotEmptyChord()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document, "DLI", P(15, 0), P(40, 0), P(27.5, 20));
            DxfRotatedDimension dim = Assert.Single(All<DxfRotatedDimension>(document.ModelSpace));
            // 2-vertex polyline from (10, 0) to (10, 20) with bulge=1.0 (semicircle bulging through x=20 at y=10 -> crosses ext1 at x=15!).
            var pline = new DxfPolyline();
            pline.AddVertexAt(0, new GeoPoint2(10, 0), 1.0, 0, 0);
            pline.AddVertexAt(1, new GeoPoint2(10, 20), 0.0, 0, 0);
            document.ModelSpace.Block.AppendEntity(pline);

            Run(session, "DIMBREAK", new[] { dim.Handle }, "Auto");

            List<DxfLine> ext1 = Entity<DxfRotatedDimension>(document, dim.Handle)
                .DimBlock.OfType<DxfLine>()
                .Where(l =>
                    !l.IsErased && Math.Abs(l.StartPoint.X - 15.0) < 1E-6 && Math.Abs(l.EndPoint.X - 15.0) < 1E-6
                )
                .ToList();
            Assert.True(ext1.Count >= 2, "Extension line at x=15 must be broken by bulged polyline arc.");
        }

        [Fact]
        public void Row41_DimTEditLeft_RespectsDimtadZeroAndFourUnderDimtmoveTwo()
        {
            // DIMTAD=0, DIMTMOVE=2 -> text stays on the dimension line (Y=20), not lifted above it.
            CadDocument doc1 = Blank();
            DxfDimStyleTableRecord s1 = doc1.Database.DimStyleTable["Standard"];
            s1.Dimtad = 0;
            s1.Dimtmove = 2;
            s1.Dimtxt = 2.5;
            s1.Dimgap = 0.625;
            StandardCurrent(doc1.Database);
            CadCommandSession sess1 = Start(doc1, "DLI", P(0, 0), P(100, 0), P(50, 20));
            DxfRotatedDimension d1 = Assert.Single(All<DxfRotatedDimension>(doc1.ModelSpace));
            Run(sess1, "DIMTEDIT", new[] { d1.Handle }, "Left");
            Assert.Equal(20.0, Entity<DxfRotatedDimension>(doc1, d1.Handle).TextPosition.Y, 6);

            // DIMTAD=4, DIMTMOVE=2 -> text sits BELOW the dimension line (Y < 20), not above it.
            CadDocument doc2 = Blank();
            DxfDimStyleTableRecord s2 = doc2.Database.DimStyleTable["Standard"];
            s2.Dimtad = 4;
            s2.Dimtmove = 2;
            s2.Dimtxt = 2.5;
            s2.Dimgap = 0.625;
            StandardCurrent(doc2.Database);
            CadCommandSession sess2 = Start(doc2, "DLI", P(0, 0), P(100, 0), P(50, 20));
            DxfRotatedDimension d2 = Assert.Single(All<DxfRotatedDimension>(doc2.ModelSpace));
            Run(sess2, "DIMTEDIT", new[] { d2.Handle }, "Left");
            Assert.True(Entity<DxfRotatedDimension>(doc2, d2.Handle).TextPosition.Y < 20.0 - 1.0);
        }

        [Fact]
        public void Row42_DimContinue_SelectByHandleWithoutPickPoint_ContinuesFromSecondOrigin()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document, "DLI", P(10, 0), P(100, 0), P(55, 20));
            DxfRotatedDimension first = Assert.Single(All<DxfRotatedDimension>(document.ModelSpace));

            // Feed handle directly (IsPickedAt == false): must continue from second origin (100, 0), not (10, 0) closer to (0, 0).
            Run(session, "DIMCONTINUE", "Select", new[] { first.Handle }, P(150, 0), Enter, Enter);
            List<DxfRotatedDimension> dims = All<DxfRotatedDimension>(document.ModelSpace);
            Assert.Equal(2, dims.Count);
            Assert.Equal(50.0, dims[1].Measurement, 6);
        }

        [Fact]
        public void Row43_QDim_RadiusAndDiameter_AttachDimAssocWhenDimAssocIsTwo()
        {
            CadDocument document = Blank();
            document.Database.DimAssoc = 2;
            CadCommandSession session = Start(document, "CIRCLE", P(0, 0), "20");
            DxfCircle circle = Assert.Single(All<DxfCircle>(document.ModelSpace));

            Run(session, "QDIM", new[] { circle.Handle }, Enter, "Radius", P(30, 10));
            DxfRadialDimension rad = Assert.Single(All<DxfRadialDimension>(document.ModelSpace));
            Assert.NotNull(rad.DimAssoc);

            Run(session, "QDIM", new[] { circle.Handle }, Enter, "Diameter", P(-30, -10));
            DxfDiametricDimension dia = Assert.Single(All<DxfDiametricDimension>(document.ModelSpace));
            Assert.NotNull(dia.DimAssoc);
        }

        [Fact]
        public void Row44_DimDisassociate_RefusedByEditGate_ReportsZeroDisassociated()
        {
            CadDocument document = Blank();
            document.Database.DimAssoc = 2;
            CadCommandSession session = Start(document, "LINE", P(0, 0), P(50, 0), Enter);
            DxfLine line = Assert.Single(All<DxfLine>(document.ModelSpace));
            Run(session, "DLI", Enter, new[] { line.Handle }, P(25, 20));
            DxfRotatedDimension dim = Assert.Single(All<DxfRotatedDimension>(document.ModelSpace));
            Assert.NotNull(dim.DimAssoc);

            document.EditGate = new RefusePropertyGate();

            Run(session, "DIMDISASSOCIATE", new[] { dim.Handle }, Enter);
            Assert.NotNull(Entity<DxfRotatedDimension>(document, dim.Handle).DimAssoc);
            Assert.Contains("0 disassociated.", session.History);
        }

        [Fact]
        public void Row45_DimOverrideAndSetvar_DimaunitFour_IsRefusedAtPromptWithoutRollingBackOtherOverrides()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document, "DLI", P(0, 0), P(100, 0), P(50, 20));
            DxfRotatedDimension dim = Assert.Single(All<DxfRotatedDimension>(document.ModelSpace));

            Run(session, "DIMOVERRIDE", "DIMSCALE", "2", "DIMAUNIT", "4");
            Assert.Contains("Requires an integer between 0 and 3.", session.History);
            Run(session, "2", Enter, new[] { dim.Handle }, Enter);

            DxfRotatedDimension updated = Entity<DxfRotatedDimension>(document, dim.Handle);
            Assert.Equal(2.0, updated.Dimscale, 9);
            Assert.Equal(2, updated.Dimaunit);
        }

        [Fact]
        public void Row46_DimBreakManual_DegenerateArcLengthXLine2AtCenter_ProducesNoNaN()
        {
            CadDocument document = Blank();
            var block = new DxfBlockTableRecord { Name = "*D" };
            document.Database.BlockTable.Add(block);
            block.AppendEntity(new DxfLine(new GeoPoint3(0, 10, 0), new GeoPoint3(0, 20, 0)));
            var dim = new DxfArcDimension(
                new GeoPoint3(0, 0, 0),
                new GeoPoint3(10, 0, 0),
                new GeoPoint3(0, 0, 0),
                new GeoPoint3(0, -20, 0),
                string.Empty,
                null
            )
            {
                DimBlock = block,
                DimensionStyle = document.Database.DimStyleTable["Standard"],
            };
            document.ModelSpace.Block.AppendEntity(dim);

            CadCommandSession session = Start(document, "DIMBREAK", new[] { dim.Handle }, "Manual", P(0, 14), P(0, 16));
            Assert.DoesNotContain(session.History, h => h.StartsWith("*Error*", StringComparison.Ordinal));
            List<DxfLine> after = Entity<DxfArcDimension>(document, dim.Handle)
                .DimBlock.OfType<DxfLine>()
                .Where(l => !l.IsErased)
                .ToList();
            Assert.Equal(2, after.Count);
            Assert.All(after, l =>
            {
                Assert.False(double.IsNaN(l.StartPoint.X) || double.IsNaN(l.StartPoint.Y));
                Assert.False(double.IsNaN(l.EndPoint.X) || double.IsNaN(l.EndPoint.Y));
            });
        }

        [Fact]
        public void Row47_DimBreakManual_DoesNotBreakCenterlinesWhenDimcenNegative()
        {
            CadDocument document = Blank();
            DxfDimStyleTableRecord style = document.Database.DimStyleTable["Standard"];
            style.Dimcen = -2.5;
            style.Dimtofl = false;
            StandardCurrent(document.Database);
            CadCommandSession session = Start(document, "CIRCLE", P(0, 0), "50");
            DxfCircle circle = Assert.Single(All<DxfCircle>(document.ModelSpace));
            Run(session, "DIMRADIUS", new[] { circle.Handle }, P(70, 0));
            DxfRadialDimension rad = Assert.Single(All<DxfRadialDimension>(document.ModelSpace));

            int linesBefore = rad.DimBlock.OfType<DxfLine>().Count(l => !l.IsErased);
            Run(session, "DIMBREAK", new[] { rad.Handle }, "Manual", P(-30, 0), P(-20, 0));

            List<DxfLine> negXCenterLine = Entity<DxfRadialDimension>(document, rad.Handle)
                .DimBlock.OfType<DxfLine>()
                .Where(l =>
                    !l.IsErased
                    && Math.Abs(l.StartPoint.Y) < 1E-6
                    && Math.Abs(l.EndPoint.Y) < 1E-6
                    && Math.Min(l.StartPoint.X, l.EndPoint.X) < -40.0
                )
                .ToList();
            Assert.Equal(
                linesBefore,
                Entity<DxfRadialDimension>(document, rad.Handle).DimBlock.OfType<DxfLine>().Count(l => !l.IsErased)
            );
            Assert.Single(negXCenterLine);
        }

        [Fact]
        public void Row48_MakeConstraintDimension_UsesDrawingDimStylePrecisionImmediately()
        {
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "metric.dxf");
            Start(document, "LINE", P(0, 0), P(10, 0), Enter, "DCHORIZONTAL", P(0, 0), P(10, 0), P(5, 5), Enter);

            DxfDimension shown = Assert.Single(All<DxfDimension>(document.ModelSpace));
            Assert.Equal("d1=10.00", shown.DimensionText);
        }

        [Fact]
        public void Row49_ConstraintWords_UsesDimdecWhenDimadecIsMinusOne()
        {
            CadDocument document = Blank();
            DxfDimStyleTableRecord style = document.Database.DimStyleTable["Standard"];
            style.Dimdec = 2;
            style.Dimadec = -1;
            StandardCurrent(document.Database);
            Start(
                document,
                "LINE",
                P(60, 0),
                P(70, 2),
                Enter,
                "LINE",
                P(60, 0),
                P(66, 8),
                Enter,
                "DCANGULAR",
                P(65, 1),
                P(63, 4),
                P(64, 3),
                Enter
            );

            DxfDimension shown = Assert.Single(All<DxfDimension>(document.ModelSpace));
            Assert.Equal("ang1=41.82", shown.DimensionText);
        }

        [Fact]
        public void Row50_DcConvert_SkipsLockedLayerAndChecksApplyResult()
        {
            // Case 1: Associative dimension on locked layer is skipped.
            CadDocument doc1 = Blank();
            LockedLayer(doc1, "LOCKED");
            doc1.Database.DimAssoc = 2;
            CadCommandSession s1 = Start(doc1, "LINE", P(0, 0), P(50, 0), Enter);
            DxfLine l1 = Assert.Single(All<DxfLine>(doc1.ModelSpace));
            Run(s1, "DLI", Enter, new[] { l1.Handle }, P(25, 20));
            DxfRotatedDimension d1 = Assert.Single(All<DxfRotatedDimension>(doc1.ModelSpace));
            d1.Layer = "LOCKED";

            Run(s1, "DCCONVERT", new[] { d1.Handle, "DEADBEEF" }, Enter);
            Assert.Single(s1.History, h => h == "1 was on a locked layer.");
            Assert.DoesNotContain(s1.History, h => h == "2 were on a locked layer.");
            Assert.NotNull(Entity<DxfRotatedDimension>(doc1, d1.Handle).DimAssoc);
            Assert.Equal("LOCKED", Entity<DxfRotatedDimension>(doc1, d1.Handle).Layer);

            // Case 2: Refused by EditGate reports 0 converted.
            CadDocument doc2 = Blank();
            doc2.Database.DimAssoc = 2;
            CadCommandSession s2 = Start(doc2, "LINE", P(0, 0), P(50, 0), Enter);
            DxfLine l2 = Assert.Single(All<DxfLine>(doc2.ModelSpace));
            Run(s2, "DLI", Enter, new[] { l2.Handle }, P(25, 20));
            DxfRotatedDimension d2 = Assert.Single(All<DxfRotatedDimension>(doc2.ModelSpace));
            doc2.EditGate = new RefusePropertyGate();

            Run(s2, "DCCONVERT", new[] { d2.Handle }, Enter);
            Assert.Contains("0 associative dimensions converted", s2.History);
        }

        [Fact]
        public void Row51_ApplyDimensional_RollsBackConstraintAndMoveWhenDimensionCreationFails()
        {
            // Keep OBJECTS intact so ConstraintWork succeeds, while stripping DIMSTYLE entries so MakeConstraintDimension returns null.
            CadDocument seed = Blank();
            string dxf = seed.Database.ToText();
            int dimTable = dxf.IndexOf("\nDIMSTYLE\n", StringComparison.Ordinal);

            if (dimTable < 0)
            {
                dimTable = dxf.IndexOf("\r\nDIMSTYLE\r\n", StringComparison.Ordinal);
            }

            int firstRecord = dxf.IndexOf("DIMSTYLE", dimTable + 10, StringComparison.Ordinal);
            int endTab = dxf.IndexOf("ENDTAB", dimTable, StringComparison.Ordinal);
            int recStart = dxf.LastIndexOf("  0", firstRecord, StringComparison.Ordinal);
            int endStart = dxf.LastIndexOf("  0", endTab, StringComparison.Ordinal);
            string stripped = dxf.Substring(0, recStart) + dxf.Substring(endStart);
            CadDocument document = CadDocument.From(DxfDatabase.Parse(stripped), "nodimstyle.dxf");
            CadCommandSession session = Start(document, "LINE", P(0, 0), P(10, 0), Enter);

            Run(session, "DCHORIZONTAL", P(0, 0), P(10, 0), P(5, 5), "20");

            // Dimension creation failed -> line must not have moved to length 20, no orphaned constraint may remain,
            // and no redo entry may exist so REDO does nothing.
            DxfLine line = Assert.Single(All<DxfLine>(document.ModelSpace));
            Assert.Equal(10.0, line.EndPoint.X - line.StartPoint.X, 6);
            Assert.Empty(CadConstraints.Open(document, document.ModelSpace).Set.Dimensional);
            Assert.Contains("*Invalid* The dimension measures nothing.", session.History);
            Assert.False(document.CanRedo);
            Assert.False(document.Redo());
            Run(session, "REDO");
            DxfLine afterRedo = Assert.Single(All<DxfLine>(document.ModelSpace));
            Assert.Equal(10.0, afterRedo.EndPoint.X - afterRedo.StartPoint.X, 6);
            Assert.Empty(CadConstraints.Open(document, document.ModelSpace).Set.Dimensional);
        }

        [Fact]
        public void Row52_DimStyleRestore_StripsChildSuffixEvenWhenChildStyleExistsInTable()
        {
            CadDocument document = Blank();
            DxfDimStyleTableRecord parent = new DxfDimStyleTableRecord { Name = "MyParent" };
            document.Database.DimStyleTable.Add(parent);
            DxfDimStyleTableRecord child = new DxfDimStyleTableRecord { Name = "MyParent$0", Dimasz = 5.0 };
            document.Database.DimStyleTable.Add(child);
            DxfDimStyleTableRecord other = new DxfDimStyleTableRecord { Name = "OtherStyle" };
            document.Database.DimStyleTable.Add(other);

            CadCommandSession session = Start(document, "DLI", P(0, 0), P(50, 0), P(25, 20));
            DxfRotatedDimension dim = Assert.Single(All<DxfRotatedDimension>(document.ModelSpace));
            dim.DimensionStyle = child;
            document.Database.Dimstyle = "OtherStyle";

            Run(session, "-DIMSTYLE", "Restore", Enter, new[] { dim.Handle });
            Assert.Equal("MyParent", document.Database.Dimstyle);
        }
    }
}

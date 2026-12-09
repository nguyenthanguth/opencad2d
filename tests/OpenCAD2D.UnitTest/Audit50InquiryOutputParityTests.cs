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
    /// Audit 50 package in50a (rows 1, 4, 12, 15, 16): inquiry output following LUNITS, LUPREC, AUNITS, AUPREC and
    /// UNITMODE across DIST, ID, AREA, LIST, MEASUREGEOM, STATUS and MASSPROP; AutoCAD 2021 LIST format for headers,
    /// 3D LINE, LWPOLYLINE width/bulge, heavy 2D POLYLINE, SPLINE, TEXT, MTEXT, BLOCK REFERENCE with ATTRIB, VIEWPORT,
    /// RAY and XLINE; AREA Object re-ask, REGION Trimmed area and Add/Subtract Total area on exit; LIST DIMENSION
    /// horizontal/vertical/oblique/text angle tolerance; and ID, DIST and LIST ARC spacing details.
    /// </summary>
    public class Audit50InquiryOutputParityTests
    {
        private static CadCommandSession Start(CadDocument document, params object[] inputs)
        {
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            return Run(session, inputs);
        }

        private static DxfUnknownEntity RectRegion(DxfDatabase database, double x0, double y0, double x1, double y1)
        {
            var shape = DxfRegionShape.Create(
                new DxfCurve[]
                {
                    new DxfLine(new GeoPoint3(x0, y0, 0), new GeoPoint3(x1, y0, 0)),
                    new DxfLine(new GeoPoint3(x1, y0, 0), new GeoPoint3(x1, y1, 0)),
                    new DxfLine(new GeoPoint3(x1, y1, 0), new GeoPoint3(x0, y1, 0)),
                    new DxfLine(new GeoPoint3(x0, y1, 0), new GeoPoint3(x0, y0, 0)),
                },
                null,
                Tolerance.Default
            );
            DxfUnknownEntity region = DxfUnknownEntity.CreateRegion(shape, database);
            database.ModelSpace.AppendEntity(region);
            return region;
        }

        private static DxfPolyline ClosedSquare(DxfDatabase database, double size)
        {
            var poly = new DxfPolyline { Closed = true };
            poly.AddVertexAt(0, new GeoPoint2(0, 0), 0, 0, 0);
            poly.AddVertexAt(1, new GeoPoint2(size, 0), 0, 0, 0);
            poly.AddVertexAt(2, new GeoPoint2(size, size), 0, 0, 0);
            poly.AddVertexAt(3, new GeoPoint2(0, size), 0, 0, 0);
            database.ModelSpace.AppendEntity(poly);
            return poly;
        }

        // ==================== ROW 1: LUNITS / LUPREC / AUNITS / AUPREC / UNITMODE ====================

        [Fact]
        public void Row1_IdAndDistFollowArchitecturalUnitsAndUnitmode_AsAutoCad2021()
        {
            CadDocument document = Blank();
            document.Database.Lunits = 4;
            document.Database.Luprec = 4;
            document.Database.Aunits = 0;
            document.Database.Auprec = 4;
            document.Database.Unitmode = 0;

            CadCommandSession session = Start(document, "ID", "14.5,0.5");
            Assert.Equal(" X = 1'-2 1/2\"     Y = 0'-0 1/2\"     Z = 0'-0\"", session.History.Last());

            Run(session, "DIST", P(0, 0), P(14.5, 12.0));
            Assert.Contains(
                "Distance = 1'-6 13/16\",  Angle in XY Plane = 39.6107,  Angle from XY Plane = 0.0000",
                session.History
            );
            Assert.Equal("Delta X = 1'-2 1/2\",  Delta Y = 1'-0\",   Delta Z = 0'-0\"", session.History.Last());

            document.Database.Unitmode = 1;
            Run(session, "ID", "14.5,0.5");
            Assert.Equal(" X = 1'2-1/2\"     Y = 0'0-1/2\"     Z = 0'0\"", session.History.Last());

            Run(session, "DIST", P(0, 0), P(14.5, 12.0));
            Assert.Contains(
                "Distance = 1'6-13/16\",  Angle in XY Plane = 39.6107,  Angle from XY Plane = 0.0000",
                session.History
            );
            Assert.Equal("Delta X = 1'2-1/2\",  Delta Y = 1'0\",   Delta Z = 0'0\"", session.History.Last());
        }

        [Fact]
        public void Row1_DistAndMeasureGeomAngleFollowAunitsAndUnitmode_DegreeSignOnlyInAunits0()
        {
            CadDocument document = Blank();
            document.Database.Lunits = 2;
            document.Database.Luprec = 4;
            document.Database.Auprec = 4;

            var cases = new[]
            {
                (aunits: 0, unitmode: 0, distAngle: "45.0000", distFromXy: "0.0000", mgAngle: "45.0000°"),
                (aunits: 1, unitmode: 0, distAngle: "45d0'0\"", distFromXy: "0d0'0\"", mgAngle: "45d0'0\""),
                (aunits: 2, unitmode: 0, distAngle: "50.0000g", distFromXy: "0.0000g", mgAngle: "50.0000g"),
                (aunits: 3, unitmode: 0, distAngle: "0.7854r", distFromXy: "0.0000r", mgAngle: "0.7854r"),
                (aunits: 4, unitmode: 0, distAngle: "N 45d0'0\" E", distFromXy: "E", mgAngle: "N 45d0'0\" E"),
                (aunits: 4, unitmode: 1, distAngle: "N45d0'0\"E", distFromXy: "E", mgAngle: "N45d0'0\"E"),
            };

            foreach (var c in cases)
            {
                document.Database.Aunits = c.aunits;
                document.Database.Unitmode = c.unitmode;

                CadCommandSession session = Start(document, "DIST", P(0, 0), P(10, 10));
                Assert.Contains(
                    "Distance = 14.1421,  Angle in XY Plane = "
                        + c.distAngle
                        + ",  Angle from XY Plane = "
                        + c.distFromXy,
                    session.History
                );

                Run(session, "MEASUREGEOM", "Angle", Enter, P(0, 0), P(10, 0), P(10, 10), "eXit");
                Assert.Contains("Angle = " + c.mgAngle, session.History);
            }
        }

        [Fact]
        public void Row1_AreaFollowsLunitsAndLuprecAndUnitmode_ArchitecturalEngineeringScientificFractional()
        {
            CadDocument document = Blank();
            DxfPolyline sq = ClosedSquare(document.Database, 10.0);
            DxfCircle circle = new DxfCircle(new GeoPoint3(30, 0, 0), new GeoVector3(0, 0, 1), 5.0);
            document.Database.ModelSpace.AppendEntity(circle);
            document.Regen();

            // Architectural LUPREC=4, UNITMODE=0
            document.Database.Lunits = 4;
            document.Database.Luprec = 4;
            document.Database.Unitmode = 0;
            CadCommandSession session = Start(document, "AREA", "O", new[] { sq.Handle });
            Assert.Equal("Area = 100.00 square in. (0.6944 square ft.), Perimeter = 3'-4\"", session.History.Last());

            // Architectural LUPREC=2 -> 1 decimal sq in, 3 decimal sq ft
            document.Database.Luprec = 2;
            Run(session, "AREA", "O", new[] { sq.Handle });
            Assert.Equal("Area = 100.0 square in. (0.694 square ft.), Perimeter = 3'-4\"", session.History.Last());

            // Architectural LUPREC=4, UNITMODE=1
            document.Database.Luprec = 4;
            document.Database.Unitmode = 1;
            Run(session, "AREA", "O", new[] { sq.Handle });
            Assert.Equal("Area = 100.00 square in. (0.6944 square ft.), Perimeter = 3'4\"", session.History.Last());

            // Engineering LUPREC=4, UNITMODE=0
            document.Database.Lunits = 3;
            document.Database.Luprec = 4;
            document.Database.Unitmode = 0;
            Run(session, "AREA", "O", new[] { sq.Handle });
            Assert.Equal(
                "Area = 100.0000 square in. (0.694444 square ft.), Perimeter = 3'-4.0000\"",
                session.History.Last()
            );

            // Scientific LUPREC=2
            document.Database.Lunits = 1;
            document.Database.Luprec = 2;
            Run(session, "AREA", "O", new[] { sq.Handle });
            Assert.Equal("Area = 1.00E+02, Perimeter = 4.00E+01", session.History.Last());

            // Fractional LUPREC=4 on circle (Area = 78.5398 -> 78 9/16, Circumference = 31.4159 -> 31 7/16)
            document.Database.Lunits = 5;
            document.Database.Luprec = 4;
            Run(session, "AREA", "O", new[] { circle.Handle });
            Assert.Equal("Area = 78 9/16, Circumference = 31 7/16", session.History.Last());
        }

        [Fact]
        public void Row1_MeasureGeomRadiusFollowsLunitsAndUnitmode()
        {
            CadDocument document = Blank();
            var circle = new DxfCircle(new GeoPoint3(30, 0, 0), new GeoVector3(0, 0, 1), 5.0);
            document.Database.ModelSpace.AppendEntity(circle);
            document.Regen();
            document.Database.Lunits = 4;
            document.Database.Luprec = 4;
            document.Database.Unitmode = 1;

            CadCommandSession session = Start(document, "MEASUREGEOM", "Radius", new[] { circle.Handle }, "eXit");
            Assert.Contains("Radius = 0'5\"", session.History);
            Assert.Contains("Diameter = 0'10\"", session.History);
        }

        [Fact]
        public void Row1_StatusAndMasspropFollowLunitsLuprecAndUnitmode()
        {
            CadDocument document = Blank();
            DxfUnknownEntity region = RectRegion(document.Database, 0, 0, 20, 10);
            document.Database.Limmin = new GeoPoint2(0, 0);
            document.Database.Limmax = new GeoPoint2(12, 9);
            document.Regen();

            document.Database.Lunits = 4;
            document.Database.Luprec = 2;
            document.Database.Unitmode = 1;

            CadCommandSession session = Start(document, "STATUS");
            Assert.Contains("Model space limits are X:      0'0\"   Y:      0'0\"  (Off)", session.History);
            Assert.Contains("                       X:      1'0\"   Y:      0'9\"", session.History);
            Assert.Contains("Model space uses       X:      0'0\"   Y:      0'0\"", session.History);
            Assert.Contains("                       X:      1'8\"   Y:     0'10\" **Over", session.History);
            Assert.Contains("Current elevation:      0'0\"  thickness:      0'0\"", session.History);

            Run(session, "MASSPROP", new[] { region.Handle }, Enter, "N");
            Assert.Contains("Area:                    200.00 sq in", session.History);
            Assert.Contains("Perimeter:               60.00 in", session.History);
            Assert.Contains("Bounding box:         X: 0.00  --  20.00 in", session.History);
            Assert.Contains("Centroid:             X: 10.00 in", session.History);
            Assert.Contains("Moments of inertia:   X: 6666.67 sq in sq in", session.History);
            Assert.Contains("Product of inertia:  XY: -10000.00 sq in sq in", session.History);
            Assert.Contains("Radii of gyration:    X: 5.77 in", session.History);
            Assert.Contains("Principal moments (sq in sq in) and X-Y directions about centroid:", session.History);
            Assert.Contains("                      I: 1666.67 along [1.00 0.00]", session.History);

            // Decimal LUPREC=2: no inch suffixes
            document.Database.Lunits = 2;
            document.Database.Luprec = 2;
            document.Database.Unitmode = 0;
            Run(session, "MASSPROP", new[] { region.Handle }, Enter, "N");
            Assert.Contains("Area:                    200.00", session.History);
            Assert.Contains("Perimeter:               60.00", session.History);
            Assert.Contains("Principal moments and X-Y directions about centroid:", session.History);
            Assert.Contains("                      I: 1666.67 along [1.00 0.00]", session.History);
        }

        // ==================== ROW 4: LIST HEADER, 3D LINE, LWPOLYLINE, 8 ENTITY TYPES ====================

        [Fact]
        public void Row4_ListHeaderShowsColorLinetypeWhenNonByLayerAndLayoutInPaperSpace()
        {
            CadDocument document = Blank();
            var lineRed = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0))
            {
                Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 1),
                Linetype = "Continuous",
            };
            document.Database.ModelSpace.AppendEntity(lineRed);

            CadSpace paper = document.Spaces.First(s => !s.IsModel);
            var paperLine = new DxfLine(new GeoPoint3(1, 1, 0), new GeoPoint3(5, 1, 0)) { Linetype = "Continuous" };
            paper.Block.AppendEntity(paperLine);
            document.Regen();

            CadCommandSession session = Start(document, "LIST", new[] { lineRed.Handle }, Enter);
            Assert.Contains("                   Color: 1 (red)    Linetype: \"Continuous\"", session.History);

            document.CurrentSpace = paper;
            Run(session, "LIST", new[] { paperLine.Handle }, Enter);
            Assert.Contains("                            Space: Paper space", session.History);
            Assert.Contains("                           Layout: Layout1", session.History);
            Assert.Contains("                   Color: BYLAYER    Linetype: \"Continuous\"", session.History);
        }

        [Fact]
        public void Row4_ListLine3dWritesUcsLengthAnd3dLengthWithAngleFromXyPlane()
        {
            CadDocument document = Blank();
            document.Database.Auprec = 4;
            var line3d = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 20, 5));
            var vertical = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(0, 0, 10));
            document.Database.ModelSpace.AppendEntity(line3d);
            document.Database.ModelSpace.AppendEntity(vertical);
            document.Regen();

            CadCommandSession session = Start(document, "LIST", new[] { line3d.Handle }, Enter);
            Assert.Contains(
                "          In Current UCS, Length =  22.3607,  Angle in XY Plane = 63.4349",
                session.History
            );
            Assert.Contains("                  3D Length  =  22.9129,  Angle from XY Plane = 12.6044", session.History);

            Run(session, "LIST", new[] { vertical.Handle }, Enter);
            Assert.Contains("          In Current UCS, Length =   0.0000", session.History);
            Assert.Contains("                  3D Length  =  10.0000,  Angle from XY Plane = 90.0000", session.History);
        }

        [Fact]
        public void Row4_ListLwPolylineWritesConstantOrVaryingWidthsAndBulgeArcDetails()
        {
            CadDocument document = Blank();
            document.Database.Auprec = 4;

            var varied = new DxfPolyline { Closed = true };
            varied.AddVertexAt(0, new GeoPoint2(0, 20), 0.0, 1.0, 2.0);
            varied.AddVertexAt(1, new GeoPoint2(10, 20), 1.0, 2.0, 2.0);
            varied.AddVertexAt(2, new GeoPoint2(10, 30), 0.0, 0.0, 0.0);
            varied.AddVertexAt(3, new GeoPoint2(0, 30), 0.0, 0.0, 0.0);
            document.Database.ModelSpace.AppendEntity(varied);

            var constant = new DxfPolyline { Closed = false };
            constant.AddVertexAt(0, new GeoPoint2(20, 20), 0.0, 0.0, 0.0);
            constant.AddVertexAt(1, new GeoPoint2(30, 20), 0.0, 0.0, 0.0);
            constant.AddVertexAt(2, new GeoPoint2(30, 30), 0.0, 0.0, 0.0);
            document.Database.ModelSpace.AppendEntity(constant);
            document.Regen();

            CadCommandSession session = Start(document, "LIST", new[] { varied.Handle }, Enter);
            Assert.Contains("    starting width    1.0000", session.History);
            Assert.Contains("      ending width    2.0000", session.History);
            Assert.Contains("             bulge    1.0000", session.History);
            Assert.Contains("            center  X=  10.0000  Y=  25.0000  Z=   0.0000", session.History);
            Assert.Contains("            radius    5.0000", session.History);
            Assert.Contains("       start angle  270.0000", session.History);
            Assert.Contains("         end angle   90.0000", session.History);

            Run(session, "LIST", new[] { constant.Handle }, Enter);
            Assert.Contains("    Constant width    0.0000", session.History);
        }

        [Fact]
        public void Row4_ListHeavyPolyline2dWritesVerticesBulgeAndEndSequence()
        {
            CadDocument document = Blank();
            document.Database.Auprec = 4;
            var poly2d = new DxfPolyline2d(
                DxfPoly2dType.SimplePoly,
                new[] { new GeoPoint3(40, 20, 0), new GeoPoint3(50, 20, 0), new GeoPoint3(50, 30, 0) },
                0.0,
                false,
                0.5,
                1.5,
                new[] { 0.0, 1.0, 0.0 }
            );
            document.Database.ModelSpace.AppendEntity(poly2d);
            document.Regen();

            CadCommandSession session = Start(document, "LIST", new[] { poly2d.Handle }, Enter);
            Assert.Contains("                  POLYLINE  Layer: \"0\"", session.History);
            Assert.Contains("                  VERTEX    Layer: \"0\"", session.History);
            Assert.Contains("                at point, X=  40.0000  Y=  20.0000  Z=   0.0000", session.History);
            Assert.Contains("             bulge    1.0000", session.History);
            Assert.Contains("            center X=  50.0000  Y=  25.0000  Z=   0.0000", session.History);
            Assert.Contains("            radius    5.0000", session.History);
            Assert.Contains("                  END SEQUENCE  Layer: \"0\"", session.History);
        }

        [Fact]
        public void Row4_ListSplineWritesOrderPropertiesParametricRangeControlAndFitPoints()
        {
            CadDocument document = Blank();
            var spline = new DxfSpline
            {
                FitData = new DxfFitData(
                    new[] { new GeoPoint3(0, 40, 0), new GeoPoint3(5, 45, 0), new GeoPoint3(10, 40, 0) },
                    3,
                    1E-10
                ),
            };
            document.Database.ModelSpace.AppendEntity(spline);
            document.Regen();

            CadCommandSession session = Start(document, "LIST", new[] { spline.Handle }, Enter);
            Assert.Contains("                  SPLINE    Layer: \"0\"", session.History);
            Assert.Contains("                            Order: 4", session.History);
            Assert.Contains("                       Properties: Planar, Non-Rational, Non-Periodic", session.History);
            Assert.Contains(session.History, l =>
                l.TrimStart().StartsWith("Parametric Range: Start", StringComparison.Ordinal)
            );
            Assert.Contains(session.History, l =>
                l.TrimStart().StartsWith("Number of control points:", StringComparison.Ordinal)
            );
            Assert.Contains(session.History, l =>
                l.TrimStart().StartsWith("Control Points: X =", StringComparison.Ordinal)
            );
            Assert.Contains("             Number of fit points: 3", session.History);
            Assert.Contains("                        User Data: Fit Points", session.History);
        }

        [Fact]
        public void Row4_ListTextAndMTextWriteAutoCad2021Format()
        {
            CadDocument document = Blank();
            document.Database.Auprec = 4;

            var text = new DxfDBText
            {
                TextStyleName = "Standard",
                Position = new GeoPoint3(0, 60, 0),
                Height = 2.5,
                TextString = "Hello World",
                Rotation = 15.0 * Math.PI / 180.0,
                WidthFactor = 1.0,
                Oblique = 0.0,
            };
            document.Database.ModelSpace.AppendEntity(text);

            var mtext = new DxfMText
            {
                TextStyleName = "Standard",
                Location = new GeoPoint3(20, 60, 0),
                Width = 30.0,
                TextHeight = 2.5,
                Rotation = 0.0,
                Attachment = DxfAttachmentPoint.TopLeft,
                FlowDirection = DxfFlowDirection.ByStyle,
                LineSpacingStyle = DxfLineSpacingStyle.AtLeast,
                LineSpacingFactor = 1.0,
                Contents = @"Line1\PLine2",
            };
            document.Database.ModelSpace.AppendEntity(mtext);
            document.Regen();

            CadCommandSession session = Start(document, "LIST", new[] { text.Handle }, Enter);
            Assert.Contains("             Style = \"Standard\"", session.History);
            Assert.Contains("        Annotative: No", session.History);
            Assert.Contains(session.History, l => l.StartsWith("             Font file = ", StringComparison.Ordinal));
            Assert.Contains("             start point, X=   0.0000  Y=  60.0000  Z=   0.0000", session.History);
            Assert.Contains("            height    2.5000", session.History);
            Assert.Contains("              text Hello World", session.History);
            Assert.Contains("          rotation angle 15.0000", session.History);
            Assert.Contains("             width scale factor    1.0000", session.History);
            Assert.Contains("         obliquing angle 0.0000", session.History);
            Assert.Contains("        generation normal", session.History);

            Run(session, "LIST", new[] { mtext.Handle }, Enter);
            Assert.Contains("Location:        X=  20.0000  Y=  60.0000  Z=   0.0000", session.History);
            Assert.Contains("Width:             30.0000", session.History);
            Assert.Contains("Normal:          X=   0.0000  Y=   0.0000  Z=   1.0000", session.History);
            Assert.Contains("Rotation:           0.0000", session.History);
            Assert.Contains("Text height:        2.5000", session.History);
            Assert.Contains("Line spacing:    Multiple (1x =    4.1667)", session.History);
            Assert.Contains("Attachment:      TopLeft", session.History);
            Assert.Contains("Flow direction:  ByStyle", session.History);
            Assert.Contains(@"Contents:        Line1\PLine2", session.History);
        }

        [Fact]
        public void Row4_ListBlockReferenceWithAttributeWritesBlockDetailsAttributesAndEndSequence()
        {
            CadDocument document = Blank();
            document.Database.Auprec = 4;
            document.Database.Insunits = DxfUnits.Millimeters;

            var block = new DxfBlockTableRecord
            {
                Name = "MYBLK2",
                Units = DxfUnits.Millimeters,
                Explodable = true,
                BlockScaling = DxfBlockScaling.Any,
            };
            document.Database.BlockTable.Add(block);
            block.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(5, 0, 0)));

            var reference = new DxfBlockReference(new GeoPoint3(40, 100, 0), block)
            {
                ScaleFactors = new GeoVector3(2.0, 3.0, 2.0),
                Rotation = 30.0 * Math.PI / 180.0,
            };
            document.Database.ModelSpace.AppendEntity(reference);
            var attribute = new DxfAttributeReference
            {
                Tag = "TAG1",
                TextString = "Val1",
                Position = new GeoPoint3(40, 100, 0),
                Height = 6.0,
                Rotation = 30.0 * Math.PI / 180.0,
                WidthFactor = 0.6667,
                TextStyleName = "Standard",
            };
            reference.AttributeCollection.AppendAttribute(attribute);
            document.Regen();

            CadCommandSession session = Start(document, "LIST", new[] { reference.Handle }, Enter);
            Assert.Contains("       Block Name: \"MYBLK2\"", session.History);
            Assert.Contains("                at point, X=  40.0000  Y= 100.0000  Z=   0.0000", session.History);
            Assert.Contains("   X scale factor:    2.0000", session.History);
            Assert.Contains("   Y scale factor:    3.0000", session.History);
            Assert.Contains("   rotation angle: 30.0000", session.History);
            Assert.Contains("   Z scale factor:    2.0000", session.History);
            Assert.Contains("         InsUnits: Millimeters", session.History);
            Assert.Contains("  Unit conversion:    1.0000", session.History);
            Assert.Contains("  Scale uniformly: No", session.History);
            Assert.Contains("  Allow exploding: Yes", session.History);
            Assert.Contains("                  ATTRIBUTE  Layer: \"0\"", session.History);
            Assert.Contains("             value Val1", session.History);
            Assert.Contains("               tag TAG1", session.History);
            Assert.Contains("             flags normal", session.History);
            Assert.Contains("                  END SEQUENCE  Layer: \"0\"", session.History);
        }

        [Fact]
        public void Row4_ListViewportRayAndXlineWriteAutoCad2021Format()
        {
            CadDocument document = Blank();
            document.Database.Auprec = 4;

            var ray = new DxfRay { BasePoint = new GeoPoint3(0, 130, 0), UnitDir = new GeoVector3(1, 0, 0) };
            var xline = new DxfXline
            {
                BasePoint = new GeoPoint3(0, 140, 0),
                UnitDir = new GeoVector3(2, 1, 0).Normalize(),
            };
            document.Database.ModelSpace.AppendEntity(ray);
            document.Database.ModelSpace.AppendEntity(xline);

            CadSpace paper = document.Spaces.First(s => !s.IsModel);
            var viewport = new DxfViewport
            {
                CenterPoint = new GeoPoint3(3, 2.5, 0),
                Width = 4.0,
                Height = 3.0,
                CustomScale = 1.0,
                On = true,
                Locked = true,
            };
            paper.Block.AppendEntity(viewport);
            document.Regen();

            CadCommandSession session = Start(document, "LIST", new[] { ray.Handle, xline.Handle }, Enter);
            Assert.Contains("                   base point, X=   0.0000  Y= 130.0000  Z=   0.0000", session.History);
            Assert.Contains(
                "                   unit direction, X=   1.0000  Y=   0.0000  Z=   0.0000",
                session.History
            );
            Assert.Contains("                   angle in XY plane =    0.0000", session.History);
            Assert.Contains(
                "                   unit direction, X=   0.8944  Y=   0.4472  Z=   0.0000",
                session.History
            );
            Assert.Contains("                   angle in XY plane =   26.5651", session.History);

            document.CurrentSpace = paper;
            Run(session, "LIST", new[] { viewport.Handle }, Enter);
            Assert.Contains("                  VIEWPORT  Layer: \"0\"", session.History);
            Assert.Contains("                           Layout: Layout1", session.History);
            Assert.Contains("                            Visual Style: 2D Wireframe", session.History);
            Assert.Contains("                            Status: On and Active", session.History);
            Assert.Contains("                            Scale relative to Paper space:    1.0000xp", session.History);
            Assert.Contains("                            Annotation Scale: 1:1", session.History);
            Assert.Contains("                            View lock is on", session.History);
            Assert.Contains("            center point, X=   3.0000  Y=   2.5000  Z=   0.0000", session.History);
            Assert.Contains("             width    4.0000", session.History);
            Assert.Contains("            height    3.0000", session.History);
        }

        // ==================== ROW 12: AREA OBJECT RE-ASK, REGION TRIMMED AREA, ADD/SUB TOTAL EXIT ====================

        [Fact]
        public void Row12_AreaObjectReasksOnLineWithoutPeriod_RegionShowsTrimmedArea_AddSubtractPrintsTotalOnExit()
        {
            CadDocument document = Blank();
            var line = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0));
            document.Database.ModelSpace.AppendEntity(line);
            DxfUnknownEntity region = RectRegion(document.Database, 0, 0, 20, 10);
            DxfPolyline sq = ClosedSquare(document.Database, 10.0);
            document.Regen();

            // (a) Selecting a LINE in AREA Object writes no period and re-asks Select objects:
            CadCommandSession session = Start(document, "AREA", "O", new[] { line.Handle });
            Assert.Equal("Selected object does not have an area", session.History.Last());
            Assert.True(session.IsRunning);
            Assert.Equal("Select objects:", session.PromptText);

            // Selecting a REGION next finishes and prints Trimmed area = 0.0000 , Perimeter = ...
            Run(session, (object)new[] { region.Handle });
            Assert.Equal("Area = 200.0000, Trimmed area = 0.0000 , Perimeter = 60.0000", session.History.Last());
            Assert.False(session.IsRunning);

            // (c) Subtract mode prints Total area again on Enter exit
            Run(session, "AREA", "S", "O", new[] { sq.Handle }, Enter, Enter);
            Assert.Equal("Total area = -100.0000", session.History.Last());
            Assert.False(session.IsRunning);

            // Empty Add exit prints nothing
            int before = session.History.Count;
            Run(session, "AREA", "A", Enter);
            Assert.DoesNotContain(session.History.Skip(before), l =>
                l.StartsWith("Total area =", StringComparison.Ordinal)
            );
        }

        // ==================== ROW 15: LIST DIMENSION ANGLE TOLERANCE ====================

        [Fact]
        public void Row15_ListDimensionUsesRealAngleToleranceForRotatedObliqueAndTextAngle()
        {
            CadDocument document = Blank();
            document.Database.Auprec = 4;

            var dim = new DxfRotatedDimension(
                0.8 * Math.PI / 180.0,
                new GeoPoint3(0, 0, 0),
                new GeoPoint3(10, 0, 0),
                new GeoPoint3(5, 5, 0),
                string.Empty,
                null
            )
            {
                Oblique = 0.8 * Math.PI / 180.0,
                TextRotation = 0.8 * Math.PI / 180.0,
            };
            var picture = new DxfBlockTableRecord { Name = "*D" };
            document.Database.BlockTable.Add(picture);
            dim.DimBlock = picture;
            document.Database.ModelSpace.AppendEntity(dim);
            document.Regen();

            CadCommandSession session = Start(document, "LIST", new[] { dim.Handle }, Enter);
            Assert.Contains("type: rotated", session.History);
            Assert.Contains(" rotation: 0.8000", session.History);
            Assert.Contains("obliquing angle: 0.8000", session.History);
            Assert.Contains("text angle: 0.8000", session.History);
        }

        // ==================== ROW 16: SPACING DETAILS ====================

        [Fact]
        public void Row16_IdDistAndListArcHaveAutoCad2021Spacing()
        {
            CadDocument document = Blank();
            var arc = new DxfArc(new GeoPoint3(0, 0, 0), 10.0, 0.0, Math.PI / 2.0);
            document.Database.ModelSpace.AppendEntity(arc);
            document.Regen();

            CadCommandSession session = Start(document, "ID", "10.5,20.25");
            Assert.Equal(" X = 10.5000     Y = 20.2500     Z = 0.0000", session.History.Last());

            Run(session, "DIST", P(5, 5), P(15, 15));
            Assert.Equal("Delta X = 10.0000,  Delta Y = 10.0000,   Delta Z = 0.0000", session.History.Last());

            Run(session, "LIST", new[] { arc.Handle }, Enter);
            Assert.Contains("            length   15.7080", session.History);
        }

        // ==================== ROUND 2 REVIEW FIXES ====================

        [Fact]
        public void Round2_ListClosedSpline_WritesAreaAndCircumferenceLines()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(
                document,
                "SPLINE",
                P(0, 20),
                P(10, 20),
                P(10, 30),
                P(0, 30),
                "Close",
                Enter
            );
            DxfSpline spline = Assert.Single(All<DxfSpline>(document.ModelSpace));
            Assert.True(spline.Closed);

            Run(session, "LIST", new[] { spline.Handle }, Enter);
            List<string> lines = session.History.ToList();
            // LIST is right for the curve OpenCAD2D draws: 152.5 is AutoCAD 2021's area of the periodic spline through
            // these four points. AutoCAD's own SPLINE fit-mode Close builds another curve and prints 151.8783 / 43.7485;
            // that SPLINE Close difference is tracked in PROGRESS.md, not here.
            int areaIndex = lines.IndexOf("                             Area: 152.5000");
            int circumferenceIndex = lines.IndexOf("                    Circumference: 43.8086");
            Assert.True(areaIndex >= 0, "Expected Area line for closed planar spline.");
            Assert.True(circumferenceIndex > areaIndex, "Expected Circumference line immediately after Area.");
        }

        [Fact]
        public void Round2_ListEndSequence_WritesSeqEndHandleForSessionCreatedHeavyPolylineAndInsertWithAttributes()
        {
            CadDocument document = Blank();

            // Heavy 2D POLYLINE created by commands in the session (PLINE -> PEDIT Fit)
            CadCommandSession session = Start(document, "PLINE", P(0, 0), P(10, 0), P(10, 10), Enter);
            string plHandle = Assert.Single(All<DxfPolyline>(document.ModelSpace)).Handle;
            Run(session, "PEDIT", new[] { plHandle }, "Fit", Enter);
            DxfPolyline2d heavy = Assert.Single(All<DxfPolyline2d>(document.ModelSpace));

            Run(session, "LIST", new[] { heavy.Handle }, Enter);
            List<string> plLines = session.History.ToList();
            int plSeqIdx = plLines.FindLastIndex(l => l.Contains("END SEQUENCE"));
            Assert.True(plSeqIdx >= 0, "Expected END SEQUENCE for heavy 2D POLYLINE.");
            string plSeqHandleLine = plLines
                .Skip(plSeqIdx + 1)
                .FirstOrDefault(l => l.TrimStart().StartsWith("Handle = ", StringComparison.Ordinal));
            Assert.NotNull(plSeqHandleLine);
            string plSeqHandle = plSeqHandleLine.Trim().Substring("Handle = ".Length);
            Assert.False(string.IsNullOrWhiteSpace(plSeqHandle));
            Assert.NotEqual(heavy.Handle.ToLowerInvariant(), plSeqHandle);

            // INSERT with attributes created by commands in the session (-ATTDEF -> -BLOCK -> -INSERT)
            Run(session, "-ATTDEF", Enter, "TAG_R2", "Prompt_R2", "Def_R2", P(0, 0), "2.5", "0");
            string attDefHandle = Assert.Single(All<DxfAttributeDefinition>(document.ModelSpace)).Handle;
            Run(session, "-BLOCK", "BLK_R2", P(0, 0), new[] { attDefHandle }, Enter);
            Run(session, "-INSERT", "BLK_R2", P(20, 20), "1", "1", "0", "Val_R2");
            DxfBlockReference insert = Assert.Single(All<DxfBlockReference>(document.ModelSpace));

            Run(session, "LIST", new[] { insert.Handle }, Enter);
            List<string> insLines = session.History.ToList();
            int insSeqIdx = insLines.FindLastIndex(l => l.Contains("END SEQUENCE"));
            Assert.True(insSeqIdx >= 0, "Expected END SEQUENCE for INSERT with attributes.");
            string insSeqHandleLine = insLines
                .Skip(insSeqIdx + 1)
                .FirstOrDefault(l => l.TrimStart().StartsWith("Handle = ", StringComparison.Ordinal));
            Assert.NotNull(insSeqHandleLine);
            string insSeqHandle = insSeqHandleLine.Trim().Substring("Handle = ".Length);
            Assert.False(string.IsNullOrWhiteSpace(insSeqHandle));
            Assert.NotEqual(insert.Handle.ToLowerInvariant(), insSeqHandle);
        }

        [Fact]
        public void Round2_ListMTextFlowDirectionAndAttachment_WriteAutoCad2021Words()
        {
            CadDocument document = Blank();
            var cases = new[]
            {
                (DxfFlowDirection.LeftToRight, DxfAttachmentPoint.TopLeft, "LtoR", "TopLeft"),
                (DxfFlowDirection.RightToLeft, DxfAttachmentPoint.MiddleCenter, "RtoL", "MiddleCenter"),
                (DxfFlowDirection.TopToBottom, DxfAttachmentPoint.BottomRight, "TtoB", "BottomRight"),
                (DxfFlowDirection.BottomToTop, DxfAttachmentPoint.TopRight, "BtoT", "TopRight"),
                (DxfFlowDirection.ByStyle, DxfAttachmentPoint.BottomLeft, "ByStyle", "BottomLeft"),
                (DxfFlowDirection.NotSet, DxfAttachmentPoint.TopCenter, "ByStyle", "TopCenter"),
            };

            foreach (var item in cases)
            {
                var mtext = new DxfMText
                {
                    Location = new GeoPoint3(0, 0, 0),
                    TextHeight = 2.5,
                    Width = 20.0,
                    FlowDirection = item.Item1,
                    Attachment = item.Item2,
                    Contents = "Test",
                };
                document.Database.ModelSpace.AppendEntity(mtext);
                document.Regen();

                CadCommandSession session = Start(document, "LIST", new[] { mtext.Handle }, Enter);
                Assert.Contains("Attachment:      " + item.Item4, session.History);
                Assert.Contains("Flow direction:  " + item.Item3, session.History);
                Assert.DoesNotContain(session.History, l => l.Contains("NotSet"));
            }
        }

        [Fact]
        public void Round2_ListAndCommandLengthDefault_HonourUnitmodeThroughOneFormatter()
        {
            CadDocument document = Blank();
            document.Database.Lunits = 4;
            document.Database.Luprec = 4;
            document.Database.Unitmode = 1;

            var line = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(14.5, 0, 0));
            document.Database.ModelSpace.AppendEntity(line);
            document.Regen();

            // LIST honours UNITMODE=1 (verified in AutoCAD 2021 03-probe:179-240)
            CadCommandSession session = Start(document, "LIST", new[] { line.Handle }, Enter);
            Assert.Contains("                to point, X= 1'2-1/2\"  Y=     0'0\"  Z=     0'0\"", session.History);

            // SCALE Reference prompt uses CadCommands.Length(c, ...) and shares the same UNITMODE-aware formatter
            Run(session, "SCALE", new[] { line.Handle }, Enter, P(0, 0), "Reference");
            Assert.Equal("Specify reference length <0'1\">:", session.PromptText);
            Run(session, Esc);
        }
    }
}

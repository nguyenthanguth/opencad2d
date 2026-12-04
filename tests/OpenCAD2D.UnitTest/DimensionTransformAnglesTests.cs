using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// EXPLODE (mirrored, rotated and non-uniform inserts), MIRROR, ROTATE and SCALE of a dimension with an explicit
    /// text rotation (group 53) and horizontal direction (group 51), compared against AutoCAD 2021 (measured with
    /// headless accoreconsole).
    /// </summary>
    public class DimensionTransformAnglesTests
    {
        private const double Degree = Math.PI / 180.0;
        private static readonly Tolerance Tol = new Tolerance(1E-3, 1E-3);

        private static void NearVector(GeoVector3 expected, GeoVector3 actual) =>
            Assert.True(expected.IsEqualTo(actual, Tol), "expected " + expected + ", got " + actual);

        private static CadDocument LinearWithTextRotation(
            double textRotationDeg,
            double horizontalRotationDeg,
            out string dimHandle,
            double rotationDeg = 0.0
        )
        {
            CadDocument doc = Blank();
            doc.ApplyEdit("dimtad", null, s =>
            {
                s.Database.Dimtad = 0;
                s.Database.DimStyleTable["Standard"].Dimtad = 0;
            });
            CadCommandSession session = Session(doc);

            if (rotationDeg != 0.0)
            {
                double rad = rotationDeg * Degree;
                GeoPoint2 p2 = P(100.0 * Math.Cos(rad), 100.0 * Math.Sin(rad));
                GeoPoint2 loc = P(
                    50.0 * Math.Cos(rad) - 20.0 * Math.Sin(rad),
                    50.0 * Math.Sin(rad) + 20.0 * Math.Cos(rad)
                );
                Run(
                    session,
                    "DIMLINEAR",
                    P(0, 0),
                    p2,
                    "R",
                    rotationDeg.ToString("R", System.Globalization.CultureInfo.InvariantCulture),
                    loc
                );
            }
            else
            {
                Run(session, "DIMLINEAR", P(0, 0), P(100, 0), P(50, 20));
            }

            DxfRotatedDimension created = All<DxfRotatedDimension>(doc.ModelSpace).Single();
            dimHandle = created.Handle;

            if (horizontalRotationDeg != 0.0)
            {
                doc.ApplyEdit("horiz", null, s =>
                {
                    var dim = (DxfRotatedDimension)s.Document.FindEntity(created.Handle);
                    dim.HorizontalRotation = horizontalRotationDeg * Degree;
                    dim.TextRotation = textRotationDeg * Degree;
                    CadCommands.RedrawDimensions(s.Database, new List<DxfDimension> { dim });
                });
            }
            else if (textRotationDeg != 0.0)
            {
                Run(
                    session,
                    "DIMTEDIT",
                    new[] { dimHandle },
                    "A",
                    textRotationDeg.ToString("R", System.Globalization.CultureInfo.InvariantCulture)
                );
            }

            return doc;
        }

        private static DxfRotatedDimension ExplodeBlockWithTextRotation(
            double sx,
            double sy,
            double rotDeg,
            double textRotationDeg = 25.0,
            double horizontalRotationDeg = 0.0,
            double? sz = null
        )
        {
            CadDocument doc = LinearWithTextRotation(textRotationDeg, horizontalRotationDeg, out string dimHandle);
            CadCommandSession session = Session(doc);
            Run(session, "-BLOCK", "BTR", P(0, 0), new[] { dimHandle }, Enter);

            DxfBlockTableRecord block = doc.Database.BlockTable["BTR"];
            var insert = new DxfBlockReference(new GeoPoint3(200.0, 50.0, 0.0), block)
            {
                ScaleFactors = new GeoVector3(sx, sy, sz ?? Math.Abs(sx)),
                Rotation = rotDeg * Degree,
            };
            doc.ApplyEdit("insert", null, s => s.Append(doc.ModelSpace, insert));

            Run(session, "EXPLODE", new[] { insert.Handle }, Enter);
            return Assert.Single(All<DxfRotatedDimension>(doc.ModelSpace));
        }

        private static double MTextRotationDegrees(DxfDimension dimension)
        {
            DxfMText words = Assert.Single(dimension.DimBlock.OfType<DxfMText>());
            return words.Rotation / Degree;
        }

        [Theory]
        [InlineData(-1.0, 1.0, 0.0)]
        [InlineData(-1.0, 1.0, 30.0)]
        [InlineData(1.0, -1.0, 0.0)]
        [InlineData(1.0, 1.0, 30.0)]
        public void ExplodeOfUniformMirroredAndRotatedInserts_WithTextRotation_KeepsTextRotationAndZeroHorizontalDirection(
            double sx,
            double sy,
            double rotDeg
        )
        {
            // AutoCAD 2021 (BTR, CTR1, CTR2, CTR3): 53 stays 25 degrees, 51 stays 0, normal is (0, 0, 1), and the
            // redrawn picture's MTEXT reads at 25 degrees.
            DxfRotatedDimension exploded = ExplodeBlockWithTextRotation(sx, sy, rotDeg);

            NearVector(new GeoVector3(0.0, 0.0, 1.0), exploded.Normal);
            Assert.Equal(25.0 * Degree, exploded.TextRotation, 6);
            Assert.Equal(0.0, exploded.HorizontalRotation, 6);
            Assert.Equal(25.0, MTextRotationDegrees(exploded), 4);
        }

        [Theory]
        [InlineData(1.0, 1.0, 0.0)]
        [InlineData(1.0, 1.0, 30.0)]
        [InlineData(-1.0, 1.0, 0.0)]
        [InlineData(-1.0, 1.0, 30.0)]
        public void ExplodeOfUniformInserts_WithExistingHorizontalDirection_Resets51ToZeroAndDrawsAtTextRotation(
            double sx,
            double sy,
            double rotDeg
        )
        {
            // AutoCAD 2021 (B_UCS20_EXPL_1_1_0, _1_1_30, _M1_1_0, _M1_1_30): a uniform EXPLODE resets 51 from 340
            // degrees to 0, keeps 53 = 25 degrees, and draws the MTEXT at 25 degrees.
            DxfRotatedDimension exploded = ExplodeBlockWithTextRotation(
                sx,
                sy,
                rotDeg,
                textRotationDeg: 25.0,
                horizontalRotationDeg: 340.0
            );

            NearVector(new GeoVector3(0.0, 0.0, 1.0), exploded.Normal);
            Assert.Equal(25.0 * Degree, exploded.TextRotation, 6);
            Assert.Equal(0.0, exploded.HorizontalRotation, 6);
            Assert.Equal(25.0, MTextRotationDegrees(exploded), 4);
        }

        [Theory]
        [InlineData(-1.0, 2.0, 30.0, 210.0, 150.0, 235.0, 100.0)]
        [InlineData(-2.0, 1.0, 0.0, 180.0, 180.0, 205.0, 200.0)]
        [InlineData(2.0, 1.0, 30.0, 30.0, 330.0, 55.0, 200.0)]
        [InlineData(1.0, 2.0, 30.0, 30.0, 330.0, 55.0, 100.0)]
        [InlineData(1.0, -2.0, 30.0, 30.0, 330.0, 55.0, 100.0)]
        [InlineData(-1.0, -2.0, 30.0, 210.0, 150.0, 235.0, 100.0)]
        public void ExplodeOfNonUniformInserts_WritesHorizontalDirectionAndKeepsTextRotationAsAutoCad(
            double sx,
            double sy,
            double rotDeg,
            double expected50Deg,
            double expected51Deg,
            double expectedMTextDeg,
            double expectedMeasurement
        )
        {
            // AutoCAD 2021 (BNU1, BNU2, BNM2, C_M1_2_30_TR25, C_2_1_30_TR25, C_1_2_30, C_1_M2_30, C_M1_M2_30):
            // 51 = 150 for (-1,2,R30), 180 for (-2,1), 330 for (2,1,R30), 53 stays 25 degrees, and MTEXT reads at 53 - 51.
            DxfRotatedDimension exploded = ExplodeBlockWithTextRotation(sx, sy, rotDeg);

            NearVector(new GeoVector3(0.0, 0.0, 1.0), exploded.Normal);
            Assert.Equal(expected50Deg * Degree, exploded.Rotation, 5);
            Assert.Equal(expected51Deg * Degree, exploded.HorizontalRotation, 5);
            Assert.Equal(25.0 * Degree, exploded.TextRotation, 6);
            Assert.Equal(expectedMTextDeg, MTextRotationDegrees(exploded), 4);
            Assert.Equal(expectedMeasurement, exploded.Measurement, 5);
        }

        [Theory]
        [InlineData(2.0, 1.0, 30.0, 319.6859, 65.3141)]
        [InlineData(-1.0, 2.0, 30.0, 186.0524, 198.9476)]
        public void ExplodeOfNonUniformInserts_WithExistingHorizontalDirection_DrawsMTextAt53Minus51AsAutoCad(
            double sx,
            double sy,
            double rotDeg,
            double expected51Deg,
            double expectedMTextDeg
        )
        {
            // AutoCAD 2021 (B_UCS20_EXPL_2_1_30, B_UCS20_EXPL_M1_2_30): source block has 51 = 340 and 53 = 25;
            // (2,1,R30) writes 51 = 319.6859 and MTEXT 65.3141; (-1,2,R30) writes 51 = 186.0524 and MTEXT 198.9476.
            DxfRotatedDimension exploded = ExplodeBlockWithTextRotation(
                sx,
                sy,
                rotDeg,
                textRotationDeg: 25.0,
                horizontalRotationDeg: 340.0
            );

            NearVector(new GeoVector3(0.0, 0.0, 1.0), exploded.Normal);
            Assert.Equal(25.0 * Degree, exploded.TextRotation, 6);
            Assert.Equal(expected51Deg, exploded.HorizontalRotation / Degree, 3);
            Assert.Equal(expectedMTextDeg, MTextRotationDegrees(exploded), 3);
        }

        [Fact]
        public void ExplodeOfMirroredOrdinateDimension_WithTextRotation_DrawsMTextAt53Minus51AsAutoCad()
        {
            // AutoCAD 2021 (D_ORD_EXPL_M1_1_0): DIMORDINATE with 53 = 25 in a block, inserted at (-1, 1, R0) and
            // exploded, gives 51 = 180, 53 = 25, and MTEXT 205 degrees.
            CadDocument doc = Blank();
            CadCommandSession session = Session(doc);
            Run(session, "DIMORDINATE", P(50, 0), P(50, 30));
            DxfOrdinateDimension created = All<DxfOrdinateDimension>(doc.ModelSpace).Single();
            Run(session, "DIMTEDIT", new[] { created.Handle }, "A", "25");
            Run(session, "-BLOCK", "BORD", P(0, 0), new[] { created.Handle }, Enter);

            DxfBlockTableRecord block = doc.Database.BlockTable["BORD"];
            var insert = new DxfBlockReference(new GeoPoint3(200.0, 50.0, 0.0), block)
            {
                ScaleFactors = new GeoVector3(-1.0, 1.0, 1.0),
                Rotation = 0.0,
            };
            doc.ApplyEdit("insert", null, s => s.Append(doc.ModelSpace, insert));

            Run(session, "EXPLODE", new[] { insert.Handle }, Enter);

            DxfOrdinateDimension exploded = Assert.Single(All<DxfOrdinateDimension>(doc.ModelSpace));
            NearVector(new GeoVector3(0.0, 0.0, 1.0), exploded.Normal);
            Assert.Equal(25.0 * Degree, exploded.TextRotation, 6);
            Assert.Equal(180.0 * Degree, exploded.HorizontalRotation, 5);
            Assert.Equal(205.0, MTextRotationDegrees(exploded), 4);
        }

        [Fact]
        public void RedrawOfADimensionWithExistingHorizontalDirectionAndTextRotation_DrawsMTextAt53Minus51AsAutoCad()
        {
            // AutoCAD 2021 (P1_UCS20_ORIG): 51 = 340 and 53 = 25 draw MTEXT at 45 degrees.
            CadDocument doc = LinearWithTextRotation(25.0, 340.0, out string handle);
            DxfRotatedDimension dimension = (DxfRotatedDimension)doc.FindEntity(handle);

            Assert.Equal(25.0 * Degree, dimension.TextRotation, 6);
            Assert.Equal(340.0 * Degree, dimension.HorizontalRotation, 6);
            Assert.Equal(45.0, MTextRotationDegrees(dimension), 4);
        }

        [Theory]
        [InlineData(false, 200.0, 0.0, 200.0, 100.0, 180.0)]
        [InlineData(false, 0.0, 100.0, 100.0, 100.0, 0.0)]
        [InlineData(false, 0.0, 0.0, 100.0, 100.0, 90.0)]
        [InlineData(true, 200.0, 0.0, 200.0, 100.0, 180.0)]
        [InlineData(true, 0.0, 100.0, 100.0, 100.0, 0.0)]
        [InlineData(true, 0.0, 0.0, 100.0, 100.0, 90.0)]
        public void MirrorOfADimensionWithTextRotation_KeepsTextRotationAndZeroHorizontalDirection(
            bool mirrtext,
            double x1,
            double y1,
            double x2,
            double y2,
            double expected50Deg
        )
        {
            // AutoCAD 2021 (A_MIRR0_X/Y/DIAG, A_MIRR1_X/Y/DIAG): 53 stays 25 deg and 51 stays 0 under MIRRTEXT 0 and 1.
            CadDocument doc = LinearWithTextRotation(25.0, 0.0, out string source);
            doc.Database.Mirrtext = mirrtext;
            CadCommandSession session = Session(doc);

            Run(session, "MIRROR", new[] { source }, Enter, P(x1, y1), P(x2, y2), "Y");

            DxfRotatedDimension mirrored = Assert.Single(All<DxfRotatedDimension>(doc.ModelSpace));
            NearVector(new GeoVector3(0.0, 0.0, 1.0), mirrored.Normal);
            Assert.Equal(expected50Deg * Degree, mirrored.Rotation, 5);
            Assert.Equal(25.0 * Degree, mirrored.TextRotation, 6);
            Assert.Equal(0.0, mirrored.HorizontalRotation, 6);
            Assert.Equal(25.0, MTextRotationDegrees(mirrored), 4);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void MirrorOfADimensionWithExistingHorizontalDirection_KeepsBoth53And51AsAutoCad(bool mirrtext)
        {
            // AutoCAD 2021 (P1_UCS20_DIRECT_MIRR0_X, P1_UCS20_DIRECT_MIRR1_X): 51 = 340 deg, 53 = 25 deg, MTEXT = 45 deg.
            CadDocument doc = LinearWithTextRotation(25.0, 340.0, out string source);
            doc.Database.Mirrtext = mirrtext;
            CadCommandSession session = Session(doc);

            Run(session, "MIRROR", new[] { source }, Enter, P(200, 0), P(200, 100), "Y");

            DxfRotatedDimension mirrored = Assert.Single(All<DxfRotatedDimension>(doc.ModelSpace));
            NearVector(new GeoVector3(0.0, 0.0, 1.0), mirrored.Normal);
            Assert.Equal(25.0 * Degree, mirrored.TextRotation, 6);
            Assert.Equal(340.0 * Degree, mirrored.HorizontalRotation, 6);
            Assert.Equal(45.0, MTextRotationDegrees(mirrored), 4);
        }

        [Theory]
        [InlineData(30.0, 0.0, 30.0, 25.0)]
        [InlineData(-30.0, 0.0, -30.0, 25.0)]
        [InlineData(30.0, 340.0, 30.0, 45.0)]
        public void RotateOfADimensionWithTextRotation_KeepsTextRotationAndHorizontalDirectionAsAutoCad(
            double turnDeg,
            double horizontalDeg,
            double expected50Deg,
            double expectedMTextDeg
        )
        {
            // AutoCAD 2021 (A_ROT_30, A_ROT_M30, P1_UCS20_DIRECT_ROT30): 53 stays 25 deg, 51 stays unchanged,
            // and the redrawn picture's MTEXT reads at 53 - 51 (25 deg for 51 = 0, 45 deg for 51 = 340).
            CadDocument doc = LinearWithTextRotation(25.0, horizontalDeg, out string source);
            CadCommandSession session = Session(doc);

            Run(
                session,
                "ROTATE",
                new[] { source },
                Enter,
                P(0, 0),
                turnDeg.ToString("R", System.Globalization.CultureInfo.InvariantCulture)
            );

            DxfRotatedDimension rotated = Assert.Single(All<DxfRotatedDimension>(doc.ModelSpace));
            Assert.Equal(expected50Deg * Degree, rotated.Rotation, 5);
            Assert.Equal(25.0 * Degree, rotated.TextRotation, 6);
            Assert.Equal(horizontalDeg * Degree, rotated.HorizontalRotation, 6);
            Assert.Equal(expectedMTextDeg, MTextRotationDegrees(rotated), 4);
        }

        [Theory]
        [InlineData(0.0, 25.0)]
        [InlineData(340.0, 45.0)]
        public void RotateCopyOfADimensionWithTextRotation_RedrawsCopyAt53Minus51AsAutoCad(
            double horizontalDeg,
            double expectedMTextDeg
        )
        {
            // ROTATE with Copy takes the copy branch of CadEdits.Transform and must redraw the turned copy too.
            CadDocument doc = LinearWithTextRotation(25.0, horizontalDeg, out string source);
            CadCommandSession session = Session(doc);

            Run(session, "ROTATE", new[] { source }, Enter, P(0, 0), "C", "30");

            DxfRotatedDimension[] dims = All<DxfRotatedDimension>(doc.ModelSpace).ToArray();
            Assert.Equal(2, dims.Length);
            DxfRotatedDimension original = Assert.Single(dims, d => d.Handle == source);
            DxfRotatedDimension copy = Assert.Single(dims, d => d.Handle != source);

            Assert.Equal(0.0, original.Rotation, 5);
            Assert.Equal(expectedMTextDeg, MTextRotationDegrees(original), 4);
            Assert.Equal(30.0 * Degree, copy.Rotation, 5);
            Assert.Equal(25.0 * Degree, copy.TextRotation, 6);
            Assert.Equal(horizontalDeg * Degree, copy.HorizontalRotation, 6);
            Assert.Equal(expectedMTextDeg, MTextRotationDegrees(copy), 4);
        }

        [Theory]
        [InlineData(0.0, 25.0)]
        [InlineData(340.0, 45.0)]
        public void ScaleOfADimensionWithTextRotation_KeepsTextRotationAndHorizontalDirectionAsAutoCad(
            double horizontalDeg,
            double expectedMTextDeg
        )
        {
            // AutoCAD 2021 (A_SCALE_2, P1_UCS20_DIRECT_SCALE2): 53 stays 25 deg, 51 stays unchanged, MTEXT = 53 - 51.
            CadDocument doc = LinearWithTextRotation(25.0, horizontalDeg, out string source);
            CadCommandSession session = Session(doc);

            Run(session, "SCALE", new[] { source }, Enter, P(0, 0), "2");

            DxfRotatedDimension scaled = Assert.Single(All<DxfRotatedDimension>(doc.ModelSpace));
            Assert.Equal(200.0, scaled.Measurement, 5);
            Assert.Equal(25.0 * Degree, scaled.TextRotation, 6);
            Assert.Equal(horizontalDeg * Degree, scaled.HorizontalRotation, 6);
            Assert.Equal(expectedMTextDeg, MTextRotationDegrees(scaled), 4);
        }

        [Fact]
        public void OrdinateInRotatedUcs_ThenDimTeditAngle_Stores53SoPictureDrawsAtTypedWorldAngle()
        {
            // AutoCAD 2021 (A1_ORD_UCS20_TEDIT25_UCS20): UCS Z 20, DIMORDINATE, then DIMTEDIT A 25 gives
            // 51 = 340 deg, 53 = 25 deg and MTEXT 45 deg (world angle typed in the UCS).
            CadDocument doc = Blank();
            CadCommandSession session = Session(doc);
            doc.Ucs.SetCurrent(CadUcs.InPlane(P(0, 0), 20.0 * Degree));

            Run(session, "DIMORDINATE", P(50, 0), P(50, 30));
            DxfOrdinateDimension ordinate = Assert.Single(All<DxfOrdinateDimension>(doc.ModelSpace));

            Run(session, "DIMTEDIT", new[] { ordinate.Handle }, "A", "25");

            ordinate = (DxfOrdinateDimension)doc.FindEntity(ordinate.Handle);
            Assert.Equal(25.0 * Degree, ordinate.TextRotation, 6);
            Assert.Equal(45.0, MTextRotationDegrees(ordinate), 4);
            Assert.Equal(340.0 * Degree, ordinate.HorizontalRotation, 5);

            // Typing 0 clears the explicit text rotation back to 0 (style default), not 340.
            Run(session, "DIMTEDIT", new[] { ordinate.Handle }, "A", "0");
            ordinate = (DxfOrdinateDimension)doc.FindEntity(ordinate.Handle);
            Assert.Equal(0.0, ordinate.TextRotation, 6);
        }

        [Fact]
        public void OrdinateCreatedWithAngleInRotatedUcs_Stores53AndKeepsMTextAngleAfterRedraw()
        {
            // AutoCAD 2021 (G1): UCS Z 20, DIMORDINATE with A 25 gives 51 = 340 deg, 53 = 25 deg and MTEXT 45 deg,
            // and redrawing the dimension keeps MTEXT at 45 deg.
            CadDocument doc = Blank();
            CadCommandSession session = Session(doc);
            doc.Ucs.SetCurrent(CadUcs.InPlane(P(0, 0), 20.0 * Degree));

            Run(session, "DIMORDINATE", P(50, 0), "A", "25", P(50, 30));
            DxfOrdinateDimension ordinate = Assert.Single(All<DxfOrdinateDimension>(doc.ModelSpace));

            Assert.Equal(25.0 * Degree, ordinate.TextRotation, 6);
            Assert.Equal(45.0, MTextRotationDegrees(ordinate), 4);
            Assert.Equal(340.0 * Degree, ordinate.HorizontalRotation, 5);

            doc.ApplyEdit("redraw", null, s =>
                CadCommands.RedrawDimensions(s.Database, new List<DxfDimension> { ordinate })
            );

            Assert.Equal(45.0, MTextRotationDegrees(ordinate), 4);
        }

        [Fact]
        public void OrdinateInRotatedUcs_ThenDimEditRotate_Stores53SoPictureDrawsAtTypedWorldAngle()
        {
            // AutoCAD 2021 (G2): UCS Z 20, DIMORDINATE, then DIMEDIT Rotate 25 gives 51 = 340 deg, 53 = 25 deg and
            // MTEXT 45 deg.
            CadDocument doc = Blank();
            CadCommandSession session = Session(doc);
            doc.Ucs.SetCurrent(CadUcs.InPlane(P(0, 0), 20.0 * Degree));

            Run(session, "DIMORDINATE", P(50, 0), P(50, 30));
            DxfOrdinateDimension ordinate = Assert.Single(All<DxfOrdinateDimension>(doc.ModelSpace));

            Run(session, "DIMEDIT", "R", "25", new[] { ordinate.Handle }, Enter);

            ordinate = (DxfOrdinateDimension)doc.FindEntity(ordinate.Handle);
            Assert.Equal(25.0 * Degree, ordinate.TextRotation, 6);
            Assert.Equal(45.0, MTextRotationDegrees(ordinate), 4);
            Assert.Equal(340.0 * Degree, ordinate.HorizontalRotation, 5);
        }

        [Fact]
        public void NonAssociativePolarArrayOfADimensionWithTextRotation_Keeps53AndRedrawsMTextAt25AsAutoCad()
        {
            // AutoCAD 2021 (H1_POLARARRAY): DIMLINEAR (0,0)-(100,0) with DIMTEDIT A 25, polar array 4 items about
            // (-100,0) with rotation gives 53 = 25 deg and MTEXT 25 deg on all four items.
            CadDocument doc = LinearWithTextRotation(25.0, 0.0, out string source);
            CadCommandSession session = Session(doc);

            Run(session, "ARRAYPOLAR", new[] { source }, Enter, P(-100, 0), "AS", "N", "I", "4", "X");

            DxfRotatedDimension[] dims = All<DxfRotatedDimension>(doc.ModelSpace).ToArray();
            Assert.Equal(4, dims.Length);

            foreach (DxfRotatedDimension dim in dims)
            {
                Assert.Equal(25.0 * Degree, dim.TextRotation, 6);
                Assert.Equal(0.0, dim.HorizontalRotation, 6);
                Assert.Equal(25.0, MTextRotationDegrees(dim), 4);
            }
        }

        [Fact]
        public void NonAssociativePathArrayOfADimensionWithTextRotation_Keeps53AndRedrawsMTextAt25()
        {
            // Non-associative ARRAYPATH along a curved/bent path with Align items on turns copies (and the first item);
            // each must keep 53 = 25 deg and draw MTEXT at 25 deg.
            CadDocument doc = LinearWithTextRotation(25.0, 0.0, out string source);
            var path = new DxfArc(new GeoPoint3(0.0, 100.0, 0.0), 100.0, -Math.PI / 2.0, Math.PI / 2.0);
            doc.ApplyEdit("path", null, s => s.Append(doc.ModelSpace, path));
            CadCommandSession session = Session(doc);
            session.Tolerance = Tolerance.Default;

            Run(session, "ARRAYPATH", new[] { source }, Enter, P(0, 0), "AS", "N", "M", "D", "I", "3", "X");

            DxfRotatedDimension[] dims = All<DxfRotatedDimension>(doc.ModelSpace).ToArray();
            Assert.Equal(3, dims.Length);

            foreach (DxfRotatedDimension dim in dims)
            {
                Assert.Equal(25.0 * Degree, dim.TextRotation, 6);
                Assert.Equal(0.0, dim.HorizontalRotation, 6);
                Assert.Equal(25.0, MTextRotationDegrees(dim), 4);
            }
        }

        [Fact]
        public void BlockInRotatedUcsOfADimensionWithTextRotation_Writes51AndKeepsPictureConsistentWithRecord()
        {
            // AutoCAD 2021 (B1_IN_BLOCK_UCS30): DIMLINEAR with 53 = 25 in World, -BLOCK in UCS Z 30 stores
            // 51 = 30 deg, 53 = 25 deg and MTEXT 355 deg (-5 deg) inside the block, so redraw stays 355 deg and the
            // UCS-rotated INSERT (+30 deg) displays the text unchanged at 25 deg.
            CadDocument doc = LinearWithTextRotation(25.0, 0.0, out string source);
            CadCommandSession session = Session(doc);
            doc.Ucs.SetCurrent(CadUcs.InPlane(P(0, 0), 30.0 * Degree));

            Run(session, "-BLOCK", "B30", "mOde", "Convert to block", P(0, 0), new[] { source }, Enter);

            DxfRotatedDimension inBlock = Assert.Single(doc.Database.BlockTable["B30"].OfType<DxfRotatedDimension>());
            Assert.Equal(25.0 * Degree, inBlock.TextRotation, 6);
            Assert.Equal(30.0 * Degree, inBlock.HorizontalRotation, 5);
            Assert.Equal(355.0, MTextRotationDegrees(inBlock), 4);

            doc.ApplyEdit("redraw", null, s =>
                CadCommands.RedrawDimensions(s.Database, new List<DxfDimension> { inBlock })
            );

            Assert.Equal(355.0, MTextRotationDegrees(inBlock), 4);
        }

        [Fact]
        public void WriteBlockInRotatedUcsOfADimensionWithTextRotation_Writes51AndKeepsPictureConsistentWithRecord()
        {
            // WBLOCK in UCS Z 30 takes TurnCopy like -BLOCK: the written file holds 51 = 30 deg, 53 = 25 deg and
            // MTEXT 355 deg (-5 deg), and stays 355 deg after redraw.
            string folder = Path.Combine(Path.GetTempPath(), "ghdim-r3-wb-" + Guid.NewGuid().ToString("N"));

            try
            {
                CadDocument doc = LinearWithTextRotation(25.0, 0.0, out string source);
                CadCommandSession session = Session(doc);
                doc.Ucs.SetCurrent(CadUcs.InPlane(P(0, 0), 30.0 * Degree));
                string file = Path.Combine(folder, "w30.dxf");

                Run(session, "-WBLOCK", file, Enter, P(0, 0), new[] { source }, Enter);

                CadDocument opened = CadDocument.Open(file);
                DxfRotatedDimension written = Assert.Single(All<DxfRotatedDimension>(opened.ModelSpace));
                Assert.Equal(25.0 * Degree, written.TextRotation, 6);
                Assert.Equal(30.0 * Degree, written.HorizontalRotation, 5);
                Assert.Equal(355.0, MTextRotationDegrees(written), 4);

                opened.ApplyEdit("redraw", null, s =>
                    CadCommands.RedrawDimensions(s.Database, new List<DxfDimension> { written })
                );

                Assert.Equal(355.0, MTextRotationDegrees(written), 4);
            }
            finally
            {
                if (Directory.Exists(folder))
                {
                    Directory.Delete(folder, true);
                }
            }
        }

        [Fact]
        public void AssociativePathArrayRebuildOfADimensionWithTextRotation_Keeps53AndRedrawsSourceMText()
        {
            // Associative ARRAYPATH on a 30-deg line turns the source dimension into the *U source block (CadArrays.Make)
            // and turns it again when AlignItems is toggled (CadArrays.Rebuild); the source dimension must keep 53 = 25
            // with its *D MTEXT agreeing at 25 deg.
            CadDocument doc = LinearWithTextRotation(25.0, 0.0, out string source);
            var path = new DxfLine(
                new GeoPoint3(0.0, 100.0, 0.0),
                new GeoPoint3(200.0, 100.0 + 200.0 / Math.Sqrt(3.0), 0.0)
            );
            doc.ApplyEdit("path", null, s => s.Append(doc.ModelSpace, path));
            CadCommandSession session = Session(doc);
            session.Tolerance = Tolerance.Default;

            Run(
                session,
                "ARRAYPATH",
                new[] { source },
                Enter,
                P(20, 100 + 20.0 / Math.Sqrt(3.0)),
                "AS",
                "Y",
                "M",
                "D",
                "I",
                "3",
                "X"
            );

            DxfBlockReference arrayInsert = Assert.Single(All<DxfBlockReference>(doc.ModelSpace));
            DxfRotatedDimension sourceDim = Assert.Single(
                CadArrays.SourcesOf(arrayInsert).OfType<DxfRotatedDimension>()
            );
            Assert.Equal(25.0 * Degree, sourceDim.TextRotation, 6);
            Assert.Equal(25.0, MTextRotationDegrees(sourceDim), 4);
            DxfMText sourceWords = Assert.Single(sourceDim.DimBlock.OfType<DxfMText>());
            Assert.True(
                sourceDim.TextPosition.IsEqualTo(sourceWords.Location, Tol),
                "expected *D MTEXT at " + sourceDim.TextPosition + ", got " + sourceWords.Location
            );

            CadEditResult edited = CadArrays.Edit(doc, arrayInsert.Handle, a => a.Tangent = CadPathTangent.Vector);
            Assert.True(edited.Succeeded);

            sourceDim = Assert.Single(CadArrays.SourcesOf(arrayInsert).OfType<DxfRotatedDimension>());
            Assert.Equal(25.0 * Degree, sourceDim.TextRotation, 6);
            Assert.Equal(25.0, MTextRotationDegrees(sourceDim), 4);
        }

        [Fact]
        public void AssociativePolarArrayOfAPlainDimension_RedrawsSourcePictureInPlace()
        {
            // CadArrays.Make copies every plan dimension into the *U source block via GetTransformedCopy (outside the
            // drawing, so GeometryHelper does not move *D); redrawing puts the *D MTEXT at the copied TextPosition
            // even when the dimension carries no explicit text rotation (53 = 0).
            CadDocument doc = Blank();
            CadCommandSession session = Session(doc);
            Run(session, "DIMLINEAR", P(0, 0), P(100, 0), P(50, 20));
            DxfRotatedDimension created = Assert.Single(All<DxfRotatedDimension>(doc.ModelSpace));

            Run(session, "ARRAYPOLAR", new[] { created.Handle }, Enter, P(-100, 0), "AS", "Y", "I", "4", "X");

            DxfBlockReference arrayInsert = Assert.Single(All<DxfBlockReference>(doc.ModelSpace));
            DxfRotatedDimension sourceDim = Assert.Single(
                CadArrays.SourcesOf(arrayInsert).OfType<DxfRotatedDimension>()
            );
            DxfMText sourceWords = Assert.Single(sourceDim.DimBlock.OfType<DxfMText>());

            Assert.Equal(0.0, sourceDim.TextRotation, 6);
            Assert.True(
                sourceDim.TextPosition.IsEqualTo(sourceWords.Location, Tol),
                "expected *D MTEXT at " + sourceDim.TextPosition + ", got " + sourceWords.Location
            );
        }

        [Fact]
        public void ArrayEditReplaceWithADimension_RedrawsSourcePictureInPlaceWithTextRotation()
        {
            // ARRAYEDIT REPlace copies replacement objects into the *U source block via GetTransformedCopy; a plan
            // dimension carrying DIMTEDIT A 25 must have its *D MTEXT drawn at the source dimension's TextPosition
            // (50, 20) at 25 deg rather than staying at the original world location (250, 220).
            CadDocument doc = Blank();
            doc.ApplyEdit("dimtad", null, s =>
            {
                s.Database.Dimtad = 0;
                s.Database.DimStyleTable["Standard"].Dimtad = 0;
            });
            CadCommandSession session = Session(doc);
            var circle = new DxfCircle(new GeoPoint3(0.0, 0.0, 0.0), GeoVector3.ZAxis, 10.0);
            doc.ApplyEdit("circle", null, s => s.Append(doc.ModelSpace, circle));

            Run(session, "ARRAYPOLAR", new[] { circle.Handle }, Enter, P(-100, 0), "AS", "Y", "I", "4", "X");
            DxfBlockReference arrayInsert = Assert.Single(All<DxfBlockReference>(doc.ModelSpace));

            Run(session, "DIMLINEAR", P(200, 200), P(300, 200), P(250, 220));
            DxfRotatedDimension replacement = Assert.Single(All<DxfRotatedDimension>(doc.ModelSpace));
            Run(session, "DIMTEDIT", new[] { replacement.Handle }, "A", "25");

            Run(
                session,
                "ARRAYEDIT",
                new[] { arrayInsert.Handle },
                "REP",
                new[] { replacement.Handle },
                Enter,
                P(200, 200),
                "S",
                "X"
            );

            DxfRotatedDimension sourceDim = Assert.Single(
                CadArrays.SourcesOf(arrayInsert).OfType<DxfRotatedDimension>()
            );
            DxfMText sourceWords = Assert.Single(sourceDim.DimBlock.OfType<DxfMText>());

            Assert.True(
                new GeoPoint3(50.0, 20.0, 0.0).IsEqualTo(sourceDim.TextPosition, Tol),
                "expected source TextPosition at (50, 20, 0), got " + sourceDim.TextPosition
            );
            Assert.True(
                sourceDim.TextPosition.IsEqualTo(sourceWords.Location, Tol),
                "expected *D MTEXT at " + sourceDim.TextPosition + ", got " + sourceWords.Location
            );
            Assert.Equal(25.0 * Degree, sourceDim.TextRotation, 6);
            Assert.Equal(25.0, MTextRotationDegrees(sourceDim), 4);
        }

        [Fact]
        public void ArrayEditBasePointOnVectorTangentPathArray_RedrawsTurnedSourceDimension()
        {
            // A path array on a 30-deg line with Tangent direction along +Y (90 deg, CadPathTangent.Vector) has
            // SourceTurn = 0 and first item rotated by 30 - 90 = -60 deg, so RebaseArray (ARRAYEDIT Base point)
            // transforms the source dimension by a -60 deg turn; CollectTurnedDimension + RedrawDimensions keeps
            // *D MTEXT at 25 deg instead of 325 deg.
            CadDocument doc = LinearWithTextRotation(25.0, 0.0, out string source);
            var path = new DxfLine(
                new GeoPoint3(0.0, 100.0, 0.0),
                new GeoPoint3(200.0, 100.0 + 200.0 / Math.Sqrt(3.0), 0.0)
            );
            doc.ApplyEdit("path", null, s => s.Append(doc.ModelSpace, path));
            CadCommandSession session = Session(doc);
            session.Tolerance = Tolerance.Default;

            Run(
                session,
                "ARRAYPATH",
                new[] { source },
                Enter,
                P(20, 100 + 20.0 / Math.Sqrt(3.0)),
                "AS",
                "Y",
                "T",
                P(0, 0),
                P(0, 1),
                "M",
                "D",
                "I",
                "3",
                "X"
            );

            DxfBlockReference arrayInsert = Assert.Single(All<DxfBlockReference>(doc.ModelSpace));
            Run(session, "ARRAYEDIT", new[] { arrayInsert.Handle }, "B", P(30, 10), "X");

            DxfRotatedDimension sourceDim = Assert.Single(
                CadArrays.SourcesOf(arrayInsert).OfType<DxfRotatedDimension>()
            );
            Assert.Equal(25.0 * Degree, sourceDim.TextRotation, 6);
            Assert.Equal(25.0, MTextRotationDegrees(sourceDim), 4);
        }

        [Fact]
        public void OrdinateInRotatedUcs_TypedAngleWrappingToWorldZero_Stores53AndDrawsAtWorldZero()
        {
            // UCS Z 20: typing 340 deg means world 0 deg (not cleared); 53 = WholeTurn(0 + 340) = 340 deg and MTEXT
            // draws at 53 - 51 = 0 deg world across DIMTEDIT Angle, DIMEDIT Rotate and DIMORDINATE Angle. Typing 0 in
            // the UCS still clears 53 to 0 and returns the text to the style's default (110 deg).
            CadDocument doc = Blank();
            CadCommandSession session = Session(doc);
            doc.Ucs.SetCurrent(CadUcs.InPlane(P(0, 0), 20.0 * Degree));

            Run(session, "DIMORDINATE", P(50, 0), P(50, 30));
            DxfOrdinateDimension ordinate = Assert.Single(All<DxfOrdinateDimension>(doc.ModelSpace));
            double defaultMTextDeg = MTextRotationDegrees(ordinate);

            Run(session, "DIMTEDIT", new[] { ordinate.Handle }, "A", "340");
            ordinate = (DxfOrdinateDimension)doc.FindEntity(ordinate.Handle);
            Assert.Equal(340.0 * Degree, ordinate.HorizontalRotation, 5);
            Assert.Equal(340.0 * Degree, ordinate.TextRotation, 5);
            Assert.Equal(0.0, MTextRotationDegrees(ordinate), 4);

            // Clearing with 0 typed in the UCS resets 53 to 0 and returns MTEXT to the style default.
            Run(session, "DIMTEDIT", new[] { ordinate.Handle }, "A", "0");
            ordinate = (DxfOrdinateDimension)doc.FindEntity(ordinate.Handle);
            Assert.Equal(0.0, ordinate.TextRotation, 6);
            Assert.Equal(defaultMTextDeg, MTextRotationDegrees(ordinate), 4);

            // DIMEDIT Rotate 340 in UCS Z 20 follows the same rule.
            Run(session, "DIMEDIT", "R", "340", new[] { ordinate.Handle }, Enter);
            ordinate = (DxfOrdinateDimension)doc.FindEntity(ordinate.Handle);
            Assert.Equal(340.0 * Degree, ordinate.TextRotation, 5);
            Assert.Equal(0.0, MTextRotationDegrees(ordinate), 4);

            // Creating a DIMORDINATE with Angle 340 in UCS Z 20 stores 53 = 340 and keeps MTEXT at 0 deg after redraw.
            Run(session, "DIMORDINATE", P(80, 0), "A", "340", P(80, 30));
            DxfOrdinateDimension created = Assert.Single(All<DxfOrdinateDimension>(doc.ModelSpace), d =>
                d.Handle != ordinate.Handle
            );
            Assert.Equal(340.0 * Degree, created.HorizontalRotation, 5);
            Assert.Equal(340.0 * Degree, created.TextRotation, 5);
            Assert.Equal(0.0, MTextRotationDegrees(created), 4);

            doc.ApplyEdit("redraw", null, s =>
                CadCommands.RedrawDimensions(s.Database, new List<DxfDimension> { created })
            );
            Assert.Equal(0.0, MTextRotationDegrees(created), 4);
        }

        [Fact]
        public void VerticalLinearCreatedWithAngleZero_Leaves53ZeroAndDrawsDefault90DegreeMText()
        {
            // AutoCAD 2021 (H2_VLIN_CREATE_A0): creating a vertical DIMLINEAR with creation option Angle 0 in World
            // (DIMTIH/DIMTOH off) leaves group 53 at 0 and draws the MTEXT in the default 90 deg direction, matching
            // a later redraw (before Round 4, TextAngle returned 0 and WithTextAngle turned the initial MTEXT to 0).
            CadDocument doc = Blank();
            CadCommandSession session = Session(doc);

            Run(session, "DIMLINEAR", P(0, 0), P(0, 100), "A", "0", P(20, 50));
            DxfRotatedDimension created = Assert.Single(All<DxfRotatedDimension>(doc.ModelSpace));

            Assert.Equal(0.0, created.TextRotation, 6);
            Assert.Equal(0.0, created.HorizontalRotation, 6);
            Assert.Equal(90.0, MTextRotationDegrees(created), 4);

            doc.ApplyEdit("redraw", null, s =>
                CadCommands.RedrawDimensions(s.Database, new List<DxfDimension> { created })
            );
            Assert.Equal(90.0, MTextRotationDegrees(created), 4);
        }

        [Theory]
        [InlineData(2.0, 2.0, 1.0, 30.0, 0.0, 330.0, 55.0)]
        [InlineData(-2.0, 2.0, 1.0, 30.0, 0.0, 150.0, 235.0)]
        [InlineData(1.0, 1.0, 2.0, 30.0, 0.0, 330.0, 55.0)]
        [InlineData(2.0, 2.0, 1.0, 30.0, 340.0, 310.0, 75.0)]
        [InlineData(-2.0, 2.0, 1.0, 30.0, 340.0, 170.0, 215.0)]
        [InlineData(1.0, 1.0, 2.0, 30.0, 340.0, 310.0, 75.0)]
        [InlineData(2.0, 2.0, 1.0, 0.0, 340.0, 340.0, 45.0)]
        [InlineData(2.0, 2.0, 2.0, 30.0, 340.0, 0.0, 25.0)]
        [InlineData(-2.0, 2.0, 2.0, 30.0, 340.0, 0.0, 25.0)]
        public void ExplodeOfInsertNonUniformInZ_WritesHorizontalDirectionAndDrawsMTextAt53Minus51AsAutoCad(
            double sx,
            double sy,
            double sz,
            double rotDeg,
            double horizontalDeg,
            double expected51Deg,
            double expectedMTextDeg
        )
        {
            // AutoCAD 2021 (Z2, Z4, Z5, Z7..Z11, Z13): |sx| == |sy| != |sz| is 3D non-uniform (transforms 51 and draws
            // MTEXT at 53 - 51), whereas |sx| == |sy| == |sz| resets 51 to 0 and draws MTEXT at 25 deg.
            DxfRotatedDimension exploded = ExplodeBlockWithTextRotation(
                sx,
                sy,
                rotDeg,
                textRotationDeg: 25.0,
                horizontalRotationDeg: horizontalDeg,
                sz: sz
            );

            NearVector(new GeoVector3(0.0, 0.0, 1.0), exploded.Normal);
            Assert.Equal(25.0 * Degree, exploded.TextRotation, 6);
            Assert.Equal(expected51Deg, exploded.HorizontalRotation / Degree, 3);
            Assert.Equal(expectedMTextDeg, MTextRotationDegrees(exploded), 3);
        }

        [Theory]
        [InlineData(-1.0, 1.0, 1.0, 0.0, -1.0, 1.0, 1.0, 0.0, 0.0, 0.0, 0.0, 25.0)]
        [InlineData(-1.0, 1.0, 1.0, 30.0, -1.0, 1.0, 1.0, 20.0, 0.0, 350.0, 0.0, 25.0)]
        [InlineData(1.0, 1.0, 1.0, 30.0, -1.0, 1.0, 1.0, 0.0, 0.0, 150.0, 0.0, 25.0)]
        [InlineData(2.0, 1.0, 1.0, 0.0, -1.0, 1.0, 1.0, 30.0, 0.0, 210.0, 150.0, 235.0)]
        [InlineData(-1.0, 1.0, 1.0, 0.0, -1.0, 2.0, 1.0, 30.0, 0.0, 30.0, 330.0, 55.0)]
        [InlineData(-1.0, 1.0, 1.0, 0.0, -1.0, 1.0, 1.0, 30.0, 340.0, 50.0, 0.0, 25.0)]
        [InlineData(2.0, 1.0, 1.0, 0.0, -1.0, 1.0, 1.0, 30.0, 340.0, 199.6859, 160.3141, 224.6859)]
        [InlineData(-1.0, 1.0, 1.0, 0.0, 1.0, -1.0, 1.0, 0.0, 0.0, 180.0, 0.0, 25.0)]
        [InlineData(1.0, 2.0, 1.0, 0.0, 2.0, 1.0, 1.0, 0.0, 340.0, 20.0, 340.0, 45.0)]
        [InlineData(-1.0, 2.0, 1.0, 0.0, -2.0, 1.0, 1.0, 0.0, 340.0, 20.0, 340.0, 45.0)]
        [InlineData(1.0, 2.0, 1.0, 0.0, -1.0, 1.0, 1.0, 30.0, 0.0, 210.0, 150.0, 235.0)]
        [InlineData(1.0, 2.0, 1.0, 0.0, -1.0, 1.0, 1.0, 30.0, 340.0, 173.9476, 186.0524, 198.9476)]
        public void ExplodeOfNestedMirroredAndNonUniformInserts_MatchesAutoCadAnglesAndMText(
            double inSx,
            double inSy,
            double inSz,
            double inRotDeg,
            double outSx,
            double outSy,
            double outSz,
            double outRotDeg,
            double dim51Deg,
            double expected50Deg,
            double expected51Deg,
            double expectedMTextDeg
        )
        {
            // AutoCAD 2021 (N1..N5, N10..N12, N14..N17): nested two-step EXPLODE preserves 53 = 25 deg and yields
            // AutoCAD's 50, 51 and MTEXT rotation (including N14/N15 where combined scale (2, 2, 1) stays 3D non-uniform).
            double dimRotDeg = dim51Deg != 0.0 ? 360.0 - dim51Deg : 0.0;
            CadDocument doc = LinearWithTextRotation(25.0, dim51Deg, out string dimHandle, rotationDeg: dimRotDeg);
            CadCommandSession session = Session(doc);
            Run(session, "-BLOCK", "INNER", P(0, 0), new[] { dimHandle }, Enter);

            DxfBlockTableRecord innerBlock = doc.Database.BlockTable["INNER"];
            var innerInsert = new DxfBlockReference(GeoPoint3.Origin, innerBlock)
            {
                ScaleFactors = new GeoVector3(inSx, inSy, inSz),
                Rotation = inRotDeg * Degree,
            };
            doc.ApplyEdit("inner", null, s => s.Append(doc.ModelSpace, innerInsert));
            Run(session, "-BLOCK", "OUTER", P(0, 0), new[] { innerInsert.Handle }, Enter);

            DxfBlockTableRecord outerBlock = doc.Database.BlockTable["OUTER"];
            var outerInsert = new DxfBlockReference(new GeoPoint3(200.0, 50.0, 0.0), outerBlock)
            {
                ScaleFactors = new GeoVector3(outSx, outSy, outSz),
                Rotation = outRotDeg * Degree,
            };
            doc.ApplyEdit("outer", null, s => s.Append(doc.ModelSpace, outerInsert));

            Run(session, "EXPLODE", new[] { outerInsert.Handle }, Enter);
            DxfBlockReference midInsert = Assert.Single(All<DxfBlockReference>(doc.ModelSpace));
            Run(session, "EXPLODE", new[] { midInsert.Handle }, Enter);

            DxfRotatedDimension exploded = Assert.Single(All<DxfRotatedDimension>(doc.ModelSpace));
            NearVector(new GeoVector3(0.0, 0.0, 1.0), exploded.Normal);
            Assert.Equal(25.0 * Degree, exploded.TextRotation, 6);
            Assert.Equal(expected50Deg, exploded.Rotation / Degree, 3);
            Assert.Equal(expected51Deg, exploded.HorizontalRotation / Degree, 3);
            Assert.Equal(expectedMTextDeg, MTextRotationDegrees(exploded), 3);
        }

        [Fact]
        public void MirrorOfNonUniformInsertHoldingDimension_ThenExplode_MatchesAutoCadAngles()
        {
            // AutoCAD 2021 (N20): INSERT of INNER20 (50=20, 51=340, 53=25) at (2, 1, 1, R30) mirrored across X=200
            // becomes (-2, 1, 1, R330) and explodes to 50=139.6859, 51=220.3141, 53=25, MTEXT=164.6859.
            CadDocument doc = LinearWithTextRotation(25.0, 340.0, out string dimHandle, rotationDeg: 20.0);
            CadCommandSession session = Session(doc);
            Run(session, "-BLOCK", "INNER20", P(0, 0), new[] { dimHandle }, Enter);

            var insert = new DxfBlockReference(GeoPoint3.Origin, doc.Database.BlockTable["INNER20"])
            {
                ScaleFactors = new GeoVector3(2.0, 1.0, 1.0),
                Rotation = 30.0 * Degree,
            };
            doc.ApplyEdit("ins", null, s => s.Append(doc.ModelSpace, insert));

            Run(session, "MIRROR", new[] { insert.Handle }, Enter, P(200, 0), P(200, 100), "Y");
            DxfBlockReference mirrored = Assert.Single(All<DxfBlockReference>(doc.ModelSpace));
            Run(session, "EXPLODE", new[] { mirrored.Handle }, Enter);

            DxfRotatedDimension exploded = Assert.Single(All<DxfRotatedDimension>(doc.ModelSpace));
            NearVector(new GeoVector3(0.0, 0.0, 1.0), exploded.Normal);
            Assert.Equal(25.0 * Degree, exploded.TextRotation, 6);
            Assert.Equal(139.6859, exploded.Rotation / Degree, 3);
            Assert.Equal(220.3141, exploded.HorizontalRotation / Degree, 3);
            Assert.Equal(164.6859, MTextRotationDegrees(exploded), 3);
        }

        [Theory]
        [InlineData(false, 0.0, 200.0, 0.0, 200.0, 100.0, 0.0, 25.0, 50.0)]
        [InlineData(true, 0.0, 200.0, 0.0, 200.0, 100.0, 0.0, 25.0, 50.0)]
        [InlineData(false, 0.0, 0.0, 100.0, 100.0, 100.0, 0.0, 25.0, 50.0)]
        [InlineData(false, 0.0, 0.0, 0.0, 100.0, 100.0, 0.0, 25.0, 0.0)]
        [InlineData(false, 20.0, 200.0, 0.0, 200.0, 100.0, 340.0, 45.0, 38.3022)]
        [InlineData(true, 20.0, 200.0, 0.0, 200.0, 100.0, 340.0, 45.0, 38.3022)]
        [InlineData(false, 20.0, 0.0, 100.0, 100.0, 100.0, 340.0, 45.0, 38.3022)]
        [InlineData(false, 20.0, 0.0, 0.0, 100.0, 100.0, 340.0, 45.0, 32.1394)]
        public void MirrorOfOrdinateDimension_WithTextRotationAndHorizontalDirection_Keeps51And53UnderEitherMirrtext(
            bool mirrtext,
            double ucsDeg,
            double x1,
            double y1,
            double x2,
            double y2,
            double expected51Deg,
            double expectedMTextDeg,
            double expectedMeasurement
        )
        {
            // AutoCAD 2021 (ORD_U0_X/Y/D, ORD_U20_X/Y/D, M_ORD_U0/U20_MT0/MT1): MIRROR keeps 51 and 53 unchanged
            // on ordinate dimensions across vertical, horizontal and diagonal mirror lines under MIRRTEXT 0 and 1.
            CadDocument doc = Blank();
            doc.Database.Mirrtext = mirrtext;
            CadCommandSession session = Session(doc);

            if (ucsDeg != 0.0)
            {
                doc.Ucs.SetCurrent(CadUcs.InPlane(P(0, 0), ucsDeg * Degree));
            }

            double ucsRad = ucsDeg * Degree;
            GeoPoint2 feature = P(50.0 * Math.Cos(ucsRad), 50.0 * Math.Sin(ucsRad));
            GeoPoint2 leader = P(
                50.0 * Math.Cos(ucsRad) - 30.0 * Math.Sin(ucsRad),
                50.0 * Math.Sin(ucsRad) + 30.0 * Math.Cos(ucsRad)
            );
            Run(session, "DIMORDINATE", feature, leader);
            DxfOrdinateDimension created = All<DxfOrdinateDimension>(doc.ModelSpace).Single();
            Run(session, "DIMTEDIT", new[] { created.Handle }, "A", "25");
            doc.Ucs.SetCurrent(CadUcs.World);

            Run(session, "MIRROR", new[] { created.Handle }, Enter, P(x1, y1), P(x2, y2), "Y");

            DxfOrdinateDimension mirrored = Assert.Single(All<DxfOrdinateDimension>(doc.ModelSpace));
            NearVector(new GeoVector3(0.0, 0.0, 1.0), mirrored.Normal);
            Assert.Equal(25.0 * Degree, mirrored.TextRotation, 6);
            Assert.Equal(expected51Deg, mirrored.HorizontalRotation / Degree, 3);
            Assert.Equal(expectedMTextDeg, MTextRotationDegrees(mirrored), 3);
            Assert.Equal(expectedMeasurement, mirrored.Measurement, 3);
        }
    }
}

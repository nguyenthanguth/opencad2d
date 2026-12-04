using System;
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
            out string dimHandle
        )
        {
            CadDocument doc = Blank();
            doc.ApplyEdit("dimtad", null, s =>
            {
                s.Database.Dimtad = 0;
                s.Database.DimStyleTable["Standard"].Dimtad = 0;
            });
            CadCommandSession session = Session(doc);
            Run(session, "DIMLINEAR", P(0, 0), P(100, 0), P(50, 20));
            DxfRotatedDimension created = All<DxfRotatedDimension>(doc.ModelSpace).Single();
            dimHandle = created.Handle;

            if (horizontalRotationDeg != 0.0)
            {
                doc.ApplyEdit("horiz", null, s =>
                {
                    ((DxfRotatedDimension)s.Document.FindEntity(created.Handle)).HorizontalRotation =
                        horizontalRotationDeg * Degree;
                });
            }

            if (textRotationDeg != 0.0)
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
            double horizontalRotationDeg = 0.0
        )
        {
            CadDocument doc = LinearWithTextRotation(textRotationDeg, horizontalRotationDeg, out string dimHandle);
            CadCommandSession session = Session(doc);
            Run(session, "-BLOCK", "BTR", P(0, 0), new[] { dimHandle }, Enter);

            DxfBlockTableRecord block = doc.Database.BlockTable["BTR"];
            var insert = new DxfBlockReference(new GeoPoint3(200.0, 50.0, 0.0), block)
            {
                ScaleFactors = new GeoVector3(sx, sy, 1.0),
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
    }
}

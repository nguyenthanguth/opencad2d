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

            if (horizontalRotationDeg != 0.0)
            {
                doc.ApplyEdit("horiz", null, s =>
                {
                    ((DxfRotatedDimension)s.Document.FindEntity(created.Handle)).HorizontalRotation =
                        horizontalRotationDeg * Degree;
                });
            }

            return doc;
        }

        private static DxfRotatedDimension ExplodeBlockWithTextRotation(
            double sx,
            double sy,
            double rotDeg,
            double textRotationDeg = 25.0
        )
        {
            CadDocument doc = LinearWithTextRotation(textRotationDeg, 0.0, out string dimHandle);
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
            DxfMText words = Assert.Single(exploded.DimBlock.OfType<DxfMText>());
            Assert.Equal(25.0 * Degree, words.Rotation, 6);
        }

        [Theory]
        [InlineData(-1.0, 2.0, 30.0, 210.0, 150.0, 100.0)]
        [InlineData(-2.0, 1.0, 0.0, 180.0, 180.0, 200.0)]
        [InlineData(2.0, 1.0, 30.0, 30.0, 330.0, 200.0)]
        [InlineData(1.0, 2.0, 30.0, 30.0, 330.0, 100.0)]
        [InlineData(1.0, -2.0, 30.0, 30.0, 330.0, 100.0)]
        [InlineData(-1.0, -2.0, 30.0, 210.0, 150.0, 100.0)]
        public void ExplodeOfNonUniformInserts_WritesHorizontalDirectionAndKeepsTextRotationAsAutoCad(
            double sx,
            double sy,
            double rotDeg,
            double expected50Deg,
            double expected51Deg,
            double expectedMeasurement
        )
        {
            // AutoCAD 2021 (BNU1, BNU2, BNM2, C_M1_2_30_TR25, C_2_1_30_TR25, C_1_2_30, C_1_M2_30, C_M1_M2_30):
            // 51 = 150 for (-1,2,R30), 180 for (-2,1), 330 for (2,1,R30), while 53 stays 25 degrees.
            DxfRotatedDimension exploded = ExplodeBlockWithTextRotation(sx, sy, rotDeg);

            NearVector(new GeoVector3(0.0, 0.0, 1.0), exploded.Normal);
            Assert.Equal(expected50Deg * Degree, exploded.Rotation, 5);
            Assert.Equal(expected51Deg * Degree, exploded.HorizontalRotation, 5);
            Assert.Equal(25.0 * Degree, exploded.TextRotation, 6);
            Assert.Equal(expectedMeasurement, exploded.Measurement, 5);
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
            DxfMText words = Assert.Single(mirrored.DimBlock.OfType<DxfMText>());
            Assert.Equal(25.0 * Degree, words.Rotation, 6);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void MirrorOfADimensionWithExistingHorizontalDirection_KeepsBoth53And51AsAutoCad(bool mirrtext)
        {
            // AutoCAD 2021 (P1_UCS20_DIRECT_MIRR0_X, P1_UCS20_DIRECT_MIRR1_X): 51 = 340 deg and 53 = 25 deg stay unchanged.
            CadDocument doc = LinearWithTextRotation(25.0, 340.0, out string source);
            doc.Database.Mirrtext = mirrtext;
            CadCommandSession session = Session(doc);

            Run(session, "MIRROR", new[] { source }, Enter, P(200, 0), P(200, 100), "Y");

            DxfRotatedDimension mirrored = Assert.Single(All<DxfRotatedDimension>(doc.ModelSpace));
            NearVector(new GeoVector3(0.0, 0.0, 1.0), mirrored.Normal);
            Assert.Equal(25.0 * Degree, mirrored.TextRotation, 6);
            Assert.Equal(340.0 * Degree, mirrored.HorizontalRotation, 6);
        }

        [Theory]
        [InlineData(30.0, 0.0, 30.0)]
        [InlineData(-30.0, 0.0, -30.0)]
        [InlineData(30.0, 340.0, 30.0)]
        public void RotateOfADimensionWithTextRotation_KeepsTextRotationAndHorizontalDirectionAsAutoCad(
            double turnDeg,
            double horizontalDeg,
            double expected50Deg
        )
        {
            // AutoCAD 2021 (A_ROT_30, A_ROT_M30, P1_UCS20_DIRECT_ROT30): 53 stays 25 deg and 51 stays unchanged.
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
        }

        [Theory]
        [InlineData(0.0)]
        [InlineData(340.0)]
        public void ScaleOfADimensionWithTextRotation_KeepsTextRotationAndHorizontalDirectionAsAutoCad(
            double horizontalDeg
        )
        {
            // AutoCAD 2021 (A_SCALE_2, P1_UCS20_DIRECT_SCALE2): 53 stays 25 deg and 51 stays unchanged.
            CadDocument doc = LinearWithTextRotation(25.0, horizontalDeg, out string source);
            CadCommandSession session = Session(doc);

            Run(session, "SCALE", new[] { source }, Enter, P(0, 0), "2");

            DxfRotatedDimension scaled = Assert.Single(All<DxfRotatedDimension>(doc.ModelSpace));
            Assert.Equal(200.0, scaled.Measurement, 5);
            Assert.Equal(25.0 * Degree, scaled.TextRotation, 6);
            Assert.Equal(horizontalDeg * Degree, scaled.HorizontalRotation, 6);
        }
    }
}

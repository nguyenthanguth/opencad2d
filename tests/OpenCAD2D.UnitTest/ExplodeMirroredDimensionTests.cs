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
    /// EXPLODE (and INSERT Explode / BURST) of a mirrored INSERT holding dimensions, compared against AutoCAD 2021
    /// (measured with headless accoreconsole): the exploded dimension keeps normal (0, 0, 1), its definition points and
    /// text position land at the transformed world coordinates, its rotation lies in [0, 2*pi), and its picture block is
    /// freshly redrawn where the inserted dimension stood rather than skipping redraw with normal (0, 0, -1).
    /// </summary>
    public class ExplodeMirroredDimensionTests
    {
        private const double Degree = Math.PI / 180.0;
        private static readonly Tolerance Tol = new Tolerance(1E-3, 1E-3);

        private static void NearPoint(GeoPoint3 expected, GeoPoint3 actual) =>
            Assert.True(expected.IsEqualTo(actual, Tol), "expected " + expected + ", got " + actual);

        private static void NearVector(GeoVector3 expected, GeoVector3 actual) =>
            Assert.True(expected.IsEqualTo(actual, Tol), "expected " + expected + ", got " + actual);

        /// <summary>
        /// Builds a drawing with block <c>BDIM</c> holding a horizontal DIMLINEAR from (0, 0) to (100, 0) with dimension
        /// line at (50, 20), inserted at <paramref name="at"/> with the given scale factors and rotation in degrees.
        /// </summary>
        private static CadDocument MirroredLinearBlockDrawing(
            GeoPoint3 at,
            double sx,
            double sy,
            double degrees,
            out string insertHandle,
            out string blockPictureName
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
            blockPictureName = created.DimBlock.Name;
            Run(session, "-BLOCK", "BDIM", P(0, 0), new[] { created.Handle }, Enter);

            DxfBlockTableRecord block = doc.Database.BlockTable["BDIM"];
            var insert = new DxfBlockReference(at, block)
            {
                ScaleFactors = new GeoVector3(sx, sy, 1.0),
                Rotation = degrees * Degree,
            };
            doc.ApplyEdit("insert", null, s => s.Append(doc.ModelSpace, insert));
            insertHandle = insert.Handle;
            return doc;
        }

        [Fact]
        public void ExplodeOfAMirroredInsert_XScaleMinus1_MatchesAutoCadValuesAndSitsWhereInserted()
        {
            // AutoCAD 2021 (AT200_50_X-1_Y1_R0): (210 0 0 1), (13 200 50 0), (14 100 50 0), (10 100 70 0),
            // (11 150 70 0), (12 0 0 0), (42 . 100.0), (50 . 3.14159) [180 deg].
            CadDocument doc = MirroredLinearBlockDrawing(
                new GeoPoint3(200.0, 50.0, 0.0),
                -1.0,
                1.0,
                0.0,
                out string insertHandle,
                out string blockPictureName
            );
            CadCommandSession session = Session(doc);
            DisplayBox beforeBounds = doc.GetDisplay(doc.ModelSpace).Bounds;
            List<GeoPoint3> blockLinesBefore = doc
                .Database.BlockTable[blockPictureName]
                .OfType<DxfLine>()
                .Select(l => l.StartPoint)
                .ToList();

            Run(session, "EXPLODE", new[] { insertHandle }, Enter);

            DxfRotatedDimension exploded = Assert.Single(All<DxfRotatedDimension>(doc.ModelSpace));
            NearVector(new GeoVector3(0.0, 0.0, 1.0), exploded.Normal);
            NearPoint(new GeoPoint3(200.0, 50.0, 0.0), exploded.XLine1Point);
            NearPoint(new GeoPoint3(100.0, 50.0, 0.0), exploded.XLine2Point);
            NearPoint(new GeoPoint3(100.0, 70.0, 0.0), exploded.DimLinePoint);
            NearPoint(new GeoPoint3(150.0, 70.0, 0.0), exploded.TextPosition);
            NearPoint(new GeoPoint3(0.0, 0.0, 0.0), exploded.DimBlockPosition);
            Assert.Equal(Math.PI, exploded.Rotation, 6);
            Assert.Equal(100.0, exploded.Measurement, 6);
            Assert.NotEqual(blockPictureName, exploded.DimBlock.Name);

            DisplayBox afterBounds = doc.GetDisplay(doc.ModelSpace).Bounds;
            Assert.InRange(afterBounds.MinX, beforeBounds.MinX - 1.0, beforeBounds.MinX + 1.0);
            Assert.InRange(afterBounds.MaxX, beforeBounds.MaxX - 1.0, beforeBounds.MaxX + 1.0);
            Assert.InRange(afterBounds.MinY, beforeBounds.MinY - 1.0, beforeBounds.MinY + 1.0);
            Assert.InRange(afterBounds.MaxY, beforeBounds.MaxY - 1.0, beforeBounds.MaxY + 1.0);

            // The block definition's own *D picture stays intact.
            List<GeoPoint3> blockLinesAfter = doc
                .Database.BlockTable[blockPictureName]
                .OfType<DxfLine>()
                .Select(l => l.StartPoint)
                .ToList();
            Assert.Equal(blockLinesBefore.Count, blockLinesAfter.Count);

            for (int i = 0; i < blockLinesBefore.Count; i++)
            {
                NearPoint(blockLinesBefore[i], blockLinesAfter[i]);
            }

            // Undo restores the mirrored INSERT and its display bounds.
            Run(session, "U");
            Assert.Empty(All<DxfDimension>(doc.ModelSpace));
            Assert.Single(All<DxfBlockReference>(doc.ModelSpace));
            DisplayBox undoneBounds = doc.GetDisplay(doc.ModelSpace).Bounds;
            Assert.Equal(beforeBounds.MinX, undoneBounds.MinX, 6);
            Assert.Equal(beforeBounds.MaxX, undoneBounds.MaxX, 6);
            Assert.Equal(beforeBounds.MinY, undoneBounds.MinY, 6);
            Assert.Equal(beforeBounds.MaxY, undoneBounds.MaxY, 6);
        }

        [Fact]
        public void ExplodeOfAMirroredInsert_YScaleMinus1_MatchesAutoCadValuesAndSitsWhereInserted()
        {
            // AutoCAD 2021 (AT200_50_X1_Y-1_R0): (210 0 0 1), (13 200 50 0), (14 300 50 0), (10 300 30 0),
            // (11 250 30 0), (12 0 0 0), (42 . 100.0), (50 . 0.0).
            CadDocument doc = MirroredLinearBlockDrawing(
                new GeoPoint3(200.0, 50.0, 0.0),
                1.0,
                -1.0,
                0.0,
                out string insertHandle,
                out string blockPictureName
            );
            CadCommandSession session = Session(doc);
            DisplayBox beforeBounds = doc.GetDisplay(doc.ModelSpace).Bounds;

            Run(session, "EXPLODE", new[] { insertHandle }, Enter);

            DxfRotatedDimension exploded = Assert.Single(All<DxfRotatedDimension>(doc.ModelSpace));
            NearVector(new GeoVector3(0.0, 0.0, 1.0), exploded.Normal);
            NearPoint(new GeoPoint3(200.0, 50.0, 0.0), exploded.XLine1Point);
            NearPoint(new GeoPoint3(300.0, 50.0, 0.0), exploded.XLine2Point);
            NearPoint(new GeoPoint3(300.0, 30.0, 0.0), exploded.DimLinePoint);
            NearPoint(new GeoPoint3(250.0, 30.0, 0.0), exploded.TextPosition);
            NearPoint(new GeoPoint3(0.0, 0.0, 0.0), exploded.DimBlockPosition);
            Assert.Equal(0.0, exploded.Rotation, 6);
            Assert.Equal(100.0, exploded.Measurement, 6);
            Assert.NotEqual(blockPictureName, exploded.DimBlock.Name);

            DisplayBox afterBounds = doc.GetDisplay(doc.ModelSpace).Bounds;
            Assert.InRange(afterBounds.MinX, beforeBounds.MinX - 1.0, beforeBounds.MinX + 1.0);
            Assert.InRange(afterBounds.MaxX, beforeBounds.MaxX - 1.0, beforeBounds.MaxX + 1.0);
            Assert.InRange(afterBounds.MinY, beforeBounds.MinY - 1.0, beforeBounds.MinY + 1.0);
            Assert.InRange(afterBounds.MaxY, beforeBounds.MaxY - 1.0, beforeBounds.MaxY + 1.0);
        }

        [Theory]
        [InlineData(-1.0, 1.0, 30.0, 113.39746, 0.0, 103.39746, 17.32051, 146.69873, 42.32051, 210.0, 100.0)]
        [InlineData(1.0, -1.0, 30.0, 286.60254, 100.0, 296.60254, 82.67949, 253.30127, 57.67949, 30.0, 100.0)]
        [InlineData(-2.0, 2.0, 30.0, 26.79492, -50.0, 6.79492, -15.35898, 93.39746, 34.64102, 210.0, 200.0)]
        public void ExplodeOfARotatedMirroredInsert_MatchesAutoCadValues(
            double sx,
            double sy,
            double degrees,
            double x2,
            double y2,
            double dx,
            double dy,
            double tx,
            double ty,
            double expectedRotDeg,
            double expectedMeasurement
        )
        {
            CadDocument doc = MirroredLinearBlockDrawing(
                new GeoPoint3(200.0, 50.0, 0.0),
                sx,
                sy,
                degrees,
                out string insertHandle,
                out string blockPictureName
            );
            CadCommandSession session = Session(doc);
            DisplayBox beforeBounds = doc.GetDisplay(doc.ModelSpace).Bounds;

            Run(session, "EXPLODE", new[] { insertHandle }, Enter);

            DxfRotatedDimension exploded = Assert.Single(All<DxfRotatedDimension>(doc.ModelSpace));
            NearVector(new GeoVector3(0.0, 0.0, 1.0), exploded.Normal);
            NearPoint(new GeoPoint3(200.0, 50.0, 0.0), exploded.XLine1Point);
            NearPoint(new GeoPoint3(x2, y2, 0.0), exploded.XLine2Point);
            NearPoint(new GeoPoint3(dx, dy, 0.0), exploded.DimLinePoint);
            NearPoint(new GeoPoint3(tx, ty, 0.0), exploded.TextPosition);
            NearPoint(new GeoPoint3(0.0, 0.0, 0.0), exploded.DimBlockPosition);
            Assert.Equal(expectedRotDeg * Degree, exploded.Rotation, 5);
            Assert.Equal(expectedMeasurement, exploded.Measurement, 5);
            Assert.NotEqual(blockPictureName, exploded.DimBlock.Name);

            DisplayBox afterBounds = doc.GetDisplay(doc.ModelSpace).Bounds;
            double slack = Math.Abs(sx) > 1.0 ? 5.0 : 2.0;
            Assert.InRange(afterBounds.MinX, beforeBounds.MinX - slack, beforeBounds.MinX + slack);
            Assert.InRange(afterBounds.MaxX, beforeBounds.MaxX - slack, beforeBounds.MaxX + slack);
            Assert.InRange(afterBounds.MinY, beforeBounds.MinY - slack, beforeBounds.MinY + slack);
            Assert.InRange(afterBounds.MaxY, beforeBounds.MaxY - slack, beforeBounds.MaxY + slack);
        }

        [Fact]
        public void ExplodeOfAMirroredInsertHoldingADimensionWithGroup12_RedrawsInPlaceInsteadOf10KmOff()
        {
            var db = new DxfDatabase("AC1027");
            var picture = new DxfBlockTableRecord { Name = "*D" };
            db.BlockTable.Add(picture);
            picture.AppendEntity(new DxfLine(new GeoPoint3(9900.0, 2020.0, 0.0), new GeoPoint3(10000.0, 2020.0, 0.0)));
            picture.AppendEntity(new DxfLine(new GeoPoint3(9900.0, 2000.0, 0.0), new GeoPoint3(9900.0, 2020.0, 0.0)));
            picture.AppendEntity(new DxfLine(new GeoPoint3(10000.0, 2000.0, 0.0), new GeoPoint3(10000.0, 2020.0, 0.0)));

            var holder = new DxfBlockTableRecord { Name = "HOLDER" };
            db.BlockTable.Add(holder);
            holder.AppendEntity(new DxfLine(new GeoPoint3(-100.0, 0.0, 0.0), new GeoPoint3(0.0, 0.0, 0.0)));

            var dim = new DxfRotatedDimension(
                0.0,
                new GeoPoint3(-100.0, 0.0, 0.0),
                new GeoPoint3(0.0, 0.0, 0.0),
                new GeoPoint3(0.0, 20.0, 0.0),
                string.Empty,
                null
            )
            {
                DimBlock = picture,
            };
            holder.AppendEntity(dim);

            var insert = new DxfBlockReference(new GeoPoint3(10000.0, 2000.0, 0.0), holder)
            {
                ScaleFactors = new GeoVector3(-1.0, 1.0, 1.0),
            };
            db.ModelSpace.AppendEntity(insert);

            // Patch group 12 = (-10000, -2000, 0) and group 70 = 0 on the dimension inside HOLDER.
            string dxf = db.ToText();
            string marker = " 70\n32\n";
            int at = dxf.IndexOf(marker, StringComparison.Ordinal);
            Assert.True(at >= 0);
            string patched =
                dxf.Substring(0, at) + " 12\n-10000\n 22\n-2000\n 32\n0\n" + dxf.Substring(at + marker.Length);

            CadDocument doc = CadDocument.From(DxfDatabase.Parse(patched), "mirrored_dim12.dxf");
            CadCommandSession session = Session(doc);
            DxfBlockReference placedInsert = doc.Database.ModelSpace.OfType<DxfBlockReference>().Single();
            string originalPictureName = doc
                .Database.BlockTable["HOLDER"]
                .OfType<DxfDimension>()
                .Single()
                .DimBlock.Name;
            DisplayBox beforeBounds = doc.GetDisplay(doc.ModelSpace).Bounds;
            Assert.InRange(beforeBounds.MinX, 9999.0, 10001.0);
            Assert.InRange(beforeBounds.MaxX, 10099.0, 10101.0);
            Assert.InRange(beforeBounds.MinY, 1999.0, 2001.0);
            Assert.InRange(beforeBounds.MaxY, 2019.0, 2021.0);

            Run(session, "EXPLODE", new[] { placedInsert.Handle }, Enter);

            DxfRotatedDimension exploded = Assert.Single(All<DxfRotatedDimension>(doc.ModelSpace));
            NearVector(new GeoVector3(0.0, 0.0, 1.0), exploded.Normal);
            NearPoint(new GeoPoint3(0.0, 0.0, 0.0), exploded.DimBlockPosition);
            NearPoint(new GeoPoint3(10100.0, 2000.0, 0.0), exploded.XLine1Point);
            NearPoint(new GeoPoint3(10000.0, 2000.0, 0.0), exploded.XLine2Point);
            NearPoint(new GeoPoint3(10000.0, 2020.0, 0.0), exploded.DimLinePoint);
            Assert.Equal(Math.PI, exploded.Rotation, 6);
            Assert.NotEqual(originalPictureName, exploded.DimBlock.Name);

            DisplayBox afterBounds = doc.GetDisplay(doc.ModelSpace).Bounds;
            Assert.InRange(afterBounds.MinX, 9995.0, 10005.0);
            Assert.InRange(afterBounds.MaxX, 10095.0, 10105.0);
            Assert.InRange(afterBounds.MinY, 1995.0, 2005.0);
            Assert.InRange(afterBounds.MaxY, 2018.0, 2030.0);
        }

        [Fact]
        public void ExplodeOfAMirroredInsertWithMovedTextAndOblique_PreservesTextPositionAndReflectsOblique()
        {
            CadDocument doc = Blank();
            doc.ApplyEdit("dimtad", null, s =>
            {
                s.Database.Dimtad = 0;
                s.Database.DimStyleTable["Standard"].Dimtad = 0;
            });
            CadCommandSession session = Session(doc);
            Run(session, "DIMLINEAR", P(0, 0), P(100, 0), P(50, 20));
            DxfRotatedDimension obliqueDim = All<DxfRotatedDimension>(doc.ModelSpace).Single();
            Run(session, "DIMEDIT", "O", new[] { obliqueDim.Handle }, Enter, "15");

            Run(session, "DIMLINEAR", P(0, 0), P(100, 0), P(50, 20));
            DxfRotatedDimension movedDim = All<DxfRotatedDimension>(doc.ModelSpace)
                .Single(d => d.Handle != obliqueDim.Handle);
            Run(session, "DIMTEDIT", new[] { movedDim.Handle }, P(30, 35));

            Run(session, "-BLOCK", "BMOV", P(0, 0), new[] { obliqueDim.Handle, movedDim.Handle }, Enter);

            DxfBlockTableRecord block = doc.Database.BlockTable["BMOV"];
            var insert = new DxfBlockReference(new GeoPoint3(200.0, 50.0, 0.0), block)
            {
                ScaleFactors = new GeoVector3(-1.0, 1.0, 1.0),
                Rotation = 30.0 * Degree,
            };
            doc.ApplyEdit("insert", null, s => s.Append(doc.ModelSpace, insert));

            Run(session, "EXPLODE", new[] { insert.Handle }, Enter);

            List<DxfRotatedDimension> exploded = All<DxfRotatedDimension>(doc.ModelSpace);
            Assert.Equal(2, exploded.Count);

            DxfRotatedDimension obliqueAfter = exploded.Single(d => d.UsingDefaultTextPosition);
            DxfRotatedDimension movedAfter = exploded.Single(d => !d.UsingDefaultTextPosition);

            NearVector(new GeoVector3(0.0, 0.0, 1.0), obliqueAfter.Normal);
            Assert.Equal(210.0 * Degree, obliqueAfter.Rotation, 5);
            Assert.Equal(345.0 * Degree, obliqueAfter.Oblique, 5);

            // AutoCAD 2021 (BMOV X-1_Y1_R30 #1): text moved to (30, 35) transforms to (156.5192, 65.3109).
            NearVector(new GeoVector3(0.0, 0.0, 1.0), movedAfter.Normal);
            Assert.False(movedAfter.UsingDefaultTextPosition);
            NearPoint(new GeoPoint3(156.51924, 65.31089, 0.0), movedAfter.TextPosition);
        }

        [Fact]
        public void ExplodeOfAMirroredInsertHoldingAlignedAndOrdinateDimensions_MatchesAutoCadValues()
        {
            CadDocument doc = Blank();
            doc.ApplyEdit("dimtad", null, s =>
            {
                s.Database.Dimtad = 0;
                s.Database.DimStyleTable["Standard"].Dimtad = 0;
            });
            CadCommandSession session = Session(doc);
            Run(session, "DIMALIGNED", P(0, 0), P(60, 80), P(-10, 50));
            Run(session, "DIMORDINATE", P(400, 20), P(400, 60));

            string[] handles = All<DxfDimension>(doc.ModelSpace).Select(d => d.Handle).ToArray();
            Run(session, "-BLOCK", "BVAR", P(0, 0), handles, Enter);

            DxfBlockTableRecord block = doc.Database.BlockTable["BVAR"];
            var insert = new DxfBlockReference(new GeoPoint3(100.0, 50.0, 0.0), block)
            {
                ScaleFactors = new GeoVector3(-1.0, 1.0, 1.0),
                Rotation = 30.0 * Degree,
            };
            doc.ApplyEdit("insert", null, s => s.Append(doc.ModelSpace, insert));

            Run(session, "EXPLODE", new[] { insert.Handle }, Enter);

            DxfAlignedDimension aligned = Assert.Single(All<DxfAlignedDimension>(doc.ModelSpace));
            NearVector(new GeoVector3(0.0, 0.0, 1.0), aligned.Normal);
            NearPoint(new GeoPoint3(100.0, 50.0, 0.0), aligned.XLine1Point);
            NearPoint(new GeoPoint3(8.03848, 89.28203, 0.0), aligned.XLine2Point);
            Assert.Equal(100.0, aligned.Measurement, 4);

            // AutoCAD 2021 (BALL X-1_Y1_R30 #2): (210 0 0 1), (51 . 2.61799) [150 deg], (13 -256.41 -132.679).
            DxfOrdinateDimension ordinate = Assert.Single(All<DxfOrdinateDimension>(doc.ModelSpace));
            NearVector(new GeoVector3(0.0, 0.0, 1.0), ordinate.Normal);
            Assert.Equal(150.0 * Degree, ordinate.HorizontalRotation, 5);
            NearPoint(new GeoPoint3(-256.41016, -132.67949, 0.0), ordinate.DefiningPoint);
            NearPoint(new GeoPoint3(-276.41016, -98.03848, 0.0), ordinate.LeaderEndPoint);
        }

        [Fact]
        public void ExplodeOfAnUnmirroredInsertWithDownwardNormal_KeepsDownwardNormalAsAutoCadDoes()
        {
            // AutoCAD 2021 (INS_N-1_EXPLODED): INSERT at (200, 50) with scale (1, 1, 1) and normal (0, 0, -1)
            // explodes to a dimension keeping (210 0 0 -1).
            CadDocument doc = Blank();
            doc.ApplyEdit("dimtad", null, s =>
            {
                s.Database.Dimtad = 0;
                s.Database.DimStyleTable["Standard"].Dimtad = 0;
            });
            CadCommandSession session = Session(doc);
            Run(session, "DIMLINEAR", P(0, 0), P(100, 0), P(50, 20));
            DxfRotatedDimension created = All<DxfRotatedDimension>(doc.ModelSpace).Single();
            Run(session, "-BLOCK", "BDIM", P(0, 0), new[] { created.Handle }, Enter);

            DxfBlockTableRecord block = doc.Database.BlockTable["BDIM"];
            var insert = new DxfBlockReference(new GeoPoint3(200.0, 50.0, 0.0), block)
            {
                Normal = new GeoVector3(0.0, 0.0, -1.0),
            };
            doc.ApplyEdit("insert", null, s => s.Append(doc.ModelSpace, insert));

            Run(session, "EXPLODE", new[] { insert.Handle }, Enter);

            DxfRotatedDimension exploded = Assert.Single(All<DxfRotatedDimension>(doc.ModelSpace));
            NearVector(new GeoVector3(0.0, 0.0, -1.0), exploded.Normal);
        }

        [Fact]
        public void BurstAndInsertExplodeOfAMirroredInsertHoldingADimension_RedrawUprightInPlace()
        {
            // BURST on a mirrored INSERT holding a DIMLINEAR.
            CadDocument burstDoc = MirroredLinearBlockDrawing(
                new GeoPoint3(200.0, 50.0, 0.0),
                -1.0,
                1.0,
                0.0,
                out string insertHandle,
                out string blockPictureName
            );
            CadCommandSession burstSession = Session(burstDoc);
            Run(burstSession, "BURST", new[] { insertHandle }, Enter);

            DxfRotatedDimension bursted = Assert.Single(All<DxfRotatedDimension>(burstDoc.ModelSpace));
            NearVector(new GeoVector3(0.0, 0.0, 1.0), bursted.Normal);
            NearPoint(new GeoPoint3(150.0, 70.0, 0.0), bursted.TextPosition);
            Assert.Equal(Math.PI, bursted.Rotation, 6);
            Assert.NotEqual(blockPictureName, bursted.DimBlock.Name);

            // -INSERT with Explode option and X scale -1, Y scale 1.
            CadDocument insDoc = Blank();
            insDoc.ApplyEdit("dimtad", null, s =>
            {
                s.Database.Dimtad = 0;
                s.Database.DimStyleTable["Standard"].Dimtad = 0;
            });
            CadCommandSession insSession = Session(insDoc);
            Run(insSession, "DIMLINEAR", P(0, 0), P(100, 0), P(50, 20));
            DxfRotatedDimension created = All<DxfRotatedDimension>(insDoc.ModelSpace).Single();
            string origPicture = created.DimBlock.Name;
            Run(insSession, "-BLOCK", "BDIM", P(0, 0), new[] { created.Handle }, Enter);
            Run(insSession, "-INSERT", "BDIM", "E", "Y", P(200, 50), "-1", "1", "0");

            DxfRotatedDimension inserted = Assert.Single(All<DxfRotatedDimension>(insDoc.ModelSpace));
            NearVector(new GeoVector3(0.0, 0.0, 1.0), inserted.Normal);
            NearPoint(new GeoPoint3(150.0, 70.0, 0.0), inserted.TextPosition);
            Assert.Equal(Math.PI, inserted.Rotation, 6);
            Assert.NotEqual(origPicture, inserted.DimBlock.Name);
        }

        [Fact]
        public void MinusInsertWithNegativeXScale_SetsPositiveZScaleAndExplodesUprightWithAutoCadListOutput()
        {
            // AutoCAD 2021 (INS_FROM_CMD): -INSERT BDIM 200,50 -1 1 0 writes (41 -1) (42 1) (43 1);
            // EXPLODE + LIST writes type: rotated, rotation: 180.
            CadDocument doc = Blank();
            doc.ApplyEdit("setup", null, s =>
            {
                s.Database.Dimtad = 0;
                s.Database.DimStyleTable["Standard"].Dimtad = 0;
                s.Database.Aunits = 0;
                s.Database.Auprec = 0;
            });
            CadCommandSession session = Session(doc);
            Run(session, "DIMLINEAR", P(0, 0), P(100, 0), P(50, 20));
            DxfRotatedDimension created = All<DxfRotatedDimension>(doc.ModelSpace).Single();
            Run(session, "-BLOCK", "BDIM", P(0, 0), new[] { created.Handle }, Enter);

            Run(session, "-INSERT", "BDIM", P(200, 50), "-1", "1", "0");
            DxfBlockReference insert = Assert.Single(All<DxfBlockReference>(doc.ModelSpace));
            NearVector(new GeoVector3(-1.0, 1.0, 1.0), insert.ScaleFactors);

            Run(session, "EXPLODE", new[] { insert.Handle }, Enter);
            DxfRotatedDimension exploded = Assert.Single(All<DxfRotatedDimension>(doc.ModelSpace));
            NearVector(new GeoVector3(0.0, 0.0, 1.0), exploded.Normal);
            NearPoint(new GeoPoint3(200.0, 50.0, 0.0), exploded.XLine1Point);
            NearPoint(new GeoPoint3(100.0, 50.0, 0.0), exploded.XLine2Point);
            NearPoint(new GeoPoint3(100.0, 70.0, 0.0), exploded.DimLinePoint);
            NearPoint(new GeoPoint3(150.0, 70.0, 0.0), exploded.TextPosition);

            Run(session, "LIST", new[] { exploded.Handle }, Enter);
            Assert.Contains(session.History, line => line.Trim() == "type: rotated");
            Assert.Contains(session.History, line =>
                line.Contains("rotation:") && line.Trim().EndsWith("180", StringComparison.Ordinal)
            );
        }

        [Fact]
        public void ExplodeOfAUniformOuterInsertHoldingAMirroredInnerInsert_ExplodesOneLevelThenRedrawsUpright()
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
            string innerPicture = created.DimBlock.Name;
            Run(session, "-BLOCK", "INNER", P(0, 0), new[] { created.Handle }, Enter);

            Run(session, "-INSERT", "INNER", P(0, 0), "-1", "1", "0");
            DxfBlockReference innerInsert = Assert.Single(All<DxfBlockReference>(doc.ModelSpace));
            Run(session, "-BLOCK", "OUTER", P(0, 0), new[] { innerInsert.Handle }, Enter);

            Run(session, "-INSERT", "OUTER", P(200, 50), "1", "1", "0");
            DxfBlockReference outerInsert = Assert.Single(All<DxfBlockReference>(doc.ModelSpace));

            // First EXPLODE breaks OUTER into the mirrored INNER INSERT (one level, as AutoCAD does).
            Run(session, "EXPLODE", new[] { outerInsert.Handle }, Enter);
            Assert.Empty(All<DxfDimension>(doc.ModelSpace));
            DxfBlockReference revealed = Assert.Single(All<DxfBlockReference>(doc.ModelSpace));
            NearVector(new GeoVector3(-1.0, 1.0, 1.0), revealed.ScaleFactors);

            // Second EXPLODE breaks the mirrored INNER INSERT into an upright redrawn dimension.
            Run(session, "EXPLODE", new[] { revealed.Handle }, Enter);
            DxfRotatedDimension exploded = Assert.Single(All<DxfRotatedDimension>(doc.ModelSpace));
            NearVector(new GeoVector3(0.0, 0.0, 1.0), exploded.Normal);
            NearPoint(new GeoPoint3(200.0, 50.0, 0.0), exploded.XLine1Point);
            NearPoint(new GeoPoint3(100.0, 50.0, 0.0), exploded.XLine2Point);
            NearPoint(new GeoPoint3(100.0, 70.0, 0.0), exploded.DimLinePoint);
            NearPoint(new GeoPoint3(150.0, 70.0, 0.0), exploded.TextPosition);
            Assert.Equal(Math.PI, exploded.Rotation, 6);
            Assert.NotEqual(innerPicture, exploded.DimBlock.Name);
        }
    }
}

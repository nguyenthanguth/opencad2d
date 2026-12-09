using System;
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
    /// 3D Z parity (vw56a) measured against AutoCAD 2021 accoreconsole:
    /// tilted INSERT Z range, XREF insertion Z (flat and tilted), and 3D displacements in MOVE, COPY and STRETCH with U.
    /// </summary>
    public class ThreeDimensionalZExtentsAndMoveTests : IDisposable
    {
        private static readonly Tolerance Tol = new Tolerance(1E-6, 1E-6);

        private readonly string _folder = Path.Combine(
            Path.GetTempPath(),
            "gk",
            "vw56a-" + Guid.NewGuid().ToString("N")
        );

        public ThreeDimensionalZExtentsAndMoveTests()
        {
            Directory.CreateDirectory(_folder);
        }

        public void Dispose()
        {
            try
            {
                Directory.Delete(_folder, true);
            }
            catch (IOException)
            {
                // Best-effort cleanup of temp folder.
            }
        }

        private static GeoPoint3 PointVar(CadCommandSession session, string name)
        {
            double[] values = Assert.IsType<double[]>(session.Editor.GetVariable(name));
            Assert.Equal(3, values.Length);
            return new GeoPoint3(values[0], values[1], values[2]);
        }

        private static void AssertPoint3(GeoPoint3 expected, GeoPoint3 actual)
        {
            Assert.True(
                expected.IsEqualTo(actual, Tol),
                $"Expected ({expected.X:R}, {expected.Y:R}, {expected.Z:R}), got ({actual.X:R}, {actual.Y:R}, {actual.Z:R})"
            );
        }

        private static DxfDatabase BuildTiltedInsertDatabase()
        {
            DxfDatabase db = CadTemplate.CreateMetric();
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "LFROZ", IsFrozen = true });
            var block = new DxfBlockTableRecord { Name = "ZB", Units = db.Insunits };
            db.BlockTable.Add(block);
            block.AppendEntity(new DxfLine(new GeoPoint3(0.0, 0.0, 0.0), new GeoPoint3(0.0, 10.0, 0.0)));
            block.AppendEntity(
                new DxfLine(new GeoPoint3(0.0, 500.0, 0.0), new GeoPoint3(0.0, 510.0, 0.0)) { Layer = "LFROZ" }
            );

            var insert = new DxfBlockReference(GeoPoint3.Origin, block) { Normal = new GeoVector3(0.0, -1.0, 1.0) };
            db.ModelSpace.AppendEntity(insert);
            return db;
        }

        [Fact]
        public void ZoomExtents_TiltedBlockReference_PreservesTransformedZRange()
        {
            double expected = 10.0 / Math.Sqrt(2.0);

            // In-memory insert (non-read branch) and reopened DXF insert (TryReadForDisplay fast path).
            DxfDatabase inMemory = BuildTiltedInsertDatabase();
            CadDocument docMem = CadDocument.From(inMemory, "tilted-mem.dxf");
            CadCommandSession sessionMem = Session(docMem);
            Run(sessionMem, "ZOOM", "E");
            AssertPoint3(new GeoPoint3(0.0, 0.0, 0.0), PointVar(sessionMem, "EXTMIN"));
            AssertPoint3(new GeoPoint3(0.0, expected, expected), PointVar(sessionMem, "EXTMAX"));

            string path = Path.Combine(_folder, "tilted-disk.dxf");
            inMemory.Save(path);
            CadDocument docDisk = CadDocument.Open(path);
            CadCommandSession sessionDisk = Session(docDisk);
            Run(sessionDisk, "ZOOM", "E");
            AssertPoint3(new GeoPoint3(0.0, 0.0, 0.0), PointVar(sessionDisk, "EXTMIN"));
            AssertPoint3(new GeoPoint3(0.0, expected, expected), PointVar(sessionDisk, "EXTMAX"));
        }

        [Fact]
        public void ZoomExtents_NestedTiltedBlockAndReadPathZScale_PreserveZRange()
        {
            double tiltedZ = 10.0 / Math.Sqrt(2.0);
            DxfDatabase db = CadTemplate.CreateMetric();

            var inner = new DxfBlockTableRecord { Name = "ZB_INNER", Units = db.Insunits };
            db.BlockTable.Add(inner);
            inner.AppendEntity(new DxfLine(new GeoPoint3(0.0, 0.0, 0.0), new GeoPoint3(0.0, 10.0, 0.0)));

            var outer = new DxfBlockTableRecord { Name = "ZB_OUTER", Units = db.Insunits };
            db.BlockTable.Add(outer);
            outer.AppendEntity(
                new DxfBlockReference(GeoPoint3.Origin, inner) { Normal = new GeoVector3(0.0, -1.0, 1.0) }
            );

            db.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(0.0, 0.0, 5.0), outer));

            string nestedPath = Path.Combine(_folder, "nested-tilted.dxf");
            db.Save(nestedPath);
            CadDocument nestedDoc = CadDocument.Open(nestedPath);
            CadCommandSession nestedSession = Session(nestedDoc);
            Run(nestedSession, "ZOOM", "E");
            AssertPoint3(new GeoPoint3(0.0, 0.0, 5.0), PointVar(nestedSession, "EXTMIN"));
            AssertPoint3(new GeoPoint3(0.0, tiltedZ, 5.0 + tiltedZ), PointVar(nestedSession, "EXTMAX"));

            // Read-path INSERT at Z=0 with ScaleZ=2 holding a line at Z=5 -> EXTMIN.Z = EXTMAX.Z = 10.
            DxfDatabase scaledDb = CadTemplate.CreateMetric();
            var zBlock = new DxfBlockTableRecord { Name = "Z5", Units = scaledDb.Insunits };
            scaledDb.BlockTable.Add(zBlock);
            zBlock.AppendEntity(new DxfLine(new GeoPoint3(0.0, 0.0, 5.0), new GeoPoint3(10.0, 0.0, 5.0)));
            scaledDb.ModelSpace.AppendEntity(
                new DxfBlockReference(GeoPoint3.Origin, zBlock) { ScaleFactors = new GeoVector3(1.0, 1.0, 2.0) }
            );
            string scaledPath = Path.Combine(_folder, "z-scale-read.dxf");
            scaledDb.Save(scaledPath);
            CadDocument scaledDoc = CadDocument.Open(scaledPath);
            CadCommandSession scaledSession = Session(scaledDoc);
            Run(scaledSession, "ZOOM", "E");
            AssertPoint3(new GeoPoint3(0.0, 0.0, 10.0), PointVar(scaledSession, "EXTMIN"));
            AssertPoint3(new GeoPoint3(10.0, 0.0, 10.0), PointVar(scaledSession, "EXTMAX"));
        }

        [Fact]
        public void ZoomExtents_XrefAttachedAtNonZeroZ_AndTiltedXref_PreserveZRange()
        {
            // Build an xref holding a LINE (0,0,0)-(0,10,0) in the test temp folder.
            DxfDatabase xrefDb = CadTemplate.CreateMetric();
            xrefDb.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0.0, 0.0, 0.0), new GeoPoint3(0.0, 10.0, 0.0)));
            string xrefPath = Path.Combine(_folder, "xref_line.dxf");
            xrefDb.Save(xrefPath);

            DxfDatabase hostDb = CadTemplate.CreateMetric();
            string hostPath = Path.Combine(_folder, "host.dxf");
            hostDb.Save(hostPath);
            CadDocument hostDoc = CadDocument.Open(hostPath);
            CadCommandSession session = Session(hostDoc);

            // AutoCAD 2021 P2_XREF_Z10: attached at (0,0,10) -> EXTMIN=(0,0,10), EXTMAX=(0,10,10).
            Run(session, "-XREF", "A", xrefPath, "0,0,10", "1", "1", "0");
            Run(session, "ZOOM", "E");
            AssertPoint3(new GeoPoint3(0.0, 0.0, 10.0), PointVar(session, "EXTMIN"));
            AssertPoint3(new GeoPoint3(0.0, 10.0, 10.0), PointVar(session, "EXTMAX"));

            // Save and reopen host drawing so DrawXref is exercised through the TryReadForDisplay path too.
            hostDoc.Save();
            CadDocument reopened = CadDocument.Open(hostPath);
            CadCommandSession reopenedSession = Session(reopened);
            Run(reopenedSession, "ZOOM", "E");
            AssertPoint3(new GeoPoint3(0.0, 0.0, 10.0), PointVar(reopenedSession, "EXTMIN"));
            AssertPoint3(new GeoPoint3(0.0, 10.0, 10.0), PointVar(reopenedSession, "EXTMAX"));

            // AutoCAD 2021 P2B_XREF_TILTED_Z10: normal (0,-1,1) with OCS insertion (0,0,10)
            // -> EXTMIN=(0, -7.071067811865476, 7.071067811865476), EXTMAX=(0, 0, 14.14213562373095).
            DxfBlockReference xrefInsert = All<DxfBlockReference>(hostDoc.ModelSpace).Single();
            xrefInsert.Normal = new GeoVector3(0.0, -1.0, 1.0);
            hostDoc.Regen();
            Run(session, "ZOOM", "E");
            double halfDiag = 10.0 / Math.Sqrt(2.0);
            AssertPoint3(new GeoPoint3(0.0, -halfDiag, halfDiag), PointVar(session, "EXTMIN"));
            AssertPoint3(new GeoPoint3(0.0, 0.0, 2.0 * halfDiag), PointVar(session, "EXTMAX"));

            // Xref with $INSBASE=(0,0,2) holding a line at Z=2, attached at (0,0,10) with ScaleZ=2 -> Z stays 10.
            DxfDatabase baseXrefDb = CadTemplate.CreateMetric();
            baseXrefDb.Insbase = new GeoPoint3(0.0, 0.0, 2.0);
            baseXrefDb.ModelSpace.AppendEntity(
                new DxfLine(new GeoPoint3(0.0, 0.0, 2.0), new GeoPoint3(10.0, 0.0, 2.0))
            );
            string baseXrefPath = Path.Combine(_folder, "xref_base.dxf");
            baseXrefDb.Save(baseXrefPath);

            DxfDatabase baseHostDb = CadTemplate.CreateMetric();
            string baseHostPath = Path.Combine(_folder, "host_base.dxf");
            baseHostDb.Save(baseHostPath);
            CadDocument baseHostDoc = CadDocument.Open(baseHostPath);
            CadCommandSession baseSession = Session(baseHostDoc);
            Run(baseSession, "-XREF", "A", baseXrefPath, "Z", "2", "0,0,10", "0");
            Assert.Single(All<DxfBlockReference>(baseHostDoc.ModelSpace));
            Run(baseSession, "ZOOM", "E");
            AssertPoint3(new GeoPoint3(0.0, 0.0, 10.0), PointVar(baseSession, "EXTMIN"));
            AssertPoint3(new GeoPoint3(10.0, 0.0, 10.0), PointVar(baseSession, "EXTMAX"));
        }

        [Fact]
        public void Move_WithThreeDimensionalDisplacementAndTwoPoints_MovesZAndUndoes()
        {
            CadDocument document = Blank();
            var line = new DxfLine(new GeoPoint3(0.0, 0.0, 5.0), new GeoPoint3(10.0, 10.0, 7.0));
            document.Database.ModelSpace.AppendEntity(line);
            string handle = line.Handle;
            document.Regen();
            CadCommandSession session = Session(document);

            DxfLine Current() => (DxfLine)document.FindEntity(handle);

            // Displacement via first point + Enter: (5,0,3).
            Run(session, "MOVE", new[] { handle }, Enter, "5,0,3", Enter);
            AssertPoint3(new GeoPoint3(5.0, 0.0, 8.0), Current().StartPoint);
            AssertPoint3(new GeoPoint3(15.0, 10.0, 10.0), Current().EndPoint);
            Run(session, "ZOOM", "E");
            AssertPoint3(new GeoPoint3(5.0, 0.0, 8.0), PointVar(session, "EXTMIN"));
            AssertPoint3(new GeoPoint3(15.0, 10.0, 10.0), PointVar(session, "EXTMAX"));

            // U undoes ZOOM, second U undoes MOVE.
            Run(session, "U");
            Run(session, "U");
            AssertPoint3(new GeoPoint3(0.0, 0.0, 5.0), Current().StartPoint);
            AssertPoint3(new GeoPoint3(10.0, 10.0, 7.0), Current().EndPoint);

            // Two 3D points: base 0,0,0 -> second 5,0,3.
            Run(session, "MOVE", new[] { handle }, Enter, "0,0,0", "5,0,3");
            AssertPoint3(new GeoPoint3(5.0, 0.0, 8.0), Current().StartPoint);
            AssertPoint3(new GeoPoint3(15.0, 10.0, 10.0), Current().EndPoint);
            Run(session, "U");
            AssertPoint3(new GeoPoint3(0.0, 0.0, 5.0), Current().StartPoint);
            AssertPoint3(new GeoPoint3(10.0, 10.0, 7.0), Current().EndPoint);

            // Explicit Displacement keyword remembers Z for default Enter on the next run.
            Run(session, "MOVE", new[] { handle }, Enter, "D", "5,0,3");
            AssertPoint3(new GeoPoint3(5.0, 0.0, 8.0), Current().StartPoint);
            AssertPoint3(new GeoPoint3(15.0, 10.0, 10.0), Current().EndPoint);
            Run(session, "MOVE", new[] { handle }, Enter, "D", Enter);
            AssertPoint3(new GeoPoint3(10.0, 0.0, 11.0), Current().StartPoint);
            AssertPoint3(new GeoPoint3(20.0, 10.0, 13.0), Current().EndPoint);
            Run(session, "U");
            Run(session, "U");
            AssertPoint3(new GeoPoint3(0.0, 0.0, 5.0), Current().StartPoint);
            AssertPoint3(new GeoPoint3(10.0, 10.0, 7.0), Current().EndPoint);

            // ELEVATION=5 with 2D displacement 5,0 + Enter moves Z by 5 (matches AutoCAD 2021).
            document.Database.Elevation = 5.0;
            Run(session, "MOVE", new[] { handle }, Enter, "5,0", Enter);
            AssertPoint3(new GeoPoint3(5.0, 0.0, 10.0), Current().StartPoint);
            AssertPoint3(new GeoPoint3(15.0, 10.0, 12.0), Current().EndPoint);
            Run(session, "U");
            AssertPoint3(new GeoPoint3(0.0, 0.0, 5.0), Current().StartPoint);
            AssertPoint3(new GeoPoint3(10.0, 10.0, 7.0), Current().EndPoint);
        }

        [Fact]
        public void Copy_WithThreeDimensionalDisplacementTwoPointsAndArray_CopiesZAndUndoes()
        {
            CadDocument document = Blank();
            var line = new DxfLine(new GeoPoint3(0.0, 0.0, 5.0), new GeoPoint3(10.0, 10.0, 7.0));
            document.Database.ModelSpace.AppendEntity(line);
            string handle = line.Handle;
            document.Regen();
            CadCommandSession session = Session(document);

            // Displacement via first point + Enter: 5,0,3.
            Run(session, "COPY", new[] { handle }, Enter, "5,0,3", Enter);
            DxfLine[] lines = All<DxfLine>(document.ModelSpace).ToArray();
            Assert.Equal(2, lines.Length);
            AssertPoint3(new GeoPoint3(0.0, 0.0, 5.0), lines[0].StartPoint);
            AssertPoint3(new GeoPoint3(5.0, 0.0, 8.0), lines[1].StartPoint);
            AssertPoint3(new GeoPoint3(15.0, 10.0, 10.0), lines[1].EndPoint);
            Run(session, "U");
            Assert.Single(All<DxfLine>(document.ModelSpace));

            // Two 3D points: base 0,0,0 -> second 5,0,3 -> Exit.
            Run(session, "COPY", new[] { handle }, Enter, "0,0,0", "5,0,3", Enter);
            lines = All<DxfLine>(document.ModelSpace).ToArray();
            Assert.Equal(2, lines.Length);
            AssertPoint3(new GeoPoint3(5.0, 0.0, 8.0), lines[1].StartPoint);
            AssertPoint3(new GeoPoint3(15.0, 10.0, 10.0), lines[1].EndPoint);
            Run(session, "U");
            Assert.Single(All<DxfLine>(document.ModelSpace));

            // Explicit Displacement keyword: 5,0,3.
            Run(session, "COPY", new[] { handle }, Enter, "D", "5,0,3");
            lines = All<DxfLine>(document.ModelSpace).ToArray();
            Assert.Equal(2, lines.Length);
            AssertPoint3(new GeoPoint3(5.0, 0.0, 8.0), lines[1].StartPoint);
            AssertPoint3(new GeoPoint3(15.0, 10.0, 10.0), lines[1].EndPoint);
            Run(session, "U");
            Assert.Single(All<DxfLine>(document.ModelSpace));

            // COPY Array with 3D step 5,0,3 (3 items -> 3rd item shifted by 10,0,6).
            Run(session, "COPY", new[] { handle }, Enter, "0,0,0", "A", "3", "5,0,3", Enter);
            lines = All<DxfLine>(document.ModelSpace).ToArray();
            Assert.Equal(3, lines.Length);
            AssertPoint3(new GeoPoint3(10.0, 0.0, 11.0), lines[2].StartPoint);
            AssertPoint3(new GeoPoint3(20.0, 10.0, 13.0), lines[2].EndPoint);
            Run(session, "U");
            Assert.Single(All<DxfLine>(document.ModelSpace));
        }

        [Fact]
        public void Stretch_WithThreeDimensionalDisplacementAndTwoPoints_StretchesLineZAndUndoes()
        {
            CadDocument document = Blank();
            var line = new DxfLine(new GeoPoint3(0.0, 0.0, 5.0), new GeoPoint3(10.0, 10.0, 7.0));
            document.Database.ModelSpace.AppendEntity(line);
            string handle = line.Handle;
            document.Regen();
            CadCommandSession session = Session(document);

            DxfLine Current() => (DxfLine)document.FindEntity(handle);

            // Crossing window 12,12..8,8 holds only EndPoint (10,10,7).
            Run(session, "STRETCH", "C", "12,12", "8,8", Enter, "5,0,3", Enter);
            AssertPoint3(new GeoPoint3(0.0, 0.0, 5.0), Current().StartPoint);
            AssertPoint3(new GeoPoint3(15.0, 10.0, 10.0), Current().EndPoint);
            Run(session, "U");
            AssertPoint3(new GeoPoint3(0.0, 0.0, 5.0), Current().StartPoint);
            AssertPoint3(new GeoPoint3(10.0, 10.0, 7.0), Current().EndPoint);

            // Two 3D points: base 0,0,0 -> second 5,0,3.
            Run(session, "STRETCH", "C", "12,12", "8,8", Enter, "0,0,0", "5,0,3");
            AssertPoint3(new GeoPoint3(0.0, 0.0, 5.0), Current().StartPoint);
            AssertPoint3(new GeoPoint3(15.0, 10.0, 10.0), Current().EndPoint);
            Run(session, "U");
            AssertPoint3(new GeoPoint3(10.0, 10.0, 7.0), Current().EndPoint);

            // Explicit Displacement keyword: 5,0,3.
            Run(session, "STRETCH", "C", "12,12", "8,8", Enter, "D", "5,0,3");
            AssertPoint3(new GeoPoint3(0.0, 0.0, 5.0), Current().StartPoint);
            AssertPoint3(new GeoPoint3(15.0, 10.0, 10.0), Current().EndPoint);
            Run(session, "U");
            AssertPoint3(new GeoPoint3(10.0, 10.0, 7.0), Current().EndPoint);

            // Whole-entity crossing window moves both endpoints in 3D.
            Run(session, "STRETCH", "C", "12,12", "-2,-2", Enter, "5,0,3", Enter);
            AssertPoint3(new GeoPoint3(5.0, 0.0, 8.0), Current().StartPoint);
            AssertPoint3(new GeoPoint3(15.0, 10.0, 10.0), Current().EndPoint);
            Run(session, "U");
            AssertPoint3(new GeoPoint3(0.0, 0.0, 5.0), Current().StartPoint);
            AssertPoint3(new GeoPoint3(10.0, 10.0, 7.0), Current().EndPoint);

            // Planar LWPolyline vertex stretch keeps Elevation = 0 (matches AutoCAD 2021).
            Run(session, "PLINE", "0,0", "10,0", Enter);
            DxfPolyline pline = All<DxfPolyline>(document.ModelSpace).Single();
            string plHandle = pline.Handle;
            Run(session, "STRETCH", "C", "12,2", "8,-2", Enter, "5,0,3", Enter);
            DxfPolyline stretchedPline = (DxfPolyline)document.FindEntity(plHandle);
            Assert.Equal(0.0, stretchedPline.Elevation, 6);
            Assert.Equal(15.0, stretchedPline.GetPoint2dAt(1).X, 6);
        }

        [Fact]
        public void MoveAndCopy_SnappedBaseFollowedByRelativePoint_PreservesZAndLastPoint()
        {
            CadDocument document = Blank();
            var line = new DxfLine(new GeoPoint3(0.0, 0.0, 5.0), new GeoPoint3(10.0, 0.0, 5.0));
            document.Database.ModelSpace.AppendEntity(line);
            string handle = line.Handle;
            document.Regen();
            CadCommandSession session = Session(document);

            DxfLine Current() => (DxfLine)document.FindEntity(handle);

            // AutoCAD 2021 [A_SNAP_BASE_REL_SECOND]: endpoint snap on (0,0,5), then @10,0 keeps Z=5 and LASTPOINT=(10,0,5).
            Assert.True(session.Feed("MOVE"));
            Assert.True(session.FeedSelection(new[] { handle }));
            Assert.True(session.Feed(string.Empty));
            Assert.True(session.Feed(new CadSnapResult(CadSnapKind.Endpoint, new GeoPoint2(0.0, 0.0), handle), false));
            Assert.True(session.Feed("@10,0"));
            Assert.False(session.IsRunning);
            AssertPoint3(new GeoPoint3(10.0, 0.0, 5.0), Current().StartPoint);
            AssertPoint3(new GeoPoint3(20.0, 0.0, 5.0), Current().EndPoint);
            AssertPoint3(new GeoPoint3(10.0, 0.0, 5.0), PointVar(session, "LASTPOINT"));

            Run(session, "U");
            AssertPoint3(new GeoPoint3(0.0, 0.0, 5.0), Current().StartPoint);

            // COPY with snapped base on (0,0,5) then @10,0 also keeps Z=5.
            Assert.True(session.Feed("COPY"));
            Assert.True(session.FeedSelection(new[] { handle }));
            Assert.True(session.Feed(string.Empty));
            Assert.True(session.Feed(new CadSnapResult(CadSnapKind.Endpoint, new GeoPoint2(0.0, 0.0), handle), false));
            Assert.True(session.Feed("@10,0"));
            Assert.True(session.Feed(string.Empty));
            Assert.False(session.IsRunning);
            DxfLine[] lines = All<DxfLine>(document.ModelSpace).ToArray();
            Assert.Equal(2, lines.Length);
            AssertPoint3(new GeoPoint3(10.0, 0.0, 5.0), lines[1].StartPoint);
            AssertPoint3(new GeoPoint3(20.0, 0.0, 5.0), lines[1].EndPoint);

            Run(session, "U");
            Assert.Single(All<DxfLine>(document.ModelSpace));

            // AutoCAD 2021 [B_SNAP_BASE_ABS2D_SECOND]: snapped base at Z=5 then absolute 2D 20,0 drops to Z=0.
            Assert.True(session.Feed("MOVE"));
            Assert.True(session.FeedSelection(new[] { handle }));
            Assert.True(session.Feed(string.Empty));
            Assert.True(session.Feed(new CadSnapResult(CadSnapKind.Endpoint, new GeoPoint2(0.0, 0.0), handle), false));
            Assert.True(session.Feed("20,0"));
            Assert.False(session.IsRunning);
            AssertPoint3(new GeoPoint3(20.0, 0.0, 0.0), Current().StartPoint);
            AssertPoint3(new GeoPoint3(30.0, 0.0, 0.0), Current().EndPoint);
        }

        [Fact]
        public void Stretch_DimLinearWithThreeDimensionalDisplacement_KeepsDimLineZ()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "DIMLINEAR", "0,0", "10,0", "5,5");
            string handle = All<DxfRotatedDimension>(document.ModelSpace).Single().Handle;

            DxfRotatedDimension Current() => (DxfRotatedDimension)document.FindEntity(handle);

            // AutoCAD 2021 [F1_DIM_STRETCH14]: crossing around group 14 only keeps group 10 Z=0 while moving group 14 Z=3.
            Run(session, "STRETCH", "C", "12,2", "8,-2", Enter, "5,0,3", Enter);
            AssertPoint3(new GeoPoint3(0.0, 0.0, 0.0), Current().XLine1Point);
            AssertPoint3(new GeoPoint3(15.0, 0.0, 3.0), Current().XLine2Point);
            AssertPoint3(new GeoPoint3(15.0, 5.0, 0.0), Current().DimLinePoint);

            Run(session, "U");
            AssertPoint3(new GeoPoint3(10.0, 0.0, 0.0), Current().XLine2Point);
            AssertPoint3(new GeoPoint3(10.0, 5.0, 0.0), Current().DimLinePoint);

            // AutoCAD 2021 [F2_DIM]: crossing around both group 10 and group 14 still keeps group 10 Z=0.
            Run(session, "STRETCH", "C", "12,7", "8,-2", Enter, "5,0,3", Enter);
            AssertPoint3(new GeoPoint3(15.0, 0.0, 3.0), Current().XLine2Point);
            AssertPoint3(new GeoPoint3(15.0, 5.0, 0.0), Current().DimLinePoint);
        }

        [Fact]
        public void Stretch_PartiallySelectedArcWithThreeDimensionalDisplacement_MovesCenterZ()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "ARC", "0,0", "5,5", "10,0");
            string handle = All<DxfArc>(document.ModelSpace).Single().Handle;

            DxfArc Current() => (DxfArc)document.FindEntity(handle);

            // AutoCAD 2021 [E_ARC_STRETCH]: stretching end (10,0) by 5,0,3 gives C=(7.5, -3.125, 3), R=8.125, N=(0,0,1).
            Run(session, "STRETCH", "C", "12,2", "8,-2", Enter, "5,0,3", Enter);
            AssertPoint3(new GeoPoint3(7.5, -3.125, 3.0), Current().Center);
            Assert.Equal(8.125, Current().Radius, 6);
            AssertPoint3(
                new GeoPoint3(0.0, 0.0, 1.0),
                new GeoPoint3(Current().Normal.X, Current().Normal.Y, Current().Normal.Z)
            );

            Run(session, "U");
            AssertPoint3(new GeoPoint3(5.0, 0.0, 0.0), Current().Center);
            Assert.Equal(5.0, Current().Radius, 6);
        }

        [Fact]
        public void ZoomExtents_TiltedBlockWithBulgedPolyline_PreservesArcZExtremes()
        {
            double expected = 5.0 / Math.Sqrt(2.0);

            // Closed 2-bulge circle of radius 5 under normal (0,-1,1): Z range [-3.5355339, +3.5355339].
            DxfDatabase closedDb = CadTemplate.CreateMetric();
            var closedBlock = new DxfBlockTableRecord { Name = "ZBULGE_CLOSED", Units = closedDb.Insunits };
            closedDb.BlockTable.Add(closedBlock);
            var closedPoly = new DxfPolyline { Closed = true };
            closedPoly.AddVertexAt(0, new GeoPoint2(0.0, 0.0), 1.0, 0.0, 0.0);
            closedPoly.AddVertexAt(1, new GeoPoint2(10.0, 0.0), 1.0, 0.0, 0.0);
            closedBlock.AppendEntity(closedPoly);
            closedDb.ModelSpace.AppendEntity(
                new DxfBlockReference(GeoPoint3.Origin, closedBlock) { Normal = new GeoVector3(0.0, -1.0, 1.0) }
            );

            CadDocument closedDoc = CadDocument.From(closedDb, "tilted-bulge-closed.dxf");
            CadCommandSession closedSession = Session(closedDoc);
            Run(closedSession, "ZOOM", "E");
            AssertPoint3(new GeoPoint3(0.0, -expected, -expected), PointVar(closedSession, "EXTMIN"));
            AssertPoint3(new GeoPoint3(10.0, expected, expected), PointVar(closedSession, "EXTMAX"));

            // Open upper semicircle (10,0) bulge 1 to (0,0) under normal (0,-1,1): Z range [0, +3.5355339].
            DxfDatabase openDb = CadTemplate.CreateMetric();
            var openBlock = new DxfBlockTableRecord { Name = "ZBULGE_OPEN", Units = openDb.Insunits };
            openDb.BlockTable.Add(openBlock);
            var openPoly = new DxfPolyline { Closed = false };
            openPoly.AddVertexAt(0, new GeoPoint2(10.0, 0.0), 1.0, 0.0, 0.0);
            openPoly.AddVertexAt(1, new GeoPoint2(0.0, 0.0), 0.0, 0.0, 0.0);
            openBlock.AppendEntity(openPoly);
            openDb.ModelSpace.AppendEntity(
                new DxfBlockReference(GeoPoint3.Origin, openBlock) { Normal = new GeoVector3(0.0, -1.0, 1.0) }
            );

            string openPath = Path.Combine(_folder, "tilted-bulge-open.dxf");
            openDb.Save(openPath);
            CadDocument openDoc = CadDocument.Open(openPath);
            CadCommandSession openSession = Session(openDoc);
            Run(openSession, "ZOOM", "E");
            AssertPoint3(new GeoPoint3(0.0, 0.0, 0.0), PointVar(openSession, "EXTMIN"));
            AssertPoint3(new GeoPoint3(10.0, expected, expected), PointVar(openSession, "EXTMAX"));
        }

        private static CadCommandSession SessionWithElevatedLine(out CadDocument document)
        {
            document = Blank();
            var line = new DxfLine(new GeoPoint3(10.0, 0.0, 5.0), new GeoPoint3(20.0, 0.0, 5.0));
            document.Database.ModelSpace.AppendEntity(line);
            document.Regen();
            CadCommandSession session = Session(document);
            session.SnapAperture = 2.0;
            Run(session, "ZOOM", "E");
            return session;
        }

        private static void FeedTypedEnd(CadCommandSession session, string point)
        {
            Assert.True(session.FeedTyped("_end"));
            Assert.True(session.Feed(point));
        }

        [Fact]
        public void Line_UndoAfterSnappedPick_RestoresPreviousVertexZ()
        {
            CadCommandSession session = SessionWithElevatedLine(out CadDocument document);

            // AutoCAD 2021 G1: LINE 0,0 -> _end (10,0,5) -> U -> @5,0 gives end=(5,0,0) and LASTPOINT=(5,0,0).
            Assert.True(session.Feed("LINE"));
            Assert.True(session.Feed("0,0"));
            FeedTypedEnd(session, "10,0");
            Assert.True(session.Feed("U"));
            Assert.True(session.Feed("@5,0"));
            Assert.True(session.Feed(string.Empty));
            Assert.False(session.IsRunning);
            DxfLine drawn = All<DxfLine>(document.ModelSpace).Last();
            AssertPoint3(new GeoPoint3(0.0, 0.0, 0.0), drawn.StartPoint);
            AssertPoint3(new GeoPoint3(5.0, 0.0, 0.0), drawn.EndPoint);
            AssertPoint3(new GeoPoint3(5.0, 0.0, 0.0), PointVar(session, "LASTPOINT"));
        }

        [Fact]
        public void Line_TransparentIdSnap_RestoresLastPointZ()
        {
            CadCommandSession session = SessionWithElevatedLine(out CadDocument document);

            // AutoCAD 2021 G7: LINE 0,0 -> 'ID _end (10,0,5) -> @5,0 gives end=(5,0,0) and LASTPOINT=(5,0,0).
            Assert.True(session.Feed("LINE"));
            Assert.True(session.Feed("0,0"));
            Assert.True(session.Feed("'ID"));
            FeedTypedEnd(session, "10,0");
            Assert.True(session.Feed("@5,0"));
            Assert.True(session.Feed(string.Empty));
            Assert.False(session.IsRunning);
            DxfLine drawn = All<DxfLine>(document.ModelSpace).Last();
            AssertPoint3(new GeoPoint3(0.0, 0.0, 0.0), drawn.StartPoint);
            AssertPoint3(new GeoPoint3(5.0, 0.0, 0.0), drawn.EndPoint);
            AssertPoint3(new GeoPoint3(5.0, 0.0, 0.0), PointVar(session, "LASTPOINT"));
        }

        [Fact]
        public void Dist_TwoPointWithSnappedEnd_RestoresFirstPointThreeDimensionalLastPoint()
        {
            CadCommandSession session = SessionWithElevatedLine(out _);

            // AutoCAD 2021 G3: DIST 0,0 then _end (10,0,5) leaves LASTPOINT at (0,0,0).
            Assert.True(session.Feed("DIST"));
            Assert.True(session.Feed("0,0"));
            FeedTypedEnd(session, "10,0");
            Assert.False(session.IsRunning);
            AssertPoint3(new GeoPoint3(0.0, 0.0, 0.0), PointVar(session, "LASTPOINT"));

            // AutoCAD 2021 G5: DIST _end (10,0,5) then 0,0 leaves LASTPOINT at (10,0,5).
            Assert.True(session.Feed("DIST"));
            FeedTypedEnd(session, "10,0");
            Assert.True(session.Feed("0,0"));
            Assert.False(session.IsRunning);
            AssertPoint3(new GeoPoint3(10.0, 0.0, 5.0), PointVar(session, "LASTPOINT"));
        }

        [Fact]
        public void Pline_UndoAfterSnappedPick_RestoresPolylineElevationZ()
        {
            CadCommandSession session = SessionWithElevatedLine(out CadDocument document);

            // AutoCAD 2021 G6: PLINE 0,0 -> _end (10,0,5) -> U -> @5,0 gives LASTPOINT=(5,0,0) and elevation 0.
            Assert.True(session.Feed("PLINE"));
            Assert.True(session.Feed("0,0"));
            FeedTypedEnd(session, "10,0");
            Assert.True(session.Feed("U"));
            Assert.True(session.Feed("@5,0"));
            Assert.True(session.Feed(string.Empty));
            Assert.False(session.IsRunning);
            DxfPolyline drawn = All<DxfPolyline>(document.ModelSpace).Single();
            Assert.Equal(0.0, drawn.Elevation, 6);
            AssertPoint3(new GeoPoint3(5.0, 0.0, 0.0), PointVar(session, "LASTPOINT"));
        }

        [Fact]
        public void Line_RelativePointAfterSnappedStart_PreservesSnappedZ()
        {
            CadCommandSession session = SessionWithElevatedLine(out CadDocument document);

            // AutoCAD 2021 G2: LINE _end (10,0,5) -> @10,0 draws (10,0,5)-(20,0,5).
            Assert.True(session.Feed("LINE"));
            FeedTypedEnd(session, "10,0");
            Assert.True(session.Feed("@10,0"));
            Assert.True(session.Feed(string.Empty));
            Assert.False(session.IsRunning);
            DxfLine drawn = All<DxfLine>(document.ModelSpace).Last();
            AssertPoint3(new GeoPoint3(10.0, 0.0, 5.0), drawn.StartPoint);
            AssertPoint3(new GeoPoint3(20.0, 0.0, 5.0), drawn.EndPoint);
        }

        [Fact]
        public void Id_AfterSnappedPick_PreservesSnappedZInLastPointForNextLine()
        {
            CadCommandSession session = SessionWithElevatedLine(out CadDocument document);

            // AutoCAD 2021: ID _end (10,0,5) sets LASTPOINT=(10,0,5), then LINE @ @5,0 draws (10,0,5)-(15,0,5).
            Assert.True(session.Feed("ID"));
            FeedTypedEnd(session, "10,0");
            Assert.False(session.IsRunning);
            AssertPoint3(new GeoPoint3(10.0, 0.0, 5.0), PointVar(session, "LASTPOINT"));
            Run(session, "LINE", "@", "@5,0", Enter);
            DxfLine drawn = All<DxfLine>(document.ModelSpace).Last();
            AssertPoint3(new GeoPoint3(10.0, 0.0, 5.0), drawn.StartPoint);
            AssertPoint3(new GeoPoint3(15.0, 0.0, 5.0), drawn.EndPoint);
        }
    }
}

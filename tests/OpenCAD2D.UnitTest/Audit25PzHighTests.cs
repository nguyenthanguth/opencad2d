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
    public class Audit25PzHighTests
    {
        // #6a: RECTANG Area with Fillet and tiny resulting side must not throw InvalidOperationException in Normalize().
        [Fact]
        public void Rectangle_AreaWithFilletAndTinyOtherSide_RefusesWithoutThrowing()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            Run(
                session,
                "RECTANG",
                "F",
                "1",
                P(0, 0),
                "A",
                "0." + new string('0', 99) + "1",
                "L",
                "1" + new string('0', 100)
            );

            Assert.False(session.IsRunning);
            Assert.Equal(CadCommandOutcome.Completed, session.LastOutcome);
            Assert.Empty(All<DxfPolyline>(document.ModelSpace));
        }

        // #6b: RECTANG Area with huge side overflowing vertex coordinates must not throw ArgumentException.
        [Fact]
        public void Rectangle_AreaWithHugeRotatedSideOverflowingVertex_RefusesWithoutThrowing()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            Run(session, "RECTANG", P(1e308, 0), "A", "1" + new string('0', 308), "W", "1");

            Assert.False(session.IsRunning);
            Assert.Equal(CadCommandOutcome.Completed, session.LastOutcome);
            Assert.Empty(All<DxfPolyline>(document.ModelSpace));
        }

        // #14: SPLINEDIT Fit data -> Kink (CustomParameterization) followed by Tolerance / Close must not fail with NotSupportedException or TakeBack().
        [Fact]
        public void Splinedit_FitDataAfterKink_ToleranceAndCloseSucceedWithoutRollback()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "SPLINE", P(0, 0), P(10, 10), P(20, 0), Enter);
            DxfSpline before = Assert.Single(All<DxfSpline>(document.ModelSpace));
            int controlCountBefore = before.NumControlPoints;

            Run(session, "SPLINEDIT", new[] { before.Handle }, "F", "K", P(10, 10), Enter, "L", "0.1", "X", "X");

            Assert.False(session.IsRunning);
            Assert.DoesNotContain(session.History, line =>
                line.IndexOf("taken back", StringComparison.OrdinalIgnoreCase) >= 0
            );
            DxfSpline after = Assert.Single(All<DxfSpline>(document.ModelSpace));
            Assert.True(after.NumControlPoints >= controlCountBefore);
            Assert.Equal(0.1, after.FitData.FitTolerance, 6);
        }

        // #15a: SPLINEDIT Fit data -> Add picking seam point P0 of closed spline inserts after index 0 (before P1), not after duplicate closing seam.
        [Fact]
        public void Splinedit_ClosedFitAddAtStartPoint_InsertsInsideLoopAtIndexOne()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "SPLINE", P(0, 0), P(10, 0), P(10, 10), "C", Enter);
            DxfSpline spline = Assert.Single(All<DxfSpline>(document.ModelSpace));
            Assert.Equal(4, spline.NumFitPoints);

            Run(session, "SPLINEDIT", new[] { spline.Handle }, "F", "A", P(0, 0), P(5, 5), Enter, Enter, "X", "X");

            Assert.False(session.IsRunning);
            DxfSpline after = Assert.Single(All<DxfSpline>(document.ModelSpace));
            Assert.Equal(5, after.NumFitPoints);
            Assert.True(after.GetFitPointAt(1).IsEqualTo(new GeoPoint3(5, 5, 0), new Tolerance(1E-6, 1E-6)));
        }

        // #15b: SPLINEDIT Fit data -> Delete middle point between two equal fit points on open spline must not crash/TakeBack().
        [Fact]
        public void Splinedit_OpenThreePointWithEqualEnds_DeleteMiddleDoesNotFailAndRollback()
        {
            var database = new DxfDatabase("AC1027");
            var spline = new DxfSpline();
            spline.FitData = new DxfFitData(
                new[]
                {
                    new GeoPoint3(0, 0, 0),
                    new GeoPoint3(10, 0, 0),
                    new GeoPoint3(0, 0, 0),
                    new GeoPoint3(20, 0, 0),
                },
                3,
                1E-10
            );
            database.ModelSpace.AppendEntity(spline);
            CadDocument document = CadDocument.From(database, "spline-15b.dxf");
            CadCommandSession session = Session(document);
            Assert.False(spline.Closed);
            Assert.Equal(4, spline.NumFitPoints);

            Run(session, "SPLINEDIT", new[] { spline.Handle }, "F", "D", P(10, 0), Enter, "X", "X");

            Assert.False(session.IsRunning);
            Assert.Equal(CadCommandOutcome.Completed, session.LastOutcome);
            Assert.DoesNotContain(session.History, line =>
                line.IndexOf("taken back", StringComparison.OrdinalIgnoreCase) >= 0
            );
            Assert.Equal(4, Assert.Single(All<DxfSpline>(document.ModelSpace)).NumFitPoints);
        }

        // #28: PEDIT Multiple -> Fit skips 1-vertex polyline without throwing and rolling back valid polylines in the batch.
        [Fact]
        public void Pedit_MultipleFitWithOneVertexPolyline_FitsValidPolylineWithoutRollback()
        {
            var database = new DxfDatabase("AC1027");
            var single = new DxfPolyline();
            single.AddVertexAt(0, new GeoPoint2(0, 0), 0.0, 0.0, 0.0);
            database.ModelSpace.AppendEntity(single);

            var valid = new DxfPolyline();
            valid.AddVertexAt(0, new GeoPoint2(0, 10), 0.0, 0.0, 0.0);
            valid.AddVertexAt(1, new GeoPoint2(10, 20), 0.0, 0.0, 0.0);
            valid.AddVertexAt(2, new GeoPoint2(20, 10), 0.0, 0.0, 0.0);
            database.ModelSpace.AppendEntity(valid);

            CadDocument document = CadDocument.From(database, "pedit-fit.dxf");
            CadCommandSession session = Session(document);

            Run(session, "PEDIT", "M", new[] { single.Handle, valid.Handle }, Enter, "F", "X");

            Assert.False(session.IsRunning);
            Assert.DoesNotContain(session.History, line =>
                line.IndexOf("taken back", StringComparison.OrdinalIgnoreCase) >= 0
            );
            DxfPolyline2d fitted = Assert.Single(All<DxfPolyline2d>(document.ModelSpace));
            Assert.Equal(DxfPoly2dType.FitCurvePoly, fitted.PolyType);
        }

        // #29: REGION with an open 0-vertex DxfPolyline2d must not throw InvalidOperationException.
        [Fact]
        public void Region_WithZeroVertexOpenPolyline2d_DoesNotThrow()
        {
            var database = new DxfDatabase("AC1027");
            var emptyHeavy = new DxfPolyline2d();
            database.ModelSpace.AppendEntity(emptyHeavy);

            CadDocument document = CadDocument.From(database, "region-empty-poly2d.dxf");
            CadCommandSession session = Session(document);

            Run(session, "REGION", new[] { emptyHeavy.Handle }, Enter);

            Assert.False(session.IsRunning);
            Assert.Equal(CadCommandOutcome.Completed, session.LastOutcome);
            Assert.Empty(All<DxfUnknownEntity>(document.ModelSpace));
        }

        // #30: SETBYLAYER with a dangling ByLayer entry in PlotStyleNameDictionary must not throw NullReferenceException.
        [Fact]
        public void SetByLayer_WithDanglingMaterialDictionaryEntry_DoesNotThrowNullReference()
        {
            var db = new DxfDatabase("AC1027");
            db.SetHeader("$PSTYLEMODE", new DxfTypedValue(290, "0"));
            var line = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0));
            db.ModelSpace.AppendEntity(line);
            string text = db.ToText();

            // Inject a dangling "ByLayer" entry (handle FFFF not present in OBJECTS) into ACAD_PLOTSTYLENAME and code 390 on the line.
            int lineStart = text.IndexOf("\n  5\n" + line.Handle + "\n", StringComparison.Ordinal);
            int lineAcDb = text.IndexOf("100\nAcDbLine\n", lineStart, StringComparison.Ordinal);
            text = text.Insert(lineAcDb, "390\nABCD\n");
            string pstyleHandle = db.PlotStyleNameDictionary.Handle;
            int pstyleStart = text.IndexOf("\n  5\n" + pstyleHandle + "\n", StringComparison.Ordinal);
            int pstyleDictEnd = text.IndexOf("\n  0\n", pstyleStart + 1, StringComparison.Ordinal);
            text = text.Insert(pstyleDictEnd, "\n  3\nByLayer\n350\nFFFF");

            CadDocument document = CadDocument.From(DxfDatabase.Parse(text), "setbylayer-dangling.dxf");
            CadCommandSession session = Session(document);

            Run(session, "SETBYLAYER", new[] { line.Handle }, Enter, "Y", "Y");

            Assert.False(session.IsRunning);
            Assert.Equal(CadCommandOutcome.Completed, session.LastOutcome);
            Assert.Contains("1 object modified.", session.History);
        }

        // #31: -IMAGEADJUST invalid input followed by Enter must keep offered value, not overwrite it with invalid/0.
        [Fact]
        public void ImageAdjust_InvalidValueThenEnter_KeepsOfferedBrightness()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "opencad2d-a25pz-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            try
            {
                string pngPath = Path.Combine(tempDir, "sample.png");
                // Minimal 1x1 PNG.
                File.WriteAllBytes(
                    pngPath,
                    Convert.FromBase64String(
                        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII="
                    )
                );

                CadDocument document = Blank();
                CadCommandSession session = Session(document);
                Run(session, "-IMAGE", "A", pngPath, P(0, 0), "1", "0");
                DxfRasterImage image = Assert.Single(All<DxfRasterImage>(document.ModelSpace));
                Assert.Equal((byte)50, image.Brightness);

                // (a) Out-of-range 200 then Enter must NOT throw ArgumentOutOfRangeException and must keep 50.
                Run(session, "-IMAGEADJUST", new[] { image.Handle }, Enter, "B", "200", Enter);
                Assert.False(session.IsRunning);
                Assert.Equal((byte)50, ((DxfRasterImage)document.FindEntity(image.Handle)).Brightness);

                // (b) Non-numeric "abc" then Enter must NOT reset Brightness to 0; must keep 50.
                Run(session, "-IMAGEADJUST", new[] { image.Handle }, Enter, "B", "abc", Enter);
                Assert.False(session.IsRunning);
                Assert.Equal((byte)50, ((DxfRasterImage)document.FindEntity(image.Handle)).Brightness);
            }
            finally
            {
                if (Directory.Exists(tempDir))
                {
                    Directory.Delete(tempDir, true);
                }
            }
        }

        // #32: ISOLATEOBJECTS selecting objects on both locked and unlocked layers keeps both visible (as AutoCAD 2021 does).
        [Fact]
        public void IsolateObjects_SelectingObjectOnLockedLayer_KeepsItVisible()
        {
            var database = new DxfDatabase("AC1027");
            var lockedLayer = new DxfLayerTableRecord { Name = "L1", IsLocked = true };
            database.LayerTable.Add(lockedLayer);

            var lineA = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)) { Layer = "L1" };
            var lineB = new DxfLine(new GeoPoint3(0, 10, 0), new GeoPoint3(10, 10, 0)) { Layer = "0" };
            database.ModelSpace.AppendEntity(lineA);
            database.ModelSpace.AppendEntity(lineB);

            CadDocument document = CadDocument.From(database, "isolate-locked.dxf");
            CadCommandSession session = Session(document);

            Run(session, "ISOLATEOBJECTS", new[] { lineA.Handle, lineB.Handle }, Enter);

            Assert.False(session.IsRunning);
            Assert.True(((DxfLine)document.FindEntity(lineA.Handle)).Visible);
            Assert.True(((DxfLine)document.FindEntity(lineB.Handle)).Visible);
        }

        // #51: TXT2MTXT with Settings -> Order = Selection orders texts by PickOrder, not SortedSet Handles.
        [Fact]
        public void Txt2Mtxt_OrderBySelection_UsesPickOrderInsteadOfHandleOrder()
        {
            var database = new DxfDatabase("AC1027");
            var first = new DxfDBText
            {
                Position = new GeoPoint3(0, 10, 0),
                Height = 2.5,
                TextString = "one",
            };
            var second = new DxfDBText
            {
                Position = new GeoPoint3(0, 0, 0),
                Height = 2.5,
                TextString = "two",
            };
            database.ModelSpace.AppendEntity(first);
            database.ModelSpace.AppendEntity(second);

            CadDocument document = CadDocument.From(database, "txt2mtxt-order.dxf");
            CadCommandSession session = Session(document);

            // Set Order = Selection via Settings (width, paragraphs, erase, order), then pick second first and first second.
            Run(
                session,
                "TXT2MTXT",
                "S",
                Enter,
                Enter,
                Enter,
                "S",
                new[] { second.Handle },
                new[] { first.Handle },
                Enter
            );

            Assert.False(session.IsRunning);
            DxfMText combined = Assert.Single(All<DxfMText>(document.ModelSpace));
            Assert.Equal("two\\Pone", combined.Contents);
        }
    }
}

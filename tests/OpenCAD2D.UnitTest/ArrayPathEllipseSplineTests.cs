using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dwg;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Associative ARRAYPATH along ELLIPSE (full and elliptical arc) and SPLINE (open, closed periodic, closed
    /// non-periodic and rational) paths, ARRAYEDIT, grip-stretching of the path, and DXF/DWG round-trip, pinned to
    /// AutoCAD 2021 (measured with headless accoreconsole).
    /// </summary>
    public class ArrayPathEllipseSplineTests
    {
        private static CadCommandSession Start(CadDocument document, params object[] inputs)
        {
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            return Run(session, inputs);
        }

        private static CadDocument WithCurve(DxfCurve path, out string lineHandle, out string pathHandle)
        {
            var database = new DxfDatabase("AC1027");
            var source = new DxfLine(new GeoPoint3(0.0, 0.0, 0.0), new GeoPoint3(10.0, 0.0, 0.0));
            database.ModelSpace.AppendEntity(source);
            database.ModelSpace.AppendEntity(path);
            lineHandle = source.Handle;
            pathHandle = path.Handle;
            return CadDocument.From(database, "arrpe.dxf");
        }

        private static DxfBlockReference TheArray(CadDocument document) =>
            All<DxfBlockReference>(document.ModelSpace).Single();

        private static CadAssocArray Read(CadDocument document, out List<CadArrayItem> items)
        {
            DxfBlockReference insert = TheArray(document);
            CadArrays.Record record = CadArrays.Find(document.Database, insert);
            Assert.NotNull(record);
            return CadArrays.ReadArray(document, record, out items);
        }

        private static void Near(double expected, double actual, double tol = 1E-6) =>
            Assert.InRange(actual, expected - tol, expected + tol);

        private static double Wrap(double angle)
        {
            double twoPi = 2.0 * Math.PI;
            angle %= twoPi;
            return angle < 0.0 ? angle + twoPi : angle;
        }

        private static void NearAngle(double expectedRad, double actualRad, double tol = 1E-6)
        {
            double diff = Math.Abs(Wrap(actualRad - expectedRad));
            if (diff > Math.PI)
            {
                diff = 2.0 * Math.PI - diff;
            }

            Assert.True(diff <= tol, $"Expected angle {expectedRad:F8}, actual {actualRad:F8} (diff {diff:E3}).");
        }

        private static List<KeyValuePair<int, string>> EdgeGroups(CadDocument document)
        {
            string[] lines = document.Database.ToText().Replace("\r", string.Empty).Split('\n');
            var groups = new List<KeyValuePair<int, string>>();
            bool inside = false;

            for (int i = 0; i + 1 < lines.Length; i += 2)
            {
                if (!int.TryParse(lines[i].Trim(), out int code))
                {
                    continue;
                }

                string value = lines[i + 1].Trim();

                if (code == 0)
                {
                    if (inside)
                    {
                        break;
                    }

                    inside = value == "ACDBASSOCEDGEACTIONPARAM";
                    continue;
                }

                if (inside)
                {
                    groups.Add(new KeyValuePair<int, string>(code, value));
                }
            }

            return groups;
        }

        private static int FindGrip(CadDocument document, string handle, double x, double y)
        {
            IReadOnlyList<CadGrip> grips = CadGrips.Of(document.FindEntity(handle));
            var target = new GeoPoint2(x, y);

            for (int i = 0; i < grips.Count; i++)
            {
                if (grips[i].Point.DistanceTo(target) < 1E-6)
                {
                    return i;
                }
            }

            return -1;
        }

        private static void AtRot(CadArrayItem item, double x, double y, double rotRad, double tol = 1E-6)
        {
            Near(x, item.Matrix[0, 3], tol);
            Near(y, item.Matrix[1, 3], tol);
            Near(0.0, item.Matrix[2, 3], tol);
            double actualRot = Math.Atan2(item.Matrix[1, 0], item.Matrix[0, 0]);
            NearAngle(rotRad, actualRot, tol);
        }

        /// <summary>Open cubic spline through (0,100), (50,150), (100,100), (150,150), matching AutoCAD SPLINE.</summary>
        private static DxfSpline OpenFitSpline()
        {
            var database = new DxfDatabase("AC1027");
            CadDocument temp = CadDocument.From(database, "fit.dxf");
            Start(temp, "SPLINE", P(0, 100), P(50, 150), P(100, 100), P(150, 150), Enter);
            return (DxfSpline)All<DxfSpline>(temp.ModelSpace).Single().Clone();
        }

        /// <summary>Closed periodic cubic spline through (0,0), (100,0), (100,60), (0,60), matching AutoCAD SPLINE Close.</summary>
        private static DxfSpline ClosedFitSpline()
        {
            var database = new DxfDatabase("AC1027");
            CadDocument temp = CadDocument.From(database, "cfit.dxf");
            Start(temp, "SPLINE", P(0, 0), P(100, 0), P(100, 60), P(0, 60), "C");
            return (DxfSpline)All<DxfSpline>(temp.ModelSpace).Single().Clone();
        }

        private static DxfEllipse FullEllipse() =>
            new DxfEllipse(
                new GeoPoint3(100.0, 100.0, 0.0),
                new GeoVector3(0.0, 0.0, 1.0),
                new GeoVector3(50.0, 0.0, 0.0),
                0.5,
                0.0,
                2.0 * Math.PI
            );

        private static DxfEllipse RotatedEllipticalArc() =>
            new DxfEllipse(
                new GeoPoint3(100.0, 100.0, 0.0),
                new GeoVector3(0.0, 0.0, 1.0),
                new GeoVector3(40.0, 30.0, 0.0),
                0.5,
                30.0 * Math.PI / 180.0,
                210.0 * Math.PI / 180.0
            );

        [Fact]
        public void FullEllipse_AssociativeMeasure_MatchesAutoCad2021AndRoundTripsDxfAndDwg()
        {
            CadDocument document = WithCurve(FullEllipse(), out string line, out string path);
            string start = document.Database.ToText();

            CadCommandSession session = Start(
                document,
                "ARRAYPATH",
                new[] { line },
                Enter,
                P(100, 125),
                "AS",
                "Y",
                "I",
                "60",
                Enter,
                Enter
            );

            Assert.DoesNotContain(session.History, h =>
                h.IndexOf("separate objects", StringComparison.OrdinalIgnoreCase) >= 0
            );
            Assert.Empty(All<DxfLine>(document.ModelSpace));
            Assert.Single(All<DxfEllipse>(document.ModelSpace));

            CadAssocArray array = Read(document, out List<CadArrayItem> items);
            Assert.Equal(CadArrayKind.Path, array.Kind);
            Assert.False(array.Divide);
            Assert.True(array.FillPath);
            Assert.True(array.PathClosed);
            Assert.Equal(4, items.Count);

            // AutoCAD 2021 (ELL_PICK_POINT_100_125_M60):
            AtRot(items[0], 150.0, 100.0, 1.57079633);
            AtRot(items[1], 100.55279856, 124.99847202, 3.13606439);
            AtRot(items[2], 50.04879118, 101.10416681, 4.62419870);
            AtRot(items[3], 98.34167192, 75.01375404, 6.26659442);

            // RowProfile edge uses AcGe::kEllipArc3d (90 = 17).
            CadArrays.Record record = CadArrays.Find(document.Database, TheArray(document));
            Assert.Equal(path, record.PathHandle);
            Assert.Contains(EdgeGroups(document), g => g.Key == 90 && g.Value == "17");

            // DXF round-trip preserves associativity and exact items.
            string dxfText = document.Database.ToText();
            CadDocument reopened = CadDocument.From(DxfDatabase.Parse(dxfText), "reopened.dxf");
            CadAssocArray reopenedArray = Read(reopened, out List<CadArrayItem> reopenedItems);
            Assert.Equal(4, reopenedItems.Count);
            AtRot(reopenedItems[1], 100.55279856, 124.99847202, 3.13606439);
            Assert.Equal(CadArrayKind.Path, reopenedArray.Kind);

            // DWG round-trip preserves the picture (INSERT with 4 item INSERTs + path ellipse).
            string dwgPath = Path.Combine(Path.GetTempPath(), "arrpe-ell-" + Guid.NewGuid().ToString("N") + ".dwg");
            try
            {
                DwgWriter.Write(document.Database, dwgPath);
                DxfDatabase fromDwg = DwgReader.Open(dwgPath);
                DxfBlockReference dwgInsert = fromDwg.ModelSpace.OfType<DxfBlockReference>().Single();
                Assert.Equal(4, dwgInsert.BlockTableRecord.OfType<DxfBlockReference>().Count());
                Assert.Single(fromDwg.ModelSpace.OfType<DxfEllipse>());
            }
            finally
            {
                File.Delete(dwgPath);
            }

            Assert.True(document.Undo());
            Assert.Equal(start, document.Database.ToText());
        }

        [Fact]
        public void FullEllipse_DivideAlignOffAndTangentVector_MatchAutoCad2021()
        {
            // Divide 4, Align Yes (ELL_DIV4_ALIGNY)
            CadDocument d1 = WithCurve(FullEllipse(), out string l1, out _);
            Start(d1, "ARRAYPATH", new[] { l1 }, Enter, P(100, 125), "AS", "Y", "M", "D", "I", "4", Enter);
            Read(d1, out List<CadArrayItem> items1);
            Assert.Equal(4, items1.Count);
            AtRot(items1[0], 150.0, 100.0, 1.57079633);
            AtRot(items1[1], 100.0, 125.0, 3.14159265);
            AtRot(items1[2], 50.0, 100.0, 4.71238898);
            AtRot(items1[3], 100.0, 75.0, 0.0);

            // Divide 4, Align No (ELL_DIV4_ALIGNN)
            CadDocument d2 = WithCurve(FullEllipse(), out string l2, out _);
            Start(d2, "ARRAYPATH", new[] { l2 }, Enter, P(100, 125), "AS", "Y", "M", "D", "I", "4", "A", "N", Enter);
            CadAssocArray arr2 = Read(d2, out List<CadArrayItem> items2);
            Assert.False(arr2.Align);
            AtRot(items2[0], 150.0, 100.0, 1.57079633);
            AtRot(items2[1], 100.0, 125.0, 1.57079633);
            AtRot(items2[2], 50.0, 100.0, 1.57079633);
            AtRot(items2[3], 100.0, 75.0, 1.57079633);

            // Divide 4, Tangent Vector 90 deg (0,0 -> 0,10): first angle is pi/2, so delta = 0, pi/2, pi, 3pi/2.
            CadDocument d3 = WithCurve(FullEllipse(), out string l3, out _);
            Start(
                d3,
                "ARRAYPATH",
                new[] { l3 },
                Enter,
                P(100, 125),
                "AS",
                "Y",
                "M",
                "D",
                "I",
                "4",
                "T",
                P(0, 0),
                P(0, 10),
                Enter
            );
            CadAssocArray arr3 = Read(d3, out List<CadArrayItem> items3);
            Assert.Equal(CadPathTangent.Vector, arr3.Tangent);
            AtRot(items3[0], 150.0, 100.0, 0.0);
            AtRot(items3[1], 100.0, 125.0, Math.PI / 2.0);
            AtRot(items3[2], 50.0, 100.0, Math.PI);
            AtRot(items3[3], 100.0, 75.0, 3.0 * Math.PI / 2.0);
        }

        [Fact]
        public void EllipticalArc_MeasureDivideFromEndAndNegNormal_MatchAutoCad2021()
        {
            // Quarter elliptical arc 0..90 deg Divide 4 (ELLARC_0_90_DIV4)
            var quarter = new DxfEllipse(
                new GeoPoint3(100.0, 100.0, 0.0),
                new GeoVector3(0.0, 0.0, 1.0),
                new GeoVector3(50.0, 0.0, 0.0),
                0.5,
                0.0,
                Math.PI / 2.0
            );
            CadDocument d1 = WithCurve(quarter, out string l1, out _);
            Start(d1, "ARRAYPATH", new[] { l1 }, Enter, P(150, 100), "AS", "Y", "M", "D", "I", "4", Enter);
            Read(d1, out List<CadArrayItem> items1);
            Assert.Equal(4, items1.Count);
            AtRot(items1[0], 150.0, 100.0, 1.57079633);
            AtRot(items1[1], 138.81500925, 115.75908513, 2.58966829);
            AtRot(items1[2], 120.03660544, 122.90488181, 2.92628877);
            AtRot(items1[3], 100.0, 125.0, 3.14159265);

            // Rotated elliptical arc Measure 40 from start (ELLARC_START_M40)
            CadDocument d2 = WithCurve(RotatedEllipticalArc(), out string l2, out _);
            Start(d2, "ARRAYPATH", new[] { l2 }, Enter, P(114.8472, 134.7582), "AS", "Y", "I", "40", Enter, Enter);
            Read(d2, out List<CadArrayItem> items2);
            Assert.Equal(4, items2.Count);
            AtRot(items2[0], 114.84721264, 134.75818904, 3.37645591);
            AtRot(items2[1], 79.94452344, 115.94505795, 3.85032501);
            AtRot(items2[2], 57.74522747, 83.46862081, 4.51862259);
            AtRot(items2[3], 84.07502752, 64.99533680, 0.21463427);

            // Rotated elliptical arc Measure 40 from end (ELLARC_END_M40)
            CadDocument d3 = WithCurve(RotatedEllipticalArc(), out string l3, out _);
            Start(d3, "ARRAYPATH", new[] { l3 }, Enter, P(85.1528, 65.2418), "AS", "Y", "I", "40", Enter, Enter);
            CadAssocArray arr3 = Read(d3, out List<CadArrayItem> items3);
            Assert.True(arr3.FromEnd);
            Assert.Equal(4, items3.Count);
            AtRot(items3[0], 85.15278736, 65.24181096, 3.37645591);
            AtRot(items3[1], 57.55448404, 82.37967587, 1.41828347);
            AtRot(items3[2], 79.10924489, 115.22072779, 0.72003938);
            AtRot(items3[3], 113.77453864, 134.49043955, 0.25422025);

            // Mirrored elliptical arc with Normal = (0, 0, -1) (ELLARC_NEGZ_DIV4)
            var negZ = new DxfEllipse(
                new GeoPoint3(100.0, 100.0, 0.0),
                new GeoVector3(0.0, 0.0, -1.0),
                new GeoVector3(50.0, 0.0, 0.0),
                0.5,
                0.0,
                Math.PI / 2.0
            );
            CadDocument d4 = WithCurve(negZ, out string l4, out _);
            Start(d4, "ARRAYPATH", new[] { l4 }, Enter, P(150, 100), "AS", "Y", "M", "D", "I", "4", Enter);
            Read(d4, out List<CadArrayItem> items4);
            Assert.Equal(4, items4.Count);
            AtRot(items4[0], 150.0, 100.0, 4.71238898);
            AtRot(items4[1], 138.81500925, 84.24091487, 3.69351702);
            AtRot(items4[2], 120.03660544, 77.09511819, 3.35689654);
            AtRot(items4[3], 100.0, 75.0, 3.14159265);
        }

        [Fact]
        public void OpenSpline_MeasureDivideFromEndAlignOffAndTangent_MatchAutoCad2021()
        {
            // Measure 50 from start (SPLINE_OPEN_M50)
            CadDocument d1 = WithCurve(OpenFitSpline(), out string l1, out string p1);
            Start(d1, "ARRAYPATH", new[] { l1 }, Enter, P(0, 100), "AS", "Y", "I", "50", Enter, Enter);
            CadAssocArray arr1 = Read(d1, out List<CadArrayItem> items1);
            Assert.Equal(5, items1.Count);
            Assert.False(arr1.PathClosed);
            // AutoCAD 2021 (SPLINE_OPEN_M50); AutoCAD's NURBS paramAtLength has ~1e-4 quadrature error (its midpoint of this
            // symmetric spline is 74.999896 instead of exact 75.0), whereas GeometryHelper integrates to 1e-10.
            AtRot(items1[0], 0.0, 100.0, 1.03037683);
            AtRot(items1[1], 28.28573501, 141.10797696, 0.79852305, 3E-4);
            AtRot(items1[2], 68.57461114, 133.42570452, 5.38044438, 3E-4);
            AtRot(items1[3], 103.52690023, 99.31022861, 6.22212876, 3E-4);
            AtRot(items1[4], 138.93818396, 131.92459075, 1.00330152, 3E-4);

            // RowProfile edge uses AcGe::kNurbCurve3d (90 = 42).
            CadArrays.Record record = CadArrays.Find(d1.Database, TheArray(d1));
            Assert.Equal(p1, record.PathHandle);
            Assert.Contains(EdgeGroups(d1), g => g.Key == 90 && g.Value == "42");

            // Measure 50 from end (SPLINE_OPEN_FROMEND_M50)
            CadDocument d2 = WithCurve(OpenFitSpline(), out string l2, out _);
            Start(d2, "ARRAYPATH", new[] { l2 }, Enter, P(150, 150), "AS", "Y", "I", "50", Enter, Enter);
            CadAssocArray arr2 = Read(d2, out List<CadArrayItem> items2);
            Assert.True(arr2.FromEnd);
            Assert.Equal(5, items2.Count);
            AtRot(items2[0], 150.0, 150.0, 4.17196948);
            AtRot(items2[1], 121.71426499, 108.89202304, 3.94011570, 3E-4);
            AtRot(items2[2], 81.42538886, 116.57429548, 2.23885173, 3E-4);
            AtRot(items2[3], 46.47309977, 150.68977139, 3.08053610, 3E-4);
            AtRot(items2[4], 11.06181604, 118.07540925, 4.14489418, 3E-4);

            // Divide 5 Align Yes (SPLINE_OPEN_DIV5_ALIGNY)
            CadDocument d3 = WithCurve(OpenFitSpline(), out string l3, out _);
            Start(d3, "ARRAYPATH", new[] { l3 }, Enter, P(0, 100), "AS", "Y", "M", "D", "I", "5", Enter);
            Read(d3, out List<CadArrayItem> items3);
            Assert.Equal(5, items3.Count);
            AtRot(items3[0], 0.0, 100.0, 1.03037683);
            AtRot(items3[1], 32.15398409, 144.72508841, 0.69840397, 2E-4);
            AtRot(items3[2], 75.0, 125.0, 5.35589009, 2E-4);
            AtRot(items3[3], 117.84607090, 105.27495776, 0.69840563, 2E-4);
            AtRot(items3[4], 150.0, 150.0, 1.03037683);

            // Divide 5 Align No (SPLINE_OPEN_DIV5_ALIGNN)
            CadDocument d4 = WithCurve(OpenFitSpline(), out string l4, out _);
            Start(d4, "ARRAYPATH", new[] { l4 }, Enter, P(0, 100), "AS", "Y", "M", "D", "I", "5", "A", "N", Enter);
            Read(d4, out List<CadArrayItem> items4);
            AtRot(items4[0], 0.0, 100.0, 1.03037683);
            AtRot(items4[4], 150.0, 150.0, 1.03037683);
            NearAngle(1.03037683, Math.Atan2(items4[2].Matrix[1, 0], items4[2].Matrix[0, 0]));

            // Divide 5 Tangent Vector 90 deg (SPLINE_OPEN_DIV5_TANG90)
            CadDocument d5 = WithCurve(OpenFitSpline(), out string l5, out _);
            Start(
                d5,
                "ARRAYPATH",
                new[] { l5 },
                Enter,
                P(0, 100),
                "AS",
                "Y",
                "M",
                "D",
                "I",
                "5",
                "T",
                P(0, 0),
                P(0, 10),
                Enter
            );
            Read(d5, out List<CadArrayItem> items5);
            AtRot(items5[0], 0.0, 100.0, 5.74276581);
            AtRot(items5[4], 150.0, 150.0, 5.74276581);
        }

        [Fact]
        public void ClosedSplineAndRationalSpline_AssociativePathArray_MatchAutoCad2021()
        {
            // Closed periodic spline Measure 60 (SPLINE_CLOSED_M60)
            CadDocument d1 = WithCurve(ClosedFitSpline(), out string l1, out _);
            Start(d1, "ARRAYPATH", new[] { l1 }, Enter, P(100, 0), "AS", "Y", "I", "60", Enter, Enter);
            CadAssocArray arr1 = Read(d1, out List<CadArrayItem> items1);
            Assert.True(arr1.PathClosed);
            Assert.Equal(5, items1.Count);
            AtRot(items1[0], 0.0, 0.0, 5.36946392);
            AtRot(items1[1], 53.98409399, -20.73797280, 0.04790050, 1E-4);
            AtRot(items1[2], 104.24585774, 6.73277601, 1.09935163, 1E-4);
            AtRot(items1[3], 97.53147183, 62.91216927, 2.31920912, 1E-4);
            AtRot(items1[4], 42.20686677, 80.46702381, 3.23582594, 1E-4);

            // Closed periodic spline Divide 4 (SPLINE_CLOSED_DIV4_ALIGNY)
            CadDocument d2 = WithCurve(ClosedFitSpline(), out string l2, out _);
            Start(d2, "ARRAYPATH", new[] { l2 }, Enter, P(100, 0), "AS", "Y", "M", "D", "I", "4", Enter);
            Read(d2, out List<CadArrayItem> items2);
            Assert.Equal(4, items2.Count);
            AtRot(items2[0], 0.0, 0.0, 5.36946392);
            AtRot(items2[1], 81.18298153, -14.41432120, 0.42816281, 1E-4);
            AtRot(items2[2], 100.0, 60.0, 2.22787126, 1E-4);
            AtRot(items2[3], 18.81702852, 74.41432578, 3.56975529, 1E-4);

            // Rational degree-2 spline with weights (1, 2.5, 1)
            var rational = new DxfSpline(
                2,
                true,
                false,
                false,
                new[]
                {
                    new GeoPoint3(0.0, 100.0, 0.0),
                    new GeoPoint3(50.0, 200.0, 0.0),
                    new GeoPoint3(100.0, 100.0, 0.0),
                },
                new[] { 0.0, 0.0, 0.0, 1.0, 1.0, 1.0 },
                new[] { 1.0, 2.5, 1.0 },
                1E-10,
                1E-9
            );
            CadDocument d3 = WithCurve(rational, out string l3, out _);
            Start(d3, "ARRAYPATH", new[] { l3 }, Enter, P(0, 100), "AS", "Y", "M", "D", "I", "5", Enter);
            Read(d3, out List<CadArrayItem> items3);
            Assert.Equal(5, items3.Count);
            AtRot(items3[0], 0.0, 100.0, 1.10714872);
            AtRot(items3[2], 50.0, 171.42857143, 0.0);
            AtRot(items3[4], 100.0, 100.0, 5.17603659);
            Assert.Contains(EdgeGroups(d3), g => g.Key == 40 && g.Value == "2.5");
        }

        [Fact]
        public void ArrayEditAndGripStretchOfEllipseAndSplinePaths_UpdateAssociativeArray()
        {
            // 1. Full ellipse ARRAYEDIT + grip-stretch of major axis from (150,100) to (160,100)
            CadDocument dEll = WithCurve(FullEllipse(), out string lEll, out string pEll);
            Start(dEll, "ARRAYPATH", new[] { lEll }, Enter, P(100, 125), "AS", "Y", "I", "60", Enter, Enter);
            string arrEll = TheArray(dEll).Handle;
            Start(dEll, "ARRAYEDIT", new[] { arrEll }, "M", "D", "I", "5", "A", "N", "X");
            CadAssocArray afterEditEll = Read(dEll, out List<CadArrayItem> ellEditItems);
            Assert.True(afterEditEll.Divide);
            Assert.False(afterEditEll.Align);
            Assert.Equal(5, ellEditItems.Count);
            AtRot(ellEditItems[0], 150.0, 100.0, 1.57079633);
            AtRot(ellEditItems[1], 112.08017486, 124.25937641, 1.57079633);

            // Grip on the ellipse at the +major axis endpoint (150, 100).
            int majorGrip = FindGrip(dEll, pEll, 150.0, 100.0);
            Assert.True(majorGrip >= 0);
            CadEditResult stretchedEll = CadGrips.Drag(dEll, pEll, majorGrip, new GeoPoint2(160.0, 100.0));
            Assert.True(stretchedEll.Succeeded);
            Read(dEll, out List<CadArrayItem> ellStretchedItems);
            Assert.Equal(5, ellStretchedItems.Count);
            AtRot(ellStretchedItems[0], 160.0, 100.0, 1.57079633);

            // 2. Open spline ARRAYEDIT + grip-stretch of end fit point from (150,150) to (150,200)
            CadDocument dSp = WithCurve(OpenFitSpline(), out string lSp, out string pSp);
            Start(dSp, "ARRAYPATH", new[] { lSp }, Enter, P(0, 100), "AS", "Y", "I", "50", Enter, Enter);
            string arrSp = TheArray(dSp).Handle;
            Start(dSp, "ARRAYEDIT", new[] { arrSp }, "M", "D", "I", "4", "A", "N", "X");
            Read(dSp, out List<CadArrayItem> spEditItems);
            Assert.Equal(4, spEditItems.Count);
            AtRot(spEditItems[0], 0.0, 100.0, 1.03037683);
            AtRot(spEditItems[1], 48.97756713, 150.29928122, 1.03037683, 2E-4);
            AtRot(spEditItems[2], 101.02245174, 99.70071402, 1.03037683, 2E-4);
            AtRot(spEditItems[3], 150.0, 150.0, 1.03037683);

            int endGrip = FindGrip(dSp, pSp, 150.0, 150.0);
            Assert.True(endGrip >= 0);
            CadEditResult stretchedSp = CadGrips.Drag(dSp, pSp, endGrip, new GeoPoint2(150.0, 200.0));
            Assert.True(stretchedSp.Succeeded);
            Read(dSp, out List<CadArrayItem> spStretchedItems);
            Assert.Equal(4, spStretchedItems.Count);
            // AutoCAD 2021 (SPLINE_OPEN_AFTER_STRETCH); interior NURBS paramAtLength differs by ~4e-4 due to AutoCAD's quadrature.
            AtRot(spStretchedItems[0], 0.0, 100.0, 1.03178252);
            AtRot(spStretchedItems[1], 62.29557050, 142.15565548, 1.03178252, 5E-4);
            AtRot(spStretchedItems[2], 124.43490779, 114.59507856, 1.03178252, 5E-4);
            AtRot(spStretchedItems[3], 150.0, 200.0, 1.03178252);

            // 3. Measure FillPath = true grows item count when open spline is stretched longer (SP_M50_FILL_AFTER_STRETCH)
            CadDocument dFill = WithCurve(OpenFitSpline(), out string lFill, out string pFill);
            Start(dFill, "ARRAYPATH", new[] { lFill }, Enter, P(0, 100), "AS", "Y", "I", "50", Enter, Enter);
            Read(dFill, out List<CadArrayItem> fillBefore);
            Assert.Equal(5, fillBefore.Count);
            int fillEndGrip = FindGrip(dFill, pFill, 150.0, 150.0);
            Assert.True(CadGrips.Drag(dFill, pFill, fillEndGrip, new GeoPoint2(250.0, 150.0)).Succeeded);
            CadAssocArray fillAfterArr = Read(dFill, out List<CadArrayItem> fillAfter);
            Assert.Equal(7, fillAfter.Count);
            Assert.Equal(7, fillAfterArr.Items);
            AtRot(fillAfter[6], 236.77342314, 139.67605822, 0.65940226, 3E-4);
        }

        [Fact]
        public void ClosedEllipsePathDirectionZeroAndCrossingZeroEllipticalArc_RebuildAsAutoCad()
        {
            // Full ellipse with FromEnd = true (AutoCAD PathDirection = 0, ELL_PICK_POINT_100_75_M60):
            CadDocument dCw = WithCurve(FullEllipse(), out string lCw, out _);
            Start(dCw, "ARRAYPATH", new[] { lCw }, Enter, P(100, 125), "AS", "Y", "I", "60", Enter, Enter);
            string hCw = TheArray(dCw).Handle;
            Assert.True(CadArrays.Edit(dCw, hCw, a => a.FromEnd = true).Succeeded);
            CadAssocArray cwArr = Read(dCw, out List<CadArrayItem> cwItems);
            Assert.True(cwArr.FromEnd);
            Assert.Equal(4, cwItems.Count);
            AtRot(cwItems[0], 150.0, 100.0, 4.71238898);
            AtRot(cwItems[1], 100.55279856, 75.00152798, 3.14712092);
            AtRot(cwItems[2], 50.04879118, 98.89583319, 1.65898661);
            AtRot(cwItems[3], 98.34167192, 124.98624596, 0.01659089);

            // Elliptical arc crossing 0 deg (300..60 deg): EndParam > StartParam in RowProfile edge, and Divide 4 items.
            var crossing = new DxfEllipse(
                new GeoPoint3(100.0, 100.0, 0.0),
                new GeoVector3(0.0, 0.0, 1.0),
                new GeoVector3(50.0, 0.0, 0.0),
                0.5,
                300.0 * Math.PI / 180.0,
                60.0 * Math.PI / 180.0
            );
            CadDocument dCross = WithCurve(crossing, out string lCross, out _);
            Start(dCross, "ARRAYPATH", new[] { lCross }, Enter, P(125, 78.3494), "AS", "Y", "M", "D", "I", "4", Enter);
            Read(dCross, out List<CadArrayItem> crossItems);
            Assert.Equal(4, crossItems.Count);
            AtRot(crossItems[0], 113.86750491, 75.98077693, 0.14334757);
            AtRot(crossItems[1], 142.60187112, 86.91297802, 0.68311058);
            AtRot(crossItems[2], 142.60187112, 113.08702198, 2.45848208);
            // Unlike AutoCAD 2021's bug on non-zero StartParam Divide, our last item sits cleanly at EndPoint.
            AtRot(crossItems[3], 113.86750491, 124.01922307, 2.99824508);

            // Closed non-periodic CV spline Divide 4 (SPLINE_CLOSED_NONPER_DIV4)
            var closedCv = new DxfSpline(
                3,
                false,
                true,
                false,
                new[]
                {
                    new GeoPoint3(0.0, 0.0, 0.0),
                    new GeoPoint3(100.0, 0.0, 0.0),
                    new GeoPoint3(100.0, 60.0, 0.0),
                    new GeoPoint3(0.0, 60.0, 0.0),
                    new GeoPoint3(0.0, 0.0, 0.0),
                },
                new[] { 0.0, 0.0, 0.0, 0.0, 0.5, 1.0, 1.0, 1.0, 1.0 },
                null,
                1E-10,
                1E-9
            );
            CadDocument dCv = WithCurve(closedCv, out string lCv, out _);
            Start(dCv, "ARRAYPATH", new[] { lCv }, Enter, P(0, 0), "AS", "Y", "M", "D", "I", "4", Enter);
            Read(dCv, out List<CadArrayItem> cvItems);
            Assert.Equal(4, cvItems.Count);
            AtRot(cvItems[0], 0.0, 0.0, 0.0);
            AtRot(cvItems[1], 58.00231811, 5.05262687, 0.22387144, 2E-3);
            AtRot(cvItems[2], 79.90416454, 41.60702229, 2.46605816, 2E-3);
            AtRot(cvItems[3], 24.70445633, 49.21672717, 3.57794617, 2E-3);

            // And every item sits at exact true arc-length quarter of the spline (to 1e-9).
            double cvLen = closedCv.GetDistanceAtParameter(closedCv.EndParam);
            for (int k = 0; k < 4; k++)
            {
                GeoPoint3 exact = closedCv.GetPointAtDist(k * cvLen / 4.0);
                Near(exact.X, cvItems[k].Matrix[0, 3], 1E-9);
                Near(exact.Y, cvItems[k].Matrix[1, 3], 1E-9);
            }
        }
    }
}

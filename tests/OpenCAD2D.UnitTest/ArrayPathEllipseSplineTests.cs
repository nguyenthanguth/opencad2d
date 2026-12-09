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

        /// <summary>
        /// Pins every item of a spline path array to GeometryHelper's exact arc-length position and tangent (to 1e-9),
        /// alongside AutoCAD's looser spline quadrature checks.
        /// </summary>
        private static void PinExactSpline(
            DxfSpline spline,
            List<CadArrayItem> items,
            double[] distances,
            bool fromEnd,
            bool align = true
        )
        {
            double length = spline.GetDistanceAtParameter(spline.EndParam);
            Assert.Equal(distances.Length, items.Count);
            double firstAngle = 0.0;

            for (int k = 0; k < distances.Length; k++)
            {
                double at = Math.Min(Math.Max(fromEnd ? length - distances[k] : distances[k], 0.0), length);
                double t = spline.GetParameterAtDistance(at);
                GeoPoint3 pt = spline.GetPointAtParameter(t);
                GeoVector3 deriv = spline.GetFirstDerivative(t);
                double angle = fromEnd ? Math.Atan2(-deriv.Y, -deriv.X) : Math.Atan2(deriv.Y, deriv.X);

                if (k == 0)
                {
                    firstAngle = angle;
                }

                AtRot(items[k], pt.X, pt.Y, align ? angle : firstAngle, 1E-9);
            }
        }

        /// <summary>Open cubic spline through (0,100), (50,150), (100,100), (150,150), matching AutoCAD SPLINE.</summary>
        private static DxfSpline OpenFitSpline()
        {
            var database = new DxfDatabase("AC1027");
            CadDocument temp = CadDocument.From(database, "fit.dxf");
            Start(temp, "SPLINE", P(0, 100), P(50, 150), P(100, 100), P(150, 150), Enter);
            return (DxfSpline)All<DxfSpline>(temp.ModelSpace).Single().Clone();
        }

        /// <summary>Closed periodic cubic spline through (0,0), (100,0), (100,60), (0,60).</summary>
        private static DxfSpline ClosedFitSpline()
        {
            var spline = new DxfSpline();
            spline.FitData = new DxfFitData(
                new[]
                {
                    new GeoPoint3(0.0, 0.0, 0.0),
                    new GeoPoint3(100.0, 0.0, 0.0),
                    new GeoPoint3(100.0, 60.0, 0.0),
                    new GeoPoint3(0.0, 60.0, 0.0),
                },
                3,
                0.0
            )
            {
                Periodic = true,
            };
            return spline;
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
            DxfSpline open1 = OpenFitSpline();
            CadDocument d1 = WithCurve(open1, out string l1, out string p1);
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
            PinExactSpline(open1, items1, new[] { 0.0, 50.0, 100.0, 150.0, 200.0 }, fromEnd: false);
            // Literal 1e-9 pins guard against GeometryHelper arc-length drift independently of PinExactSpline.
            AtRot(items1[0], 0.0, 100.0, 1.030376826524, 1E-9);
            AtRot(items1[1], 28.285679571632, 141.107920047580, 0.798524268824, 1E-9);
            AtRot(items1[2], 68.574736437069, 133.425545733459, 5.380443391154, 1E-9);
            AtRot(items1[3], 103.527015990069, 99.310221536166, 6.222137331834, 1E-9);
            AtRot(items1[4], 138.938105464236, 131.924467606901, 1.003301121728, 1E-9);

            // RowProfile edge uses AcGe::kNurbCurve3d (90 = 42) with AutoCAD's AcArray capacity (6/8/8 for 6 control points).
            CadArrays.Record record = CadArrays.Find(d1.Database, TheArray(d1));
            Assert.Equal(p1, record.PathHandle);
            List<KeyValuePair<int, string>> edgeGroups = EdgeGroups(d1);
            Assert.Contains(edgeGroups, g => g.Key == 90 && g.Value == "42");
            int cpRun = edgeGroups.FindIndex(g => g.Key == 90 && g.Value == "6");
            Assert.True(cpRun >= 0 && cpRun + 2 < edgeGroups.Count);
            Assert.Equal("8", edgeGroups[cpRun + 1].Value);
            Assert.Equal("8", edgeGroups[cpRun + 2].Value);

            // Measure 50 from end (SPLINE_OPEN_FROMEND_M50)
            DxfSpline open2 = OpenFitSpline();
            CadDocument d2 = WithCurve(open2, out string l2, out _);
            Start(d2, "ARRAYPATH", new[] { l2 }, Enter, P(150, 150), "AS", "Y", "I", "50", Enter, Enter);
            CadAssocArray arr2 = Read(d2, out List<CadArrayItem> items2);
            Assert.True(arr2.FromEnd);
            Assert.Equal(5, items2.Count);
            AtRot(items2[0], 150.0, 150.0, 4.17196948);
            AtRot(items2[1], 121.71426499, 108.89202304, 3.94011570, 3E-4);
            AtRot(items2[2], 81.42538886, 116.57429548, 2.23885173, 3E-4);
            AtRot(items2[3], 46.47309977, 150.68977139, 3.08053610, 3E-4);
            AtRot(items2[4], 11.06181604, 118.07540925, 4.14489418, 3E-4);
            PinExactSpline(open2, items2, new[] { 0.0, 50.0, 100.0, 150.0, 200.0 }, fromEnd: true);

            // Divide 5 Align Yes (SPLINE_OPEN_DIV5_ALIGNY)
            DxfSpline open3 = OpenFitSpline();
            CadDocument d3 = WithCurve(open3, out string l3, out _);
            Start(d3, "ARRAYPATH", new[] { l3 }, Enter, P(0, 100), "AS", "Y", "M", "D", "I", "5", Enter);
            Read(d3, out List<CadArrayItem> items3);
            Assert.Equal(5, items3.Count);
            AtRot(items3[0], 0.0, 100.0, 1.03037683);
            AtRot(items3[1], 32.15398409, 144.72508841, 0.69840397, 2E-4);
            AtRot(items3[2], 75.0, 125.0, 5.35589009, 2E-4);
            AtRot(items3[3], 117.84607090, 105.27495776, 0.69840563, 2E-4);
            AtRot(items3[4], 150.0, 150.0, 1.03037683);
            double openLen = open3.GetDistanceAtParameter(open3.EndParam);
            PinExactSpline(
                open3,
                items3,
                new[] { 0.0, openLen * 0.25, openLen * 0.5, openLen * 0.75, openLen },
                fromEnd: false
            );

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
            DxfSpline closed1 = ClosedFitSpline();
            CadDocument d1 = WithCurve(closed1, out string l1, out _);
            Start(d1, "ARRAYPATH", new[] { l1 }, Enter, P(100, 0), "AS", "Y", "I", "60", Enter, Enter);
            CadAssocArray arr1 = Read(d1, out List<CadArrayItem> items1);
            Assert.True(arr1.PathClosed);
            Assert.Equal(5, items1.Count);
            AtRot(items1[0], 0.0, 0.0, 5.36946392);
            AtRot(items1[1], 53.98409399, -20.73797280, 0.04790050, 1E-4);
            AtRot(items1[2], 104.24585774, 6.73277601, 1.09935163, 1E-4);
            AtRot(items1[3], 97.53147183, 62.91216927, 2.31920912, 1E-4);
            AtRot(items1[4], 42.20686677, 80.46702381, 3.23582594, 1E-4);
            PinExactSpline(closed1, items1, new[] { 0.0, 60.0, 120.0, 180.0, 240.0 }, fromEnd: false);

            // Closed periodic spline Divide 4 (SPLINE_CLOSED_DIV4_ALIGNY)
            DxfSpline closed2 = ClosedFitSpline();
            CadDocument d2 = WithCurve(closed2, out string l2, out _);
            Start(d2, "ARRAYPATH", new[] { l2 }, Enter, P(100, 0), "AS", "Y", "M", "D", "I", "4", Enter);
            Read(d2, out List<CadArrayItem> items2);
            Assert.Equal(4, items2.Count);
            AtRot(items2[0], 0.0, 0.0, 5.36946392);
            AtRot(items2[1], 81.18298153, -14.41432120, 0.42816281, 1E-4);
            AtRot(items2[2], 100.0, 60.0, 2.22787126, 1E-4);
            AtRot(items2[3], 18.81702852, 74.41432578, 3.56975529, 1E-4);
            double closedLen = closed2.GetDistanceAtParameter(closed2.EndParam);
            PinExactSpline(
                closed2,
                items2,
                new[] { 0.0, closedLen * 0.25, closedLen * 0.5, closedLen * 0.75 },
                fromEnd: false
            );
            // Literal 1e-9 pins guard against GeometryHelper arc-length drift independently of PinExactSpline.
            AtRot(items2[0], 0.0, 0.0, 5.369463916096, 1E-9);
            AtRot(items2[1], 81.182887782395, -14.414363983447, 0.428161143794, 1E-9);
            AtRot(items2[2], 100.0, 60.0, 2.227871262507, 1E-9);
            AtRot(items2[3], 18.817112217605, 74.414363983447, 3.569753797384, 1E-9);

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

            // Elliptical arc crossing 0 deg (params 4.993423881887503..7.572946732471669, ratio 0.6): AutoCAD 2021
            // places all 4 Divide items cleanly from StartPoint to EndPoint (CROSS_300_60_R06_DIV4).
            var crossingR06 = new DxfEllipse(
                new GeoPoint3(100.0, 100.0, 0.0),
                new GeoVector3(0.0, 0.0, 1.0),
                new GeoVector3(50.0, 0.0, 0.0),
                0.6,
                0.0,
                2.0 * Math.PI
            );
            crossingR06.StartAngle = crossingR06.GetAngleAtParameter(4.993423881887503);
            crossingR06.EndAngle = crossingR06.GetAngleAtParameter(7.572946732471669);
            CadDocument dCrossR06 = WithCurve(crossingR06, out string lCrossR06, out _);
            Start(
                dCrossR06,
                "ARRAYPATH",
                new[] { lCrossR06 },
                Enter,
                P(113.8675, 71.1769),
                "AS",
                "Y",
                "M",
                "D",
                "I",
                "4",
                Enter
            );
            Read(dCrossR06, out List<CadArrayItem> crossR06Items);
            Assert.Equal(4, crossR06Items.Count);
            AtRot(crossR06Items[0], 113.86750491, 71.17693232, 0.17150355);
            AtRot(crossR06Items[1], 143.45121297, 85.15691566, 0.81161288);
            AtRot(crossR06Items[2], 143.45121297, 114.84308434, 2.32997978);
            AtRot(crossR06Items[3], 113.86750491, 128.82306768, 2.97008910);

            // Elliptical arc params 0.5..2.5 rad (StartParam != 0, ratio 0.5): AutoCAD 2021 places all 4 Divide items
            // cleanly to EndPoint (ELLARC_05_25_DIV4).
            var nonZeroStart = new DxfEllipse(
                new GeoPoint3(100.0, 100.0, 0.0),
                new GeoVector3(0.0, 0.0, 1.0),
                new GeoVector3(50.0, 0.0, 0.0),
                0.5,
                0.0,
                2.0 * Math.PI
            );
            nonZeroStart.StartAngle = nonZeroStart.GetAngleAtParameter(0.5);
            nonZeroStart.EndAngle = nonZeroStart.GetAngleAtParameter(2.5);
            CadDocument dNonZero = WithCurve(nonZeroStart, out string lNonZero, out _);
            Start(
                dNonZero,
                "ARRAYPATH",
                new[] { lNonZero },
                Enter,
                P(143.8791, 111.9856),
                "AS",
                "Y",
                "M",
                "D",
                "I",
                "4",
                Enter
            );
            Read(dNonZero, out List<CadArrayItem> nonZeroItems);
            Assert.Equal(4, nonZeroItems.Count);
            AtRot(nonZeroItems[0], 143.87912809, 111.98563847, 2.40041908);
            AtRot(nonZeroItems[1], 117.09150434, 123.49404435, 2.96168841);
            AtRot(nonZeroItems[2], 87.70011913, 124.23176082, 3.26781634);
            AtRot(nonZeroItems[3], 59.94281922, 114.96180360, 3.73143274);

            // Elliptical arc crossing 0 deg (300..60 deg, ratio 0.5): EndParam > StartParam in RowProfile edge, and Divide 4 items.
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
            // AutoCAD 2021 puts the last Divide item back at the start on this 300..60 deg ratio-0.5 arc (and at the end on ratio 0.6 or 0.5..2.5 rad); OpenCAD2D places it at EndPoint.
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
            PinExactSpline(closedCv, cvItems, new[] { 0.0, cvLen * 0.25, cvLen * 0.5, cvLen * 0.75 }, fromEnd: false);
        }

        [Fact]
        public void ClosedPathPickedPastHalfLength_RunsClockwiseForEllipseAndCircle_AsAutoCad2021()
        {
            // Full ellipse C(100,100), major (50,0), ratio 0.5, Measure 60, picked at (100,75) (past half length):
            CadDocument dEll = WithCurve(FullEllipse(), out string lEll, out _);
            Start(dEll, "ARRAYPATH", new[] { lEll }, Enter, P(100, 75), "AS", "Y", "I", "60", Enter, Enter);
            CadAssocArray ellArr = Read(dEll, out List<CadArrayItem> ellItems);
            Assert.True(ellArr.FromEnd);
            Assert.Equal(4, ellItems.Count);
            AtRot(ellItems[0], 150.0, 100.0, 4.71238898);
            AtRot(ellItems[1], 100.55279856, 75.00152798, 3.14712092);
            AtRot(ellItems[2], 50.04879118, 98.89583319, 1.65898661);
            AtRot(ellItems[3], 98.34167192, 124.98624596, 0.01659089);

            // Switch point is half the length: t = pi - 0.05 runs counter-clockwise, t = pi + 0.05 runs clockwise.
            GeoPoint3 beforeHalf = FullEllipse().GetPointAtParameter(Math.PI - 0.05);
            CadDocument dCcw = WithCurve(FullEllipse(), out string lCcw, out _);
            Start(
                dCcw,
                "ARRAYPATH",
                new[] { lCcw },
                Enter,
                P(beforeHalf.X, beforeHalf.Y),
                "AS",
                "Y",
                "I",
                "60",
                Enter,
                Enter
            );
            Assert.False(Read(dCcw, out _).FromEnd);

            GeoPoint3 pastHalf = FullEllipse().GetPointAtParameter(Math.PI + 0.05);
            CadDocument dCw = WithCurve(FullEllipse(), out string lCw, out _);
            Start(
                dCw,
                "ARRAYPATH",
                new[] { lCw },
                Enter,
                P(pastHalf.X, pastHalf.Y),
                "AS",
                "Y",
                "I",
                "60",
                Enter,
                Enter
            );
            Assert.True(Read(dCw, out _).FromEnd);

            // Circle C(100,100) R50, Measure 60, picked at (100,50) (past half length):
            var circle = new DxfCircle(new GeoPoint3(100.0, 100.0, 0.0), new GeoVector3(0.0, 0.0, 1.0), 50.0);
            CadDocument dCir = WithCurve(circle, out string lCir, out _);
            Start(dCir, "ARRAYPATH", new[] { lCir }, Enter, P(100, 50), "AS", "Y", "I", "60", Enter, Enter);
            CadAssocArray cirArr = Read(dCir, out List<CadArrayItem> cirItems);
            Assert.True(cirArr.FromEnd);
            Assert.Equal(5, cirItems.Count);
            AtRot(cirItems[0], 150.0, 100.0, 4.71238898);
            AtRot(cirItems[1], 118.11788772, 53.39804570, 3.51238898);
            AtRot(cirItems[2], 63.13031422, 66.22684097, 2.31238898);
            AtRot(cirItems[3], 55.16207918, 122.12602216, 1.11238898);
            AtRot(cirItems[4], 104.37494917, 149.80823044, 6.19557429);

            // Reopening the DXF with PathDirection = 0 and rebuilding via CadArrays.Edit keeps clockwise direction.
            CadDocument reopenedCir = CadDocument.From(DxfDatabase.Parse(dCir.Database.ToText()), "cir-cw.dxf");
            CadAssocArray readCir = Read(reopenedCir, out _);
            Assert.True(readCir.FromEnd);
            Assert.True(CadArrays.Edit(reopenedCir, TheArray(reopenedCir).Handle, _ => { }).Succeeded);
            Read(reopenedCir, out List<CadArrayItem> rebuiltCir);
            Assert.Equal(5, rebuiltCir.Count);
            AtRot(rebuiltCir[0], 150.0, 100.0, 4.71238898);
            AtRot(rebuiltCir[1], 118.11788772, 53.39804570, 3.51238898);
            AtRot(rebuiltCir[4], 104.37494917, 149.80823044, 6.19557429);
        }

        [Fact]
        public void LineFillPathMeasureArray_StretchingPathGrowsItemCountAndUndoRestores()
        {
            var linePath = new DxfLine(new GeoPoint3(0.0, 50.0, 0.0), new GeoPoint3(100.0, 50.0, 0.0));
            CadDocument document = WithCurve(linePath, out string src, out string path);
            Start(document, "ARRAYPATH", new[] { src }, Enter, P(10, 50), "AS", "Y", "I", "15", Enter, Enter);
            CadAssocArray before = Read(document, out List<CadArrayItem> itemsBefore);
            Assert.True(before.FillPath);
            Assert.Equal(7, before.Items);
            Assert.Equal(7, itemsBefore.Count);

            int endGrip = FindGrip(document, path, 100.0, 50.0);
            Assert.True(endGrip >= 0);
            Assert.True(CadGrips.Drag(document, path, endGrip, new GeoPoint2(200.0, 50.0)).Succeeded);
            CadAssocArray after = Read(document, out List<CadArrayItem> itemsAfter);
            Assert.Equal(14, after.Items);
            Assert.Equal(14, itemsAfter.Count);
            AtRot(itemsAfter[13], 195.0, 50.0, 0.0);

            Assert.True(document.Undo());
            CadAssocArray undone = Read(document, out List<CadArrayItem> itemsUndone);
            Assert.Equal(7, undone.Items);
            Assert.Equal(7, itemsUndone.Count);
        }

        private static DxfPolyline ClosedSquare()
        {
            var square = new DxfPolyline();
            square.AddVertexAt(0, new GeoPoint2(200.0, 200.0), 0.0, 0.0, 0.0);
            square.AddVertexAt(1, new GeoPoint2(300.0, 200.0), 0.0, 0.0, 0.0);
            square.AddVertexAt(2, new GeoPoint2(300.0, 300.0), 0.0, 0.0, 0.0);
            square.AddVertexAt(3, new GeoPoint2(200.0, 300.0), 0.0, 0.0, 0.0);
            square.Closed = true;
            return square;
        }

        [Fact]
        public void ClosedPolylineSquare_PickPastHalfReversesDirection_ForwardOnFirstHalfAndSeam_AsAutoCad2021()
        {
            // Closed square (200,200)-(300,200)-(300,300)-(200,300), Measure 60, picked at (200,250) (past half length):
            CadDocument dRev = WithCurve(ClosedSquare(), out string lRev, out _);
            Start(dRev, "ARRAYPATH", new[] { lRev }, Enter, P(200, 250), "AS", "Y", "I", "60", Enter, Enter);
            CadAssocArray revArr = Read(dRev, out List<CadArrayItem> revItems);
            Assert.True(revArr.FromEnd);
            Assert.Equal(6, revItems.Count);
            AtRot(revItems[0], 200.0, 200.0, 1.57079633);
            AtRot(revItems[1], 200.0, 260.0, 1.57079633);
            AtRot(revItems[2], 220.0, 300.0, 0.0);
            AtRot(revItems[3], 280.0, 300.0, 0.0);
            AtRot(revItems[4], 300.0, 260.0, 4.71238898);
            AtRot(revItems[5], 300.0, 200.0, 4.71238898);

            // Picked in the first half at (230,200): runs forward along the polyline's own direction.
            CadDocument dFwd = WithCurve(ClosedSquare(), out string lFwd, out _);
            Start(dFwd, "ARRAYPATH", new[] { lFwd }, Enter, P(230, 200), "AS", "Y", "I", "60", Enter, Enter);
            CadAssocArray fwdArr = Read(dFwd, out List<CadArrayItem> fwdItems);
            Assert.False(fwdArr.FromEnd);
            Assert.Equal(6, fwdItems.Count);

            // Picked directly on the seam at (200,200): runs forward.
            CadDocument dSeam = WithCurve(ClosedSquare(), out string lSeam, out _);
            Start(dSeam, "ARRAYPATH", new[] { lSeam }, Enter, P(200, 200), "AS", "Y", "I", "60", Enter, Enter);
            CadAssocArray seamArr = Read(dSeam, out List<CadArrayItem> seamItems);
            Assert.False(seamArr.FromEnd);
            Assert.Equal(6, seamItems.Count);
        }
    }
}

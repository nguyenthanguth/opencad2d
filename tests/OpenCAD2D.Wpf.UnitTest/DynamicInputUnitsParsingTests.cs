using System;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Dynamic Input parsing through the Core unit parsers (audit50 row 8): # absolute and relative feet-inch/fraction
    /// coordinates, polar coordinates with unit angle marks, and angle fields under AUNITS 1-4.
    /// </summary>
    public class DynamicInputUnitsParsingTests
    {
        private static readonly Tolerance Tol = new Tolerance(1E-4, 1E-4);

        private static MainViewModel Room(TestFolder folder)
        {
            var model = new MainViewModel();
            Assert.True(model.Open(folder.Write("room.dxf", TestFiles.Room(out _, out _))));
            return model;
        }

        private static void Cursor(MainViewModel model, double x, double y)
        {
            model.Session.Cursor = new GeoPoint2(x, y);
            model.SetCursor(x, y);
        }

        private static DxfLine LastLine(MainViewModel model) =>
            model.Document.Database.ModelSpace.Cast<DxfEntity>().OfType<DxfLine>().Last();

        private static void Near(GeoPoint2 expected, GeoPoint2 actual) =>
            Assert.True(expected.IsEqualTo(actual, Tol), "expected " + expected + " actual " + actual);

        [Fact]
        public void DynamicInputParsesHashAndRelativeFeetInchAndFractionCoordinatesThroughCoreParser()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Room(folder);
                model.Document.Database.Lunits = 4; // Architectural
                model.DynamicInput.IsOn = true;

                // #1'2",3'4" from base point (10,10) -> absolute (14, 40).
                model.Execute("LINE");
                model.Execute("10,10");
                Cursor(model, 50, 50);
                model.CommandText = "#1'2\",3'4\"";
                model.SubmitCommand();

                DxfLine absLine = LastLine(model);
                Near(new GeoPoint2(14.0, 40.0), new GeoPoint2(absLine.EndPoint.X, absLine.EndPoint.Y));

                // 1'2",3'4" without # from (14,40) -> relative (+14, +40) = (28, 80).
                model.CommandText = "1'2\",3'4\"";
                model.SubmitCommand();

                DxfLine relLine = LastLine(model);
                Near(new GeoPoint2(28.0, 80.0), new GeoPoint2(relLine.EndPoint.X, relLine.EndPoint.Y));

                // #1/2,1-1/2 -> absolute (0.5, 1.5).
                model.CommandText = "#1/2,1-1/2";
                model.SubmitCommand();

                DxfLine fracLine = LastLine(model);
                Near(new GeoPoint2(0.5, 1.5), new GeoPoint2(fracLine.EndPoint.X, fracLine.EndPoint.Y));

                model.Escape();
            }
        }

        [Fact]
        public void DynamicInputParsesPolarWithUnitAnglesAndAngleFieldInGradsRadiansAndDms()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Room(folder);
                model.DynamicInput.IsOn = true;

                // #10<45d30' under AUNITS=1 (DMS) from (10,10) -> absolute polar (10*cos(45.5°), 10*sin(45.5°)).
                model.Document.Database.Aunits = 1;
                model.Execute("LINE");
                model.Execute("10,10");
                Cursor(model, 50, 50);
                model.CommandText = "#10<45d30'";
                model.SubmitCommand();

                double rad = 45.5 * Math.PI / 180.0;
                DxfLine dmsLine = LastLine(model);
                Near(
                    new GeoPoint2(10.0 * Math.Cos(rad), 10.0 * Math.Sin(rad)),
                    new GeoPoint2(dmsLine.EndPoint.X, dmsLine.EndPoint.Y)
                );
                model.Escape();

                // Locking distance 10 via Tab and entering 50 in AUNITS=2 (grads = 45°) -> (10*cos45, 10*sin45).
                model.Document.Database.Aunits = 2;
                model.Execute("LINE");
                model.Execute("0,0");
                Cursor(model, 10, 0);
                model.CommandText = "10";
                Assert.True(model.TabDynamicInput());
                model.CommandText = "50";
                GeoPoint2? heldGrads = model.HoldDynamicInput(new GeoPoint2(10, 0));
                Assert.True(heldGrads.HasValue);
                Near(new GeoPoint2(10.0 * Math.Cos(Math.PI / 4.0), 10.0 * Math.Sin(Math.PI / 4.0)), heldGrads.Value);
                model.SubmitCommand();
                DxfLine gradLine = LastLine(model);
                Near(
                    new GeoPoint2(10.0 * Math.Cos(Math.PI / 4.0), 10.0 * Math.Sin(Math.PI / 4.0)),
                    new GeoPoint2(gradLine.EndPoint.X, gradLine.EndPoint.Y)
                );
                model.Escape();

                // AUNITS=3 (radians): locking feet-inch distance 1'0" (LUNITS=4) and angle 1.5707963 (pi/2) -> (0, 12).
                model.Document.Database.Lunits = 4;
                model.Document.Database.Aunits = 3;
                model.Execute("LINE");
                model.Execute("0,0");
                Cursor(model, 10, 0);
                model.CommandText = "1'0\"";
                Assert.True(model.TabDynamicInput());
                model.CommandText = "1.5707963";
                model.SubmitCommand();
                DxfLine radLine = LastLine(model);
                Near(new GeoPoint2(0.0, 12.0), new GeoPoint2(radLine.EndPoint.X, radLine.EndPoint.Y));
                model.Escape();
            }
        }

        [Fact]
        public void DynamicInputWithBasePoint_KeepsStarWcsCoordinateAbsolute()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Room(folder);
                model.DynamicInput.IsOn = true;
                model.Execute("LINE");
                model.Execute("10,10");
                Cursor(model, 50, 50);

                // *20,30 with a base point stays absolute WCS (20, 30), not relative @*20,30 -> (30, 40).
                model.CommandText = "*20,30";
                model.SubmitCommand();

                DxfLine line = LastLine(model);
                Near(new GeoPoint2(20.0, 30.0), new GeoPoint2(line.EndPoint.X, line.EndPoint.Y));
                model.Escape();
            }
        }
    }
}

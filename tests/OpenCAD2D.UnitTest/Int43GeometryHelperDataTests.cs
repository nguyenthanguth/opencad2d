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
    /// What GeometryHelper's gha71b changes (after 13.18.0) bring to the commands: EXPLODE of a polyline keeps the
    /// extended data on every part, and -PURGE keeps a layer that extended data names (1003), as AutoCAD 2021 does.
    /// </summary>
    public sealed class Int43GeometryHelperDataTests
    {
        private static CadCommandSession Start(CadDocument document, params object[] inputs)
        {
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            return Run(session, inputs);
        }

        [Fact]
        public void ExplodingAPolylineGivesEveryPartItsExtendedData()
        {
            var db = new DxfDatabase("AC1032") { Insunits = DxfUnits.Millimeters };
            var poly = new DxfPolyline();
            poly.AddVertexAt(0, new GeoPoint2(0, 0), 0.0, 0.0, 0.0);
            poly.AddVertexAt(1, new GeoPoint2(20, 0), 0.0, 0.0, 0.0);
            poly.AddVertexAt(2, new GeoPoint2(20, 10), 0.0, 0.0, 0.0);
            db.ModelSpace.AppendEntity(poly);
            poly.XData = new[] { new DxfTypedValue(1001, "XPL"), new DxfTypedValue(1000, "kept") };
            CadDocument document = CadDocument.From(db, "explode-xdata.dxf");

            Start(document, "EXPLODE", new[] { poly.Handle }, Enter);

            List<DxfLine> lines = All<DxfLine>(document.ModelSpace);
            Assert.Equal(2, lines.Count);
            foreach (DxfLine line in lines)
            {
                List<DxfTypedValue> data = line.XData.ToList();
                Assert.Contains(data, v => v.TypeCode == 1001 && (string)v.Value == "XPL");
                Assert.Contains(data, v => v.TypeCode == 1000 && (string)v.Value == "kept");
            }
        }

        private static double Num(string text) => double.Parse(text, System.Globalization.CultureInfo.InvariantCulture);

        [Fact]
        public void MirrorTurnsExtendedDataDistanceAndScaleNegative()
        {
            var db = new DxfDatabase("AC1032") { Insunits = DxfUnits.Millimeters };
            var line = new DxfLine(new GeoPoint3(0, 5, 0), new GeoPoint3(10, 5, 0));
            db.ModelSpace.AppendEntity(line);
            line.XData = new[]
            {
                new DxfTypedValue(1001, "XPL"),
                new DxfTypedValue(1041, "10"),
                new DxfTypedValue(1042, "2"),
            };
            CadDocument document = CadDocument.From(db, "mirror-xdata.dxf");

            Start(document, "MIRROR", new[] { line.Handle }, Enter, new GeoPoint2(0, 0), new GeoPoint2(10, 0), "Y");

            DxfLine mirrored = Assert.Single(All<DxfLine>(document.ModelSpace));
            List<DxfTypedValue> data = mirrored.XData.ToList();
            Assert.Equal(-10.0, Num(data.Single(v => v.TypeCode == 1041).Value), 9);
            Assert.Equal(-2.0, Num(data.Single(v => v.TypeCode == 1042).Value), 9);
        }

        [Fact]
        public void PurgeKeepsALayerThatExtendedDataNames()
        {
            var db = new DxfDatabase("AC1032") { Insunits = DxfUnits.Millimeters };
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "XLAY" });
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "FREE" });
            var line = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)) { Layer = "0" };
            db.ModelSpace.AppendEntity(line);
            line.XData = new[] { new DxfTypedValue(1001, "XPL"), new DxfTypedValue(1003, "XLAY") };
            CadDocument document = CadDocument.From(db, "purge-1003.dxf");

            Start(document, "-PURGE", "LA", "*", "N");

            Assert.True(document.Database.LayerTable.Has("XLAY"));
            Assert.False(document.Database.LayerTable.Has("FREE"));
        }
    }
}

using System;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A written object drawn in a record named after an external reference (<c>xr|XD</c>): -WBLOCK brings the record under
    /// the name Bind gives it, <c>xr$0$XD</c>. A DXF holding the name with the bar is refused by AutoCAD 2021 (accoreconsole:
    /// <c>Invalid symbol table record name: "xr|XD"</c>, the drawing discarded).
    /// </summary>
    public sealed class Wx1WblockReferenceNameTests : IDisposable
    {
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "Wx1Wblock-" + Guid.NewGuid().ToString("N"));

        public Wx1WblockReferenceNameTests() => Directory.CreateDirectory(_folder);

        public void Dispose()
        {
            WaitingRoutines.EndAll();
            Directory.Delete(_folder, true);
        }

        /// <summary>A line on the layer xr|WALL and a dimension in the style xr|XD, its text in xr|NOTES.</summary>
        private static CadDocument Source()
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            database.LayerTable.Add(new DxfLayerTableRecord { Name = "ZZWALL", ColorIndex = 1 });
            var text = new DxfTextStyleTableRecord { Name = "ZZNOTES", FileName = "romans.shx" };
            database.TextStyleTable.Add(text);
            DxfDimStyleTableRecord style = database.GetDimstyleData();
            style.Name = "ZZXD";
            style.Dimtxt = 7.0;
            style.Dimtxsty = database.TextStyleTable["ZZNOTES"];
            database.DimStyleTable.Add(style);
            database.ModelSpace.AppendEntity(
                new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(1, 0, 0)) { Layer = "ZZWALL" }
            );
            CadDocument document = CadDocument.From(database, "source.dxf");
            Run(Session(document), "-DIMSTYLE", "R", "ZZXD", "DIMLINEAR", "0,0", "100,0", "50,50");
            Run(Session(document), "-DIMSTYLE", "R", "Standard");

            // Only a file can hold the names: the library gives a bar to no record made or renamed here.
            string dxf = document.Database.ToText().Replace("ZZ", "xr|");
            return CadDocument.From(DxfDatabase.Parse(TestDrawings.FlaggedAsOfReferences(dxf)), "source.dxf");
        }

        [Theory]
        [InlineData(".dxf")]
        [InlineData(".dwg")]
        public void Wblock_BringsARecordOfAReference_UnderTheNameBindGivesIt(string kind)
        {
            CadDocument document = Source();
            string path = Path.Combine(_folder, "written" + kind);

            CadCommandSession session = Run(Session(document), "-WBLOCK", path, Enter, "0,0", "ALL", Enter);

            Assert.True(File.Exists(path), string.Join(Environment.NewLine, session.History));
            DxfDatabase written = CadDrawingFile.Open(path);
            Assert.DoesNotContain("xr|", written.ToText());
            Assert.Equal("xr$0$WALL", written.ModelSpace.OfType<DxfLine>().Single().Layer);
            DxfDimension dimension = written.ModelSpace.OfType<DxfDimension>().Single();
            Assert.Equal("xr$0$XD", dimension.DimensionStyleName);
            Assert.Equal("xr$0$NOTES", written.DimStyleTable["xr$0$XD"].Dimtxsty.Name);
            // The source keeps its names.
            Assert.True(document.Database.DimStyleTable.Has("xr|XD"));
        }
    }
}

using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Objects on a layer of an external reference (<c>xr|WALL</c>) copied: they keep the layer in the drawing they were
    /// copied from, and beside the attached reference in another; they are on <c>xr$0$WALL</c> only where the drawing they
    /// are pasted or written into has no such reference.
    /// </summary>
    public sealed class Wx1ClipboardReferenceTests : IDisposable
    {
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "Wx1Clip-" + Guid.NewGuid().ToString("N"));

        public Wx1ClipboardReferenceTests() => Directory.CreateDirectory(_folder);

        public void Dispose()
        {
            WaitingRoutines.EndAll();
            Directory.Delete(_folder, true);
        }

        /// <summary>A drawing with the reference xr attached, and a line of its own on the layer xr|WALL, shown in colour 5.</summary>
        private CadCommandSession Attached()
        {
            string reference = Path.Combine(_folder, "xr.dxf");
            DxfDatabase database = CadTemplate.CreateMetric();
            database.LayerTable.Add(new DxfLayerTableRecord { Name = "WALL", ColorIndex = 1 });
            database.ModelSpace.AppendEntity(
                new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(1, 0, 0)) { Layer = "WALL" }
            );
            File.WriteAllText(reference, database.ToText());
            string path = Path.Combine(_folder, "host.dxf");
            CadDocument host = CadDocument.From(CadTemplate.CreateMetric(), path);
            CadCommandSession session = Run(Session(host), "-XREF", "A", reference, P(0, 0), "1", "1", "0");
            Run(session, "-LAYER", "C", "5", "xr|WALL", Enter);
            host.Database.LayerTable.Add(new DxfLayerTableRecord { Name = "ZZHOST" });
            host.Database.ModelSpace.AppendEntity(
                new DxfLine(new GeoPoint3(0, 5, 0), new GeoPoint3(10, 5, 0)) { Layer = "ZZHOST" }
            );

            // Only a file can put the line on the layer: the library gives a bar to no object set here.
            File.WriteAllText(path, Regex.Replace(host.Database.ToText(), @"(\n *8\r?\n)ZZHOST\r?(?=\n)", "$1xr|WALL"));
            CadDocument opened = CadDocument.Open(path);
            Assert.Equal("xr|WALL", Own(opened).Single().Layer);
            return Session(opened);
        }

        private static DxfLine[] Own(CadDocument document) =>
            document.Database.ModelSpace.OfType<DxfLine>().Where(l => !l.IsErased).ToArray();

        [Theory]
        [InlineData("COPYCLIP")]
        [InlineData("CUTCLIP")]
        public void PasteIntoTheSameDrawing_KeepsTheLayerOfTheReference(string copy)
        {
            CadCommandSession session = Attached();

            Run(session, copy, "L", Enter);
            Run(session, "PASTECLIP", "0,20");

            Assert.All(Own(session.Document), l => Assert.Equal("xr|WALL", l.Layer));
            Assert.False(session.Document.Database.LayerTable.Has("xr$0$WALL"));
        }

        [Fact]
        public void EntDelTwice_KeepsTheLayerOfTheReference()
        {
            CadCommandSession session = Attached();

            Run(session, "(setq e (entlast))");
            Run(session, "(entdel e)");
            Run(session, "(entdel e)");

            Assert.Equal("xr|WALL", Assert.Single(Own(session.Document)).Layer);
            Assert.False(session.Document.Database.LayerTable.Has("xr$0$WALL"));
        }

        [Fact]
        public void PasteIntoAnotherDrawing_BindsTheNamesOfAReferenceLeftBehind()
        {
            CadCommandSession session = Attached();
            Run(session, "COPYCLIP", "L", Enter);
            CadDocument other = CadDocument.From(CadTemplate.CreateMetric(), "other.dxf");
            var paste = new CadCommandSession(other) { Clipboard = session.Clipboard };

            Run(paste, "PASTECLIP", "0,0");

            Assert.Equal("xr$0$WALL", Assert.Single(Own(other)).Layer);
            Assert.DoesNotContain("xr|", other.Database.ToText());
        }

        [Fact]
        public void PasteIntoAnotherDrawing_WithTheReferenceAttached_LeavesOneSetOfLayers()
        {
            CadCommandSession session = Attached();
            Run(session, "COPYCLIP", "ALL", Enter);
            CadDocument other = CadDocument.From(CadTemplate.CreateMetric(), "other.dxf");
            var paste = new CadCommandSession(other) { Clipboard = session.Clipboard };

            Run(paste, "PASTECLIP", "0,0");

            OneSetOfLayers(other.Database);
        }

        [Theory]
        [InlineData(".dxf")]
        [InlineData(".dwg")]
        public void Wblock_WithTheReferenceAttached_LeavesOneSetOfLayers(string kind)
        {
            CadCommandSession session = Attached();
            string path = Path.Combine(_folder, "written" + kind);

            Run(session, "-WBLOCK", path, Enter, "0,0", "ALL", Enter);

            Assert.True(File.Exists(path), string.Join(Environment.NewLine, session.History));
            OneSetOfLayers(CadDrawingFile.Open(path));
        }

        // AutoCAD refuses a DXF with the bar in the name of a dimension style, attached reference or not.
        [Fact]
        public void Wblock_OfADimensionInAStyleOfTheAttachedReference_BindsTheStyle()
        {
            CadCommandSession session = Attached();
            DxfDimStyleTableRecord style = session.Document.Database.GetDimstyleData();
            style.Name = "ZZISO-25";
            session.Document.Database.DimStyleTable.Add(style);
            Run(session, "-DIMSTYLE", "R", "ZZISO-25", "DIMLINEAR", "0,10", "10,10", "5,15");
            string host = Path.Combine(_folder, "host.dxf");

            // Only a file can hold the name: the style of the reference, ISO-25 as the reference has it.
            File.WriteAllText(host, session.Document.Database.ToText().Replace("ZZISO-25", "xr|ISO-25"));
            session = Session(CadDocument.Open(host));
            Assert.Equal(
                "xr|ISO-25",
                session.Document.Database.ModelSpace.OfType<DxfDimension>().Single().DimensionStyleName
            );
            string path = Path.Combine(_folder, "written.dxf");

            Run(session, "-WBLOCK", path, Enter, "0,0", "ALL", Enter);

            DxfDatabase written = CadDrawingFile.Open(path);
            Assert.Equal("xr$0$ISO-25", written.ModelSpace.OfType<DxfDimension>().Single().DimensionStyleName);
            Assert.DoesNotContain(written.DimStyleTable.Cast<DxfDimStyleTableRecord>(), r => r.Name.Contains("|"));
        }

        private static void OneSetOfLayers(DxfDatabase database)
        {
            Assert.Equal("xr|WALL", Assert.Single(database.ModelSpace.OfType<DxfLine>()).Layer);
            Assert.False(database.LayerTable.Has("xr$0$WALL"));
            Assert.Equal(5, database.LayerTable["xr|WALL"].ColorIndex);
        }
    }
}

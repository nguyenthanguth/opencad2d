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
    /// Objects on a layer of their drawing's own with a | (<c>u|v</c>), and texts in such a style, carried into a drawing that
    /// has neither: pasted and inserted, the record comes with them, for the library takes an object on such a layer only
    /// where the drawing has its record.
    /// </summary>
    public sealed class BarNameCarriedTests : IDisposable
    {
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "c45bar-" + Guid.NewGuid().ToString("N"));

        public BarNameCarriedTests() => Directory.CreateDirectory(_folder);

        public void Dispose() => Directory.Delete(_folder, true);

        // A line on u|v and a text in u|vs, the records the drawing's own.
        private static CadDocument Own()
        {
            CadDocument document = Blank();
            DxfDatabase db = document.Database;
            var layer = new DxfLayerTableRecord { Name = "u_v", ColorIndex = 1 };
            db.LayerTable.Add(layer);
            var style = new DxfTextStyleTableRecord { Name = "u_vs" };
            db.TextStyleTable.Add(style);
            layer.Name = "u|v";
            style.Name = "u|vs";
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0)) { Layer = "u|v" });
            var text = new DxfDBText
            {
                Position = new GeoPoint3(0, 30, 0),
                TextString = "own",
                Height = 2.5,
            };
            db.ModelSpace.AppendEntity(text);
            text.TextStyleName = "u|vs";
            return document;
        }

        private static void AssertCarried(CadDocument document, CadCommandSession session)
        {
            string said = string.Join(" | ", session.History);
            Assert.True(document.Database.LayerTable.Has("u|v"), said);
            Assert.True(document.Database.TextStyleTable.Has("u|vs"), said);
        }

        [Theory]
        [InlineData("PASTECLIP")]
        [InlineData("PASTEBLOCK")]
        public void Pasted_TheyBringTheirRecords(string paste)
        {
            CadDocument source = Own();
            var clipboard = new CadMemoryClipboard();
            CadCommandSession from = Session(source);
            from.Clipboard = clipboard;
            Run(from, "COPYCLIP", "ALL", Enter);
            CadDocument target = Blank();
            CadCommandSession session = Session(target);
            session.Clipboard = clipboard;

            Run(session, paste, "1000,500");

            AssertCarried(target, session);
            DxfBlockTableRecord space =
                paste == "PASTECLIP"
                    ? target.Database.ModelSpace
                    : target.Database.BlockTable[target.Database.ModelSpace.OfType<DxfBlockReference>().Single().Name];
            Assert.Equal("u|v", space.OfType<DxfLine>().Single().Layer);
            Assert.Equal("u|vs", space.OfType<DxfDBText>().Single().TextStyleName);
        }

        [Theory]
        [InlineData("src")]
        [InlineData("*src")]
        public void Inserted_TheyBringTheirRecords(string name)
        {
            string path = Path.Combine(_folder, "src.dwg");
            CadDrawingFile.Save(Own().Database, path);
            CadDocument target = Blank();
            CadCommandSession session = Session(target);

            if (name[0] == '*')
            {
                Run(session, "-INSERT", "*" + path, P(0, 0), "1", "0");
            }
            else
            {
                Run(session, "-INSERT", path, P(0, 0), "1", "1", "0");
            }

            AssertCarried(target, session);
            string layer = target
                .Database.BlockTable.Where(b => !b.IsDependent)
                .SelectMany(b => b.OfType<DxfLine>())
                .Single()
                .Layer;
            Assert.Equal("u|v", layer);
        }
    }
}

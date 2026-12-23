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
    /// NCOPY of what is no line or circle, as AutoCAD 2021's console copied it out of a block and out of an external
    /// reference: a table and a multiline whole, a PDF underlay out of a reference only, an attribute as an attribute
    /// definition.
    /// </summary>
    public sealed class Wx2NCopyTests : IDisposable
    {
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "Wx2NCopy-" + Guid.NewGuid().ToString("N"));

        public Wx2NCopyTests() => Directory.CreateDirectory(_folder);

        public void Dispose()
        {
            WaitingRoutines.EndAll();
            Directory.Delete(_folder, true);
        }

        private CadDocument Empty(string name)
        {
            string path = Path.Combine(_folder, name);
            CadTemplate.CreateMetric().Save(path);
            return CadDocument.Open(path);
        }

        private string Pdf()
        {
            var file = new PdfTestFile();
            int pages = file.Reserve();
            int content = file.AddStream(string.Empty, "0 0 1 RG 2 w 10 10 m 190 90 l S");
            int page = file.Add(
                "<< /Type /Page /Parent " + pages + " 0 R /MediaBox [0 0 200 100] /Contents " + content + " 0 R >>"
            );
            file.Set(pages, "<< /Type /Pages /Count 1 /Kids [" + page + " 0 R] >>");
            int root = file.Add("<< /Type /Catalog /Pages " + pages + " 0 R >>");
            string path = Path.Combine(_folder, "page.pdf");
            File.WriteAllBytes(path, file.Build(root));
            return path;
        }

        /// <summary>
        /// A drawing on the layer NL with a table at the origin, a multiline along y = -100, a PDF underlay at (200, -100)
        /// and at (0, -300) a block XA of a line and an attribute TAG1 of the value given.
        /// </summary>
        private string Source()
        {
            CadDocument document = Empty("source.dxf");
            DxfDatabase database = document.Database;
            database.LayerTable.Add(new DxfLayerTableRecord { Name = "NL", ColorIndex = 3 });
            var block = new DxfBlockTableRecord { Name = "XA", Units = DxfUnits.Millimeters };
            database.BlockTable.Add(block);
            block.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(20, 0, 0)));
            block.AppendEntity(
                new DxfAttributeDefinition(new GeoPoint3(0, -5, 0), "def", "TAG1", "Value", null) { Height = 2.5 }
            );
            CadCommandSession session = Session(document);
            Run(session, "CLAYER", "NL", "-TABLE", "3", "2", P(0, 0));
            Run(session, "MLINE", P(0, -100), P(100, -100), Enter);
            Run(session, "-PDFATTACH", Pdf(), "1", P(200, -100), "100", "0");
            Run(session, "CLAYER", "0", "-INSERT", "XA", P(0, -300), "1", "1", "0", "attr-value");
            string path = Path.Combine(_folder, "nc.dxf");
            database.Save(path);
            return path;
        }

        private CadCommandSession Held(bool reference)
        {
            string source = Source();
            CadCommandSession session = Session(Empty("host.dxf"));

            if (reference)
            {
                Run(session, "-XREF", "A", source, P(0, 0), "1", "1", "0");
            }
            else
            {
                Run(session, "-INSERT", "nc=" + source, P(0, 0), "1", "1", "0");
            }

            Assert.Single(session.Document.Database.ModelSpace.OfType<DxfBlockReference>());
            return session;
        }

        // NCOPY of what is at a point, the copy put 1000 above; gives what the drawing gained.
        private static DxfEntity[] NCopy(CadCommandSession session, GeoPoint2 at, string setting = "Insert")
        {
            DxfBlockTableRecord space = session.Document.Database.ModelSpace;
            int before = space.Count;
            Run(session, "NCOPY", "Settings", setting, at, Enter, P(0, 0), P(0, 1000));

            if (session.IsRunning)
            {
                session.Escape();
            }

            return space.Skip(before).ToArray();
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void NCopy_TakesATableWhole(bool reference)
        {
            CadCommandSession session = Held(reference);

            var table = Assert.IsType<DxfTable>(Assert.Single(NCopy(session, P(0, -2))));

            Assert.True(table.Position.IsEqualTo(new GeoPoint3(0, 1000, 0), Tolerance.Default));
            Assert.Equal("NL", table.Layer);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void NCopy_TakesAMultiline(bool reference)
        {
            CadCommandSession session = Held(reference);

            var copy = Assert.IsType<DxfUnknownEntity>(Assert.Single(NCopy(session, P(50, -100))));

            Assert.Equal("MLINE", copy.DxfName);
            Assert.Equal("NL", copy.Layer);
        }

        [Fact]
        public void NCopy_TakesAPdfUnderlayOutOfAReference_AndNotOutOfABlock()
        {
            CadCommandSession fromReference = Held(true);
            var underlay = Assert.IsType<DxfPdfUnderlay>(Assert.Single(NCopy(fromReference, P(230, -100))));
            Assert.True(underlay.Position.IsEqualTo(new GeoPoint3(200, 900, 0), Tolerance.Default));

            CadCommandSession fromBlock = Session(Empty("other.dxf"));
            Run(fromBlock, "-INSERT", "nc=" + Path.Combine(_folder, "nc.dxf"), P(0, 0), "1", "1", "0");
            Assert.Empty(NCopy(fromBlock, P(230, -100)));
            Assert.Contains("No valid objects selected for NCOPY.", fromBlock.History);
        }

        [Theory]
        [InlineData(false, "Insert")]
        [InlineData(true, "Insert")]
        [InlineData(true, "Bind")]
        public void NCopy_TakesAnAttributeAsItsDefinition(bool reference, string setting)
        {
            CadCommandSession session = Held(reference);

            var copy = Assert.IsType<DxfAttributeDefinition>(Assert.Single(NCopy(session, P(2, -304), setting)));

            Assert.Equal("TAG1", copy.Tag);
            Assert.Equal("attr-value", copy.TextString);
            Assert.Equal("attr-value", copy.Prompt);
            Assert.Equal(2.5, copy.Height, 9);
            Assert.True(copy.Position.IsEqualTo(new GeoPoint3(0, 695, 0), Tolerance.Default));
        }
    }
}

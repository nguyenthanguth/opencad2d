using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Named plot styles of objects in blocks, as AutoCAD 2021 plots them: an object's own style; by ByBlock that of the
    /// reference it is in; by ByLayer its layer's. A reference's ByLayer is its own layer's, layer 0 too.
    /// </summary>
    public sealed class PlotStyleInBlockTests : IDisposable
    {
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "psb-" + Guid.NewGuid().ToString("N"));

        public PlotStyleInBlockTests()
        {
            Directory.CreateDirectory(_folder);
            CadPlotStyleSheet sheet = CadPlotStyleSheet.NewNamed();
            sheet.AddStyle("Black").Rgb = 0;
            sheet.Save(Path.Combine(_folder, "b.stb"));
        }

        public void Dispose()
        {
            WaitingRoutines.EndAll();
            Directory.Delete(_folder, true);
        }

        [Fact]
        public void ObjectsOfBlocksTakeTheStylesAutoCadGivesThem()
        {
            var db = new DxfDatabase("AC1027");
            db.SetHeader("$PSTYLEMODE", new DxfTypedValue(290, "0"));
            CadDocument document = CadDocument.From(db, "b.dxf");
            document.PlotStyleFolder = _folder;
            CadCommandSession session = Session(document);
            Assert.True(CadLayerEditor.Add(document, "LS").Succeeded);
            Assert.True(CadLayerEditor.Add(document, "LN").Succeeded);
            CadPlotSettings.LayoutOf(document, document.CurrentSpace).CurrentStyleSheet = "b.stb";
            Run(session, "-LAYER", "PStyle", "Black", "LS", Enter);

            Line(session, 0, "0", "ByBlock");
            Block(session, "K");

            Line(session, 10, "0", "Black");
            Line(session, 20, "LS", null);
            Line(session, 30, "LN", null);
            Line(session, 40, "0", "ByBlock");
            Line(session, 50, "0", null);
            Insert(session, "K", 0, 60, "0", null);
            Insert(session, "K", 0, 70, "LS", null);
            Insert(session, "K", 0, 80, "0", "ByBlock");
            Insert(session, "K", 0, 90, "0", "Black");
            Block(session, "B");

            Insert(session, "B", 0, 0, "0", null);
            Insert(session, "B", 100, 0, "0", "Black");
            Insert(session, "B", 200, 0, "LS", null);

            Assert.Equal(new[] { "SSNNNNSNS", "SSNSNNSSS", "SSNSSNSSS" }, Plotted(document));

            // The style of a reference changed is taken by what it draws.
            DxfBlockReference first = document.Database.ModelSpace.OfType<DxfBlockReference>().First();
            Run(session, "CHPROP", new[] { first.Handle }, Enter, "PLotstyle", "Black", Enter);
            Assert.Equal("SSNSNNSSS", Plotted(document)[0]);
            Assert.True(document.Undo());
            Assert.Equal("SSNNNNSNS", Plotted(document)[0]);
        }

        [Fact]
        public void AnObjectOfAnXrefKeepsItsStyleByName()
        {
            // The handle of "Black" in the xref names no style in the host.
            string xref = Path.Combine(_folder, "x.dxf");
            CadDocument other = Named();
            CadCommandSession drawing = Session(other);
            Assert.True(CadLayerEditor.Add(other, "LS").Succeeded);
            Run(drawing, "-LAYER", "PStyle", "Black", "LS", Enter);
            Line(drawing, 0, "0", null);
            Line(drawing, 10, "0", "Black");
            other.Database.Save(xref);

            CadDocument document = Named();
            string host = Path.Combine(_folder, "h.dxf");
            var reference = new DxfBlockReference(
                new GeometryHelper.Geometry.GeoPoint3(0, 0, 0),
                document.Database.AttachXref(".\\x.dxf", "x")
            );
            document.Database.ModelSpace.AppendEntity(reference);
            document.Database.Save(host);
            document = CadDocument.Open(host);
            document.PlotStyleFolder = _folder;
            CadPlotStyleResolver resolver = CadPlotStyleResolver.Create(document, "b.stb");

            Assert.Equal(
                "NS",
                new string(
                    document
                        .GetDisplay(document.ModelSpace)
                        .Items.OrderBy(i => i.Bounds.MinY)
                        .Select(i => resolver.PenFor(i).Rgb == 0 ? 'S' : 'N')
                        .ToArray()
                )
            );
        }

        private CadDocument Named()
        {
            var db = new DxfDatabase("AC1027");
            db.SetHeader("$PSTYLEMODE", new DxfTypedValue(290, "0"));
            CadDocument document = CadDocument.From(db, "b.dxf");
            document.PlotStyleFolder = _folder;
            CadPlotSettings.LayoutOf(document, document.CurrentSpace).CurrentStyleSheet = "b.stb";
            return document;
        }

        private static string[] Plotted(CadDocument document)
        {
            CadPlotStyleResolver resolver = CadPlotStyleResolver.Create(document, "b.stb");
            var items = document.GetDisplay(document.ModelSpace).Items;
            return new[] { 0, 100, 200 }
                .Select(x => new string(
                    items
                        .Where(i => Math.Abs(i.Bounds.MinX - x) < 1.0)
                        .OrderBy(i => i.Bounds.MinY)
                        .Select(i => resolver.PenFor(i).Rgb == 0 ? 'S' : 'N')
                        .ToArray()
                ))
                .ToArray();
        }

        private static void Line(CadCommandSession session, double y, string layer, string style)
        {
            var line = new DxfLine(
                new GeometryHelper.Geometry.GeoPoint3(0, y, 0),
                new GeometryHelper.Geometry.GeoPoint3(80, y, 0)
            );
            session.Document.ApplyEdit("Add", null, s => s.Append(session.Document.ModelSpace, line));
            line.Layer = layer;
            line.Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 1);
            Styled(session, line.Handle, style);
        }

        private static void Insert(
            CadCommandSession session,
            string name,
            double x,
            double y,
            string layer,
            string style
        )
        {
            Run(session, "-INSERT", name, x + "," + y, "1", "1", "0");
            DxfBlockReference reference = session.Document.Database.ModelSpace.OfType<DxfBlockReference>().Last();
            reference.Layer = layer;
            Styled(session, reference.Handle, style);
        }

        private static void Styled(CadCommandSession session, string handle, string style)
        {
            if (style != null)
            {
                Run(session, "CHPROP", new[] { handle }, Enter, "PLotstyle", style, Enter);
            }
        }

        private static void Block(CadCommandSession session, string name)
        {
            string[] all = session.Document.Database.ModelSpace.Select(e => e.Handle).ToArray();
            Run(session, "-BLOCK", name, "0,0", all, Enter);
        }
    }
}

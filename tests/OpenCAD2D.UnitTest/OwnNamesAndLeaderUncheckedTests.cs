using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Wpf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// What C37's review left unchecked: REFEDIT of a block holding names of the drawing's own with a |, layer filters of such
    /// names, and an annotative leader plotted to PDF and pasted into another drawing.
    /// </summary>
    public sealed class OwnNamesAndLeaderUncheckedTests : IDisposable
    {
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "c41-own-" + Guid.NewGuid().ToString("N"));

        public OwnNamesAndLeaderUncheckedTests() => Directory.CreateDirectory(_folder);

        public void Dispose()
        {
            WaitingRoutines.EndAll();
            Directory.Delete(_folder, true);
        }

        private static void Add(DxfSymbolTable table, DxfSymbolTableRecord record, string name, List<Action> rename)
        {
            record.Name = name.Replace('|', '_');
            table.Add(record);
            rename.Add(() => record.Name = name);
        }

        private static CadDocument BlockOfOwnNames()
        {
            DxfDatabase db = CadTemplate.CreateMetric();
            var rename = new List<Action>();
            Add(db.LayerTable, new DxfLayerTableRecord(), "x|z", rename);
            Add(db.LinetypeTable, new DxfLinetypeTableRecord(), "x|zl", rename);
            Add(db.TextStyleTable, new DxfTextStyleTableRecord(), "x|zs", rename);
            var block = new DxfBlockTableRecord { Name = "B", Origin = new GeoPoint3(0, 0, 0) };
            db.BlockTable.Add(block);
            block.AppendEntity(
                new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0)) { Layer = "x_z", Linetype = "x_zl" }
            );
            var text = new DxfDBText
            {
                Position = new GeoPoint3(0, 10, 0),
                TextString = "own",
                Height = 2.5,
            };
            block.AppendEntity(text);
            text.TextStyleName = "x_zs";
            db.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 0, 0), block));
            rename.ForEach(a => a());
            return CadDocument.From(db, "own.dxf");
        }

        private static string InBlock(CadDocument document) =>
            string.Join(
                ";",
                document
                    .Database.BlockTable["B"]
                    .Where(e => !e.IsErased)
                    .Select(e => e.Layer + " " + e.Linetype + (e is DxfDBText t ? " " + t.TextStyleName : ""))
            );

        private CadDocument Reopen(CadDocument document, string name)
        {
            string path = Path.Combine(_folder, name);
            CadDrawingFile.Save(document.Database, path);
            return CadDocument.From(CadDrawingFile.Open(path), name);
        }

        [Theory]
        [InlineData("Save")]
        [InlineData("Discard")]
        public void RefEditOfABlockHoldingOwnNamesKeepsThem(string close)
        {
            CadDocument document = BlockOfOwnNames();
            string before = InBlock(document);
            CadCommandSession session = Session(document);

            Run(session, "-REFEDIT", P(50, 0), "O", "A");
            Assert.NotNull(document.RefEdit);
            Run(session, "LINE", P(0, 20), P(100, 20), Enter, "REFCLOSE", close);

            Assert.Null(document.RefEdit);
            Assert.StartsWith(before, InBlock(document));
            Assert.Equal(InBlock(document), InBlock(Reopen(document, close + ".dwg")));
        }

        [Fact]
        public void ALayerFilterFindsNamesWithABar()
        {
            CadDocument document = BlockOfOwnNames();
            Assert.True(CadLayerFilters.AddProperty(document, null, "Bars", "NAME==\"x|*\"").Succeeded);
            CadDocument again = Reopen(document, "filter.dwg");

            Assert.Equal("NAME==\"x|*\"", CadLayerFilters.Read(again.Database).Single().Expression);
        }

        private static CadDocument AnnotativeLeader(out DxfLeader leader)
        {
            CadDocument document = AnnotativeDimensionTests.Scaled(true);
            CadCommandSession session = Session(document);
            Run(session, "LEADER", P(0, 0), P(800, 800), Enter, "ABC", Enter);
            leader = All<DxfLeader>(document.ModelSpace).Single();
            Run(
                session,
                "-OBJECTSCALE",
                new[] { leader.Handle, leader.Annotation.Handle },
                Enter,
                "Add",
                "1:50",
                Enter
            );
            return document;
        }

        [Fact]
        public void AnAnnotativeLeaderIsPlottedToPdf()
        {
            CadDocument document = AnnotativeLeader(out _);

            using (var memory = new MemoryStream())
            {
                var sheet = new CadPlotSettings
                {
                    Area = CadPlotArea.Window,
                    Window = new DisplayBox(-100, -100, 1000, 1000),
                    FitToPaper = true,
                };
                CadPdfWriter.Write(memory, document, document.ModelSpace, sheet, DisplayBox.Empty);
                string pdf = Encoding.GetEncoding("iso-8859-1").GetString(memory.ToArray());
                Assert.StartsWith("%PDF", pdf);
                Assert.True(pdf.Length > 1000);
            }
        }

        [Fact]
        public void AnAnnotativeLeaderPastedIntoAnotherDrawingKeepsItsNoteAndFollowsIt()
        {
            CadDocument source = AnnotativeLeader(out DxfLeader leader);
            var clipboard = new CadMemoryClipboard();
            CadCommandSession from = Session(source);
            from.Clipboard = clipboard;
            Run(from, "COPYCLIP", new[] { leader.Handle, leader.Annotation.Handle }, Enter);
            CadDocument target = AnnotativeDimensionTests.Scaled(true);
            CadCommandSession to = Session(target);
            to.Clipboard = clipboard;

            Run(to, "PASTEORIG");

            DxfLeader pasted = All<DxfLeader>(target.ModelSpace).Single();
            var words = Assert.IsType<DxfMText>(pasted.Annotation);
            GeoPoint3 end = pasted.LastVertex;
            Run(to, "MOVE", new[] { words.Handle }, Enter, "0,0", "700,300");
            pasted = All<DxfLeader>(target.ModelSpace).Single();
            Assert.Equal(end.X + 700, pasted.LastVertex.X, 3);
            Assert.Equal(end.Y + 300, pasted.LastVertex.Y, 3);
        }
    }
}

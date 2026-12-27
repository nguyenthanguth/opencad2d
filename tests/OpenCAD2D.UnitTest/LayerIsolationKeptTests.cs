using System;
using System.Linq;
using GeometryHelper.Dwg;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// LAYISO's state kept in the drawing as AutoCAD 2021 keeps it, the layer state _LAYISO_STATE, so that LAYUNISO restores
    /// the layers after a save and an open (accoreconsole, 2026-12-27).
    /// </summary>
    public sealed class LayerIsolationKeptTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        // Layers A, B and C with a line each, C off.
        private static (CadDocument Document, string Handle) Drawing()
        {
            CadDocument document = Blank();
            string first = null;

            foreach (string name in new[] { "A", "B", "C" })
            {
                document.Database.LayerTable.Add(new DxfLayerTableRecord { Name = name });
                var line = new DxfLine(new GeoPoint3(0, name[0], 0), new GeoPoint3(10, name[0], 0)) { Layer = name };
                document.Database.ModelSpace.AppendEntity(line);
                first = first ?? line.Handle;
            }

            document.Database.LayerTable["C"].IsOff = true;
            return (document, first);
        }

        private static string Off(CadDocument document) =>
            string.Join(" ", new[] { "A", "B", "C" }.Where(n => document.Database.LayerTable[n].IsOff));

        [Theory]
        [InlineData("dxf")]
        [InlineData("dwg")]
        public void LayunisoRestoresAfterTheDrawingIsSavedAndOpened(string format)
        {
            (CadDocument document, string handle) = Drawing();
            Run(Session(document), "LAYISO", new[] { handle }, Enter);
            Assert.Equal("B C", Off(document));
            Assert.Equal("A", document.Database.Clayer);

            // AutoCAD restores nothing from a state that does not name the layout it was made in.
            Assert.Equal(
                document.Database.Layouts.Single(l => l.LayoutName == "Model").Handle,
                document
                    .Database.LayerStateManager.LayerStatesDictionary.GetXDataForApplication("AcLayerTools")
                    .First(v => v.TypeCode == 1000)
                    .Value
            );

            CadDocument again = CadDocument.From(Reopened(document.Database, format), "again." + format);
            Run(Session(again), "LAYUNISO");

            Assert.Equal("C", Off(again));
            Assert.Equal("0", again.Database.Clayer);
            Assert.DoesNotContain("_LAYISO_STATE", again.Database.LayerStateManager.GetLayerStateNames(true, true));
        }

        [Fact]
        public void UTakesTheStateBackWithLayisoAndPutsItBackWithLayuniso()
        {
            (CadDocument document, string handle) = Drawing();
            CadCommandSession session = Session(document);
            Run(session, "LAYISO", new[] { handle }, Enter, "U");
            Run(session, "LAYUNISO");
            Assert.Contains("No layers to restore from LAYISO command.", session.History);

            Run(session, "LAYISO", new[] { handle }, Enter, "LAYUNISO", "U", "LAYUNISO");
            Assert.Equal("C", Off(session.Document));
        }

        [Fact]
        public void ADrawingWithNowhereToKeepTheStateIsStillIsolatedAndRestored_AndUndoneStepByStep()
        {
            // A DXF with no OBJECTS section, as R12's.
            CadDocument document = Plan();
            CadCommandSession session = Run(Session(document), "LAYISO", new[] { "A1" }, Enter);
            Assert.True(document.Database.LayerTable["0"].IsOff);

            Run(session, "LAYUNISO");
            Assert.False(document.Database.LayerTable["0"].IsOff);
            Assert.Equal("0", document.Database.Clayer);

            Run(session, "U");
            Assert.True(document.Database.LayerTable["0"].IsOff);

            // U took the state back with the layers, so LAYUNISO restores once more; then there is nothing left.
            Run(session, "LAYUNISO");
            Assert.False(document.Database.LayerTable["0"].IsOff);
            Run(session, "LAYUNISO");
            Assert.Equal("No layers to restore from LAYISO command.", session.History.Last());
        }

        private static DxfDatabase Reopened(DxfDatabase database, string format)
        {
            if (format == "dxf")
            {
                return DxfDatabase.Parse(database.ToText());
            }

            string path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".dwg");

            try
            {
                DwgWriter.Write(database, path);
                return DwgReader.Open(path);
            }
            finally
            {
                System.IO.File.Delete(path);
            }
        }
    }
}

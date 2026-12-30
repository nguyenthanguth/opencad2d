using System;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Which of the drawings a sheet list reads it keeps (C77, reviewed): the first it read, so that a list published in its
    /// order reads again only those it had no room for; a drawing written over is planned as its file holds it, held or not;
    /// and what a drawing's external references hold is counted with it.
    /// </summary>
    public sealed class PublishHeldDrawingsOrderTests : IDisposable
    {
        private readonly string _folder = Path.Combine(
            Path.GetTempPath(),
            "PublishHeldOrder-" + Guid.NewGuid().ToString("N")
        );

        public PublishHeldDrawingsOrderTests()
        {
            Directory.CreateDirectory(_folder);
        }

        public void Dispose()
        {
            try
            {
                Directory.Delete(_folder, true);
            }
            catch (IOException)
            {
                // A file still held is left for the system to clear.
            }
        }

        private string Drawing(string name, int lines = 1, string xref = null)
        {
            DxfDatabase database = CadTemplate.CreateMetric();

            for (int i = 0; i < lines; i++)
            {
                database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, i, 0), new GeoPoint3(1000, 500 + i, 0)));
            }

            string path = Path.Combine(_folder, name);
            CadDocument document = CadDocument.From(database, path);

            if (xref != null)
            {
                database.ModelSpace.AppendEntity(
                    new DxfBlockReference(GeoPoint3.Origin, database.AttachXref(xref, "REF"))
                );
            }

            document.SaveAs(path);
            return path;
        }

        [Fact]
        public void TheFirstDrawingsReadStayHeld()
        {
            string[] files = Enumerable.Range(0, 5).Select(i => Drawing("d" + i + ".dwg")).ToArray();
            var list = new CadPublishList(null) { Budget = CadPublishDrawing.WeightOf(files[0]) * 7 / 2 };

            foreach (string file in files)
            {
                list.AddDrawing(file, out _);
            }

            var held = list.Sheets.Where(s => s.IsModel).Select(s => s.Held != null).ToArray();

            Assert.Equal(new[] { true, true, false, false, true }, held);
        }

        [Theory]
        [InlineData(0L, false)]
        [InlineData(1L << 40, true)]
        public void DrawingsAreHeldByWhatTheMachineHasFree(long free, bool held)
        {
            var list = new CadPublishList(null) { FreeMemory = () => free };
            list.AddDrawing(Drawing("a.dwg"), out _);
            list.AddDrawing(Drawing("b.dwg"), out _);

            Assert.Equal(held, list.Sheets[0].Held != null);
        }

        [Fact]
        public void ADrawingHeldAndWrittenOverIsPlannedAsItsFileHoldsIt()
        {
            string a = Drawing("a.dwg");
            var list = new CadPublishList(null);
            list.AddDrawing(a, out _);
            CadDocument changed = CadDocument.Open(a);
            Assert.True(
                new CadPlotSettings { Paper = CadPaper.Standard[1] }
                    .SaveAsPageSetup(changed, "New")
                    .Succeeded
            );
            changed.SaveAs(a);

            Assert.Null(list.Plan(null)[1].Skipped);
            Assert.Contains("New", list.PageSetupNames(list.Sheets[1]));
        }

        [Fact]
        public void WhatTheExternalReferencesHoldIsCountedWithTheirDrawing()
        {
            string large = Drawing("large.dwg", 3000);
            string host = Drawing("host.dwg", 1, large);
            string other = Drawing("other.dwg");
            long own = CadPublishDrawing.WeightOf(host) + CadPublishDrawing.WeightOf(other);
            var list = new CadPublishList(null) { Budget = own + CadPublishDrawing.WeightOf(large) / 2 };
            list.AddDrawing(host, out _);
            list.AddDrawing(other, out _);

            Assert.Null(list.Sheets[0].Held);
        }
    }
}

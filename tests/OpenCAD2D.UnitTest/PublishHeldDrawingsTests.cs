using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The drawings a sheet list reads from files are held only while the list has room for them (C77): a list of many large
    /// drawings does not hold them all, and what the list says and plans stays as it was with every drawing held.
    /// </summary>
    public class PublishHeldDrawingsTests : IDisposable
    {
        private readonly string _folder = Path.Combine(
            Path.GetTempPath(),
            "PublishHeld-" + Guid.NewGuid().ToString("N")
        );

        public PublishHeldDrawingsTests()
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

        /// <summary>A drawing saved with a line in model space and the page setups A4 sheet, of a layout, and Room, of model space.</summary>
        private string Drawing(string name, double length = 1000)
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(length, 500, 0)));
            string path = Path.Combine(_folder, name);
            CadDocument document = CadDocument.From(database, path);
            var setup = new CadPlotSettings { Paper = CadPaper.Standard[4] };
            Assert.True(setup.SaveAsPageSetup(document, "A4 sheet").Succeeded);
            Assert.True(setup.SaveAsPageSetup(document, "Room", true).Succeeded);
            document.SaveAs(path);
            return path;
        }

        private static CadPublishList List(long budget) => new CadPublishList(null) { Budget = budget };

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static WeakReference DocumentOfFirst(CadPublishList list) => new WeakReference(list.Sheets[0].Document);

        private static void Collect()
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
        }

        [Fact]
        public void ADrawingIsLetGoAsTheNextIsReadWhereTheListHasNoRoomForBoth()
        {
            CadPublishList list = List(1);
            list.AddDrawing(Drawing("a.dwg"), out _);
            WeakReference first = DocumentOfFirst(list);
            list.AddDrawing(Drawing("b.dwg"), out _);
            Collect();

            Assert.False(first.IsAlive);
            Assert.All(list.Sheets.Take(2), s => Assert.True(s.IsLoaded));
        }

        [Fact]
        public void DrawingsTheListHasRoomForStayHeld()
        {
            CadPublishList list = List(64 * 1024 * 1024);
            list.AddDrawing(Drawing("a.dwg"), out _);
            CadDocument first = list.Sheets[0].Document;
            list.AddDrawing(Drawing("b.dwg"), out _);

            Assert.Same(first, list.Sheets[0].Document);
        }

        [Fact]
        public void WhatTheDialogAsksOfADrawingLetGoReadsNothing()
        {
            CadPublishList list = List(1);
            list.AddDrawing(Drawing("a.dwg"), out _);
            list.AddDrawing(Drawing("b.dwg"), out _);
            CadPublishSheet model = list.Sheets[0];
            CadPublishSheet layout = list.Sheets[1];

            Assert.Equal(new[] { "Room" }, list.PageSetupNames(model));
            Assert.Equal(new[] { "A4 sheet" }, list.PageSetupNames(layout));
            Assert.Equal(string.Empty, list.CurrentSetupOf(layout));
            Assert.EndsWith("a.pdf", list.MultiSheetFile());
            Assert.Equal("Cannot use model tab setup in paper space.", list.SetPageSetup(layout, "room"));
            Assert.Null(list.SetPageSetup(layout, "a4 SHEET"));
            Assert.Null(layout.Held);
            Assert.Null(model.Held);
        }

        [Fact]
        public void ThePlanIsTheSameWhetherTheDrawingsAreHeldOrLetGo()
        {
            string a = Drawing("a.dwg");
            string b = Drawing("b.dwg");
            string setups = Drawing("setups.dwg");

            List<string> Planned(long budget)
            {
                CadPublishList list = List(budget);
                list.AddDrawing(a, out _);
                list.AddDrawing(b, out _);
                list.AddLayout(b, "Nowhere", "none");
                Assert.Null(list.SetPageSetup(list.Sheets[1], "A4 sheet", setups));
                Assert.Null(list.SetPageSetup(list.Sheets[2], "Room"));
                list.AddDrawing(setups, out _);
                return list.Plan(null)
                    .Select(s =>
                        s.Sheet.Name
                        + " "
                        + s.Skipped
                        + " "
                        + s.Settings?.Paper.Name
                        + " "
                        + s.Settings?.Area
                        + " "
                        + Path.GetFileName(s.File)
                    )
                    .ToList();
            }

            Assert.Equal(Planned(long.MaxValue), Planned(1));
        }

        [Fact]
        public void ADrawingLetGoAndWrittenSinceIsPlannedAsItsFileHoldsIt_AndOneTakenAwayIsNotFound()
        {
            string a = Drawing("a.dwg");
            string b = Drawing("b.dwg");
            CadPublishList list = List(1);
            list.AddDrawing(a, out _);
            list.AddDrawing(b, out _);
            list.AddDrawing(Drawing("c.dwg"), out _);

            CadDocument changed = CadDocument.Open(a);
            Assert.True(
                new CadPlotSettings { Paper = CadPaper.Standard[1] }
                    .SaveAsPageSetup(changed, "New")
                    .Succeeded
            );
            changed.SaveAs(a);
            File.Delete(b);
            IReadOnlyList<CadPublishStep> steps = list.Plan(null);

            Assert.Contains("New", list.PageSetupNames(list.Sheets[1]));
            Assert.Null(steps[0].Skipped);
            Assert.Equal(CadPublishSheet.DrawingNotFound, steps[2].Skipped);
            Assert.Equal(CadPublishSheet.DrawingNotFound, steps[3].Skipped);
        }

        [Fact]
        public void APageSetupOfAFileThatCannotBeReadDoesNotStopADrawingBeingLetGo()
        {
            string broken = Path.Combine(_folder, "broken.dwg");
            File.WriteAllText(broken, "AC1032 this is no drawing");
            string a = Drawing("a.dwg");
            CadPublishList saved = List(long.MaxValue);
            saved.AddDrawing(a, out _);
            string dsd = Path.Combine(_folder, "list.dsd");
            saved.Save(dsd);
            File.WriteAllText(dsd, File.ReadAllText(dsd).Replace("Setup=", "Setup=Big|" + broken));

            CadPublishList list = List(1);
            list.Load(dsd, false);
            list.AddDrawing(Drawing("b.dwg"), out _);

            Assert.All(list.Plan(null).Take(2), s => Assert.NotNull(s.Skipped));
        }

        [Fact]
        public void ACopyOfASheetOfADrawingLetGoIsOfTheSameDrawing()
        {
            CadPublishList list = List(1);
            list.AddDrawing(Drawing("a.dwg"), out _);
            list.AddDrawing(Drawing("b.dwg"), out _);
            CadPublishSheet copy = list.Copy(new[] { list.Sheets[0] }).Single();

            Assert.True(copy.IsLoaded);
            Assert.Null(copy.Held);
            Assert.Same(list.Sheets[0].Document, copy.Document);
            Assert.Empty(list.AddDrawing(Path.Combine(_folder, "a.dwg"), out _));
        }
    }
}

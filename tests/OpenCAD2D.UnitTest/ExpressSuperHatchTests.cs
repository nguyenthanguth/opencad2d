using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>SUPERHATCH: copies of a block laid over the areas picked, clipped at their boundary, and wipeouts.</summary>
    public partial class ExpressToolsTests
    {
        [Fact]
        public void SuperHatch_ABlockOfTenFillsASquareWithAHundredCopies_AndUndoTakesThemBack()
        {
            CadDocument document = SuperHatchDrawing(Line(0, 0, 10, 10));
            SquareOf(document, 0, 0, 100);
            CadCommandSession session = Session(document);

            Run(session, "SUPERHATCH", "Block", "TILE", "0,0", "1", "1", "0", "Yes", Enter, "55,45", Enter);

            Assert.False(session.IsRunning);
            Assert.Contains(
                "Pick a window round the BLOCK: its width and height are the column and row spacing.",
                session.History
            );
            Assert.Contains("Done.", session.History);
            List<DxfBlockReference> copies = document.Database.ModelSpace.OfType<DxfBlockReference>().ToList();
            Assert.Equal(100, copies.Count);
            Assert.DoesNotContain(copies, r => r.SpatialFilter != null);
            Assert.Equal(100, copies.Select(r => (r.Position.X, r.Position.Y)).Distinct().Count());
            Assert.Equal(0.0, copies.Min(r => r.Position.X), 9);
            Assert.Equal(90.0, copies.Max(r => r.Position.X), 9);
            Assert.Single(document.Groups());
            AssertReopens(document);

            while (document.Undo()) { }

            Assert.Empty(document.Database.ModelSpace.OfType<DxfBlockReference>());
        }

        [Fact]
        public void SuperHatch_CopiesOnTheEdgeAreClipped_AndAnIslandIsLeftEmpty()
        {
            CadDocument document = SuperHatchDrawing(Line(0, 0, 10, 10));
            SquareOf(document, 0, 0, 45);
            SquareOf(document, 10, 10, 20);
            CadCommandSession session = Session(document);

            Run(session, "SUPERHATCH", "Block", "TILE", "0,0", "1", "1", "0", "Yes", "Extents", "5,5", Enter);

            List<DxfBlockReference> copies = document.Database.ModelSpace.OfType<DxfBlockReference>().ToList();

            // Five by five cells reach 45, the last column and row cut; the four of the island hold nothing.
            Assert.Equal(21, copies.Count);
            Assert.Equal(9, copies.Count(r => r.SpatialFilter != null));
            Assert.DoesNotContain(copies, r =>
                r.Position.X > 5 && r.Position.X < 25 && r.Position.Y > 5 && r.Position.Y < 25
            );
            AssertReopens(document);
        }

        [Fact]
        public void SuperHatch_AWindowSpacesTheCopies_AndOneInsideTheBlockIsRefused()
        {
            CadDocument document = SuperHatchDrawing(Line(0, 0, 10, 10));
            SquareOf(document, 0, 0, 100);
            CadCommandSession session = Session(document);

            Run(session, "SUPERHATCH", "Block", "TILE", "0,0", "1", "1", "0", "Yes", "1,1", "5,5");

            Assert.Contains("*Invalid* The window has to hold the whole BLOCK.", session.History);
            Run(session, "0,0", "20,25", "55,45", Enter);

            Assert.Equal(20, document.Database.ModelSpace.OfType<DxfBlockReference>().Count());
        }

        [Fact]
        public void SuperHatch_APlacementRefusedIsPlacedAgain_AndNoBoundaryLeavesNothing()
        {
            CadDocument document = SuperHatchDrawing(Line(0, 0, 10, 10));
            CadCommandSession session = Session(document);

            Run(session, "SUPERHATCH", "Block", "TILE", "500,0", "1", "1", "0", "No");
            Assert.Empty(document.Database.ModelSpace.OfType<DxfBlockReference>());
            Run(session, "TILE", "0,0", "1", "1", "0", "Yes", Enter, "500,500", Enter);

            Assert.Contains("Valid hatch boundary not found.", session.History);
            Assert.Contains("No area was picked: nothing is hatched.", session.History);
            Assert.Empty(document.Database.ModelSpace.OfType<DxfBlockReference>());
        }

        [Fact]
        public void SuperHatch_WipeoutCoversEachAreaRoundItsIslands()
        {
            CadDocument document = Blank();
            SquareOf(document, 0, 0, 100);
            SquareOf(document, 40, 40, 20);
            CadCommandSession session = Session(document);

            Run(session, "SUPERHATCH", "Wipeout", "5,5", Enter);

            Assert.Single(document.Database.ModelSpace.OfType<DxfWipeout>());
            AssertReopens(document);
        }

        [Fact]
        public void SuperHatch_SelectExistingLaysTheReferenceWithoutItsClip()
        {
            CadDocument document = SuperHatchDrawing(Line(0, 0, 10, 10));
            SquareOf(document, 0, 0, 20);
            var reference = new DxfBlockReference(new GeoPoint3(100, 0, 0), document.Database.BlockTable["TILE"]);
            Add(document, reference);
            CadCommandSession session = Session(document);

            Run(session, "SUPERHATCH", "Select", new[] { reference.Handle }, Enter, "5,5", Enter);

            List<DxfBlockReference> copies = document.Database.ModelSpace.OfType<DxfBlockReference>().ToList();

            // The one selected stays; four copies fill the square.
            Assert.Equal(5, copies.Count);
            Assert.Contains(copies, r => r.Handle == reference.Handle);
            Assert.DoesNotContain(copies, r => r.SpatialFilter != null);
        }

        [Fact]
        public void SuperHatch_AnImageIsLaidAndClippedAtTheEdge()
        {
            string png = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".png");
            File.WriteAllBytes(
                png,
                Convert.FromBase64String(
                    "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII="
                )
            );

            try
            {
                CadDocument document = Blank();
                SquareOf(document, 0, 0, 25);
                CadCommandSession session = Session(document);

                Run(session, "SUPERHATCH", "Image", png, "0,0", "10", "0", "Yes", Enter, "5,5", Enter);

                List<DxfRasterImage> images = document.Database.ModelSpace.OfType<DxfRasterImage>().ToList();
                Assert.Equal(9, images.Count);
                Assert.Equal(5, images.Count(i => i.ClipBoundaryType == DxfClipBoundaryType.Poly));
                AssertReopens(document);
            }
            finally
            {
                File.Delete(png);
            }
        }

        [Fact]
        public void SuperHatch_AnXrefIsAttachedAndLaid()
        {
            string dxf = Path.Combine(Path.GetTempPath(), "shx" + Guid.NewGuid().ToString("N") + ".dxf");
            var other = new DxfDatabase("AC1027");
            other.Insunits = DxfUnits.Millimeters;
            other.ModelSpace.AppendEntity(Line(0, 0, 10, 10));
            other.Save(dxf);

            try
            {
                CadDocument document = Blank();
                document.Database.Insunits = DxfUnits.Millimeters;
                SquareOf(document, 0, 0, 20);
                CadCommandSession session = Session(document);

                Run(session, "SUPERHATCH", "Xref", dxf, "0,0", "1", "1", "0", "Yes", Enter, "5,5", Enter);

                Assert.Equal(4, document.Database.ModelSpace.OfType<DxfBlockReference>().Count());
            }
            finally
            {
                File.Delete(dxf);
            }
        }

        private static CadDocument SuperHatchDrawing(DxfLine line)
        {
            CadDocument document = Blank();
            document.Database.Insunits = DxfUnits.Millimeters;
            var block = new DxfBlockTableRecord { Name = "TILE", Units = DxfUnits.Millimeters };
            document.Database.BlockTable.Add(block);
            block.AppendEntity(line);
            return document;
        }

        private static void SquareOf(CadDocument document, double x, double y, double size)
        {
            Add(document, Line(x, y, x + size, y));
            Add(document, Line(x + size, y, x + size, y + size));
            Add(document, Line(x + size, y + size, x, y + size));
            Add(document, Line(x, y + size, x, y));
        }
    }
}

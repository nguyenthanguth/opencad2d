using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using SkiaSharp;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// IMAGEFRAME and XCLIPFRAME: only the frames of images and of clipped references read them, so a change draws those
    /// entities again and keeps every other item of every space as it was, and the lists are as a REGEN makes them, item for
    /// item, after the change, its undo and its redo.
    /// </summary>
    public class FrameVariableRedrawTests : IDisposable
    {
        private readonly string _folder = Path.Combine(
            Path.GetTempPath(),
            "gk",
            "framevars-" + Guid.NewGuid().ToString("N")
        );

        public FrameVariableRedrawTests()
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

        /// <summary>A PNG of 40 by 30 pixels.</summary>
        private string Png()
        {
            string path = Path.Combine(_folder, "logo.png");

            using (var bitmap = new SKBitmap(new SKImageInfo(40, 30, SKColorType.Rgba8888, SKAlphaType.Unpremul)))
            {
                bitmap.Erase(SKColors.Red);

                using (SKData data = bitmap.Encode(SKEncodedImageFormat.Png, 100))
                {
                    File.WriteAllBytes(path, data.ToArray());
                }
            }

            return path;
        }

        private static DxfRasterImage Picture(DxfRasterImageDef definition, double x, double y)
        {
            var picture = new DxfRasterImage(definition);
            picture.SetOrientation(new GeoPoint3(x, y, 0), new GeoVector3(40, 0, 0), new GeoVector3(0, 30, 0));
            return picture;
        }

        /// <summary>
        /// A metric drawing of 40 lines, an image at (200, 0), a block PIC of an image and a line with an INSERT of it at (400, 0),
        /// a block OUTER that holds an INSERT of PIC with an INSERT of it at (600, 0), an image and a line on Layout1, and a block
        /// CLIPPED of one line with two INSERTs of it, at (0, 400) and (200, 400), the first clipped to a rectangle (XCLIP).
        /// </summary>
        private CadDocument Room(out CadCommandSession session, out string clipped, out string line)
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            DxfDBDictionary dictionary = DxfRasterImageDef.CreateImageDictionary(database);
            var definition = new DxfRasterImageDef(Png(), new GeoVector2(40, 30));
            dictionary.SetAt("logo", definition);
            database.ModelSpace.AppendEntity(Picture(definition, 200, 0));

            var pic = new DxfBlockTableRecord { Name = "PIC" };
            database.BlockTable.Add(pic);
            pic.AppendEntity(Picture(definition, 0, 0));
            pic.AppendEntity(new DxfLine(new GeoPoint3(0, 40, 0), new GeoPoint3(40, 40, 0)));
            database.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(400, 0, 0), pic));
            var outer = new DxfBlockTableRecord { Name = "OUTER" };
            database.BlockTable.Add(outer);
            outer.AppendEntity(new DxfBlockReference(new GeoPoint3(10, 10, 0), pic));
            database.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(600, 0, 0), outer));

            DxfLayout layout = database.Layouts.First(l => l.LayoutName == "Layout1");
            layout.Initialize();
            layout.BlockTableRecord.AppendEntity(Picture(definition, 20, 20));
            layout.BlockTableRecord.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(50, 0, 0)));

            var box = new DxfBlockTableRecord { Name = "CLIPPED" };
            database.BlockTable.Add(box);
            box.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 100, 0)));
            var first = new DxfBlockReference(new GeoPoint3(0, 400, 0), box);
            database.ModelSpace.AppendEntity(first);
            clipped = first.Handle;
            database.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(200, 400, 0), box));

            for (int i = 0; i < 40; i++)
            {
                database.ModelSpace.AppendEntity(
                    new DxfLine(new GeoPoint3(i * 10, 800, 0), new GeoPoint3(i * 10 + 5, 805, 0))
                );
            }

            line = database.ModelSpace.OfType<DxfLine>().Last().Handle;
            CadDocument document = CadDocument.From(database, "frames.dxf");
            session = Session(document);
            Run(session, "XCLIP", new[] { clipped }, Enter, "New boundary", "Rectangular", P(0, 400), P(50, 450));
            return document;
        }

        /// <summary>Every space's list as text, with the clip frames kept for picking.</summary>
        private static List<string> Describes(CadDocument document)
        {
            var all = new List<string>();
            List<CadSpace> spaces = document.Spaces.ToList();

            // The Block Editor's space is drawn as the others are, but is not among them.
            if (document.BlockEditor != null)
            {
                spaces.Add(document.BlockEditor.Space);
            }

            foreach (CadSpace space in spaces)
            {
                DisplayList2 list = document.GetDisplay(space);
                all.Add("space " + space.Name + " hidden " + list.HiddenClipFrameCount);
                all.AddRange(DisplayPatchTests.Describe(list));
            }

            return all;
        }

        /// <summary>The spaces' lists as they stand, then those a REGEN makes, which the first must equal item for item.</summary>
        private static void AssertSameAsRegen(CadDocument document)
        {
            List<string> patched = Describes(document);
            document.Regen();
            Assert.Equal(Describes(document), patched);
        }

        [Fact]
        public void ImageframeChanged_DrawsTheImagesAgain_ToTheListARegenMakes_AndKeepsTheOtherItems()
        {
            CadDocument document = Room(out CadCommandSession session, out _, out string line);
            DisplayList2 before = document.GetDisplay(document.ModelSpace);
            DisplayItem2 stroke = Assert.Single(before.Items, i => i.Handle == line);
            DxfRasterImage image = document.ModelSpace.Block.OfType<DxfRasterImage>().Single();
            int framed = before.Items.Count(i => i.Handle == image.Handle);
            AssertSameAsRegen(document);

            foreach (string value in new[] { "0", "2", "1" })
            {
                before = document.GetDisplay(document.ModelSpace);
                stroke = Assert.Single(before.Items, i => i.Handle == line);
                Run(session, "IMAGEFRAME", value);

                DisplayList2 after = document.GetDisplay(document.ModelSpace);
                Assert.Same(stroke, Assert.Single(after.Items, i => i.Handle == line));
                Assert.Equal(value == "0" ? 1 : framed, after.Items.Count(i => i.Handle == image.Handle));
                Assert.Equal(value == "2", after.Items.Where(i => i.Handle == image.Handle).Any(i => i.IsNotPlotted));
                AssertSameAsRegen(document);
            }
        }

        [Fact]
        public void ImageframeChanged_DrawsTheImagesOfBlocksAndOfSheetsAgain_AndItsUndoAndRedoAreAsARegenMakesThem()
        {
            CadDocument document = Room(out CadCommandSession session, out _, out _);
            AssertSameAsRegen(document);

            Run(session, "IMAGEFRAME", "0");
            AssertSameAsRegen(document);

            Run(session, "IMAGEFRAME", "2");
            AssertSameAsRegen(document);

            Assert.True(document.Undo());
            AssertSameAsRegen(document);
            Assert.True(document.Undo());
            AssertSameAsRegen(document);
            Assert.True(document.Redo());
            AssertSameAsRegen(document);
            Assert.True(document.Redo());
            AssertSameAsRegen(document);
        }

        [Fact]
        public void ImageframeChanged_InADrawingWithNoImage_DrawsNothingAgain_AndALaterImageIsFramedAsItSays()
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)));
            string path = Path.Combine(_folder, "empty.dxf");
            database.Save(path);
            CadDocument document = CadDocument.Open(path);
            CadCommandSession session = Session(document);
            DisplayList2 before = document.GetDisplay(document.ModelSpace);

            Run(session, "IMAGEFRAME", "0");
            Assert.Same(before, document.GetDisplay(document.ModelSpace));

            // The builder read IMAGEFRAME 0 when it was made again, so the picture attached next has no frame.
            Run(session, "-IMAGE", "A", Png(), "10,20", Enter, Enter);
            DxfRasterImage image = Assert.Single(All<DxfRasterImage>(document.ModelSpace));
            Assert.DoesNotContain(document.GetDisplay(document.ModelSpace).Items.OfType<DisplayPolyline2>(), p =>
                p.Handle == image.Handle
            );
            AssertSameAsRegen(document);
        }

        [Fact]
        public void ImageframeChanged_WhileTheBlockEditorIsOpen_DrawsTheImageOfTheEditorsSpaceAgain_AsARegenDraws_ItAndItsUndo()
        {
            CadDocument document = Room(out CadCommandSession session, out _, out _);
            Assert.True(document.OpenBlockEditor("PIC").Succeeded);
            CadSpace editor = document.BlockEditor.Space;
            DxfRasterImage image = Assert.Single(All<DxfRasterImage>(editor));
            DxfLine stroke = Assert.Single(All<DxfLine>(editor));
            DisplayItem2 kept = Assert.Single(document.GetDisplay(editor).Items, i => i.Handle == stroke.Handle);
            AssertSameAsRegen(document);

            foreach (string value in new[] { "0", "2", "1" })
            {
                kept = Assert.Single(document.GetDisplay(editor).Items, i => i.Handle == stroke.Handle);
                Run(session, "IMAGEFRAME", value);

                DisplayList2 after = document.GetDisplay(editor);
                Assert.Same(kept, Assert.Single(after.Items, i => i.Handle == stroke.Handle));
                Assert.Equal(value == "0" ? 1 : 2, after.Items.Count(i => i.Handle == image.Handle));
                AssertSameAsRegen(document);
            }

            Assert.True(document.Undo());
            AssertSameAsRegen(document);
        }

        [Fact]
        public void XclipframeChanged_DrawsAClippedReferenceInsideABlockAgain_AsARegenDraws_ItAndItsUndo()
        {
            CadDocument document = Room(out CadCommandSession session, out string clipped, out string line);

            // The clipped INSERT put in a block, which an INSERT in model space draws, and the original taken away.
            Run(session, "-BLOCK", "NEST", P(0, 400), new[] { clipped }, Enter);
            DxfBlockTableRecord nest = document.Database.BlockTable["NEST"];
            Assert.Single(nest.OfType<DxfBlockReference>(), r => r.SpatialFilter != null);
            var outer = new DxfBlockReference(new GeoPoint3(0, 1200, 0), nest);
            document.ModelSpace.Block.AppendEntity(outer);
            document.Regen();
            AssertSameAsRegen(document);

            foreach (string value in new[] { "0", "1", "2" })
            {
                DisplayItem2 stroke = Assert.Single(document.GetDisplay(document.ModelSpace).Items, i =>
                    i.Handle == line
                );
                Run(session, "XCLIPFRAME", value);

                DisplayList2 after = document.GetDisplay(document.ModelSpace);
                Assert.Same(stroke, Assert.Single(after.Items, i => i.Handle == line));
                Assert.Equal(
                    value != "0",
                    after.Items.Any(i => i.Handle == outer.Handle && i is DisplayPolyline2 p && p.IsClipFrame)
                );
                AssertSameAsRegen(document);
            }

            Assert.True(document.Undo());
            AssertSameAsRegen(document);
        }

        [Fact]
        public void XclipframeChanged_DrawsTheClippedReferencesAgain_ToTheListARegenMakes_AndKeepsTheOtherItems()
        {
            CadDocument document = Room(out CadCommandSession session, out string clipped, out string line);
            AssertSameAsRegen(document);

            foreach (string value in new[] { "0", "1", "2", "0" })
            {
                DisplayList2 before = document.GetDisplay(document.ModelSpace);
                DisplayItem2 stroke = Assert.Single(before.Items, i => i.Handle == line);
                Run(session, "XCLIPFRAME", value);

                DisplayList2 after = document.GetDisplay(document.ModelSpace);
                Assert.Same(stroke, Assert.Single(after.Items, i => i.Handle == line));
                Assert.Equal(value == "0" ? 1 : 0, after.HiddenClipFrameCount);
                Assert.Equal(
                    value != "0",
                    after.Items.Any(i => i.Handle == clipped && i is DisplayPolyline2 p && p.IsClipFrame)
                );
                AssertSameAsRegen(document);
            }

            Assert.True(document.Undo());
            AssertSameAsRegen(document);
            Assert.True(document.Redo());
            AssertSameAsRegen(document);
        }
    }
}

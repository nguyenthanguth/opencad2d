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
    /// <summary>
    /// What the Reference panel of the Insert tab runs, as AutoCAD 2021's: CLIP sending the one object picked to XCLIP, IMAGECLIP
    /// or PDFCLIP by its kind, ADJUST sending the selection to IMAGEADJUST or PDFADJUST, FRAME setting the frames of images, PDF
    /// underlays and clipped references together (3 where they differ), and PDFFRAME, PDFOSNAP and FRAME each one undo step.
    /// </summary>
    public class ClipAdjustFrameTests : IDisposable
    {
        private readonly string _folder = Path.Combine(
            Path.GetTempPath(),
            "gk",
            "clip-" + Guid.NewGuid().ToString("N")
        );

        public ClipAdjustFrameTests()
        {
            Directory.CreateDirectory(_folder);
            CadPdfCache.Clear();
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

        /// <summary>A PDF of one page, 200 by 100 points, with a red rectangle.</summary>
        private string OnePage()
        {
            var file = new PdfTestFile();
            int pages = file.Reserve();
            int content = file.AddStream(string.Empty, "1 0 0 rg 20 20 100 50 re f");
            int page = file.Add(
                "<< /Type /Page /Parent " + pages + " 0 R /MediaBox [0 0 200 100] /Contents " + content + " 0 R >>"
            );
            file.Set(pages, "<< /Type /Pages /Count 1 /Kids [" + page + " 0 R] >>");
            int root = file.Add("<< /Type /Catalog /Pages " + pages + " 0 R >>");
            string path = Path.Combine(_folder, "sample.pdf");
            File.WriteAllBytes(path, file.Build(root));
            return path;
        }

        /// <summary>
        /// A metric drawing with a block reference of BB (a line 20 long) at (100, 100), an image at (200, 0), a line, and a PDF
        /// underlay attached at (300, 0).
        /// </summary>
        private CadDocument Room(
            out CadCommandSession session,
            out string reference,
            out string image,
            out string line,
            out string underlay
        )
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            var block = new DxfBlockTableRecord { Name = "BB" };
            database.BlockTable.Add(block);
            block.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(20, 0, 0)));
            var insert = new DxfBlockReference(new GeoPoint3(100, 100, 0), block);
            database.ModelSpace.AppendEntity(insert);
            reference = insert.Handle;
            DxfDBDictionary dictionary = DxfRasterImageDef.CreateImageDictionary(database);
            var definition = new DxfRasterImageDef("logo.png", new GeoVector2(40, 30));
            dictionary.SetAt("logo", definition);
            var picture = new DxfRasterImage(definition);
            picture.SetOrientation(new GeoPoint3(200, 0, 0), new GeoVector3(40, 0, 0), new GeoVector3(0, 30, 0));
            database.ModelSpace.AppendEntity(picture);
            image = picture.Handle;
            var stroke = new DxfLine(new GeoPoint3(0, 300, 0), new GeoPoint3(10, 300, 0));
            database.ModelSpace.AppendEntity(stroke);
            line = stroke.Handle;
            string path = Path.Combine(_folder, "host.dxf");
            database.Save(path);
            CadDocument document = CadDocument.Open(path);
            session = Session(document);
            Run(session, "-PDFATTACH", OnePage(), Enter, "300,0", "25.4", Enter);
            underlay = Assert.Single(All<DxfPdfUnderlay>(document.ModelSpace)).Handle;
            return document;
        }

        [Fact]
        public void Clip_SendsABlockReferenceToXclip_AnImageToImageclip_AndAnUnderlayToPdfclip()
        {
            CadDocument document = Room(
                out CadCommandSession session,
                out string reference,
                out string image,
                out _,
                out string underlay
            );

            Run(session, "CLIP");
            Assert.Equal("Select Object to clip:", session.PromptText);
            Run(session, (object)new[] { reference });
            Assert.StartsWith(
                "Enter clipping option\n[ON/OFF/Clipdepth/Delete/generate Polyline/New boundary]",
                session.PromptText
            );
            Run(session, Esc);

            Run(session, "CLIP", new[] { image });
            Assert.StartsWith("Enter image clipping option [ON/OFF/Delete/New boundary]", session.PromptText);
            Run(session, Esc);

            Run(session, "CLIP", new[] { underlay });
            Assert.StartsWith("Enter PDF clipping option [ON/OFF/Delete/New boundary]", session.PromptText);
            Run(session, Esc);

            // The clip the command of the kind asks for is made, as if that command had been run.
            Run(session, "CLIP", new[] { reference }, "New boundary", "Rectangular", P(100, 100), P(110, 105));
            Assert.False(session.IsRunning);
            Assert.NotNull(Entity<DxfBlockReference>(document, reference).SpatialFilter);
            Assert.Equal("CLIP", document.NextUndo.Name);
            Assert.True(document.Undo());
            Assert.Null(Entity<DxfBlockReference>(document, reference).SpatialFilter);
        }

        [Fact]
        public void Clip_OfAnObjectThatCannotBeClipped_SaysSoAndEnds()
        {
            Room(out CadCommandSession session, out _, out _, out string line, out _);

            Run(session, "CLIP", new[] { line });

            Assert.Contains("The object is ineligible for clipping.", session.History);
            Assert.False(session.IsRunning);
        }

        [Fact]
        public void Adjust_SendsImagesToImageadjust_AndAnUnderlayToPdfadjust()
        {
            CadDocument document = Room(
                out CadCommandSession session,
                out _,
                out string image,
                out _,
                out string underlay
            );

            Run(session, "ADJUST");
            Assert.Equal("Select image or underlay:", session.PromptText);
            Run(session, new[] { image }, Enter);
            Assert.StartsWith("Enter image option [Contrast/Fade/Brightness]", session.PromptText);
            Run(session, "Brightness", "70");
            Assert.False(session.IsRunning);
            Assert.Equal((byte)70, Entity<DxfRasterImage>(document, image).Brightness);

            Run(session, "ADJUST", new[] { underlay }, Enter);
            Assert.StartsWith("Enter PDF underlay option [Fade/Contrast/Monochrome]", session.PromptText);
            Run(session, "Fade", "40");
            Assert.False(session.IsRunning);
            Assert.Equal(40, Entity<DxfPdfUnderlay>(document, underlay).Fade);
        }

        [Fact]
        public void Adjust_OfImages_AsksTheImageAdjustDialogWhereTheWindowShowsOne()
        {
            CadDocument document = Room(out CadCommandSession session, out _, out string image, out _, out _);
            var asked = new List<string>();
            session.UiRequested += (sender, e) =>
            {
                asked.Add(e.Name);
                var request = (CadImageAdjustRequest)e.Payload;
                request.Brightness = 65;
                request.IsAccepted = true;
                e.Handled = true;
            };

            Run(session, "ADJUST", new[] { image }, Enter);

            Assert.Equal(new[] { "IMAGEADJUST" }, asked);
            Assert.False(session.IsRunning);
            Assert.Equal((byte)65, Entity<DxfRasterImage>(document, image).Brightness);
        }

        [Fact]
        public void Adjust_OfTheWrongPicks_SaysAutoCadsWordsAndEnds()
        {
            Room(out CadCommandSession session, out _, out string image, out string line, out string underlay);

            Run(session, "ADJUST", new[] { line }, Enter);
            Assert.Contains("Invalid selection", session.History);
            Assert.False(session.IsRunning);

            Run(session, "ADJUST", new[] { image, underlay }, Enter);
            Assert.Contains(
                "Invalid selection set. Select underlay objects of the same file type only.",
                session.History
            );
            Assert.False(session.IsRunning);

            Run(session, "ADJUST", Enter);
            Assert.Contains("Nothing selected.", session.History);
            Assert.False(session.IsRunning);
        }

        [Fact]
        public void Frame_SetsTheFramesOfImagesUnderlaysAndClippedReferencesTogether_AndReadsThreeWhereTheyDiffer()
        {
            CadDocument document = Room(out CadCommandSession session, out _, out _, out _, out _);
            object Variable(string name) => session.Editor.GetVariable(name);

            Run(session, "FRAME", "0");
            Assert.Equal(0, Variable("FRAME"));
            Assert.Equal(0, Variable("IMAGEFRAME"));
            Assert.Equal(0, Variable("XCLIPFRAME"));
            Assert.Equal(0, document.PdfFrame);

            // Apart, as AutoCAD reads them: 3.
            Run(session, "PDFFRAME", "2");
            Assert.Equal(3, Variable("FRAME"));
            Run(session, "FRAME", "1");
            Assert.Equal(1, Variable("FRAME"));
            Assert.Equal(1, Variable("XCLIPFRAME"));
            Assert.Equal(1, document.PdfFrame);
        }

        [Fact]
        public void Frame_IsOneUndoStep_AndPutsTheThreeFramesBack_AndForwardAgain()
        {
            CadDocument document = Room(out CadCommandSession session, out _, out _, out _, out _);
            object Variable(string name) => session.Editor.GetVariable(name);
            Run(session, "FRAME", "1");
            Run(session, "PDFFRAME", "2");
            Assert.Equal(3, Variable("FRAME"));

            Run(session, "FRAME", "0");
            Assert.Equal(0, Variable("FRAME"));

            Assert.True(document.Undo());
            Assert.Equal(3, Variable("FRAME"));
            Assert.Equal(2, document.PdfFrame);
            Assert.Equal(1, Variable("IMAGEFRAME"));
            Assert.Equal(1, Variable("XCLIPFRAME"));

            Assert.True(document.Redo());
            Assert.Equal(0, Variable("FRAME"));
            Assert.Equal(0, document.PdfFrame);
            Assert.Equal(0, Variable("XCLIPFRAME"));
        }

        [Fact]
        public void PdfFrameAndPdfOsnap_EachMakeAnUndoStep_AsAutoCadsUDoes()
        {
            CadDocument document = Room(out CadCommandSession session, out _, out _, out _, out _);
            Assert.True(document.PdfOsnap);
            Assert.Equal(1, document.PdfFrame);

            Run(session, "PDFOSNAP", "0");
            Assert.False(document.PdfOsnap);
            Assert.Equal("PDFOSNAP", document.NextUndo.Name);
            Assert.True(document.Undo());
            Assert.True(document.PdfOsnap);
            Assert.True(document.Redo());
            Assert.False(document.PdfOsnap);

            Run(session, "PDFFRAME", "2");
            Assert.Equal(2, document.PdfFrame);
            Assert.Equal("PDFFRAME", document.NextUndo.Name);
            Assert.True(document.Undo());
            Assert.Equal(1, document.PdfFrame);
            Assert.False(document.PdfOsnap);
            Assert.True(document.Undo());
            Assert.True(document.PdfOsnap);
        }

        [Fact]
        public void PdfFrameAndPdfOsnap_ChangeNothingOfTheDrawingsText_AndEachStepPutsItsValueBack()
        {
            CadDocument document = Room(out CadCommandSession session, out _, out _, out _, out _);
            string text = document.Database.ToText();

            // PDFOSNAP is app-stored (DBMOD = 0): changes nothing of the drawing's text.
            Run(session, "PDFOSNAP", "0");
            Assert.Equal(CadEditRecordKind.SettingChanged, Assert.Single(document.NextUndo.Records).Kind);
            Assert.Equal(text, document.Database.ToText());

            // PDFFRAME is drawing-stored (AcDbVariableDictionary, DBMOD = 4): writes to the drawing and restores on Undo.
            Run(session, "PDFFRAME", "0");
            Assert.Equal(CadEditRecordKind.TableChanged, Assert.Single(document.NextUndo.Records).Kind);
            Assert.NotEqual(text, document.Database.ToText());

            Assert.True(document.Undo());
            Assert.Equal(1, document.PdfFrame);
            Assert.False(document.PdfOsnap);
            Assert.True(document.Undo());
            Assert.True(document.PdfOsnap);
            Assert.Equal(text, document.Database.ToText());
            Assert.True(document.Redo());
            Assert.True(document.Redo());
            Assert.Equal(0, document.PdfFrame);
            Assert.False(document.PdfOsnap);
        }

        [Fact]
        public void Clip_SendsAViewportToVpclip_WithTheViewportPicked()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "REC", P(0, 0), P(2000, 1000));
            document.CurrentSpace = document.Spaces[1];
            Run(session, "MV", P(10, 10), P(210, 110));
            string handle = All<DxfViewport>(document.CurrentSpace).Last().Handle;

            Run(session, "CLIP");
            Assert.Equal("Select Object to clip:", session.PromptText);
            Run(session, (object)new[] { handle });

            Assert.StartsWith("Select clipping object or [Polygonal]", session.PromptText);
            Run(session, Enter, P(30, 30), P(190, 30), P(110, 90), Enter);
            Assert.False(session.IsRunning);
            Assert.True(Entity<DxfViewport>(document, handle).NonRectClipOn);
            Assert.Equal("CLIP", document.NextUndo.Name);
            Assert.True(document.Undo());
            Assert.False(Entity<DxfViewport>(document, handle).NonRectClipOn);
        }

        [Fact]
        public void PdfOsnapAndPdfFrame_InOneGroupWithALine_AreBothPutBackByOneU()
        {
            CadDocument document = Room(out CadCommandSession session, out _, out _, out _, out _);
            int count = document.Database.ModelSpace.Count();

            Run(session, "UNDO", "BE");
            Run(session, "PDFOSNAP", "0");
            Run(session, "PDFFRAME", "0");
            Run(session, "LINE", "0,0", "10,0", Enter);
            Run(session, "UNDO", "E");
            Assert.Equal(count + 1, document.Database.ModelSpace.Count());

            Run(session, "U");

            Assert.Equal(count, document.Database.ModelSpace.Count());
            Assert.True(document.PdfOsnap);
            Assert.Equal(1, document.PdfFrame);
        }

        [Fact]
        public void FrameOfADrawingOfR12_IsRefusedCleanly_AsImageframeIs()
        {
            var database = DxfDatabase.Parse(
                "  0\nSECTION\n  2\nHEADER\n  9\n$ACADVER\n  1\nAC1009\n  0\nENDSEC\n  0\nSECTION\n  2\nENTITIES\n  0\nENDSEC\n  0\nEOF\n"
            );
            CadDocument document = CadDocument.From(database, "r12.dxf");
            CadCommandSession session = Session(document);
            Assert.Null(database.NamedObjectsDictionary);

            Run(session, "IMAGEFRAME", "0");
            string said = session.History.Last(l => l.Contains("R12"));
            int refusals = session.History.Count(l => l == said);
            Run(session, "FRAME", "0");

            Assert.Equal(refusals + 1, session.History.Count(l => l == said));
            Assert.False(session.IsRunning);
            Assert.Equal(1, document.PdfFrame);
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A copy of an OLE frame made by COPY, MIRROR or ARRAY is drawn as its original is, with the picture its original found: the
    /// binary of 910 sheets of Excel holds 800 MB of text, and a copy of them all read it out again to draw (3.5 s of 4.1 s of
    /// COPY in a drawing of 2 374 objects, 0.1 s now). Only the corners in the head of the binary differ between a frame and its
    /// copy, which the picture does not come from.
    /// </summary>
    public class CopyKeepsOlePictureTests
    {
        private static List<DisplayImage2> Images(CadDocument document, CadSpace space) =>
            document.GetDisplay(space).Items.OfType<DisplayImage2>().ToList();

        private static DxfOle2Frame Last(CadSpace space) => All<DxfOle2Frame>(space).Last();

        [Fact]
        public void ACopyOfAFrame_IsDrawnAsItsOriginalIs_WithThePictureTheOriginalFound()
        {
            CadDocument document = OleFrameDisplayTests.Drawing(out DxfOle2Frame frame);
            DisplayImage2 first = Assert.Single(Images(document, document.ModelSpace));
            Assert.True(DisplayBuilder.KeepsOlePicture(frame));

            Run(Session(document), "COPY", new[] { frame.Handle }, Enter, P(0, 0), P(200, 100), Enter);

            DxfOle2Frame copy = Last(document.ModelSpace);
            Assert.NotEqual(frame.Handle, copy.Handle);
            Assert.True(DisplayBuilder.KeepsOlePicture(copy));

            List<DisplayImage2> images = Images(document, document.ModelSpace);
            Assert.Equal(2, images.Count);
            DisplayImage2 moved = images.Single(i => i.Handle == copy.Handle);
            Assert.Equal(first.Bounds.MinX + 200.0, moved.Bounds.MinX, 9);
            Assert.Equal(first.Bounds.MinY + 100.0, moved.Bounds.MinY, 9);
            Assert.Equal(first.Bounds.MaxX + 200.0, moved.Bounds.MaxX, 9);
            Assert.Equal(first.Bounds.MaxY + 100.0, moved.Bounds.MaxY, 9);
            Assert.Equal(first.FilePath, moved.FilePath);
            Assert.Equal(first.FileName, moved.FileName);
        }

        [Fact]
        public void AFrame_NotDrawnYet_HasNoPictureForItsCopyToTake_AndTheCopyFindsItsOwn()
        {
            CadDocument document = OleFrameDisplayTests.Drawing(out DxfOle2Frame frame);

            Run(Session(document), "COPY", new[] { frame.Handle }, Enter, P(0, 0), P(200, 100), Enter);

            DxfOle2Frame copy = Last(document.ModelSpace);
            Assert.False(DisplayBuilder.KeepsOlePicture(copy));
            Assert.Equal(2, Images(document, document.ModelSpace).Count);
            Assert.True(DisplayBuilder.KeepsOlePicture(copy));
        }

        [Fact]
        public void AMirroredCopyOfAFrame_IsDrawnWithThePictureOfItsOriginal_Upright()
        {
            CadDocument document = OleFrameDisplayTests.Drawing(out DxfOle2Frame frame);
            DisplayImage2 first = Assert.Single(Images(document, document.ModelSpace));

            Run(Session(document), "MIRROR", new[] { frame.Handle }, Enter, P(100, 0), P(100, 10), "N");

            DxfOle2Frame copy = Last(document.ModelSpace);
            Assert.True(DisplayBuilder.KeepsOlePicture(copy));
            DisplayImage2 mirrored = Images(document, document.ModelSpace).Single(i => i.Handle == copy.Handle);
            Assert.Equal(200.0 - first.Bounds.MaxX, mirrored.Bounds.MinX, 9);
            Assert.Equal(200.0 - first.Bounds.MinX, mirrored.Bounds.MaxX, 9);
            Assert.Equal(first.Bounds.MinY, mirrored.Bounds.MinY, 9);
            Assert.Equal(first.Bounds.MaxY, mirrored.Bounds.MaxY, 9);
            Assert.Equal(first.FilePath, mirrored.FilePath);
        }

        [Fact]
        public void AnArrayOfAFrame_IsDrawnWithOnePictureForEveryItem()
        {
            CadDocument document = OleFrameDisplayTests.Drawing(out DxfOle2Frame frame);
            Assert.Single(Images(document, document.ModelSpace));
            CadCommandSession session = Session(document);

            Run(
                session,
                "ARRAYRECT",
                new[] { frame.Handle },
                Enter,
                "AS",
                "N",
                "COL",
                "3",
                Enter,
                "R",
                "1",
                Enter,
                Enter
            );
            Run(session, Enter);

            Assert.False(session.IsRunning);
            List<DxfOle2Frame> frames = All<DxfOle2Frame>(document.ModelSpace);
            Assert.Equal(3, frames.Count);
            Assert.All(frames.Skip(1), f => Assert.True(DisplayBuilder.KeepsOlePicture(f)));
            List<DisplayImage2> images = Images(document, document.ModelSpace);
            Assert.Equal(3, images.Count);
            Assert.Single(images.Select(i => i.FilePath).Distinct());
        }

        [Fact]
        public void AnAssociativeArrayOfAFrame_TakesTheCopiesOfTheFrameIntoItsBlock_WithThePicture()
        {
            CadDocument document = OleFrameDisplayTests.Drawing(out DxfOle2Frame frame);
            Assert.Single(Images(document, document.ModelSpace));
            CadCommandSession session = Session(document);

            Run(session, "ARRAYRECT", new[] { frame.Handle }, Enter, "COL", "2", Enter, "R", "1", Enter, Enter);
            Run(session, Enter);

            Assert.False(session.IsRunning);
            DxfBlockReference array = Assert.Single(All<DxfBlockReference>(document.ModelSpace));
            CadArrays.Record record = CadArrays.Find(document.Database, array);
            DxfBlockTableRecord source = document.Database.BlockTable.Single(b => b.Handle == record.SourceBlockHandle);
            DxfOle2Frame inside = Assert.IsType<DxfOle2Frame>(Assert.Single(source, e => !e.IsErased));
            Assert.True(DisplayBuilder.KeepsOlePicture(inside));
            Assert.Equal(2, Images(document, document.ModelSpace).Count);
        }

        [Fact]
        public void ACopyOfAFrameInALayout_IsMarkedAsOfPaperSpace_AndDrawnWithThePictureOfItsOriginal()
        {
            CadDocument document = OleFrameDisplayTests.Drawing(out _, withLayout: true);
            CadSpace plan = document.Spaces.Single(s => s.Name == "Plan");
            DxfOle2Frame inPlan = Last(plan);
            Assert.Single(Images(document, plan));

            CadEditPlan copy = CadEdits.Transform(
                new[] { inPlan.Handle },
                GeoTransform3.Translation(new GeoVector3(100, 50, 0)),
                copy: true
            );
            document.ApplyEdit("copy", copy.Planned, copy.Write);

            List<DxfOle2Frame> frames = All<DxfOle2Frame>(plan);
            Assert.Equal(2, frames.Count);
            DxfOle2Frame made = frames[1];
            Assert.True(DisplayBuilder.KeepsOlePicture(made));
            Assert.Equal(2, Images(document, plan).Count);
            Assert.StartsWith("8155", HeadOf(document, made.Handle), StringComparison.OrdinalIgnoreCase);
            Assert.Equal("1", Group72Of(document, made.Handle));
            Assert.Single(All<DxfOle2Frame>(document.ModelSpace));
        }

        [Fact]
        public void ACopyOfAFrameInModelSpace_IsMarkedAsOfModelSpace()
        {
            CadDocument document = OleFrameDisplayTests.Drawing(out DxfOle2Frame frame);
            Assert.Single(Images(document, document.ModelSpace));

            Run(Session(document), "COPY", new[] { frame.Handle }, Enter, P(0, 0), P(200, 100), Enter);

            DxfOle2Frame made = Last(document.ModelSpace);
            Assert.StartsWith("8055", HeadOf(document, made.Handle), StringComparison.OrdinalIgnoreCase);
            Assert.Equal("0", Group72Of(document, made.Handle));
        }

        /// <summary>The first line of binary (group 310) of the OLE2FRAME with a handle, as the drawing's text gives it.</summary>
        private static string HeadOf(CadDocument document, string handle)
        {
            string[] lines = Record(document, handle);
            int at = Array.FindIndex(lines, l => l.Trim() == "310");
            return at < 0 ? string.Empty : lines[at + 1].Trim();
        }

        private static string Group72Of(CadDocument document, string handle)
        {
            string[] lines = Record(document, handle);

            for (int i = 0; i + 1 < lines.Length; i += 2)
            {
                if (lines[i].Trim() == "72")
                {
                    return lines[i + 1].Trim();
                }
            }

            return null;
        }

        private static string[] Record(CadDocument document, string handle)
        {
            string[] lines = document.Database.ToText().Replace("\r\n", "\n").Split('\n');
            int start = -1;

            for (int i = 0; i + 3 < lines.Length; i++)
            {
                if (lines[i].Trim() == "0" && lines[i + 1].Trim() == "OLE2FRAME" && lines[i + 3].Trim() == handle)
                {
                    start = i;
                    break;
                }
            }

            Assert.True(start >= 0, "no OLE2FRAME " + handle);
            int end = start + 2;

            while (end + 1 < lines.Length && !(lines[end].Trim() == "0" && lines[end + 1].Trim().Length > 0))
            {
                end += 2;
            }

            return lines.Skip(start + 2).Take(end - start - 2).ToArray();
        }
    }
}

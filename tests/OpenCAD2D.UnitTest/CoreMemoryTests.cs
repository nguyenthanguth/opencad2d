using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using Xunit.Abstractions;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Core memory fixes (SPD-11, SPD-09): the delayed release of a large drawing's undo spare array must not keep a closed
    /// document or its spare alive for 30 s, and <see cref="CadDocument.SaveCopy"/> must stream through
    /// <see cref="CadDrawingFile.WriteAtomically"/> without buffering the whole DXF in a <see cref="MemoryStream"/> and
    /// copying it with <c>ToArray()</c>, while writing the exact same bytes.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public class CoreMemoryTests
    {
        private readonly ITestOutputHelper _output;

        public CoreMemoryTests(ITestOutputHelper output)
        {
            _output = output;
        }

        private static object Field(CadDocument document, string name) =>
            typeof(CadDocument).GetField(name, BindingFlags.NonPublic | BindingFlags.Instance).GetValue(document);

        private static void WaitForReadAhead(CadDocument document) => ((Task)Field(document, "_reading")).Wait();

        private static void AddCircleAndPack(CadDocument document, double x)
        {
            Assert.True(
                document
                    .ApplyEdit("CIRCLE", null, s =>
                        s.Append(
                            s.Document.ModelSpace,
                            new DxfCircle(new GeoPoint3(x, 0, 0), new GeoVector3(0, 0, 1), 5)
                        )
                    )
                    .Succeeded
            );
            Assert.NotNull(document.NewestKept.Bytes);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static (WeakReference Document, WeakReference Spare) EditLargeDocumentAndLetGo()
        {
            CadDocument document = Plan();
            document.LargeDrawingLimit = 1;
            Assert.Equal(TimeSpan.FromSeconds(30), document.SpareLife);

            AddCircleAndPack(document, 10);
            AddCircleAndPack(document, 20);
            WaitForReadAhead(document);

            object spare = Field(document, "_spare");
            Assert.NotNull(spare);

            return (new WeakReference(document), new WeakReference(spare));
        }

        [Fact]
        public void AClosedLargeDocument_AndItsUndoSpareArray_AreCollectableWithoutWaitingForSpareLife()
        {
            (WeakReference document, WeakReference spare) = EditLargeDocumentAndLetGo();

            for (int i = 0; i < 5 && (document.IsAlive || spare.IsAlive); i++)
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();
            }

            Assert.False(document.IsAlive, "closed document is still reachable while SpareLife has not elapsed");
            Assert.False(spare.IsAlive, "undo spare array is still reachable after the document was closed");
        }

        [Fact]
        public void ReusingTheUndoSpareBeforeSpareLifeExpires_IsNotClearedByTheEarlierTimer()
        {
            CadDocument document = Plan();
            document.LargeDrawingLimit = 1;
            document.SpareLife = TimeSpan.FromMilliseconds(60);

            AddCircleAndPack(document, 10);
            AddCircleAndPack(document, 20);
            object firstSpare = Field(document, "_spare");
            Assert.NotNull(firstSpare);

            // The next edit reuses the exact same array and puts it back with a long SpareLife.
            document.SpareLife = TimeSpan.FromSeconds(10);
            AddCircleAndPack(document, 30);
            object reusedSpare = Field(document, "_spare");
            Assert.Same(firstSpare, reusedSpare);

            // Once the first edit's 60 ms timer has fired, the reused array must still be kept for the next edit.
            Thread.Sleep(250);
            Assert.Same(firstSpare, Field(document, "_spare"));
        }

        [Theory]
        [InlineData(null)]
        [InlineData("AC1009")]
        [InlineData("AC1015")]
        [InlineData("AC1024")]
        [InlineData("AC1032")]
        public void SaveCopy_WritesTheExactBytesOfDatabaseSave_ForUneditedAndEditedDrawings(string version)
        {
            string folder = TestRun.Folder("savecopy-bytes-" + (version ?? "own"));
            string uneditedPath = Path.Combine(folder, "unedited.dxf");
            string editedPath = Path.Combine(folder, "edited.dxf");

            CadDocument document = CadDocument.From(DxfDatabase.Parse(BigDrawing.Text(500)), "bytes.dxf");

            byte[] expectedUnedited;
            IReadOnlyList<string> expectedSaid;

            using (var memory = new MemoryStream())
            {
                expectedSaid = version == null ? Array.Empty<string>() : document.Database.Save(memory, version);

                if (version == null)
                {
                    document.Database.Save(memory);
                }

                expectedUnedited = memory.ToArray();
            }

            IReadOnlyList<string> gotSaid = document.SaveCopy(uneditedPath, version);
            byte[] actualUnedited = File.ReadAllBytes(uneditedPath);

            Assert.Equal(expectedSaid, gotSaid);
            Assert.Equal(expectedUnedited.Length, actualUnedited.Length);
            Assert.True(expectedUnedited.SequenceEqual(actualUnedited), "unedited SaveCopy bytes differ");

            // Now modify the drawing so DxfFile writes through its edited-slot path as well.
            Assert.True(
                document
                    .ApplyEdit("LINE", null, s =>
                        s.Append(
                            s.Document.ModelSpace,
                            new DxfLine(new GeoPoint3(0, -10, 0), new GeoPoint3(50, -10, 0))
                        )
                    )
                    .Succeeded
            );

            byte[] expectedEdited;

            using (var memory = new MemoryStream())
            {
                expectedSaid = version == null ? Array.Empty<string>() : document.Database.Save(memory, version);

                if (version == null)
                {
                    document.Database.Save(memory);
                }

                expectedEdited = memory.ToArray();
            }

            gotSaid = document.SaveCopy(editedPath, version);
            byte[] actualEdited = File.ReadAllBytes(editedPath);

            Assert.Equal(expectedSaid, gotSaid);
            Assert.Equal(expectedEdited.Length, actualEdited.Length);
            Assert.True(expectedEdited.SequenceEqual(actualEdited), "edited SaveCopy bytes differ");
        }

        [Fact]
        public void SaveCopy_OnALargeDrawing_StreamsWithoutBufferingTheWholeFileInMemory()
        {
            string folder = TestRun.Folder("savecopy-alloc");
            string warmupPath = Path.Combine(folder, "warmup.dxf");
            string path = Path.Combine(folder, "large.dxf");
            string editedPath = Path.Combine(folder, "large-edited.dxf");

            CadDocument document = CadDocument.From(DxfDatabase.Parse(BigDrawing.Text(80_000)), "large.dxf");
            document.SaveCopy(warmupPath, null);

            GC.Collect();
            long beforeUnedited = GC.GetAllocatedBytesForCurrentThread();
            document.SaveCopy(path, null);
            long allocatedUnedited = GC.GetAllocatedBytesForCurrentThread() - beforeUnedited;
            long fileSize = new FileInfo(path).Length;

            // Edit once so DxfFile takes its WriteEdited(stream) path rather than a single flat-array write.
            Assert.True(
                document
                    .ApplyEdit("LINE", null, s =>
                        s.Append(
                            s.Document.ModelSpace,
                            new DxfLine(new GeoPoint3(0, -10, 0), new GeoPoint3(50, -10, 0))
                        )
                    )
                    .Succeeded
            );
            document.SaveCopy(warmupPath, null);

            GC.Collect();
            long beforeEdited = GC.GetAllocatedBytesForCurrentThread();
            document.SaveCopy(editedPath, null);
            long allocatedEdited = GC.GetAllocatedBytesForCurrentThread() - beforeEdited;
            long editedFileSize = new FileInfo(editedPath).Length;

            _output.WriteLine(
                "SaveCopy unedited: file="
                    + fileSize
                    + " B, allocated="
                    + allocatedUnedited
                    + " B; edited: file="
                    + editedFileSize
                    + " B, allocated="
                    + allocatedEdited
                    + " B"
            );

            // Buffering in a MemoryStream and calling ToArray() allocates ~3x the file size; streaming to FileStream allocates
            // far less than a quarter of the file size.
            Assert.True(
                allocatedUnedited < fileSize / 4,
                "unedited SaveCopy allocated " + allocatedUnedited + " B for a " + fileSize + " B file"
            );
            Assert.True(
                allocatedEdited < editedFileSize / 4,
                "edited SaveCopy allocated " + allocatedEdited + " B for a " + editedFileSize + " B file"
            );
        }
    }
}

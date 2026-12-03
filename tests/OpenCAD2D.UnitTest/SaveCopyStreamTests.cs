using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using Xunit.Abstractions;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// <see cref="CadDocument.SaveCopy"/> (SPD-09): streams through <see cref="CadDrawingFile.WriteDxf"/> without
    /// buffering the whole DXF in a <see cref="MemoryStream"/> and copying it with <c>ToArray()</c>, while writing the exact
    /// same bytes.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public class SaveCopyStreamTests
    {
        private readonly ITestOutputHelper _output;

        public SaveCopyStreamTests(ITestOutputHelper output)
        {
            _output = output;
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
        public void SaveCopy_AlwaysWritesDxf_EvenWhenPathHasDwgExtension()
        {
            string folder = TestRun.Folder("savecopy-dwg-ext");
            string path = Path.Combine(folder, "copy.dwg");
            CadDocument document = EditingDrawings.Plan();

            document.SaveCopy(path, null);

            byte[] written = File.ReadAllBytes(path);
            using (var memory = new MemoryStream())
            {
                document.Database.Save(memory);
                Assert.True(memory.ToArray().SequenceEqual(written), "SaveCopy did not write plain DXF bytes");
            }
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

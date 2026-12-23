using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A drawing opened from a DWG that holds pointers to objects the reader left out (the dictionary entries and reactors that
    /// point at them are written out of every save): the step the undo list keeps after an edit is the drawing as saved, each
    /// step is given back byte for byte, and the readings ahead that edits one after the other asked for are not made for
    /// nothing (fault und2).
    /// </summary>
    public class UndoSkippedSaveTests
    {
        /// <summary>The handles of the objects the DWG is said to have left out.</summary>
        internal static readonly ulong[] Left = { 0xE0001UL, 0xE0002UL };

        /// <summary>A drawing of <paramref name="entities"/> entities with a dictionary that points at two objects the DWG left out, its reader's list of them given to the drawing.</summary>
        internal static CadDocument Drawing(int entities)
        {
            string objects =
                "0\nSECTION\n2\nOBJECTS\n"
                + "0\nDICTIONARY\n5\nEFFF0\n330\n0\n100\nAcDbDictionary\n281\n1\n3\nKEPT\n350\nEFFF0\n3\nSKIPPED_ONE\n350\nE0001\n3\nSKIPPED_TWO\n350\nE0002\n"
                + "0\nENDSEC\n";
            string text = BigDrawing.Text(entities).Replace("0\nEOF\n", objects + "0\nEOF\n");
            CadDocument document = CadDocument.Open(
                new MemoryStream(new UTF8Encoding(false).GetBytes(text)),
                "left.dxf"
            );
            object file = typeof(DxfDatabase)
                .GetProperty("File", BindingFlags.NonPublic | BindingFlags.Instance)
                .GetValue(document.Database);
            file.GetType()
                .GetMethod("SetSkippedHandles", BindingFlags.NonPublic | BindingFlags.Instance)
                .Invoke(file, new object[] { new HashSet<ulong>(Left) });
            return document;
        }

        internal static byte[] Saved(CadDocument document)
        {
            var stream = new MemoryStream();
            document.Database.Save(stream);
            return stream.ToArray();
        }

        internal static CadEditResult AddLine(CadDocument document, int i) =>
            document.ApplyEdit("LINE", null, s =>
                s.Append(document.ModelSpace, new DxfLine(new GeoPoint3(i, 0, 0), new GeoPoint3(i, 5, 0)))
            );

        internal static object Field(CadDocument document, string name) =>
            typeof(CadDocument).GetField(name, BindingFlags.NonPublic | BindingFlags.Instance).GetValue(document);

        /// <summary>Waits for the readings ahead of the undo list that are asked for, and the quiet spell of each.</summary>
        internal static void WaitForReadAhead(CadDocument document) => ((Task)Field(document, "_reading")).Wait();

        [Fact]
        public void TheDrawingSavedLeavesOutThePointersToWhatTheDwgLeftOut_AndTheDrawingInMemoryKeepsThem()
        {
            CadDocument document = Drawing(2000);

            Assert.True(AddLine(document, 1).Succeeded);

            string saved = Encoding.UTF8.GetString(Saved(document));
            Assert.DoesNotContain("SKIPPED_ONE", saved, StringComparison.Ordinal);
            Assert.DoesNotContain("SKIPPED_TWO", saved, StringComparison.Ordinal);
            Assert.Contains("KEPT", saved, StringComparison.Ordinal);
            Assert.Contains("SKIPPED_ONE", document.Database.ToText(), StringComparison.Ordinal);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void FiftyEditsOneAfterTheOther_UndoneAndRedone_GiveBackEveryStepByteForByte(bool large)
        {
            CadDocument document = Drawing(3000);

            if (large)
            {
                document.LargeDrawingLimit = 1;
            }

            var saved = new List<byte[]> { Saved(document) };

            for (int i = 0; i < 50; i++)
            {
                Assert.True(AddLine(document, i).Succeeded);
                saved.Add(Saved(document));
            }

            for (int i = saved.Count - 2; i >= 0; i--)
            {
                Assert.True(document.Undo());
                Assert.True(saved[i].SequenceEqual(Saved(document)), "undo to step " + i);
            }

            for (int i = 1; i < saved.Count; i++)
            {
                Assert.True(document.Redo());
                Assert.True(saved[i].SequenceEqual(Saved(document)), "redo to step " + i);
            }
        }

        [Fact]
        public void BytesUnpackedWithTheirReadingStopped_MakeNoArray_AndThrow()
        {
            CadDocument document = Drawing(20000);
            Assert.True(AddLine(document, 1).Succeeded);
            PackedDrawing packed = document.NewestKept.Bytes;
            using (var stop = new CancellationTokenSource())
            {
                stop.Cancel();
                GC.Collect();
                long before = GC.GetAllocatedBytesForCurrentThread();

                Assert.Throws<OperationCanceledException>(() => packed.Unpack(false, stop.Token));
                Assert.Throws<OperationCanceledException>(() => packed.Unpack(true, stop.Token));

                Assert.True(
                    GC.GetAllocatedBytesForCurrentThread() - before < 1_000_000L,
                    "an array of the drawing was made"
                );
                var state = new MemoryStream();
                BigDrawing.SaveState(document.Database, state);
                Assert.True(packed.Unpack(false, CancellationToken.None).SequenceEqual(state.ToArray()));
            }
        }
    }
}

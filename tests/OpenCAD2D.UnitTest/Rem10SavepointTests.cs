using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using Xunit.Abstractions;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A savepoint taken inside a group of edits (<see cref="CadDocument.MarkGroup"/>) reads the drawing back as it stood when it
    /// was taken, however many edits the group made before it and after it, and costs no packing until it is read back.
    /// </summary>
    public class Rem10SavepointTests
    {
        private static CadDocument Plate(int lines)
        {
            var db = new DxfDatabase("AC1027");

            for (int i = 0; i < lines; i++)
            {
                db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(i * 10, 0, 0), new GeoPoint3(i * 10 + 5, 0, 0)));
            }

            var raw = new MemoryStream();
            db.Save(raw);
            raw.Position = 0;
            return CadDocument.Open(raw, "plate.dxf");
        }

        private static byte[] Text(CadDocument document)
        {
            var raw = new MemoryStream();
            document.Database.Save(raw);
            return raw.ToArray();
        }

        private static void AddLine(CadDocument document, double y)
        {
            Assert.True(
                document
                    .ApplyEdit("LINE", Array.Empty<CadEditRecord>(), s =>
                        s.Append(document.ModelSpace, new DxfLine(new GeoPoint3(0, y, 0), new GeoPoint3(50, y, 0)))
                    )
                    .Succeeded
            );
        }

        [Fact]
        public void ASavepointAfterEdits_ReadsTheDrawingBackAsItStood_AndTheGroupGoesOn()
        {
            CadDocument document = Plate(300);
            byte[] start = Text(document);
            document.BeginGroup("G");
            AddLine(document, 10);
            byte[] one = Text(document);
            CadGroupMark mark = document.MarkGroup();
            AddLine(document, 20);
            AddLine(document, 30);
            Assert.NotEqual(one, Text(document));

            document.BackTo(mark);

            Assert.Equal(one, Text(document));
            Assert.True(document.IsInGroup);
            AddLine(document, 40);
            document.EndGroup();
            Assert.Equal(300 + 2, document.Database.ModelSpace.Count());
            Assert.True(document.Undo());
            Assert.Equal(start, Text(document));
        }

        [Fact]
        public void ASavepointReadBackTwice_GivesTheSameDrawingBothTimes()
        {
            CadDocument document = Plate(300);
            document.BeginGroup("G");
            AddLine(document, 10);
            byte[] one = Text(document);
            CadGroupMark mark = document.MarkGroup();

            AddLine(document, 20);
            document.BackTo(mark);
            Assert.Equal(one, Text(document));

            AddLine(document, 30);
            AddLine(document, 40);
            document.BackTo(mark);
            Assert.Equal(one, Text(document));
            document.CancelGroup();
        }

        [Fact]
        public void TwoSavepoints_TheOlderReadBackAfterTheNewer_GivesTheOlderDrawing()
        {
            CadDocument document = Plate(300);
            document.BeginGroup("G");
            AddLine(document, 10);
            byte[] first = Text(document);
            CadGroupMark older = document.MarkGroup();
            AddLine(document, 20);
            CadGroupMark newer = document.MarkGroup();
            byte[] second = Text(document);
            AddLine(document, 30);

            document.BackTo(newer);
            Assert.Equal(second, Text(document));
            document.BackTo(older);
            Assert.Equal(first, Text(document));
            document.CancelGroup();
        }

        [Fact]
        public void ASavepointBeforeAnyEdit_ReadsTheDrawingBackAsItWasRead()
        {
            CadDocument document = Plate(300);
            byte[] start = Text(document);
            document.BeginGroup("G");
            CadGroupMark mark = document.MarkGroup();
            AddLine(document, 10);

            document.BackTo(mark);

            Assert.Equal(start, Text(document));
            document.CancelGroup();
        }

        [Fact]
        public void ASavepointOfADrawingBuiltInCode_ReadsBackToo()
        {
            var db = new DxfDatabase("AC1027");
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(5, 0, 0)));
            CadDocument document = CadDocument.From(db, "built.dxf");
            document.BeginGroup("G");
            AddLine(document, 10);
            byte[] one = Text(document);
            CadGroupMark mark = document.MarkGroup();
            AddLine(document, 20);

            document.BackTo(mark);

            Assert.Equal(one, Text(document));
            document.CancelGroup();
        }
    }

    /// <summary>The savepoints of a group of edits cost no save of the whole drawing packed again each time.</summary>
    [Collection(ViewerSpeedCollection.Name)]
    public class Rem10SavepointSpeedTests
    {
        private readonly ITestOutputHelper _output;

        public Rem10SavepointSpeedTests(ITestOutputHelper output) => _output = output;

        [Fact]
        [Trait("Category", "Timing")]
        public void OneHundredSavepoints_AfterAnEdit_InADrawingOfFiftyThousandLines_TakeUnderAHalfSecond()
        {
            var db = new DxfDatabase("AC1027");

            for (int i = 0; i < 50000; i++)
            {
                double x = (i % 100) * 10.0;
                double y = (i / 100) * 10.0;
                db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(x, y, 0), new GeoPoint3(x + 5, y, 0)));
            }

            var raw = new MemoryStream();
            db.Save(raw);
            raw.Position = 0;
            CadDocument document = CadDocument.Open(raw, "lines.dxf");
            document.BeginGroup("G");
            Assert.True(
                document
                    .ApplyEdit("LINE", Array.Empty<CadEditRecord>(), s =>
                        s.Append(document.ModelSpace, new DxfLine(new GeoPoint3(0, -10, 0), new GeoPoint3(50, -10, 0)))
                    )
                    .Succeeded
            );
            document.MarkGroup();
            var times = new double[3];

            for (int r = 0; r < times.Length; r++)
            {
                var sw = Stopwatch.StartNew();

                for (int i = 0; i < 100; i++)
                {
                    document.MarkGroup();
                }

                times[r] = sw.Elapsed.TotalMilliseconds;
            }

            Array.Sort(times);
            _output.WriteLine($"100 savepoints, 50 000 lines: {times[1]:0} ms");
            document.CancelGroup();
            Assert.True(times[1] < 500.0, $"100 savepoints took {times[1]:0} ms");
        }
    }
}

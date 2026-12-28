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
    /// CUTCLIP stopped while it erases says so; PEDIT of one line in a drawing places its polyline in the draw order with a
    /// move the display can follow, not by writing the whole order.
    /// </summary>
    public sealed class ReviewC59Tests
    {
        private static DxfDatabase Lines(int count)
        {
            var database = new DxfDatabase("AC1027");

            for (int i = 0; i < count; i++)
            {
                database.ModelSpace.AppendEntity(
                    new DxfLine(new GeoPoint3(i * 3, 0, 0), new GeoPoint3(i * 3 + 1, 1, 0))
                );
            }

            return database;
        }

        private static string[] All(CadDocument document) =>
            document.ModelSpace.Block.Where(e => !e.IsErased).Select(e => e.Handle).ToArray();

        // CUTCLIP of 40 lines, Esc pressed at the given ask (never for 0); how often it was asked.
        private static int Cut(CadDocument document, CadCommandSession session, int escapeAt)
        {
            int now = 0;
            int asked = 0;
            session.Progress.Clock = () => now += 100;
            session.Progress.CancelPoll = () => ++asked == escapeAt;
            Run(session, "CUTCLIP", All(document), Enter);
            return asked;
        }

        [Fact]
        public void CutClip_StoppedByEscAtAnyMoment_CutsNothingAndSaysCancel()
        {
            var counted = CadDocument.From(Lines(40), "cut.dxf");
            int all = Cut(counted, Session(counted), 0);
            Assert.Empty(All(counted));

            for (int moment = 1; moment <= all; moment++)
            {
                var document = CadDocument.From(Lines(40), "cut.dxf");
                CadCommandSession session = Session(document);

                Cut(document, session, moment);

                int left = All(document).Length;
                Assert.True(left == 40, "stopped at " + moment + " of " + all + " it left " + left);
                Assert.False(document.CanUndo, "a step was left, stopped at " + moment);
                Assert.True(session.History.Contains("*Cancel*"), "no *Cancel*, stopped at " + moment + " of " + all);
            }
        }

        // The drawing as a DXF writes it, but for the dates, the GUIDs and the next handle of its header.
        private static string Written(CadDocument document, string folder)
        {
            string path = Path.Combine(folder, "written.dxf");
            document.SaveCopy(path, null);
            string[] lines = File.ReadAllLines(path);
            var kept = new List<string>();

            for (int i = 0; i + 1 < lines.Length; i += 2)
            {
                if (
                    lines[i].Trim() == "9"
                    && (
                        lines[i + 1].StartsWith("$TD", StringComparison.Ordinal)
                        || lines[i + 1] == "$HANDSEED"
                        || lines[i + 1] == "$VERSIONGUID"
                        || lines[i + 1] == "$FINGERPRINTGUID"
                    )
                )
                {
                    i += 2;
                    continue;
                }

                kept.Add(lines[i] + "|" + lines[i + 1]);
            }

            File.Delete(path);
            return string.Join("\n", kept);
        }

        // At every single ask: the drawing to the byte, the redo there was still there, the Clipboard as it was where the
        // copy was not made yet, and no file of -WBLOCK.
        [Theory]
        [InlineData("CHPROP")]
        [InlineData("MATCHPROP")]
        [InlineData("COPYCLIP")]
        [InlineData("CUTCLIP")]
        [InlineData("-WBLOCK")]
        public void StoppedByEscAtEveryAsk_DrawingRedoClipboardAndFileAreAsBefore(string name)
        {
            string folder = Path.Combine(Path.GetTempPath(), "c59r-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);

            try
            {
                string file = Path.Combine(folder, "block.dwg");
                int asks = 1;

                for (int moment = 0; moment <= asks; moment++)
                {
                    var document = CadDocument.From(Lines(30), "stop.dxf");
                    CadCommandSession session = Session(document);
                    string[] all = All(document);

                    // A step to redo, and something on the Clipboard already.
                    Run(session, "COPYCLIP", new[] { all[1] }, Enter, "ERASE", new[] { all[29] }, Enter, "U");
                    Assert.True(document.CanRedo);
                    CadClipboardData held = session.Clipboard.GetData();
                    all = All(document);
                    string before = Written(document, folder);

                    int now = 0;
                    int asked = 0;
                    int stopAt = moment;
                    session.Progress.Clock = () => now += 100;
                    session.Progress.CancelPoll = () => ++asked == stopAt;
                    object[] inputs =
                        name == "CHPROP" ? new object[] { name, all, Enter, "C", "3", Enter }
                        : name == "MATCHPROP" ? new object[] { name, new[] { all[0] }, all, Enter }
                        : name == "-WBLOCK" ? new object[] { name, file, Enter, new GeoPoint2(0, 0), all, Enter }
                        : new object[] { name, all, Enter };

                    foreach (object input in inputs)
                    {
                        Run(session, input);

                        if (stopAt > 0 && asked >= stopAt)
                        {
                            break;
                        }
                    }

                    if (moment == 0)
                    {
                        asks = asked;
                        Assert.True(asks >= 2, name + " asked " + asks + " times.");
                        File.Delete(file);
                        continue;
                    }

                    string at = name + " stopped at " + moment + " of " + asks;
                    Assert.True(before == Written(document, folder), at + " changed the drawing.");
                    Assert.True(document.CanRedo, at + " lost the redo.");
                    Assert.False(File.Exists(file), at + " wrote its file.");

                    // CUTCLIP stopped while it erases has made its copy.
                    if (name != "CUTCLIP")
                    {
                        Assert.True(ReferenceEquals(held, session.Clipboard.GetData()), at + " wrote the Clipboard.");
                    }
                }
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        // Each object in the draw order as where it starts: a line and the polyline made of it say the same.
        private static List<string> Order(DxfBlockTableRecord block)
        {
            DxfDrawOrderTable table = block.DrawOrderTable;
            IEnumerable<DxfEntity> order = table != null ? table.GetFullDrawOrder() : (IEnumerable<DxfEntity>)block;
            return order
                .Where(e => !e.IsErased)
                .Select(e =>
                {
                    GeoPoint3 at = e is DxfCircle circle ? circle.Center : ((DxfCurve)e).StartPoint;
                    return (e is DxfCircle ? "circle " : "curve ") + Math.Round(at.X, 6) + " " + Math.Round(at.Y, 6);
                })
                .ToList();
        }

        // More stretches of new polylines than are moved one by one: the whole order is written, and stays so.
        [Theory]
        [InlineData("AC1024", ".dxf")]
        [InlineData("AC1024", ".dwg")]
        [InlineData("AC1032", ".dxf")]
        [InlineData("AC1032", ".dwg")]
        public void PeditMultiple_AWholeOrderWritten_IsKeptByUndoRedoSaveAndOpen(string version, string extension)
        {
            var database = new DxfDatabase("AC1027");

            for (int i = 0; i < 450; i++)
            {
                database.ModelSpace.AppendEntity(
                    new DxfLine(new GeoPoint3(i * 3, 0, 0), new GeoPoint3(i * 3 + 1, 1, 0))
                );
                database.ModelSpace.AppendEntity(new DxfCircle(new GeoPoint3(i * 3, 9, 0), GeoVector3.ZAxis, 1));
            }

            var document = CadDocument.From(database, "order.dxf");
            string[] lines = All(document).Where(h => document.FindEntity(h) is DxfLine).ToArray();
            List<string> before = Order(database.ModelSpace);

            Run(Session(document), "PEDIT", "M", lines, Enter, "Y", "X");

            Assert.Equal(before, Order(document.ModelSpace.Block));
            string path = Path.Combine(Path.GetTempPath(), "c59r-" + Guid.NewGuid().ToString("N") + extension);

            try
            {
                document.SaveCopy(path, version);
                CadDocument opened = CadDocument.Open(path);
                Assert.Equal(before, Order(opened.ModelSpace.Block));
            }
            finally
            {
                File.Delete(path);
            }

            document.Undo();
            Assert.Equal(before, Order(document.ModelSpace.Block));
            document.Redo();
            Assert.Equal(before, Order(document.ModelSpace.Block));
        }

        [Fact]
        public void Pedit_OneLineUnderAnObject_IsPlacedByAMoveTheDisplayFollows()
        {
            DxfDatabase database = Lines(1);
            database.ModelSpace.AppendEntity(new DxfCircle(new GeoPoint3(0, 9, 0), GeoVector3.ZAxis, 1));
            database.ModelSpace.AppendEntity(new DxfCircle(new GeoPoint3(9, 9, 0), GeoVector3.ZAxis, 1));
            var document = CadDocument.From(database, "one.dxf");

            Run(Session(document), "PEDIT", new[] { All(document)[0] }, "Y", Enter);

            Assert.Single(database.ModelSpace, e => !e.IsErased && e is DxfPolyline);
            Assert.NotNull(document.Placed);
            Assert.Equal(
                new[] { "DxfPolyline", "DxfCircle", "DxfCircle" },
                database
                    .ModelSpace.DrawOrderTable.GetFullDrawOrder()
                    .Where(e => !e.IsErased)
                    .Select(e => e.GetType().Name)
            );
        }
    }
}

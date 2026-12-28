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
    /// EXPLODE, XPLODE, BURST, JOIN, JUSTIFYTEXT, PEDIT Multiple and TXT2MTXT stopped at any of their moments leave the drawing and its undo list as before
    /// them, and run whole they are one step of U.
    /// </summary>
    public class LongWorkStopC53Tests
    {
        private static DxfLine Line(double x1, double y1, double x2, double y2) =>
            new DxfLine(new GeoPoint3(x1, y1, 0), new GeoPoint3(x2, y2, 0));

        private static DxfDatabase Inserts()
        {
            var database = new DxfDatabase("AC1027");
            var block = new DxfBlockTableRecord { Name = "B" };
            database.BlockTable.Add(block);
            block.AppendEntity(Line(0, 0, 1, 0));
            block.AppendEntity(Line(1, 0, 1, 1));

            for (int i = 0; i < 40; i++)
            {
                database.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(i * 3, 0, 0), block));
            }

            return database;
        }

        // Twelve zigzags of ten lines end to end.
        private static DxfDatabase Chains()
        {
            var database = new DxfDatabase("AC1027");

            for (int i = 0; i < 120; i++)
            {
                double x = i % 10;
                double y = i / 10 * 5;
                database.ModelSpace.AppendEntity(Line(x, y + i % 2, x + 1, y + (i + 1) % 2));
            }

            return database;
        }

        private static DxfDatabase Texts()
        {
            var database = new DxfDatabase("AC1027");

            for (int i = 0; i < 40; i++)
            {
                database.ModelSpace.AppendEntity(
                    new DxfDBText
                    {
                        Position = new GeoPoint3(0, i * 3, 0),
                        TextString = "abc " + i,
                        Height = 1.0,
                    }
                );
            }

            return database;
        }

        private static string[] All(CadDocument document) =>
            document.ModelSpace.Block.Where(e => !e.IsErased).Select(e => e.Handle).ToArray();

        private static (DxfDatabase Database, Func<CadDocument, object[]> Inputs) Of(string name)
        {
            switch (name)
            {
                case "EXPLODE":
                    return (Inserts(), d => new object[] { "EXPLODE", All(d), Enter });
                case "BURST":
                    return (Inserts(), d => new object[] { "BURST", All(d), Enter });
                case "XPLODE":
                    return (Inserts(), d => new object[] { "XPLODE", All(d), Enter, "G", "E" });
                case "JUSTIFYTEXT":
                    return (Texts(), d => new object[] { "JUSTIFYTEXT", All(d), Enter, "R" });
                case "TXT2MTXT":
                    return (Texts(), d => new object[] { "TXT2MTXT", All(d), Enter });
                case "JOIN":
                    return (Chains(), d => new object[] { "JOIN", All(d), Enter });
                case "PEDIT":
                    return (Chains(), d => new object[] { "PEDIT", "M", All(d), Enter, "Y", "J", "0", Enter });
                default:
                    throw new ArgumentException(name);
            }
        }

        private static CadCommandSession Heard(CadDocument document, Func<int, bool> escape)
        {
            CadCommandSession session = Session(document);
            int now = 0;
            int asked = 0;
            session.Progress.Clock = () => now += 100;
            session.Progress.CancelPoll = () => escape(++asked);
            return session;
        }

        // The inputs one at a time, none more once the command was stopped: what is left over would start another.
        private static void Feed(CadCommandSession session, object[] inputs, Func<bool> stopped)
        {
            foreach (object input in inputs)
            {
                Run(session, input);

                if (stopped())
                {
                    return;
                }
            }
        }

        private static string Entities(CadDocument document) =>
            string.Join(
                ";",
                document
                    .ModelSpace.Block.Where(e => !e.IsErased)
                    .Select(e => e.GetType().Name + " " + e.Handle + (e is DxfDBText t ? " " + t.Justify : ""))
                    .OrderBy(t => t, StringComparer.Ordinal)
            );

        [Theory]
        [InlineData("EXPLODE")]
        [InlineData("XPLODE")]
        [InlineData("BURST")]
        [InlineData("JOIN")]
        [InlineData("JUSTIFYTEXT")]
        [InlineData("PEDIT")]
        [InlineData("TXT2MTXT")]
        public void StoppedAtAnyMoment_TheDrawingIsAsBefore(string name)
        {
            (DxfDatabase database, Func<CadDocument, object[]> inputs) = Of(name);
            var counted = CadDocument.From(database, "stop.dxf");
            int all = 0;
            CadCommandSession whole = Heard(counted, n =>
            {
                all = n;
                return false;
            });
            string untouched = Entities(counted);
            Feed(whole, inputs(counted), () => false);
            Assert.True(all > 10, name + " asked " + all + " times.");
            Assert.NotEqual(untouched, Entities(counted));
            Assert.True(counted.Undo());
            Assert.Equal(untouched, Entities(counted));
            Assert.False(counted.CanUndo);

            foreach (int moment in new[] { 1, 2, all / 4, all / 2, 3 * all / 4, all - 1 }.Distinct())
            {
                (DxfDatabase anew, Func<CadDocument, object[]> again) = Of(name);
                var document = CadDocument.From(anew, "stop.dxf");
                string before = Entities(document);
                bool stopped = false;
                CadCommandSession session = Heard(document, n => stopped |= n >= moment);

                Feed(session, again(document), () => stopped);

                Assert.True(stopped, name + " was not stopped at " + moment);
                Assert.Equal(before, Entities(document));
                Assert.False(document.CanUndo, name + " left a step, stopped at " + moment);
                Assert.Contains(session.History, h => h.ToString().Contains("*Cancel*"));

                // The next command works.
                Run(session, "LINE", P(0, -5), P(1, -5), Enter);
                Assert.True(document.CanUndo);
            }
        }
    }
}

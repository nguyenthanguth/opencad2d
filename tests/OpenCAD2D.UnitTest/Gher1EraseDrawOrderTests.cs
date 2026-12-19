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
    /// ERASE of an entity the draw order table lists leaves the display list to be patched in place, in the order it has. The
    /// cleaning that takes the entity's two groups out of the table writes its record again, which a list drawn in the order of
    /// the table took for the table reordered, and drew the whole space again: 0.06 to 0.2 s for the frame after ERASE of one of 100 000
    /// lines whose table lists 50 000 of them, 0.002 s now. Each test checks the list, item by item, the pick order and the text of
    /// the drawing against a twin that gets the same edits and is regenerated after each of them.
    /// </summary>
    public sealed class Gher1EraseDrawOrderTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        private static readonly GeoVector3 Up = new GeoVector3(0, 0, 1);

        /// <summary>
        /// The plan: 40 lines in a row (Ln), 6 circles (Ci) and two lines that cross at (500, 500) (Cross), on layers Steel and 0,
        /// in that order. The table of model space has Ln(30) sent to the back, so that it lists the 31 lines up to it, with the
        /// sort handle of the line before; the other lines, the circles and the crossing lines stand where their own handles put
        /// them.
        /// </summary>
        private sealed class Plan
        {
            public string[] Handles;

            public string Ln(int i) => Handles[i];

            public string Ci(int i) => Handles[40 + i];

            public string Cross(int i) => Handles[46 + i];

            public string Text()
            {
                var db = new DxfDatabase("AC1027");
                db.LayerTable.Add(new DxfLayerTableRecord { Name = "Steel" });

                for (int i = 0; i < 40; i++)
                {
                    db.ModelSpace.AppendEntity(
                        new DxfLine(new GeoPoint3(i * 20, 0, 0), new GeoPoint3(i * 20 + 15, 10 + i % 5, 0))
                        {
                            Layer = i % 3 == 0 ? "Steel" : "0",
                        }
                    );
                }

                for (int i = 0; i < 6; i++)
                {
                    db.ModelSpace.AppendEntity(new DxfCircle(new GeoPoint3(i * 40, 100, 0), Up, 8) { Layer = "Steel" });
                }

                db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(450, 500, 0), new GeoPoint3(550, 500, 0)));
                db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(500, 450, 0), new GeoPoint3(500, 550, 0)));
                Handles = db.ModelSpace.Select(e => e.Handle).ToArray();
                return db.ToText();
            }

            /// <summary>The drawing with its table, model space drawn.</summary>
            public CadDocument Open(string text)
            {
                CadDocument document = CadDocument.From(DxfDatabase.Parse(text), "gher1.dxf");
                document.Database.ModelSpace.CreateDrawOrderTable().MoveToBottom(new[] { document.FindEntity(Ln(30)) });
                document.Regen();
                document.GetDisplay(document.ModelSpace);
                document.GetPickIndex(document.ModelSpace);
                return document;
            }
        }

        private static string[] Handles(DisplayList2 list)
        {
            var handles = new string[list.RunCount];

            for (int i = 0; i < handles.Length; i++)
            {
                handles[i] = list.RunHandle(i);
            }

            return handles;
        }

        /// <summary>Every item of the list of model space and the order its entities stand in, as a regeneration of the twin gives them, the pick order and the text of the drawing.</summary>
        private static void AssertAsRegen(CadDocument patched, CadDocument whole, string step)
        {
            whole.Regen();
            DisplayList2 expected = whole.GetDisplay(whole.ModelSpace);
            DisplayList2 got = patched.GetDisplay(patched.ModelSpace);
            Assert.Equal(Handles(expected), Handles(got));
            List<string> want = DisplayPatchTests.Describe(expected);
            List<string> have = DisplayPatchTests.Describe(got);
            Assert.Equal(want.Count, have.Count);

            for (int i = 0; i < want.Count; i++)
            {
                if (!string.Equals(want[i], have[i], StringComparison.Ordinal))
                {
                    Assert.Fail(step + ": line " + i + "\n  patched " + have[i] + "\n  regen   " + want[i]);
                }
            }

            foreach (double[] point in new[] { new[] { 500.0, 500.0 }, new[] { 40.0, 100.0 }, new[] { 12.0, 5.0 } })
            {
                Assert.Equal(
                    whole.GetPickIndex(whole.ModelSpace).Pick(point[0], point[1], 6.0),
                    patched.GetPickIndex(patched.ModelSpace).Pick(point[0], point[1], 6.0)
                );
            }

            Assert.Equal(whole.Database.ToText(), patched.Database.ToText());
        }

        private static void Both(CadDocument a, CadDocument b, Action<CadCommandSession> command)
        {
            command(Session(a));
            command(Session(b));
        }

        [Theory]
        [InlineData(5)]
        [InlineData(0)]
        [InlineData(30)]
        [InlineData(35)]
        [InlineData(40)]
        [InlineData(47)]
        public void EraseOfOneEntity_ListedByTheTableOrNot_IsPatchedInPlace_AndTheListIsThatOfARegen(int at)
        {
            var plan = new Plan();
            string text = plan.Text();
            CadDocument patched = plan.Open(text);
            CadDocument whole = plan.Open(text);
            DisplayList2 before = patched.GetDisplay(patched.ModelSpace);

            Both(patched, whole, s => Run(s, "ERASE", new[] { plan.Handles[at] }, Enter));

            DisplayList2 after = patched.GetDisplay(patched.ModelSpace);
            Assert.True(after.PatchedInPlace);
            Assert.False(ReferenceEquals(before, after));
            Assert.Equal(before.RunCount - 1, after.RunCount);
            AssertAsRegen(patched, whole, "erase " + at);
        }

        [Fact]
        public void EraseOfSeveralEntities_ListedByTheTableAndNot_IsPatchedInPlace_AndTheListIsThatOfARegen()
        {
            var plan = new Plan();
            string text = plan.Text();
            CadDocument patched = plan.Open(text);
            CadDocument whole = plan.Open(text);

            Both(patched, whole, s =>
                Run(s, "ERASE", new[] { plan.Ln(2), plan.Ln(29), plan.Ln(36), plan.Ci(1) }, Enter)
            );

            Assert.True(patched.GetDisplay(patched.ModelSpace).PatchedInPlace);
            AssertAsRegen(patched, whole, "erase four");
        }

        [Fact]
        public void EditsAfterEraseOfAListedEntity_KeepTheListOfARegen_ThroughReorderingUndoRedoAndOops()
        {
            var plan = new Plan();
            string text = plan.Text();
            CadDocument patched = plan.Open(text);
            CadDocument whole = plan.Open(text);
            string untouched = patched.Database.ToText();

            Both(patched, whole, s => Run(s, "ERASE", new[] { plan.Ln(5) }, Enter));
            AssertAsRegen(patched, whole, "erase 5");
            string erased = patched.Database.ToText();
            Assert.NotEqual(untouched, erased);

            Both(patched, whole, s => Run(s, "MOVE", new[] { plan.Ln(7), plan.Ci(3) }, Enter, P(0, 0), P(3, 4)));
            Assert.True(patched.GetDisplay(patched.ModelSpace).PatchedInPlace);
            AssertAsRegen(patched, whole, "move");

            Both(patched, whole, s => Run(s, "ERASE", new[] { plan.Ln(12) }, Enter));
            Assert.True(patched.GetDisplay(patched.ModelSpace).PatchedInPlace);
            AssertAsRegen(patched, whole, "erase 12");

            // The table written again is a table of another order: the list is drawn in it, and patched after that.
            Both(patched, whole, s => Run(s, "DRAWORDER", new[] { plan.Ln(20), plan.Ci(0) }, Enter, "F"));
            AssertAsRegen(patched, whole, "front");

            Both(patched, whole, s => Run(s, "ERASE", new[] { plan.Ln(3) }, Enter));
            Assert.True(patched.GetDisplay(patched.ModelSpace).PatchedInPlace);
            AssertAsRegen(patched, whole, "erase 3");

            Both(patched, whole, s => Run(s, "OOPS"));
            AssertAsRegen(patched, whole, "oops");

            Both(patched, whole, s => Assert.True(s.Document.Undo()));
            AssertAsRegen(patched, whole, "undo oops");
            Both(patched, whole, s => Assert.True(s.Document.Undo()));
            AssertAsRegen(patched, whole, "undo erase 3");
            Both(patched, whole, s => Assert.True(s.Document.Undo()));
            AssertAsRegen(patched, whole, "undo front");
            Both(patched, whole, s => Assert.True(s.Document.Undo()));
            AssertAsRegen(patched, whole, "undo erase 12");
            Both(patched, whole, s => Assert.True(s.Document.Undo()));
            AssertAsRegen(patched, whole, "undo move");
            Both(patched, whole, s => Assert.True(s.Document.Undo()));
            AssertAsRegen(patched, whole, "undo erase 5");
            Assert.Equal(untouched, patched.Database.ToText());

            Both(patched, whole, s => Assert.True(s.Document.Redo()));
            AssertAsRegen(patched, whole, "redo erase 5");
            Assert.Equal(erased, patched.Database.ToText());
            Both(patched, whole, s => Assert.True(s.Document.Redo()));
            AssertAsRegen(patched, whole, "redo move");
        }

        [Fact]
        public void OopsAfterEraseOfAListedEntity_PutsTheEntityBackInItsOrder()
        {
            var plan = new Plan();
            string text = plan.Text();
            CadDocument patched = plan.Open(text);
            CadDocument whole = plan.Open(text);
            string[] order = Handles(patched.GetDisplay(patched.ModelSpace));

            Both(patched, whole, s => Run(s, "ERASE", new[] { plan.Ln(10) }, Enter));
            Both(patched, whole, s => Run(s, "OOPS"));

            AssertAsRegen(patched, whole, "oops");
            Assert.Equal(order, Handles(patched.GetDisplay(patched.ModelSpace)));
        }

        [Fact]
        public void AnEntityAddedAfterEraseOfAListedEntity_StandsLast_AsARegenDrawsIt()
        {
            var plan = new Plan();
            string text = plan.Text();
            CadDocument patched = plan.Open(text);
            CadDocument whole = plan.Open(text);

            Both(patched, whole, s => Run(s, "ERASE", new[] { plan.Ln(5) }, Enter));
            Both(patched, whole, s => Run(s, "LINE", P(0, 300), P(10, 300), Enter));

            Assert.True(patched.GetDisplay(patched.ModelSpace).PatchedInPlace);
            AssertAsRegen(patched, whole, "line after erase");
        }
    }
}

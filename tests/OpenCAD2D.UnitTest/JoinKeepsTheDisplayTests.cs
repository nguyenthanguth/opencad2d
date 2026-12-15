using System.Linq;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// JOIN and PEDIT Join name the entities they change, so that the next drawing of the space draws only those again: a
    /// plan of 288,000 items took 0.8 to 1.0 s to draw after a JOIN, as long as a REGEN, where a patch takes 1 ms.
    /// </summary>
    public class JoinKeepsTheDisplayTests
    {
        private static CadDocument PlanWithACircle(out CadCommandSession session, out DisplayItem2 circle)
        {
            CadDocument document = Blank();
            session = Session(document);
            Run(
                session,
                "LINE",
                P(0, 0),
                P(100, 0),
                Enter,
                "LINE",
                P(100, 0),
                P(100, 50),
                Enter,
                "CIRCLE",
                P(0, 300),
                "10"
            );
            circle = Assert.Single(document.GetDisplay(document.ModelSpace).Items, i =>
                i.Handle != null && IsCircle(document, i)
            );

            return document;
        }

        /// <summary>The patched list drawn what a REGEN draws: the same items, by handle and kind, in the same order.</summary>
        private static void AssertSameAsRegen(CadDocument document, DisplayList2 patched)
        {
            string[] items = patched.Items.Select(i => i.GetType().Name + " " + i.Handle).ToArray();
            document.Regen();
            DisplayList2 whole = document.GetDisplay(document.ModelSpace);
            Assert.Equal(whole.Items.Select(i => i.GetType().Name + " " + i.Handle).ToArray(), items);
        }

        private static bool IsCircle(CadDocument document, DisplayItem2 item) =>
            document.FindEntity(item.Handle) is DxfCircle;

        [Fact]
        public void AJoinOfTwoLines_DrawsOnlyWhatItChanged_AndKeepsTheItemOfACircleFarAway()
        {
            CadDocument document = PlanWithACircle(out CadCommandSession session, out DisplayItem2 circle);
            string[] lines = All<DxfLine>(document.ModelSpace).Select(l => l.Handle).ToArray();

            Run(session, "JOIN", lines, Enter);
            Assert.Single(All<DxfPolyline>(document.ModelSpace));

            DisplayList2 after = document.GetDisplay(document.ModelSpace);
            Assert.Same(circle, Assert.Single(after.Items, i => i.Handle == circle.Handle));
            AssertSameAsRegen(document, after);
        }

        [Fact]
        public void APeditJoin_DrawsOnlyWhatItChanged_AndKeepsTheItemOfACircleFarAway()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(
                session,
                "PLINE",
                P(0, 0),
                P(100, 0),
                Enter,
                "LINE",
                P(100, 0),
                P(100, 50),
                Enter,
                "CIRCLE",
                P(0, 300),
                "10"
            );
            DisplayItem2 circle = Assert.Single(document.GetDisplay(document.ModelSpace).Items, i =>
                i.Handle != null && IsCircle(document, i)
            );

            Run(session, "PEDIT", P(50, 0), "J");
            Run(session, "ALL", Enter, "X");
            Assert.Equal(3, Assert.Single(All<DxfPolyline>(document.ModelSpace)).NumberOfVertices);

            DisplayList2 after = document.GetDisplay(document.ModelSpace);
            Assert.Same(circle, Assert.Single(after.Items, i => i.Handle == circle.Handle));
            AssertSameAsRegen(document, after);
        }

        [Fact]
        public void ARecordOfAnEntityMadeInTheScope_NamesTheSpaceTheEntityIsIn()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "LINE", P(0, 0), P(100, 0), Enter);
            string handle = Assert.Single(All<DxfLine>(document.ModelSpace)).Handle;
            var record = new CadEditRecord(CadEditRecordKind.Reshaped, handle, "Join");

            document.ApplyEdit("TEST", null, s => s.Record(record));

            Assert.Equal("Model", record.Space);
        }
    }
}

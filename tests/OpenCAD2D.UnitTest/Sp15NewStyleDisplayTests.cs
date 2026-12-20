using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;
using static OpenCAD2D.UnitTest.Sp04TableRecordDisplayTests;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The multileader style Standard made where the drawing has none (the Multileader Style Manager's New, MLEADER, MCP's
    /// <c>add_mleader</c>) wrote a plain change of a table, which dropped every display list and the index of handles at the next
    /// frame: a multileader names its style by handle, so none can read a style that was not there. The record now draws again
    /// only the multileaders that already name the style (none), and the drawing is as a regeneration draws it after the edit,
    /// its undo and its redo, in every space. A dimension style made through <c>add_dim_style</c> already told only the leaders
    /// and tolerances that name it; the last test holds it there.
    /// </summary>
    public sealed class Sp15NewStyleDisplayTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        /// <summary>The records of the last undo step that made a style of the name, which the edit told as a change of a table.</summary>
        private static CadEditRecord Made(CadDocument document, string name) =>
            Assert.Single(document.NextUndo.Records, r =>
                r.Kind == CadEditRecordKind.TableChanged && r.NewValue == name
            );

        /// <summary>The items of every space drawn before the edit that the lists after it still hold, as the very items.</summary>
        private static void AssertKeepsItems(CadDocument document, Func<CadDocument, bool> edit, string step)
        {
            foreach (CadSpace space in document.Spaces)
            {
                document.GetDisplay(space);
            }

            DisplayList2 before = document.GetDisplay(document.ModelSpace);
            DisplayItem2 first = before.Items[0];
            DisplayItem2 last = before.Items[before.Items.Count - 1];
            Assert.True(edit(document), step);
            DisplayList2 after = document.GetDisplay(document.ModelSpace);
            Assert.True(
                after.Items.Any(i => ReferenceEquals(i, first)) && after.Items.Any(i => ReferenceEquals(i, last)),
                step + ": the items drawn before were drawn again"
            );
        }

        private static bool HasStandard(CadDocument document) =>
            CadMLeaderStyleEditor.Find(document.Database, "Standard") != null;

        private static bool McpMLeader(CadDocument document)
        {
            Assert.False(HasStandard(document));
            CadMake.Run(
                document,
                "add_mleader",
                new CadMakeArgs()
                    .Set("arrow", new[] { 300.0, 300.0 })
                    .Set("landing", new[] { 350.0, 330.0 })
                    .Set("text", "NOTE")
            );
            return HasStandard(document);
        }

        private static bool MLeaderCommand(CadDocument document)
        {
            Assert.False(HasStandard(document));
            CadCommandSession session = Session(document);
            Run(session, "MLEADER", P(300, 300), P(350, 330), "NOTE");
            Assert.False(session.IsRunning);
            return HasStandard(document);
        }

        [Fact]
        public void AStandardStyleMadeByTheManager_KeepsEveryList_AndDrawsAsARegenerationDraws() =>
            Check("New Standard multileader style", d => Done(CadMLeaderStyleEditor.AddStandard(d)), true);

        [Fact]
        public void AStyleNamedStandardMadeByNew_KeepsEveryList_AndDrawsAsARegenerationDraws() =>
            Check("New multileader style Standard", d => Done(CadMLeaderStyleEditor.Add(d, "Standard", null)), true);

        [Fact]
        public void AMultileaderMadeThroughMcpInADrawingWithNoStyle_KeepsWhatWasDrawn_AndDrawsAsARegenerationDraws()
        {
            AssertKeepsItems(Open(), McpMLeader, "add_mleader");
            Check("add_mleader", McpMLeader, false);
        }

        [Fact]
        public void AMultileaderMadeByTheCommandInADrawingWithNoStyle_KeepsWhatWasDrawn_AndDrawsAsARegenerationDraws()
        {
            AssertKeepsItems(Open(), MLeaderCommand, "MLEADER");
            Check("MLEADER", MLeaderCommand, false);
        }

        [Fact]
        public void TheRecordOfAStandardStyleMade_NamesNoEntityToDrawAgain_WhicheverWayItIsMade()
        {
            foreach (
                Func<CadDocument, bool> make in new Func<CadDocument, bool>[]
                {
                    d => Done(CadMLeaderStyleEditor.AddStandard(d)),
                    d => Done(CadMLeaderStyleEditor.Add(d, "Standard", null)),
                    McpMLeader,
                    MLeaderCommand,
                }
            )
            {
                CadDocument document = Open();
                Assert.True(make(document));
                CadEditRecord made = Made(document, "Standard");
                Assert.NotNull(made.Redrawn);
                Assert.Empty(made.Redrawn);
            }
        }

        [Fact]
        public void TheMultileadersOfAStyleName_AreTheOnesItsRecordDrawsAgain()
        {
            CadDocument document = Open();
            DxfMLeader callout = Assert.Single(document.Database.ModelSpace.OfType<DxfMLeader>());
            Assert.Equal("CALLOUT", callout.MLeaderStyle);

            CadEditRecord read = Assert.Single(
                CadMLeaderStyleEditor.ReadersOf(document, "CALLOUT", "New multileader style")
            );
            Assert.Equal(callout.Handle, read.Handle);
            Assert.Equal("Model", read.Space);
            Assert.Empty(CadMLeaderStyleEditor.ReadersOf(document, "Standard", "New multileader style"));
        }

        /// <summary>A leader that names a dimension style the drawing has not, in model space and drawn before the style is made.</summary>
        private static void LeaderOfFresh(CadDocument document)
        {
            var leader = new DxfLeader { DimensionStyleName = "Fresh" };
            leader.AppendVertex(new GeoPoint3(10, 600, 0));
            leader.AppendVertex(new GeoPoint3(40, 630, 0));
            document.Database.ModelSpace.AppendEntity(leader);
        }

        [Fact]
        public void ADimensionStyleMadeThroughMcpUnderTheNameOfALeader_DrawsThatLeaderAgain_AsARegenerationDraws() =>
            Pds4DimStyleAddDeleteTests.Check(
                "add_dim_style Fresh",
                LeaderOfFresh,
                d => CadMake.Run(d, "add_dim_style", new CadMakeArgs().Set("name", "Fresh").Set("arrow_size", 9.0)),
                false
            );
    }
}

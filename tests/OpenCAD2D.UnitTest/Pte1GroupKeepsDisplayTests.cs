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
    /// A group or a data link written draws nothing again: GROUP, UNGROUP, GROUPEDIT and the data link edits leave the display
    /// list and the pick index of model space as they are (on a 309 000 entity plan they threw 990 000 display items away and
    /// drew them again, 3.4 s each), while the group's members, the pick that takes the group whole, undo and redo and the
    /// file say what they said before.
    /// </summary>
    public sealed class Pte1GroupKeepsDisplayTests : IDisposable
    {
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "gh-pte1-" + Guid.NewGuid().ToString("N"));

        public Pte1GroupKeepsDisplayTests()
        {
            Directory.CreateDirectory(_folder);
        }

        public void Dispose()
        {
            WaitingRoutines.EndAll();

            try
            {
                Directory.Delete(_folder, true);
            }
            catch (IOException)
            {
                // A file still held is left for the system to clear.
            }
        }

        /// <summary>The plan with the dictionary of named objects a drawing from AutoCAD has, which GROUP would otherwise make by reading the drawing again.</summary>
        private static CadDocument Planned()
        {
            CadDocument document = Plan();
            document.EnsureNamedObjectsDictionary();
            return document;
        }

        private static string[] Members(CadDocument document, string group) =>
            ((DxfGroup)document.Database.GroupDictionary.GetAt(group))
                .GetAllEntityIds()
                .Select(e => e.Handle)
                .OrderBy(h => h, StringComparer.Ordinal)
                .ToArray();

        /// <summary>Reads the display list and the pick index of model space, so that both are made and can be told apart from new ones.</summary>
        private static (DisplayList2 List, PickIndex Index) Drawn(CadDocument document) =>
            (document.GetDisplay(document.ModelSpace), document.GetPickIndex(document.ModelSpace));

        private static void AssertKept(CadDocument document, (DisplayList2 List, PickIndex Index) before)
        {
            Assert.Same(before.List, document.GetDisplay(document.ModelSpace));
            Assert.Same(before.Index, document.GetPickIndex(document.ModelSpace));
        }

        [Fact]
        public void Group_OfTwoObjects_KeepsTheDisplayListAndThePickIndex()
        {
            CadDocument document = Planned();
            CadCommandSession session = Session(document);
            (DisplayList2 List, PickIndex Index) before = Drawn(document);

            Run(session, "-GROUP", "Create", "WALLS", "Two walls", new[] { "A1", "A2" }, Enter);

            AssertKept(document, before);
            Assert.Equal(new[] { "A1", "A2" }, Members(document, "WALLS"));
        }

        [Fact]
        public void Ungroup_OfAGroup_KeepsTheDisplayListAndThePickIndex()
        {
            CadDocument document = Planned();
            CadCommandSession session = Session(document);
            Run(session, "-GROUP", "Create", "WALLS", "Two walls", new[] { "A1", "A2" }, Enter);
            (DisplayList2 List, PickIndex Index) before = Drawn(document);

            Run(session, "UNGROUP", "_N", "WALLS");

            AssertKept(document, before);
            Assert.False(document.Database.GroupDictionary.Contains("WALLS"));
        }

        [Fact]
        public void GroupEdit_AddingAnObject_KeepsTheDisplayListAndThePickIndex()
        {
            CadDocument document = Planned();
            CadCommandSession session = Session(document);
            Run(session, "-GROUP", "Create", "WALLS", "Two walls", new[] { "A1", "A2" }, Enter);
            (DisplayList2 List, PickIndex Index) before = Drawn(document);

            Run(session, "GROUPEDIT", "_N", "WALLS", "_A", new[] { "A3" }, Enter);

            AssertKept(document, before);
            Assert.Equal(new[] { "A1", "A2", "A3" }, Members(document, "WALLS"));
        }

        [Fact]
        public void GroupRenamedSelectableAndReversed_KeepsTheDisplayListAndThePickIndex()
        {
            CadDocument document = Planned();
            CadCommandSession session = Session(document);
            Run(session, "-GROUP", "Create", "WALLS", "Two walls", new[] { "A1", "A2" }, Enter);
            (DisplayList2 List, PickIndex Index) before = Drawn(document);

            Run(session, "GROUPEDIT", "_N", "WALLS", "_REN", "STEEL");
            Run(session, "-GROUP", "_S", "STEEL", "_Y");
            Run(session, "-GROUP", "_O", "STEEL", "_R");

            AssertKept(document, before);
            Assert.False(((DxfGroup)document.Database.GroupDictionary.GetAt("STEEL")).Selectable);
        }

        [Fact]
        public void UndoAndRedoOfAGroup_KeepTheDisplayListAndPutTheMembersBack()
        {
            CadDocument document = Planned();
            CadCommandSession session = Session(document);
            Run(session, "-GROUP", "Create", "WALLS", "Two walls", new[] { "A1", "A2" }, Enter);
            (DisplayList2 List, PickIndex Index) before = Drawn(document);

            Assert.True(document.Undo());
            Assert.False(document.Database.GroupDictionary?.Contains("WALLS") ?? false);
            AssertKept(document, before);

            Assert.True(document.Redo());
            Assert.Equal(new[] { "A1", "A2" }, Members(document, "WALLS"));
            AssertKept(document, before);
        }

        [Fact]
        public void AGroupWritten_StillTellsTheTablesChanged_AndNamesNoSpace()
        {
            CadDocument document = Planned();
            CadCommandSession session = Session(document);
            Drawn(document);
            CadDocumentChangedEventArgs seen = null;
            document.Changed += (sender, e) => seen = e;

            Run(session, "-GROUP", "Create", "WALLS", "Two walls", new[] { "A1", "A2" }, Enter);

            Assert.NotNull(seen);
            Assert.True(seen.TablesChanged);
            Assert.Empty(seen.Spaces);
            Assert.Contains(seen.Records, r => r.Kind == CadEditRecordKind.TableChanged && r.Property == "Group");
        }

        [Fact]
        public void APickWithPickstyle1_TakesTheWholeGroup_AfterTheGroupIsMadeWithoutADisplayRebuild()
        {
            CadDocument document = Planned();
            CadCommandSession session = Session(document);
            Drawn(document);
            document.PickStyle = 1;

            Run(session, "-GROUP", "Create", "WALLS", "Two walls", new[] { "A1", "A2" }, Enter);

            Assert.Equal(
                new[] { "A1", "A2" },
                document.WithGroups(new[] { "A1" }).OrderBy(h => h, StringComparer.Ordinal)
            );
            document.PickStyle = 0;
            Assert.Equal(new[] { "A1" }, document.WithGroups(new[] { "A1" }));
        }

        [Fact]
        public void AMemberMovedAfterTheGroup_IsDrawnWhereItIsNow_NotWhereTheKeptListHadIt()
        {
            CadDocument document = Planned();
            CadCommandSession session = Session(document);
            Drawn(document);
            Run(session, "-GROUP", "Create", "WALLS", "Two walls", new[] { "A1", "A2" }, Enter);
            DisplayList2 kept = document.GetDisplay(document.ModelSpace);
            DisplayBox was = kept.Bounds;

            Run(session, "MOVE", new[] { "A3" }, Enter, P(0, 0), P(0, 1000));

            DisplayList2 after = document.GetDisplay(document.ModelSpace);
            Assert.True(after.Bounds.MaxY > was.MaxY + 700.0);
        }

        [Fact]
        public void TheDrawingOfAGroup_IsTheSameWhetherOrNotTheDisplayWasDrawnFirst()
        {
            CadDocument drawn = Planned();
            CadDocument fresh = Planned();
            Drawn(drawn);

            foreach (CadDocument document in new[] { drawn, fresh })
            {
                CadCommandSession session = Session(document);
                Run(session, "-GROUP", "Create", "WALLS", "Two walls", new[] { "A1", "A2" }, Enter);
                Run(session, "-GROUP", "Create", "ROUND", "Round", new[] { "A3", "A4" }, Enter);
                Run(session, "UNGROUP", "_N", "WALLS");
                Assert.True(document.Undo());
                Assert.True(document.Redo());
            }

            Assert.Equal(fresh.Database.ToText(), drawn.Database.ToText());
            Assert.Equal(fresh.GetDisplay(fresh.ModelSpace).Count, drawn.GetDisplay(drawn.ModelSpace).Count);
        }

        [Fact]
        public void ADataLink_MadeEditedRenamedAndDeleted_KeepsTheDisplayListAndThePickIndex()
        {
            var database = new DxfDatabase("AC1032");
            database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0)));
            database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 50, 0), new GeoPoint3(100, 50, 0)));
            CadDocument document = CadDocument.From(database, Path.Combine(_folder, "plan.dxf"));
            File.WriteAllText(Path.Combine(_folder, "parts.csv"), "Mark,Qty\r\nB-12,2\r\nB-13,3\r\n");
            (DisplayList2 List, PickIndex Index) before = Drawn(document);
            var settings = new CadDataLinkSettings { Name = "Parts", File = Path.Combine(_folder, "parts.csv") };

            CadEditResult made = CadDataLinks.Create(document, settings);
            Assert.True(made.Succeeded, made.Message);
            AssertKept(document, before);

            settings.Name = "Parts2";
            Assert.True(CadDataLinks.Edit(document, "Parts", settings).Succeeded);
            AssertKept(document, before);

            Assert.True(CadDataLinks.Rename(document, "Parts2", "Parts3").Succeeded);
            AssertKept(document, before);

            Assert.True(CadDataLinks.Delete(document, "Parts3").Succeeded);
            AssertKept(document, before);

            Assert.True(document.Undo());
            AssertKept(document, before);
            Assert.NotNull(CadDataLinks.Find(document, "Parts3"));
        }

        [Fact]
        public void AStepOfAGroupAndAnEntityEdit_StillDrawsTheEntityAgain()
        {
            CadDocument document = Planned();
            DisplayList2 before = document.GetDisplay(document.ModelSpace);
            DisplayBox was = before.Bounds;
            var records = new List<CadEditRecord>
            {
                new CadEditRecord(CadEditRecordKind.TableChanged, null, "Group", null, "*") { DrawsNothing = true },
                new CadEditRecord(CadEditRecordKind.Transformed, "A3"),
            };

            CadEditResult result = document.ApplyEdit("MIXED", records, s =>
                s.Document.FindEntity("A3").TransformBy(GeoTransform3.Translation(new GeoVector3(0, 5000, 0)))
            );

            Assert.True(result.Succeeded);
            Assert.True(document.GetDisplay(document.ModelSpace).Bounds.MaxY > was.MaxY + 4000.0);
        }
    }
}

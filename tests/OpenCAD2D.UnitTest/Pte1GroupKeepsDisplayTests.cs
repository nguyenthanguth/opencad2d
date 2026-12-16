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
    /// A group or a data link written draws nothing again: GROUP, UNGROUP, GROUPEDIT, the Group Manager and the data link
    /// edits leave the display list and the pick index of model space as they are (on a plan of 309 134 objects they threw
    /// 990 091 display items away and the next screen drew them again, 4.1 to 4.9 s each), while the group's members, the pick
    /// that takes the group whole, undo and redo and the file say what they said before.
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

        private static string[] Ordered(CadDocument document, string group) =>
            ((DxfGroup)document.Database.GroupDictionary.GetAt(group))
                .GetAllEntityIds()
                .Select(e => e.Handle)
                .ToArray();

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

        /// <summary>Opens the Group Manager on a plan with the group WALLS (A1, A2, A3, A4), lets <paramref name="act"/> change it, presses OK, and says whether model space's lists were kept.</summary>
        private static void ManagerKeeps(Action<CadGroupManagerRequest> act, Action<CadDocument> check = null)
        {
            CadDocument document = Plan();
            document.EnsureNamedObjectsDictionary();
            CadCommandSession session = Session(document);
            Run(session, "-GROUP", "Create", "WALLS", "Four", new[] { "A1", "A2", "A3", "A4" }, Enter);
            (DisplayList2 List, PickIndex Index) before = Drawn(document);
            session.UiRequested += (sender, e) =>
            {
                if (e.Name == "CLASSICGROUP")
                {
                    var request = (CadGroupManagerRequest)e.Payload;
                    request.Selected = "WALLS";
                    act(request);
                    request.Action = CadDialogAction.Ok;
                    e.Handled = true;
                }
            };

            Run(session, "CLASSICGROUP");

            Assert.False(session.IsRunning);
            AssertKept(document, before);
            check?.Invoke(document);
        }

        [Fact]
        public void TheGroupManagerRenaming_KeepsTheDisplayListAndThePickIndex()
        {
            ManagerKeeps(
                request =>
                {
                    request.GroupName = "STEEL";
                    Assert.True(request.Rename());
                },
                document => Assert.True(document.Database.GroupDictionary.Contains("STEEL"))
            );
        }

        [Fact]
        public void TheGroupManagerDescribing_KeepsTheDisplayListAndThePickIndex()
        {
            ManagerKeeps(
                request =>
                {
                    request.Description = "Outer walls";
                    Assert.True(request.ChangeDescription());
                },
                document =>
                    Assert.Equal(
                        "Outer walls",
                        ((DxfGroup)document.Database.GroupDictionary.GetAt("WALLS")).Description
                    )
            );
        }

        [Fact]
        public void TheGroupManagerSwitchingSelectable_KeepsTheDisplayListAndThePickIndex()
        {
            ManagerKeeps(
                request => Assert.True(request.ToggleSelectable()),
                document => Assert.False(((DxfGroup)document.Database.GroupDictionary.GetAt("WALLS")).Selectable)
            );
        }

        [Fact]
        public void TheGroupManagerReversingTheOrder_KeepsTheDisplayListAndThePickIndex()
        {
            ManagerKeeps(
                request => Assert.True(request.Reverse()),
                document => Assert.Equal(new[] { "A4", "A3", "A2", "A1" }, Ordered(document, "WALLS"))
            );
        }

        [Fact]
        public void TheGroupManagerReOrdering_KeepsTheDisplayListAndThePickIndex()
        {
            ManagerKeeps(
                request => Assert.True(request.Reorder(1, 3, 1)),
                document => Assert.Equal(new[] { "A1", "A3", "A4", "A2" }, Ordered(document, "WALLS"))
            );
        }

        [Fact]
        public void TheGroupManagerExploding_KeepsTheDisplayListAndThePickIndex()
        {
            ManagerKeeps(
                request => Assert.True(request.Explode()),
                document => Assert.False(document.Database.GroupDictionary.Contains("WALLS"))
            );
        }

        [Fact]
        public void ADataLinkWrittenBack_KeepsTheDisplayListAndThePickIndex()
        {
            var database = new DxfDatabase("AC1032");
            database.NamedObjectsDictionary.SetAt("ACAD_TABLESTYLE", new DxfDBDictionary());
            database.TableStyleDictionary.SetAt("Standard", new DxfTableStyle());
            var table = new DxfTable(new GeoPoint3(0, 0, 0), 3, 2, 9.0, 30.0);
            database.ModelSpace.AppendEntity(table);
            string drawing = Path.Combine(_folder, "plan.dxf");
            database.Save(drawing);
            string csv = Path.Combine(_folder, "parts.csv");
            File.WriteAllText(csv, "Mark,Qty\r\nB-12,2\r\nB-13,3\r\n");
            CadDocument document = CadDocument.Open(drawing);
            string handle = document.Database.ModelSpace.OfType<DxfTable>().Single().Handle;
            var settings = new CadDataLinkSettings
            {
                Name = "Parts",
                File = csv,
                AllowWritingToSource = true,
            };
            Assert.True(CadDataLinks.Create(document, settings).Succeeded);
            Assert.True(CadDataLinks.LinkCells(document, handle, 0, 0, "Parts").Succeeded);
            (DisplayList2 List, PickIndex Index) before = Drawn(document);

            CadDataLinkRun run = CadDataLinks.Write(document, new[] { CadDataLinks.Find(document, "Parts") });

            Assert.Equal((1, 0), (run.Succeeded, run.Failed));
            AssertKept(document, before);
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

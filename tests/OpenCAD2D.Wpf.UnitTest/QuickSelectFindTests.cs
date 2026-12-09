using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The Quick Select and Find and Replace dialogs of QSELECT and FIND, driven with no window through their requests, the
    /// key Ctrl+Shift+A, and a click with no command taking a group whole.
    /// </summary>
    public class QuickSelectFindTests
    {
        /// <summary>Lines on layers WALLS and DOORS, a text and an MTEXT saying M20, and a group of the first two lines.</summary>
        private static DxfDatabase Drawing()
        {
            var db = new DxfDatabase("AC1027");
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "WALLS" });
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "DOORS" });
            var first = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0)) { Layer = "WALLS" };
            var second = new DxfLine(new GeoPoint3(0, 50, 0), new GeoPoint3(100, 50, 0)) { Layer = "WALLS" };
            db.ModelSpace.AppendEntity(first);
            db.ModelSpace.AppendEntity(second);
            db.ModelSpace.AppendEntity(
                new DxfLine(new GeoPoint3(0, 100, 0), new GeoPoint3(100, 100, 0)) { Layer = "DOORS" }
            );
            db.ModelSpace.AppendEntity(
                new DxfDBText
                {
                    TextString = "M20 x 60",
                    Height = 2.5,
                    Position = new GeoPoint3(0, 200, 0),
                }
            );
            db.ModelSpace.AppendEntity(
                new DxfMText
                {
                    Contents = "{\\fArial|b1;Bolts M20}",
                    Location = new GeoPoint3(0, 300, 0),
                    TextHeight = 2.5,
                }
            );
            db.NamedObjectsDictionary.SetAt("ACAD_GROUP", new DxfDBDictionary());
            var group = new DxfGroup("Walls", true);
            db.GroupDictionary.SetAt("WALLPAIR", group);
            group.Append(new DxfEntity[] { first, second });
            return db;
        }

        private static MainViewModel Open(TestFolder folder)
        {
            var model = new MainViewModel();
            Assert.True(model.Open(folder.Write("select.dxf", Drawing())));
            return model;
        }

        [Fact]
        public void QselectShowsQuickSelect_AndOkSelectsTheLinesOfALayer_SayingHowMany()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Open(folder);
                QuickSelectViewModel shown = null;
                string[] types = null;
                model.ShowQuickSelect = dialog =>
                {
                    shown = dialog;
                    types = dialog.ObjectTypes.ToArray();
                    dialog.ObjectType = "Line";
                    dialog.Value = "WALLS";
                    return true;
                };

                model.Execute("QSELECT");

                Assert.Equal(new[] { "Entire drawing" }, shown.ApplyToOptions);
                Assert.Equal(new[] { "Multiple", "Line", "MText", "Text" }, types);
                Assert.Equal("Layer", shown.Property);
                Assert.Equal(new[] { "DOORS", "WALLS" }, shown.Values);
                Assert.True(shown.IsValueListed);

                Assert.Equal("2 item(s) selected.", model.History.Last());
                Assert.Equal(2, model.Document.Selection.Count);
            }
        }

        [Fact]
        public void QselectApply_RemembersSelectionAsPrevious_ForFollowingCommand()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Open(folder);
                model.ShowQuickSelect = dialog =>
                {
                    dialog.ObjectType = "Line";
                    dialog.Value = "WALLS";
                    return true;
                };

                model.Execute("QSELECT");
                Assert.Equal(2, model.Document.Selection.Count);
                string[] selected = model.Document.Selection.Handles.OrderBy(h => h).ToArray();

                // Clear active grips, then start ERASE and choose Previous: QSELECT's selection must be recalled.
                model.Document.Selection.Clear();
                model.Execute("ERASE");
                model.Execute("P");
                model.Execute(string.Empty);

                Assert.False(model.Session.IsRunning);
                Assert.All(selected, h => Assert.Null(model.Document.FindEntity(h)));
            }
        }

        [Fact]
        public void Append_LooksAmongEveryObjectOfTheDrawing_EvenWhereApplyToIsTheCurrentSelection()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Open(folder);
                string doors = model.Document.ModelSpace.Block.OfType<DxfLine>().Single(l => l.Layer == "DOORS").Handle;
                model.Document.Selection.Set(new[] { doors });
                model.ShowQuickSelect = dialog =>
                {
                    Assert.Equal("Current selection", dialog.ApplyTo);
                    Assert.Equal(new[] { "Multiple", "Line" }, dialog.ObjectTypes);

                    dialog.Append = true;
                    Assert.Equal("Current selection", dialog.ApplyTo);
                    Assert.Equal(new[] { "Multiple", "Line", "MText", "Text" }, dialog.ObjectTypes);
                    dialog.ObjectType = "Line";
                    dialog.Value = "WALLS";

                    // Appended is not looking among the selection only: Append off again, the selection is where it looks.
                    dialog.Append = false;
                    Assert.Equal(new[] { "Multiple", "Line" }, dialog.ObjectTypes);
                    dialog.Append = true;
                    dialog.ObjectType = "Line";
                    dialog.Value = "WALLS";
                    return true;
                };

                model.Execute("QSELECT");

                Assert.Equal("2 item(s) selected.", model.History.Last());
                Assert.Equal(3, model.Document.Selection.Count);
                Assert.Contains(doors, model.Document.Selection.Handles);
            }
        }

        [Fact]
        public void SelectObjects_HidesQuickSelectWhileObjectsArePicked_AndItComesBackToLookAmongThemOnly()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Open(folder);
                string doors = model.Document.ModelSpace.Block.OfType<DxfLine>().Single(l => l.Layer == "DOORS").Handle;
                string text = model.Document.ModelSpace.Block.OfType<DxfDBText>().Single().Handle;
                int shown = 0;
                model.ShowQuickSelect = dialog =>
                {
                    shown++;

                    if (shown == 1)
                    {
                        Assert.Equal(new[] { "Entire drawing" }, dialog.ApplyToOptions);

                        // Greyed while the matches are appended to the selection there is.
                        dialog.Append = true;
                        Assert.False(dialog.CanSelectObjects);
                        dialog.SelectObjects();
                        Assert.False(dialog.IsSelectingObjects);
                        dialog.Append = false;
                        Assert.True(dialog.CanSelectObjects);
                        dialog.SelectObjects();
                        Assert.True(dialog.IsSelectingObjects);
                        return false;
                    }

                    Assert.Equal("Current selection", dialog.ApplyTo);
                    Assert.Equal(new[] { "Multiple", "Line", "Text" }, dialog.ObjectTypes);
                    dialog.ObjectType = "Line";
                    Assert.Equal(new[] { "DOORS" }, dialog.Values);
                    dialog.Value = "DOORS";
                    return true;
                };

                model.Execute("QSELECT");
                Assert.Equal("Select objects:", model.Session.PromptText);
                model.Session.FeedSelection(new[] { doors, text });
                model.Execute(string.Empty);

                Assert.Equal(2, shown);
                Assert.False(model.Session.IsRunning);
                Assert.Equal("1 item(s) selected.", model.History.Last());
                Assert.Equal(new[] { doors }, model.Document.Selection.Handles);
            }
        }

        [Fact]
        public void FindShowsFindAndReplace_ReplaceAllIsOneUndoStep_AndKeepsTheFormattingOfMtext()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Open(folder);
                model.ShowFindReplace = dialog =>
                {
                    dialog.FindWhat = "M20";
                    dialog.WholeWords = true;
                    Assert.True(dialog.FindNext());
                    Assert.Equal(2, dialog.Results.Count);
                    Assert.Equal("Text", dialog.Current.ObjectType);
                    Assert.Equal("2 matches in 2 objects · double-click a row to zoom to it", dialog.Summary);
                    dialog.ReplaceWith = "M24";
                    Assert.True(dialog.ReplaceAll().Succeeded);
                    Assert.Empty(dialog.Results);
                };

                model.Execute("FIND");

                Assert.Equal("2 match(es) replaced.", model.History.Last());
                Assert.Equal("FIND", model.Document.NextUndo.Name);
                Assert.Equal(
                    "{\\fArial|b1;Bolts M24}",
                    model.Document.ModelSpace.Block.OfType<DxfMText>().Single().Contents
                );
                Assert.True(model.Document.Undo());
                Assert.Equal("M20 x 60", model.Document.ModelSpace.Block.OfType<DxfDBText>().Single().TextString);
            }
        }

        [Theory]
        [InlineData("Bolts", "1 match in 1 object · double-click a row to zoom to it")]
        [InlineData("M20", "2 matches in 2 objects · double-click a row to zoom to it")]
        [InlineData("zzz", "0 matches in 0 objects · double-click a row to zoom to it")]
        public void FindSummary_UsesTheSingularOfAutoCad_ForOneMatchAndOneObject(string text, string summary)
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Open(folder);
                string seen = null;
                model.ShowFindReplace = dialog =>
                {
                    dialog.FindWhat = text;
                    dialog.FindNext();
                    seen = dialog.Summary;
                };

                model.Execute("FIND");

                Assert.Equal(summary, seen);
            }
        }

        [Fact]
        public void FindReplaceViewModel_MeasuredOnlyDimAndConstantMLeaderAttr_SkipOnReplaceAndCountOnlyReplacedOnReplaceAll()
        {
            static CadDocument MakeDrawing(
                out DxfDimension dim,
                out DxfMLeader mleader,
                out DxfAttributeDefinition constDef,
                out DxfDBText text
            )
            {
                var db = new DxfDatabase("AC1027");
                var styles = new DxfDBDictionary();
                db.NamedObjectsDictionary.SetAt("ACAD_MLEADERSTYLE", styles);
                styles.SetAt("Standard", new DxfMLeaderStyle());
                var dimBlock = new DxfBlockTableRecord { Name = "*D" };
                db.BlockTable.Add(dimBlock);
                dim = new DxfAlignedDimension(
                    GeoPoint3.Origin,
                    new GeoPoint3(125, 0, 0),
                    new GeoPoint3(60, 10, 0),
                    string.Empty,
                    null
                )
                {
                    DimBlock = dimBlock,
                };
                db.ModelSpace.AppendEntity(dim);

                var callout = new DxfBlockTableRecord { Name = "CONST_CALLOUT" };
                db.BlockTable.Add(callout);
                constDef = new DxfAttributeDefinition(GeoPoint3.Origin, "ML 125", "CVAL", "Prompt", null)
                {
                    Height = 2.5,
                    Constant = true,
                };
                callout.AppendEntity(constDef);
                mleader = new DxfMLeader();
                db.ModelSpace.AppendEntity(mleader);
                mleader.BlockContent = callout;
                mleader.BlockPosition = new GeoPoint3(20, 20, 0);

                text = new DxfDBText
                {
                    TextString = "L 125",
                    Height = 2.5,
                    Position = new GeoPoint3(0, 40, 0),
                };
                db.ModelSpace.AppendEntity(text);
                return CadDocument.From(db, "find-readonly.dxf");
            }

            // 1. Replace steps past measured-only dimension and constant MLEADER attribute to reach the TEXT.
            CadDocument doc1 = MakeDrawing(
                out DxfDimension dim1,
                out DxfMLeader ml1,
                out DxfAttributeDefinition def1,
                out DxfDBText text1
            );
            var session1 = new CadCommandSession(doc1);
            var vm1 = new FindReplaceViewModel(doc1, session1, null, null) { FindWhat = "125", ReplaceWith = "999" };
            Assert.True(vm1.FindNext());
            Assert.Equal(3, vm1.Results.Count);
            Assert.Equal("Dimension", vm1.Current.ObjectType);

            Assert.True(vm1.Replace().Succeeded);
            Assert.Equal("Multileader", vm1.Current.ObjectType);
            Assert.Equal(string.Empty, dim1.DimensionText);

            Assert.True(vm1.Replace().Succeeded);
            Assert.Equal("Text", vm1.Current.ObjectType);
            Assert.Equal("ML 125", ml1.GetBlockAttribute(def1).TextString);

            Assert.True(vm1.Replace().Succeeded);
            Assert.Equal("L 999", text1.TextString);
            Assert.Equal(2, vm1.Results.Count);

            // 2. ReplaceAll counts only what it actually replaced ("1 match(es) replaced.").
            CadDocument doc2 = MakeDrawing(
                out DxfDimension dim2,
                out DxfMLeader ml2,
                out DxfAttributeDefinition def2,
                out DxfDBText text2
            );
            var session2 = new CadCommandSession(doc2);
            var vm2 = new FindReplaceViewModel(doc2, session2, null, null) { FindWhat = "125", ReplaceWith = "999" };
            Assert.True(vm2.ReplaceAll().Succeeded);
            Assert.Equal("1 match(es) replaced.", session2.History.Last());
            Assert.Equal("L 999", text2.TextString);
            Assert.Equal(string.Empty, dim2.DimensionText);
            Assert.Equal("ML 125", ml2.GetBlockAttribute(def2).TextString);
            Assert.Equal(2, vm2.Results.Count);
        }

        [Fact]
        public void CtrlShiftA_SwitchesGroupPicking_AndSelectionCyclingIsSwitchedOff()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Open(folder);
                CadDocument document = model.Document;

                // A click on the first wall takes the group of both walls.
                Assert.NotNull(CadPicking.Pick(document, document.ModelSpace, 50, 0, 1.0, false));
                Assert.Equal(2, document.Selection.Count);
                document.Selection.Clear();

                Assert.True(model.RunKey("Ctrl+Shift+A"));
                Assert.Equal("<Group off>", model.History.Last());
                CadPicking.Pick(document, document.ModelSpace, 50, 0, 1.0, false);
                Assert.Equal(1, document.Selection.Count);

                model.Session.ToggleSelectionCycling();
                Assert.Equal("<Selection Cycling off>", model.History.Last());
                Assert.Equal(-2, document.SelectionCycling);
            }
        }

        [Fact]
        public void CtrlW_SwitchesSelectionCycling_AndLeavesTheDrawingOpen()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Open(folder);
                CadDocument document = model.Document;

                Assert.True(model.RunKey("Ctrl+W"));
                Assert.Equal("<Selection Cycling off>", model.History.Last());
                Assert.Equal(-2, document.SelectionCycling);
                Assert.Same(document, model.Document);

                Assert.True(model.RunKey("Ctrl+W"));
                Assert.Equal("<Selection Cycling on>", model.History.Last());
                Assert.Equal(2, document.SelectionCycling);
            }
        }

        [Fact]
        public void ObjectsOverlappingAtAPick_AreListed_AndShiftSpaceCyclesThroughThem()
        {
            var db = new DxfDatabase("AC1027");
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "WALLS" });
            var across = new DxfLine(new GeoPoint3(0, 50, 0), new GeoPoint3(100, 50, 0)) { Layer = "WALLS" };
            var up = new DxfLine(new GeoPoint3(50, 0, 0), new GeoPoint3(50, 100, 0));
            db.ModelSpace.AppendEntity(across);
            db.ModelSpace.AppendEntity(up);
            db.ModelSpace.AppendEntity(new DxfCircle(new GeoPoint3(500, 500, 0), new GeoVector3(0, 0, 1), 10));
            CadDocument document = CadDocument.From(db, "cross.dxf");
            var at = new GeoPoint2(50, 50);

            // Two lines cross at the pick: the list holds both, the one drawn on top first, with their layers; one object alone is no list.
            Assert.Equal(
                new[] { up.Handle, across.Handle },
                CadPicking.Overlapping(document, document.ModelSpace, null, at, 1.0)
            );
            Assert.Equal("Line · WALLS", CadPicking.CycleLabel(document, across.Handle));
            Assert.Empty(CadPicking.Overlapping(document, document.ModelSpace, null, new GeoPoint2(510, 500), 1.0));
            Assert.True(CadPicking.Choose(document, null, up.Handle, false));
            Assert.Equal(new[] { up.Handle }, document.Selection.Handles);
            document.Selection.Clear();

            // With SELECTIONCYCLING 1 there is no list; Shift+Space armed, each click at the place takes the next.
            document.SelectionCycling = 1;
            Assert.Empty(CadPicking.Overlapping(document, document.ModelSpace, null, at, 1.0));
            var cycler = new CadSelectionCycler();
            cycler.Arm();
            Assert.Equal(up.Handle, cycler.Next(document, document.ModelSpace, at, 1.0));
            Assert.Equal(across.Handle, cycler.Next(document, document.ModelSpace, at, 1.0));
            Assert.Equal(new[] { across.Handle }, document.Selection.Handles);
            Assert.Equal(up.Handle, cycler.Next(document, document.ModelSpace, at, 1.0));
            Assert.Equal(new[] { up.Handle }, document.Selection.Handles);
        }
    }
}

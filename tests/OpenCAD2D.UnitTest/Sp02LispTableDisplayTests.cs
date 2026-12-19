using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;
using static OpenCAD2D.UnitTest.LispEntityTests;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// What AutoLISP writes into a block definition or a table record draws what a regeneration draws. The writes (<c>entmod</c>
    /// of an entity of a block, of a layer, <c>entmake</c> of a layer, <c>vla-AddLine</c> into a block) are marked for what
    /// they change, so that only the references to the block, or the entities on the layers that draw otherwise, are drawn
    /// again and the other display lists are kept. Each test gives the same edits to two copies of a drawing and regenerates one
    /// of them after each, then compares every item of every space, item by item, and the pick order.
    /// </summary>
    public sealed class Sp02LispTableDisplayTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        /// <summary>
        /// A drawing of R2013: lines on layers 0, Steel and NEWL, which has no record, a block BOX of three lines placed twice, a
        /// block NEST of a BOX and a circle placed once; the layout is made by <see cref="Open"/>.
        /// </summary>
        private static string PlanText()
        {
            var db = new DxfDatabase("AC1027");
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "Steel", ColorIndex = 3 });
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "NEWL", ColorIndex = 5 });
            var box = new DxfBlockTableRecord { Name = "BOX", Origin = new GeoPoint3(0, 0, 0) };
            db.BlockTable.Add(box);
            box.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)));
            box.AppendEntity(new DxfLine(new GeoPoint3(10, 0, 0), new GeoPoint3(10, 10, 0)));
            box.AppendEntity(new DxfLine(new GeoPoint3(10, 10, 0), new GeoPoint3(0, 0, 0)) { Layer = "NEWL" });
            var nest = new DxfBlockTableRecord { Name = "NEST", Origin = new GeoPoint3(0, 0, 0) };
            db.BlockTable.Add(nest);
            nest.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 0, 0), box));
            nest.AppendEntity(new DxfCircle(new GeoPoint3(5, 5, 0), new GeoVector3(0, 0, 1), 3.0));
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 100, 0), new GeoPoint3(50, 100, 0)));
            db.ModelSpace.AppendEntity(
                new DxfLine(new GeoPoint3(0, 110, 0), new GeoPoint3(50, 110, 0)) { Layer = "Steel" }
            );
            db.ModelSpace.AppendEntity(
                new DxfLine(new GeoPoint3(0, 120, 0), new GeoPoint3(50, 120, 0)) { Layer = "NEWL" }
            );
            db.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 0, 0), box));
            db.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(100, 0, 0), box) { Layer = "Steel" });
            db.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(200, 0, 0), nest));

            // The record of NEWL is taken out of the text: the entities that name it were drawn as a layer with no record.
            return Regex.Replace(
                db.ToText(),
                "  0\nLAYER\n(?:(?!  0\n).*\n)*?  2\nNEWL\n(?:(?!  0\n).*\n)*",
                string.Empty
            );
        }

        private static CadSpace Layout(CadDocument document) => document.Spaces.First(s => !s.IsModel);

        private static CadDocument Open()
        {
            CadDocument document = CadDocument.From(DxfDatabase.Parse(PlanText()), "sp02.dxf");
            Assert.False(document.Database.LayerTable.Has("NEWL"));
            CadLayouts.Add(document, "Sheet", "A4", true);
            Layout(document)
                .Block.AppendEntity(
                    new DxfBlockReference(new GeoPoint3(30, 30, 0), document.Database.BlockTable["BOX"])
                );
            document.Regen();

            foreach (CadSpace space in document.Spaces)
            {
                document.GetDisplay(space);
                document.GetPickIndex(space);
            }

            return document;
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

        /// <summary>Every space of the patched drawing as a regeneration of the whole one draws it: the runs, every item and the pick order.</summary>
        private static void AssertAsRegen(CadDocument patched, CadDocument whole, string step)
        {
            whole.Regen();

            foreach (CadSpace space in patched.Spaces)
            {
                CadSpace other = whole.Spaces.First(s => s.Name == space.Name);
                DisplayList2 expected = whole.GetDisplay(other);
                DisplayList2 got = patched.GetDisplay(space);
                Assert.Equal(Handles(expected), Handles(got));
                List<string> want = DisplayPatchTests.Describe(expected);
                List<string> have = DisplayPatchTests.Describe(got);
                Assert.True(
                    want.Count == have.Count,
                    step + ": " + space.Name + " has " + have.Count + " items, not " + want.Count
                );

                for (int i = 0; i < want.Count; i++)
                {
                    if (!string.Equals(want[i], have[i], StringComparison.Ordinal))
                    {
                        Assert.Fail(
                            step
                                + ": "
                                + space.Name
                                + " item "
                                + i
                                + "\n  patched "
                                + have[i]
                                + "\n  regen   "
                                + want[i]
                        );
                    }
                }

                foreach (
                    double[] point in new[]
                    {
                        new[] { 5.0, 0.0 },
                        new[] { 105.0, 5.0 },
                        new[] { 25.0, 100.0 },
                        new[] { 35.0, 30.0 },
                    }
                )
                {
                    Assert.Equal(
                        whole.GetPickIndex(other).Pick(point[0], point[1], 3.0),
                        patched.GetPickIndex(space).Pick(point[0], point[1], 3.0)
                    );
                }
            }
        }

        private static void Edits(params string[] forms)
        {
            CadDocument patched = Open();
            CadDocument whole = Open();
            CadCommandSession a = Session(patched);
            CadCommandSession b = Session(whole);

            foreach (string form in forms)
            {
                string first = Value(a, form);
                string second = Value(b, form);
                Assert.Equal(second, first);
                AssertAsRegen(patched, whole, form);
            }
        }

        private const string BoxFirst = "(setq e (entnext (tblobjname \"BLOCK\" \"BOX\")))";

        [Fact]
        public void EntmodOfTheColourOfALineOfABlock_DrawsTheReferencesAsARegenerationDoes()
        {
            Edits(BoxFirst, "(if (entmod (list (cons -1 e) '(62 . 1))) T)", "(cdr (assoc 62 (entget e)))");
        }

        [Fact]
        public void EntmodOfTheLayerOfALineOfABlock_ToAnotherLayer_DrawsTheReferencesAsARegenerationDoes()
        {
            Edits(BoxFirst, "(if (entmod (list (cons -1 e) '(8 . \"Steel\"))) T)");
        }

        [Fact]
        public void EntmodOfALineOfABlock_ToALayerNotThere_MakesTheLayerAndDrawsAsARegenerationDoes()
        {
            // NEWL has no record, and lines of model space and of BOX are on it: they are drawn as the new layer says.
            Edits(
                BoxFirst,
                "(if (entmod (list (cons -1 e) '(8 . \"NEWL\") '(62 . 2))) T)",
                "(tblsearch \"LAYER\" \"NEWL\")"
            );
        }

        [Fact]
        public void EntmodOfALineOfABlockPlacedByAnotherBlock_DrawsTheOuterReferenceAsARegenerationDoes()
        {
            Edits(
                BoxFirst,
                "(if (entmod (list (cons -1 e) '(62 . 5))) T)",
                "(setq c (entnext (entnext (tblobjname \"BLOCK\" \"NEST\"))))",
                "(if (entmod (list (cons -1 c) '(62 . 6) '(40 . 9.0))) T)"
            );
        }

        [Fact]
        public void EntmodOfALayersColourFlagsAndLinetype_DrawsTheEntitiesOnItAsARegenerationDoes()
        {
            Edits(
                "(setq d (entget (tblobjname \"LAYER\" \"Steel\")))",
                "(if (entmod (subst (cons 62 1) (assoc 62 d) d)) T)",
                "(setq d (entget (tblobjname \"LAYER\" \"Steel\")))",
                "(if (entmod (subst (cons 70 1) (assoc 70 d) d)) T)",
                "(setq d (entget (tblobjname \"LAYER\" \"Steel\")))",
                "(if (entmod (subst (cons 70 0) (assoc 70 d) d)) T)",
                "(setq d (entget (tblobjname \"LAYER\" \"Steel\")))",
                "(if (entmod (subst (cons 370 50) (assoc 370 d) (subst (cons 62 -5) (assoc 62 d) d))) T)"
            );
        }

        [Fact]
        public void EntmodThatRenamesALayer_DrawsAsARegenerationDoes()
        {
            Edits(
                "(setq d (entget (tblobjname \"LAYER\" \"Steel\")))",
                "(if (entmod (subst (cons 2 \"Iron\") (assoc 2 d) d)) T)",
                "(cdr (assoc 2 (tblsearch \"LAYER\" \"Iron\")))",
                "(tblsearch \"LAYER\" \"Steel\")"
            );
        }

        [Fact]
        public void EntmakeOfALayer_DrawsAsARegenerationDoes_AlsoOfOneAnEntityAlreadyNamed()
        {
            Edits(
                "(if (entmake '((0 . \"LAYER\") (100 . \"AcDbSymbolTableRecord\") (100 . \"AcDbLayerTableRecord\") (2 . \"Fresh\") (70 . 0) (62 . 1) (6 . \"Continuous\"))) T)",
                "(if (entmake '((0 . \"LAYER\") (100 . \"AcDbSymbolTableRecord\") (100 . \"AcDbLayerTableRecord\") (2 . \"NEWL\") (70 . 0) (62 . 4) (6 . \"Continuous\"))) T)"
            );
        }

        [Fact]
        public void AddLineIntoABlockDefinition_DrawsTheReferencesAsARegenerationDoes()
        {
            Edits(
                "(progn (vl-load-com) (setq doc (vla-get-ActiveDocument (vlax-get-acad-object))) (setq blk (vla-Item (vla-get-Blocks doc) \"BOX\")) t)",
                "(progn (vla-AddLine blk (vlax-3d-point 0 0 0) (vlax-3d-point 20 20 0)) t)",
                "(progn (vla-AddCircle blk (vlax-3d-point 5 5 0) 2.0) t)"
            );
        }

        /// <summary>How many items of the list of model space after an edit are the very objects the list held before it.</summary>
        private static int KeptItems(CadDocument document, Action<CadCommandSession> edit)
        {
            DisplayList2 before = document.GetDisplay(document.ModelSpace);
            var kept = new HashSet<DisplayItem2>(before.Items);
            edit(Session(document));
            return document.GetDisplay(document.ModelSpace).Items.Count(kept.Contains);
        }

        [Fact]
        public void EntmodOfALineOfABlock_KeepsTheItemsOfTheLinesOfModelSpace_AndDrawsAgainOnlyTheReferences()
        {
            int kept = KeptItems(Open(), s =>
            {
                Value(s, BoxFirst);
                Value(s, "(entmod (list (cons -1 e) '(62 . 1)))");
            });

            // The three lines of model space, as one item each: the references to BOX and NEST (and what they draw) are drawn again.
            Assert.True(kept >= 3, kept + " items kept");
        }

        [Fact]
        public void EntmodOfALayersColour_KeepsTheItemsOfTheEntitiesOnTheOtherLayers()
        {
            int kept = KeptItems(Open(), s =>
            {
                Value(s, "(setq d (entget (tblobjname \"LAYER\" \"Steel\")))");
                Value(s, "(entmod (subst (cons 62 1) (assoc 62 d) d))");
            });

            // The line on layer 0 and the one on NEWL, and the references on layer 0 and what they draw.
            Assert.True(kept >= 2, kept + " items kept");
        }
    }
}

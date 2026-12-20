using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Remote.UnitTest
{
    /// <summary>
    /// A program that adds an object on a layer the drawing lacks, or the styles, linetypes and blocks of a small drawing of its
    /// own, wrote a plain change of a table for each new name, which dropped every display list and the index of handles at the
    /// next frame. A layer, a block, and a text style or linetype no drawn object names are now told as such, which draws
    /// nothing again of what was drawn: the drawing is as a regeneration draws it, in every space, after the commit, its undo
    /// and its redo.
    /// </summary>
    public class Sp14RemoteNewNamesDisplayTests
    {
        /// <summary>A drawing with a layer Steel, a text style NOTE, a block BOX and, in model space and on the layout, a line, a text and a reference.</summary>
        private static CadDocument Drawing()
        {
            var db = new DxfDatabase("AC1027");
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "Steel", ColorIndex = 1 });
            db.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = "NOTE", FileName = "romans.shx" });
            var box = new DxfBlockTableRecord { Name = "BOX", Origin = new GeoPoint3(0, 0, 0) };
            db.BlockTable.Add(box);
            box.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)));

            foreach (DxfBlockTableRecord space in new[] { db.ModelSpace, db.PaperSpace })
            {
                space.AppendEntity(
                    new DxfLine(new GeoPoint3(0, 100, 0), new GeoPoint3(50, 100, 0)) { Layer = "Steel" }
                );
                var text = new DxfDBText
                {
                    TextString = "Plate",
                    Position = new GeoPoint3(0, 120, 0),
                    Height = 4.0,
                };
                text.TextStyleName = "NOTE";
                space.AppendEntity(text);
                space.AppendEntity(new DxfBlockReference(new GeoPoint3(60, 0, 0), box));
            }

            return CadDocument.From(db, "sp14.dxf");
        }

        private static (Harness harness, CadDocument document, CadRemoteDocument remote) Start(
            CadDocument document = null
        )
        {
            var harness = new Harness();
            var host = new TestHost();
            document = document ?? Drawing();
            host.Add(document);
            harness.Serve(host);
            return (harness, document, harness.Connect().Documents.Single());
        }

        internal static void Draw(CadDocument document)
        {
            foreach (CadSpace space in document.Spaces)
            {
                document.GetDisplay(space);
                document.GetPickIndex(space);
            }
        }

        internal static string Describe(object value, int depth = 0)
        {
            switch (value)
            {
                case null:
                    return "null";
                case string text:
                    return "\"" + text + "\"";
                case double number:
                    return number.ToString("R", CultureInfo.InvariantCulture);
                case IFormattable formattable when value.GetType().IsPrimitive || value is Enum:
                    return formattable.ToString(null, CultureInfo.InvariantCulture);
                case DisplayList2 model:
                    return "list of " + model.Count;
                case IEnumerable items:
                    return "(" + string.Join(", ", items.Cast<object>().Select(o => Describe(o, depth + 1))) + ")";
            }

            if (depth > 5)
            {
                return "...";
            }

            IEnumerable<string> fields = value
                .GetType()
                .GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Where(p => p.GetIndexParameters().Length == 0)
                .OrderBy(p => p.Name, StringComparer.Ordinal)
                .Select(p => p.Name + " " + Describe(p.GetValue(value), depth + 1));
            return value.GetType().Name + " {" + string.Join("; ", fields) + "}";
        }

        /// <summary>Each space as it is drawn now, item by item.</summary>
        internal static List<string> Snapshot(CadDocument document) =>
            document
                .Spaces.Select(s =>
                    s.Name
                    + ": "
                    + string.Join("\n", document.GetDisplay(s).Items.Select(i => Describe(i)))
                    + "\n"
                    + Describe(document.GetDisplay(s).Bounds)
                )
                .ToList();

        /// <summary>Asserts the drawing is drawn as a regeneration draws it: the lists it holds are described, the drawing is regenerated, and they are described again.</summary>
        internal static void AssertAsRegen(CadDocument document, string step)
        {
            List<string> patched = Snapshot(document);
            document.Regen();
            List<string> whole = Snapshot(document);
            Assert.Equal(whole.Count, patched.Count);

            for (int i = 0; i < whole.Count; i++)
            {
                Assert.True(string.Equals(whole[i], patched[i], StringComparison.Ordinal), step + ": " + i);
            }
        }

        private static void AssertUndoAndRedoAsRegen(CadDocument document, string step)
        {
            AssertAsRegen(document, step);
            Assert.True(document.Undo());
            Draw(document);
            AssertAsRegen(document, step + ", undone");
            Assert.True(document.Redo());
            Draw(document);
            AssertAsRegen(document, step + ", redone");
        }

        [Fact]
        public void AnObjectOnALayerTheDrawingLacks_KeepsWhatWasDrawn_AndDrawsAsARegenerationDraws()
        {
            var (harness, document, remote) = Start();
            using (harness)
            {
                Draw(document);
                DisplayList2 before = document.GetDisplay(document.ModelSpace);
                DisplayItem2 first = before.Items[0];
                DisplayItem2 last = before.Items[before.Items.Count - 1];

                remote.Insert(new DxfLine(new GeoPoint3(0, 5, 0), new GeoPoint3(50, 5, 0)) { Layer = "Fresh" });
                remote.Insert(new DxfLine(new GeoPoint3(0, 9, 0), new GeoPoint3(50, 9, 0)) { Layer = "Steel" });
                remote.CommitChanges();

                Assert.True(document.Database.LayerTable.Has("Fresh"));
                CadEditRecord made = Assert.Single(document.NextUndo.Records, r =>
                    r.Kind == CadEditRecordKind.TableChanged && r.NewValue == "Fresh"
                );
                Assert.True(made.AddsLayer);
                DisplayList2 after = document.GetDisplay(document.ModelSpace);
                Assert.Contains(after.Items, i => ReferenceEquals(i, first));
                Assert.Contains(after.Items, i => ReferenceEquals(i, last));
                Assert.Contains(after.Items, i => i.Layer == "Fresh");
                Draw(document);
                AssertUndoAndRedoAsRegen(document, "An object on a new layer");
            }
        }

        [Fact]
        public void TheStylesLinetypesAndBlocksOfASmallDrawing_KeepTheDisplayLists_AndDrawAsARegenerationDraws()
        {
            var (harness, document, remote) = Start();
            using (harness)
            {
                Draw(document);
                DisplayList2[] before = document.Spaces.Select(document.GetDisplay).ToArray();
                var records = new DxfDatabase("AC1027");
                records.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = "FRESH", FileName = "romans.shx" });
                var dashed = new DxfLinetypeTableRecord { Name = "ZIGZAG", NumDashes = 2 };
                dashed.SetDashLengthAt(0, 12.0);
                dashed.SetDashLengthAt(1, -6.0);
                records.LinetypeTable.Add(dashed);
                var bolt = new DxfBlockTableRecord { Name = "BOLT", Origin = new GeoPoint3(0, 0, 0) };
                records.BlockTable.Add(bolt);
                bolt.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)));

                remote.AddRecords(records);
                remote.CommitChanges();

                Assert.True(document.Database.TextStyleTable.Has("FRESH"));
                Assert.True(document.Database.LinetypeTable.Has("ZIGZAG"));
                Assert.True(document.Database.BlockTable.Has("BOLT"));
                DisplayList2[] after = document.Spaces.Select(document.GetDisplay).ToArray();

                for (int i = 0; i < before.Length; i++)
                {
                    Assert.Same(before[i], after[i]);
                }

                CadUndoStep step = document.NextUndo;
                Assert.True(
                    step.Records.Single(r =>
                        r.Kind == CadEditRecordKind.TableChanged && r.NewValue == "FRESH"
                    ).ForgetsNames
                );
                Assert.True(
                    step.Records.Single(r =>
                        r.Kind == CadEditRecordKind.TableChanged && r.NewValue == "ZIGZAG"
                    ).ForgetsNames
                );
                Assert.True(
                    step.Records.Single(r => r.Kind == CadEditRecordKind.TableChanged && r.NewValue == "BOLT").AddsBlock
                );

                AssertUndoAndRedoAsRegen(document, "New styles, linetypes and blocks");
            }
        }

        [Fact]
        public void ATextStyleATextNamedBeforeThereWasOne_IsDrawnInItAfterTheCommit_AsARegenerationDraws()
        {
            // The record of the style is taken out of the text of the drawing: the text that names it was drawn in the default.
            var db = new DxfDatabase("AC1027");
            db.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = "LATER", FileName = "romans.shx" });
            var ghost = new DxfDBText
            {
                TextString = "Ghost words",
                Position = new GeoPoint3(0, 200, 0),
                Height = 4.0,
            };
            ghost.TextStyleName = "LATER";
            db.ModelSpace.AppendEntity(ghost);
            string written = Regex.Replace(
                db.ToText(),
                "  0\nSTYLE\n(?:(?!  0\n).*\n)*?  2\nLATER\n(?:(?!  0\n).*\n)*",
                string.Empty
            );
            CadDocument source = CadDocument.From(DxfDatabase.Parse(written), "ghost.dxf");
            Assert.False(source.Database.TextStyleTable.Has("LATER"));
            var (harness, document, remote) = Start(source);
            using (harness)
            {
                Draw(document);

                var records = new DxfDatabase("AC1027");
                records.TextStyleTable.Add(
                    new DxfTextStyleTableRecord
                    {
                        Name = "LATER",
                        FileName = "romans.shx",
                        XScale = 0.5,
                    }
                );
                remote.AddRecords(records);
                remote.CommitChanges();

                AssertUndoAndRedoAsRegen(document, "A text style a text named before");
            }
        }

        /// <summary>A drawing as <see cref="Drawing"/> is, with a line on the layer <paramref name="layer"/> and one in the linetype <paramref name="linetype"/>, whose records the drawing has not: they were drawn as the defaults.</summary>
        private static CadDocument WithGhosts(string layer, string linetype)
        {
            var db = new DxfDatabase("AC1027");
            CadLinetypes.Add(db, CadLinetypeFile.ParsePattern(linetype, "Zig", "A,10,-5"));
            db.LayerTable.Add(new DxfLayerTableRecord { Name = layer, ColorIndex = 1 });
            db.ModelSpace.AppendEntity(
                new DxfLine(new GeoPoint3(0, 100, 0), new GeoPoint3(50, 100, 0)) { Layer = layer }
            );
            db.ModelSpace.AppendEntity(
                new DxfLine(new GeoPoint3(0, 110, 0), new GeoPoint3(50, 110, 0)) { Linetype = linetype }
            );
            string written = db.ToText();

            foreach (
                string record in new[]
                {
                    "LAYER\n(?:(?!  0\n).*\n)*?  2\n" + layer,
                    "LTYPE\n(?:(?!  0\n).*\n)*?  2\n" + linetype,
                }
            )
            {
                written = Regex.Replace(written, "  0\n" + record + "\n(?:(?!  0\n).*\n)*", string.Empty);
            }

            CadDocument source = CadDocument.From(DxfDatabase.Parse(written), "ghosts.dxf");
            Assert.False(source.Database.LayerTable.Has(layer));
            Assert.False(source.Database.LinetypeTable.Has(linetype));
            return source;
        }

        [Fact]
        public void ABlockWhoseObjectsAreOnALayerAnObjectDrawnNamedBefore_DrawsThatObjectOnIt_AsARegenerationDraws()
        {
            var (harness, document, remote) = Start(WithGhosts("GHOST", "ZIG"));
            using (harness)
            {
                Draw(document);
                var records = new DxfDatabase("AC1027");
                records.LayerTable.Add(new DxfLayerTableRecord { Name = "GHOST", ColorIndex = 1 });
                var bolt = new DxfBlockTableRecord { Name = "BOLT", Origin = new GeoPoint3(0, 0, 0) };
                records.BlockTable.Add(bolt);
                bolt.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)) { Layer = "GHOST" });

                remote.AddRecords(records);
                remote.CommitChanges();

                Assert.True(document.Database.LayerTable.Has("GHOST"));
                AssertUndoAndRedoAsRegen(document, "A block on a layer named before");
            }
        }

        // A guard: the same commit drew as a regeneration draws it before the names a copy brings were taken, too.
        [Fact]
        public void AnObjectOnANewLayerInALinetypeAnObjectDrawnNamedBefore_DrawsBothInIt_AsARegenerationDraws()
        {
            var (harness, document, remote) = Start(WithGhosts("GHOST", "ZIG"));
            using (harness)
            {
                Draw(document);
                var records = new DxfDatabase("AC1027");
                CadLinetypes.Add(records, CadLinetypeFile.ParsePattern("ZIG", "Zig", "A,10,-5"));
                remote.AddRecords(records);
                remote.Insert(
                    new DxfLine(new GeoPoint3(0, 5, 0), new GeoPoint3(50, 5, 0)) { Layer = "Fresh", Linetype = "ZIG" }
                );
                remote.CommitChanges();

                Assert.True(document.Database.LayerTable.Has("Fresh"));
                AssertUndoAndRedoAsRegen(document, "An object on a new layer in a linetype named before");
            }
        }

        [Fact]
        public void AnObjectWhoseBlockBringsALayerAndALinetypeAnObjectDrawnNamedBefore_DrawsThemAsARegenerationDraws()
        {
            var (harness, document, remote) = Start(WithGhosts("GHOST", "ZIG"));
            using (harness)
            {
                Draw(document);
                var scratch = new DxfDatabase("AC1027");
                CadLinetypes.Add(scratch, CadLinetypeFile.ParsePattern("ZIG", "Zig", "A,10,-5"));
                scratch.LayerTable.Add(new DxfLayerTableRecord { Name = "GHOST", ColorIndex = 1 });
                var bolt = new DxfBlockTableRecord { Name = "BOLT", Origin = new GeoPoint3(0, 0, 0) };
                scratch.BlockTable.Add(bolt);
                bolt.AppendEntity(
                    new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)) { Layer = "GHOST", Linetype = "ZIG" }
                );

                remote.Insert(new DxfBlockReference(new GeoPoint3(100, 50, 0), bolt));
                remote.CommitChanges();

                Assert.True(document.Database.LayerTable.Has("GHOST"));
                Assert.True(document.Database.LinetypeTable.Has("ZIG"));
                AssertUndoAndRedoAsRegen(document, "An insert that brings a layer and a linetype named before");
            }
        }
    }
}

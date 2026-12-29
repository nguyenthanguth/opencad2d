using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.LayerManager;
using OpenCAD2D.Runtime;
using Xunit;
using Exception = OpenCAD2D.Runtime.Exception;
using Path = System.IO.Path;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>Layer filters as AutoCAD 2021 answers them (m31's probes q1 and s1).</summary>
    [Collection(DrawingCollection.Name)]
    public sealed class LayerFilterTests : Drawings
    {
        private static void Refused(ErrorStatus status, Action act) =>
            Assert.Equal(status, Assert.Throws<Exception>(act).ErrorStatus);

        private static ObjectId Layer(Database db, string name, short color = 7)
        {
            using Transaction tr = db.TransactionManager.StartTransaction();
            var table = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForWrite);
            var made = new LayerTableRecord
            {
                Name = name,
                Color = Colors.Color.FromColorIndex(Colors.ColorMethod.ByAci, color),
            };
            ObjectId id = table.Add(made);
            tr.AddNewlyCreatedDBObject(made, true);
            tr.Commit();
            return id;
        }

        private static List<string> Passing(Database db, LayerFilter filter)
        {
            using Transaction tr = db.TransactionManager.StartTransaction();
            var table = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
            return table
                .Cast<ObjectId>()
                .Select(id => (LayerTableRecord)tr.GetObject(id, OpenMode.ForRead))
                .Where(filter.Filter)
                .Select(r => r.Name)
                .OrderBy(n => n, StringComparer.Ordinal)
                .ToList();
        }

        private static string[] Names(LayerFilterCollection filters) =>
            filters.Cast<LayerFilter>().Select(f => f.Name).ToArray();

        // Steel (a property filter, red nested in it) and Notes (a group of two layers).
        private static void SetTwo(Database db, ObjectId a, ObjectId b)
        {
            LayerFilterTree tree = db.LayerFilters;
            var steel = new LayerFilter { Name = "Steel", FilterExpression = "NAME==\"S*\"" };
            var red = new LayerFilter { Name = "Red", FilterExpression = "COLOR==\"1\"" };
            steel.NestedFilters.Add(red);
            var notes = new LayerGroup { Name = "Notes" };
            notes.LayerIds.Add(a);
            notes.LayerIds.Add(b);
            tree.Root.NestedFilters.Add(steel);
            tree.Root.NestedFilters.Add(notes);
            db.LayerFilters = new LayerFilterTree(tree.Root, red);
        }

        private static List<string> Records(DxfDBDictionary level, string indent = "")
        {
            var lines = new List<string>();

            foreach (DxfDBDictionaryEntry entry in level.OrderBy(e => e.Key, StringComparer.OrdinalIgnoreCase))
            {
                var record = (DxfXrecord)entry.Value;
                lines.Add(
                    indent
                        + entry.Key
                        + " "
                        + string.Join(
                            " ",
                            record.Data.Select(g => "(" + g.TypeCode + " " + (g.TypeCode == 330 ? "id" : g.Value) + ")")
                        )
                );

                if (record.ExtensionDictionary?.GetAt("ACLYDICTIONARY") is DxfDBDictionary nested)
                {
                    lines.AddRange(Records(nested, indent + "  "));
                }
            }

            return lines;
        }

        private static DxfDBDictionary Kept(DxfDatabase database) =>
            (DxfDBDictionary)database.LayerTable.ExtensionDictionary.GetAt("ACLYDICTIONARY");

        [Fact]
        public void ANewDrawingHasAllAndTheThreeAutoCadMakes()
        {
            LayerFilterTree tree = Db.LayerFilters;

            Assert.Equal("All", tree.Root.Name);
            Assert.Null(tree.Current);
            Assert.Null(tree.Root.Parent);
            Assert.False(tree.Root.AllowDelete);
            Assert.False(tree.Root.AllowRename);
            Assert.True(tree.Root.AllowNested);
            Assert.True(tree.Root.DynamicallyGenerated);
            Assert.Equal(
                new[] { "All Used Layers", "Unreconciled New Layers", "Viewport Overrides" },
                Names(tree.Root.NestedFilters)
            );
            Assert.Equal("USED == \"TRUE\"", tree.Root.NestedFilters[0].FilterExpression);
            Assert.All(tree.Root.NestedFilters.Cast<LayerFilter>(), f => Assert.False(f.AllowNested));
            Assert.Equal((3, 4), (tree.Root.DisplayImages.ImageIndex, tree.Root.DisplayImages.SelectedImageIndex));
            Assert.Equal(46, tree.Root.NestedFilters[1].DisplayImages.ImageIndex);
            Assert.Equal(27, new LayerGroup().DisplayImages.ImageIndex);
        }

        [Fact]
        public void ATreeIsACopyUntilItIsSet_AndIsWrittenAsAutoCadWritesIt()
        {
            ObjectId a = Layer(Db, "A-WALL", 1);
            ObjectId s = Layer(Db, "S-BEAM", 1);
            Db.LayerFilters.Root.NestedFilters.Add(new LayerFilter { Name = "lost" });
            Assert.Equal(3, Db.LayerFilters.Root.NestedFilters.Count);

            SetTwo(Db, a, s);

            Assert.Equal(
                new[]
                {
                    "*A1 (1 AcLyLayerFilter) (90 1) (300 Steel) (301 NAME==\"S*\")",
                    "  *A1 (290 1) (1 AcLyLayerFilter) (90 1) (300 Red) (301 COLOR==\"1\")",
                    "*A2 (1 AcLyLayerGroup) (90 1) (300 Notes) (330 id) (330 id)",
                },
                Records(Kept(Document.Database))
            );
            LayerFilterTree read = Db.LayerFilters;
            Assert.Equal("Red", read.Current.Name);
            Assert.Equal("Steel", read.Current.Parent.Name);
            var notes = (LayerGroup)read.Root.NestedFilters[1];
            Assert.Equal(new[] { a, s }, notes.LayerIds.Cast<ObjectId>());
            Assert.True(notes.IsIdFilter);
        }

        [Fact]
        public void ManyFiltersKeepTheOrderOfTheirKeys_AsAutoCadReadsThem()
        {
            LayerFilterTree tree = Db.LayerFilters;

            for (int i = 1; i <= 11; i++)
            {
                tree.Root.NestedFilters.Add(new LayerFilter { Name = "f" + i });
            }

            tree.Root.NestedFilters.Add(new LayerFilter { Name = "F1" });
            tree.Root.NestedFilters.Add(new LayerFilter());
            Db.LayerFilters = tree;

            // *A1, *A10, *A11, *A12, *A13, *A2 ...: a name taken twice and an empty one are both kept.
            Assert.Equal(
                new[] { "f1", "f10", "f11", "F1", "", "f2", "f3" },
                Names(Db.LayerFilters.Root.NestedFilters).Take(7)
            );
        }

        [Fact]
        public void TheExpressionsAutoCadRefuses_AreRefused_AndTheOthersKeptAsWritten()
        {
            var filter = new LayerFilter();

            foreach (
                string bad in new[]
                {
                    "",
                    "   ",
                    "NAME=\"x\"",
                    "NAME==\"A*",
                    "NAME==",
                    "==\"a\"",
                    "(NAME==\"A*\"",
                    "NAME==\"A*\")",
                    "NAME ~= \"A*\"",
                }
            )
            {
                Refused(ErrorStatus.InvalidInput, () => filter.FilterExpression = bad);
            }

            foreach (
                string taken in new[]
                {
                    "name == \"a*\" and off==\"false\"",
                    "NAME==x",
                    "garbage",
                    "NAME==\"A*\" AND",
                    "((NAME==\"A*\"))",
                    "NAME==\"\"",
                    "FOO==\"1\"",
                }
            )
            {
                filter.FilterExpression = taken;
                Assert.Equal(taken, filter.FilterExpression);
            }

            filter.FilterExpression = null;
            Assert.Equal("", filter.FilterExpression);
            Assert.Throws<ArgumentNullException>(() => filter.GetFilterExpressionTree());
            Refused(ErrorStatus.NotApplicable, () => new LayerGroup().FilterExpression = "NAME==\"A\"");
            Assert.Throws<NullReferenceException>(() => new LayerGroup().GetFilterExpressionTree());
        }

        [Fact]
        public void TheTreeOfAnExpression_IsItsAlternatives()
        {
            var filter = new LayerFilter { FilterExpression = "(name==\"A*\" OR NAME==\"S*\") AND COLOR!=\"1\"" };

            Assert.Equal(
                new[] { "name|A* COLOR|~1", "NAME|S* COLOR|~1" },
                filter
                    .GetFilterExpressionTree()
                    .Select(and =>
                        string.Join(" ", and.GetRelationalExpressions().Select(r => r.Variable + "|" + r.Constant))
                    )
            );
            filter.FilterExpression = "garbage";
            Assert.Empty(filter.GetFilterExpressionTree());
        }

        [Fact]
        public void ALayerPassesAFilterAndEveryFilterAboveIt()
        {
            ObjectId a = Layer(Db, "A-WALL", 1);
            ObjectId s = Layer(Db, "S-BEAM", 1);
            Layer(Db, "S-COL", 30);
            SetTwo(Db, a, s);
            LayerFilter root = Db.LayerFilters.Root;
            LayerFilter steel = root.NestedFilters[0];

            Assert.Equal(new[] { "S-BEAM", "S-COL" }, Passing(Db, steel));
            Assert.Equal(new[] { "S-BEAM" }, Passing(Db, steel.NestedFilters[0]));
            Assert.Equal(new[] { "A-WALL", "S-BEAM" }, Passing(Db, root.NestedFilters[1]));
            Assert.Equal(4, Passing(Db, root).Count);
            Assert.True(steel.Filter(new LayerTableRecord { Name = "S-NEW" }));
            Assert.True(new LayerFilter().Filter(new LayerTableRecord { Name = "S-NEW" }));
            Assert.Throws<NullReferenceException>(() => steel.Filter(null));
        }

        [Fact]
        public void TheCollectionsRefuseWhatAutoCadRefuses()
        {
            LayerFilterTree tree = Db.LayerFilters;
            LayerFilterCollection top = tree.Root.NestedFilters;
            LayerFilter made = top[0];
            var mine = new LayerFilter { Name = "mine" };
            top.Add(mine);

            Assert.Throws<ArgumentException>(() => top.Add(mine));
            Assert.Throws<ArgumentException>(() => mine.NestedFilters.Add(mine));
            Assert.Throws<ArgumentException>(() => top.Remove(new LayerFilter { Name = "mine" }));
            Assert.Throws<NullReferenceException>(() => top.Add(null));
            Refused(ErrorStatus.NotApplicable, () => top.Remove(made));
            Refused(ErrorStatus.NotApplicable, () => made.Name = "x");
            Refused(ErrorStatus.NotApplicable, () => made.NestedFilters.Add(new LayerFilter()));
            Refused(ErrorStatus.InvalidInput, () => mine.Name = null);
            Refused(ErrorStatus.InvalidIndex, () => _ = top[99]);

            // Clear takes out from the last on and stops at the first that AutoCAD makes.
            Refused(ErrorStatus.NotApplicable, top.Clear);
            Assert.Equal(3, top.Count);
            Assert.Null(mine.Parent);

            var group = new LayerGroup();
            group.LayerIds.Add(Db.LayerZero);
            group.LayerIds.Add(Db.LayerZero);
            group.LayerIds.Add(ObjectId.Null);
            Assert.Equal(2, group.LayerIds.Count);
            group.LayerIds.Remove(ObjectId.Null);
            Refused(ErrorStatus.InvalidInput, () => group.LayerIds.Remove(ObjectId.Null));
        }

        [Fact]
        public void CompareTo_ReadsTheClassAndTheExpressionOrTheLayers()
        {
            var one = new LayerFilter { Name = "n", FilterExpression = "NAME==\"S*\"" };
            Assert.True(one.CompareTo(new LayerFilter { Name = "m", FilterExpression = "NAME==\"S*\"" }));
            Assert.False(one.CompareTo(new LayerFilter { Name = "n", FilterExpression = "NAME==\"s*\"" }));
            Assert.False(one.CompareTo(null));

            ObjectId a = Layer(Db, "A");
            var group = new LayerGroup();
            group.LayerIds.Add(a);
            group.LayerIds.Add(Db.LayerZero);
            var other = new LayerGroup();
            other.LayerIds.Add(Db.LayerZero);
            Assert.False(group.CompareTo(other));
            other.LayerIds.Add(a);
            Assert.True(group.CompareTo(other));
            Assert.False(group.CompareTo(one));
        }

        [Fact]
        public void FiltersAToolSetsAreTheAppsToo_AndAFilterOfTheAppIsReadByATool()
        {
            ObjectId a = Layer(Db, "A-WALL", 1);
            ObjectId s = Layer(Db, "S-BEAM", 1);
            SetTwo(Db, a, s);

            IReadOnlyList<CadLayerFilter> app = CadLayerFilters.Read(Document.Database);
            Assert.Equal(new[] { "Notes", "Steel" }, app.Select(f => f.Name));
            Assert.Equal(new[] { "A-WALL", "S-BEAM" }, app[0].LayerNames);
            Assert.Equal(new[] { "Steel", "Red" }, Document.LayerFilterPath);

            Assert.True(CadLayerFilters.AddProperty(Document, new[] { "Steel" }, "Off", "OFF==\"True\"").Succeeded);
            Assert.Equal(new[] { "Red", "Off" }, Names(Db.LayerFilters.Root.NestedFilters[0].NestedFilters));
        }

        [Fact]
        public void TheLayerManagerShowsASetTreeAtOnce_AndTakesItBackWithUndo()
        {
            using var manager = new OpenCAD2D.Wpf.LayerManagerViewModel(Document);
            string[] Shown() => manager.FilterTree[0].Children.Select(n => n.Name).Take(2).ToArray();

            LayerFilterTree tree = Db.LayerFilters;
            tree.Root.NestedFilters.Add(new LayerFilter { Name = "Mine", FilterExpression = "NAME==\"A*\"" });
            Db.LayerFilters = tree;
            Assert.Equal(new[] { "Mine", "All Used Layers" }, Shown());

            Document.Undo();
            Assert.Equal(new[] { "All Used Layers", "Unreconciled New Layers" }, Shown());
        }

        [Fact]
        public void TheFilterAToolMakesCurrent_IsTheOneTheLayerManagerShows_AndUndoTakesItBack()
        {
            using var manager = new OpenCAD2D.Wpf.LayerManagerViewModel(Document);
            Assert.Empty(Document.LayerFilterPath);

            LayerFilterTree tree = Db.LayerFilters;
            var mine = new LayerFilter { Name = "Mine", FilterExpression = "NAME==\"A*\"" };
            tree.Root.NestedFilters.Add(mine);
            Db.LayerFilters = new LayerFilterTree(tree.Root, mine);
            Assert.Equal(new[] { "Mine" }, Document.LayerFilterPath);

            tree = Db.LayerFilters;
            tree.Root.NestedFilters.Remove(tree.Root.NestedFilters[0]);
            Db.LayerFilters = new LayerFilterTree(tree.Root, null);
            Assert.Empty(Document.LayerFilterPath);

            Document.Undo();
            Assert.Equal(new[] { "Mine" }, Document.LayerFilterPath);
            Document.Undo();
            Assert.Empty(Document.LayerFilterPath);
        }

        [Fact]
        public void ARecordThatIsNoFilter_NestedInOne_StaysWhenTheTreeIsWrittenAgain()
        {
            LayerFilterTree tree = Db.LayerFilters;
            var outer = new LayerFilter { Name = "Outer" };
            outer.NestedFilters.Add(new LayerFilter { Name = "Inner" });
            tree.Root.NestedFilters.Add(outer);
            Db.LayerFilters = tree;
            var record = (DxfXrecord)Kept(Document.Database).GetAt("*A1");
            var nested = (DxfDBDictionary)record.ExtensionDictionary.GetAt("ACLYDICTIONARY");
            nested.SetAt(
                "MINE",
                new DxfXrecord { Data = new[] { new DxfTypedValue(1, "mine"), new DxfTypedValue(90, "7") } }
            );

            Db.LayerFilters = Db.LayerFilters;

            Assert.Equal(
                new[]
                {
                    "*A1 (1 AcLyLayerFilter) (90 1) (300 Outer)",
                    "  *A1 (1 AcLyLayerFilter) (90 1) (300 Inner)",
                    // AutoCAD 2021 gives it the next key.
                    "  *A2 (1 mine) (90 7)",
                },
                Records(Kept(Document.Database))
            );
        }

        [Fact]
        public void TheDefinitionOfAutoCad2004_IsTheOneAToolReadsWhereBothKeepTheName()
        {
            LayerFilterTree tree = Db.LayerFilters;
            tree.Root.NestedFilters.Add(new LayerFilter { Name = "Both", FilterExpression = "NAME==\"A*\"" });
            Db.LayerFilters = tree;
            DxfDBDictionary extension = Document.Database.LayerTable.ExtensionDictionary;
            extension.SetAt("ACAD_LAYERFILTERS", new DxfDBDictionary());
            ((DxfDBDictionary)extension.GetAt("ACAD_LAYERFILTERS")).SetAt(
                "Both",
                new DxfXrecord
                {
                    Data = new[] { "Both", "B*", "*", "*" }
                        .Select(t => new DxfTypedValue(1, t))
                        .Append(new DxfTypedValue(70, "0"))
                        .Concat(new[] { "*", "*" }.Select(t => new DxfTypedValue(1, t)))
                        .ToArray(),
                }
            );

            Assert.Equal("( NAME== \"B*\" )", Db.LayerFilters.Root.NestedFilters[0].FilterExpression);
        }

        [Fact]
        public void SettingATree_DropsTheRecordsOfAutoCad2004OfTheFilters()
        {
            DxfDatabase database = Document.Database;
            database.LayerTable.CreateExtensionDictionary();
            database.LayerTable.ExtensionDictionary.SetAt("ACAD_LAYERFILTERS", new DxfDBDictionary());
            var old = (DxfDBDictionary)database.LayerTable.ExtensionDictionary.GetAt("ACAD_LAYERFILTERS");
            var record = new DxfXrecord { Data = new[] { new DxfTypedValue(1, "Old") } };
            old.SetAt("Old", record);
            old.GetAt("Old").XData = new[] { new DxfTypedValue(1001, "ACAD"), new DxfTypedValue(1000, "NAME==\"O*\"") };
            LayerFilterTree tree = Db.LayerFilters;
            Assert.Equal("Old", tree.Root.NestedFilters[0].Name);

            tree.Root.NestedFilters.Remove(tree.Root.NestedFilters[0]);
            Db.LayerFilters = tree;

            Assert.Equal(3, Db.LayerFilters.Root.NestedFilters.Count);
            Assert.Empty(CadLayerFilters.Read(Document.Database));
        }

        [Fact]
        public void TheDefaultTreeIsRefused_AndAnotherRootGivesItsFilters()
        {
            Assert.Throws<NullReferenceException>(() => Db.LayerFilters = default);
            var root = new LayerFilter { Name = "r" };
            root.NestedFilters.Add(new LayerFilter { Name = "only" });
            Db.LayerFilters = new LayerFilterTree(root, new LayerFilter());

            Assert.Equal("only", Db.LayerFilters.Root.NestedFilters[0].Name);
            Assert.Null(Db.LayerFilters.Current);
        }

        [Fact]
        public void SetInACommand_IsOneStepUTakesBackAndRedoBrings()
        {
            Session.Registry.Add(new CadCommand("Q", c => CadCodeRun.Body(c, () => ToolRun.Run(() =>
                        {
                            foreach (string name in new[] { "one", "two" })
                            {
                                LayerFilterTree tree = Db.LayerFilters;
                                tree.Root.NestedFilters.Add(new LayerFilter { Name = name });
                                Db.LayerFilters = tree;
                            }
                        }))));
            Session.Feed("Q");
            Tool.AssertEnded(Session);
            Assert.Equal(2, CadLayerFilters.Read(Document.Database).Count);

            Session.Feed("U");
            Assert.Empty(CadLayerFilters.Read(Document.Database));
            Session.Feed("REDO");
            Assert.Equal(2, CadLayerFilters.Read(Document.Database).Count);
        }

        [Fact]
        public void AnAbortTakesASetTreeBack()
        {
            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                LayerFilterTree tree = Db.LayerFilters;
                tree.Root.NestedFilters.Add(new LayerFilter { Name = "one" });
                Db.LayerFilters = tree;
                Assert.Single(CadLayerFilters.Read(Document.Database));
                tr.Abort();
            }

            Assert.Empty(CadLayerFilters.Read(Document.Database));
        }

        [Fact]
        public void ADrawingInTheBackground_HasItsOwnTree()
        {
            using var other = new Database(true, true);
            ObjectId x = Layer(other, "X");
            LayerFilterTree tree = other.LayerFilters;
            var group = new LayerGroup { Name = "g" };
            group.LayerIds.Add(x);
            group.LayerIds.Add(Db.LayerZero);
            tree.Root.NestedFilters.Add(group);
            other.LayerFilters = tree;

            Assert.Equal(3, Db.LayerFilters.Root.NestedFilters.Count);
            var read = (LayerGroup)other.LayerFilters.Root.NestedFilters[0];

            // An id of another drawing is no layer of this one.
            Assert.Equal(new[] { x }, read.LayerIds.Cast<ObjectId>());
        }

        [Theory]
        [InlineData(DwgVersion.AC1024, false)]
        [InlineData(DwgVersion.AC1032, false)]
        [InlineData(DwgVersion.AC1024, true)]
        [InlineData(DwgVersion.AC1032, true)]
        public void TheTreeIsReadAgainFromADwgAndADxf(DwgVersion version, bool dxf)
        {
            ObjectId a = Layer(Db, "A-WALL", 1);
            ObjectId s = Layer(Db, "S-BEAM", 1);
            SetTwo(Db, a, s);
            string file = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + (dxf ? ".dxf" : ".dwg"));

            try
            {
                if (dxf)
                {
                    Db.DxfOut(file, 16, version);
                }
                else
                {
                    Db.SaveAs(file, version);
                }

                using var read = new Database(false, true);

                if (dxf)
                {
                    read.DxfIn(file, null);
                }
                else
                {
                    read.ReadDwgFile(file, FileShare.ReadWrite, true, null);
                }

                LayerFilterTree tree = read.LayerFilters;
                Assert.Equal("Red", tree.Current.Name);
                Assert.Equal(new[] { "S-BEAM" }, Passing(read, tree.Current));
                Assert.Equal(new[] { "A-WALL", "S-BEAM" }, Passing(read, tree.Root.NestedFilters[1]));
            }
            finally
            {
                File.Delete(file);
            }
        }

        [Fact]
        public void WithAnExternalReference_ThereAreTheFiltersOfXrefs()
        {
            string file = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".dwg");

            try
            {
                using (var source = new Database(true, true))
                {
                    Layer(source, "XL1");
                    source.SaveAs(file, DwgVersion.Current);
                }

                Db.AttachXref(file, "XR");
                LayerFilterCollection top = Db.LayerFilters.Root.NestedFilters;

                Assert.Equal(
                    new[]
                    {
                        "All Used Layers",
                        "Unreconciled New Layers",
                        "Viewport Overrides",
                        "Xref",
                        "All non-Xref Layers",
                        "Xref Overrides",
                    },
                    Names(top)
                );
                Assert.Equal(new[] { "XR" }, Names(top[3].NestedFilters));
                Assert.Equal(new[] { "XR|XL1" }, Passing(Db, top[3].NestedFilters[0]));
                Assert.Equal(new[] { "0" }, Passing(Db, top[4]));
                Assert.True(top[3].IsIdFilter);
            }
            finally
            {
                File.Delete(file);
            }
        }
    }
}

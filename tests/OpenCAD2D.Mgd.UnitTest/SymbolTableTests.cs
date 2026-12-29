using System;
using System.Collections.Generic;
using System.Linq;
using OpenCAD2D.Colors;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Geometry;
using OpenCAD2D.Runtime;
using Xunit;
using Exception = OpenCAD2D.Runtime.Exception;
using Path = System.IO.Path;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>Layers, linetypes, names and groups as AutoCAD 2021 answered them (m10's probes p1, p1b and p2).</summary>
    [Collection(DrawingCollection.Name)]
    public sealed class SymbolTableTests : Drawings
    {
        private static void Refused(ErrorStatus status, Action act) =>
            Assert.Equal(status, Assert.Throws<Exception>(act).ErrorStatus);

        private T Get<T>(Transaction tr, ObjectId id, OpenMode mode = OpenMode.ForWrite)
            where T : DBObject => (T)tr.GetObject(id, mode);

        private ObjectId AddLayer(Transaction tr, string name)
        {
            var table = Get<LayerTable>(tr, Db.LayerTableId);
            var layer = new LayerTableRecord { Name = name };
            ObjectId id = table.Add(layer);
            tr.AddNewlyCreatedDBObject(layer, true);
            return id;
        }

        private string[] Names(Transaction tr, IEnumerable<ObjectId> ids) =>
            ids.Select(id => ((SymbolTableRecord)tr.GetObject(id, OpenMode.ForRead, true)).Name).ToArray();

        private string[] Layers(Transaction tr, LayerTable table) => Names(tr, table.Cast<ObjectId>());

        [Fact]
        public void ANewLayer_IsWhiteContinuousPlottedAndOfTheDefaultWeight()
        {
            using Transaction tr = Db.TransactionManager.StartTransaction();
            var layer = Get<LayerTableRecord>(tr, AddLayer(tr, "A"));

            Assert.Equal((short)7, layer.Color.ColorIndex);
            Assert.False(layer.IsFrozen || layer.IsOff || layer.IsLocked || layer.IsHidden || layer.IsReconciled);
            Assert.True(layer.IsPlottable);
            Assert.Equal(LineWeight.ByLineWeightDefault, layer.LineWeight);
            Assert.Equal(Db.ContinuousLinetype, layer.LinetypeObjectId);
            Assert.Equal("Color_7", layer.PlotStyleName);
            Assert.False(layer.ViewportVisibilityDefault);
            Assert.False(layer.IsUsed);
            Assert.False(layer.HasOverrides);
        }

        [Theory]
        [InlineData("a|b")]
        [InlineData("a'b")]
        [InlineData("a.b c")]
        public void ANameAutoCADTakes_IsTaken(string name) =>
            Assert.Equal(name, new LayerTableRecord { Name = name }.Name);

        [Theory]
        [InlineData("")]
        [InlineData(" a ")]
        [InlineData("a*b")]
        [InlineData("*x")]
        [InlineData("|a")]
        [InlineData("a|")]
        [InlineData("a=b")]
        [InlineData("a\tb")]
        public void ANameAutoCADRefuses_IsInvalidInput(string name) =>
            Refused(ErrorStatus.InvalidInput, () => new LayerTableRecord { Name = name });

        [Fact]
        public void TheCurrentLayer_Layer0AndDefpoints_RefuseWhatAutoCADRefuses()
        {
            using Transaction tr = Db.TransactionManager.StartTransaction();
            ObjectId current = AddLayer(tr, "Cur");
            var defpoints = Get<LayerTableRecord>(tr, AddLayer(tr, "Defpoints"));
            var zero = Get<LayerTableRecord>(tr, Db.LayerZero);
            Db.Clayer = current;
            var layer = Get<LayerTableRecord>(tr, current);

            Refused(ErrorStatus.InvalidLayer, () => layer.IsFrozen = true);
            Refused(ErrorStatus.InvalidLayer, () => layer.IsFrozen = false);
            Refused(ErrorStatus.CannotBeErasedByCaller, () => layer.Erase());
            layer.IsOff = true;
            layer.IsLocked = true;
            zero.IsFrozen = true;
            Refused(ErrorStatus.InvalidInput, () => zero.Name = "nought");
            zero.Name = "0";
            Refused(ErrorStatus.CannotBeErasedByCaller, () => zero.Erase());
            Assert.False(defpoints.IsPlottable);
            Refused(ErrorStatus.InvalidInput, () => defpoints.IsPlottable = true);
            Refused(ErrorStatus.DuplicateRecordName, () => defpoints.Name = "cur");
            // AutoCAD 2021, each kind of record with no other of no name in the table (m10/review1 q1).
            Refused(ErrorStatus.InvalidInput, () => defpoints.Name = "");
            Refused(ErrorStatus.InvalidInput, () => defpoints.LineWeight = LineWeight.ByDIPs);
            Refused(ErrorStatus.PlotStyleInColorDependentMode, () => defpoints.PlotStyleName = "x");
        }

        [Fact]
        public void ALinetypeThatIsNone_ChangesNothing()
        {
            using Transaction tr = Db.TransactionManager.StartTransaction();
            var layer = Get<LayerTableRecord>(tr, AddLayer(tr, "Lt"));

            foreach (ObjectId id in new[] { Db.ByLayerLinetype, Db.ByBlockLinetype, ObjectId.Null, Db.LayerZero })
            {
                layer.LinetypeObjectId = id;
                Assert.Equal(Db.ContinuousLinetype, layer.LinetypeObjectId);
            }
        }

        [Fact]
        public void AnErasedLayer_IsGivenByTheTableThatIncludesIt_AndItsNameIsFreeAgain()
        {
            using Transaction tr = Db.TransactionManager.StartTransaction();
            ObjectId gone = AddLayer(tr, "E1");
            var table = Get<LayerTable>(tr, Db.LayerTableId);
            Get<LayerTableRecord>(tr, gone).Erase();

            Assert.False(table.Has("E1"));
            Assert.True(table.Has(gone));
            Refused(ErrorStatus.KeyNotFound, () => _ = table["E1"]);
            var including = (LayerTable)table.IncludingErased;
            Assert.Equal(gone, including["E1"]);
            Assert.False(including.Has("E1"));
            Assert.Equal(new[] { "0", "E1" }, Layers(tr, including));
            Assert.Equal(new[] { "0" }, Layers(tr, table));

            ObjectId again = AddLayer(tr, "E1");
            Assert.NotEqual(gone, again);
            Assert.Equal(again, table["e1"]);
        }

        [Fact]
        public void TheTable_RefusesNoName_AndAWalkGoesOnToWhatIsAddedMeanwhile()
        {
            using Transaction tr = Db.TransactionManager.StartTransaction();
            var table = Get<LayerTable>(tr, Db.LayerTableId);
            AddLayer(tr, "A");

            Assert.False(table.Has((string)null));
            Refused(ErrorStatus.InvalidKey, () => _ = table[null]);
            var walked = new List<ObjectId>();

            foreach (ObjectId id in table)
            {
                walked.Add(id);

                if (walked.Count < 3)
                {
                    AddLayer(tr, "Added" + walked.Count);
                }
            }

            Assert.Equal(new[] { "0", "A", "Added1", "Added2" }, Names(tr, walked));
            SymbolTableEnumerator walker = table.GetEnumerator();
            Assert.Throws<InvalidOperationException>(() => walker.Current);

            while (walker.MoveNext()) { }

            Assert.False(walker.MoveNext());
            Assert.Throws<InvalidOperationException>(() => walker.Current);
        }

        [Fact]
        public void UtilityNames_AsAutoCAD()
        {
            Assert.True(SymbolUtilityServices.IsBlockLayoutName("*PAPER_SPACE12"));
            Assert.False(SymbolUtilityServices.IsBlockLayoutName("*Model_Space"));
            Assert.Equal("_a_", SymbolUtilityServices.RepairSymbolName(" a ", false));
            Assert.Equal("_a", SymbolUtilityServices.RepairSymbolName("*a", false));
            Assert.Equal("a|b", SymbolUtilityServices.RepairSymbolName("a|b", true));
            Assert.Equal("a_b", SymbolUtilityServices.RepairSymbolName("a|b", false));
            Assert.Equal("A_B_C", SymbolUtilityServices.RepairPreExtendedSymbolName("a,b.c", false));
            Assert.Equal(31, SymbolUtilityServices.GetMaxSymbolNameLength(true, false));
            Assert.Equal(255, SymbolUtilityServices.GetMaxSymbolNameLength(true, true));
            Assert.Throws<InvalidOperationException>(() => SymbolUtilityServices.GetMaxSymbolNameLength(false, true));
            Assert.Equal(ErrorStatus.OK, SymbolUtilityServices.ValidateCompatibleSymbolName("a  b", true, false, true));
            Assert.Equal(
                ErrorStatus.StringTooLong,
                SymbolUtilityServices.ValidateCompatibleSymbolName(new string('n', 32), true, false, false)
            );
            Assert.True(SymbolUtilityServices.GetLayerDefpointsId(Db).IsNull);
            Assert.Equal(Db.LayerZero, SymbolUtilityServices.GetLayerZeroId(Db));
            Assert.Equal("b.c", SymbolUtilityServices.GetSymbolNameFromPathName("a/b.c.dwg", "dwg"));
        }

        [Fact]
        public void ALinetype_IsMadeWithItsDashesAndText_AndLoadedFromAFile()
        {
            string file = Path.Combine(Path.GetTempPath(), "m10-" + Guid.NewGuid().ToString("N") + ".lin");
            System.IO.File.WriteAllText(file, "*M10A,M10 a __ __\r\nA,5,-2\r\n*M10B,M10 b __ . __\r\nA,5,-2,0,-2\r\n");

            try
            {
                using Transaction tr = Db.TransactionManager.StartTransaction();
                var table = Get<LinetypeTable>(tr, Db.LinetypeTableId);
                var made = new LinetypeTableRecord { Name = "Gas" };
                made.NumDashes = 13;
                made.NumDashes = 3;
                made.SetDashLengthAt(0, 0.5);
                made.SetDashLengthAt(1, -0.2);
                made.SetDashLengthAt(2, -0.25);
                made.SetDashLengthAt(7, 9);
                made.PatternLength = 0.95;
                table.Add(made);
                tr.AddNewlyCreatedDBObject(made, true);
                made.SetShapeStyleAt(1, Db.Textstyle);
                made.SetTextAt(1, "GAS");
                made.SetShapeScaleAt(1, 0.1);
                made.SetShapeOffsetAt(1, new Vector2d(-0.1, -0.05));

                Assert.Equal(3, made.NumDashes);
                Assert.Equal(-0.2, made.DashLengthAt(1));
                Assert.Equal("GAS", made.TextAt(1));
                Assert.Equal(Db.Textstyle, made.ShapeStyleAt(1));
                Refused(ErrorStatus.NotApplicable, () => made.TextAt(0));

                Db.LoadLineTypeFile("M10A", file);
                Assert.True(table.Has("M10A"));
                Refused(ErrorStatus.DuplicateRecordName, () => Db.LoadLineTypeFile("M10A", file));
                Refused(ErrorStatus.UndefinedLineType, () => Db.LoadLineTypeFile("NOPE", file));
                Refused(ErrorStatus.UndefinedLineType, () => Db.LoadLineTypeFile("", file));
                Refused(ErrorStatus.FileSystemErr, () => Db.LoadLineTypeFile("M10B", file + "x"));
                Db.LoadLineTypeFile("*", file);
                Assert.True(table.Has("M10B"));
                Refused(ErrorStatus.DuplicateRecordName, () => Db.LoadLineTypeFile("M10*", file));
                var continuous = Get<LinetypeTableRecord>(tr, Db.ContinuousLinetype);
                Refused(ErrorStatus.DuplicateRecordName, () => continuous.Name = "Solid");
                Refused(ErrorStatus.CannotBeErasedByCaller, () => continuous.Erase());
            }
            finally
            {
                System.IO.File.Delete(file);
            }
        }

        [Fact]
        public void AGroup_KeepsItsOrder_AndRefusesWhatAutoCADRefuses()
        {
            ObjectId[] lines = Enumerable
                .Range(0, 6)
                .Select(i => Append(Db, new Line(new Point3d(0, i, 0), new Point3d(10, i, 0))))
                .ToArray();
            string Order(Group g) => string.Join(",", g.GetAllEntityIds().Select(id => Array.IndexOf(lines, id)));

            var loose = new Group("d1", false);
            Refused(ErrorStatus.NotInDatabase, () => loose.Name = "N");

            using Transaction tr = Db.TransactionManager.StartTransaction();
            var dictionary = Get<DBDictionary>(tr, Db.GroupDictionaryId);
            var group = new Group("first", true);
            dictionary.SetAt("G1", group);
            tr.AddNewlyCreatedDBObject(group, true);

            Assert.Equal("G1", group.Name);
            Assert.False(group.IsAnonymous);
            group.Append(new ObjectIdCollection(new[] { lines[0], lines[1], lines[2] }));
            group.Append(lines[3]);
            group.Prepend(lines[4]);
            group.InsertAt(1, lines[5]);
            Assert.Equal("4,5,0,1,2,3", Order(group));
            Assert.Equal(1, group.GetIndex(lines[5]));
            Refused(ErrorStatus.AlreadyInGroup, () => group.Append(lines[3]));
            Refused(ErrorStatus.InvalidIndex, () => group.InsertAt(-1, lines[5]));
            Refused(ErrorStatus.NotAnEntity, () => group.Append(Db.LayerZero));
            group.Remove(lines[5]);
            Refused(ErrorStatus.NotInGroup, () => group.Remove(lines[5]));
            group.RemoveAt(0);
            group.Reverse();
            Assert.Equal("3,2,1,0", Order(group));
            Refused(ErrorStatus.InvalidInput, () => group.RemoveAt(2, new ObjectIdCollection(new[] { lines[3] })));
            group.SetColorIndex(1);
            Refused(ErrorStatus.InvalidIndex, () => group.SetColorIndex(300));
            Refused(ErrorStatus.NegativeValueNotAllowed, () => group.SetLinetypeScale(-1));
            Refused(ErrorStatus.KeyNotFound, () => group.SetLayer("nope"));
            Assert.Equal((short)1, Get<Entity>(tr, lines[0], OpenMode.ForRead).Color.ColorIndex);
            group.Name = "";
            group.Name = "Renamed";
            Assert.True(dictionary.Contains("Renamed"));
            Refused(ErrorStatus.InvalidInput, () => group.Name = "a<b");
        }

        [Fact]
        public void WhatATransactionWroteToTables_IsTakenBack_AndUndoneAsOneStep()
        {
            string before = StateButTheSeed();

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                AddLayer(tr, "A");
                Get<LayerTableRecord>(tr, Db.LayerZero).IsOff = true;
            }

            Assert.Equal(before, StateButTheSeed());

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                AddLayer(tr, "A");
                Get<LayerTableRecord>(tr, Db.LayerZero).IsOff = true;
                tr.Commit();
            }

            string after = StateButTheSeed();
            Assert.True(Document.Undo());
            Assert.Equal(before, StateButTheSeed());
            Assert.True(Document.Redo());
            Assert.Equal(after, StateButTheSeed());
        }
    }
}

using System;
using System.Linq;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Geometry;
using OpenCAD2D.Runtime;
using Xunit;
using Exception = OpenCAD2D.Runtime.Exception;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>Parameters and their network as measured in AutoCAD 2021 (m15's review1/q/Make.cs and Read.cs).</summary>
    [Collection(DrawingCollection.Name)]
    public sealed class AssocVariableTests : Drawings
    {
        private static void Refused(ErrorStatus status, Action act) =>
            Assert.Equal(status, Assert.Throws<Exception>(act).ErrorStatus);

        private void Made()
        {
            Assert.True(CadParameters.New(Document, "width", "25").Succeeded);
            Assert.True(CadParameters.New(Document, "half", "width/2").Succeeded);
        }

        private AssocVariable Variable(Transaction tr, string name, OpenMode mode = OpenMode.ForRead)
        {
            ObjectId top = AssocNetwork.GetInstanceFromDatabase(Db, false, "");
            ObjectId spaces = ((AssocNetwork)tr.GetObject(top, OpenMode.ForRead)).GetActions[0];
            var network = (AssocNetwork)tr.GetObject(spaces, OpenMode.ForRead);
            ObjectId found = network
                .GetActions.Cast<ObjectId>()
                .Where(id => id.ObjectClass == RXObject.GetClass(typeof(AssocVariable)))
                .Single(id => ((AssocVariable)tr.GetObject(id, OpenMode.ForRead)).Name == name);
            return (AssocVariable)tr.GetObject(found, mode);
        }

        private static (short, object) Value(AssocVariable variable)
        {
            TypedValue value = variable.Value.AsArray().Single();
            return (value.TypeCode, value.Value);
        }

        [Fact]
        public void TheNetworksListTheVariables_WithTheirExpressionsAndValues()
        {
            Assert.True(AssocNetwork.GetInstanceFromDatabase(Db, false, "").IsNull);
            Made();
            using Transaction tr = Db.TransactionManager.StartTransaction();
            ObjectId top = AssocNetwork.GetInstanceFromDatabase(Db, false, "");
            Assert.Equal("AcDbAssocNetwork", top.ObjectClass.Name);
            var bt = (BlockTable)tr.GetObject(Db.BlockTableId, OpenMode.ForRead);
            ObjectId model = AssocNetwork.GetInstanceFromObject(bt[BlockTableRecord.ModelSpace], false, true, "");
            Assert.Equal(model, ((AssocNetwork)tr.GetObject(top, OpenMode.ForRead)).GetActions[0]);

            AssocVariable width = Variable(tr, "width");
            Assert.Equal(("25", "AcDbCalc:1.0"), (width.Expression, width.EvaluatorId));
            Assert.Equal(((short)90, (object)25), Value(width));
            Assert.Equal(((short)40, (object)12.5), Value(Variable(tr, "half")));
            tr.Commit();
        }

        [Fact]
        public void ANewExpressionIsWorkedOutAtOnce_AndTheIdStays()
        {
            Made();
            ObjectId width;
            ObjectId half;

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                width = Variable(tr, "width").ObjectId;
                half = Variable(tr, "half").ObjectId;
                string message = null;
                var variable = (AssocVariable)tr.GetObject(width, OpenMode.ForWrite);
                variable.SetExpression("30+4", "", true, true, ref message, true);
                Assert.Empty(message);
                Assert.Equal(((short)90, (object)34), Value(variable));
                Assert.Equal(((short)40, (object)17.0), Value((AssocVariable)tr.GetObject(half, OpenMode.ForRead)));
                variable.SetName("w2", true);
                Assert.Equal("w2", variable.Name);
                Assert.Equal("w2/2", ((AssocVariable)tr.GetObject(half, OpenMode.ForRead)).Expression);
                Refused(ErrorStatus.DuplicateRecordName, () => variable.SetName("half", true));
                ResultBuffer value = null;
                Assert.Empty(variable.EvaluateExpression(ref value));
                Assert.Equal((short)90, value.AsArray().Single().TypeCode);
                tr.Commit();
            }

            Assert.False(width.IsErased);
            Assert.True(Document.Undo());

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                var variable = (AssocVariable)tr.GetObject(width, OpenMode.ForRead);
                Assert.Equal(("width", "25"), (variable.Name, variable.Expression));
            }
        }

        [Fact]
        public void AnExpressionThatCannotBeIsRefused_AsAutoCadRefusesIt()
        {
            Made();
            using Transaction tr = Db.TransactionManager.StartTransaction();
            AssocVariable width = Variable(tr, "width");
            string message = "";
            Refused(ErrorStatus.NotOpenForWrite, () => width.SetExpression("1", "", true, true, ref message, true));
            width.UpgradeOpen();
            Refused(ErrorStatus.InvalidInput, () => width.SetExpression("30+*", "", true, true, ref message, true));
            Assert.Equal("Wrong syntax of expression", message);
            Refused((ErrorStatus)20080, () => width.SetExpression("half*3", "", true, true, ref message, true));
            Assert.Equal("Cyclical expression cannot be evaluated.", message);
            Refused((ErrorStatus)20078, () => width.ValidateNameAndExpression("width", "zz+1", ref message));
            Refused(ErrorStatus.HandleExists, () => width.ValidateNameAndExpression("half", "1", ref message));
            width.ValidateNameAndExpression("width", "1+1", ref message);
            Assert.Empty(message);
            Assert.Equal("25", width.Expression);
            tr.Commit();
        }

        [Fact]
        public void AnAbortTakesANewExpressionBack_AndADimensionalOneMovesItsLine()
        {
            ObjectId line = Append(Db, new Line(Point3d.Origin, new Point3d(100, 0, 0)));

            foreach (string typed in new[] { "DCHORIZONTAL", "0,0", "100,0", "50,-20", "" })
            {
                Session.Feed(typed);
            }

            string name = CadParameters.Rows(Document).Single().Name;
            Made();

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                string message = "";
                Variable(tr, name, OpenMode.ForWrite).SetExpression("width*2", "", true, true, ref message, true);
                Assert.Equal(50, ((Line)tr.GetObject(line, OpenMode.ForRead)).Length, 6);
                tr.Abort();
            }

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                Assert.Equal(100, ((Line)tr.GetObject(line, OpenMode.ForRead)).Length, 6);
                Assert.Equal(100.0, Convert.ToDouble(Value(Variable(tr, name)).Item2), 6);
            }
        }

        // What the network listed before a solve is there after it, the constraint group among them.
        [Fact]
        public void TheNetworkKeepsItsIdsThroughASolve()
        {
            Append(Db, new Line(Point3d.Origin, new Point3d(100, 0, 0)));

            foreach (string typed in new[] { "DCHORIZONTAL", "0,0", "100,0", "50,-20", "" })
            {
                Session.Feed(typed);
            }

            Made();
            string name = CadParameters.Rows(Document).Single(r => r.Name is not ("width" or "half")).Name;
            using Transaction tr = Db.TransactionManager.StartTransaction();
            var bt = (BlockTable)tr.GetObject(Db.BlockTableId, OpenMode.ForRead);
            ObjectId model = AssocNetwork.GetInstanceFromObject(bt[BlockTableRecord.ModelSpace], false, true, "");
            var network = (AssocNetwork)tr.GetObject(model, OpenMode.ForRead);
            ObjectId[] before = network.GetActions.Cast<ObjectId>().OrderBy(id => id.Handle.Value).ToArray();
            string message = "";
            Variable(tr, name, OpenMode.ForWrite).SetExpression("width*2", "", true, true, ref message, true);
            Assert.Equal(before, network.GetActions.Cast<ObjectId>().OrderBy(id => id.Handle.Value));
            Assert.Contains(before, id => id.ObjectClass.Name == "AcDbAssoc2dConstraintGroup");
            tr.Commit();
        }
    }
}

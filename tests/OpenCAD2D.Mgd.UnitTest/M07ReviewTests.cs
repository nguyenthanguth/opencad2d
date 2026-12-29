using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Geometry;
using OpenCAD2D.Runtime;
using Xunit;
using Exception = OpenCAD2D.Runtime.Exception;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>
    /// What the review of M07 measured in AutoCAD 2021 (accoreconsole, one source built for both) and cured: the order of
    /// the points of IntersectWith, grips, HandOverTo, SwapIdWith, dictionaries, and what is taken back.
    /// </summary>
    [Collection(DrawingCollection.Name)]
    public sealed class M07ReviewTests : Drawings
    {
        private static void Refused(ErrorStatus status, Action act) =>
            Assert.Equal(status, Assert.Throws<Exception>(act).ErrorStatus);

        private static Line Segment(double x1, double y1, double x2, double y2) =>
            new Line(new Point3d(x1, y1, 0), new Point3d(x2, y2, 0));

        private static Circle Round(double x, double y, double r, bool over = false) =>
            new Circle(new Point3d(x, y, 0), over ? -Vector3d.ZAxis : Vector3d.ZAxis, r);

        private static string Text(IEnumerable points)
        {
            var words = new System.Text.StringBuilder();

            foreach (Point3d p in points)
            {
                words.Append(FormattableString.Invariant($"({Math.Round(p.X, 5) + 0.0} {Math.Round(p.Y, 5) + 0.0})"));
            }

            return words.ToString();
        }

        private static string Met(Entity a, Entity b, Intersect how = Intersect.OnBothOperands)
        {
            var points = new Point3dCollection();
            a.IntersectWith(b, how, points, IntPtr.Zero, IntPtr.Zero);
            return Text(points);
        }

        private Entity Added(DxfEntity entity)
        {
            Db.Drawing.ModelSpace.AppendEntity(entity);
            using Transaction tr = Db.TransactionManager.StartTransaction();
            var wrapper = (Entity)tr.GetObject(Db.IdOf(entity), OpenMode.ForRead);
            tr.Commit();
            return wrapper;
        }

        [Fact]
        public void ALineAndACircle_MeetInTheOrderOfTheSideTheCentreIsOn()
        {
            using Line line = Segment(-12, 1, 12, 1);

            // The centre below the line, above it, on it for a circle upright and one turned over.
            Assert.Equal("(-4.89898 1)(4.89898 1)", Met(line, Round(0, 0, 5)));
            Assert.Equal("(6.87298 1)(-0.87298 1)", Met(line, Round(3, 2, 4)));
            Assert.Equal("(6.87298 1)(-0.87298 1)", Met(Round(3, 2, 4), line));
            Assert.Equal("(4 1)(-8 1)", Met(line, Round(-2, 1, 6)));
            Assert.Equal("(-8 1)(4 1)", Met(line, Round(-2, 1, 6, over: true)));
        }

        [Fact]
        public void TwoCircles_MeetInTheOrderOfTheArgumentThatIsNotExtended()
        {
            using Circle one = Round(0, 0, 5);
            using Circle two = Round(3, 2, 4);
            const string first = "(0.3411 4.98835)(4.73582 -1.60374)";
            const string second = "(4.73582 -1.60374)(0.3411 4.98835)";

            Assert.Equal(first, Met(one, two));
            Assert.Equal(first, Met(one, two, Intersect.ExtendThis));
            Assert.Equal(second, Met(one, two, Intersect.ExtendArgument));
            Assert.Equal(second, Met(one, two, Intersect.ExtendBoth));
            Assert.Equal(second, Met(two, one));
            Assert.Equal(first, Met(two, one, Intersect.ExtendBoth));
        }

        [Fact]
        public void APolyline_GivesItsPointsSegmentBySegment()
        {
            var zigzag = new DxfPolyline();
            zigzag.AddVertexAt(0, new GeoPoint2(-10, -5), 0, 0, 0);
            zigzag.AddVertexAt(1, new GeoPoint2(-3, 6), 0, 0, 0);
            zigzag.AddVertexAt(2, new GeoPoint2(3, -6), 0, 0, 0);
            zigzag.AddVertexAt(3, new GeoPoint2(10, 5), 0, 0, 0);
            Entity polyline = Added(zigzag);
            using Circle circle = Round(0, 0, 5);
            using Line line = Segment(-12, 1, 12, 1);

            Assert.Equal("(2.23607 -4.47214)(-2.23607 4.47214)", Met(circle, polyline));
            Assert.Equal("(-6.18182 1)(-0.5 1)(7.45455 1)", Met(line, polyline));
            Assert.Equal("(-6.18182 1)(-0.5 1)(7.45455 1)", Met(polyline, line));
        }

        [Fact]
        public void TheGripsOfACircle_CountTheIndicesAsTheyAreNamed()
        {
            using Circle circle = Round(4, 5, 2);
            var by = new Vector3d(0.7, 1.3, 0);

            string Moved(bool stretch, params int[] indices)
            {
                var copy = (Entity)circle.Clone();

                if (stretch)
                {
                    copy.MoveStretchPointsAt(new IntegerCollection(indices), by);
                }
                else
                {
                    copy.MoveGripPointsAt(new IntegerCollection(indices), by);
                }

                var points = new Point3dCollection();
                copy.GetGripPoints(points, new IntegerCollection(), new IntegerCollection());
                return Text(points).Split(')')[0] + ") r " + Math.Round(((Circle)copy).Radius, 5);
            }

            Assert.Equal("(4 5) r 1.83848", Moved(false, 1, 2));
            Assert.Equal("(5.4 7.6) r 2", Moved(false, 0, 0));
            Assert.Equal("(4.7 6.3) r 2", Moved(false, 0, 1));
            Assert.Equal("(4.7 6.3) r 2.99666", Moved(false, 1, 0));
            Assert.Equal("(4.7 6.3) r 2", Moved(true, 0, 0));
        }

        private static string Dragged(Entity entity, int[] indices, out string points)
        {
            var copy = (Entity)entity.Clone();
            copy.MoveGripPointsAt(new IntegerCollection(indices), new Vector3d(0.7, 1.3, 0));
            var grips = new Point3dCollection();
            copy.GetGripPoints(grips, new IntegerCollection(), new IntegerCollection());
            return points = Text(grips);
        }

        [Fact]
        public void TheCentreGripOfAnArcTurnedOver_GoesTheMirroredWay()
        {
            // The OCS of a normal down Z mirrors x, so the centre given here is (-10, 20) in the world.
            using var db = new Database();
            db.Drawing.ModelSpace.AppendEntity(
                new DxfArc(new GeoPoint3(-10, 20, 0), new GeoVector3(0, 0, -1), 5, Math.PI / 6, Math.PI * 10 / 9)
            );
            using Transaction tr = db.TransactionManager.StartTransaction();
            var arc = (Entity)tr.GetObject(db.IdOf(db.Drawing.ModelSpace.OfType<DxfArc>().Single()), OpenMode.ForRead);

            Dragged(arc, new[] { 3 }, out string points);
            Assert.EndsWith("(-10.7 21.3)", points);
        }

        [Fact]
        public void TheGripsOfAnEllipse_SetTheLengthOfTheAxisDragged()
        {
            Entity ellipse = Added(
                new DxfEllipse(
                    new GeoPoint3(0, 0, 0),
                    new GeoVector3(0, 0, 1),
                    new GeoVector3(10, 0, 0),
                    0.5,
                    0,
                    2 * Math.PI
                )
            );

            Assert.Equal("(0 0)(10.7 0)(-10.7 0)(0 5)(0 -5)", Dragged(ellipse, new[] { 1 }, out _));
            Assert.Equal("(0 0)(10 0)(-10 0)(0 6.3)(0 -6.3)", Dragged(ellipse, new[] { 3 }, out _));
            Assert.Equal("(0.7 1.3)(10.7 1.3)(-9.3 1.3)(0.7 6.3)(0.7 -3.7)", Dragged(ellipse, new[] { 1, 3 }, out _));

            // STRETCH moves an ellipse by its centre alone.
            var copy = (Entity)ellipse.Clone();
            copy.MoveStretchPointsAt(new IntegerCollection(new[] { 1 }), new Vector3d(0.7, 1.3, 0));
            var points = new Point3dCollection();
            copy.GetStretchPoints(points);
            Assert.Equal("(0 0)(10 0)(-10 0)(0 5)(0 -5)", Text(points));
        }

        // The constructor takes angles from the major axis; a DXF holds parameters.
        private static double Angle(double parameter) => Math.Atan2(0.5 * Math.Sin(parameter), Math.Cos(parameter));

        [Fact]
        public void AnEllipticalArc_HasItsCentreStartMiddleAndEndForGrips()
        {
            Entity arc = Added(
                new DxfEllipse(
                    new GeoPoint3(3, 3, 0),
                    new GeoVector3(0, 0, 1),
                    new GeoVector3(6, 2, 0),
                    0.5,
                    Angle(0.5),
                    Angle(3.5)
                )
            );
            var points = new Point3dCollection();
            arc.GetGripPoints(points, new IntegerCollection(), new IntegerCollection());

            Assert.Equal("(3 3)(7.78607 6.19344)(-0.40618 4.8956)(-2.26796 0.07474)", Text(points));
        }

        [Fact]
        public void AnXlineDraggedByItsSecondSide_PointsAtTheDrag()
        {
            Entity xline = Added(
                new DxfXline { BasePoint = new GeoPoint3(1, 1, 0), UnitDir = new GeoVector3(0.6, 0.8, 0) }
            );

            Assert.Equal("(1 1)(1.19612 1.98058)(0.80388 0.01942)", Dragged(xline, new[] { 2 }, out _));
            Assert.Equal("(1.7 2.3)(2.3 3.1)(1.1 1.5)", Dragged(xline, new[] { 1, 2 }, out _));
        }

        [Fact]
        public void TheClosingStraightSegmentDragged_LeavesTheFirstArcItsBulge()
        {
            var square = new DxfPolyline();
            square.AddVertexAt(0, new GeoPoint2(0, 0), 0.5, 0, 0);
            square.AddVertexAt(1, new GeoPoint2(10, 0), 0, 0, 0);
            square.AddVertexAt(2, new GeoPoint2(10, 10), -0.3, 0, 0);
            square.AddVertexAt(3, new GeoPoint2(0, 10), 0, 0, 0);
            square.Closed = true;
            Entity polyline = Added(square);

            Assert.StartsWith("(0.7 1.3)(5.025 -1.675)", Dragged(polyline, new[] { 7 }, out _));
        }

        [Fact]
        public void AnObjectInNoDrawing_RefusesWhatAutoCadRefuses()
        {
            using Line line = Segment(0, 0, 10, 0);

            Refused(ErrorStatus.NoDatabase, () => line.Close());
            Assert.False(line.IsDisposed);
            Refused(ErrorStatus.NoDatabase, () => line.Cancel());
            Refused(ErrorStatus.NoDatabase, () => line.DowngradeOpen());
            Refused(ErrorStatus.WasOpenForWrite, () => line.UpgradeOpen());
            using Line other = Segment(0, 1, 10, 1);
            Refused(ErrorStatus.IllegalReplacement, () => line.HandOverTo(other, true, true));
            Refused(ErrorStatus.NoDatabase, () => line.SwapIdWith(Db.LayerZero, false, false));
        }

        [Fact]
        public void TheCollectionOfObjects_AnswersTheCountThroughIListToo()
        {
            using var objects = new DBObjectCollection();
            IList list = objects;

            Assert.Equal(1, list.Add(Segment(0, 0, 1, 0)));
            Assert.Equal(2, list.Add(Segment(0, 0, 2, 0)));
        }

        [Fact]
        public void AnOpenCloseTransaction_HoldsNothingResident_AndItsObjectIsHandedOver()
        {
            ObjectId id = Append(Db, Segment(0, 0, 10, 0));
            var made = Round(1, 1, 3);

            using (OpenCloseTransaction open = Db.TransactionManager.StartOpenCloseTransaction())
            {
                DBObject line = open.GetObject(id, OpenMode.ForWrite);
                Assert.False(line.IsTransactionResident);
                line.HandOverTo(made, true, true);
                Assert.True(made.IsModified);
                Assert.True(made.IsWriteEnabled);
                open.Commit();
            }

            // The newcomer is the tool's to close, as AutoCAD leaves it open.
            Assert.True(made.IsWriteEnabled);
            made.Radius = 5;
            made.Close();
            Assert.Equal("AcDbCircle", id.ObjectClass.Name);
            Assert.True(Document.Undo());
        }

        private void Register(string name)
        {
            using Transaction tr = Db.TransactionManager.StartTransaction();
            var table = (RegAppTable)tr.GetObject(Db.RegAppTableId, OpenMode.ForWrite);

            if (!table.Has(name))
            {
                var record = new RegAppTableRecord { Name = name };
                table.Add(record);
                tr.AddNewlyCreatedDBObject(record, true);
            }

            tr.Commit();
        }

        // A line with data of an application and, where asked, an extension dictionary holding one record.
        private ObjectId Carrying(double y, string application, bool dictionary)
        {
            Register(application);
            ObjectId id = Append(Db, Segment(0, y, 10, y));
            using Transaction tr = Db.TransactionManager.StartTransaction();
            DBObject line = tr.GetObject(id, OpenMode.ForWrite);
            line.XData = new ResultBuffer(new TypedValue(1001, application), new TypedValue(1000, "kept"));

            if (dictionary)
            {
                line.CreateExtensionDictionary();
                var held = (DBDictionary)tr.GetObject(line.ExtensionDictionary, OpenMode.ForWrite);
                var record = new Xrecord { Data = new ResultBuffer(new TypedValue(1, application)) };
                held.SetAt("A", record);
                tr.AddNewlyCreatedDBObject(record, true);
            }

            tr.Commit();
            return id;
        }

        private string Holds(ObjectId id)
        {
            using Transaction tr = Db.TransactionManager.StartTransaction();
            var line = (Line)tr.GetObject(id, OpenMode.ForRead);
            string words = FormattableString.Invariant($"{line.StartPoint.Y} ");
            words += line.XData == null ? "-" : (string)line.XData.AsArray()[0].Value;

            if (!line.ExtensionDictionary.IsNull)
            {
                var held = (DBDictionary)tr.GetObject(line.ExtensionDictionary, OpenMode.ForRead);
                var record = (Xrecord)tr.GetObject(held.GetAt("A"), OpenMode.ForRead);
                words += " " + record.Data.AsArray()[0].Value;
            }

            tr.Commit();
            return words;
        }

        [Theory]
        [InlineData(false, false, "2 M07B", "1 M07 M07")]
        [InlineData(false, true, "2 M07B M07", "1 M07")]
        [InlineData(true, false, "2 M07", "1 M07B M07")]
        [InlineData(true, true, "2 M07 M07", "1 M07B")]
        public void SwapIdWith_SwappingData_LeavesItWithTheId(bool data, bool dictionary, string one, string two)
        {
            ObjectId first = Carrying(1, "M07", true);
            ObjectId second = Carrying(2, "M07B", false);

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                tr.GetObject(first, OpenMode.ForWrite).SwapIdWith(second, data, dictionary);
                tr.Commit();
            }

            Assert.Equal(one, Holds(first));
            Assert.Equal(two, Holds(second));
            Assert.True(Document.Undo());
            Assert.Equal("1 M07 M07", Holds(first));
            Assert.Equal("2 M07B", Holds(second));
            Assert.True(Document.Redo());
            Assert.Equal(one, Holds(first));
            Assert.Equal(two, Holds(second));
        }

        [Fact]
        public void AnAbortedSwap_GivesTheWrappersTheirIdsBack()
        {
            ObjectId first = Append(Db, Segment(0, 1, 10, 1));
            ObjectId second = Append(Db, Segment(0, 2, 10, 2));

            using Transaction outer = Db.TransactionManager.StartTransaction();
            var one = (Line)outer.GetObject(first, OpenMode.ForWrite);
            var other = (Line)outer.GetObject(second, OpenMode.ForRead);

            using (Transaction inner = Db.TransactionManager.StartTransaction())
            {
                one.SwapIdWith(second, false, false);
                Assert.Equal(second, one.ObjectId);
                inner.Abort();
            }

            Assert.Equal(first, one.ObjectId);
            Assert.Equal(second, other.ObjectId);
            Assert.Equal(1, one.EndPoint.Y);
            Assert.Equal(2, other.EndPoint.Y);
            Assert.Equal(1, ((Line)outer.GetObject(first, OpenMode.ForRead)).EndPoint.Y);
        }

        [Fact]
        public void SwapIdWith_ItsOwnId_ChangesNothing_AndAnOpenOneIsRefused()
        {
            ObjectId first = Append(Db, Segment(0, 1, 10, 1));
            ObjectId second = Append(Db, Segment(0, 2, 10, 2));
            DBObject one = first.Open(OpenMode.ForWrite);
            one.SwapIdWith(first, false, false);
            Assert.Equal(1, ((Line)one).EndPoint.Y);
            DBObject other = second.Open(OpenMode.ForRead);
            Refused(ErrorStatus.WasOpenForRead, () => one.SwapIdWith(second, false, false));
            Refused(ErrorStatus.IllegalReplacement, () => one.SwapIdWith(Db.LayerZero, false, false));
            other.Close();
            one.Close();
        }

        [Fact]
        public void ADictionary_IsErasedWithWhatItHolds_AndSoIsOneAnotherTakesTheNameOf()
        {
            ObjectId root = Db.NamedObjectsDictionaryId;
            ObjectId first;
            ObjectId child;

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                var names = (DBDictionary)tr.GetObject(root, OpenMode.ForWrite);
                var sub = new DBDictionary();
                first = names.SetAt("M07K", sub);
                tr.AddNewlyCreatedDBObject(sub, true);
                var record = new Xrecord();
                child = sub.SetAt("C", record);
                tr.AddNewlyCreatedDBObject(record, true);
                tr.Commit();
            }

            byte[] before = State();

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                var names = (DBDictionary)tr.GetObject(root, OpenMode.ForWrite);
                var record = new Xrecord();
                names.SetAt("m07k", record);
                tr.AddNewlyCreatedDBObject(record, true);
                Assert.True(first.IsErased);
                Assert.True(child.IsErased);
                tr.Commit();
            }

            Assert.True(Document.Undo());
            Assert.False(first.IsErased);
            Assert.False(child.IsErased);

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                tr.GetObject(first, OpenMode.ForWrite).Erase();
                Assert.True(first.IsErased);
                Assert.True(child.IsErased);
                Assert.False(((DBDictionary)tr.GetObject(root, OpenMode.ForRead)).Contains("M07K"));
                tr.Commit();
            }

            Assert.True(Document.Undo());
            Assert.False(first.IsErased);
            Assert.False(child.IsErased);

            using Transaction read = Db.TransactionManager.StartTransaction();
            var again = (DBDictionary)read.GetObject(root, OpenMode.ForRead);
            Assert.Equal(first, again.GetAt("M07K"));
            Refused(ErrorStatus.CannotBeErasedByCaller, () => read.GetObject(root, OpenMode.ForWrite).Erase());
        }

        [Fact]
        public void AnExtensionDictionary_IsErasedWithItsRecords()
        {
            ObjectId id = Carrying(1, "M07", true);

            using Transaction tr = Db.TransactionManager.StartTransaction();
            DBObject line = tr.GetObject(id, OpenMode.ForWrite);
            ObjectId dictionary = line.ExtensionDictionary;
            tr.GetObject(dictionary, OpenMode.ForWrite).Erase();
            Assert.True(dictionary.IsErased);
            Assert.True(line.ExtensionDictionary.IsNull);
        }

        [Fact]
        public void ExtendedData_HasOneRoomForAllApplications_AndNamesAsTheTablesDo()
        {
            Register("M07");
            Register("M07B");
            ObjectId id = Append(Db, Segment(0, 0, 10, 0));
            using Transaction tr = Db.TransactionManager.StartTransaction();
            DBObject line = tr.GetObject(id, OpenMode.ForWrite);
            TypedValue[] Long(string application, int strings) =>
                Enumerable
                    .Range(0, strings)
                    .Select(i => new TypedValue(1000, new string('s', 250)))
                    .Prepend(new TypedValue(1001, application))
                    .ToArray();

            line.XData = new ResultBuffer(Long("M07B", 30));
            Refused(ErrorStatus.ExternalDataSizeExceeded, () => line.XData = new ResultBuffer(Long("M07", 3)));
            line.XData = new ResultBuffer(Long("M07B", 30));
            line.XData = new ResultBuffer(new TypedValue(1001, "M07B"));
            Refused(ErrorStatus.RegisteredApplicationIdNotFound, () =>
                line.XData = new ResultBuffer(new TypedValue(1001, " m07 "), new TypedValue(1000, "a"))
            );

            var layer = new LayerTableRecord { Name = "Walls" };
            ((LayerTable)tr.GetObject(Db.LayerTableId, OpenMode.ForWrite)).Add(layer);
            tr.AddNewlyCreatedDBObject(layer, true);
            line.XData = new ResultBuffer(new TypedValue(1001, "M07"), new TypedValue(1003, "walls"));
            Assert.Equal("Walls", line.GetXDataForApplication("M07").AsArray()[1].Value);
        }

        [Fact]
        public void GetTransformedCopy_LeavesTheExtendedDataWhereItWas_TransformByMovesIt()
        {
            Register("M07");
            ObjectId id = Append(Db, Segment(0, 0, 10, 0));
            using Transaction tr = Db.TransactionManager.StartTransaction();
            var line = (Entity)tr.GetObject(id, OpenMode.ForWrite);
            line.XData = new ResultBuffer(new TypedValue(1001, "M07"), new TypedValue(1011, new Point3d(1, 2, 3)));
            Matrix3d move = Matrix3d.Displacement(new Vector3d(10, 20, 30));

            using Entity copy = line.GetTransformedCopy(move);
            Assert.Equal(new Point3d(1, 2, 3), copy.XData.AsArray()[1].Value);
            line.TransformBy(move);
            Assert.Equal(new Point3d(11, 22, 33), line.XData.AsArray()[1].Value);
        }

        [Fact]
        public void DeepCloneObjects_PointsTheCopiesAtEachOther()
        {
            Register("M07");
            ObjectId a = Append(Db, Segment(0, 1, 10, 1));
            ObjectId b = Append(Db, Segment(0, 2, 10, 2));
            ObjectId c = Append(Db, Segment(0, 3, 10, 3));

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                DBObject line = tr.GetObject(a, OpenMode.ForWrite);
                line.XData = new ResultBuffer(
                    new TypedValue(1001, "M07"),
                    new TypedValue(1005, b.Handle),
                    new TypedValue(1005, c.Handle),
                    new TypedValue(1005, a.Handle)
                );
                line.CreateExtensionDictionary();
                var held = (DBDictionary)tr.GetObject(line.ExtensionDictionary, OpenMode.ForWrite);
                var record = new Xrecord();
                held.SetAt("A", record);
                tr.AddNewlyCreatedDBObject(record, true);
                record.Data = new ResultBuffer(new TypedValue(330, b), new TypedValue(340, c));
                tr.Commit();
            }

            var map = new IdMapping();
            Db.DeepCloneObjects(new ObjectIdCollection(new[] { a, b }), Db.CurrentSpaceId, map, false);

            using Transaction read = Db.TransactionManager.StartTransaction();
            DBObject copy = read.GetObject(map[a].Value, OpenMode.ForRead);
            Assert.Equal(
                new object[]
                {
                    "M07",
                    map[b].Value.Handle.ToString(),
                    c.Handle.ToString(),
                    map[a].Value.Handle.ToString(),
                },
                copy.XData.AsArray().Select(v => v.Value)
            );
            var copied = (DBDictionary)read.GetObject(copy.ExtensionDictionary, OpenMode.ForRead);
            var data = (Xrecord)read.GetObject(copied.GetAt("A"), OpenMode.ForRead);
            Assert.Equal(new object[] { map[b].Value, c }, data.Data.AsArray().Select(v => v.Value));
            Assert.True(Document.Undo());
            Assert.True(map[a].Value.IsErased);
            Assert.True(Document.Redo());
        }

        [Fact]
        public void PsltscaleAndTileMode_AreWhatGetvarSays_AndSaved()
        {
            Db.Psltscale = false;
            Assert.Equal(0, Session.Editor.GetVariable("PSLTSCALE"));
            Db.TileMode = false;
            Assert.Equal(0, Session.Editor.GetVariable("TILEMODE"));
            Assert.False(Db.TileMode);
            Assert.True(Document.Undo());
            Assert.True(Db.TileMode);

            string path = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                "m07-psltscale-" + Guid.NewGuid() + ".dwg"
            );

            try
            {
                using var side = new Database();
                side.Psltscale = false;
                side.TileMode = false;
                side.SaveAs(path, DwgVersion.AC1032);
                using var back = new Database(false, true);
                back.ReadDwgFile(path, FileOpenMode.OpenForReadAndAllShare, false, "");
                Assert.False(back.Psltscale);
            }
            finally
            {
                System.IO.File.Delete(path);
            }
        }

        [Fact]
        public void AnObjectATransactionHolds_IsGivenAgainThoughItWasErased()
        {
            ObjectId id = Append(Db, Segment(0, 0, 10, 0));

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                DBObject line = tr.GetObject(id, OpenMode.ForWrite);
                line.Erase();
                Assert.Same(line, tr.GetObject(id, OpenMode.ForWrite));
                tr.Commit();
            }

            using Transaction after = Db.TransactionManager.StartTransaction();
            Refused(ErrorStatus.WasErased, () => after.GetObject(id, OpenMode.ForRead));
        }

        [Fact]
        public void AnApplicationRegistered_GoesWithU_AndComesBackWithRedo()
        {
            Register("M07");
            ObjectId id;
            RegAppTableRecord record;

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                id = ((RegAppTable)tr.GetObject(Db.RegAppTableId, OpenMode.ForRead))["M07"];
                record = (RegAppTableRecord)tr.GetObject(id, OpenMode.ForRead);
                tr.Commit();
            }

            Assert.True(Document.Undo());

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                Assert.False(((RegAppTable)tr.GetObject(Db.RegAppTableId, OpenMode.ForRead)).Has("M07"));
                Assert.True(id.IsErased);
                Refused(ErrorStatus.WasErased, () => tr.GetObject(id, OpenMode.ForRead));
            }

            Assert.True(Document.Redo());

            using Transaction after = Db.TransactionManager.StartTransaction();
            Assert.False(id.IsErased);
            Assert.Equal("M07", ((RegAppTableRecord)after.GetObject(id, OpenMode.ForRead)).Name);
            Assert.Equal("M07", record.Name);
        }

        [Fact]
        public void UndoRecordingTurnedOnAndOffAgain_KeepsTheObjects()
        {
            using var db = new Database();
            ObjectId kept = Append(db, Segment(0, 1, 10, 1));
            db.DisableUndoRecording(false);
            Assert.True(db.UndoRecording);
            ObjectId taken;

            using (Transaction tr = db.TransactionManager.StartTransaction())
            {
                var line = Segment(0, 2, 10, 2);
                taken = Space(tr, db, OpenMode.ForWrite).AppendEntity(line);
                tr.AddNewlyCreatedDBObject(line, true);
                ((Line)tr.GetObject(kept, OpenMode.ForWrite)).ColorIndex = 1;
                tr.Abort();
            }

            db.DisableUndoRecording(true);
            Assert.False(db.UndoRecording);
            Assert.True(taken.IsErased);

            using (Transaction tr = db.TransactionManager.StartTransaction())
            {
                var line = (Line)tr.GetObject(kept, OpenMode.ForWrite);
                Assert.Equal(256, line.ColorIndex);
                line.ColorIndex = 2;
                tr.Abort();
            }

            // With no recording an abort takes nothing back.
            using Transaction read = db.TransactionManager.StartTransaction();
            Assert.Equal(2, ((Line)read.GetObject(kept, OpenMode.ForRead)).ColorIndex);
            Assert.Single(Space(read, db, OpenMode.ForRead).Cast<ObjectId>());
        }

        [Fact]
        public void ARecordAnotherTakesTheNameOf_IsErased()
        {
            using Transaction tr = Db.TransactionManager.StartTransaction();
            var names = (DBDictionary)tr.GetObject(Db.NamedObjectsDictionaryId, OpenMode.ForWrite);
            var first = new Xrecord();
            ObjectId old = names.SetAt("M07R", first);
            tr.AddNewlyCreatedDBObject(first, true);
            var second = new Xrecord();
            names.SetAt("M07R", second);
            tr.AddNewlyCreatedDBObject(second, true);

            Assert.True(old.IsErased);
        }

        [Fact]
        public void WhatTheCodersVariablesAndListsDo_IsPinned()
        {
            // A whole number is cut to 16 bits before it is kept.
            Db.Splinesegs = 100000;
            Assert.Equal(-31072, Db.Splinesegs);

            // An entity appended by code takes no CELTSCALE.
            Db.Celtscale = 3;
            using Transaction tr = Db.TransactionManager.StartTransaction();
            var line = Segment(0, 0, 10, 0);
            Space(tr, Db, OpenMode.ForWrite).AppendEntity(line);
            tr.AddNewlyCreatedDBObject(line, true);
            Assert.Equal(1, line.LinetypeScale);

            // A pair taken out leaves the others found under their keys.
            var map = new IdMapping();
            ObjectId[] keys = { Db.LayerZero, Db.BlockTableId, Db.LayerTableId };

            foreach (ObjectId key in keys)
            {
                map.Add(new IdPair(key, key, true, true, true));
            }

            map.Delete(keys[0]);
            Assert.Equal(keys[1], map[keys[1]].Key);
            Assert.Equal(keys[2], map[keys[2]].Key);

            // An application is found whatever the case of its name.
            Register("M07");
            Assert.True(((RegAppTable)tr.GetObject(Db.RegAppTableId, OpenMode.ForRead)).Has("m07"));
        }

        [Fact]
        public void Material_ByNameInADrawingWithNone()
        {
            using var db = new Database();
            using Line line = Segment(0, 0, 1, 0);
            db.Drawing.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(1, 0, 0)));
            using Transaction tr = db.TransactionManager.StartTransaction();
            var entity = (Entity)tr.GetObject(db.IdOf(db.Drawing.ModelSpace.Single()), OpenMode.ForWrite);

            entity.Material = "ByLayer";
            Assert.Equal("ByLayer", entity.Material);
            Refused(ErrorStatus.KeyNotFound, () => entity.Material = "Global");
            Refused(ErrorStatus.InvalidKey, () => entity.Material = null);
        }
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Geometry;
using OpenCAD2D.Runtime;
using Xunit;
using Arc = OpenCAD2D.DatabaseServices.Arc;
using Circle = OpenCAD2D.DatabaseServices.Circle;
using Exception = OpenCAD2D.Runtime.Exception;
using Line = OpenCAD2D.DatabaseServices.Line;
using Path = System.IO.Path;
using Point3d = OpenCAD2D.Geometry.Point3d;
using Vector3d = OpenCAD2D.Geometry.Vector3d;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>
    /// The overrules of objects, of moving and breaking up, of extents and of LIST, asked for what tools do and by the app's
    /// commands, as AutoCAD 2021's console asked them (m24/ACAD.md).
    /// </summary>
    [Collection(DrawingCollection.Name)]
    public sealed class ObjectOverruleTests : Drawings
    {
        private sealed class Objects : ObjectOverrule
        {
            public List<string> Calls { get; } = new();

            public bool Base { get; set; } = true;

            public string Refuses { get; set; }

            private void Told(string member)
            {
                Calls.Add(member);

                if (Refuses == member)
                {
                    throw new Exception(ErrorStatus.NotApplicable);
                }
            }

            public override void Open(DBObject dbObject, OpenMode mode)
            {
                Told("Open");
                base.Open(dbObject, mode);
            }

            public override void Close(DBObject dbObject)
            {
                Told("Close");
                base.Close(dbObject);
            }

            public override void Cancel(DBObject dbObject)
            {
                Told("Cancel");
                base.Cancel(dbObject);
            }

            public override void Erase(DBObject dbObject, bool erasing)
            {
                Told(erasing ? "Erase" : "Unerase");

                if (Base)
                {
                    base.Erase(dbObject, erasing);
                }
            }

            public override DBObject DeepClone(DBObject dbObject, DBObject ownerObject, IdMapping idMap, bool isPrimary)
            {
                Told("DeepClone");
                return Base ? base.DeepClone(dbObject, ownerObject, idMap, isPrimary) : null;
            }
        }

        private sealed class Unwritten : ObjectOverrule
        {
            public override DBObject WblockClone(
                DBObject dbObject,
                RXObject ownerObject,
                IdMapping idMap,
                bool isPrimary
            ) => null;
        }

        private sealed class Moves : TransformOverrule
        {
            public List<string> Calls { get; } = new();

            public bool Base { get; set; } = true;

            public bool Refuses { get; set; }

            public Action<Entity, Matrix3d> After { get; set; }

            public override void TransformBy(Entity entity, Matrix3d transform)
            {
                Calls.Add("TransformBy");

                if (Refuses)
                {
                    throw new Exception(ErrorStatus.NotApplicable);
                }

                if (Base)
                {
                    base.TransformBy(entity, transform);
                    After?.Invoke(entity, transform);
                }
            }

            public override void Explode(Entity entity, DBObjectCollection entitySet)
            {
                Calls.Add("Explode");

                if (Refuses)
                {
                    throw new Exception(ErrorStatus.NotApplicable);
                }

                if (Base)
                {
                    base.Explode(entity, entitySet);
                }
                else
                {
                    entitySet.Add(new DBPoint(new Point3d(1, 2, 0)));
                }
            }
        }

        private sealed class Sizes : GeometryOverrule
        {
            public int Asked { get; private set; }

            public override Extents3d GetGeomExtents(Entity entity)
            {
                Asked++;
                Extents3d own = base.GetGeomExtents(entity);
                return new Extents3d(own.MinPoint, new Point3d(1000, 1000, 0));
            }
        }

        private sealed class Meets : GeometryOverrule
        {
            public override void IntersectWith(
                Entity entity,
                Entity ent,
                Intersect intType,
                Point3dCollection points,
                IntPtr thisGsMarker,
                IntPtr otherGsMarker
            )
            {
                base.IntersectWith(entity, ent, intType, points, thisGsMarker, otherGsMarker);
                points.Add(new Point3d(7, 7, 0));
            }
        }

        private sealed class Lists : PropertiesOverrule
        {
            public bool Base { get; set; } = true;

            public Action<string> Say { get; set; }

            public override void List(Entity entity)
            {
                Say("MYLIST-BEFORE");

                if (Base)
                {
                    base.List(entity);
                }

                Say("MYLIST-AFTER");
            }
        }

        private readonly List<(RXClass, Overrule)> _added = new();

        public override void Dispose()
        {
            foreach ((RXClass target, Overrule overrule) in _added)
            {
                Overrule.RemoveOverrule(target, overrule);
            }

            Overrule.Overruling = true;
            base.Dispose();
        }

        private T Add<T>(T overrule, Type target = null)
            where T : Overrule
        {
            RXClass of = RXObject.GetClass(target ?? typeof(Entity));
            Overrule.AddOverrule(of, overrule, false);
            _added.Add((of, overrule));
            return overrule;
        }

        private ObjectId Selected(Entity entity)
        {
            ObjectId id = Append(Db, entity);
            Document.Selection.Add(new[] { id.Handle.ToString() });
            return id;
        }

        private string Type(params string[] lines) => Tool.Type(Session, lines);

        private List<(double X, double Y)> Starts() =>
            Document
                .Database.ModelSpace.Where(e => !e.IsErased)
                .OfType<DxfLine>()
                .Select(l => (Math.Round(l.StartPoint.X, 6), Math.Round(l.StartPoint.Y, 6)))
                .ToList();

        [Fact]
        public void MoveOpensTheObjectForWriteAndClosesIt_AndAThrowOfOpenLeavesItWhereItIs()
        {
            Selected(NewLine(0));
            Objects o = Add(new Objects());
            Type("MOVE", "0,0", "0,5");
            Assert.Equal(new[] { "Open", "Close" }, o.Calls);
            Assert.Equal((0, 5), Starts().Single());

            o.Refuses = "Open";
            Selected(NewLine(1));
            Type("MOVE", "0,0", "0,5");
            Assert.Contains((0, 1), Starts());
        }

        [Fact]
        public void EraseIsRefusedByAThrowAlone_AndUndoneByU()
        {
            Selected(NewLine(0));
            Objects o = Add(new Objects { Refuses = "Erase" });
            Type("ERASE");
            Assert.Single(Starts());

            o.Refuses = null;
            o.Base = false;
            Document.Selection.Add(new[] { Document.Database.ModelSpace.First(e => !e.IsErased).Handle });
            Type("ERASE");
            Assert.Empty(Starts());
            Type("OOPS");
            Assert.Single(Starts());
            Assert.Contains("Unerase", o.Calls);
            Type("U", "U");
            Assert.Single(Starts());
        }

        [Fact]
        public void ATransactionsEraseThrowsWhatTheOverruleThrows_AndAnAbortIsToldAsCancel()
        {
            ObjectId id = Append(Db, NewLine(0));
            Objects o = Add(new Objects { Refuses = "Erase" });

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                var line = (Line)tr.GetObject(id, OpenMode.ForWrite);
                Assert.Equal(ErrorStatus.NotApplicable, Assert.Throws<Exception>(() => line.Erase()).ErrorStatus);
                Assert.False(line.IsErased);
            }

            Assert.Equal(new[] { "Open", "Erase", "Cancel", "Close" }, o.Calls);
        }

        [Fact]
        public void CopyClonesThroughTheOverrule_WithoutTheBaseNothingIsCopied()
        {
            Selected(NewLine(0));
            Objects o = Add(new Objects());
            Type("COPY", "0,0", "0,5", "");
            Assert.Contains("DeepClone", o.Calls);
            Assert.Equal(new[] { (0.0, 0.0), (0.0, 5.0) }, Starts());

            o.Base = false;
            Document.Selection.Add(new[] { Document.Database.ModelSpace.First(e => !e.IsErased).Handle });
            Type("COPY", "0,0", "0,9", "");
            Assert.Equal(2, Starts().Count);
        }

        [Fact]
        public void MoveAsksTransformBy_WithoutTheBaseOrWithAThrowTheObjectStays()
        {
            Selected(NewLine(0));
            Moves moves = Add(new Moves { Base = false });
            Type("MOVE", "0,0", "0,5");
            Assert.Equal(new[] { "TransformBy" }, moves.Calls);
            Assert.Equal((0, 0), Starts().Single());

            moves.Base = true;
            moves.Refuses = true;
            Document.Selection.Add(new[] { Document.Database.ModelSpace.First().Handle });
            Type("MOVE", "0,0", "0,5");
            Assert.Equal((0, 0), Starts().Single());

            moves.Refuses = false;
            Document.Selection.Add(new[] { Document.Database.ModelSpace.First().Handle });
            Type("MOVE", "0,0", "0,5");
            Assert.Equal((0, 5), Starts().Single());
            Type("U");
            Assert.Equal((0, 0), Starts().Single());
            Type("REDO");
            Assert.Equal((0, 5), Starts().Single());
        }

        [Fact]
        public void CopyMovesTheCopyThroughTransformBy_AndWhatTheToolWritesBesideIsUndoneWithTheMove()
        {
            ObjectId other = Append(Db, NewLine(100));
            Selected(NewLine(0));
            Moves moves = Add(
                new Moves
                {
                    After = (entity, _) =>
                    {
                        using Transaction tr = entity.Database.TransactionManager.StartTransaction();
                        ((Line)tr.GetObject(other, OpenMode.ForWrite)).ColorIndex = 1;
                        tr.Commit();
                    },
                },
                typeof(Line)
            );
            Type("COPY", "0,0", "0,5", "");
            Assert.Equal(new[] { "TransformBy" }, moves.Calls);
            Assert.Contains((0, 5), Starts());
            Assert.Equal(1, Line(Db, other).ColorIndex);

            moves.Calls.Clear();
            Type("U");
            Assert.Equal(256, Line(Db, other).ColorIndex);
            Assert.Equal(2, Starts().Count);
        }

        [Fact]
        public void AToolsTransformByGoesThroughTheOverrule_AndItsOwnCallInsideIsTheObjects()
        {
            ObjectId id = Append(Db, NewLine(0));
            Moves moves = Add(new Moves());
            moves.After = (entity, _) => entity.TransformBy(Matrix3d.Displacement(new Vector3d(1, 0, 0)));
            Change(Db, id, l => l.TransformBy(Matrix3d.Displacement(new Vector3d(0, 5, 0))));
            Assert.Equal(new[] { "TransformBy" }, moves.Calls);
            Assert.Equal(new Point3d(1, 5, 0), Line(Db, id).StartPoint);
        }

        [Fact]
        public void ExplodeAsksTheOverrule_WhatItAddsTakesTheObjectsPlace_AndAThrowLeavesIt()
        {
            Selected(NewLine(0));
            Moves moves = Add(new Moves { Refuses = true });
            Type("EXPLODE");
            Assert.Equal(new[] { "LINE" }, Entities());

            moves.Refuses = false;
            moves.Base = false;
            Document.Selection.Add(new[] { Document.Database.ModelSpace.First().Handle });
            Type("EXPLODE");
            Assert.Equal(new[] { "POINT" }, Entities());
            Type("U");
            Assert.Equal(new[] { "LINE" }, Entities());
        }

        [Fact]
        public void GeometricExtentsAsksTheOverrule_ZoomExtentsDoesNot()
        {
            ObjectId id = Append(Db, NewLine(0));
            Sizes sizes = Add(new Sizes());
            Assert.Equal(new Point3d(1000, 1000, 0), Line(Db, id).GeometricExtents.MaxPoint);
            Assert.Equal(1, sizes.Asked);
            Assert.Equal(10.0, Document.GetDisplay(Document.ModelSpace).Bounds.Width, 6);
        }

        [Fact]
        public void ListWritesTheToolsWordsAroundItsOwn()
        {
            Selected(NewLine(0));
            Lists lists = Add(new Lists { Say = words => Session.WriteCode("\n" + words) });
            string said = Type("LIST");
            int before = said.IndexOf("MYLIST-BEFORE", StringComparison.Ordinal);
            int line = said.IndexOf("LINE      Layer", StringComparison.Ordinal);
            int after = said.IndexOf("MYLIST-AFTER", StringComparison.Ordinal);
            Assert.True(before >= 0 && before < line && line < after, said);

            lists.Base = false;
            Document.Selection.Add(new[] { Document.Database.ModelSpace.First().Handle });
            said = Type("LIST");
            Assert.DoesNotContain("LINE      Layer", said);
            Assert.Contains("MYLIST-AFTER", said);
        }

        [Fact]
        public void IntersectWithAsksTheGeometryOverrule()
        {
            ObjectId one = Append(Db, NewLine(0));
            ObjectId two = Append(Db, new Line(new Point3d(5, -5, 0), new Point3d(5, 5, 0)));
            Add(new Meets());
            using Transaction tr = Db.TransactionManager.StartTransaction();
            var points = new Point3dCollection();
            ((Line)tr.GetObject(one, OpenMode.ForRead)).IntersectWith(
                (Line)tr.GetObject(two, OpenMode.ForRead),
                Intersect.OnBothOperands,
                points,
                IntPtr.Zero,
                IntPtr.Zero
            );
            Assert.Equal(new[] { new Point3d(5, 0, 0), new Point3d(7, 7, 0) }, points.Cast<Point3d>().ToArray());
        }

        [Fact]
        public void MirrorAndArrayCloneThroughTheOverruleAndMoveTheCopies()
        {
            Selected(NewLine(0));
            Objects objects = Add(new Objects());
            Moves moves = Add(new Moves());
            Type("MIRROR", "0,5", "10,5", "N");
            Assert.Equal(new[] { (0.0, 0.0), (0.0, 10.0) }, Starts());
            Assert.Contains("DeepClone", objects.Calls);
            Assert.Equal(new[] { "TransformBy" }, moves.Calls);

            Type("U");
            objects.Base = false;
            Document.Selection.Add(new[] { Document.Database.ModelSpace.First(e => !e.IsErased).Handle });
            Type("-ARRAY", "R", "1", "3", "20");
            Assert.Single(Starts());

            objects.Base = true;
            Document.Selection.Add(new[] { Document.Database.ModelSpace.First(e => !e.IsErased).Handle });
            Type("-ARRAY", "R", "1", "3", "20");
            Assert.Equal(new[] { (0.0, 0.0), (20.0, 0.0), (40.0, 0.0) }, Starts());
        }

        [Fact]
        public void WblockLeavesOutWhatTheOverruleDoesNotClone()
        {
            Selected(NewLine(0));
            Selected(new Circle(Point3d.Origin, Vector3d.ZAxis, 1));
            Add(new Unwritten(), typeof(Line));
            string path = Path.Combine(Path.GetTempPath(), "m24-" + Guid.NewGuid().ToString("N") + ".dxf");

            try
            {
                string said = Type("-WBLOCK", path, "", "0,0", "ALL", "");
                Assert.True(File.Exists(path), said);
                Assert.Equal(new[] { "CIRCLE" }, CadDocument.Open(path).Database.ModelSpace.Select(e => e.DxfName));
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Fact]
        public void DeepCloneObjectsOfAToolAsksTheOverrule()
        {
            ObjectId id = Append(Db, NewLine(0));
            Objects o = Add(new Objects { Base = false });
            var map = new IdMapping();
            Db.DeepCloneObjects(
                new ObjectIdCollection { id },
                SymbolUtilityServices.GetBlockModelSpaceId(Db),
                map,
                false
            );
            Assert.Equal(new[] { "LINE" }, Entities());
            Assert.Contains("DeepClone", o.Calls);
        }
    }
}

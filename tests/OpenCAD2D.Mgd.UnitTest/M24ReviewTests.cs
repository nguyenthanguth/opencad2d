using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Geometry;
using OpenCAD2D.Runtime;
using Xunit;
using Line = OpenCAD2D.DatabaseServices.Line;
using Point3d = OpenCAD2D.Geometry.Point3d;
using Vector3d = OpenCAD2D.Geometry.Vector3d;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>
    /// What the review of the overrules found: what a tool writes inside one while a command writes, and what AutoCAD 2021
    /// does with a tool that throws after the base, or explodes into nothing (m24/review1/q).
    /// </summary>
    [Collection(DrawingCollection.Name)]
    public sealed class M24ReviewTests : Drawings
    {
        private sealed class Moves : TransformOverrule
        {
            public Action<Entity> After { get; set; }

            public Action<DBObjectCollection> Exploding { get; set; }

            public override void TransformBy(Entity entity, Matrix3d transform)
            {
                base.TransformBy(entity, transform);
                After?.Invoke(entity);
            }

            public override void Explode(Entity entity, DBObjectCollection entitySet)
            {
                if (Exploding != null)
                {
                    Exploding(entitySet);
                }
                else
                {
                    base.Explode(entity, entitySet);
                }
            }
        }

        private sealed class Objects : ObjectOverrule
        {
            public Action<DBObject, bool> Erasing { get; set; }

            public bool ThrowsAfterClone { get; set; }

            public override void Erase(DBObject dbObject, bool erasing)
            {
                base.Erase(dbObject, erasing);
                Erasing?.Invoke(dbObject, erasing);
            }

            public override DBObject DeepClone(DBObject dbObject, DBObject ownerObject, IdMapping idMap, bool isPrimary)
            {
                DBObject made = base.DeepClone(dbObject, ownerObject, idMap, isPrimary);

                if (ThrowsAfterClone)
                {
                    throw new Runtime.Exception(ErrorStatus.NotApplicable);
                }

                return made;
            }
        }

        private readonly List<Overrule> _added = new();

        public override void Dispose()
        {
            foreach (Overrule overrule in _added)
            {
                Overrule.RemoveOverrule(RXObject.GetClass(typeof(Line)), overrule);
            }

            base.Dispose();
        }

        private T Add<T>(T overrule)
            where T : Overrule
        {
            Overrule.AddOverrule(RXObject.GetClass(typeof(Line)), overrule, false);
            _added.Add(overrule);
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

        // Every line of the drawing is found by its handle, and picked where it stands.
        private void AssertAllKnown()
        {
            Assert.All(Document.Database.ModelSpace.Where(e => !e.IsErased).OfType<DxfLine>(), line =>
            {
                Assert.Same(line, Document.FindEntity(line.Handle));
                Assert.Contains(
                    line.Handle,
                    Document
                        .GetPickIndex(Document.ModelSpace)
                        .Pick((line.StartPoint.X + line.EndPoint.X) / 2, (line.StartPoint.Y + line.EndPoint.Y) / 2, 0.1)
                );
            });
        }

        private string Append(Entity of, double y, bool commit)
        {
            using Transaction tr = of.Database.TransactionManager.StartTransaction();
            Line added = NewLine(y);
            Space(tr, of.Database, OpenMode.ForWrite).AppendEntity(added);
            tr.AddNewlyCreatedDBObject(added, true);

            string handle = added.Handle.ToString();

            if (commit)
            {
                tr.Commit();
            }

            return handle;
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void WhatAToolAppendsAsACommandMovesItsObjectIsKeptOrNotWithItsTransaction(bool commit)
        {
            Selected(NewLine(0));
            Add(new Moves { After = e => Append(e, 50, commit) });
            Type("MOVE", "0,0", "0,5");
            var after = commit ? new[] { (0.0, 5.0), (0.0, 50.0) } : new[] { (0.0, 5.0) };
            Assert.Equal(after, Starts());
            Assert.Equal(after.Length, Document.Database.ModelSpace.Count(e => !e.IsErased));
            AssertAllKnown();
            Type("U");
            Assert.Equal(new[] { (0.0, 0.0) }, Starts());
            Type("REDO");
            Assert.Equal(after, Starts());
            AssertAllKnown();
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void WhatAToolAppendsAsACommandErasesItsObjectIsKeptOrNotWithItsTransaction(bool commit)
        {
            Selected(NewLine(0));
            Add(new Objects { Erasing = (o, _) => Append((Entity)o, 50, commit) });
            Type("ERASE");
            var after = commit ? new[] { (0.0, 50.0) } : Array.Empty<(double, double)>();
            Assert.DoesNotContain("error in", string.Join("|", Session.History));
            Assert.Equal(after, Starts());
            AssertAllKnown();
            Type("U");
            Assert.Equal(new[] { (0.0, 0.0) }, Starts());
            Type("REDO");
            Assert.Equal(after, Starts());
            AssertAllKnown();
        }

        // A tool that erases another of the objects a command has yet to come to: the command passes it over.
        [Theory]
        [InlineData("MOVE", "0,0", "0,5")]
        [InlineData("COPY", "0,0", "0,5", "")]
        [InlineData("ROTATE", "0,0", "90")]
        [InlineData("ERASE")]
        [InlineData("-ARRAY", "R", "1", "3", "20")]
        [InlineData("MIRROR", "0,5", "10,5", "N")]
        [InlineData("STRETCH", "C", "20,200", "-20,-20", "", "0,0", "0,5")]
        public void AnObjectAToolErasesBeforeTheCommandComesToItIsPassedOver(params string[] typed)
        {
            ObjectId one = Selected(NewLine(0));
            ObjectId two = Selected(NewLine(100));

            void Other(Entity at)
            {
                using Transaction tr = at.Database.TransactionManager.StartTransaction();
                DBObject other = tr.GetObject(at.ObjectId == one ? two : one, OpenMode.ForWrite, true);

                if (!other.IsErased && (at.ObjectId == one || at.ObjectId == two))
                {
                    other.Erase();
                }

                tr.Commit();
            }

            Add(new Erases { Other = Other });

            if (typed[0] == "STRETCH")
            {
                Document.Selection.Clear();
            }

            string said = Type(typed);
            Assert.False(Session.IsRunning, said);
            Assert.DoesNotContain("Object reference", said);
            Type("U");
            Assert.Equal(new[] { (0.0, 0.0), (0.0, 100.0) }, Starts());
        }

        // A drag is previewed on a drawing of its own: what the tool writes into the entity's database stays there.
        [Fact]
        public void WhatAToolWritesBesideInADragsPreviewStaysOutOfTheDrawing()
        {
            ObjectId id = Selected(NewLine(0));
            var writes = new Grips();
            Add(writes);
            Assert.True(Session.StartGripEdit(new[] { new KeyValuePair<string, int>(id.Handle.ToString(), 0) }));
            byte[] before = State();
            Assert.NotEmpty(Session.Prompt.Preview.Items(new GeoPoint2(5, 9)));
            Assert.NotEmpty(Session.Prompt.Preview.Items(new GeoPoint2(7, 9)));
            Assert.True(writes.Moved > 0);
            Assert.Equal(before, State());
            Session.Escape();
        }

        private sealed class Grips : GripOverrule
        {
            public int Moved { get; private set; }

            public override void MoveGripPointsAt(Entity entity, IntegerCollection indices, Vector3d offset)
            {
                base.MoveGripPointsAt(entity, indices, offset);
                using Transaction tr = entity.Database.TransactionManager.StartTransaction();
                Line added = NewLine(50);
                Space(tr, entity.Database, OpenMode.ForWrite).AppendEntity(added);
                tr.AddNewlyCreatedDBObject(added, true);
                tr.Commit();
                Moved++;
            }

            public override void GetGripPoints(
                Entity entity,
                Point3dCollection gripPoints,
                IntegerCollection snapModes,
                IntegerCollection geometryIds
            )
            {
                base.GetGripPoints(entity, gripPoints, snapModes, geometryIds);
            }
        }

        private sealed class Erases : ObjectOverrule
        {
            public Action<Entity> Other { get; set; }

            private bool _done;

            public override void Open(DBObject dbObject, OpenMode mode)
            {
                base.Open(dbObject, mode);

                if (mode == OpenMode.ForWrite)
                {
                    Once((Entity)dbObject);
                }
            }

            public override DBObject DeepClone(DBObject dbObject, DBObject ownerObject, IdMapping idMap, bool isPrimary)
            {
                DBObject made = base.DeepClone(dbObject, ownerObject, idMap, isPrimary);
                Once((Entity)dbObject);
                return made;
            }

            private void Once(Entity at)
            {
                if (!_done)
                {
                    _done = true;
                    Other(at);
                }
            }
        }

        // What a tool wrote and aborted is taken back by reading the drawing anew: the command goes on with what it has.
        [Theory]
        [InlineData("MOVE", "0,0", "0,5")]
        [InlineData("ROTATE", "0,0", "90")]
        [InlineData("COPY", "0,0", "0,5", "")]
        [InlineData("-ARRAY", "R", "1", "3", "20")]
        public void ACommandGoesOnWithAllItsObjectsAfterAToolAbortsInsideEach(params string[] typed)
        {
            Selected(NewLine(0));
            Selected(NewLine(100));
            Type(typed);
            List<(double X, double Y)> plain = Starts();
            Type("U");

            Document.Selection.Add(
                Document.Database.ModelSpace.Where(e => !e.IsErased).Select(e => e.Handle).ToArray()
            );
            var opens = new Aborts { Append = e => Append(e, 500, false) };
            Add(opens);
            Type(typed);
            Assert.True(opens.Times > 0);
            Assert.Equal(plain, Starts());
            AssertAllKnown();

            // A handle given to what was aborted is not given again.
            Assert.DoesNotContain(Document.Database.ModelSpace.Where(e => !e.IsErased), e =>
                opens.Handles.Contains(e.Handle)
            );
            Type("U");
            Assert.Equal(new[] { (0.0, 0.0), (0.0, 100.0) }, Starts());
        }

        private sealed class Aborts : ObjectOverrule
        {
            public Func<Entity, string> Append { get; set; }

            public int Times { get; private set; }

            public HashSet<string> Handles { get; } = new();

            public override void Open(DBObject dbObject, OpenMode mode)
            {
                base.Open(dbObject, mode);

                if (mode == OpenMode.ForWrite)
                {
                    Wrote((Entity)dbObject);
                }
            }

            // Before the base and after it.
            public override DBObject DeepClone(DBObject dbObject, DBObject ownerObject, IdMapping idMap, bool isPrimary)
            {
                Wrote((Entity)dbObject);
                DBObject made = base.DeepClone(dbObject, ownerObject, idMap, isPrimary);
                Wrote((Entity)dbObject);
                return made;
            }

            private void Wrote(Entity at)
            {
                Times++;
                Handles.Add(Append(at));
            }
        }

        // An ObjectOverrule that only calls the base leaves a copy as it is made with none: a table turned, to the byte.
        [Fact]
        public void ACopyWithAnObjectOverruleIsTheCopyMadeWithNone()
        {
            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                var table = new Table();
                table.SetDatabaseDefaults(Db);
                table.TableStyle = Db.Tablestyle;
                table.SetSize(3, 2);
                table.SetRowHeight(8);
                table.SetColumnWidth(20);
                table.Position = new Point3d(100, 50, 0);
                Space(tr, Db, OpenMode.ForWrite).AppendEntity(table);
                tr.AddNewlyCreatedDBObject(table, true);
                table.Cells[1, 0].TextString = "abc";
                table.GenerateLayout();
                tr.Commit();
            }

            string handle = Document.Database.ModelSpace.Single().Handle;

            string Turned()
            {
                Document.Selection.Add(new[] { handle });
                Type("MIRROR", "0,0", "10,3", "N");
                return StateButTheSeed();
            }

            // Once before, so that both are measured from the same state: after a MIRROR and U.
            Turned();
            Type("U");
            string plain = Turned();
            Type("U");
            var objects = new Objects();
            Overrule.AddOverrule(RXObject.GetClass(typeof(Entity)), objects, false);

            try
            {
                Assert.Equal(plain.Split('\n').Length, Turned().Split('\n').Length);
            }
            finally
            {
                Overrule.RemoveOverrule(RXObject.GetClass(typeof(Entity)), objects);
            }
        }

        // AutoCAD 2021 keeps the copy where its source stands.
        [Fact]
        public void ACopyWhoseDeepCloneThrowsAfterTheBaseStaysAtItsSource()
        {
            Selected(NewLine(0));
            Add(new Objects { ThrowsAfterClone = true });
            Type("COPY", "0,0", "0,5", "");
            Assert.Equal(new[] { (0.0, 0.0), (0.0, 0.0) }, Starts());
            Type("U");
            Assert.Equal(new[] { (0.0, 0.0) }, Starts());
        }

        // AutoCAD 2021 erases the source of an EXPLODE whose set the overrule left empty.
        [Fact]
        public void AnExplodeThatAddsNothingErasesItsSource()
        {
            Selected(NewLine(0));
            Add(new Moves { Exploding = _ => { } });
            Type("EXPLODE");
            Assert.Empty(Starts());
            Type("U");
            Assert.Equal(new[] { (0.0, 0.0) }, Starts());
        }

        // As in AutoCAD 2021, a tool that moves its partner is asked again for the partner, and for itself by the partner.
        [Fact]
        public void TwoObjectsThatMoveEachOtherGoAsFarAsTheToolLetsThem()
        {
            ObjectId one = Selected(NewLine(0));
            ObjectId two = Append(Db, NewLine(100));
            int depth = 0;
            Add(
                new Moves
                {
                    After = e =>
                    {
                        if (++depth > 6)
                        {
                            return;
                        }

                        using Transaction tr = e.Database.TransactionManager.StartTransaction();
                        var other = (Entity)tr.GetObject(e.ObjectId == one ? two : one, OpenMode.ForWrite);
                        other.TransformBy(Matrix3d.Displacement(new Vector3d(0, 5, 0)));
                        tr.Commit();
                    },
                }
            );
            Type("MOVE", "0,0", "0,5");
            Assert.Equal(new[] { (0.0, 20.0), (0.0, 115.0) }, Starts());
        }

        // AutoCAD 2021 asks such a tool without end; here the app must not die of it.
        [Fact]
        public void TwoObjectsThatEraseEachOtherWithoutEndAreStoppedNotCrashed()
        {
            ObjectId one = Selected(NewLine(0));
            ObjectId two = Append(Db, NewLine(100));
            Add(
                new Objects
                {
                    Erasing = (o, erasing) =>
                    {
                        using Transaction tr = o.Database.TransactionManager.StartTransaction();
                        DBObject other = tr.GetObject(o.ObjectId == one ? two : one, OpenMode.ForWrite, true);

                        if (other.IsErased != erasing)
                        {
                            other.Erase(erasing);
                        }

                        tr.Commit();
                    },
                }
            );
            Type("ERASE");
            Assert.False(Session.IsRunning);
            Type("U");
            Assert.Equal(new[] { (0.0, 0.0), (0.0, 100.0) }, Starts());
        }
    }
}

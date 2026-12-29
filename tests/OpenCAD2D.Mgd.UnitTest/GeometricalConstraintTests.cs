using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Geometry;
using OpenCAD2D.Runtime;
using Xunit;
using Exception = OpenCAD2D.Runtime.Exception;
using Kind = OpenCAD2D.DatabaseServices.GeometricalConstraint.ConstraintType;
using Path = System.IO.Path;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>
    /// Geometric constraints of tools as measured in AutoCAD 2021 (m15's part3/q/Cons3.cs and Cons4.cs): what moves at the
    /// evaluation, what is refused and what is read back.
    /// </summary>
    [Collection(DrawingCollection.Name)]
    public sealed class GeometricalConstraintTests : Drawings
    {
        private static void Refused(ErrorStatus status, Action act) =>
            Assert.Equal(status, Assert.Throws<Exception>(act).ErrorStatus);

        // As the well known sample: the group of the space, found or made.
        private static Assoc2dConstraintGroup Group(Transaction tr, Database db, ObjectId space)
        {
            ObjectId networkId = AssocNetwork.GetInstanceFromObject(space, true, true, "");
            var network = (AssocNetwork)tr.GetObject(networkId, OpenMode.ForWrite);

            foreach (ObjectId action in network.GetActions)
            {
                if (action.ObjectClass == RXObject.GetClass(typeof(Assoc2dConstraintGroup)))
                {
                    return (Assoc2dConstraintGroup)tr.GetObject(action, OpenMode.ForWrite);
                }
            }

            var group = new Assoc2dConstraintGroup(new Plane(Point3d.Origin, Vector3d.ZAxis));
            ObjectId id = db.AddDBObject(group);
            tr.AddNewlyCreatedDBObject(group, true);
            network.AddAction(id, true);
            return group;
        }

        private static ObjectId Model(Transaction tr, Database db) =>
            ((BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead))[BlockTableRecord.ModelSpace];

        private static FullSubentityPath Path3(Entity entity, SubentityType type, int k)
        {
            IntPtr pointer = entity.QueryX(RXObject.GetClass(typeof(AssocPersSubentityIdPE)));
            var parts = (AssocPersSubentityIdPE)AssocPersSubentityIdPE.Create(pointer, false);
            return new FullSubentityPath(new[] { entity.ObjectId }, parts.GetAllSubentities(entity, type)[k]);
        }

        private static FullSubentityPath Edge(Entity entity, int k = 0) => Path3(entity, SubentityType.Edge, k);

        private static FullSubentityPath Vertex(Entity entity, int k) => Path3(entity, SubentityType.Vertex, k);

        private static ConstrainedGeometry Take(Assoc2dConstraintGroup group, FullSubentityPath path)
        {
            try
            {
                return group.GetConstrainedGeometry(path, false);
            }
            catch (Exception missing) when (missing.ErrorStatus == ErrorStatus.NotApplicable)
            {
                return group.AddConstrainedGeometry(path);
            }
        }

        private static string F(double d) => (Math.Round(d, 4) + 0.0).ToString(CultureInfo.InvariantCulture);

        private static string Show(DBObject found) =>
            found switch
            {
                Line l => F(l.StartPoint.X) + "," + F(l.StartPoint.Y) + " " + F(l.EndPoint.X) + "," + F(l.EndPoint.Y),
                Circle c => F(c.Center.X) + "," + F(c.Center.Y) + " r" + F(c.Radius),
                Polyline p => string.Join(
                    " ",
                    Enumerable
                        .Range(0, p.NumberOfVertices)
                        .Select(i => F(p.GetPoint3dAt(i).X) + "," + F(p.GetPoint3dAt(i).Y))
                ),
                _ => found.GetType().Name,
            };

        private string Now(ObjectId id)
        {
            using Transaction tr = Db.TransactionManager.StartTransaction();
            return Show(tr.GetObject(id, OpenMode.ForRead));
        }

        private static Line L(double x1, double y1, double x2, double y2) =>
            new(new Point3d(x1, y1, 0), new Point3d(x2, y2, 0));

        private static Circle C(double x, double y, double r) => new(new Point3d(x, y, 0), Vector3d.ZAxis, r);

        // AutoCAD 2021 turns such a line about its end and keeps its length of 200; the point's line keeps its own end.
        [Fact]
        public void ATangentLine_AndALineBroughtOntoAPoint_KeepTheirLength()
        {
            ObjectId line = Append(Db, L(0, 0, 200, 0));
            ObjectId circle = Append(Db, C(100, 60, 20));
            Constrain(Kind.Tangent, new[] { line, circle }, First, Second);
            // The point's line added first: the other is brought to the point.
            ObjectId point = Append(Db, L(50, 550, 90, 600));
            ObjectId on = Append(Db, L(0, 500, 100, 500));
            Constrain(Kind.Coincident, new[] { point, on }, e => Vertex(e[0], 0), Second);
            Evaluate();
            Assert.Equal(("13.3952,71.9629 200,0", "100,60 r20"), (Now(line), Now(circle)));
            Assert.Equal(("29.2893,570.7107 100,500", "50,550 90,600"), (Now(on), Now(point)));
        }

        // As AutoCAD 2021 with one constraint in the group: the circle added first is the one that moves.
        [Fact]
        public void APointOnACircle_AndTwoCircles_MoveAsAutoCadMovesThem()
        {
            ObjectId circle = Append(Db, C(0, 0, 30));
            ObjectId point = Append(Db, L(50, 50, 90, 100));
            Constrain(Kind.Coincident, new[] { circle, point }, e => Vertex(e[1], 0), First);
            ObjectId one = Append(Db, C(0, 1300, 30));
            ObjectId two = Append(Db, C(100, 1310, 20));
            Constrain(Kind.Tangent, new[] { one, two }, Second, First);
            Evaluate();
            Assert.Equal(("0,0 r30", "21.2132,21.2132 90,100"), (Now(circle), Now(point)));
            Assert.Equal("100,1310 r20", Now(two));
            Assert.StartsWith("50.2481,1305.0248 r30", Now(one));
        }

        // AutoCAD 2021 solves a constraint that waits in a drawing it opens; here the next evaluation does.
        [Theory]
        [InlineData("a.dxf")]
        [InlineData("a.dwg")]
        public void AConstraintSavedBeforeItsEvaluation_IsMetAtTheNextOneOfTheDrawingOpened(string name)
        {
            ObjectId line = Append(Db, L(0, 0, 100, 10));
            Constrain(Kind.Horizontal, new[] { line }, First);
            string folder = Directory.CreateTempSubdirectory("m15").FullName;

            try
            {
                string file = Path.Combine(folder, name);

                if (name.EndsWith("dxf", StringComparison.Ordinal))
                {
                    Db.DxfOut(file, 16, DwgVersion.AC1032);
                }
                else
                {
                    Db.SaveAs(file, DwgVersion.AC1032);
                }

                using var read = new Database(false, true);

                if (name.EndsWith("dxf", StringComparison.Ordinal))
                {
                    read.DxfIn(file, null);
                }
                else
                {
                    read.ReadDwgFile(file, FileOpenMode.OpenForReadAndAllShare, false, null);
                }

                Assert.True(AssocManager.EvaluateTopLevelNetwork(read, null, 0));
                using Transaction tr = read.TransactionManager.StartTransaction();
                var space = (BlockTableRecord)tr.GetObject(Model(tr, read), OpenMode.ForRead);
                Assert.Equal(
                    "-0.4988,10 100,10",
                    Show(tr.GetObject(space.Cast<ObjectId>().Single(), OpenMode.ForRead))
                );
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        // The evaluation taken back, by an abort or by U and done again: the constraint waits still and is solved anew.
        [Fact]
        public void AnEvaluationTakenBack_LeavesTheConstraintToTheNextOne()
        {
            ObjectId line = Append(Db, L(0, 0, 100, 10));
            Constrain(Kind.Horizontal, new[] { line }, First);

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                Evaluate();
                tr.Abort();
            }

            Assert.Equal("0,0 100,10", Now(line));
            Evaluate();
            Assert.Equal("-0.4988,10 100,10", Now(line));
            Assert.True(Document.Undo());
            Assert.True(Document.Undo());
            Evaluate();
            Assert.Equal("0,0 100,10", Now(line));
            Assert.True(Document.Redo());
            Evaluate();
            Assert.Equal("-0.4988,10 100,10", Now(line));
        }

        // AutoCAD 2021 keeps a second group's constraints in that group; this would put them into the first.
        [Fact]
        public void ASecondGroupOfASpaceIsRefused()
        {
            using Transaction tr = Db.TransactionManager.StartTransaction();
            Assoc2dConstraintGroup first = Group(tr, Db, Model(tr, Db));
            var network = (AssocNetwork)
                tr.GetObject(AssocNetwork.GetInstanceFromObject(Model(tr, Db), true, true, ""), OpenMode.ForWrite);
            var second = new Assoc2dConstraintGroup(new Plane(Point3d.Origin, Vector3d.ZAxis));
            ObjectId id = Db.AddDBObject(second);
            tr.AddNewlyCreatedDBObject(second, true);
            Refused(ErrorStatus.NotImplementedYet, () => network.AddAction(id, true));
            Assert.Equal(first.ObjectId, Assert.Single(network.GetActions.Cast<ObjectId>()));
        }

        // As AutoCAD 2021 at the evaluation, shown or in the background: what a line erased or taken out of the plane was
        // tied by goes.
        [Theory]
        [InlineData(false, false)]
        [InlineData(false, true)]
        [InlineData(true, false)]
        [InlineData(true, true)]
        public void ALineErasedOrTakenOutOfThePlane_LosesItsConstraints(bool background, bool erased)
        {
            using Database other = background ? new Database(true, true) : null;
            Database db = other ?? Db;
            ObjectId a = Append(db, L(0, 0, 100, 10));
            ObjectId b = Append(db, L(0, 50, 80, 80));

            using (Transaction tr = db.TransactionManager.StartTransaction())
            {
                Assoc2dConstraintGroup group = Group(tr, db, Model(tr, db));
                var one = (Line)tr.GetObject(a, OpenMode.ForRead);
                var two = (Line)tr.GetObject(b, OpenMode.ForRead);
                group.AddGeometricalConstraint(Kind.Parallel, new[] { Take(group, Edge(two)), Take(group, Edge(one)) });
                group.AddGeometricalConstraint(Kind.Horizontal, new[] { Take(group, Edge(two)) });
                tr.Commit();
            }

            AssocManager.EvaluateTopLevelNetwork(db, null, 0);

            using (Transaction tr = db.TransactionManager.StartTransaction())
            {
                var one = (Line)tr.GetObject(a, OpenMode.ForWrite);

                if (erased)
                {
                    one.Erase();
                }
                else
                {
                    one.TransformBy(Matrix3d.Displacement(new Vector3d(0, 0, 5)));
                }

                tr.Commit();
            }

            AssocManager.EvaluateTopLevelNetwork(db, null, 0);

            using (Transaction tr = db.TransactionManager.StartTransaction())
            {
                var network = (AssocNetwork)
                    tr.GetObject(AssocNetwork.GetInstanceFromObject(Model(tr, db), false, true, ""), OpenMode.ForRead);
                GeometricalConstraint[] left = network
                    .GetActions.Cast<ObjectId>()
                    .SelectMany(id => ((Assoc2dConstraintGroup)tr.GetObject(id, OpenMode.ForRead)).Constraints)
                    .Where(c => !c.IsImplied)
                    .ToArray();
                Assert.IsType<HorizontalConstraint>(Assert.Single(left));
            }
        }

        // AutoCAD 2021 refuses a part given twice; written so, its AUDIT counts an error and the constraint is dropped.
        [Theory]
        [InlineData(0, 1, 1)]
        [InlineData(0, 1, 0)]
        [InlineData(0, 0, 1)]
        public void SymmetricTakesThreeDifferentParts(int first, int second, int axis)
        {
            ObjectId[] lines = { Append(Db, L(0, 0, 40, 40)), Append(Db, L(100, 10, 150, 80)) };
            using Transaction tr = Db.TransactionManager.StartTransaction();
            Assoc2dConstraintGroup group = Group(tr, Db, Model(tr, Db));
            ConstrainedGeometry[] parts = new[] { first, second, axis }
                .Select(i => Take(group, Edge((Entity)tr.GetObject(lines[i], OpenMode.ForRead))))
                .ToArray();
            Refused(ErrorStatus.InvalidInput, () => group.AddGeometricalConstraint(Kind.Symmetric, parts));
        }

        // Three solves are written once: a line the second would leave some 6E-8 from where the third moved a point to is
        // written too. AutoCAD 2021's AUDIT counts the constraint of a point left off by more than rounding.
        [Fact]
        public void ConstraintsEvaluatedTogether_AreEachMetToRounding()
        {
            using Database db = new Database(true, true);
            var polyline = new Polyline();
            double[] at = { 93.4, 504.1, 163.5, 563.4, 219.6, 512.9, 345.1, 479.8, 249.8, 521.8 };

            for (int i = 0; i < 5; i++)
            {
                polyline.AddVertexAt(i, new Point2d(at[2 * i], at[2 * i + 1]), 0, 0, 0);
            }

            ObjectId path = Append(db, polyline);
            ObjectId arc = Append(db, new Arc(new Point3d(9.4, 101.9, 0), 11.2, 0, 2.2));
            ObjectId line = Append(db, L(76.4, 115.3, 487.6, 178.7));

            using (Transaction tr = db.TransactionManager.StartTransaction())
            {
                var one = (Line)tr.GetObject(line, OpenMode.ForRead);
                var two = (Polyline)tr.GetObject(path, OpenMode.ForRead);
                var three = (Arc)tr.GetObject(arc, OpenMode.ForRead);
                Assoc2dConstraintGroup group = Group(tr, db, Model(tr, db));
                // The polyline first, so that the line comes to its point.
                Take(group, Edge(two, 3));
                Take(group, Edge(one));
                Take(group, Edge(three));
                ConstrainedGeometry end = group.GetConstrainedGeometry(Vertex(two, 8), false);
                group.AddGeometricalConstraint(Kind.Fix, new[] { group.GetConstrainedGeometry(Vertex(one, 0), false) });
                group.AddGeometricalConstraint(
                    Kind.Coincident,
                    new[] { end, group.GetConstrainedGeometry(Edge(one), false) }
                );
                group.AddGeometricalConstraint(
                    Kind.Coincident,
                    new[] { end, group.GetConstrainedGeometry(Vertex(three, 0), false) }
                );
                tr.Commit();
            }

            AssocManager.EvaluateTopLevelNetwork(db, null, 0);

            using (Transaction tr = db.TransactionManager.StartTransaction())
            {
                var one = (Line)tr.GetObject(line, OpenMode.ForRead);
                Point3d end = ((Polyline)tr.GetObject(path, OpenMode.ForRead)).GetPoint3dAt(4);
                Assert.Equal(0.0, one.GetClosestPointTo(end, true).DistanceTo(end), 10);
            }
        }

        // AutoCAD 2021 brings the line to the centre of a circle, whichever was added first.
        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void ALineTiedToACircle_MovesToIt(bool circleFirst)
        {
            ObjectId line = Append(Db, L(0, 0, 100, 0));
            ObjectId circle = Append(Db, C(50, 50, 10));
            ObjectId[] ids = circleFirst ? new[] { circle, line } : new[] { line, circle };
            Func<Entity[], FullSubentityPath> centre = e => Vertex(e[circleFirst ? 0 : 1], 0);
            Constrain(Kind.Coincident, ids, centre, circleFirst ? Second : First);
            Evaluate();
            Assert.Equal(("29.2893,70.7107 100,0", "50,50 r10"), (Now(line), Now(circle)));
        }

        // Adds a constraint on what the makers give of the entities, in one transaction.
        private void Constrain(Kind kind, IReadOnlyList<ObjectId> ids, params Func<Entity[], FullSubentityPath>[] parts)
        {
            using Transaction tr = Db.TransactionManager.StartTransaction();
            Entity[] entities = ids.Select(id => (Entity)tr.GetObject(id, OpenMode.ForRead)).ToArray();
            Assoc2dConstraintGroup group = Group(tr, Db, Model(tr, Db));

            // The edges first, then what of them the constraint ties.
            foreach (Entity entity in entities)
            {
                Take(group, Edge(entity));
            }

            ConstrainedGeometry[] geometry = parts
                .Select(p => group.GetConstrainedGeometry(p(entities), false))
                .ToArray();
            Assert.NotNull(group.AddGeometricalConstraint(kind, geometry));
            tr.Commit();
        }

        private void Evaluate() => Assert.True(AssocManager.EvaluateTopLevelNetwork(Db, null, 0));

        private static readonly Func<Entity[], FullSubentityPath> First = e => Edge(e[0]);
        private static readonly Func<Entity[], FullSubentityPath> Second = e => Edge(e[1]);
        private static readonly Func<Entity[], FullSubentityPath> Third = e => Edge(e[2]);

        [Fact]
        public void AHorizontalConstraintMovesAtTheEvaluation_AndKeepsTheLinesEnd()
        {
            ObjectId line = Append(Db, L(0, 0, 100, 10));
            Constrain(Kind.Horizontal, new[] { line }, First);
            Assert.Equal("0,0 100,10", Now(line));
            Evaluate();
            Assert.Equal("-0.4988,10 100,10", Now(line));
            Assert.True(Document.Undo());
            Assert.Equal("0,0 100,10", Now(line));
            Assert.True(Document.Redo());
            Assert.Equal("-0.4988,10 100,10", Now(line));
        }

        [Fact]
        public void AVerticalConstraintKeepsTheLinesEndToo()
        {
            ObjectId line = Append(Db, L(0, 100, 10, 200));
            Constrain(Kind.Vertical, new[] { line }, First);
            Evaluate();
            Assert.Equal("10,99.5012 10,200", Now(line));
        }

        // AutoCAD 2021 keeps the line added first and turns the other about its end, in whichever order the constraint
        // names them (m15's review4, q/Ord.cs: one constraint in the group).
        [Theory]
        [InlineData(Kind.Parallel, "0,0 100,0", "0,50 80,80", "-5.44,80 80,80")]
        [InlineData(Kind.Perpendicular, "0,0 100,0", "20,20 90,60", "90,-20.6226 90,60")]
        [InlineData(Kind.Collinear, "0,0 100,0", "150,30 250,50", "150,0 251.9804,0")]
        [InlineData(Kind.EqualLength, "0,0 100,0", "0,50 60,80", "-29.4427,35.2786 60,80")]
        public void TwoLines_MoveTheOneAddedLater(Kind kind, string one, string two, string moved)
        {
            foreach (bool namedFirst in new[] { true, false })
            {
                ObjectId a = Append(Db, Read(one));
                ObjectId b = Append(Db, Read(two));
                Constrain(kind, new[] { a, b }, namedFirst ? First : Second, namedFirst ? Second : First);
                Assert.Equal((one, two), (Now(a), Now(b)));
                Evaluate();
                Assert.Equal((one, moved), (Now(a), Now(b)));
            }
        }

        private static Line Read(string points)
        {
            double[] n = points.Split(' ', ',').Select(s => double.Parse(s, CultureInfo.InvariantCulture)).ToArray();
            return L(n[0], n[1], n[2], n[3]);
        }

        [Fact]
        public void Coincident_MovesTheSecondPoint()
        {
            ObjectId a = Append(Db, L(0, 0, 100, 0));
            ObjectId b = Append(Db, L(130, 20, 200, 60));
            Constrain(Kind.Coincident, new[] { a, b }, e => Vertex(e[0], 1), e => Vertex(e[1], 0));
            Evaluate();
            Assert.Equal(("0,0 100,0", "100,0 200,60"), (Now(a), Now(b)));
        }

        [Fact]
        public void APointOnALine_MovesWhatWasAddedLater()
        {
            ObjectId a = Append(Db, L(0, 0, 100, 0));
            ObjectId b = Append(Db, L(50, 50, 90, 100));
            Constrain(Kind.Coincident, new[] { a, b }, e => Vertex(e[1], 0), First);
            Evaluate();
            // AutoCAD 2021 keeps the line added first and brings the point to it.
            Assert.Equal(("0,0 100,0", "50,0 90,100"), (Now(a), Now(b)));
        }

        // The other end stays, as AutoCAD 2021's tool constraint leaves it; its GCHORIZONTAL command carries the line.
        [Fact]
        public void TwoPointsLevel_MoveTheSecond()
        {
            ObjectId a = Append(Db, L(0, 0, 40, 30));
            ObjectId b = Append(Db, L(100, 50, 140, 100));
            Constrain(Kind.Horizontal, new[] { a, b }, e => Vertex(e[0], 1), e => Vertex(e[1], 0));
            Evaluate();
            Assert.Equal(("0,0 40,30", "100,30 140,100"), (Now(a), Now(b)));
        }

        [Fact]
        public void Concentric_AndEqualRadius_ChangeTheFirstCircle()
        {
            ObjectId a = Append(Db, C(0, 0, 30));
            ObjectId b = Append(Db, C(50, 20, 10));
            Constrain(Kind.Concentric, new[] { a, b }, First, Second);
            Evaluate();
            Assert.Equal(("50,20 r30", "50,20 r10"), (Now(a), Now(b)));
            Constrain(Kind.EqualRadius, new[] { a, b }, First, Second);
            Evaluate();
            Assert.Equal(("50,20 r10", "50,20 r10"), (Now(a), Now(b)));
        }

        [Fact]
        public void Tangent_MovesWhatIsGivenFirst()
        {
            ObjectId line = Append(Db, L(0, 0, 200, 0));
            ObjectId circle = Append(Db, C(100, 60, 20));
            Constrain(Kind.Tangent, new[] { line, circle }, First, Second);
            Evaluate();
            Assert.Equal("100,60 r20", Now(circle));

            using Transaction tr = Db.TransactionManager.StartTransaction();
            var moved = (Line)tr.GetObject(line, OpenMode.ForRead);
            var centre = new Point3d(100, 60, 0);
            Assert.Equal(20, moved.GetClosestPointTo(centre, true).DistanceTo(centre), 6);
        }

        [Fact]
        public void Symmetric_MovesTheSecondOntoTheMirror()
        {
            ObjectId a = Append(Db, L(0, 0, 40, 40));
            ObjectId b = Append(Db, L(100, 10, 150, 80));
            ObjectId axis = Append(Db, L(60, -20, 60, 150));
            Constrain(Kind.Symmetric, new[] { a, b, axis }, First, Second, Third);
            Evaluate();
            Assert.Equal(("0,0 40,40", "60,-20 60,150"), (Now(a), Now(axis)));

            using Transaction tr = Db.TransactionManager.StartTransaction();
            var moved = (Line)tr.GetObject(b, OpenMode.ForRead);
            // Both ends on the mirror image of the first, y = 120 - x.
            Assert.Equal(120, moved.StartPoint.X + moved.StartPoint.Y, 6);
            Assert.Equal(120, moved.EndPoint.X + moved.EndPoint.Y, 6);
        }

        [Fact]
        public void AFixedLineStays_AndNothingElseMoves()
        {
            ObjectId a = Append(Db, L(0, 0, 100, 10));
            Constrain(Kind.Fix, new[] { a }, First);
            Evaluate();
            Assert.Equal("0,0 100,10", Now(a));
        }

        [Fact]
        public void TheGroupIsReadBack_AsAutoCadListsIt()
        {
            ObjectId line = Append(Db, L(0, 0, 100, 10));
            using Transaction tr = Db.TransactionManager.StartTransaction();
            var entity = (Line)tr.GetObject(line, OpenMode.ForRead);
            Assoc2dConstraintGroup group = Group(tr, Db, Model(tr, Db));
            Assert.Empty(group.ConstrainedGeometries);
            Assert.Empty(group.Constraints);
            Assert.Equal("AcDbAssocNetwork", group.OwnerId.ObjectClass.Name);
            Assert.Equal("AcDbAssoc2dConstraintGroup", group.ObjectId.ObjectClass.Name);

            Refused(ErrorStatus.NotApplicable, () => group.GetConstrainedGeometry(Edge(entity), false));
            Refused(ErrorStatus.InvalidInput, () => group.AddConstrainedGeometry(Vertex(entity, 0)));
            Refused(ErrorStatus.InvalidInput, () =>
                group.AddGeometricalConstraint(Kind.Horizontal, new[] { Edge(entity) })
            );
            ConstrainedGeometry held = group.AddConstrainedGeometry(Edge(entity));
            Refused(ErrorStatus.AlreadyInGroup, () => group.AddConstrainedGeometry(Edge(entity)));
            Assert.IsType<ConstrainedBoundedLine>(held);
            Assert.Single(group.ConstrainedGeometries);

            GeometricalConstraint made = group.AddGeometricalConstraint(Kind.Horizontal, new[] { Edge(entity) });
            Assert.IsType<HorizontalConstraint>(made);
            Assert.Equal((8u, 1u), (made.NodeId, held.NodeId));
            Assert.Equal(1u, Assert.Single(made.ConnectedGeometries).NodeId);
            Refused(ErrorStatus.AlreadyInGroup, () => group.AddGeometricalConstraint(Kind.Horizontal, new[] { held }));
            Refused((ErrorStatus)20082, () => group.AddGeometricalConstraint(Kind.Vertical, new[] { held }));
            Refused(ErrorStatus.InvalidInput, () => group.AddGeometricalConstraint(Kind.Parallel, new[] { held }));

            Assert.Equal(
                new[] { "ConstrainedBoundedLine#1", "ConstrainedImplicitPoint#2", "ConstrainedImplicitPoint#4" },
                group.ConstrainedGeometries.Select(g => g.GetType().Name + "#" + g.NodeId)
            );
            Assert.Equal(
                new[]
                {
                    "PointCurveConstraint#3 2,1 True",
                    "PointCurveConstraint#5 4,1 True",
                    "HorizontalConstraint#8 1 False",
                },
                group.Constraints.Select(c =>
                    c.GetType().Name
                    + "#"
                    + c.NodeId
                    + " "
                    + string.Join(",", c.ConnectedGeometries.Select(g => g.NodeId))
                    + " "
                    + c.IsImplied
                )
            );
            var end = (ConstrainedImplicitPoint)group.GetConstrainedGeometry(Vertex(entity, 1), false);
            Assert.Equal(
                (ImplicitPointType.EndImplicit, new Point3d(100, 10, 0), 1u),
                (end.PointType, end.Point, end.ConstrainedCurveId)
            );
            Assert.Equal(Vertex(entity, 1), Assert.Single(end.FullSubentityPaths));
            var bounded = (ConstrainedBoundedLine)group.ConstrainedGeometries[0];
            Assert.Equal(new Point3d(100, 10, 0), bounded.EndPoint);
            Assert.Equal(2, bounded.ConstrainedImplicitPoints.Length);

            Refused(ErrorStatus.NotApplicable, () => group.DeleteConstraint(group.Constraints[0]));
            group.DeleteConstraint(made);
            Assert.DoesNotContain(group.Constraints, c => c is HorizontalConstraint);
            Assert.False(group.IsErased);

            // The group is still there to take another.
            Assert.IsType<VerticalConstraint>(
                group.AddGeometricalConstraint(Kind.Vertical, new[] { Take(group, Edge(entity)) })
            );
            tr.Commit();
        }

        [Fact]
        public void APolylinesPartsAreNumberedAsAutoCadNumbersThem()
        {
            var polyline = new Polyline();
            polyline.AddVertexAt(0, new Point2d(0, 0), 0, 0, 0);
            polyline.AddVertexAt(1, new Point2d(100, 10), 0.5, 0, 0);
            polyline.AddVertexAt(2, new Point2d(120, 90), 0, 0, 0);
            ObjectId id = Append(Db, polyline);
            using Transaction tr = Db.TransactionManager.StartTransaction();
            var entity = (Polyline)tr.GetObject(id, OpenMode.ForRead);
            var parts = new AssocPersSubentityIdPE();
            Assert.Equal(
                new long[] { 1, 2 },
                parts.GetAllSubentities(entity, SubentityType.Edge).Select(p => (long)p.IndexPtr)
            );
            SubentityId[] vertices = parts.GetAllSubentities(entity, SubentityType.Vertex);
            Assert.Equal(new long[] { 1, 10000001, 2, 1000002, 10000002, 3 }, vertices.Select(p => (long)p.IndexPtr));
            Assert.Equal(new Point3d(120, 90, 0), parts.GetVertexSubentityGeometry(entity, vertices[5]));

            var line = L(0, 0, 100, 10);
            Assert.Equal(IntPtr.Zero, line.QueryX(RXObject.GetClass(typeof(Line))));
        }

        [Fact]
        public void ALockedLayerAndAnotherSpaceAreRefused()
        {
            ObjectId line = Append(Db, L(0, 0, 100, 10));
            using Transaction tr = Db.TransactionManager.StartTransaction();
            var layers = (LayerTable)tr.GetObject(Db.LayerTableId, OpenMode.ForWrite);
            var layer = new LayerTableRecord { Name = "LK" };
            layers.Add(layer);
            tr.AddNewlyCreatedDBObject(layer, true);
            var entity = (Line)tr.GetObject(line, OpenMode.ForWrite);
            entity.Layer = "LK";
            layer.IsLocked = true;
            Assoc2dConstraintGroup group = Group(tr, Db, Model(tr, Db));
            Refused(ErrorStatus.OnLockedLayer, () => group.AddConstrainedGeometry(Edge(entity)));
        }

        [Fact]
        public void AGroupInNoDrawingIsRefused_AndSoIsAnotherObjectAddedOnItsOwn()
        {
            var group = new Assoc2dConstraintGroup(new Plane(Point3d.Origin, Vector3d.ZAxis));
            Refused(ErrorStatus.NotInDatabase, () => _ = group.Constraints);
            Refused(ErrorStatus.NotImplementedYet, () =>
                new Assoc2dConstraintGroup(new Plane(Point3d.Origin, Vector3d.XAxis))
            );
            using Transaction tr = Db.TransactionManager.StartTransaction();
            Refused(ErrorStatus.NotImplementedYet, () => Db.AddDBObject(L(0, 0, 1, 1)));
        }

        // What U took out of the group can be added again.
        [Fact]
        public void AfterUTheObjectIsNoLongerInTheGroup()
        {
            ObjectId line = Append(Db, L(0, 0, 100, 10));
            Constrain(Kind.Horizontal, new[] { line }, First);
            Assert.True(Document.Undo());
            Constrain(Kind.Horizontal, new[] { line }, First);
            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                Assoc2dConstraintGroup group = Group(tr, Db, Model(tr, Db));
                var entity = (Line)tr.GetObject(line, OpenMode.ForRead);
                Refused(ErrorStatus.AlreadyInGroup, () => group.AddConstrainedGeometry(Edge(entity)));
            }

            Evaluate();
            Assert.Equal("-0.4988,10 100,10", Now(line));
        }

        // Aborted, nothing is left to evaluate; committed and not evaluated, nothing has moved.
        [Fact]
        public void AnAbortTakesTheConstraintBack()
        {
            ObjectId line = Append(Db, L(0, 0, 100, 10));
            string before = StateButTheSeed();

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                Assoc2dConstraintGroup group = Group(tr, Db, Model(tr, Db));
                var entity = (Line)tr.GetObject(line, OpenMode.ForRead);
                group.AddGeometricalConstraint(Kind.Horizontal, new[] { Take(group, Edge(entity)) });
                tr.Abort();
            }

            Assert.Equal(before, StateButTheSeed());
            Evaluate();
            Assert.Equal("0,0 100,10", Now(line));
        }

        [Fact]
        public void TwoConstraintsAreEvaluatedTogether_AndReadBackFromDxfAndDwg()
        {
            ObjectId a = Append(Db, L(0, 0, 100, 10));
            ObjectId b = Append(Db, L(0, 50, 80, 80));
            Constrain(Kind.Horizontal, new[] { a }, First);
            Constrain(Kind.Parallel, new[] { b, a }, First, Second);
            Evaluate();
            Assert.Equal("-0.4988,10 100,10", Now(a));
            string second = Now(b);
            Assert.EndsWith(" 80,80", second);
            Assert.Contains(",80 ", second);

            string folder = Directory.CreateTempSubdirectory("m15").FullName;

            try
            {
                foreach (string name in new[] { "a.dxf", "a.dwg" })
                {
                    string file = Path.Combine(folder, name);

                    if (name.EndsWith("dxf", StringComparison.Ordinal))
                    {
                        Db.DxfOut(file, 16, DwgVersion.AC1024);
                    }
                    else
                    {
                        Db.SaveAs(file, DwgVersion.AC1024);
                    }

                    using var read = new Database(false, true);

                    if (name.EndsWith("dxf", StringComparison.Ordinal))
                    {
                        read.DxfIn(file, null);
                    }
                    else
                    {
                        read.ReadDwgFile(file, FileOpenMode.OpenForReadAndAllShare, false, null);
                    }

                    using Transaction tr = read.TransactionManager.StartTransaction();
                    Assoc2dConstraintGroup group = Group(tr, read, Model(tr, read));
                    Assert.Equal(
                        new[] { "HorizontalConstraint", "ParallelConstraint" },
                        group.Constraints.Where(c => !c.IsImplied).Select(c => c.GetType().Name)
                    );
                }
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        // Not yet evaluated, the group is written as waiting, its places those the solve found: AutoCAD 2021 reads such a
        // DXF with its constraints (m15's part3, audit), and drops the network of one written as up to date.
        [Fact]
        public void AGroupNotEvaluatedIsWrittenAsWaiting()
        {
            ObjectId line = Append(Db, L(0, 0, 100, 10));
            Constrain(Kind.Horizontal, new[] { line }, First);
            Assert.Equal(("1", true), Written());
            Evaluate();
            Assert.Equal(("0", true), Written());
        }

        // The status of the group's action in the DXF, and whether its places are those of the solved line.
        private (string, bool) Written()
        {
            var bytes = new MemoryStream();
            Document.Database.Save(bytes);
            string[] lines = System.Text.Encoding.UTF8.GetString(bytes.ToArray()).Replace("\r", "").Split('\n');
            // The object itself, not the class of its name before it.
            int at = Enumerable
                .Range(1, lines.Length - 1)
                .First(i => lines[i] == "ACDBASSOC2DCONSTRAINTGROUP" && lines[i - 1].Trim() == "0");
            at = Array.IndexOf(lines, "AcDbAssocAction", at);
            var record = lines.Skip(at).TakeWhile(l => l != "ACDBASSOCGEOMDEPENDENCY").ToList();
            return (record[4].Trim(), record.Any(l => l.StartsWith("-0.4987562", StringComparison.Ordinal)));
        }

        // A drawing read in the background is constrained and solved too.
        [Fact]
        public void ADrawingInTheBackgroundIsConstrained()
        {
            using var db = new Database(true, true);
            ObjectId line = Append(db, L(0, 0, 100, 10));

            using (Transaction tr = db.TransactionManager.StartTransaction())
            {
                var entity = (Line)tr.GetObject(line, OpenMode.ForRead);
                Assoc2dConstraintGroup group = Group(tr, db, Model(tr, db));
                group.AddGeometricalConstraint(Kind.Horizontal, new[] { Take(group, Edge(entity)) });
                tr.Commit();
            }

            AssocManager.EvaluateTopLevelNetwork(db, null, 0);

            using (Transaction tr = db.TransactionManager.StartTransaction())
            {
                Assert.Equal("-0.4988,10 100,10", Show(tr.GetObject(line, OpenMode.ForRead)));
            }
        }

        // Constraints added, evaluated, deleted and aborted, then every step undone and done again.
        [Fact]
        public void AHundredLivesOfConstraintsAreUndoneAndDoneAgain()
        {
            var random = new Random(16);

            for (int life = 0; life < 100; life++)
            {
                ObjectId a = Append(Db, L(0, 100 * life, 100, 100 * life + 1 + random.Next(30)));
                ObjectId b = Append(Db, L(0, 100 * life + 50, 80, 100 * life + 50 + random.Next(30)));
                var states = new List<string> { Listed() };
                var kinds = new[] { Kind.Horizontal, Kind.Parallel, Kind.Fix };
                int steps = 0;

                for (int step = 0; step < 4; step++)
                {
                    bool abort = random.Next(4) == 0;
                    bool delete = random.Next(4) == 0;

                    using (Transaction tr = Db.TransactionManager.StartTransaction())
                    {
                        Assoc2dConstraintGroup group = Group(tr, Db, Model(tr, Db));
                        var first = (Line)tr.GetObject(a, OpenMode.ForRead);
                        var second = (Line)tr.GetObject(b, OpenMode.ForRead);
                        GeometricalConstraint own = group.Constraints.FirstOrDefault(c => !c.IsImplied);

                        try
                        {
                            if (delete && own != null)
                            {
                                group.DeleteConstraint(own);
                            }
                            else
                            {
                                Kind kind = kinds[random.Next(kinds.Length)];
                                ConstrainedGeometry one = Take(group, Edge(second));
                                group.AddGeometricalConstraint(
                                    kind,
                                    kind == Kind.Parallel ? new[] { one, Take(group, Edge(first)) } : new[] { one }
                                );
                                Evaluate();
                            }
                        }
                        catch (Exception refused)
                            when (refused.ErrorStatus is ErrorStatus.AlreadyInGroup or (ErrorStatus)20082)
                        {
                            abort = true;
                        }

                        if (abort)
                        {
                            tr.Abort();
                        }
                        else
                        {
                            tr.Commit();
                        }
                    }

                    if (abort)
                    {
                        Assert.Equal(states[^1], Listed());
                    }
                    else if (Listed() != states[^1])
                    {
                        states.Add(Listed());
                        steps++;
                    }
                }

                for (int at = states.Count - 2; at >= 0; at--)
                {
                    Assert.True(Document.Undo());
                    Assert.Equal(states[at], Listed());
                }

                for (int at = 1; at < states.Count; at++)
                {
                    Assert.True(Document.Redo());
                    Assert.Equal(states[at], Listed());
                }

                // The next life starts where this one ended.
            }
        }

        // The objects, and what the group lists.
        private string Listed()
        {
            using Transaction tr = Db.TransactionManager.StartTransaction();
            var space = (BlockTableRecord)tr.GetObject(Model(tr, Db), OpenMode.ForRead);
            string objects = string.Join(
                ";",
                space.Cast<ObjectId>().Select(id => Show(tr.GetObject(id, OpenMode.ForRead)))
            );
            ObjectId network = AssocNetwork.GetInstanceFromObject(space.ObjectId, false, true, "");

            if (network.IsNull)
            {
                return objects;
            }

            var listed = (AssocNetwork)tr.GetObject(network, OpenMode.ForRead);
            return objects
                + "|"
                + string.Join(
                    ";",
                    listed
                        .GetActions.Cast<ObjectId>()
                        .Select(id => tr.GetObject(id, OpenMode.ForRead))
                        .OfType<Assoc2dConstraintGroup>()
                        .SelectMany(g => g.Constraints)
                        .Select(c => c.GetType().Name + c.NodeId)
                );
        }

        // Dimensional constraints the app made are read by their classes.
        [Fact]
        public void DimensionalConstraintsAreReadByTheirClasses()
        {
            ObjectId line = Append(Db, L(0, 0, 100, 0));
            Append(Db, C(300, 0, 20));

            foreach (
                string typed in new[]
                {
                    "DCHORIZONTAL",
                    "0,0",
                    "100,0",
                    "50,-20",
                    "",
                    "DCRADIUS",
                    "320,0",
                    "340,20",
                    "",
                }
            )
            {
                Session.Feed(typed);
            }

            using Transaction tr = Db.TransactionManager.StartTransaction();
            Assoc2dConstraintGroup group = Group(tr, Db, Model(tr, Db));
            GeometricalConstraint[] held = group.Constraints.Where(c => !c.IsImplied).ToArray();
            Assert.Equal(
                new[] { "DistanceConstraint", "RadiusDiameterConstraint" },
                held.Select(c => c.GetType().Name)
            );
            Assert.All(held, c => Assert.IsAssignableFrom<ExplicitConstraint>(c));
            var entity = (Line)tr.GetObject(line, OpenMode.ForRead);
            Assert.NotEmpty(group.GetConstrainedGeometry(Edge(entity), false).ConnectedConstraints);
        }
    }
}

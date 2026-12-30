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
    /// <summary>A tool's grips, stretch points and object snaps, on the canvas and in STRETCH (m24/ACAD.md).</summary>
    [Collection(DrawingCollection.Name)]
    public sealed class GripSnapOverruleTests : Drawings
    {
        // The grips of the older methods: the object's own and one more, 5 above the middle, that moves the line whole.
        private sealed class OneMore : GripOverrule
        {
            public List<string> Calls { get; } = new();

            public override void GetGripPoints(
                Entity entity,
                Point3dCollection gripPoints,
                IntegerCollection snapModes,
                IntegerCollection geometryIds
            )
            {
                base.GetGripPoints(entity, gripPoints, snapModes, geometryIds);
                var line = (Line)entity;
                gripPoints.Add(new Point3d((line.StartPoint.X + line.EndPoint.X) / 2, line.StartPoint.Y + 5, 0));
            }

            public override void MoveGripPointsAt(Entity entity, IntegerCollection indices, Vector3d offset)
            {
                Calls.Add("Move " + string.Join(",", indices.Cast<int>()));

                if (indices.Cast<int>().Contains(3))
                {
                    entity.TransformBy(Matrix3d.Displacement(offset));
                }
                else
                {
                    base.MoveGripPointsAt(entity, indices, offset);
                }
            }
        }

        private sealed class Own : GripData
        {
            public List<string> Calls { get; } = new();

            public bool Trigger
            {
                set => TriggerGrip = value;
            }

            public override string GetTooltip() => "The pipe's end";

            public override ReturnValue OnHotGrip(ObjectId entityId, Context contextFlags)
            {
                Calls.Add("OnHotGrip");
                return ReturnValue.Ok;
            }

            public override ReturnValue OnHover(ObjectId entityId, Context contextFlags)
            {
                Calls.Add("OnHover");
                return ReturnValue.Ok;
            }
        }

        private sealed class Data : GripOverrule
        {
            public Own Grip { get; } = new();

            public List<string> Calls { get; } = new();

            public override void GetGripPoints(
                Entity entity,
                GripDataCollection grips,
                double curViewUnitSize,
                int gripSize,
                Vector3d curViewDir,
                GetGripPointsFlags bitFlags
            )
            {
                Grip.GripPoint = ((Line)entity).EndPoint;
                grips.Add(Grip);
            }

            public override void MoveGripPointsAt(
                Entity entity,
                GripDataCollection grips,
                Vector3d offset,
                MoveGripPointsFlags bitFlags
            )
            {
                Calls.Add("MoveData " + grips.Count + " " + ReferenceEquals(grips[0], Grip));
                var line = (Line)entity;
                line.EndPoint += offset;
            }
        }

        private sealed class Stretches : GripOverrule
        {
            public List<string> Calls { get; } = new();

            public bool Base { get; set; } = true;

            public override void GetStretchPoints(Entity entity, Point3dCollection stretchPoints)
            {
                base.GetStretchPoints(entity, stretchPoints);
            }

            public override void MoveStretchPointsAt(Entity entity, IntegerCollection indices, Vector3d offset)
            {
                Calls.Add("Stretch " + string.Join(",", indices.Cast<int>()));

                if (Base)
                {
                    base.MoveStretchPointsAt(entity, indices, offset);
                }
            }
        }

        private sealed class Snaps : OsnapOverrule
        {
            public bool Base { get; set; } = true;

            public bool Refuses { get; set; }

            public override void GetObjectSnapPoints(
                Entity entity,
                ObjectSnapModes snapMode,
                IntPtr gsSelectionMark,
                Point3d pickPoint,
                Point3d lastPoint,
                Matrix3d viewTransform,
                Point3dCollection snapPoints,
                IntegerCollection geometryIds
            )
            {
                if (Refuses)
                {
                    throw new Runtime.Exception(ErrorStatus.NotApplicable);
                }

                if (Base)
                {
                    base.GetObjectSnapPoints(
                        entity,
                        snapMode,
                        gsSelectionMark,
                        pickPoint,
                        lastPoint,
                        viewTransform,
                        snapPoints,
                        geometryIds
                    );
                }

                if (snapMode == ObjectSnapModes.ModeEnd)
                {
                    snapPoints.Add(new Point3d(3, 7, 0));
                }
            }
        }

        // Draws a circle far from the line, which its snaps are then asked at.
        private sealed class Far : GraphicsInterface.DrawableOverrule
        {
            public override bool WorldDraw(GraphicsInterface.Drawable drawable, GraphicsInterface.WorldDraw wd)
            {
                wd.Geometry.Circle(new Point3d(30, 30, 0), 5, Vector3d.ZAxis);
                return base.WorldDraw(drawable, wd);
            }
        }

        private readonly List<(RXClass, Overrule)> _added = new();

        public override void Dispose()
        {
            foreach ((RXClass target, Overrule overrule) in _added)
            {
                Overrule.RemoveOverrule(target, overrule);
            }

            base.Dispose();
        }

        private T Add<T>(T overrule)
            where T : Overrule
        {
            RXClass of = RXObject.GetClass(typeof(Line));
            Overrule.AddOverrule(of, overrule, false);
            _added.Add((of, overrule));
            return overrule;
        }

        private string Handle(ObjectId id) => id.Handle.ToString();

        private IReadOnlyList<CadGrip> Grips(ObjectId id) =>
            CadGrips.ShownAt(Document, Document.FindEntity(Handle(id)), 0.1);

        private (double, double, double, double) Ends(ObjectId id)
        {
            var line = (DxfLine)Document.FindEntity(Handle(id));
            return (
                Math.Round(line.StartPoint.X, 6),
                Math.Round(line.StartPoint.Y, 6),
                Math.Round(line.EndPoint.X, 6),
                Math.Round(line.EndPoint.Y, 6)
            );
        }

        [Fact]
        public void TheOlderGripsOfAToolAreShownAndDraggedByIts()
        {
            ObjectId id = Append(Db, NewLine(0));
            Assert.Equal(3, Grips(id).Count);
            OneMore grips = Add(new OneMore());
            Assert.Equal(4, Grips(id).Count);
            Assert.Equal(new GeoPoint2(5, 5), Grips(id)[3].Point);

            Assert.True(CadGrips.Drag(Document, Handle(id), 3, new GeoPoint2(5, 8)).Succeeded);
            Assert.Equal((0, 3, 10, 3), Ends(id));
            Assert.True(CadGrips.Drag(Document, Handle(id), 1, new GeoPoint2(12, 3)).Succeeded);
            Assert.Equal((0, 3, 12, 3), Ends(id));
            Assert.Equal(new[] { "Move 3", "Move 1" }, grips.Calls);

            Tool.Type(Session, "U", "U");
            Assert.Equal((0, 0, 10, 0), Ends(id));
        }

        [Fact]
        public void AGripEditMovesAToolsGrip_WithCopyTooAndEscLeavesIt()
        {
            ObjectId id = Append(Db, NewLine(0));
            Add(new OneMore());
            Document.Selection.Add(new[] { Handle(id) });
            var hot = new[] { new KeyValuePair<string, int>(Handle(id), 3) };

            Assert.True(Session.StartGripEdit(hot));
            Session.Escape();
            Assert.Equal((0, 0, 10, 0), Ends(id));

            Assert.True(Session.StartGripEdit(hot));
            Tool.Type(Session, "C", "5,9", "X");
            Assert.Equal((0, 0, 10, 0), Ends(id));
            Assert.Equal(2, Entities().Count);
        }

        [Fact]
        public void TheDragOfAToolsGripIsPreviewedAsTheToolMovesACopy()
        {
            ObjectId id = Append(Db, NewLine(0));
            OneMore grips = Add(new OneMore());
            Document.Selection.Add(new[] { Handle(id) });
            Assert.True(Session.StartGripEdit(new[] { new KeyValuePair<string, int>(Handle(id), 3) }));

            var drawn = Assert.IsType<DisplayPolyline2>(
                Assert.Single(Session.Prompt.Preview.Items(new GeoPoint2(5, 9)))
            );
            Assert.Equal(4.0, drawn.Xy[1], 6);
            Assert.Equal(new[] { "Move 3" }, grips.Calls);
            Assert.Equal((0, 0, 10, 0), Ends(id));
            Session.Escape();
        }

        [Fact]
        public void GripDataIsAskedFirst_SaysItsWords_AndIsMovedItself()
        {
            ObjectId id = Append(Db, NewLine(0));
            Data data = Add(new Data());
            CadGrip grip = Assert.Single(Grips(id));
            Assert.Equal("The pipe's end", grip.Tool.Tooltip);
            grip.Tool.Hovered(Document);
            Assert.False(grip.Tool.Clicked(Document));
            data.Grip.Trigger = true;
            Assert.True(grip.Tool.Clicked(Document));
            Assert.Equal(new[] { "OnHover", "OnHotGrip", "OnHotGrip" }, data.Grip.Calls);

            Assert.True(CadGrips.Drag(Document, Handle(id), 0, new GeoPoint2(10, 4)).Succeeded);
            Assert.Equal(new[] { "MoveData 1 True" }, data.Calls);
            Assert.Equal((0, 0, 10, 4), Ends(id));
        }

        [Fact]
        public void AnOverruleThatSaysNothingOfGripsLeavesTheAppsOwn()
        {
            ObjectId id = Append(Db, NewLine(0));
            Add(new Stretches());
            Assert.All(Grips(id), g => Assert.Null(g.Tool));
            Assert.Equal(3, Grips(id).Count);
        }

        [Fact]
        public void StretchAsksTheOverrule_EvenWhereAllIsTaken()
        {
            ObjectId id = Append(Db, NewLine(0));
            Stretches stretches = Add(new Stretches());
            Tool.Type(Session, "STRETCH", "C", "12,1", "9,-1", "", "0,0", "0,5");
            Assert.Equal((0, 0, 10, 5), Ends(id));
            Tool.Type(Session, "STRETCH", "C", "20,20", "-20,-20", "", "0,0", "0,5");
            Assert.Equal((0, 5, 10, 10), Ends(id));
            Assert.Equal(new[] { "Stretch 1", "Stretch 0,1" }, stretches.Calls);

            stretches.Base = false;
            Tool.Type(Session, "STRETCH", "C", "12,11", "9,9", "", "0,0", "0,5");
            Assert.Equal((0, 5, 10, 10), Ends(id));
        }

        [Fact]
        public void TheDragOfAStretchShowsAPartlyTakenObjectWithAToolsPoints()
        {
            Append(Db, NewLine(0));
            Add(new Stretches());
            Tool.Type(Session, "STRETCH", "C", "12,1", "9,-1", "", "0,0");
            var drawn = Assert.IsType<DisplayPolyline2>(
                Assert.Single(Session.Prompt.Preview.Items(new GeoPoint2(0, 5)))
            );
            Assert.Equal(new[] { 0.0, 0.0, 10.0, 5.0 }, drawn.Xy);
            Session.Escape();
        }

        // The snap of one object, as a typed snap, (osnap) and the calculator take it, asks the overrule too.
        [Fact]
        public void ASnapTakenOfAnObjectByNameFindsAToolsPoint()
        {
            ObjectId id = Append(Db, NewLine(0));
            var at = new GeoPoint2(9.9, 0);
            Assert.Equal(new GeoPoint2(10, 0), CadCalcSnap.Snap(Session, CadSnapKind.Endpoint, Handle(id), at, null));
            Add(new Snaps { Base = false });
            Assert.Equal(new GeoPoint2(3, 7), CadCalcSnap.Snap(Session, CadSnapKind.Endpoint, Handle(id), at, null));
        }

        private sealed class Closed : OsnapOverrule
        {
            public override bool IsContentSnappable(Entity entity) => false;
        }

        [Fact]
        public void ABlocksEntitiesAreNotSnappedToWhereItsContentIsNotSnappable()
        {
            ObjectId insert;

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                var blocks = (BlockTable)tr.GetObject(Db.BlockTableId, OpenMode.ForWrite);
                var block = new BlockTableRecord { Name = "B" };
                blocks.Add(block);
                tr.AddNewlyCreatedDBObject(block, true);
                Line inside = NewLine(0);
                block.AppendEntity(inside);
                tr.AddNewlyCreatedDBObject(inside, true);
                var reference = new BlockReference(new Point3d(0, 20, 0), block.ObjectId);
                Space(tr, Db, OpenMode.ForWrite).AppendEntity(reference);
                tr.AddNewlyCreatedDBObject(reference, true);
                insert = reference.ObjectId;
                tr.Commit();
            }

            Assert.Equal(new GeoPoint2(10, 20), Snap(9.9, 20).Point);
            var closed = new Closed();
            RXClass of = RXObject.GetClass(typeof(BlockReference));
            Overrule.AddOverrule(of, closed, false);
            _added.Add((of, closed));
            Assert.Equal(CadSnapKind.None, Snap(9.9, 20).Kind);
            Assert.False(insert.IsNull);
        }

        [Fact]
        public void WhatADrawableOverruleDrawsOfAnObjectWithSnapsOfAToolsIsSnappedOn()
        {
            Append(Db, NewLine(0));
            Add(new Far());
            Assert.Equal(CadSnapKind.None, Snap(30, 35).Kind);
            Add(new Snaps());
            Assert.Equal(CadSnapKind.Endpoint, Snap(30, 35).Kind);
            // Of the line's ends and the point the tool adds, the one nearest the cursor.
            Assert.Equal(new GeoPoint2(3, 7), Snap(30, 35).Point);
        }

        [Fact]
        public void TwoHotGripsOfAToolAreMovedTogether_AndAcrossTwoObjects()
        {
            ObjectId one = Append(Db, NewLine(0));
            ObjectId two = Append(Db, NewLine(20));
            OneMore grips = Add(new OneMore());
            Document.Selection.Add(new[] { Handle(one), Handle(two) });
            var hot = new[]
            {
                new KeyValuePair<string, int>(Handle(one), 0),
                new KeyValuePair<string, int>(Handle(one), 1),
                new KeyValuePair<string, int>(Handle(two), 1),
            };
            Assert.True(Session.StartGripEdit(hot));
            Tool.Type(Session, "@0,3");
            Assert.Equal((0, 3, 10, 3), Ends(one));
            Assert.Equal((0, 20, 10, 23), Ends(two));
            Assert.Equal(new[] { "Move 0,1", "Move 1" }, grips.Calls);
            Tool.Type(Session, "U");
            Assert.Equal((0, 0, 10, 0), Ends(one));
            Assert.Equal((0, 20, 10, 20), Ends(two));
        }

        private CadSnapResult Snap(double x, double y)
        {
            var snap = new ObjectSnap(GeometryHelper.Tolerance.Default)
            {
                IsOn = true,
                Modes = CadSnapModes.Endpoint,
                Document = Document,
            };
            snap.EntityOf = Document.FindEntity;
            return snap.Snap(Document.GetPickIndex(Document.ModelSpace), new GeoPoint2(x, y), 0.5);
        }

        [Fact]
        public void SnapsFindAToolsPoints_WithoutTheBaseOnlyThem_AndNothingWhereItThrows()
        {
            Append(Db, NewLine(0));
            Snaps snaps = Add(new Snaps());

            // The line is under the cursor: the nearest of its own ends and the tool's point.
            Assert.Equal(new GeoPoint2(10, 0), Snap(9.9, 0.05).Point);

            // The tool's point alone is taken, however far it is.
            snaps.Base = false;
            Assert.Equal(new GeoPoint2(3, 7), Snap(9.9, 0.05).Point);

            snaps.Refuses = true;
            Assert.Equal(CadSnapKind.None, Snap(9.9, 0.05).Kind);
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Geometry;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Geometry;
using OpenCAD2D.Runtime;
using OpenCAD2D.Windows;
using Xunit;
using Line = OpenCAD2D.DatabaseServices.Line;
using Point3d = OpenCAD2D.Geometry.Point3d;
using Vector3d = OpenCAD2D.Geometry.Vector3d;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>Visibility and highlight overrules, and the menu of a tool's grip: its modes and its own items.</summary>
    [Collection(DrawingCollection.Name)]
    public sealed class VisibilityModeTests : Drawings
    {
        private sealed class Hides : VisibilityOverrule
        {
            public bool Hide { get; set; } = true;

            public override Visibility Visibility(Entity entity) =>
                Hide ? DatabaseServices.Visibility.Invisible : base.Visibility(entity);
        }

        private sealed class Lights : HighlightOverrule
        {
            public List<string> Calls { get; } = new();

            public override void Highlight(Entity entity, FullSubentityPath subId, bool highlightAll)
            {
                Calls.Add("Highlight");
                base.Highlight(entity, subId, highlightAll);
            }

            public override void Unhighlight(Entity entity, FullSubentityPath subId, bool highlightAll) =>
                Calls.Add("Unhighlight");
        }

        private sealed class Own : GripData
        {
            public int Chosen { get; private set; }

            public override IEnumerable<IMenuItem> OnRightClick(
                GripDataCollection hotGrips,
                ObjectIdCollection entities
            )
            {
                var item = new MenuItem("Count");
                item.Click += (_, _) => Chosen++;
                return new[] { item };
            }
        }

        private sealed class Grips : GripOverrule
        {
            public Own Grip { get; } = new();

            public uint Mode { get; set; } = 101;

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
                var line = (Line)entity;

                // Mode 102 drags nothing: it turns the line's colour red.
                if (Mode == 102)
                {
                    line.ColorIndex = 1;
                }
                else
                {
                    line.EndPoint += offset;
                }
            }
        }

        private sealed class Modes : MultiModesGripPE
        {
            public Grips Of { get; init; }

            public override bool GetGripModes(
                Entity entity,
                GripData gripData,
                GripModeCollection modes,
                ref uint curMode
            )
            {
                modes.Add(new GripMode { ModeId = 101, DisplayString = "Stretch end" });
                modes.Add(
                    new GripMode
                    {
                        ModeId = 102,
                        DisplayString = "Mark",
                        Action = GripMode.ActionType.Immediate,
                    }
                );
                curMode = Of.Mode;
                return true;
            }

            public override bool SetCurrentMode(Entity entity, GripData gripData, uint curMode)
            {
                Of.Mode = curMode;
                return true;
            }
        }

        private readonly List<(RXClass, Overrule)> _added = new();

        public override void Dispose()
        {
            foreach ((RXClass target, Overrule overrule) in _added)
            {
                Overrule.RemoveOverrule(target, overrule);
            }

            RXObject.GetClass(typeof(Line)).DelX(RXObject.GetClass(typeof(MultiModesGripPE)));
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

        [Fact]
        public void WhatAVisibilityOverruleHidesIsNotDrawn_AndIsStillPicked()
        {
            ObjectId id = Append(Db, NewLine(0));
            Hides hides = Add(new Hides());

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                Assert.False(((Line)tr.GetObject(id, OpenMode.ForRead)).Visible);
            }

            Assert.Empty(Document.GetShownDisplay(Document.ModelSpace).Items);
            Assert.Single(Document.GetPickIndex(Document.ModelSpace).Pick(5, 0, 1));
            hides.Hide = false;
            Overrule.RemoveOverrule(RXObject.GetClass(typeof(Line)), hides);
            Assert.Single(Document.GetShownDisplay(Document.ModelSpace).Items);
        }

        [Fact]
        public void HighlightGoesThroughTheOverrule()
        {
            ObjectId id = Append(Db, NewLine(0));
            Lights lights = Add(new Lights());
            using Transaction tr = Db.TransactionManager.StartTransaction();
            var line = (Line)tr.GetObject(id, OpenMode.ForRead);
            line.Highlight();
            line.Unhighlight();
            Assert.Equal(new[] { "Highlight", "Unhighlight" }, lights.Calls);
        }

        [Fact]
        public void AGripsMenuHasItsModesAndItsOwnItems_AndAModeThatDragsNothingIsDoneAtOnce()
        {
            string handle = Append(Db, NewLine(0)).Handle.ToString();
            Grips grips = Add(new Grips());
            RXObject.GetClass(typeof(Line)).AddX(RXObject.GetClass(typeof(MultiModesGripPE)), new Modes { Of = grips });

            IReadOnlyList<CadGripMenuItem> items = CadGripMenus.Of(Document, handle, 0);
            Assert.Equal(new[] { "Stretch end", "Mark" }, items.Select(i => i.Text));

            // As AutoCAD 2021, what OnRightClick gives is in the right-click menu of the grip made hot.
            Document.Selection.Add(new[] { handle });
            Assert.True(Session.StartGripEdit(new[] { new KeyValuePair<string, int>(handle, 0) }));
            CadToolGripItem count = Assert.Single(Session.HotGripItems());
            Assert.Equal("Count", count.Text);
            count.Choose();
            Assert.Equal(1, grips.Grip.Chosen);
            Session.Escape();

            Assert.True(Session.ChooseGripItem(handle, 0, items[1]));
            Assert.Equal(1, ((GeometryHelper.Dxf.DxfLine)Document.FindEntity(handle)).Color.ColorIndex);
            Tool.Type(Session, "U");
            Assert.Equal(256, ((GeometryHelper.Dxf.DxfLine)Document.FindEntity(handle)).Color.ColorIndex);

            // Ctrl cycles the app's items only: a tool's are chosen from the menu.
            Assert.False(Session.StartGripAction(handle, 0, CadGripAction.Tool));
            Assert.True(Session.ChooseGripItem(handle, 0, items[0]));
            Assert.False(Session.CycleGripOption());
            Tool.Type(Session, "10,6");
            Assert.Equal(6.0, ((GeometryHelper.Dxf.DxfLine)Document.FindEntity(handle)).EndPoint.Y, 6);
        }
    }
}

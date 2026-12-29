using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Geometry;
using OpenCAD2D.GraphicsInterface;
using OpenCAD2D.Runtime;
using Xunit;
using Line = OpenCAD2D.DatabaseServices.Line;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>Transients: what AutoCAD 2021's console answered (m23/ACAD.md), and what is shown.</summary>
    [Collection(DrawingCollection.Name)]
    public sealed class TransientTests : Drawings
    {
        private readonly IntegerCollection _all = new();

        private static TransientManager Manager => TransientManager.CurrentTransientManager;

        private IReadOnlyList<CadTransient> Shown() =>
            CadTransients.Shown?.Invoke(Document) ?? Array.Empty<CadTransient>();

        private bool Add(Drawable drawable, TransientDrawingMode mode = TransientDrawingMode.Main, int sub = 0) =>
            Manager.AddTransient(drawable, mode, sub, _all);

        private static Line At(double y) => new(new Point3d(0, y, 0), new Point3d(10, y, 0));

        private static double Y(CadTransient t) => t.Items[0].Bounds.MinY;

        private sealed class Marker : Drawable
        {
            public Marker()
                : base(IntPtr.Zero, false) { }

            public bool Whole { get; set; } = true;

            public int Views { get; private set; }

            public int Worlds { get; private set; }

            protected override int SubSetAttributes(DrawableTraits traits)
            {
                traits.Color = 1;
                return 0;
            }

            protected override bool SubWorldDraw(WorldDraw wd)
            {
                Worlds++;
                wd.Geometry.WorldLine(Point3d.Origin, new Point3d(50, 50, 0));
                return Whole;
            }

            protected override void SubViewportDraw(ViewportDraw vd)
            {
                Views++;
                double unit = 8 / vd.Viewport.GetNumPixelsInUnitSquare(Point3d.Origin).X;
                vd.Geometry.Circle(Point3d.Origin, unit, Vector3d.ZAxis);
            }

            protected override int SubViewportDrawLogicalFlags(ViewportDraw vd) => 0;
        }

        [Fact]
        public void AddAndEraseAnswerAsAutoCadDoes()
        {
            Line line = At(0);
            Assert.False(Manager.EraseTransient(line, _all));
            Manager.UpdateTransient(line, _all);
            Assert.True(Add(line, TransientDrawingMode.DirectShortTerm, 128));
            Assert.True(Add(line, TransientDrawingMode.DirectShortTerm, 128));
            Assert.True(Add(line, TransientDrawingMode.Main));
            Assert.Single(Shown());
            Assert.True(Manager.EraseTransient(line, _all));
            Assert.False(Manager.EraseTransient(line, _all));
            Assert.Empty(Shown());

            Assert.False(Add(At(1), TransientDrawingMode.Count));
            Assert.Throws<NullReferenceException>(() => Manager.AddTransient(null, TransientDrawingMode.Main, 0, _all));
            Assert.Throws<NullReferenceException>(() => Manager.AddTransient(line, TransientDrawingMode.Main, 0, null));
            Assert.Throws<NullReferenceException>(() => Manager.EraseTransient(null, _all));

            // Held once, with the mode it was first given.
            Line twice = At(2);
            Add(twice, TransientDrawingMode.Main, 1);
            Add(twice, TransientDrawingMode.Main, 2);
            Assert.True(Manager.EraseTransients(TransientDrawingMode.Main, 2, _all));
            Assert.True(Manager.EraseTransient(twice, _all));
            Add(twice, TransientDrawingMode.Main, 1);
            Assert.True(Manager.EraseTransients(TransientDrawingMode.Main, 1, _all));
            Assert.False(Manager.EraseTransient(twice, _all));
            Assert.True(Manager.EraseTransients(TransientDrawingMode.Highlight, 7, _all));
        }

        [Fact]
        public void AFreeSubDrawingModeIsAnsweredAsAutoCadDoes()
        {
            int sub = 0;
            Assert.Equal((2, 128), (Manager.GetFreeSubDrawingMode(TransientDrawingMode.Main, _all, ref sub), sub));
            sub = 77;
            Assert.Equal((1, 77), (Manager.GetFreeSubDrawingMode(TransientDrawingMode.Main, _all, ref sub), sub));
        }

        [Fact]
        public void TheyAreOrderedByModeThenOrderThenAsAdded_AndTheHighlightedMarked()
        {
            var lines = new[] { At(1), At(2), At(3), At(4), At(5) };
            Add(lines[0], TransientDrawingMode.DirectTopmost);
            Add(lines[1], TransientDrawingMode.Highlight);
            Add(lines[2], TransientDrawingMode.Main, 5);
            Add(lines[3], TransientDrawingMode.Main, 1);
            Add(lines[4], TransientDrawingMode.Main, 1);

            Assert.Equal(new[] { 4.0, 5.0, 3.0, 2.0, 1.0 }, Shown().Select(Y));
            Assert.Equal(new[] { false, false, false, true, false }, Shown().Select(t => t.Highlight));

            foreach (Line line in lines)
            {
                Manager.EraseTransient(line, _all);
            }
        }

        [Fact]
        public void ATransientIsNeitherSavedNorPickedNorInTheExtents_AndShowsWhatItWasUntilUpdated()
        {
            byte[] before = State();
            Line line = At(100);
            Add(line);
            line.EndPoint = new Point3d(20, 100, 0);

            Assert.Equal(10.0, Shown()[0].Items[0].Bounds.Width, 6);
            Manager.UpdateTransient(line, _all);
            Assert.Equal(20.0, Shown()[0].Items[0].Bounds.Width, 6);
            Assert.True(Document.GetDisplay(Document.ModelSpace).Bounds.IsEmpty);
            Assert.Empty(Document.GetShownDisplay(Document.ModelSpace).Items);
            Assert.Empty(Document.GetPickIndex(Document.ModelSpace).Pick(5, 100, 1));
            Assert.Equal(before, State());

            line.Dispose();
            Assert.Single(Shown());
            Manager.EraseTransient(line, _all);
        }

        [Fact]
        public void ADrawableOfTheToolIsAskedByWorldDraw_AndByViewportDrawWhereThatGivesFalse()
        {
            var marker = new Marker();
            Add(marker);
            Assert.Equal((1, 0), (marker.Worlds, marker.Views));
            Assert.Equal(0xFF0000, Assert.Single(Shown()[0].Items).Style.Rgb);
            marker.Whole = false;
            Manager.UpdateTransient(marker, _all);
            Assert.Equal((2, 1), (marker.Worlds, marker.Views));
            Assert.Equal(2, Shown()[0].Items.Count);
            Manager.EraseTransient(marker, _all);
        }

        [Fact]
        public void TheClassOfADrawableIsAutoCads_AndAChildOfAParentNotShownIsErasedWithTrue()
        {
            Assert.Equal("AcGiDrawable", RXObject.GetClass(typeof(Drawable)).Name);
            Assert.True(Manager.AddChildTransient(At(1), At(2)));
            Assert.True(Manager.EraseChildTransient(At(1), At(2)));
        }

        [Fact]
        public void ChildrenGoWithTheirParent()
        {
            Line parent = At(1);
            Line child = At(2);
            Add(parent);
            Assert.True(Manager.AddChildTransient(child, parent));
            Assert.Equal(2, Shown()[0].Items.Count);
            Assert.False(Manager.EraseChildTransient(At(3), parent));
            Manager.UpdateChildTransient(At(3), parent);
            Assert.True(Manager.EraseChildTransient(child, parent));
            Assert.Single(Shown()[0].Items);
            Assert.True(Manager.EraseTransient(parent, _all));
        }

        [Fact]
        public void AnotherDrawingShowsNothing_AndAToolThatIsUnloadedLeavesNothing()
        {
            Line line = At(1);
            Add(line);
            CadDocument other = CadDocument.From(new DxfDatabase("AC1032"));
            Assert.Null(CadTransients.Shown(other));

            TransientManager.Forget(new[] { typeof(TransientTests).Assembly });
            Assert.Empty(Shown());
        }

        [Fact]
        public void AnOverruleTakesATransientEntityToo()
        {
            var overrule = new Hide();
            Overrule.AddOverrule(RXObject.GetClass(typeof(Line)), overrule, false);

            try
            {
                Line line = At(1);
                Add(line);
                Assert.Empty(Shown()[0].Items);
                Manager.EraseTransient(line, _all);
            }
            finally
            {
                Overrule.RemoveOverrule(RXObject.GetClass(typeof(Line)), overrule);
            }
        }

        [Fact]
        public void TheShapesOfAnOverruleOfANewEntityAreOnTheCurrentLayer_AndTheEntityIsLeftAsItWas()
        {
            var overrule = new Beside();
            Overrule.AddOverrule(RXObject.GetClass(typeof(Line)), overrule, false);

            try
            {
                Line line = At(1);
                Add(line);
                Assert.Equal(new[] { "0", "0" }, Shown()[0].Items.Select(i => i.Layer));
                Assert.Equal(string.Empty, line.Layer);
                Assert.Equal(257, line.ColorIndex);
                Manager.EraseTransient(line, _all);
            }
            finally
            {
                Overrule.RemoveOverrule(RXObject.GetClass(typeof(Line)), overrule);
            }
        }

        private sealed class Beside : DrawableOverrule
        {
            public override bool WorldDraw(Drawable drawable, WorldDraw wd)
            {
                wd.Geometry.WorldLine(Point3d.Origin, new Point3d(1, 1, 0));
                return base.WorldDraw(drawable, wd);
            }
        }

        private sealed class Hide : DrawableOverrule
        {
            public override bool WorldDraw(Drawable drawable, WorldDraw wd) => true;
        }
    }
}

using System;
using System.Linq;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.EditorInput;
using OpenCAD2D.Geometry;
using Xunit;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>The calls that select without asking, their sets and their filters, as AutoCAD 2021 answers them.</summary>
    [Collection("tool threads")]
    public sealed class SelectTests : SelectionDrawing
    {
        [Fact]
        public void TheCallsFindWhatAutoCadFinds()
        {
            Run(ed =>
            {
                Assert.Equal("31 30 10 9 8 7 6 5 4 3 2 1", Names(ed.SelectAll()));
                Assert.Equal("4 3 2 1", Names(ed.SelectWindow(At(-5, -5), At(45, 35))));
                Assert.Equal("4 3 2 1", Names(ed.SelectWindow(At(45, 35), At(-5, -5))));
                Assert.Equal("Error", Names(ed.SelectWindow(At(100, 100), At(101, 101))));
                Assert.Equal("10 4 3 2 1", Names(ed.SelectCrossingWindow(At(5, -5), At(31, 35))));
                Assert.Equal("1", Names(ed.SelectCrossingWindow(At(5, 0), At(5, 0))));
                Assert.Equal("4 3 2 1", Names(ed.SelectWindowPolygon(Points(-5, -5, 45, -5, 45, 35, -5, 35))));
                Assert.Equal("10 4 3 2 1", Names(ed.SelectCrossingPolygon(Points(5, -5, 31, -5, 31, 35, 5, 35))));
                PromptSelectionResult closed = ed.SelectCrossingPolygon(Points(5, -5, 31, -5, 31, 35, 5, 35, 5, -5));
                Assert.Equal(4, ((CrossingOrWindowSelectedObject)closed.Value[0]).GetPickPoints().Length);
                Assert.Equal("Error", Names(ed.SelectWindowPolygon(Points(-5, -5, 45, -5))));
                Assert.Equal("Error", Names(ed.SelectWindowPolygon(new Point3dCollection())));
                Assert.Equal("Error", Names(ed.SelectCrossingPolygon(Points(-5, -5, 45, 35, 45, -5, -5, 35))));
                Assert.Throws<ArgumentNullException>(() => ed.SelectWindowPolygon(null));
                Assert.Equal("Error", Names(ed.SelectFence(Points(5, 0))));
                Assert.Equal("30", Names(ed.SelectLast()));
                Assert.Equal("30", Names(ed.SelectPrevious()));
                Assert.Equal("10 4 3 1", Names(ed.SelectCrossingWindow(At(5, -5), At(31, 35), Filter((0, "LINE")))));
                ed.SelectAll(Filter((0, "LINE")));
                Assert.Equal("31 10 9 6 5 4 3 1", Names(ed.SelectPrevious()));
            });
        }

        [Fact]
        public void PointsAreOfTheCurrentUcs()
        {
            Type("(command \"_.UCS\" \"_O\" \"30,0,0\")");

            Run(ed => Assert.Equal("3 2 1", Names(ed.SelectWindow(At(-35, -5), At(15, 5)))));
        }

        [Fact]
        public void WhatTheViewDoesNotShow_IsNotTakenByAWindow()
        {
            Type("(command \"_.ZOOM\" \"_W\" \"200,200\" \"300,300\")");
            var view = new CadView(1131, 530);
            view.ZoomTo(new DisplayBox(200, 200, 300, 300), 0);
            Session.View = view;

            Run(ed =>
            {
                Assert.Equal("Error", Names(ed.SelectWindow(At(-5, -5), At(45, 1))));
                Assert.Equal("Error", Names(ed.SelectCrossingWindow(At(-5, -5), At(45, 1))));
                Assert.Equal("2", Names(ed.SelectAll(Filter((0, "CIRCLE")))));
                Assert.Equal("10 3 2", Names(ed.SelectCrossingPolygon(Points(-5, -5, 45, -5, 45, 5))));
                Assert.Equal("30", Names(ed.SelectLast()));
            });
        }

        [Theory]
        [InlineData("31 10 9 6 5 4 3 2 1", 0, "LINE,CIRCLE")]
        [InlineData("2", 0, "circ*")]
        [InlineData("30 8 7 2", 0, "~LINE")]
        [InlineData("6 5 4", 8, "locked,off,FRZ")]
        [InlineData("Error", 8, "nothing")]
        [InlineData("3", 62, 3)]
        [InlineData("3", 62, "3")]
        [InlineData("Error", 62, 256)]
        [InlineData("7", 2, "inner")]
        [InlineData("30", 1, "HEL*")]
        [InlineData("31", 410, "Layout1")]
        [InlineData("31", 67, 1)]
        [InlineData("Error", 0, "ATTRIB")]
        [InlineData("Error", 0, 5)]
        [InlineData("Error", 0, null)]
        public void AFilterOfOneGroup(string expected, int code, object value)
        {
            Run(ed => Assert.Equal(expected, Names(ed.SelectAll(Filter((code, value))))));
        }

        [Fact]
        public void FiltersWithOperators_AndThoseBadlyMade()
        {
            Run(ed =>
            {
                Assert.Equal("2", Names(ed.SelectAll(Filter((0, "CIRCLE"), (-4, ">="), (40, 2.0)))));
                Assert.Equal("30 8 7 3 2", Names(ed.SelectAll(Filter((-4, ">,>,*"), (10, At(19, -1))))));
                Assert.Equal("2", Names(ed.SelectAll(Filter((10, At(20, 0))))));
                Assert.Equal("2 1", Names(ed.SelectAll(Filter((-4, "<OR"), (0, "CIRCLE"), (62, 1), (-4, "OR>")))));
                Assert.Equal(
                    "6 5 4",
                    Names(ed.SelectAll(Filter((0, "LINE"), (-4, "<NOT"), (8, "0"), (-4, "NOT>"), (67, 0))))
                );
                Assert.Equal("Error", Names(ed.SelectAll(Filter((-4, "<OR"), (0, "CIRCLE")))));
                Assert.Equal("Error", Names(ed.SelectAll(Filter((-4, "<NAND"), (0, "CIRCLE")))));
                Assert.Equal("Error", Names(ed.SelectAll(Filter((0, "CIRCLE"), (-4, "OR>")))));
                Assert.Equal(12, ed.SelectAll(Filter()).Value.Count);
                Assert.Equal(12, ed.SelectAll(null).Value.Count);
                Assert.Throws<FormatException>(() => ed.SelectAll(Filter((62, "red"))));
                Assert.Equal(
                    Runtime.ErrorStatus.InvalidResultBuffer,
                    Assert.Throws<Runtime.Exception>(() => ed.SelectAll(Filter((18, "x")))).ErrorStatus
                );
                Assert.Throws<NullReferenceException>(() => ed.SelectAll(new SelectionFilter(null)));
            });

            var values = new[] { new TypedValue(0, "LINE") };
            var filter = new SelectionFilter(values);
            Assert.Same(values, filter.GetFilter());
        }

        [Fact]
        public void ExtendedDataIsAskedByItsApplication()
        {
            Type("(regapp \"MYAPP\")");
            Type(
                "(entmake (list '(0 . \"LINE\") '(62 . 40) '(10 0 40 0) '(11 1 40 0) '(-3 (\"MYAPP\" (1000 . \"abc\")))))"
            );

            Run(ed =>
            {
                Assert.Equal("40", Names(ed.SelectAll(Filter((1001, "my*")))));
                Assert.Equal("40", Names(ed.SelectAll(Filter((1001, "NOPE,MYAPP")))));
                Assert.Equal(
                    "40 2",
                    Names(ed.SelectAll(Filter((-4, "<OR"), (1001, "MYAPP"), (0, "CIRCLE"), (-4, "OR>"))))
                );
                Assert.Equal("Error", Names(ed.SelectAll(Filter((1001, "MYAPP"), (1001, "NOPE")))));
                Assert.Equal("Error", Names(ed.SelectAll(Filter((-3, "MYAPP")))));
            });
        }

        [Fact]
        public void TheImpliedSelection_IsSetAndRead()
        {
            Run(ed =>
            {
                ObjectId[] some = ed.SelectWindow(At(-5, -5), At(45, 1)).Value.GetObjectIds();
                ObjectId locked = ed.SelectCrossingWindow(At(-5, 9), At(45, 11)).Value.GetObjectIds()[0];
                ed.SetImpliedSelection(new[] { some[1], some[0], some[1], locked });
                Assert.Equal("2 3 4", Names(ed.SelectImplied()));
                Assert.Equal("2 3 4", Names(ed.SelectImplied()));
                Assert.Equal("4", Names(ed.SelectPrevious()));
                ObjectId paper = ed.SelectAll(Filter((67, 1))).Value.GetObjectIds()[0];
                ed.SetImpliedSelection(SelectionSet.FromObjectIds(new[] { paper, some[0] }));
                Assert.Equal("3", Names(ed.SelectImplied()));
                ed.SetImpliedSelection((ObjectId[])null);
                Assert.Equal("Error", Names(ed.SelectImplied()));
                Assert.Equal(
                    Runtime.ErrorStatus.NullObjectId,
                    Assert.Throws<Runtime.Exception>(() => ed.SetImpliedSelection(new[] { ObjectId.Null })).ErrorStatus
                );
            });
        }

        [Fact]
        public void ASetOfIds_KeepsThemAsGiven()
        {
            Run(ed =>
            {
                ObjectId[] some = ed.SelectWindow(At(-5, -5), At(45, 1)).Value.GetObjectIds();
                SelectionSet set = SelectionSet.FromObjectIds(new[] { some[1], some[0], some[1], ObjectId.Null });

                Assert.Equal(4, set.Count);
                Assert.Equal("2 3 2 null", Names(set.GetObjectIds()));
                Assert.Same(set.GetObjectIds(), set.GetObjectIds());
                Assert.Same(set[0], set[0]);
                Assert.Equal(SelectionMethod.Unavailable, set[0].SelectionMethod);
                Assert.Null(set[99]);
                Assert.Throws<ArgumentOutOfRangeException>(() => set[-1]);
                Assert.False(set.IsSynchronized);
                Assert.Null(set.SyncRoot);
                var copy = new SelectedObject[5];
                set.CopyTo(copy, 1);
                Assert.Null(copy[0]);
                Assert.Same(set[0], copy[1]);
                Assert.Equal(4, set.Cast<SelectedObject>().Count());
                Assert.StartsWith("(((", set.ToString(), StringComparison.Ordinal);
                Assert.EndsWith(",Unavailable,0,))", set.ToString(), StringComparison.Ordinal);
                set.Dispose();
                Assert.Empty(set);
                Assert.Throws<NullReferenceException>(() => set.GetObjectIds());
                Assert.Throws<NullReferenceException>(() => SelectionSet.FromObjectIds(null));
                Assert.Empty(SelectionSet.FromObjectIds(Array.Empty<ObjectId>()));
            });
        }

        [Fact]
        public void Descriptors_WriteAndCompare()
        {
            var one = new PickPointDescriptor(PickPointKind.LineSegment, At(1, 2), Vector3d.XAxis);
            var near = new PickPointDescriptor(PickPointKind.LineSegment, At(1, 2 + 1e-12), Vector3d.XAxis);

            Assert.Equal("(LineSegment,(1,2,0),(1,0,0))", one.ToString());
            Assert.Equal("(InfiniteLine,(0,0,0),(0,0,0))", default(PickPointDescriptor).ToString());
            Assert.True(one == near);
            Assert.True(one.Equals(near));
            Assert.False(one != near);
        }

        [Fact]
        public void SelectingWritesNothingIntoTheDrawing()
        {
            Run(ed => ed.SelectAll());
            var before = new System.IO.MemoryStream();
            Session.Document.Database.Save(before);

            Run(
                ed =>
                {
                    ed.SetImpliedSelection(ed.SelectAll().Value);
                    ed.GetSelection();
                },
                "ALL",
                ""
            );

            var after = new System.IO.MemoryStream();
            Session.Document.Database.Save(after);
            Assert.Equal(before.ToArray(), after.ToArray());
        }
    }
}

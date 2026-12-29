using System;
using System.Collections;
using System.Linq;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Geometry;
using OpenCAD2D.Runtime;
using Xunit;
using Exception = OpenCAD2D.Runtime.Exception;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>The lists and the two extents as AutoCAD 2021 answers for them.</summary>
    public sealed class GeometryCollectionTests
    {
        private static readonly Point3d First = new(1, 2, 3);

        [Fact]
        public void APoint_IsFoundByTheTolerance_AndANumberExactly()
        {
            var points = new Point3dCollection(new[] { First, new Point3d(4, 5, 6) });
            var numbers = new DoubleCollection(new[] { 1.0, double.NaN });

            Assert.Equal(0, points.IndexOf(new Point3d(1 + 1e-11, 2, 3)));
            Assert.Equal(-1, numbers.IndexOf(1 + 1e-13));
            Assert.False(numbers.Contains(double.NaN));
            Assert.True(new Vector3dCollection(new[] { Vector3d.XAxis }).Contains(new Vector3d(1, 1e-13, 0)));
        }

        [Fact]
        public void APointList_DoesNothingAtCount_AndRefusesFurtherOut()
        {
            var points = new Point3dCollection(new[] { First });

            points[1] = First;
            points.RemoveAt(1);

            Assert.Single(points);
            Assert.Throws<ArgumentOutOfRangeException>(() => points[2] = First);
            Assert.Throws<ArgumentOutOfRangeException>(() => points.RemoveAt(2));
            Assert.Throws<ArgumentOutOfRangeException>(() => points[-1]);
            Assert.Throws<ArgumentException>(() => points.Remove(Point3d.Origin));
            Assert.Throws<NullReferenceException>(() => ((IList)points).Add("a"));
            Assert.Throws<IndexOutOfRangeException>(() => points.CopyTo(new Point3d[1], 1));
        }

        [Fact]
        public void AForeach_SeesWhatIsAddedWhileItRuns()
        {
            var points = new Point3dCollection(new[] { First });
            var numbers = new DoubleCollection(new[] { 1.0 });
            int seen = 0;

            foreach (Point3d point in points)
            {
                if (seen++ == 0)
                {
                    points.Add(point);
                }
            }

            foreach (double number in numbers)
            {
                if (numbers.Count == 1)
                {
                    numbers.Add(number);
                    seen++;
                }
            }

            Assert.Equal(3, seen);
            Assert.Equal(2, points.Cast<Point3d>().Count());
        }

        [Fact]
        public void AListDisposedOf_Throws()
        {
            var points = new Point3dCollection(new[] { First });
            points.Dispose();

            Assert.Throws<NullReferenceException>(() => points.Count);
            Assert.Throws<NullReferenceException>(() => points.Add(First));
        }

        [Fact]
        public void TheOtherLists_KeepRoomAsAutoCadsDo()
        {
            var empty = new IntegerCollection();
            var none = new IntegerCollection(0);
            var three = new Int32Collection(new[] { 1, 2, 3 });

            none.Add(1);
            int one = none.Capacity;
            none.Add(2);
            none.Add(3);
            empty.AddRange(new int[100]);

            Assert.Equal((1, 4, 100), (one, none.Capacity, empty.Capacity));
            Assert.Equal(3, three.Capacity);
            Assert.Equal(3, three.Add(4));
            Assert.Equal(6, three.Capacity);
            Assert.Same(three, three.SyncRoot);
            Assert.Throws<ArgumentOutOfRangeException>(() => three.Capacity = 2);
            Assert.Throws<ArgumentOutOfRangeException>(() => three.Remove(99));
            Assert.Throws<ArgumentOutOfRangeException>(() => three.GetEnumerator().Current);
            Assert.Equal(10, UInt32Collection.DefaultSize);
            Assert.Equal(new[] { 1, 2, 3, 4 }, three.ToArray());
        }

        [Fact]
        public void EveryList_InsertsRemovesAndCopies()
        {
            var points = new Point2dCollection();
            points.Add(new Point2d(2, 2));
            points.Insert(0, new Point2d(1, 1));
            var copy = new Point2d[3];
            points.CopyTo(copy, 1);
            points.Remove(new Point2d(1, 1));
            var handles = new IntPtrCollection(new[] { (IntPtr)5 });

            Assert.Equal(new Point2d(2, 2), points[0]);
            Assert.Equal(new[] { default, new Point2d(1, 1), new Point2d(2, 2) }, copy);
            Assert.True(handles.Contains((IntPtr)5));
        }

        [Fact]
        public void ANewBox_HoldsNothing_AndADefaultOneTheOrigin()
        {
            var box = new Extents3d();
            var origin = default(Extents3d);

            Assert.Equal(new Point3d(1e20, 1e20, 1e20), box.MinPoint);
            box.TransformBy(Matrix3d.Rotation(0.3, Vector3d.ZAxis, Point3d.Origin));
            box.AddPoint(First);
            origin.AddPoint(First);

            Assert.Equal((First, First), (box.MinPoint, box.MaxPoint));
            Assert.Equal((Point3d.Origin, First), (origin.MinPoint, origin.MaxPoint));
        }

        [Fact]
        public void ABox_GrowsByPointsBoxesAndVectors()
        {
            var box = new Extents3d(First, new Point3d(4, 5, 6));
            box.AddExtents(new Extents3d());
            box.ExpandBy(new Vector3d(1, -1, 0.5));

            Assert.Equal(new Point3d(1, 1, 3), box.MinPoint);
            Assert.Equal(new Point3d(5, 5, 6.5), box.MaxPoint);
        }

        [Fact]
        public void ABoxTheWrongWayRound_IsInvalidInput_ButARectangleIsTaken()
        {
            Exception reversed = Assert.Throws<Exception>(() => new Extents3d(new Point3d(4, 2, 3), First));
            var rectangle = new Extents2d(4, 2, 1, 5);

            Assert.Equal(ErrorStatus.InvalidInput, reversed.ErrorStatus);
            Assert.Equal(new Point2d(4, 2), rectangle.MinPoint);
            Assert.True(rectangle == new Extents2d(4, 2, 1, 5 + 1e-11));
        }

        [Fact]
        public void ATransformedBox_GoesRoundItsEightCorners()
        {
            var box = new Extents3d(First, new Point3d(4, 5, 6));
            box.TransformBy(Matrix3d.Rotation(Math.PI / 4, Vector3d.ZAxis, Point3d.Origin));

            Assert.Equal(-2.8284271247461903, box.MinPoint.X, 12);
            Assert.Equal(6.3639610306789276, box.MaxPoint.Y, 12);
        }
    }
}

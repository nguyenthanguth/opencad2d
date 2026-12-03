using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Which display items a ghost outlines: the items of the objects MOVE took, found through the pick index where it has the
    /// places of each handle and by a walk of the list where it has not, the same either way and in the order of the list; and
    /// none of an item a block's clip (XCLIP) leaves out entirely. The drawing is 200 lines (the line from (10 i, 0) to
    /// (10 i + 5, i mod 7)), a circle of radius 3, a polyline, and an INSERT of a block of 4 lines.
    /// </summary>
    public class DragGhostLookupTests
    {
        /// <summary>The drawing, and the handles of its line 37, circle, polyline and INSERT, in the order they were added.</summary>
        private static CadDocument Drawing(out List<string> handles)
        {
            var db = new DxfDatabase("AC1027");
            var block = new DxfBlockTableRecord { Name = "FOUR" };
            db.BlockTable.Add(block);

            for (int k = 0; k < 4; k++)
            {
                block.AppendEntity(new DxfLine(new GeoPoint3(0, 20 + 5 * k, 0), new GeoPoint3(30, 20 + 6 * k, 0)));
            }

            handles = new List<string>();

            for (int i = 0; i < 200; i++)
            {
                var line = new DxfLine(new GeoPoint3(10 * i, 0, 0), new GeoPoint3(10 * i + 5, i % 7, 0));
                db.ModelSpace.AppendEntity(line);

                if (i == 37)
                {
                    handles.Add(line.Handle);
                }
            }

            var circle = new DxfCircle(new GeoPoint3(500, 50, 0), new GeoVector3(0, 0, 1), 3);
            var polyline = new DxfPolyline();
            polyline.AddVertexAt(0, new GeoPoint2(0, 60), 0.0, 0, 0);
            polyline.AddVertexAt(1, new GeoPoint2(40, 80), 0.0, 0, 0);
            polyline.AddVertexAt(2, new GeoPoint2(80, 60), 0.0, 0, 0);
            var insert = new DxfBlockReference(new GeoPoint3(1000, 0, 0), block);
            db.ModelSpace.AppendEntity(circle);
            db.ModelSpace.AppendEntity(polyline);
            db.ModelSpace.AppendEntity(insert);
            handles.Add(circle.Handle);
            handles.Add(polyline.Handle);
            handles.Add(insert.Handle);
            return CadDocument.From(db, "lookup.dxf");
        }

        /// <summary>MOVE started on some objects, its base point given, and the outlines its ghost gives.</summary>
        private static IReadOnlyList<double[]> Ghost(CadDocument document, IEnumerable<string> taken)
        {
            document.Selection.Set(taken.ToArray());
            var session = new CadCommandSession(document) { PickAperture = 1.0 };
            var ghost = new CadGhost();
            session.PromptChanged += (s, e) => ghost.Follow(session);
            session.Feed("MOVE");
            session.Feed(new GeoPoint2(0, 0));
            return ghost.Paths(document, document.ModelSpace, 0.1);
        }

        /// <summary>Makes the pick index and its places of each handle, as the canvas does when it draws a selected object.</summary>
        private static void WarmIndex(CadDocument document, string handle) =>
            Assert.NotEmpty(document.GetPickIndex(document.ModelSpace).IndicesOf(handle));

        [Fact]
        public void TheGhostOfSomeObjects_FoundThroughThePickIndex_IsTheOneTheWalkOfTheListGives()
        {
            CadDocument walked = Drawing(out List<string> handles);
            CadDocument indexed = Drawing(out _);
            List<string> reversed = Enumerable.Reverse(handles).ToList();

            IReadOnlyList<double[]> byWalk = Ghost(walked, reversed);
            WarmIndex(indexed, handles[0]);
            IReadOnlyList<double[]> byIndex = Ghost(indexed, reversed);

            // Line 37, the circle flattened, the polyline's 3 points and the 4 lines of the INSERT, in the order they were added.
            Assert.Equal(1 + 1 + 1 + 4, byIndex.Count);
            Assert.Equal(new[] { 370.0, 0.0, 375.0, 2.0 }, byIndex[0]);
            Assert.Equal(byWalk.Count, byIndex.Count);

            for (int i = 0; i < byWalk.Count; i++)
            {
                Assert.Equal(byWalk[i], byIndex[i]);
            }
        }

        [Fact]
        public void AGhostMadeBeforeThePickIndexExists_DoesNotMakeIt()
        {
            // Making the places of each handle goes over every item, so that it costs more than the walk it would replace.
            CadDocument document = Drawing(out List<string> handles);

            Assert.NotEmpty(Ghost(document, handles));
            Assert.Null(document.PeekPickIndex(document.ModelSpace));
        }

        /// <summary>
        /// A block GHD of 3 lines, one inside the clip, one outside and one cut by it, inserted at the
        /// origin and clipped to the rectangle from (-5, -5) to (20, 20) unless the caller asks it not to be.
        /// </summary>
        private static CadDocument Clipped(bool clip, out string handle)
        {
            var db = new DxfDatabase("AC1027");
            var block = new DxfBlockTableRecord { Name = "GHD" };
            db.BlockTable.Add(block);
            block.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)));
            block.AppendEntity(new DxfLine(new GeoPoint3(100, 50, 0), new GeoPoint3(110, 50, 0)));
            block.AppendEntity(new DxfLine(new GeoPoint3(15, 10, 0), new GeoPoint3(60, 10, 0)));
            var insert = new DxfBlockReference(new GeoPoint3(0, 0, 0), block);
            db.ModelSpace.AppendEntity(insert);
            handle = insert.Handle;
            CadDocument document = CadDocument.From(db, "clipped.dxf");

            if (clip)
            {
                var session = new CadCommandSession(document) { PickAperture = 1.0 };
                session.Feed("XCLIP");
                session.FeedSelection(new[] { handle });
                session.Enter();
                session.Feed("New boundary");
                session.Feed("Rectangular");
                session.Feed(new GeoPoint2(-5, -5));
                session.Feed(new GeoPoint2(20, 20));
            }

            return document;
        }

        [Fact]
        public void TheGhostOfAnUnclippedInsert_HasEveryLineOfTheBlock()
        {
            CadDocument document = Clipped(false, out string handle);

            Assert.Equal(3, Ghost(document, new[] { handle }).Count);
        }

        [Fact]
        public void TheGhostOfAClippedInsert_HasTheItemsTheClipDoesNotLeaveOut_ByTheWalkAndByTheIndex()
        {
            // The line from (0, 0) to (10, 0) is in the clip, the one from (15, 10) to (60, 10) is cut by its edge at x = 20 and
            // is dragged whole, the one at (100, 50) is out of it as the canvas draws it, so that it is not dragged; the frame of
            // the clip goes with the INSERT.
            CadDocument walked = Clipped(true, out string handle);
            CadDocument indexed = Clipped(true, out _);
            WarmIndex(indexed, handle);

            foreach (CadDocument document in new[] { walked, indexed })
            {
                IReadOnlyList<DisplayItem2> items = document
                    .GetDisplay(document.ModelSpace)
                    .Items.Where(i => i.Handle == handle)
                    .ToList();
                IReadOnlyList<double[]> paths = Ghost(document, new[] { handle });

                Assert.Equal(3, items.Count(i => i.BlockClip == null || i.BlockClip.Meets(i.Bounds)));
                Assert.Equal(items.Count(i => i.BlockClip == null || i.BlockClip.Meets(i.Bounds)), paths.Count);
                Assert.Equal(3, paths.Count);
                Assert.Equal(new[] { 0.0, 0.0, 10.0, 0.0 }, paths[0]);
                Assert.Equal(new[] { 15.0, 10.0, 60.0, 10.0 }, paths[1]);
                Assert.Equal(new[] { -5.0, -5.0, 20.0, -5.0, 20.0, 20.0, -5.0, 20.0, -5.0, -5.0 }, paths[2]);
            }
        }
    }
}

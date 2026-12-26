using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>The grips of an MTEXT tilted out of the plan stand where its words are seen, and drag it in its own plane.</summary>
    public class TiltedMTextGripTests
    {
        private const double Turn = Math.PI / 3.0;

        // Words turned 60 degrees about the y axis: a step of one along their lines is seen as a half along x and goes down.
        private static DxfMText Tilted(out CadDocument document, out string handle)
        {
            document = Blank();
            var text = new DxfMText
            {
                Contents = "word",
                Location = new GeoPoint3(10, 20, 0),
                TextHeight = 2.5,
                Width = 40,
                Normal = new GeoVector3(Math.Sin(Turn), 0, Math.Cos(Turn)),
                Direction = new GeoVector3(Math.Cos(Turn), 0, -Math.Sin(Turn)),
            };
            document.Database.ModelSpace.AppendEntity(text);
            handle = text.Handle;
            return text;
        }

        private static List<CadGrip> Corners(CadDocument document, string handle) =>
            CadGrips.Of(document.FindEntity(handle)).Where(g => g.Kind == CadGripKind.Corner).ToList();

        [Fact]
        public void TheCornersStandWhereTheWordsAreSeen()
        {
            Tilted(out CadDocument document, out string handle);
            IReadOnlyList<CadGrip> grips = CadGrips.Of(document.FindEntity(handle));

            // Held at the top left: the location is that corner; the right side 40 along the words, 20 of the plan.
            Assert.Equal(4, grips.Count);
            Near(P(10, 20), grips[0].Point);
            Near(P(30, 20), grips[1].Point);
            Assert.Equal(10, grips[2].Point.X, 9);
            Assert.True(grips[2].Point.Y < 20);
            Assert.Equal(30, grips[3].Point.X, 9);
        }

        [Fact]
        public void ACornerDraggedSizesTheBoxInItsPlane()
        {
            Tilted(out CadDocument document, out string handle);
            GeoPoint2 corner = Corners(document, handle)[0].Point;

            // The top right taken 10 further along x: 20 further along the words.
            Assert.True(document.GripDrag(handle, 1, P(40, corner.Y)).Succeeded);

            var text = Entity<DxfMText>(document, handle);
            Assert.Equal(60, text.Width, 9);
            Assert.Equal(10, text.Location.X, 9);
            Assert.Equal(20, text.Location.Y, 9);
            Assert.Equal(0, text.Location.Z, 9);
            Near(P(40, corner.Y), CadGrips.Of(text)[1].Point);
        }

        [Fact]
        public void TheTopLeftDraggedMovesTheLocationInThePlaneOfTheWords()
        {
            DxfMText text = Tilted(out CadDocument document, out string handle);
            text.Attachment = DxfAttachmentPoint.TopRight;

            // Held at the right, the left side is 40 back along the words: taken 5 further, the width is 50.
            IReadOnlyList<CadGrip> grips = CadGrips.Of(text);
            Near(P(-10, 20), grips[0].Point);
            Assert.True(document.GripDrag(handle, 0, P(-15, 20)).Succeeded);

            var sized = Entity<DxfMText>(document, handle);
            Assert.Equal(50, sized.Width, 9);
            Near(P(10, 20), new GeoPoint2(sized.Location.X, sized.Location.Y));
        }

        [Theory]
        [InlineData(0.6, 0.8)]
        [InlineData(-0.8, 0.6)]
        public void TheEditorStandsFlatTurnedAsTheWordsAreSeen(double x, double y)
        {
            DxfMText text = Tilted(out CadDocument document, out string handle);

            // The plane leant about the x axis, its words running at an angle: seen turned less than they are in it.
            text.Normal = new GeoVector3(0, -Math.Sin(Turn), Math.Cos(Turn));
            text.Direction = new GeoVector3(x, y * Math.Cos(Turn), y * Math.Sin(Turn));

            CadCommandSession session = Run(Session(document), "TEXTEDIT", new[] { handle });

            Assert.Equal(Math.Atan2(y * Math.Cos(Turn), x), session.Prompt.InPlace.Rotation, 9);
        }

        [Fact]
        public void WordsSeenEdgeOnHaveTheirLocationAlone()
        {
            DxfMText text = Tilted(out _, out _);
            text.Normal = new GeoVector3(1, 0, 0);
            text.Direction = new GeoVector3(0, 1, 0);

            Assert.Equal(CadGripKind.Insertion, Assert.Single(CadGrips.Of(text)).Kind);
        }

        // Each grip dragged to where it stands changes nothing, whatever the plane, the attachment and the columns, seen
        // from above, from below or at a slant about both axes.
        [Theory]
        [InlineData(0.3, 0.4, 0.866, false)]
        [InlineData(0.3, 0.4, -0.866, false)]
        [InlineData(-0.7, 0.1, 0.1, false)]
        [InlineData(0.3, 0.4, -0.866, true)]
        [InlineData(0.0, 0.6, 0.8, true)]
        public void AGripLeftWhereItStandsChangesNothing(double x, double y, double z, bool columns)
        {
            for (int attachment = 1; attachment <= 9; attachment++)
            {
                DxfMText text = Tilted(out CadDocument document, out string handle);
                var normal = new GeoVector3(x, y, z);
                text.Normal = normal / normal.Length;
                GeoVector3 direction = text.Normal.CrossProduct(new GeoVector3(0.2, 1, 0.1));
                text.Direction = direction / direction.Length;
                text.Attachment = (DxfAttachmentPoint)attachment;

                if (columns)
                {
                    text.SetStaticColumns(20, 5, 2);
                    text.Height = 30;
                }

                GeoPoint3 location = text.Location;
                double width = columns ? text.ColumnWidth : text.Width;
                double height = text.Height;

                for (int i = 0; i < CadGrips.Of(text).Count; i++)
                {
                    DxfMText now = Entity<DxfMText>(document, handle);
                    document.GripDrag(handle, i, CadGrips.Of(now)[i].Point);
                    DxfMText after = Entity<DxfMText>(document, handle);

                    Assert.Equal(location.X, after.Location.X, 6);
                    Assert.Equal(location.Y, after.Location.Y, 6);
                    Assert.Equal(location.Z, after.Location.Z, 6);
                    Assert.Equal(width, columns ? after.ColumnWidth : after.Width, 6);

                    // A box as high as its words say is given that height by a corner taken up.
                    if (height > 0)
                    {
                        Assert.Equal(height, after.Height, 6);
                    }
                }
            }
        }
    }
}

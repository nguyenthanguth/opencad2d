using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// MIRROR of a radius or a diameter whose words stand at their default place past a leader (a leader of 12, no flag 128)
    /// stands the words where the mirror of the original's words is. The words' place along the line is read from the block of
    /// the dimension as it stands, and the block of a mirrored dimension was still in the system of the turned-over normal
    /// when its normal was put back up: the circle of radius 30 at (400, 50) mirrored across x = 0 had its words drawn at
    /// (262.658, -281.329), with Erase old objects Yes or No, where the mirror of the original's words is (-434.212, 67.106).
    /// </summary>
    public class MirrorRadialDimensionTests
    {
        /// <summary>A radius or a diameter of a circle of radius 30 at (400, 50), its words at the default place past a leader of 12, drawn anew so that the block holds them there.</summary>
        private static CadDocument Drawing(bool diameter, out DxfDimension dimension)
        {
            CadDocument document = Blank();
            var circle = new DxfCircle(new GeoPoint3(400, 50, 0), GeoVector3.ZAxis, 30.0);
            document.Database.ModelSpace.AppendEntity(circle);
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(session, diameter ? "DIMDIAMETER" : "DIMRADIUS", new[] { circle.Handle }, P(440, 70));
            Assert.False(session.IsRunning);
            dimension = Assert.Single(All<DxfDimension>(document.ModelSpace));
            DxfDimension made = dimension;

            document.ApplyEdit("default place", null, s =>
            {
                var d = (DxfDimension)s.Document.FindEntity(made.Handle);
                d.UsingDefaultTextPosition = true;

                if (d is DxfRadialDimension radial)
                {
                    radial.LeaderLength = 12.0;
                }
                else
                {
                    ((DxfDiametricDimension)d).LeaderLength = 12.0;
                }

                Assert.True(CadCommands.Redraw(d));
            });

            return document;
        }

        private static GeoPoint3 WordsOf(DxfDimension dimension) =>
            dimension.DimBlock.OfType<DxfMText>().First(t => !t.IsErased).Location;

        [Theory]
        [InlineData(false, false, 0, 0, 0, 100)]
        [InlineData(false, true, 0, 0, 0, 100)]
        [InlineData(true, false, 0, 0, 0, 100)]
        [InlineData(true, true, 0, 0, 0, 100)]
        [InlineData(false, false, 0, 0, 100, 100)]
        [InlineData(true, true, 0, 0, 100, 100)]
        public void MirrorOfARadiusOrDiameterWithItsWordsAtTheDefaultPlaceAndALeader_StandsTheWordsWhereTheOriginalsAre(
            bool diameter,
            bool eraseOriginal,
            double x1,
            double y1,
            double x2,
            double y2
        )
        {
            CadDocument document = Drawing(diameter, out DxfDimension original);
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            GeoTransform3 mirror = CadEdits.MirrorAcross(P(x1, y1), P(x2, y2), session.Tolerance);
            GeoPoint3 words = WordsOf(original);
            GeoPoint3 expected = mirror.Transform(words);

            Run(session, "MIRROR", new[] { original.Handle }, Enter, P(x1, y1), P(x2, y2), eraseOriginal ? "Y" : "N");
            Assert.False(session.IsRunning);

            DxfDimension moved = eraseOriginal
                ? (DxfDimension)document.FindEntity(original.Handle)
                : All<DxfDimension>(document.ModelSpace).Last();
            Assert.Equal(eraseOriginal ? 1 : 2, All<DxfDimension>(document.ModelSpace).Count);
            Assert.Equal(0.0, (GeoVector3.ZAxis - moved.Normal).Length, 9);
            GeoPoint3 at = WordsOf(moved);

            // As far along the line as the original's, which a turn of the picture's own to read it keeps whatever the mirror.
            GeoPoint3 pick = mirror.Transform(new GeoPoint3(440.0, 70.0, 0.0));
            GeoPoint3 centre = mirror.Transform(new GeoPoint3(400.0, 50.0, 0.0));
            double length = Math.Sqrt(
                ((pick.X - centre.X) * (pick.X - centre.X)) + ((pick.Y - centre.Y) * (pick.Y - centre.Y))
            );
            double Reach(GeoPoint3 p) =>
                (((p.X - centre.X) * (pick.X - centre.X)) + ((p.Y - centre.Y) * (pick.Y - centre.Y))) / length;
            Assert.Equal(Reach(expected), Reach(at), 6);

            // Mirrored across a level or an upright line the words stand just where the original's mirror is.
            if (x1 == x2 || y1 == y2)
            {
                Assert.True(
                    (at - expected).Length < 1E-6,
                    "words at " + at + ", the mirror of the original's words is " + expected
                );
            }
        }

        /// <summary>A copy that shares the picture of the original, drawn anew, is laid out by the words of that picture as it was before.</summary>
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ARadiusOrDiameterWithItsWordsAtTheDefaultPlaceAndALeader_DrawnAnewWhileSharingItsPicture_IsLaidOutByTheOldPicturesWords(
            bool diameter
        )
        {
            CadDocument now = Drawing(diameter, out DxfDimension original);
            CadDocument was = Drawing(diameter, out DxfDimension originalThen);

            DxfDimension Redrawn(CadDocument document, DxfDimension of, bool copiedFirst)
            {
                DxfDimension copy = null;

                document.ApplyEdit("share", null, s =>
                {
                    copy = (DxfDimension)of.Clone();
                    s.Append(s.Document.ModelSpace, copy);
                    copy.DimBlock = of.DimBlock;
                    HashSet<string> shared = CadPropertyEditor.SharedPictures(s.Database);

                    if (copiedFirst)
                    {
                        CadCommands.OwnPicture(s.Database, copy, shared);
                        Assert.True(CadCommands.Redraw(copy));
                    }
                    else
                    {
                        Assert.True(CadCommands.Redraw(copy, s.Database, shared));
                    }
                });

                return copy;
            }

            GeoPoint3 before = WordsOf(original);
            DxfDimension drawn = Redrawn(now, original, false);
            DxfDimension reference = Redrawn(was, originalThen, true);

            Assert.NotEqual(original.DimBlock.Name, drawn.DimBlock.Name);
            Assert.Equal(WordsOf(reference), WordsOf(drawn));
            Assert.Equal(before, WordsOf(original));
        }
    }
}

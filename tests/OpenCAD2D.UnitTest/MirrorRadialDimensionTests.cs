using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// MIRROR of a radius or a diameter whose words stand at their default place past a leader (a leader of 12, no flag 128:
    /// AutoCAD 2021 writes a picked radius with flag 128 and a leader of nought, so this one comes from other writers) stands
    /// the words where the mirror of the original's words is. The words' place along the line is read from the block of the
    /// dimension as it stands, and the block of a mirrored dimension was still in the system of the turned-over normal when
    /// its normal was put back up: the circle of radius 30 at (400, 50) mirrored across x = 0 had its words drawn at
    /// (263.497, -279.652), with Erase old objects Yes or No, where the mirror of the original's words is (-439.161, 71.677).
    /// The picture is put right only where GeometryHelper moved it with the dimension (flag 32 of group 70, no group 12); a
    /// dimension it left the picture of is laid out as it was.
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

        /// <summary>The words stand as far along the line from the circle's centre as the mirror of the original's: the layout turns them to be read, which a mirror does not keep.</summary>
        private static void AssertAsFarAlongTheLine(GeoTransform3 mirror, GeoPoint3 expected, GeoPoint3 at)
        {
            GeoPoint3 pick = mirror.Transform(new GeoPoint3(440.0, 70.0, 0.0));
            GeoPoint3 centre = mirror.Transform(new GeoPoint3(400.0, 50.0, 0.0));
            double length = Math.Sqrt(
                ((pick.X - centre.X) * (pick.X - centre.X)) + ((pick.Y - centre.Y) * (pick.Y - centre.Y))
            );
            double Reach(GeoPoint3 p) =>
                (((p.X - centre.X) * (pick.X - centre.X)) + ((p.Y - centre.Y) * (pick.Y - centre.Y))) / length;
            Assert.Equal(Reach(expected), Reach(at), 6);
        }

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

            AssertAsFarAlongTheLine(mirror, expected, at);

            // Mirrored across an upright line the words stand just where the original's mirror is; across a level or a slanted
            // one they stand on the other side of the line, as the layout keeps them readable, as far along it.
            if (x1 == x2)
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

        /// <summary>The drawing of <see cref="Drawing"/> as a writer other than AutoCAD leaves it: <paramref name="tweak"/> "no32" takes flag 32 (its own block) out of group 70, "placed" gives it a group 12.</summary>
        private static CadDocument Variant(bool diameter, string tweak, out DxfDimension dimension)
        {
            CadDocument drawn = Drawing(diameter, out _);
            string text = drawn.Database.ToText();
            int at = text.IndexOf("AcDbDimension", StringComparison.Ordinal);
            int group = text.IndexOf("\n 70\n", at, StringComparison.Ordinal);
            int end = text.IndexOf('\n', group + 5);
            int kind = int.Parse(text.Substring(group + 5, end - group - 5).Trim(), CultureInfo.InvariantCulture);
            Assert.NotEqual(0, kind & 32);

            text =
                tweak == "no32"
                    ? text.Substring(0, group + 5)
                        + (kind & ~32).ToString(CultureInfo.InvariantCulture)
                        + text.Substring(end)
                    : text.Substring(0, group) + "\n 12\n0.0\n 22\n0.0\n 32\n0.0" + text.Substring(group);
            CadDocument document = CadDocument.From(DxfDatabase.Parse(text), "variant.dxf");
            dimension = Assert.Single(All<DxfDimension>(document.ModelSpace));
            Assert.NotNull(dimension.DimBlock);
            Assert.Single(dimension.DimBlock.OfType<DxfMText>());
            return document;
        }

        /// <summary>The words of the mirror of the dimension as MIRROR left them before the picture was put right: moved by <c>TransformBy</c>, the normal put up, the picture drawn anew.</summary>
        private static GeoPoint3 WordsAsTheyWere(
            CadDocument document,
            DxfDimension original,
            bool eraseOriginal,
            GeoTransform3 mirror
        )
        {
            double horizontal = original.HorizontalRotation;
            DxfDimension moved = original;

            document.ApplyEdit("as it was", null, s =>
            {
                if (!eraseOriginal)
                {
                    moved = (DxfDimension)original.Clone();
                    CadOwnerTag.Remove(moved);
                    s.Append(s.Document.ModelSpace, moved);
                    CadCommands.CopyPicture(s.Database, moved, original.DimBlock);
                }

                moved.TransformBy(mirror);
                CadCommands.UprightMirroredDimension(moved);

                // MIRROR keeps the rotation of the original (nought for a radius: no group 51).
                moved.HorizontalRotation = horizontal;

                Assert.True(CadCommands.Redraw(moved));
            });

            return WordsOf(moved);
        }

        /// <summary>
        /// A radius or a diameter GeometryHelper moves without its picture (no flag 32, or a group 12) is laid out as it was
        /// before the picture of the others was put right: the picture stays where it was, so the words are read from there.
        /// </summary>
        [Theory]
        [InlineData(false, "no32", false, 0, 0, 100, 0)]
        [InlineData(false, "no32", true, 0, 0, 100, 0)]
        [InlineData(false, "no32", false, 0, 0, 100, 100)]
        [InlineData(false, "no32", true, 0, 0, 100, 100)]
        [InlineData(false, "placed", false, 0, 0, 100, 0)]
        [InlineData(false, "placed", true, 0, 0, 100, 0)]
        [InlineData(false, "placed", false, 0, 0, 100, 100)]
        [InlineData(false, "placed", true, 0, 0, 100, 100)]
        [InlineData(true, "no32", false, 0, 0, 100, 100)]
        [InlineData(true, "placed", true, 0, 0, 100, 0)]
        public void MirrorOfARadiusOrDiameterGeometryHelperMovesWithoutItsPicture_LaysTheWordsOutAsItDidBefore(
            bool diameter,
            string tweak,
            bool eraseOriginal,
            double x1,
            double y1,
            double x2,
            double y2
        )
        {
            CadDocument document = Variant(diameter, tweak, out DxfDimension original);
            CadDocument was = Variant(diameter, tweak, out DxfDimension originalThen);
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            GeoTransform3 mirror = CadEdits.MirrorAcross(P(x1, y1), P(x2, y2), session.Tolerance);
            GeoPoint3 before = WordsAsTheyWere(was, originalThen, eraseOriginal, mirror);

            Run(session, "MIRROR", new[] { original.Handle }, Enter, P(x1, y1), P(x2, y2), eraseOriginal ? "Y" : "N");
            Assert.False(session.IsRunning);

            DxfDimension moved = eraseOriginal
                ? (DxfDimension)document.FindEntity(original.Handle)
                : All<DxfDimension>(document.ModelSpace).Last();
            GeoPoint3 at = WordsOf(moved);

            // The copy of a dimension with no flag 32 is given a block of its own, which sets the flag: its picture is moved with it.
            if (tweak == "no32" && !eraseOriginal)
            {
                AssertAsFarAlongTheLine(mirror, mirror.Transform(WordsOf(original)), at);
                return;
            }

            Assert.True((at - before).Length < 1E-6, "words at " + at + ", as they were laid out " + before);
        }

        /// <summary>An annotative radius or diameter at scales 1:50 and 1:100, its words at the default place past a leader, drawn anew.</summary>
        internal static CadDocument AnnotativeDrawing(bool diameter, out DxfDimension dimension)
        {
            CadDocument document = AnnotativeDimensionTests.Scaled();
            var circle = new DxfCircle(new GeoPoint3(400, 50, 0), GeoVector3.ZAxis, 30.0);
            document.Database.ModelSpace.AppendEntity(circle);
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(session, diameter ? "DIMDIAMETER" : "DIMRADIUS", new[] { circle.Handle }, P(440, 70));
            dimension = Assert.Single(All<DxfDimension>(document.ModelSpace));
            Run(session, "-OBJECTSCALE", new[] { dimension.Handle }, Enter, "A", "1:100", Enter);
            Assert.Equal(2, dimension.GetContexts().Count());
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

        /// <summary>
        /// An annotative radius or diameter, which GeometryHelper moves with the picture of each of its scales, has its words laid
        /// out where the original's mirror is. The layout of the words of an annotative radius past a leader moves them on
        /// each time it is drawn, so the place is that of the original drawn once more, which a twin of the drawing gives.
        /// </summary>
        [Theory]
        [InlineData(false, false)]
        [InlineData(false, true)]
        [InlineData(true, false)]
        public void MirrorOfAnAnnotativeRadiusOrDiameterWithItsWordsAtTheDefaultPlaceAndALeader_StandsTheWordsWhereTheOriginalsAre(
            bool diameter,
            bool eraseOriginal
        )
        {
            CadDocument document = AnnotativeDrawing(diameter, out DxfDimension original);
            CadDocument twin = AnnotativeDrawing(diameter, out DxfDimension twinned);
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            GeoTransform3 mirror = CadEdits.MirrorAcross(P(0, 0), P(0, 100), session.Tolerance);
            twin.ApplyEdit("once more", null, s =>
                Assert.True(CadCommands.Redraw((DxfDimension)s.Document.FindEntity(twinned.Handle)))
            );
            GeoPoint3 expected = mirror.Transform(WordsOf(twinned));

            Run(session, "MIRROR", new[] { original.Handle }, Enter, P(0, 0), P(0, 100), eraseOriginal ? "Y" : "N");
            Assert.False(session.IsRunning);

            DxfDimension moved = eraseOriginal
                ? (DxfDimension)document.FindEntity(original.Handle)
                : All<DxfDimension>(document.ModelSpace).Last();
            GeoPoint3 at = WordsOf(moved);
            Assert.True(
                (at - expected).Length < 1E-6,
                "words at " + at + ", the mirror of the original's words drawn once more is " + expected
            );
        }
    }
}

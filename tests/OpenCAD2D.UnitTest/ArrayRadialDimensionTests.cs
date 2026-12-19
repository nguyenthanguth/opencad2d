using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// An associative array of a radius or a diameter whose words stand at their default place past a leader (a leader of 12, no
    /// flag 128: AutoCAD 2021 writes a picked radius with flag 128 and a leader of nought, so this one comes from other writers)
    /// stands each item's words where the layout puts them for the item's own points, as AutoCAD 2021's array does for the radius
    /// it makes: the picture is laid out afresh from the points the item's transformation gives, and never from the words of the
    /// picture the dimension had (a block's, an array's source's), which GeometryHelper's <c>GetTransformedCopy</c> leaves where
    /// the original is. EXPLODE of the array, of a block holding the dimension, of a moved, turned, scaled or mirrored block
    /// and ARRAYEDIT Replace give the same words. The circle of radius 30 at (400, 50) arrayed 2 by 2 had the words of its
    /// source at (379.206, 191.588) where they belong at (17.708, 10.839), when they were read back from the block.
    /// </summary>
    public class ArrayRadialDimensionTests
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

        /// <summary>The centre of the circle a radius or a diameter measures, and the point of its rim the line runs to.</summary>
        private static void Rim(DxfDimension dimension, out GeoPoint3 centre, out GeoPoint3 chord)
        {
            if (dimension is DxfRadialDimension radial)
            {
                centre = radial.Center;
                chord = radial.ChordPoint;
                return;
            }

            var diametric = (DxfDiametricDimension)dimension;
            chord = diametric.ChordPoint;
            centre = new GeoPoint3(
                (diametric.ChordPoint.X + diametric.FarChordPoint.X) / 2.0,
                (diametric.ChordPoint.Y + diametric.FarChordPoint.Y) / 2.0,
                0.0
            );
        }

        private static GeoPoint3 WordsOf(DxfDimension dimension) =>
            dimension.DimBlock.OfType<DxfMText>().First(t => !t.IsErased).Location;

        /// <summary>The drawing as text, with the handle seed left out: undo gives back every object and block, not the handles used.</summary>
        private static string Text(CadDocument document) =>
            Regex.Replace(document.Database.ToText(), "\\$HANDSEED\n  5\n[0-9A-F]+\n", string.Empty);

        private static DxfBlockReference MakeArray(CadCommandSession session, DxfDimension original, bool polar)
        {
            if (polar)
            {
                Run(session, "ARRAYPOLAR", new[] { original.Handle }, Enter, P(400, 50), "I", "4", "X");
            }
            else
            {
                Run(
                    session,
                    "ARRAYRECT",
                    new[] { original.Handle },
                    Enter,
                    "COL",
                    "2",
                    Enter,
                    "R",
                    "2",
                    Enter,
                    Enter,
                    Enter
                );
            }

            Assert.False(session.IsRunning);
            return Assert.Single(All<DxfBlockReference>(session.Document.ModelSpace));
        }

        private static DxfDimension SourceOf(CadDocument document, DxfBlockReference array)
        {
            CadArrays.Record record = CadArrays.Find(document.Database, array);
            Assert.NotNull(record);
            DxfBlockTableRecord source = document.Database.BlockTable.Single(b => b.Handle == record.SourceBlockHandle);
            return source.OfType<DxfDimension>().Single(d => !d.IsErased);
        }

        /// <summary>The words stand as far along the line from the circle's centre as the original's: the layout turns them to be read, which a rotation does not keep.</summary>
        private static void AssertAsFarAlongTheLine(GeoPoint3 centre, GeoPoint3 chord, GeoPoint3 expected, GeoPoint3 at)
        {
            double length = Math.Sqrt(
                ((chord.X - centre.X) * (chord.X - centre.X)) + ((chord.Y - centre.Y) * (chord.Y - centre.Y))
            );
            double Reach(GeoPoint3 p) =>
                (((p.X - centre.X) * (chord.X - centre.X)) + ((p.Y - centre.Y) * (chord.Y - centre.Y))) / length;
            Assert.Equal(Reach(expected), Reach(at), 6);
        }

        /// <summary>Where item <paramref name="k"/> of 4 puts a point: moved by the item's own offset in a rectangular array (read from its first), turned a quarter about the circle's centre per item in a polar one.</summary>
        private static GeoPoint3 Placed(GeoPoint3 point, int k, bool polar, GeoTransform3 item, GeoTransform3 first)
        {
            if (!polar)
            {
                GeoPoint3 at = item.Transform(GeoPoint3.Origin);
                GeoPoint3 from = first.Transform(GeoPoint3.Origin);
                return new GeoPoint3(point.X + at.X - from.X, point.Y + at.Y - from.Y, point.Z);
            }

            double angle = k * Math.PI / 2.0;
            double x = point.X - 400.0;
            double y = point.Y - 50.0;
            return new GeoPoint3(
                400.0 + x * Math.Cos(angle) - y * Math.Sin(angle),
                50.0 + x * Math.Sin(angle) + y * Math.Cos(angle),
                point.Z
            );
        }

        [Theory]
        [InlineData(false, false)]
        [InlineData(true, false)]
        [InlineData(false, true)]
        [InlineData(true, true)]
        public void AnAssociativeArrayOfARadiusOrDiameterWithItsWordsAtTheDefaultPlaceAndALeader_PutsEachItemsWordsWhereTheItemsTransformationPutsTheOriginals(
            bool diameter,
            bool polar
        )
        {
            CadDocument document = Drawing(diameter, out DxfDimension original);
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            GeoPoint3 words = WordsOf(original);
            DxfBlockReference array = MakeArray(session, original, polar);
            DxfDimension source = SourceOf(document, array);
            GeoTransform3 world = array.BlockTransform;
            List<GeoTransform3> items = array
                .BlockTableRecord.OfType<DxfBlockReference>()
                .Where(i => !i.IsErased)
                .Select(i => world * i.BlockTransform)
                .ToList();
            Assert.Equal(4, items.Count);

            for (int k = 0; k < items.Count; k++)
            {
                GeoPoint3 at = items[k].Transform(WordsOf(source));
                GeoPoint3 expected = Placed(words, k, polar, items[k], items[0]);
                Assert.True(
                    (at - expected).Length < 1E-6,
                    "item " + k + " has its words at " + at + ", the original's moved by the item are " + expected
                );
            }
        }

        [Theory]
        [InlineData(false, false)]
        [InlineData(true, false)]
        [InlineData(false, true)]
        [InlineData(true, true)]
        public void ExplodeOfAnAssociativeArrayOfARadiusOrDiameterWithItsWordsAtTheDefaultPlaceAndALeader_StandsEachItemsWordsWhereTheItemsAre(
            bool diameter,
            bool polar
        )
        {
            CadDocument document = Drawing(diameter, out DxfDimension original);
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            GeoPoint3 words = WordsOf(original);
            GeoPoint3 textAt = original.TextPosition;
            DxfBlockReference array = MakeArray(session, original, polar);
            GeoTransform3 world = array.BlockTransform;
            List<GeoTransform3> moves = array
                .BlockTableRecord.OfType<DxfBlockReference>()
                .Where(i => !i.IsErased)
                .Select(i => world * i.BlockTransform)
                .ToList();
            GeoTransform3 first = moves[0];
            string before = Text(document);

            Run(session, "EXPLODE", new[] { array.Handle }, Enter);
            Assert.False(session.IsRunning);
            List<DxfDimension> exploded = All<DxfDimension>(document.ModelSpace);
            Assert.Equal(4, exploded.Count);
            string after = Text(document);

            for (int k = 0; k < exploded.Count; k++)
            {
                DxfDimension item = exploded[k];
                GeoPoint3 expectedWords = Placed(words, k, polar, moves[k], first);
                GeoPoint3 at = WordsOf(item);
                Rim(item, out GeoPoint3 centre, out GeoPoint3 chord);
                AssertAsFarAlongTheLine(centre, chord, expectedWords, at);
                GeoPoint3 textExpected = Placed(textAt, k, polar, moves[k], first);

                if (!polar)
                {
                    Assert.True(
                        (at - expectedWords).Length < 1E-6,
                        "item "
                            + k
                            + " has its words at "
                            + at
                            + ", the original's moved by the item are "
                            + expectedWords
                    );
                    Assert.True((item.TextPosition - textExpected).Length < 1E-6);
                }
            }

            Assert.True(document.Undo());
            Assert.Equal(before, Text(document));
            Assert.True(document.Redo());
            Assert.Equal(after, Text(document));

            // The picture of each is what a regeneration draws.
            foreach (DxfDimension item in exploded)
            {
                List<string> drawn = MirrorDimensionPictureTests.Picture(item);
                DxfDimension again = item;
                document.ApplyEdit("regen", null, s =>
                    Assert.True(CadCommands.Redraw((DxfDimension)s.Document.FindEntity(again.Handle)))
                );
                Assert.Equal(drawn, MirrorDimensionPictureTests.Picture(item));
            }
        }

        [Theory]
        [InlineData(false, 0.0)]
        [InlineData(true, 0.0)]
        [InlineData(false, 90.0)]
        [InlineData(true, 30.0)]
        public void ExplodeOfABlockWithARadiusOrDiameterWithItsWordsAtTheDefaultPlaceAndALeader_StandsTheWordsWhereTheBlocksAre(
            bool diameter,
            double turn
        )
        {
            CadDocument document = Drawing(diameter, out DxfDimension original);
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            GeoPoint3 words = WordsOf(original);
            Rim(original, out GeoPoint3 centre, out _);
            GeoPoint3 textAt = original.TextPosition;

            Run(session, "-BLOCK", "B1", P(400, 50), new[] { original.Handle }, Enter);
            Run(
                session,
                "-INSERT",
                "B1",
                P(100, 200),
                "1",
                "1",
                turn.ToString(System.Globalization.CultureInfo.InvariantCulture)
            );
            DxfBlockReference insert = Assert.Single(All<DxfBlockReference>(document.ModelSpace));
            GeoTransform3 move = insert.BlockTransform;
            Run(session, "EXPLODE", new[] { insert.Handle }, Enter);
            DxfDimension exploded = Assert.Single(All<DxfDimension>(document.ModelSpace));
            GeoPoint3 expected = move.Transform(new GeoPoint3(words.X - 400, words.Y - 50, words.Z));
            GeoPoint3 at = WordsOf(exploded);
            Rim(exploded, out GeoPoint3 newCentre, out GeoPoint3 newChord);
            Assert.True((newCentre - move.Transform(new GeoPoint3(centre.X - 400, centre.Y - 50, 0))).Length < 1E-6);
            AssertAsFarAlongTheLine(newCentre, newChord, expected, at);

            if (turn == 0.0)
            {
                Assert.True(
                    (at - expected).Length < 1E-6,
                    "words at " + at + ", the original's moved by the block are " + expected
                );
                GeoPoint3 textExpected = move.Transform(new GeoPoint3(textAt.X - 400, textAt.Y - 50, 0));
                Assert.True((exploded.TextPosition - textExpected).Length < 1E-6);
            }
        }

        /// <summary>The block inserted at (100, 200) with the scale given and the turn, exploded: the dimension it explodes to, the first original's words.</summary>
        private static DxfDimension ExplodedBlock(
            bool diameter,
            string scaleX,
            string scaleY,
            double turn,
            out GeoTransform3 move,
            out DxfDimension original,
            out CadDocument document
        )
        {
            document = Drawing(diameter, out original);
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(session, "-BLOCK", "B1", P(400, 50), new[] { original.Handle }, Enter);
            Run(
                session,
                "-INSERT",
                "B1",
                P(100, 200),
                scaleX,
                scaleY,
                turn.ToString(System.Globalization.CultureInfo.InvariantCulture)
            );
            DxfBlockReference insert = Assert.Single(All<DxfBlockReference>(document.ModelSpace));
            move = insert.BlockTransform;
            Run(session, "EXPLODE", new[] { insert.Handle }, Enter);
            Assert.False(session.IsRunning, string.Join(" / ", session.History.Reverse().Take(4)));
            return Assert.Single(All<DxfDimension>(document.ModelSpace));
        }

        /// <summary>
        /// A block inserted with its X scale twice its Y scale (AutoCAD 2021 draws the dimension anew from its points, its words
        /// at the place it lays them out) explodes: the explode was refused, for the picture cannot be sheared.
        /// </summary>
        [Theory]
        [InlineData(false, 0.0)]
        [InlineData(true, 0.0)]
        [InlineData(false, 30.0)]
        [InlineData(true, 30.0)]
        public void ExplodeOfABlockScaledTwoByOneWithARadiusOrDiameterWithItsWordsAtTheDefaultPlaceAndALeader_ExplodesAndStandsTheWordsPastTheRim(
            bool diameter,
            double turn
        )
        {
            DxfDimension exploded = ExplodedBlock(
                diameter,
                "2",
                "1",
                turn,
                out GeoTransform3 move,
                out DxfDimension original,
                out _
            );
            Rim(original, out GeoPoint3 centre, out _);
            Rim(exploded, out GeoPoint3 newCentre, out GeoPoint3 newChord);
            Assert.True((newCentre - move.Transform(new GeoPoint3(centre.X - 400, centre.Y - 50, 0))).Length < 1E-6);
            GeoPoint3 at = WordsOf(exploded);
            double reach =
                ((at.X - newCentre.X) * (newChord.X - newCentre.X) + (at.Y - newCentre.Y) * (newChord.Y - newCentre.Y))
                / (newChord - newCentre).Length;
            Assert.True(reach > (newChord - newCentre).Length, "words reach " + reach + " along the line");
        }

        /// <summary>A block inserted mirrored (X scale -1) explodes with its words where the mirror of the original's are, as AutoCAD 2021 stands them: (58.3967, 215.652) for the radius of a circle of 30.</summary>
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ExplodeOfAMirroredBlockWithARadiusOrDiameterWithItsWordsAtTheDefaultPlaceAndALeader_StandsTheWordsWhereTheMirrorOfTheOriginalsAre(
            bool diameter
        )
        {
            DxfDimension exploded = ExplodedBlock(
                diameter,
                "-1",
                "1",
                0.0,
                out GeoTransform3 move,
                out DxfDimension original,
                out _
            );
            GeoPoint3 words = WordsOf(original);
            GeoPoint3 expected = move.Transform(new GeoPoint3(words.X - 400, words.Y - 50, words.Z));
            Assert.Equal(0.0, (GeoVector3.ZAxis - exploded.Normal).Length, 9);
            Assert.True(
                (WordsOf(exploded) - expected).Length < 1E-6,
                "words at " + WordsOf(exploded) + ", the mirror of the original's words is " + expected
            );
        }

        /// <summary>An associative array mirrored with its source erased and then exploded has its words where the mirror of each item's are.</summary>
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ExplodeOfAMirroredAssociativeArrayOfARadiusOrDiameterWithItsWordsAtTheDefaultPlaceAndALeader_StandsEachItemsWordsWhereTheMirrorOfTheItemsAre(
            bool diameter
        )
        {
            CadDocument document = Drawing(diameter, out DxfDimension original);
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            GeoPoint3 words = WordsOf(original);
            DxfBlockReference array = MakeArray(session, original, false);
            GeoTransform3 world = array.BlockTransform;
            List<GeoTransform3> moves = array
                .BlockTableRecord.OfType<DxfBlockReference>()
                .Where(i => !i.IsErased)
                .Select(i => world * i.BlockTransform)
                .ToList();
            var expected = new List<GeoPoint3>();

            for (int k = 0; k < moves.Count; k++)
            {
                GeoPoint3 there = Placed(words, k, false, moves[k], moves[0]);
                expected.Add(new GeoPoint3(-there.X, there.Y, there.Z));
            }

            Run(session, "MIRROR", new[] { array.Handle }, Enter, P(0, 0), P(0, 100), "Y");
            Assert.False(session.IsRunning);
            DxfBlockReference mirrored = Assert.Single(All<DxfBlockReference>(document.ModelSpace));
            Run(session, "EXPLODE", new[] { mirrored.Handle }, Enter);
            List<DxfDimension> exploded = All<DxfDimension>(document.ModelSpace);
            Assert.Equal(4, exploded.Count);

            foreach (DxfDimension item in exploded)
            {
                Assert.Equal(0.0, (GeoVector3.ZAxis - item.Normal).Length, 9);
                GeoPoint3 at = WordsOf(item);
                Assert.Contains(expected, e => (e - at).Length < 1E-6);
            }
        }

        /// <summary>An annotative one: the words the array's explode draws are those the original drawn again twice (the array's source and the explode) has, moved by the item; the layout of an annotative radius past a leader moves its words on at each drawing.</summary>
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ExplodeOfAnAssociativeArrayOfAnAnnotativeRadiusOrDiameterWithItsWordsAtTheDefaultPlaceAndALeader_StandsEachItemsWordsWhereTheOriginalsAreMoved(
            bool diameter
        )
        {
            CadDocument document = MirrorRadialDimensionTests.AnnotativeDrawing(diameter, out DxfDimension original);
            CadDocument twin = MirrorRadialDimensionTests.AnnotativeDrawing(diameter, out DxfDimension twinned);
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;

            for (int i = 0; i < 2; i++)
            {
                twin.ApplyEdit("once more", null, s =>
                    Assert.True(CadCommands.Redraw((DxfDimension)s.Document.FindEntity(twinned.Handle)))
                );
            }

            GeoPoint3 words = WordsOf(twinned);
            DxfBlockReference array = MakeArray(session, original, false);
            GeoTransform3 world = array.BlockTransform;
            List<GeoTransform3> moves = array
                .BlockTableRecord.OfType<DxfBlockReference>()
                .Where(i => !i.IsErased)
                .Select(i => world * i.BlockTransform)
                .ToList();
            Run(session, "EXPLODE", new[] { array.Handle }, Enter);
            List<DxfDimension> exploded = All<DxfDimension>(document.ModelSpace);
            Assert.Equal(4, exploded.Count);

            for (int k = 0; k < exploded.Count; k++)
            {
                GeoPoint3 expected = Placed(words, k, false, moves[k], moves[0]);
                GeoPoint3 at = WordsOf(exploded[k]);
                Assert.True(
                    (at - expected).Length < 1E-6,
                    "item " + k + " has its words at " + at + ", the original's moved by the item are " + expected
                );
            }
        }

        /// <summary>The same drawn into the block of a replaced item: the words of the dimension that replaces an item stand where the item puts them.</summary>
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ArrayEditReplaceOfAnItemByARadiusOrDiameterWithItsWordsAtTheDefaultPlaceAndALeader_StandsTheWordsWhereTheItemIs(
            bool diameter
        )
        {
            CadDocument document = Drawing(diameter, out DxfDimension original);
            var line = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0));
            document.ApplyEdit("line", null, s => s.Append(s.Document.ModelSpace, line));
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            GeoPoint3 words = WordsOf(original);
            Run(session, "ARRAYRECT", new[] { line.Handle }, Enter, "AS", "Y", "COU", "2", "2", "S", "20", "15", "X");
            Assert.False(session.IsRunning, string.Join(" / ", session.History.Reverse().Take(6)));
            DxfBlockReference array = All<DxfBlockReference>(document.ModelSpace).Single();
            Run(
                session,
                "ARRAYEDIT",
                new[] { array.Handle },
                "REP",
                new[] { original.Handle },
                Enter,
                P(400, 50),
                P(25, 0),
                Enter,
                "X"
            );
            Assert.False(session.IsRunning, string.Join(" | ", session.History.Reverse().Take(6)));
            Run(session, "EXPLODE", new[] { array.Handle }, Enter);
            DxfDimension exploded = Assert.Single(All<DxfDimension>(document.ModelSpace));
            Rim(exploded, out GeoPoint3 centre, out GeoPoint3 chord);
            GeoPoint3 expected = new GeoPoint3(words.X + centre.X - 400.0, words.Y + centre.Y - 50.0, 0.0);
            AssertAsFarAlongTheLine(centre, chord, expected, WordsOf(exploded));
            Assert.True(
                (WordsOf(exploded) - expected).Length < 1E-6,
                "words at " + WordsOf(exploded) + ", the original's moved are " + expected
            );
        }
    }
}

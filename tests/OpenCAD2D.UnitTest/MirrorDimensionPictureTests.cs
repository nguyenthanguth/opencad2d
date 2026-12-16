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
    /// MIRROR (Erase No) of dimensions draws each copy's picture once. It copied the picture of the original into a block
    /// of the copy's own and moved it, and then drew the picture anew, which erased every entity it had copied: 1 000
    /// dimensions of a drawing of 309 000 objects took 3.9 s to mirror, 0.5 s of it to save the undo step the erased entities made
    /// slow, and take 2.9 s and 0.08 s now. The copy is given a block with nothing in it, which the drawing fills. Here the
    /// pictures are compared, kind by kind, with the ones the copy and the redraw made the old way, where the redraw reads
    /// nothing of the picture it replaces; a radius or a diameter laid out by its words is <see cref="MirrorRadialDimensionTests"/>'s,
    /// as the old way drew those words in the wrong place. Each entity of the original's picture is not copied for nothing.
    /// </summary>
    public class MirrorDimensionPictureTests
    {
        private const string Mirror = "MIRROR";

        /// <summary>The kinds of dimension a drawing holds, each on a block of its own: level, upright, aligned, with its words turned, slanted, an angle, a radius, one broken at a line, and one made by a library the commands do not draw.</summary>
        internal static CadDocument Drawing(out List<string> handles)
        {
            CadDocument document = Blank();
            var circle = new DxfCircle(new GeoPoint3(400, 50, 0), GeoVector3.ZAxis, 30.0);
            document.Database.ModelSpace.AppendEntity(circle);
            var one = new DxfLine(new GeoPoint3(600, 0, 0), new GeoPoint3(700, 0, 0));
            var two = new DxfLine(new GeoPoint3(600, 0, 0), new GeoPoint3(660, 80, 0));
            document.Database.ModelSpace.AppendEntity(one);
            document.Database.ModelSpace.AppendEntity(two);
            var across = new DxfLine(new GeoPoint3(1230, -10, 0), new GeoPoint3(1230, 40, 0));
            document.Database.ModelSpace.AppendEntity(across);
            // Two lines that never meet: a dimension of them has no picture the commands can draw anew.
            DxfBlockTableRecord block = new DxfBlockTableRecord { Name = "*D" };
            document.Database.BlockTable.Add(block);
            block.AppendEntity(new DxfLine(new GeoPoint3(1400, 0, 0), new GeoPoint3(1500, 30, 0)));
            var parallel = new DxfLineAngularDimension2(
                new GeoPoint3(1400, 0, 0),
                new GeoPoint3(1500, 0, 0),
                new GeoPoint3(1400, 10, 0),
                new GeoPoint3(1500, 10, 0),
                new GeoPoint3(1450, 20, 0),
                string.Empty,
                null
            )
            {
                DimBlock = block,
            };
            document.Database.ModelSpace.AppendEntity(parallel);

            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;

            Run(session, "DLI", P(0, 0), P(100, 0), P(50, 20));
            Run(session, "DLI", P(0, 50), P(0, 100), P(-20, 75));
            Run(session, "DAL", P(200, 0), P(260, 80), P(250, 20));

            Run(session, "DIMRADIUS", new[] { circle.Handle }, P(440, 70));

            Run(session, "DIMANGULAR", new[] { one.Handle }, new[] { two.Handle }, P(650, 30));

            Run(session, "DLI", P(800, 0), P(900, 0), P(850, 20));
            List<DxfRotatedDimension> linear = All<DxfRotatedDimension>(document.ModelSpace);
            DxfRotatedDimension turned = linear[linear.Count - 1];
            Run(session, "DLI", P(1000, 0), P(1100, 0), P(1050, 20));
            DxfRotatedDimension slanted = All<DxfRotatedDimension>(document.ModelSpace).Last();
            Run(session, "DLI", P(1200, 0), P(1300, 0), P(1250, 20));
            DxfRotatedDimension broken = All<DxfRotatedDimension>(document.ModelSpace).Last();
            Run(session, "DIMBREAK", new[] { broken.Handle }, "A");

            document.ApplyEdit("kinds", null, s =>
            {
                var words = (DxfRotatedDimension)s.Document.FindEntity(turned.Handle);
                words.TextRotation = 25.0 * Math.PI / 180.0;
                var lean = (DxfRotatedDimension)s.Document.FindEntity(slanted.Handle);
                lean.Oblique = 60.0 * Math.PI / 180.0;
                CadCommands.RedrawDimensions(s.Database, new List<DxfDimension> { words, lean });
            });

            handles = All<DxfDimension>(document.ModelSpace).Select(d => d.Handle).ToList();
            return document;
        }

        private static GeoTransform3 Across(
            CadCommandSession session,
            double x1 = -300,
            double y1 = -100,
            double x2 = -300,
            double y2 = 100
        ) => CadEdits.MirrorAcross(P(x1, y1), P(x2, y2), session.Tolerance);

        /// <summary>MIRROR as it was: the picture of the original copied into the copy's block and moved with it, then the copy put right and its picture drawn anew.</summary>
        private static void MirrorAsItWas(
            CadDocument document,
            IReadOnlyList<string> handles,
            double x1 = -300,
            double y1 = -100,
            double x2 = -300,
            double y2 = 100
        )
        {
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            GeoTransform3 mirror = Across(session, x1, y1, x2, y2);
            Func<DxfEntity, CadCommands.ReadableMirror> readable = CadCommands.MirrorReadable(session, mirror);

            document.ApplyEdit("mirror as it was", null, s =>
            {
                foreach (string handle in handles)
                {
                    var original = (DxfDimension)s.Document.FindEntity(handle);
                    CadCommands.ReadableMirror kept = readable(original);
                    var copy = (DxfDimension)original.Clone();
                    CadOwnerTag.Remove(copy);
                    s.Append(s.Document.FindSpace(handle), copy);
                    CadCommands.CopyPicture(s.Database, copy, original.DimBlock);
                    copy.TransformBy(kept.Transform);
                    CadCommands.CopyBreaks(s.Document, original, copy, kept.Transform);
                    kept.Finish(copy);
                }
            });
        }

        private static List<string> MirrorNow(
            CadDocument document,
            IReadOnlyList<string> handles,
            double x1 = -300,
            double y1 = -100,
            double x2 = -300,
            double y2 = 100
        )
        {
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(session, Mirror, handles.ToArray(), Enter, P(x1, y1), P(x2, y2), "N");
            Assert.False(session.IsRunning);
            return handles.ToList();
        }

        private static string Number(double value) =>
            Math.Round(value, 5).ToString("0.#####", CultureInfo.InvariantCulture);

        /// <summary>What a dimension draws, entity by entity in a fixed order: kind, layer, box and words.</summary>
        internal static List<string> Picture(DxfDimension dimension) => PictureOf(dimension.DimBlock);

        private static List<string> PictureOf(DxfBlockTableRecord block) =>
            block
                .Where(e => !e.IsErased)
                .Select(e =>
                {
                    GeoAabb3 box = e.GeometricExtents;
                    string words = e is DxfMText m ? m.Contents + "@" + Number(m.Rotation) : string.Empty;
                    return string.Join(
                        "|",
                        e.GetType().Name,
                        e.Layer,
                        Number(box.Min.X),
                        Number(box.Min.Y),
                        Number(box.Max.X),
                        Number(box.Max.Y),
                        words
                    );
                })
                .OrderBy(t => t, StringComparer.Ordinal)
                .ToList();

        private static string Describe(DxfDimension dimension) =>
            string.Join(
                "|",
                dimension.GetType().Name,
                Number(dimension.Normal.X),
                Number(dimension.Normal.Y),
                Number(dimension.Normal.Z),
                Number(dimension.TextPosition.X),
                Number(dimension.TextPosition.Y),
                Number(dimension.TextRotation),
                Number(dimension.HorizontalRotation),
                dimension.DimBlock != null && dimension.DimBlock.IsAnonymous
            );

        internal static long Handles(CadDocument document) => Convert.ToInt64(document.Database.Handseed, 16);

        private static void AssertSame(CadDocument now, CadDocument was, int count)
        {
            List<DxfDimension> copiedNow = All<DxfDimension>(now.ModelSpace).Skip(count).ToList();
            List<DxfDimension> copiedThen = All<DxfDimension>(was.ModelSpace).Skip(count).ToList();

            Assert.Equal(count, copiedNow.Count);
            Assert.Equal(count, copiedThen.Count);

            for (int i = 0; i < count; i++)
            {
                Assert.Equal(Describe(copiedThen[i]), Describe(copiedNow[i]));
                Assert.Equal(Picture(copiedThen[i]), Picture(copiedNow[i]));
                Assert.Equal(copiedThen[i].DimBlock.Name, copiedNow[i].DimBlock.Name);
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void MirrorOfEveryKindOfDimension_DrawsTheSamePictureAsCopyingItAndDrawingItAnew(bool mirrtext)
        {
            CadDocument now = Drawing(out List<string> handles);
            CadDocument was = Drawing(out _);
            now.Database.Mirrtext = mirrtext;
            was.Database.Mirrtext = mirrtext;

            MirrorNow(now, handles);
            MirrorAsItWas(was, handles);

            AssertSame(now, was, handles.Count);
            Assert.NotEmpty(Picture(All<DxfDimension>(now.ModelSpace).Last()));
        }

        private static CadDocument Annotative(out List<string> handles)
        {
            CadDocument document = AnnotativeDimensionTests.Scaled();
            DxfDimension original = AnnotativeDimensionTests.Linear(document);
            Run(Session(document), "-OBJECTSCALE", new[] { original.Handle }, Enter, "A", "1:100", Enter);
            handles = new List<string> { original.Handle };
            return document;
        }

        [Fact]
        public void MirrorOfAnAnnotativeDimension_GivesTheCopyAPictureForEachScale_AsItWas()
        {
            CadDocument now = Annotative(out List<string> handles);
            CadDocument was = Annotative(out _);

            HashSet<string> names = Pictures(now);
            MirrorNow(now, handles);
            MirrorAsItWas(was, handles);

            DxfDimension copyNow = All<DxfDimension>(now.ModelSpace).Last();
            DxfDimension copyThen = All<DxfDimension>(was.ModelSpace).Last();
            Assert.Equal(2, copyNow.GetContexts().Count());
            Assert.Equal(Picture(copyThen), Picture(copyNow));
            Assert.Equal(copyThen.DimBlock.Name, copyNow.DimBlock.Name);
            Assert.Equal(Made(was, names), Made(now, names));
            Assert.Equal(2, Made(now, names).Count);
        }

        private static HashSet<string> Pictures(CadDocument document) =>
            new HashSet<string>(
                document
                    .Database.BlockTable.Select(b => b.Name)
                    .Where(n => n.StartsWith("*D", StringComparison.Ordinal))
            );

        /// <summary>The pictures made since, by the number of their name: each name and what the block draws.</summary>
        private static List<string> Made(CadDocument document, HashSet<string> before) =>
            document
                .Database.BlockTable.Where(b =>
                    b.Name.StartsWith("*D", StringComparison.Ordinal) && !before.Contains(b.Name)
                )
                .OrderBy(b => int.Parse(b.Name.Substring(2), CultureInfo.InvariantCulture))
                .Select(b => b.Name + ":" + string.Join(";", PictureOf(b)))
                .ToList();

        /// <summary>
        /// The picture a copy of a dimension no command draws is left with is what the copy and the move by the dimension's own
        /// <c>TransformBy</c> gave it, across an upright line and a slanted one, with MIRRTEXT 0 and 1.
        /// </summary>
        [Theory]
        [InlineData(false, -300, -100, -300, 100)]
        [InlineData(true, -300, -100, -300, 100)]
        [InlineData(false, -300, 200, 100, 340)]
        [InlineData(true, -300, 200, 100, 340)]
        public void MirrorOfADimensionNoCommandDraws_LeavesTheCopyWithTheMovedPictureOfItsOriginal(
            bool mirrtext,
            double x1,
            double y1,
            double x2,
            double y2
        )
        {
            CadDocument now = Drawing(out List<string> handles);
            CadDocument was = Drawing(out _);
            now.Database.Mirrtext = mirrtext;
            was.Database.Mirrtext = mirrtext;

            MirrorNow(now, handles, x1, y1, x2, y2);
            MirrorAsItWas(was, handles, x1, y1, x2, y2);

            DxfDimension drawnByLibrary = All<DxfDimension>(now.ModelSpace).Skip(handles.Count).First();
            Assert.IsType<DxfLineAngularDimension2>(drawnByLibrary);
            Assert.Single(Picture(drawnByLibrary));
            Assert.Equal(
                Picture(All<DxfDimension>(was.ModelSpace).Skip(handles.Count).First()),
                Picture(drawnByLibrary)
            );

            // Moved with the copy: not where the original's is.
            Assert.NotEqual(Picture((DxfDimension)now.FindEntity(handles[0])), Picture(drawnByLibrary));
        }

        [Fact]
        public void MirrorOfDimensions_CopiesNoEntityOfThePictureOfAnOriginalForNothing()
        {
            CadDocument now = Drawing(out List<string> handles);
            CadDocument was = Drawing(out _);
            long nowBefore = Handles(now);
            long wasBefore = Handles(was);

            MirrorNow(now, handles);
            MirrorAsItWas(was, handles);

            long grewNow = Handles(now) - nowBefore;
            long grewThen = Handles(was) - wasBefore;
            int copied = handles
                .Skip(1)
                .Select(h => (DxfDimension)now.FindEntity(h))
                .Sum(d => d.DimBlock.Count(e => !e.IsErased));

            // Each entity of an original's picture that was copied and erased took a handle: the ones of the dimensions drawn anew.
            Assert.True(grewNow < grewThen, "now " + grewNow + ", then " + grewThen);
            Assert.Equal(copied, grewThen - grewNow);
        }

        [Fact]
        public void MirrorOfDimensions_LeavesThePicturesOfTheOriginalsWhereTheyAre()
        {
            CadDocument now = Drawing(out List<string> handles);
            List<List<string>> before = handles.Select(h => Picture((DxfDimension)now.FindEntity(h))).ToList();

            MirrorNow(now, handles);

            for (int i = 0; i < handles.Count; i++)
            {
                Assert.Equal(before[i], Picture((DxfDimension)now.FindEntity(handles[i])));
            }
        }

        [Fact]
        public void MirrorOfDimensions_UndoneAndDoneAgain_LeavesTheBlocksAndPicturesAsTheyWere()
        {
            CadDocument document = Drawing(out List<string> handles);
            int blocks = document.Database.BlockTable.Count();

            MirrorNow(document, handles);
            List<List<string>> pictures = All<DxfDimension>(document.ModelSpace)
                .Skip(handles.Count)
                .Select(Picture)
                .ToList();
            int blocksAfter = document.Database.BlockTable.Count();

            Assert.True(document.Undo());
            Assert.Equal(blocks, document.Database.BlockTable.Count());
            Assert.Equal(handles.Count, All<DxfDimension>(document.ModelSpace).Count);

            Assert.True(document.Redo());
            Assert.Equal(blocksAfter, document.Database.BlockTable.Count());
            Assert.Equal(pictures, All<DxfDimension>(document.ModelSpace).Skip(handles.Count).Select(Picture).ToList());
        }
    }
}

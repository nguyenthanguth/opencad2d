using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using GeometryHelper.UnitTest;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A change to a great many dimensions at once asks, for each of them, whether another dimension draws with the same
    /// picture block (a copy that was not given a block of its own does). The answer came from a walk of every entity of the
    /// drawing for each dimension, so that 100 dimensions in a drawing of 309 000 objects took 12.8 s to give a new arrow size
    /// and 1 000 took 107.7 s (1.8 to 2.3 s and 4.5 s now). The answer is now counted once for the whole change, and kept right as dimensions are given
    /// pictures of their own, so that the pictures come out as they did: here the same, picture by picture, with the time
    /// of 300 dimensions in a drawing of 300 000 lines.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public class SharedPictureSpeedTests
    {
        /// <summary>
        /// A drawing of <paramref name="dimensions"/> dimensions in model space, in groups of four: the first draws with a picture
        /// of its own, the second with one of its own and the third and the fourth with that same one (copies that were not given
        /// their own); and <paramref name="lines"/> lines beside them.
        /// </summary>
        private static CadDocument Plan(int dimensions, int lines, out List<string> handles)
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(session, "DLI", P(0, 0), P(100, 0), P(50, -30));
            DxfRotatedDimension first = Assert.Single(All<DxfRotatedDimension>(document.ModelSpace));
            DxfDatabase database = document.Database;
            var made = new List<DxfRotatedDimension>();

            document.ApplyEdit("plan", null, s =>
            {
                for (int i = 0; i < dimensions; i++)
                {
                    // The first two of a group are drawn on blocks of their own, the next two share the second's.
                    var next = (DxfRotatedDimension)first.Clone();
                    next.TransformBy(GeoTransform3.Translation(new GeoVector3(0, 60.0 * (i + 1), 0)));

                    if (i % 4 < 2)
                    {
                        CadCommands.CopyPicture(database, next, first.DimBlock);
                    }
                    else
                    {
                        next.DimBlock = made[made.Count - 1].DimBlock;
                    }

                    s.Append(document.ModelSpace, next);
                    made.Add(next);
                }

                for (int i = 0; i < lines; i++)
                {
                    double x = 1000 + (i % 200) * 10.0;
                    double y = (i / 200) * 10.0;
                    s.Append(
                        document.ModelSpace,
                        new DxfLine(new GeoPoint3(x, y, 0), new GeoPoint3(x + 8.0, y + 3.0, 0))
                    );
                }
            });

            handles = made.Select(d => d.Handle).ToList();
            return document;
        }

        private static DxfRotatedDimension Dimension(CadDocument document, string handle) =>
            Entity<DxfRotatedDimension>(document, handle);

        private static string Block(CadDocument document, string handle) => Dimension(document, handle).DimBlock.Name;

        private static string Picture(DxfDimension dimension) =>
            string.Join(
                ";",
                dimension
                    .DimBlock.Where(e => !e.IsErased)
                    .OfType<DxfLine>()
                    .Select(l =>
                        string.Join(
                            ",",
                            new[] { l.StartPoint.X, l.StartPoint.Y, l.EndPoint.X, l.EndPoint.Y }.Select(v =>
                                v.ToString("R", System.Globalization.CultureInfo.InvariantCulture)
                            )
                        )
                    )
                    .OrderBy(t => t, StringComparer.Ordinal)
            );

        private static int AnonymousBlocks(CadDocument document) =>
            document.Database.BlockTable.Count(b => b.Name.StartsWith("*D", StringComparison.OrdinalIgnoreCase));

        [Fact]
        public void ThePlan_HasThreeDimensionsOnOnePicture_PerGroupOfFour()
        {
            CadDocument document = Plan(8, 0, out List<string> handles);

            Assert.NotEqual(Block(document, handles[0]), Block(document, handles[1]));
            Assert.Equal(Block(document, handles[1]), Block(document, handles[2]));
            Assert.Equal(Block(document, handles[2]), Block(document, handles[3]));
            Assert.NotEqual(Block(document, handles[3]), Block(document, handles[4]));
            Assert.Equal(4, handles.Select(h => Block(document, h)).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void ANewArrowSizeForThreeHundredDimensions_TakesLessThanOneSecond()
        {
            TimeSpan best = SpeedGuard.AssertWithin(
                1.0,
                () =>
                {
                    CadDocument document = Plan(300, 300000, out List<string> handles);
                    return (document, handles);
                },
                state =>
                    Assert.True(CadPropertyEditor.Set(state.document, state.handles, "Arrow size", "3.5").Succeeded),
                attempts: 3
            );

            Assert.True(best < TimeSpan.FromSeconds(1.0));
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void DimeditRotateOfThreeHundredDimensions_TakesLessThanOneAndAHalfSeconds()
        {
            SpeedGuard.AssertWithin(
                1.5,
                () =>
                {
                    CadDocument document = Plan(300, 300000, out List<string> handles);
                    CadCommandSession session = Session(document);
                    session.Tolerance = Tolerance.Default;
                    return (session, handles);
                },
                state => Run(state.session, "DIMEDIT", "R", "30", state.handles.ToArray(), Enter),
                attempts: 3
            );
        }

        [Fact]
        public void ANewArrowSize_IsWrittenToEveryDimension_AndDrawsAgainOnlyThePicturesNoOtherDimensionUses()
        {
            CadDocument document = Plan(8, 100, out List<string> handles);
            var before = handles
                .Select(h => Picture(Dimension(document, h).DimBlock == null ? null : Dimension(document, h)))
                .ToList();
            var blocks = handles.Select(h => Block(document, h)).ToList();
            int anonymous = AnonymousBlocks(document);

            Assert.True(CadPropertyEditor.Set(document, handles, "Arrow size", "7").Succeeded);

            for (int i = 0; i < handles.Count; i++)
            {
                DxfRotatedDimension dimension = Dimension(document, handles[i]);
                Assert.Equal(blocks[i], dimension.DimBlock.Name);
                Assert.Equal(7.0, dimension.Dimasz, 9);

                // The two that share a picture are left for AutoCAD to draw anew; the others show the new arrows.
                bool shared = i % 4 != 0;
                Assert.Equal(shared, Picture(dimension) == before[i]);
            }

            Assert.Equal(anonymous, AnonymousBlocks(document));
        }

        [Fact]
        public void DimeditRotate_GivesAPictureOfTheirOwnToAllButTheLastOfThoseThatShareOne()
        {
            // Each is looked at in turn, and what the one before it was given decides: the first of the two is given a copy,
            // and the second then draws with the picture alone and keeps it.
            CadDocument document = Plan(8, 100, out List<string> handles);
            var blocks = handles.Select(h => Block(document, h)).ToList();
            int anonymous = AnonymousBlocks(document);

            Run(Session(document), "DIMEDIT", "R", "30", handles.ToArray(), Enter);

            for (int i = 0; i < handles.Count; i++)
            {
                bool first = i % 4 != 3 && i % 4 != 0;
                Assert.Equal(
                    !first,
                    string.Equals(blocks[i], Block(document, handles[i]), StringComparison.OrdinalIgnoreCase)
                );
            }

            Assert.Equal(anonymous + 4, AnonymousBlocks(document));
            Assert.Equal(
                handles.Count,
                handles.Select(h => Block(document, h)).Distinct(StringComparer.OrdinalIgnoreCase).Count()
            );
        }

        [Fact]
        public void DimeditRotate_OfOneOfFiveThatShareAPicture_AmongThemOneOnASheetAndOneInABlock_GivesItACopy()
        {
            CadDocument document = Plan(4, 0, out List<string> handles);
            DxfRotatedDimension source = Dimension(document, handles[1]);
            CadSpace sheet = document.Spaces.First(s => !s.IsModel);
            var onSheet = (DxfRotatedDimension)source.Clone();
            onSheet.DimBlock = source.DimBlock;
            sheet.Block.AppendEntity(onSheet);
            var holder = new DxfBlockTableRecord { Name = "HOLDER" };
            document.Database.BlockTable.Add(holder);
            var inBlock = (DxfRotatedDimension)source.Clone();
            inBlock.DimBlock = source.DimBlock;
            holder.AppendEntity(inBlock);
            string shared = source.DimBlock.Name;

            // Five dimensions draw with the picture: three of the plan, one on a sheet and one in a block definition.
            Run(Session(document), "DIMEDIT", "R", "30", new[] { handles[1] }, Enter);
            Assert.NotEqual(shared, Block(document, handles[1]), StringComparer.OrdinalIgnoreCase);
            Assert.Equal(shared, onSheet.DimBlock.Name, StringComparer.OrdinalIgnoreCase);
            Assert.Equal(shared, inBlock.DimBlock.Name, StringComparer.OrdinalIgnoreCase);

            // Four are left on it, the two of the plan, the one on the sheet and the one in the block, so the next takes a copy too.
            Run(Session(document), "DIMEDIT", "R", "30", new[] { handles[2] }, Enter);
            Assert.NotEqual(shared, Block(document, handles[2]), StringComparer.OrdinalIgnoreCase);
        }

        [Fact]
        public void DimeditRotate_OfADimensionWhoseOnlyOtherUserOfThePictureIsOneOnASheet_GivesItACopy()
        {
            CadDocument document = Plan(4, 0, out List<string> handles);
            DxfRotatedDimension alone = Dimension(document, handles[0]);
            string picture = alone.DimBlock.Name;
            CadSpace sheet = document.Spaces.First(s => !s.IsModel);
            var onSheet = (DxfRotatedDimension)alone.Clone();
            onSheet.DimBlock = alone.DimBlock;
            sheet.Block.AppendEntity(onSheet);

            // No other dimension of model space draws with it: the one on the sheet is the only one that does.
            Run(Session(document), "DIMEDIT", "R", "30", new[] { handles[0] }, Enter);

            Assert.NotEqual(picture, Block(document, handles[0]), StringComparer.OrdinalIgnoreCase);
            Assert.Equal(picture, onSheet.DimBlock.Name, StringComparer.OrdinalIgnoreCase);
        }

        [Fact]
        public void DimeditRotate_OfADimensionWhoseOnlyOtherUserOfThePictureIsOneInABlockDefinition_GivesItACopy()
        {
            CadDocument document = Plan(4, 0, out List<string> handles);
            DxfRotatedDimension alone = Dimension(document, handles[0]);
            string picture = alone.DimBlock.Name;
            var holder = new DxfBlockTableRecord { Name = "HOLDER" };
            document.Database.BlockTable.Add(holder);
            var inBlock = (DxfRotatedDimension)alone.Clone();
            inBlock.DimBlock = alone.DimBlock;
            holder.AppendEntity(inBlock);

            // The one in HOLDER is the only other dimension that draws with it.
            Run(Session(document), "DIMEDIT", "R", "30", new[] { handles[0] }, Enter);

            Assert.NotEqual(picture, Block(document, handles[0]), StringComparer.OrdinalIgnoreCase);
            Assert.Equal(picture, inBlock.DimBlock.Name, StringComparer.OrdinalIgnoreCase);
        }

        [Fact]
        public void MatchProperties_OfADimensionStyle_RedrawsOnlyThePicturesNoOtherDimensionUses()
        {
            CadDocument document = Plan(8, 100, out List<string> handles);
            Dimension(document, handles[0]).Dimasz = 9.0;
            var before = handles.Select(h => Picture(Dimension(document, h))).ToList();
            var blocks = handles.Select(h => Block(document, h)).ToList();

            Run(Session(document), "MATCHPROP", new[] { handles[0] }, handles.Skip(1).ToArray(), Enter);

            for (int i = 1; i < handles.Count; i++)
            {
                DxfRotatedDimension dimension = Dimension(document, handles[i]);
                Assert.Equal(blocks[i], dimension.DimBlock.Name);
                Assert.Equal(9.0, dimension.Dimasz, 9);
                bool shared = i % 4 != 0;
                Assert.Equal(shared, Picture(dimension) == before[i]);
            }
        }

        /// <summary>
        /// <paramref name="count"/> lines, each with a dimension tied to its two ends by DIMLINEAR, and <paramref name="filler"/>
        /// lines far to the right of them; the handles of the lines and of the dimensions, in the order they were made.
        /// </summary>
        private static CadDocument TiedPlan(int count, int filler, out List<string> lines, out List<string> dimensions)
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            lines = new List<string>();
            dimensions = new List<string>();

            for (int i = 0; i < count; i++)
            {
                double y = 60.0 * i;
                Run(session, "LINE", P(0, y), P(100, y), Enter);
                lines.Add(All<DxfLine>(document.ModelSpace).Last().Handle);
                Run(session, "DIMLINEAR", Enter, new[] { lines[i] }, P(50, y - 30));
                dimensions.Add(All<DxfRotatedDimension>(document.ModelSpace).Last().Handle);
            }

            document.ApplyEdit("far", null, s =>
            {
                for (int i = 0; i < filler; i++)
                {
                    double x = 1000 + (i % 200) * 10.0;
                    double y = (i / 200) * 10.0;
                    s.Append(
                        document.ModelSpace,
                        new DxfLine(new GeoPoint3(x, y, 0), new GeoPoint3(x + 8.0, y + 3.0, 0))
                    );
                }
            });
            return document;
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void AMoveOfTwoHundredLinesWithTheirDimensions_TakesLessThanOneSecond()
        {
            SpeedGuard.AssertWithin(
                1.0,
                () =>
                {
                    CadDocument document = TiedPlan(200, 300000, out List<string> lines, out _);
                    CadCommandSession session = Session(document);
                    session.Tolerance = Tolerance.Default;
                    return (session, lines);
                },
                state => Run(state.session, "MOVE", state.lines.ToArray(), Enter, P(0, 0), P(10, 5)),
                attempts: 3
            );
        }

        [Fact]
        public void AMoveOfLines_GivesTheDimensionsTiedToThemPicturesOfTheirOwn_AllButTheLastOfThoseThatShareOne()
        {
            CadDocument document = TiedPlan(6, 100, out List<string> lines, out List<string> dimensions);

            // The first three dimensions draw with the picture of the first, the fourth has its own, the last two share another.
            DxfRotatedDimension[] all = dimensions.Select(h => Dimension(document, h)).ToArray();
            all[1].DimBlock = all[0].DimBlock;
            all[2].DimBlock = all[0].DimBlock;
            all[5].DimBlock = all[4].DimBlock;
            string shared = all[0].DimBlock.Name;
            string pair = all[4].DimBlock.Name;
            string alone = all[3].DimBlock.Name;
            int anonymous = AnonymousBlocks(document);

            Run(Session(document), "MOVE", lines.ToArray(), Enter, P(0, 0), P(10, 5));

            Assert.Equal(anonymous + 3, AnonymousBlocks(document));
            Assert.Equal(alone, all[3].DimBlock.Name);

            // Followed in turn, each is given a copy while another still draws with its picture, so one of each group keeps it.
            Assert.Equal(
                1,
                all.Take(3).Count(d => string.Equals(d.DimBlock.Name, shared, StringComparison.OrdinalIgnoreCase))
            );
            Assert.Equal(
                1,
                all.Skip(4).Count(d => string.Equals(d.DimBlock.Name, pair, StringComparison.OrdinalIgnoreCase))
            );
            Assert.Equal(6, all.Select(d => d.DimBlock.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        }
    }
}

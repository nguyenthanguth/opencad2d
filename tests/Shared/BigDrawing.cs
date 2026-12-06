using System;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// The size and shape of a drawing <see cref="BigDrawing.Make"/> builds. Every number counts something the real drawings
    /// of the maintainer are big in: entities in model space, blocks and what they hold, how deep blocks nest, and the layers
    /// and layouts that share the entities.
    /// </summary>
    internal sealed class BigDrawingSpec
    {
        /// <summary>
        /// Gets a drawing for tests that compare two backends: 200 entities in model space, 50 blocks of 20 entities each, nested
        /// one deep, 20 inserts in model space, 5 layers and 1 layout.
        /// </summary>
        public static BigDrawingSpec Small =>
            new BigDrawingSpec
            {
                ModelEntities = 200,
                Blocks = 50,
                EntitiesPerBlock = 20,
                NestingDepth = 1,
                InsertsInModel = 20,
                Layers = 5,
                Layouts = 1,
            };

        /// <summary>
        /// Gets a drawing for tests that a message stays small: 2 000 entities in model space, 2 000 blocks of 50 entities each
        /// (100 000 in blocks), nested 3 deep, 200 inserts in model space, 20 layers and 2 layouts.
        /// </summary>
        public static BigDrawingSpec Medium =>
            new BigDrawingSpec
            {
                ModelEntities = 2000,
                Blocks = 2000,
                EntitiesPerBlock = 50,
                NestingDepth = 3,
                InsertsInModel = 200,
                Layers = 20,
                Layouts = 2,
            };

        /// <summary>Gets or sets the entities in model space that are not inserts: lines, circles, texts, mtexts, dimensions and hatches in turn.</summary>
        public int ModelEntities { get; set; }

        /// <summary>Gets or sets the blocks, named <c>B0000</c>, <c>B0001</c> and on.</summary>
        public int Blocks { get; set; }

        /// <summary>Gets or sets the lines and circles each block draws, in turn, not counting the insert of a block that nests.</summary>
        public int EntitiesPerBlock { get; set; }

        /// <summary>
        /// Gets or sets how many blocks deep one nests: block i inserts block i + 1 for as long as a chain of this many inserts is
        /// not complete, so with 3 the blocks go in chains of four, the first inserting the second, the second the third, the third
        /// the fourth, and the fourth nothing. 0 nests none.
        /// </summary>
        public int NestingDepth { get; set; }

        /// <summary>Gets or sets the inserts in model space, each of one block in turn (insert k places block k modulo the number of blocks).</summary>
        public int InsertsInModel { get; set; }

        /// <summary>Gets or sets the layers, <c>L000</c>, <c>L001</c> and on, that the entities of model space and the inserts go on in turn; 0 leaves everything on layer 0.</summary>
        public int Layers { get; set; }

        /// <summary>Gets or sets the layouts added, <c>Sheet1</c>, <c>Sheet2</c> and on, each an ISO A3 sheet landscape with one viewport on model space; the <c>Layout1</c> every new drawing has stays beside them, empty.</summary>
        public int Layouts { get; set; }

        /// <summary>Gets or sets the seed of the small shifts that move each entity off its grid place; 0 leaves all of them on the grid.</summary>
        public int Seed { get; set; }
    }

    /// <summary>
    /// Builds, in code, a drawing as large as a spec asks, the same one every time: nothing here is random, a position comes from
    /// the entity's index (and from the seed, through a fixed formula, not <see cref="Random"/>), so that two calls give the same
    /// DXF text byte for byte. The drawing is for correctness and for the size of messages, not for speed: speed is measured on a
    /// real drawing.
    /// </summary>
    internal static class BigDrawing
    {
        /// <summary>The width of a cell of the grid model space is laid out on, and its height, in millimetres.</summary>
        private const double Cell = 100.0;

        /// <summary>The cells in a row of model space.</summary>
        private const int Columns = 100;

        /// <summary>
        /// Builds the drawing. Model space holds the entities on a grid of 100 by 100 mm cells, 100 to a row, row after row from
        /// the origin upward, and below it, from y = -300, the inserts of blocks, 50 to a row at 200 mm. A block holds its lines
        /// and circles within a box 100 mm across at its origin. Every layout is an ISO A3 sheet, landscape, with a viewport 380
        /// by 257 mm at the middle of model space at 1:200.
        /// </summary>
        /// <param name="spec">What to build.</param>
        /// <returns>The drawing, version AC1027.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the spec is null.</exception>
        /// <exception cref="ArgumentOutOfRangeException">Thrown when a count is negative, or there are inserts but no block.</exception>
        public static DxfDatabase Make(BigDrawingSpec spec)
        {
            if (spec == null)
            {
                throw new ArgumentNullException(nameof(spec));
            }

            if (
                spec.ModelEntities < 0
                || spec.Blocks < 0
                || spec.EntitiesPerBlock < 0
                || spec.NestingDepth < 0
                || spec.InsertsInModel < 0
                || spec.Layers < 0
                || spec.Layouts < 0
            )
            {
                throw new ArgumentOutOfRangeException(nameof(spec), "A count of the drawing is not below nought.");
            }

            if (spec.InsertsInModel > 0 && spec.Blocks == 0)
            {
                throw new ArgumentOutOfRangeException(nameof(spec), "Inserts need blocks to place.");
            }

            var database = new DxfDatabase("AC1027");

            // The layouts first, while the drawing is empty: each is a step of the editing code, which keeps the drawing it has.
            CadDocument document = CadDocument.From(database);
            int columns = Math.Max(1, Math.Min(Columns, spec.ModelEntities));
            int rows = Math.Max(1, (spec.ModelEntities + Columns - 1) / Columns);
            var middle = new[] { columns * Cell / 2, rows * Cell / 2 };

            for (int i = 1; i <= spec.Layouts; i++)
            {
                string name = "Sheet" + i;
                CadLayouts.Add(document, name, "ISO_A3", true);
                CadLayouts.AddViewport(document, name, new[] { 20.0, 20.0, 400.0, 277.0 }, "1:200", middle, null);
            }

            database = document.Database;

            for (int i = 0; i < spec.Layers; i++)
            {
                database.LayerTable.Add(new DxfLayerTableRecord { Name = LayerName(i), ColorIndex = 1 + i % 7 });
            }

            var blocks = new DxfBlockTableRecord[spec.Blocks];

            // Last first: a block that nests the next is made after the one it inserts.
            for (int i = spec.Blocks - 1; i >= 0; i--)
            {
                blocks[i] = MakeBlock(database, spec, i, i + 1 < spec.Blocks ? blocks[i + 1] : null);
            }

            for (int i = 0; i < spec.ModelEntities; i++)
            {
                double x = i % Columns * Cell + Shift(spec.Seed, i, 0);
                double y = i / Columns * Cell + Shift(spec.Seed, i, 1);
                DxfEntity entity = MakeEntity(database, i, x, y);
                entity.Layer = LayerOf(spec, i);
                database.ModelSpace.AppendEntity(entity);
            }

            for (int k = 0; k < spec.InsertsInModel; k++)
            {
                double x = k % 50 * 200.0 + Shift(spec.Seed, k, 2);
                double y = -300.0 - k / 50 * 200.0 + Shift(spec.Seed, k, 3);
                var insert = new DxfBlockReference(new GeoPoint3(x, y, 0), blocks[k % spec.Blocks])
                {
                    Layer = LayerOf(spec, k),
                };
                database.ModelSpace.AppendEntity(insert);
            }

            return database;
        }

        /// <summary>The name of the layer with an index: <c>L000</c> for the first.</summary>
        /// <param name="index">The index from 0.</param>
        /// <returns>The name.</returns>
        public static string LayerName(int index) =>
            "L" + index.ToString("D3", System.Globalization.CultureInfo.InvariantCulture);

        /// <summary>The name of the block with an index: <c>B0000</c> for the first.</summary>
        /// <param name="index">The index from 0.</param>
        /// <returns>The name.</returns>
        public static string BlockName(int index) =>
            "B" + index.ToString("D4", System.Globalization.CultureInfo.InvariantCulture);

        private static string LayerOf(BigDrawingSpec spec, int index) =>
            spec.Layers == 0 ? "0" : LayerName(index % spec.Layers);

        private static DxfBlockTableRecord MakeBlock(
            DxfDatabase database,
            BigDrawingSpec spec,
            int index,
            DxfBlockTableRecord next
        )
        {
            var block = new DxfBlockTableRecord { Name = BlockName(index) };
            database.BlockTable.Add(block);

            for (int e = 0; e < spec.EntitiesPerBlock; e++)
            {
                double x = e % 10 * 10.0 + Shift(spec.Seed, index * 1000 + e, 4) / 10;
                double y = e / 10 % 10 * 10.0 + Shift(spec.Seed, index * 1000 + e, 5) / 10;

                if (e % 2 == 0)
                {
                    block.AppendEntity(new DxfLine(new GeoPoint3(x, y, 0), new GeoPoint3(x + 8, y + 4, 0)));
                }
                else
                {
                    block.AppendEntity(new DxfCircle(new GeoPoint3(x + 4, y + 4, 0), GeoVector3.ZAxis, 3.0));
                }
            }

            if (next != null && spec.NestingDepth > 0 && index % (spec.NestingDepth + 1) < spec.NestingDepth)
            {
                block.AppendEntity(new DxfBlockReference(new GeoPoint3(100, 0, 0), next));
            }

            return block;
        }

        /// <summary>One entity of model space: its kind follows its index, line, circle, text, mtext, dimension, hatch, and again.</summary>
        private static DxfEntity MakeEntity(DxfDatabase database, int index, double x, double y)
        {
            switch (index % 6)
            {
                case 0:
                    return new DxfLine(new GeoPoint3(x, y, 0), new GeoPoint3(x + 40, y + 10, 0));
                case 1:
                    return new DxfCircle(new GeoPoint3(x + 20, y + 20, 0), GeoVector3.ZAxis, 10.0);
                case 2:
                    return new DxfDBText
                    {
                        TextString = "T" + index,
                        Position = new GeoPoint3(x, y, 0),
                        Height = 5,
                    };
                case 3:
                    return new DxfMText
                    {
                        Contents = "M" + index + "\\PSecond line",
                        Location = new GeoPoint3(x, y, 0),
                        TextHeight = 3.5,
                        Width = 60,
                    };
                case 4:
                    var dimension = new DxfRotatedDimension(
                        0.0,
                        new GeoPoint3(x, y, 0),
                        new GeoPoint3(x + 40, y, 0),
                        new GeoPoint3(x + 40, y + 10, 0),
                        string.Empty,
                        database.DimStyleTable["Standard"]
                    );

                    // A dimension is drawn by an anonymous block of its own: the dimension line and the two extension lines.
                    var picture = new DxfBlockTableRecord { Name = "*D" };
                    database.BlockTable.Add(picture);
                    picture.AppendEntity(new DxfLine(new GeoPoint3(x, y + 10, 0), new GeoPoint3(x + 40, y + 10, 0)));
                    picture.AppendEntity(new DxfLine(new GeoPoint3(x, y, 0), new GeoPoint3(x, y + 12, 0)));
                    picture.AppendEntity(new DxfLine(new GeoPoint3(x + 40, y, 0), new GeoPoint3(x + 40, y + 12, 0)));
                    dimension.DimBlock = picture;
                    return dimension;
                default:
                    var hatch = new DxfHatch();
                    hatch.SetHatchPattern(DxfHatchPatternType.PreDefined, "ANSI31");
                    hatch.PatternScale = 1.0;

                    // ANSI31 at scale 1 placed as a hatch holds it: its one line at 45 degrees through the origin, the next
                    // one (-2.245, 2.245) away; without it the hatch has no lines and draws nothing.
                    hatch.SetPatternDefinitions(
                        new[] { new DxfPatternDefinition(Math.PI / 4.0, 0.0, 0.0, -2.245, 2.245, new double[0]) }
                    );
                    hatch.AppendLoop(
                        DxfHatchLoopTypes.External,
                        new[]
                        {
                            new GeoPoint2(x, y),
                            new GeoPoint2(x + 30, y),
                            new GeoPoint2(x + 30, y + 20),
                            new GeoPoint2(x, y + 20),
                        },
                        null
                    );
                    return hatch;
            }
        }

        /// <summary>
        /// A shift of 0 to 9.99 mm in hundredths for an entity, from the seed, the entity's index and which of its coordinates it
        /// is, by a fixed mixing of the three (the same on every runtime); nought for seed 0.
        /// </summary>
        private static double Shift(int seed, int index, int axis)
        {
            if (seed == 0)
            {
                return 0.0;
            }
            unchecked
            {
                ulong h =
                    (ulong)(uint)seed * 0x9E3779B97F4A7C15UL + (ulong)(uint)index * 0xBF58476D1CE4E5B9UL + (ulong)axis;
                h ^= h >> 30;
                h *= 0xBF58476D1CE4E5B9UL;
                h ^= h >> 27;
                h *= 0x94D049BB133111EBUL;
                h ^= h >> 31;
                return h % 1000UL / 100.0;
            }
        }
    }
}

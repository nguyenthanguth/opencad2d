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
    /// An associative array of dimensions draws the picture of each dimension it takes into its block once. The copy of a
    /// dimension drawn anew while it shares its picture with its original was given a copy of that picture first, which the
    /// redraw erased: now it is given a block with nothing in it, and its picture is compared with the one made by copying the old picture first.
    /// </summary>
    public class ArrayDimensionPictureTests
    {
        private static DxfBlockTableRecord SourceOf(CadDocument document, DxfBlockReference array)
        {
            CadArrays.Record record = CadArrays.Find(document.Database, array);
            Assert.NotNull(record);
            return document.Database.BlockTable.Single(b => b.Handle == record.SourceBlockHandle);
        }

        [Fact]
        public void AnAssociativeArrayOfDimensions_DrawsEachPictureAsRedrawingTheCopyTheOldWayDid()
        {
            CadDocument now = MirrorDimensionPictureTests.Drawing(out List<string> all);
            CadDocument was = MirrorDimensionPictureTests.Drawing(out _);

            // The first is the one no command draws, which keeps the picture it shares.
            List<string> handles = all.Skip(1).ToList();
            var before = new HashSet<string>(
                now.Database.BlockTable.Select(b => b.Name).Where(n => n.StartsWith("*D", StringComparison.Ordinal))
            );
            List<List<string>> originals = handles
                .Select(h => MirrorDimensionPictureTests.Picture((DxfDimension)now.FindEntity(h)))
                .ToList();

            CadCommandSession session = Session(now);
            session.Tolerance = Tolerance.Default;
            Run(session, "ARRAYRECT", handles.ToArray(), Enter, "COL", "2", Enter, "R", "1", Enter, Enter, Enter);
            Assert.False(session.IsRunning);

            DxfBlockReference array = Assert.Single(All<DxfBlockReference>(now.ModelSpace));
            List<DxfDimension> inside = SourceOf(now, array).OfType<DxfDimension>().Where(d => !d.IsErased).ToList();
            Assert.Equal(handles.Count, inside.Count);

            // The old way: the copies in a block, each given a copy of the picture it shares with its original, then drawn anew.
            CadAssocArray made = CadArrays.ReadArray(now, CadArrays.Find(now.Database, array), out _);
            GeoPoint3 baseAt = array.Position;
            GeoTransform3 toSource =
                GeoTransform3.RotationZ(made.SourceTurn())
                * GeoTransform3.Translation(new GeoVector3(-baseAt.X, -baseAt.Y, -baseAt.Z));
            var reference = new List<DxfDimension>();

            was.ApplyEdit("the array as it was", null, s =>
            {
                var source = new DxfBlockTableRecord { Name = "*U" };
                s.Database.BlockTable.Add(source);
                var flat = new List<DxfDimension>();

                foreach (string handle in handles)
                {
                    DxfEntity copy = s.Document.FindEntity(handle).GetTransformedCopy(toSource);
                    CadOwnerTag.Remove(copy);
                    source.AppendEntity(copy);
                    reference.Add((DxfDimension)copy);

                    if (((DxfDimension)copy).Normal.IsEqualTo(new GeoVector3(0, 0, 1), Tolerance.Default))
                    {
                        flat.Add((DxfDimension)copy);
                    }
                }

                HashSet<string> shared = CadPropertyEditor.SharedPictures(s.Database);

                foreach (DxfDimension dimension in flat)
                {
                    CadCommands.OwnPicture(s.Database, dimension, shared);
                    CadCommands.Redraw(dimension);
                }
            });

            for (int i = 0; i < handles.Count; i++)
            {
                Assert.Equal(
                    MirrorDimensionPictureTests.Picture(reference[i]),
                    MirrorDimensionPictureTests.Picture(inside[i])
                );
                Assert.Equal(reference[i].DimBlock.Name, inside[i].DimBlock.Name);
            }

            // The pictures of the dimensions the array took are where they were, and each of its dimensions draws with a block of its own.
            Assert.Equal(
                inside.Count,
                inside.Select(d => d.DimBlock.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count()
            );
            Assert.DoesNotContain(inside, d => handles.Contains(d.Handle));
            Assert.All(inside, d => Assert.DoesNotContain(d.DimBlock.Name, before));
        }

        [Fact]
        public void ADimensionDrawnAnewWhileItSharesItsPicture_IsGivenABlockWithNoCopyOfTheOldPicture()
        {
            CadDocument document = MirrorDimensionPictureTests.Drawing(out List<string> handles);
            var original = (DxfDimension)document.FindEntity(handles[1]);
            DxfBlockTableRecord shared = original.DimBlock;
            List<string> picture = MirrorDimensionPictureTests.Picture(original);
            long growth = 0;
            long block = 0;
            DxfDimension copy = null;

            document.ApplyEdit("share", null, s =>
            {
                copy = (DxfDimension)original.Clone();
                s.Append(s.Document.ModelSpace, copy);
                copy.DimBlock = shared;
                long at = MirrorDimensionPictureTests.Handles(document);
                s.Database.BlockTable.Add(new DxfBlockTableRecord { Name = "*D" });
                block = MirrorDimensionPictureTests.Handles(document) - at;
                at = MirrorDimensionPictureTests.Handles(document);
                Assert.True(CadCommands.Redraw(copy, s.Database, CadPropertyEditor.SharedPictures(s.Database)));
                growth = MirrorDimensionPictureTests.Handles(document) - at;
            });

            // The block and the entities of the picture drawn: the old picture was not copied (and so no entity was made for nothing).
            Assert.NotEqual(shared.Name, copy.DimBlock.Name);
            Assert.Equal(picture, MirrorDimensionPictureTests.Picture(original));
            Assert.Equal(picture.Count, copy.DimBlock.Count(e => !e.IsErased));
            Assert.Equal(block + picture.Count, growth);
        }
    }
}

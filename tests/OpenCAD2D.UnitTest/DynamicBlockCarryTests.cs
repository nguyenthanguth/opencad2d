using System;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A dynamic block brought into another drawing as a table record (<see cref="CadTableRecords.Add"/>, which a commit of a
    /// remote client and of the Python <c>Drawing</c> writes its blocks with) stays dynamic: its parameters and actions, and the
    /// INSERTs placed afterwards, which are set as the block they were copied from.
    /// </summary>
    public class DynamicBlockCarryTests
    {
        private static readonly string[] None = Array.Empty<string>();

        private static DxfBlockReference Place(DxfDatabase database, string block, double x)
        {
            var insert = new DxfBlockReference(new GeoPoint3(x, 0, 0), database.BlockTable[block]);
            database.ModelSpace.AppendEntity(insert);
            return insert;
        }

        private static string Shape(CadDynamicBlockInfo info) =>
            string.Join(
                ";",
                info.Parameters.Select(p => p.Kind + ":" + string.Join(",", p.Labels))
                    .Concat(info.Actions.Select(a => a.Kind + ":" + a.Entities))
            );

        [Theory]
        [InlineData("DOOR")]
        [InlineData("SIGN")]
        [InlineData("NEEDLE")]
        [InlineData("PANEL")]
        public void ADynamicBlockCarriedAsATableRecord_IsStillDescribedWithItsParametersAndActions(string name)
        {
            DxfDatabase source =
                name == "DOOR" ? DynamicBlockDrawings.Door(out _)
                : name == "SIGN" ? DynamicBlockDrawings.Sign(out _)
                : name == "NEEDLE" ? DynamicBlockDrawings.Needle(out _)
                : DynamicBlockDrawings.Panel(out _);
            string expected = Shape(CadDynamicBlocks.Describe(CadDocument.From(source, "s.dxf"), name));
            var target = new DxfDatabase("AC1032");

            CadTableRecords.Add(target, source, None, None, new[] { name }, None);

            CadDynamicBlockInfo info = CadDynamicBlocks.Describe(CadDocument.From(target, "t.dxf"), name);
            Assert.NotNull(info);
            Assert.Equal(expected, Shape(info));
            Assert.Equal(
                4
                    - (
                        name == "NEEDLE" ? 3
                        : name == "SIGN" ? 1
                        : 0
                    ),
                target.BlockTable[name].Count(e => !e.IsErased)
            );
        }

        [Fact]
        public void AnInsertOfACarriedDoor_IsDynamicAndTakesAWidthToItsValueSet()
        {
            DxfDatabase source = DynamicBlockDrawings.Door(out _);
            var target = new DxfDatabase("AC1032");
            CadTableRecords.Add(target, source, None, None, new[] { "DOOR" }, None);
            DxfBlockReference insert = Place(target, "DOOR", 0);
            CadDocument document = CadDocument.From(target, "t.dxf");

            CadEditResult set = CadDynamicBlocks.SetProperty(document, new[] { insert.Handle }, "Width", "1130");

            Assert.True(set.Succeeded, set.Message);
            DxfBlockReference placed = document
                .Database.ModelSpace.OfType<DxfBlockReference>()
                .Single(e => !e.IsErased);
            Assert.StartsWith("*U", placed.Name, StringComparison.Ordinal);
            Assert.Equal(
                1100.0,
                (double)placed.DynamicBlockReferencePropertyCollection.Single(p => p.PropertyName == "Width").Value,
                6
            );
            Assert.True(CadDynamicBlocks.ResetBlock(document, new[] { placed.Handle }).Succeeded);
            Assert.Equal(
                900.0,
                (double)
                    document
                        .Database.ModelSpace.OfType<DxfBlockReference>()
                        .Single(e => !e.IsErased)
                        .DynamicBlockReferencePropertyCollection.Single(p => p.PropertyName == "Width")
                        .Value,
                6
            );
        }

        [Fact]
        public void ACarriedDoor_SurvivesBeingSavedAndOpenedAgain()
        {
            DxfDatabase source = DynamicBlockDrawings.Door(out _);
            var target = new DxfDatabase("AC1032");
            CadTableRecords.Add(target, source, None, None, new[] { "DOOR" }, None);
            DxfBlockReference insert = Place(target, "DOOR", 0);
            CadDocument document = CadDocument.From(target, "t.dxf");
            Assert.True(CadDynamicBlocks.SetProperty(document, new[] { insert.Handle }, "Width", "700").Succeeded);
            string folder = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                "opencad2d-carry-" + Guid.NewGuid().ToString("N")
            );
            System.IO.Directory.CreateDirectory(folder);
            CadDocument again;

            try
            {
                string path = System.IO.Path.Combine(folder, "carried.dwg");
                document.SaveAs(path);
                again = CadDocument.Open(path);
            }
            finally
            {
                System.IO.Directory.Delete(folder, true);
            }

            Assert.Equal("Linear parameter", CadDynamicBlocks.Describe(again, "DOOR").Parameters.Single().Kind);
            DxfBlockReference placed = again.Database.ModelSpace.OfType<DxfBlockReference>().Single(e => !e.IsErased);
            Assert.Equal(
                700.0,
                (double)placed.DynamicBlockReferencePropertyCollection.Single(p => p.PropertyName == "Width").Value,
                6
            );
        }

        [Fact]
        public void ADynamicBlockThatInsertsAPlainOne_ComesWithItBothCarriedByName()
        {
            DxfDatabase source = DynamicBlockDrawings.Door(out _);
            DxfBlockTableRecord bolt = PlainBlockDrawings.AddBlock(
                source,
                "BOLT",
                new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(5, 0, 0))
            );
            DxfBlockTableRecord door = source.BlockTable["DOOR"];
            door.AppendEntity(new DxfBlockReference(new GeoPoint3(100, 10, 0), bolt));
            string before = Shape(CadDynamicBlocks.Describe(door));
            var target = new DxfDatabase("AC1032");

            CadTableRecords.Add(target, source, None, None, new[] { "BOLT", "DOOR" }, None);

            Assert.Equal(before, Shape(CadDynamicBlocks.Describe(target.BlockTable["DOOR"])));
            Assert.Single(target.BlockTable["BOLT"], e => !e.IsErased);
            DxfBlockReference placed = Assert.Single(target.BlockTable["DOOR"].OfType<DxfBlockReference>(), e =>
                !e.IsErased
            );
            Assert.Equal("BOLT", placed.Name);
            Assert.Equal(5, target.BlockTable["DOOR"].Count(e => !e.IsErased));
        }

        [Fact]
        public void APlainBlockThatInsertsADynamicOne_ComesWithItsInsertDynamic_WhetherTheDynamicBlockIsNamedOrNot()
        {
            foreach (string[] names in new[] { new[] { "FRAME", "DOOR" }, new[] { "FRAME" } })
            {
                DxfDatabase source = DynamicBlockDrawings.Door(out _);
                DxfBlockTableRecord frame = PlainBlockDrawings.AddBlock(
                    source,
                    "FRAME",
                    new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(5, 0, 0))
                );
                frame.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 100, 0), source.BlockTable["DOOR"]));
                string expected = Shape(CadDynamicBlocks.Describe(source.BlockTable["DOOR"]));
                var target = new DxfDatabase("AC1032");

                CadTableRecords.Add(target, source, None, None, names, None);

                string label = string.Join(",", names);
                Assert.True(target.BlockTable.Has("DOOR"), label);
                Assert.Equal(expected, Shape(CadDynamicBlocks.Describe(target.BlockTable["DOOR"])));
                Assert.Single(target.BlockTable["FRAME"].OfType<DxfBlockReference>(), e => !e.IsErased);
                DxfBlockReference outer = Place(target, "FRAME", 0);
                DxfBlockReference inner = target
                    .BlockTable[outer.Name]
                    .OfType<DxfBlockReference>()
                    .Single(e => !e.IsErased);
                Assert.True(CadDynamicBlocks.IsDynamic(inner), label);
                DxfDynamicBlockReferenceProperty width = inner.DynamicBlockReferencePropertyCollection.Single(p =>
                    p.PropertyName == "Width"
                );
                width.Value = 1130.0;
                Assert.Equal(
                    1100.0,
                    (double)inner.DynamicBlockReferencePropertyCollection.Single(p => p.PropertyName == "Width").Value,
                    6
                );
            }
        }

        [Fact]
        public void ADynamicBlockThatInsertsAnotherDynamicOne_KeepsBothDynamic_NamedOrNot()
        {
            foreach (string[] names in new[] { new[] { "DOOR", "SIGN" }, new[] { "DOOR" } })
            {
                DxfDatabase source = DynamicBlockDrawings.Door(out _);
                DynamicBlockDrawings.Sign(out _, source);
                source
                    .BlockTable["DOOR"]
                    .AppendEntity(new DxfBlockReference(new GeoPoint3(0, 100, 0), source.BlockTable["SIGN"]));
                string door = Shape(CadDynamicBlocks.Describe(source.BlockTable["DOOR"]));
                string sign = Shape(CadDynamicBlocks.Describe(source.BlockTable["SIGN"]));
                var target = new DxfDatabase("AC1032");

                CadTableRecords.Add(target, source, None, None, names, None);

                string label = string.Join(",", names);
                Assert.Equal(door, Shape(CadDynamicBlocks.Describe(target.BlockTable["DOOR"])));
                Assert.True(target.BlockTable.Has("SIGN"), label);
                Assert.Equal(sign, Shape(CadDynamicBlocks.Describe(target.BlockTable["SIGN"])));
                DxfBlockReference inner = target
                    .BlockTable["DOOR"]
                    .OfType<DxfBlockReference>()
                    .Single(e => !e.IsErased);
                Assert.True(CadDynamicBlocks.IsDynamic(inner), label);
            }
        }

        // As AutoCAD 2021's INSERT: a drawing of R2000 to R2007 keeps the block dynamic.
        [Theory]
        [InlineData("AC1015")]
        [InlineData("AC1018")]
        [InlineData("AC1021")]
        public void ADynamicBlockCarriedIntoADrawingOfR2000ToR2007_StaysDynamic(string version)
        {
            DxfDatabase source = DynamicBlockDrawings.Door(out _);
            var target = new DxfDatabase(version);

            CadTableRecords.Add(target, source, None, None, new[] { "DOOR" }, None);

            Assert.NotNull(CadDynamicBlocks.Describe(CadDocument.From(target, "t.dxf"), "DOOR"));
            Assert.Equal(4, target.BlockTable["DOOR"].Count(e => !e.IsErased));
        }

        [Fact]
        public void ABlockTheTargetHasAlready_IsTheTargetsOwnAndLeftAlone()
        {
            DxfDatabase source = DynamicBlockDrawings.Door(out _);
            var target = new DxfDatabase("AC1032");
            PlainBlockDrawings.AddBlock(target, "DOOR", new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(5, 0, 0)));

            Assert.Throws<ArgumentException>(() =>
                CadTableRecords.Add(target, source, None, None, new[] { "DOOR" }, None)
            );
            Assert.Null(CadDynamicBlocks.Describe(CadDocument.From(target, "t.dxf"), "DOOR"));
        }
    }
}

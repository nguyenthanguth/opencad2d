using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    public class CadAttributeReorderTests
    {
        [Fact]
        public void A_reordered_attribute_definition_stays_the_one_a_dynamic_action_holds()
        {
            var database = new DxfDatabase("AC1032");
            var block = new DxfBlockTableRecord { Name = "DOOR", Origin = new GeoPoint3(0, 0, 0) };
            database.BlockTable.Add(block);
            block.AppendEntity(new DxfLine(new GeoPoint3(900, 0, 0), new GeoPoint3(900, 50, 0)));

            foreach ((string tag, int y) in new[] { ("A", 10), ("B", 30) })
            {
                block.AppendEntity(
                    new DxfAttributeDefinition(new GeoPoint3(900, y, 0), tag, tag, tag, null)
                    {
                        LockPositionInBlock = true,
                    }
                );
            }

            database.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 0, 0), block));
            DxfBlockLinearParameter width = block.AddLinearParameter(
                "Width",
                "",
                new GeoPoint3(0, 0, 0),
                new GeoPoint3(900, 0, 0),
                -90,
                null
            );
            block.AddStretchAction(width, new GeoPoint2(850, -10), new GeoPoint2(950, 60), block);
            CadDocument document = CadDocument.From(database, "door.dxf");

            string Definitions() =>
                string.Join(
                    " ",
                    document
                        .Database.BlockTable["DOOR"]
                        .OfType<DxfAttributeDefinition>()
                        .Select(d => d.Tag + "=" + d.Handle)
                );

            string before = Definitions();
            CadMake.Run(
                document,
                "edit_block",
                new CadMakeArgs().Set("block", "DOOR").Set("settings", "{\"attributeOrder\":[\"B\",\"A\"]}")
            );

            // The same two definitions in the other order: the action names them by their handles.
            Assert.Equal(string.Join(" ", Enumerable.Reverse(before.Split(' '))), Definitions());

            document.Undo();

            Assert.Equal(before, Definitions());
        }

        [Theory]
        [InlineData("line")]
        [InlineData("definition")]
        public void AReorderLeavesTheDrawOrderAndAllThatHangsOnADefinitionAsItWas(string sentBack)
        {
            var database = new DxfDatabase("AC1032");
            var block = new DxfBlockTableRecord { Name = "DOOR", Origin = new GeoPoint3(0, 0, 0) };
            database.BlockTable.Add(block);
            block.AppendEntity(new DxfLine(new GeoPoint3(900, 0, 0), new GeoPoint3(900, 50, 0)));

            foreach ((string tag, int y) in new[] { ("A", 10), ("B", 30) })
            {
                block.AppendEntity(
                    new DxfAttributeDefinition(new GeoPoint3(900, y, 0), tag, tag, tag, null)
                    {
                        LockPositionInBlock = true,
                    }
                );
            }

            block.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(900, 0, 0)));
            database.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 0, 0), block));
            DxfBlockLinearParameter width = block.AddLinearParameter(
                "Width",
                "",
                new GeoPoint3(0, 0, 0),
                new GeoPoint3(900, 0, 0),
                -90,
                null
            );
            block.AddStretchAction(width, new GeoPoint2(850, -10), new GeoPoint2(950, 60), block);

            // Extended data and an extension dictionary on the first definition, and one entity sent to the back.
            DxfAttributeDefinition first = block.OfType<DxfAttributeDefinition>().First();
            first.XData = new[] { new DxfTypedValue(1001, "OPENCAD2D_TEST"), new DxfTypedValue(1000, "kept") };
            first.CreateExtensionDictionary();
            block.CreateDrawOrderTable().MoveToBottom(new[] { sentBack == "line" ? block.Last() : (DxfEntity)first });
            CadDocument document = CadDocument.From(database, "door.dxf");

            // The definitions in a group, made as GROUP makes it in the Block Editor.
            document.OpenBlockEditor("DOOR");
            var session = new CadCommandSession(document);

            foreach (string line in new[] { "-GROUP", "C", "TAGS", "", "900,10", "900,30", "" })
            {
                session.Feed(line);
            }

            document.CloseBlockEditor(true);

            string Order() =>
                string.Join(
                    " ",
                    document.Database.BlockTable["DOOR"].DrawOrderTable.GetFullDrawOrder().Select(e => e.Handle)
                );

            // Every record of the file from its tables on, whatever their order: nothing is lost and nothing is written anew.
            List<string> Records()
            {
                using var memory = new MemoryStream();
                document.Database.Save(memory);
                string text = Encoding.UTF8.GetString(memory.ToArray()).Replace("\r", string.Empty);
                return text.Substring(text.IndexOf("\nTABLES\n", StringComparison.Ordinal))
                    .Split(new[] { "\n  0\n" }, StringSplitOptions.None)
                    .OrderBy(r => r, StringComparer.Ordinal)
                    .ToList();
            }

            string order = Order();
            List<string> records = Records();
            Assert.Contains(records, r => r.StartsWith("GROUP\n", StringComparison.Ordinal));
            Assert.Contains(records, r => r.StartsWith("SORTENTSTABLE\n", StringComparison.Ordinal));

            CadMake.Run(
                document,
                "edit_block",
                new CadMakeArgs().Set("block", "DOOR").Set("settings", "{\"attributeOrder\":[\"B\",\"A\"]}")
            );

            Assert.Equal(
                new[] { "B", "A" },
                document.Database.BlockTable["DOOR"].OfType<DxfAttributeDefinition>().Select(d => d.Tag)
            );
            Assert.Equal(order, Order());
            Assert.Equal(records, Records());
        }
    }
}

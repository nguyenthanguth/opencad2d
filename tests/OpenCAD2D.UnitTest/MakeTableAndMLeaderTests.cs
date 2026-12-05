using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// <see cref="CadMake"/>'s <c>add_table</c> and <c>add_mleader</c> build the same TABLE and MULTILEADER entities as the
    /// <c>-TABLE</c> and <c>MLEADER</c> commands (verified by comparing their DXF groups), in one undo step, with nothing typed
    /// on the command line and without changing the current styles or layout.
    /// </summary>
    public class MakeTableAndMLeaderTests
    {
        private static CadDocument Blank()
        {
            var db = new DxfDatabase("AC1027");
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "NOTES" });
            return CadDocument.From(db, "make-table.dxf");
        }

        /// <summary>
        /// Reads the DXF group (code, value) pairs of the entity with <paramref name="dxfType"/> from the ENTITIES section of
        /// <paramref name="database"/>, stripping only identity handles (5, 330, 342, 340, 2) that depend on handle allocation
        /// order, so two drawings built different ways can be compared group for group.
        /// </summary>
        private static List<(int Code, string Value)> EntityDxfGroups(DxfDatabase database, string dxfType)
        {
            string[] lines = database.ToText().Replace("\r", string.Empty).Split('\n');
            var pairs = new List<(int Code, string Value)>();

            for (int i = 0; i + 1 < lines.Length; i += 2)
            {
                if (int.TryParse(lines[i].Trim(), out int code))
                {
                    pairs.Add((code, lines[i + 1]));
                }
            }

            bool inEntities = false;
            bool capturing = false;
            var result = new List<(int Code, string Value)>();
            var skipCodes = new HashSet<int> { 2, 5, 330, 340, 342, 343, 344, 360 };

            for (int i = 0; i < pairs.Count; i++)
            {
                (int code, string value) = pairs[i];

                if (code == 2 && value == "ENTITIES" && i > 0 && pairs[i - 1] == (0, "SECTION"))
                {
                    inEntities = true;
                    continue;
                }

                if (inEntities && code == 0 && value == "ENDSEC")
                {
                    break;
                }

                if (!inEntities)
                {
                    continue;
                }

                if (code == 0)
                {
                    if (capturing)
                    {
                        break;
                    }

                    if (value == dxfType)
                    {
                        capturing = true;
                        result.Add((code, value));
                    }

                    continue;
                }

                if (capturing && !skipCodes.Contains(code))
                {
                    result.Add((code, value));
                }
            }

            return result;
        }

        [Fact]
        public void AddTable_ProducesTheSameDxfGroupsAsTheTypedTableCommand()
        {
            CadDocument byCommand = Blank();
            CadDocument byMake = Blank();

            foreach (CadDocument doc in new[] { byCommand, byMake })
            {
                CadMake.Run(
                    doc,
                    "add_table_style",
                    new CadMakeArgs()
                        .Set("name", "SCHED")
                        .Set("title_height", 12.0)
                        .Set("header_height", 8.0)
                        .Set("data_height", 6.0)
                        .Set("horizontal_margin", 3.0)
                        .Set("vertical_margin", 2.5)
                );
            }

            string[][] cells =
            {
                new[] { "SCHEDULE" },
                new[] { "MARK", "DESC", "QTY" },
                new[] { "A1", "PLATE", "4" },
                new[] { "B2", "BOLT", "16" },
            };

            // Built the old way: -TABLE on the command line + table_cells + set_rows.
            CadTableStyleEditor.SetCurrent(byCommand, "SCHED");
            var session = new CadCommandSession(byCommand, CadCommandRegistry.CreateDefault());

            foreach (string line in new[] { "-TABLE", "3", "2", "W", "45", "H", "2", "100,200" })
            {
                session.Feed(line);
            }

            Assert.False(session.IsRunning);
            string commandHandle = byCommand.Database.ModelSpace.OfType<DxfTable>().Single().Handle;
            CadMake.Run(byCommand, "table_cells", new CadMakeArgs().Set("handle", commandHandle).Set("cells", cells));
            CadMake.Run(
                byCommand,
                "set_rows",
                new CadMakeArgs()
                    .Set("handles", new[] { commandHandle })
                    .Set("rows", new[] { new[] { "Layer", "NOTES" }, new[] { "Color", "3" } })
            );
            CadTableStyleEditor.SetCurrent(byCommand, "Standard");

            // Built the new way: CadMake add_table directly, zero command-line typing.
            int undoBefore = byMake.UndoPosition;
            IReadOnlyList<string> made = CadMake.Run(
                byMake,
                "add_table",
                new CadMakeArgs()
                    .Set("at", new[] { 100.0, 200.0 })
                    .Set("columns", 3.0)
                    .Set("rows", 2.0)
                    .Set("column_width", 45.0)
                    .Set("row_lines", 2.0)
                    .Set("style", "SCHED")
                    .Set("cells", cells)
                    .Set("layer", "NOTES")
                    .Set("color", 3.0)
            );

            string makeHandle = Assert.Single(made);
            Assert.Equal(undoBefore + 1, byMake.UndoPosition);
            Assert.Equal("Standard", CadTableStyleEditor.Current(byMake.Database));

            DxfTable fromCommand = (DxfTable)byCommand.FindEntity(commandHandle);
            DxfTable fromMake = (DxfTable)byMake.FindEntity(makeHandle);
            Assert.Equal(fromCommand.TableStyleName, fromMake.TableStyleName);
            Assert.Equal(fromCommand.NumRows, fromMake.NumRows);
            Assert.Equal(fromCommand.NumColumns, fromMake.NumColumns);
            Assert.Equal(fromCommand.Layer, fromMake.Layer);
            Assert.Equal(fromCommand.ColorIndex, fromMake.ColorIndex);

            List<(int Code, string Value)> expectedGroups = EntityDxfGroups(byCommand.Database, "ACAD_TABLE");
            List<(int Code, string Value)> actualGroups = EntityDxfGroups(byMake.Database, "ACAD_TABLE");
            Assert.NotEmpty(expectedGroups);
            Assert.Equal(expectedGroups, actualGroups);

            // One undo removes the table cleanly.
            Assert.True(byMake.Undo());
            Assert.DoesNotContain(byMake.Database.ModelSpace.OfType<DxfTable>(), t => !t.IsErased);
        }

        [Fact]
        public void AddTable_OnPaperLayout_DrawsThereWithoutSwitchingCurrentSpace()
        {
            CadDocument document = Blank();
            Assert.Equal("Model", document.CurrentSpace.Name);

            string handle = Assert.Single(
                CadMake.Run(
                    document,
                    "add_table",
                    new CadMakeArgs()
                        .Set("at", new[] { 10.0, 20.0 })
                        .Set("columns", 2.0)
                        .Set("rows", 1.0)
                        .Set("layout", "Layout1")
                )
            );

            Assert.Equal("Model", document.CurrentSpace.Name);
            Assert.Equal("Layout1", document.FindSpace(handle).Name);
            Assert.Throws<InvalidOperationException>(() =>
                CadMake.Run(
                    document,
                    "add_table",
                    new CadMakeArgs()
                        .Set("at", new[] { 0.0, 0.0 })
                        .Set("columns", 2.0)
                        .Set("rows", 1.0)
                        .Set("style", "NoSuchStyle")
                )
            );
        }

        [Fact]
        public void AddMLeader_ProducesTheSameDxfGroupsAsTheTypedMLeaderCommand()
        {
            CadDocument byCommand = Blank();
            CadDocument byMake = Blank();

            foreach (CadDocument doc in new[] { byCommand, byMake })
            {
                CadMake.Run(
                    doc,
                    "add_mleader_style",
                    new CadMakeArgs()
                        .Set("name", "CALLOUT")
                        .Set("text_height", 3.5)
                        .Set("arrow_size", 3.0)
                        .Set("scale", 10.0)
                );
            }

            // Built the old way: MLEADER on the command line + set_rows.
            CadMLeaderStyleEditor.SetCurrent(byCommand, "CALLOUT");
            byCommand.Database.MLeaderscale = 5.0;
            var session = new CadCommandSession(byCommand, CadCommandRegistry.CreateDefault());

            foreach (string line in new[] { "MLEADER", "10,20", "60,80", "STEEL PLATE 10 THK" })
            {
                session.Feed(line);
            }

            Assert.False(session.IsRunning);
            string commandHandle = byCommand.Database.ModelSpace.OfType<DxfMLeader>().Single().Handle;
            CadMake.Run(
                byCommand,
                "set_rows",
                new CadMakeArgs()
                    .Set("handles", new[] { commandHandle })
                    .Set("rows", new[] { new[] { "Layer", "NOTES" }, new[] { "Color", "1" } })
            );

            // Built the new way: CadMake add_mleader directly, zero command-line typing.
            int undoBefore = byMake.UndoPosition;
            IReadOnlyList<string> made = CadMake.Run(
                byMake,
                "add_mleader",
                new CadMakeArgs()
                    .Set("arrow", new[] { 10.0, 20.0 })
                    .Set("landing", new[] { 60.0, 80.0 })
                    .Set("text", "STEEL PLATE 10 THK")
                    .Set("style", "CALLOUT")
                    .Set("scale", 5.0)
                    .Set("layer", "NOTES")
                    .Set("color", 1.0)
            );

            string makeHandle = Assert.Single(made);
            Assert.Equal(undoBefore + 1, byMake.UndoPosition);
            Assert.Equal("Standard", CadMLeaderStyleEditor.Current(byMake.Database));
            Assert.Equal(1.0, byMake.Database.MLeaderscale, 6);

            DxfMLeader fromCommand = (DxfMLeader)byCommand.FindEntity(commandHandle);
            DxfMLeader fromMake = (DxfMLeader)byMake.FindEntity(makeHandle);
            Assert.Equal(fromCommand.MLeaderStyle, fromMake.MLeaderStyle);
            Assert.Equal(fromCommand.MText.Contents, fromMake.MText.Contents);
            Assert.Equal(fromCommand.MText.TextHeight, fromMake.MText.TextHeight, 6);
            Assert.Equal(fromCommand.Layer, fromMake.Layer);
            Assert.Equal(fromCommand.ColorIndex, fromMake.ColorIndex);

            List<(int Code, string Value)> expectedGroups = EntityDxfGroups(byCommand.Database, "MULTILEADER");
            List<(int Code, string Value)> actualGroups = EntityDxfGroups(byMake.Database, "MULTILEADER");
            Assert.NotEmpty(expectedGroups);
            Assert.Equal(expectedGroups, actualGroups);

            // One undo removes the multileader cleanly.
            Assert.True(byMake.Undo());
            Assert.DoesNotContain(byMake.Database.ModelSpace.OfType<DxfMLeader>(), m => !m.IsErased);
        }

        [Fact]
        public void AddMLeader_OnDrawingWithOnlyCustomStyle_LeavesStyleListAndCurrentStyleUnchanged()
        {
            // Third-party DXF shape: ACAD_MLEADERSTYLE has only "Foo" (no "Standard"), CMLEADERSTYLE unset.
            var db = new DxfDatabase("AC1027");
            CadDocument document = CadDocument.From(db, "only-foo.dxf");
            document.EnsureNamedObjectsDictionary();
            Assert.True(CadMLeaderStyleEditor.Add(document, "Foo", null).Succeeded);
            Assert.Equal(new[] { "Foo" }, CadMLeaderStyleEditor.Styles(document.Database));
            Assert.Equal("Standard", document.Database.MLeaderstyle);
            Assert.False(HasVar(document.Database, "CMLEADERSTYLE"));

            string handle = Assert.Single(
                CadMake.Run(
                    document,
                    "add_mleader",
                    new CadMakeArgs()
                        .Set("arrow", new[] { 0.0, 0.0 })
                        .Set("landing", new[] { 20.0, 20.0 })
                        .Set("text", "ONLY FOO")
                        .Set("style", "Foo")
                )
            );

            Assert.Equal(new[] { "Foo" }, CadMLeaderStyleEditor.Styles(document.Database));
            Assert.False(HasVar(document.Database, "CMLEADERSTYLE"));
            Assert.Equal("Standard", document.Database.MLeaderstyle);
            Assert.Equal("Foo", ((DxfMLeader)document.FindEntity(handle)).MLeaderStyle);

            // Also when CMLEADERSTYLE explicitly names a missing style, it is restored verbatim without creating Standard.
            Assert.True(CadMLeaderStyleEditor.Add(document, "MissingStyle", null).Succeeded);
            document.Database.MLeaderstyle = "MissingStyle";
            document.Database.MLeaderStyleDictionary.Remove("MissingStyle");
            Assert.Equal(new[] { "Foo" }, CadMLeaderStyleEditor.Styles(document.Database));
            Assert.Equal("MissingStyle", document.Database.MLeaderstyle);

            string second = Assert.Single(
                CadMake.Run(
                    document,
                    "add_mleader",
                    new CadMakeArgs()
                        .Set("arrow", new[] { 10.0, 0.0 })
                        .Set("landing", new[] { 30.0, 20.0 })
                        .Set("text", "STILL FOO")
                        .Set("style", "Foo")
                )
            );

            Assert.Equal(new[] { "Foo" }, CadMLeaderStyleEditor.Styles(document.Database));
            Assert.Equal("MissingStyle", document.Database.MLeaderstyle);
            Assert.Equal("Foo", ((DxfMLeader)document.FindEntity(second)).MLeaderStyle);
        }

        private static bool HasVar(DxfDatabase database, string name)
        {
            DxfDBDictionary named = database.NamedObjectsDictionary;

            if (named == null || !named.Contains("AcDbVariableDictionary"))
            {
                return false;
            }

            return named["AcDbVariableDictionary"] is DxfDBDictionary vars && vars.Contains(name);
        }

        [Fact]
        public void AddMLeader_WithBlockContentAndAnnotativeStyle_MatchesTypedMLeader()
        {
            CadDocument byCommand = Blank();
            CadDocument byMake = Blank();

            foreach (CadDocument doc in new[] { byCommand, byMake })
            {
                doc.EnsureNamedObjectsDictionary();
                var tagBlock = new DxfBlockTableRecord { Name = "TAG" };
                doc.Database.BlockTable.Add(tagBlock);
                tagBlock.AppendEntity(
                    new DxfCircle(
                        GeometryHelper.Geometry.GeoPoint3.Origin,
                        GeometryHelper.Geometry.GeoVector3.ZAxis,
                        5.0
                    )
                );
                tagBlock.AppendEntity(
                    new DxfAttributeDefinition(GeometryHelper.Geometry.GeoPoint3.Origin, "A1", "NUM", "TAGNUMBER", null)
                );
                Assert.True(CadMLeaderStyleEditor.Add(doc, "BLK", null).Succeeded);
                CadMLeaderStyleSettings settings = CadMLeaderStyleSettings.Of(
                    CadMLeaderStyleEditor.Find(doc.Database, "BLK")
                );
                settings.ContentType = DxfContentType.BlockContent;
                settings.BlockName = "TAG";
                settings.Annotative = true;
                Assert.True(CadMLeaderStyleEditor.Apply(doc, "BLK", settings).Succeeded);
            }

            CadMLeaderStyleEditor.SetCurrent(byCommand, "BLK");
            var session = new CadCommandSession(byCommand, CadCommandRegistry.CreateDefault());
            foreach (string line in new[] { "MLEADER", "0,0", "30,20", "" })
            {
                session.Feed(line);
            }
            Assert.False(session.IsRunning);
            string commandHandle = byCommand.Database.ModelSpace.OfType<DxfMLeader>().Single().Handle;

            string makeHandle = Assert.Single(
                CadMake.Run(
                    byMake,
                    "add_mleader",
                    new CadMakeArgs()
                        .Set("arrow", new[] { 0.0, 0.0 })
                        .Set("landing", new[] { 30.0, 20.0 })
                        .Set("text", "IGNORED_FOR_BLOCK")
                        .Set("style", "BLK")
                )
            );

            DxfMLeader fromCommand = (DxfMLeader)byCommand.FindEntity(commandHandle);
            DxfMLeader fromMake = (DxfMLeader)byMake.FindEntity(makeHandle);
            Assert.Equal(DxfAnnotativeStates.True, fromCommand.Annotative);
            Assert.Equal(DxfAnnotativeStates.True, fromMake.Annotative);
            Assert.Equal(
                EntityDxfGroups(byCommand.Database, "MULTILEADER"),
                EntityDxfGroups(byMake.Database, "MULTILEADER")
            );
        }
    }
}

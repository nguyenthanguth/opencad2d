using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// BCLOSE with Discard where the drawing holds more that reads the block: references of a dynamic block with values and
    /// blocks of their own, an annotative dimension, a table of block cells, layers deleted or merged in the Block Editor, and
    /// parameters and constraints added there.
    /// </summary>
    public sealed class BlockEditorDiscardOfDynamicAndReadBlocksTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        private static CadCommandSession Start(CadDocument document, params object[] inputs)
        {
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            return Run(session, inputs);
        }

        private static string Point(GeoPoint3 p) => $"({p.X:0.###},{p.Y:0.###})";

        private static string Content(DxfBlockTableRecord block) =>
            string.Join(
                ";",
                block
                    .Where(e => !e.IsErased)
                    .Select(e =>
                        e is DxfLine l
                            ? (l.Visible ? "" : "hidden ")
                                + l.Handle
                                + " "
                                + l.Layer
                                + " "
                                + Point(l.StartPoint)
                                + Point(l.EndPoint)
                            : e.GetType().Name + " " + e.Handle + " " + e.Layer
                    )
            );

        // A door 100 wide of a linear parameter that stretches it, with references of 150 and 200 and one as made.
        private static CadDocument Panel(out string[] inserts)
        {
            DxfDatabase db = CadTemplate.CreateMetric();
            var block = new DxfBlockTableRecord { Name = "PANEL", Origin = new GeoPoint3(0, 0, 0) };
            db.BlockTable.Add(block);
            DxfLine[] lines =
            {
                new DxfLine(new GeoPoint3(100, 0, 0), new GeoPoint3(100, 50, 0)),
                new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0)),
                new DxfLine(new GeoPoint3(0, 50, 0), new GeoPoint3(100, 50, 0)),
                new DxfLine(new GeoPoint3(0, 50, 0), new GeoPoint3(0, 0, 0)),
            };

            foreach (DxfLine line in lines)
            {
                block.AppendEntity(line);
            }

            DxfBlockLinearParameter width = block.AddLinearParameter(
                "Width",
                "Overall width",
                new GeoPoint3(0, 0, 0),
                new GeoPoint3(100, 0, 0),
                -20,
                DxfBlockParameterValueSet.List(new[] { 100.0, 150, 200 })
            );
            block.AddStretchAction(width, new GeoPoint2(90, -10), new GeoPoint2(110, 60), lines.Take(3));
            var handles = new List<string>();

            foreach (double x in new[] { 1000.0, 2000, 3000 })
            {
                var insert = new DxfBlockReference(new GeoPoint3(x, 500, 0), block);
                db.ModelSpace.AppendEntity(insert);
                handles.Add(insert.Handle);
            }

            CadDocument document = CadDocument.From(db, "panel.dxf");
            Assert.True(CadDynamicBlocks.SetProperty(document, new[] { handles[0] }, "Width", "150").Succeeded);
            Assert.True(CadDynamicBlocks.SetProperty(document, new[] { handles[1] }, "Width", "200").Succeeded);
            inserts = handles.ToArray();
            return document;
        }

        private static string References(CadDocument document, string[] inserts) =>
            string.Join(
                "\n",
                inserts.Select(h =>
                {
                    var insert = (DxfBlockReference)document.FindEntity(h);
                    DxfBlockTableRecord own = document.Database.BlockTable[insert.Name];
                    return insert.Name
                        + " "
                        + insert.DynamicBlockTableRecord?.Name
                        + " "
                        + string.Join(
                            ",",
                            insert.DynamicBlockReferencePropertyCollection.Select(p => p.PropertyName + "=" + p.Value)
                        )
                        + " "
                        + Content(own);
                })
            );

        private static void Keep(CadCommandSession session) => Run(session, "-LAYER", "M", "L1", Enter);

        [Fact]
        public void TheReferencesOfADynamicBlockKeepTheirValuesAndBlocks()
        {
            CadDocument document = Panel(out string[] inserts);
            string references = References(document, inserts);
            string block = Content(document.Database.BlockTable["PANEL"]);
            CadCommandSession session = Start(document, "-BEDIT", "PANEL", "LINE", P(0, 25), P(100, 25), Enter);
            Keep(session);

            Run(session, "BCLOSE", "D");

            Assert.Equal(block, Content(document.Database.BlockTable["PANEL"]));
            Assert.Equal(references, References(document, inserts));
            AssertReopens(document);
            Assert.True(document.Database.LayerTable.Has("L1"));
            Run(session, "U");
            Assert.False(document.Database.LayerTable.Has("L1"));
            Assert.Equal(references, References(document, inserts));
            Run(session, "REDO");
            Assert.Equal(references, References(document, inserts));
        }

        // Saved in the editor, the references are made again; what is made after is discarded and they stay.
        [Fact]
        public void TheReferencesMadeByABsaveStayAsItMadeThem()
        {
            CadDocument document = Panel(out string[] inserts);
            CadCommandSession session = Start(
                document,
                "-BEDIT",
                "PANEL",
                "LINE",
                P(0, 25),
                P(100, 25),
                Enter,
                "BSAVE"
            );
            string references = References(document, inserts);
            string block = Content(document.Database.BlockTable["PANEL"]);
            Run(session, "ERASE", "ALL", Enter);
            Keep(session);

            Run(session, "BCLOSE", "D");

            Assert.Equal(block, Content(document.Database.BlockTable["PANEL"]));
            Assert.Equal(references, References(document, inserts));
            AssertReopens(document);
            Assert.True(CadDynamicBlocks.SetProperty(document, new[] { inserts[2] }, "Width", "200").Succeeded);
        }

        // How many linear parameters the drawing holds.
        private static int Parameters(CadDocument document) =>
            document.Database.ToText().Split('\n').Count(l => l.Trim() == "BLOCKLINEARPARAMETER");

        [Fact]
        public void AParameterAddedInTheEditorGoesBack()
        {
            CadDocument document = Panel(out string[] inserts);
            string references = References(document, inserts);
            string block = Content(document.Database.BlockTable["PANEL"]);
            int parameters = Parameters(document);
            CadCommandSession session = Start(document, "-BEDIT", "PANEL");
            Run(session, "BPARAMETER", "L", P(0, 50), P(100, 50), P(50, 80), "1");
            Run(session, "GEOMCONSTRAINT", "H", P(50, 0));
            Keep(session);
            Assert.Equal(parameters + 1, Parameters(document));

            Run(session, "BCLOSE", "D");

            Assert.Equal(block, Content(document.Database.BlockTable["PANEL"]));
            Assert.Equal(references, References(document, inserts));
            Assert.Equal(parameters, Parameters(document));
            AssertReopens(document);
            Run(session, "U");
            Run(session, "REDO");
            Assert.Equal(references, References(document, inserts));
        }

        private static CadDocument Layered()
        {
            DxfDatabase db = CadTemplate.CreateMetric();
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "LX", ColorIndex = 1 });
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "LY", ColorIndex = 2 });
            var door = new DxfBlockTableRecord { Name = "DOOR", Origin = new GeoPoint3(0, 0, 0) };
            db.BlockTable.Add(door);
            door.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(900, 0, 0)) { Layer = "LX" });
            door.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(0, 900, 0)));
            db.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 0, 0), door));
            db.ModelSpace.AppendEntity(
                new DxfLine(new GeoPoint3(0, -10, 0), new GeoPoint3(10, -10, 0)) { Layer = "LX" }
            );
            return CadDocument.From(db, "door.dxf");
        }

        [Theory]
        [InlineData("LAYDEL")]
        [InlineData("LAYMRG")]
        public void LayersDeletedOrMergedInTheEditor(string command)
        {
            CadDocument document = Layered();
            string block = Content(document.Database.BlockTable["DOOR"]);
            CadCommandSession session = Start(document, "-BEDIT", "DOOR");

            if (command == "LAYDEL")
            {
                Run(session, "-LAYDEL", "Name", "LX", Enter, "Yes");
            }
            else
            {
                Run(session, "-LAYMRG", "Name", "LX", Enter, "Name", "LY", "Yes");
            }

            Assert.False(document.Database.LayerTable.Has("LX"), string.Join("\n", session.History));
            Run(session, "BCLOSE", "D");

            Assert.Equal(block, Content(document.Database.BlockTable["DOOR"]));
            Assert.True(document.Database.LayerTable.Has("LX"));
            AssertReopens(document);
            Run(session, "U");
            Assert.Equal(block, Content(document.Database.BlockTable["DOOR"]));
            Run(session, "REDO");
            Assert.Equal(block, Content(document.Database.BlockTable["DOOR"]));
            AssertReopens(document);
        }

        // The block a table's picture is drawn in, group 2 of its record, as LISP reads it.
        private static string Drawn(CadDocument document, DxfTable table)
        {
            CadCommandSession session = Session(document);
            int before = session.History.Count;
            session.Feed("(cdr (assoc 2 (entget (handent \"" + table.Handle + "\"))))");
            return session.History.Skip(before).Last().Trim().Trim('"');
        }

        [Fact]
        public void AFieldThatReadsAReferenceOfTheBlockStillReadsIt()
        {
            CadDocument document = Layered();
            DxfBlockReference door = document.Database.ModelSpace.OfType<DxfBlockReference>().First();
            var words = new DxfMText { Location = new GeoPoint3(0, 3000, 0), TextHeight = 10 };
            document.Database.ModelSpace.AppendEntity(words);
            string id = Convert.ToUInt64(door.Handle, 16).ToString();
            string code = "%<\\AcObjProp Object(%<\\_ObjId " + id + ">%).Name>%";
            var context = new CadFieldContext(document, CadFieldContexts.Demand) { Now = new DateTime(2026, 12, 28) };
            Assert.True(CadFields.Set(words, code, context));
            Assert.Equal("DOOR", words.Contents);
            CadCommandSession session = Start(document, "UPDATEFIELD", "ALL", Enter);
            string before = document.ModelSpace.Block.OfType<DxfMText>().Single().Contents;
            Run(session, "-BEDIT", "DOOR", "ERASE", "ALL", Enter);
            Keep(session);

            Run(session, "BCLOSE", "D");
            Assert.Equal("DOOR", document.ModelSpace.Block.OfType<DxfMText>().Single().Contents);
            Run(session, "UPDATEFIELD", "ALL", Enter);

            words = document.ModelSpace.Block.OfType<DxfMText>().Single();
            Assert.Equal(before, words.Contents);
            AssertReopens(document);
        }

        [Fact]
        public void ATableOfABlockCellAndAnAnnotativeDimensionStay()
        {
            CadDocument document = Layered();
            CadCommandSession session = Start(document, "-TABLE", "2", "2", P(0, 2000));
            var table = document.ModelSpace.Block.OfType<DxfTable>().Single();
            Assert.True(
                document
                    .ApplyEdit("cell", Array.Empty<CadEditRecord>(), s =>
                        table.SetBlockTableRecord(1, 0, document.Database.BlockTable["DOOR"], true)
                    )
                    .Succeeded
            );
            string picture = Content(document.Database.BlockTable[Drawn(document, table)]);
            Run(session, "-BEDIT", "DOOR", "LINE", P(0, 0), P(900, 900), Enter);
            Keep(session);

            Run(session, "BCLOSE", "D");

            table = document.ModelSpace.Block.OfType<DxfTable>().Single();
            Assert.Equal(picture, Content(document.Database.BlockTable[Drawn(document, table)]));
            AssertReopens(document);
        }
    }
}

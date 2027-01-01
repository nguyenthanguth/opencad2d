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
    /// <summary>New Parameter (fx) of BTABLE's window, and the columns of user and constraint parameters.</summary>
    public class BlockTableNewParameterTests
    {
        // A block PLATE of a line 100 long held by the constraint parameter d1, open in the Block Editor.
        private static CadCommandSession Plate(out CadDocument document)
        {
            var database = new DxfDatabase("AC1032") { Insunits = DxfUnits.Millimeters };
            var block = new DxfBlockTableRecord { Name = "PLATE", Units = DxfUnits.Millimeters };
            database.BlockTable.Add(block);
            block.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0)));
            document = CadDocument.From(database, "plate.dxf");
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(session, "-BEDIT", "PLATE");
            return Run(session, "BCPARAMETER", "Horizontal", P(0, 0), P(100, 0), "50,-20", Enter, Enter);
        }

        private static DxfBlockTableRecord Block(CadDocument document) => document.Database.BlockTable["PLATE"];

        // BTABLE's window answered by what is done with it, then OK unless Cancel is asked.
        private static void Window(CadCommandSession session, Action<CadBlockTableRequest> change, bool ok = true)
        {
            Exception failed = null;

            void Take(object sender, CadUiRequestEventArgs e)
            {
                var table = (CadBlockTableRequest)e.Payload;
                e.Handled = true;
                // An assertion that fails here would only end the command: it is thrown again after it.
                failed = Record.Exception(() => change(table));
                table.Action = ok ? CadDialogAction.Ok : CadDialogAction.Cancel;
            }

            session.UiRequested += Take;

            if (CadBlockTableRequest.HasTable(Block(session.Document)))
            {
                Run(session, "BTABLE");
            }
            else
            {
                Run(session, "BTABLE", "0,-40", Enter);
            }

            session.UiRequested -= Take;
            Assert.Null(failed);
        }

        private static DxfBlockUserParameter User(CadDocument document, string name) =>
            Block(document).UserParameters.Single(p => p.Name == name);

        [Theory]
        [InlineData(DxfUserParameterType.Real, "2.5")]
        [InlineData(DxfUserParameterType.Distance, "10")]
        [InlineData(DxfUserParameterType.Area, "300")]
        [InlineData(DxfUserParameterType.Volume, "4000")]
        [InlineData(DxfUserParameterType.Text, "M12")]
        public void ANewParameter_IsAUserParameterOfItsType_AndAColumnOfTheTable(
            DxfUserParameterType type,
            string value
        )
        {
            CadCommandSession session = Plate(out CadDocument document);

            Window(session, table =>
            {
                Assert.Null(table.NewParameter("Size", value, type, true));
                Assert.Equal("Size", table.Columns.Last().Name);
                Assert.Equal("User", table.Columns.Last().Type);
                Assert.Equal(value, table.Columns.Last().Value);
                table.Rows.Add(new List<string> { value });
                Assert.Empty(table.Audit());
            });

            Assert.Equal(type, User(document, "Size").Type);
            Assert.Equal("Size", Assert.Single(Block(document).BlockPropertiesTable.Columns).Name);
        }

        [Theory]
        [InlineData("1st", "5", "Only alphanumeric names, starting with alpha characters, are allowed.")]
        [InlineData("a b", "5", "Only alphanumeric names, starting with alpha characters, are allowed.")]
        [InlineData("D1", "5", "Parameter with the new name already exists.")]
        [InlineData("Gap", "", CadBlockTableRequest.BadValue)]
        [InlineData("Gap", "d1*/2", CadBlockTableRequest.BadValue)]
        [InlineData("Gap", "Nothing+1", CadBlockTableRequest.BadValue)]
        public void ANameOrValueRefused_IsSaidInAutoCadsWords_AndNothingIsMade(string name, string value, string words)
        {
            CadCommandSession session = Plate(out CadDocument document);

            Window(
                session,
                table =>
                {
                    var refused = Assert.Throws<ArgumentException>(() =>
                        table.NewParameter(name, value, DxfUserParameterType.Distance, true)
                    );
                    Assert.Equal(words, refused.Message);
                    Assert.Empty(table.Columns);
                },
                false
            );

            Assert.Empty(Block(document).UserParameters);
        }

        [Fact]
        public void TheRefusalOfATakenName_ComesFromTheLanguageFiles()
        {
            CadCommandSession session = Plate(out _);

            Window(
                session,
                table =>
                {
                    var refused = Assert.Throws<ArgumentException>(() =>
                        table.NewParameter("D1", "5", DxfUserParameterType.Distance, true)
                    );
                    Assert.True(CadTexts.HasSource(refused.Message));
                },
                false
            );
        }

        [Theory]
        [InlineData("pi", "5", DxfUserParameterType.Real)]
        [InlineData("d1", "5", DxfUserParameterType.Real)]
        [InlineData("Gap", "Nothing+1", DxfUserParameterType.Distance)]
        [InlineData("Gap", "1e400", DxfUserParameterType.Distance)]
        public void AfterARefusal_TheWindowGoesOn_AndWhatItMadeIsKept(
            string name,
            string value,
            DxfUserParameterType type
        )
        {
            CadCommandSession session = Plate(out CadDocument document);

            Window(session, table =>
            {
                Assert.Null(table.NewParameter("Size", "M12", DxfUserParameterType.Text, true));
                Assert.Throws<ArgumentException>(() => table.NewParameter(name, value, type, true));
                Assert.Null(table.NewParameter("Hole", "13", DxfUserParameterType.Distance, true));
                Assert.NotNull(table.NewParameter("Half", "d1/2+Hole", DxfUserParameterType.Distance, true));
                table.Rows.Add(new List<string> { "M12", "13" });
            });

            Assert.Equal(new[] { "Size", "Hole", "Half" }, Block(document).UserParameters.Select(p => p.Name));
            Assert.Equal(63.0, (double)User(document, "Half").Value, 9);
            Assert.Equal(2, Assert.Single(Block(document).BlockPropertiesTable.Rows).Values.Count);

            // The window is one step with what it made.
            Run(session, "UNDO", "1");
            Assert.Empty(Block(document).UserParameters);
            Assert.False(CadBlockTableRequest.HasTable(Block(document)));
        }

        [Fact]
        public void AnAngleOrAnExpression_IsMadeWithNoColumn_AndSaysWhy()
        {
            CadCommandSession session = Plate(out CadDocument document);

            Window(
                session,
                table =>
                {
                    Assert.Equal(
                        "Slope is made. A table takes no column of an angle yet.",
                        table.NewParameter("Slope", "30", DxfUserParameterType.Angle, true)
                    );
                    Assert.Equal(
                        "Half is made. A table takes no column of a parameter worked out from an expression.",
                        table.NewParameter("Half", "d1/2", DxfUserParameterType.Distance, false)
                    );
                    Assert.Empty(table.Columns);
                },
                false
            );

            // Made at once: Cancel of the table keeps them.
            Assert.Equal(new[] { "Slope", "Half" }, Block(document).UserParameters.Select(p => p.Name).ToArray());
            Run(session, "BCLOSE", "Save");
            Run(session, "-INSERT", "PLATE", "0,0", "1", "1", "0");
            DxfBlockReference insert = document.Database.ModelSpace.OfType<DxfBlockReference>().Single();
            Assert.True(insert.DynamicBlockReferencePropertyCollection.Single(p => p.PropertyName == "Slope").Show);
            Assert.False(insert.DynamicBlockReferencePropertyCollection.Single(p => p.PropertyName == "Half").Show);
        }

        [Fact]
        public void TheColumnOfAConstraintParameter_IsTypedOver_AndARowSetsItOnAReference()
        {
            CadCommandSession session = Plate(out CadDocument document);

            Window(session, table =>
            {
                table.AddColumn(table.Available.Single(c => c.Name == "d1"));
                Assert.Equal("Horizontal", table.Columns[0].Type);
                Assert.Equal("100", table.Columns[0].Value);
                Assert.False(table.Columns[0].IsReadOnly);
                Assert.Null(table.NewParameter("Size", "M10", DxfUserParameterType.Text, true));
                table.Rows.Add(new List<string> { "100", "M10" });
                table.Rows.Add(new List<string> { "150", "M12" });
            });

            // Read back, the cells are typed over still.
            Window(session, table =>
            {
                Assert.True(table.CanEdit(1, 0));
                table.Rows[1][0] = "160";
            });

            Assert.Equal(
                new object[] { 100.0, 160.0 },
                Block(document).BlockPropertiesTable.Rows.Select(r => r.Values[0]).ToArray()
            );
        }
    }
}

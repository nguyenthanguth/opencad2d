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
    /// BATTORDER: the order of the attribute definitions of the block open in the Block Editor, which INSERT asks their values
    /// in. The Attribute Order dialog of a window moves them; with no window the order is typed as tags.
    /// </summary>
    public class BlockAttributeOrderTests
    {
        /// <summary>A block TAG of a line, the attributes A, K (constant), B and C, open in the Block Editor.</summary>
        private static CadCommandSession Tag(out CadDocument document)
        {
            var database = new DxfDatabase("AC1032");
            var block = new DxfBlockTableRecord { Name = "TAG", Origin = new GeoPoint3(0, 0, 0) };
            database.BlockTable.Add(block);
            block.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0)));

            foreach (string tag in new[] { "A", "K", "B", "C" })
            {
                block.AppendEntity(
                    new DxfAttributeDefinition(
                        new GeoPoint3(0, 10, 0),
                        tag.ToLowerInvariant(),
                        tag,
                        "Value of " + tag,
                        null
                    )
                    {
                        Height = 5,
                        Constant = tag == "K",
                    }
                );
            }

            document = CadDocument.From(database, "tag.dxf");
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            return Run(session, "-BEDIT", "TAG");
        }

        private static string[] Tags(CadDocument document) =>
            document.Database.BlockTable["TAG"].OfType<DxfAttributeDefinition>().Select(a => a.Tag).ToArray();

        private static string[] Handles(CadDocument document) =>
            document
                .Database.BlockTable["TAG"]
                .OfType<DxfAttributeDefinition>()
                .Select(a => a.Handle)
                .OrderBy(h => h)
                .ToArray();

        [Fact]
        public void TheTagsTyped_GiveTheOrder_ThoseLeftOutFollow_AndUndoTakesItBack()
        {
            CadCommandSession session = Tag(out CadDocument document);
            string[] handles = Handles(document);

            Run(session, "BATTORDER", "c, a");

            Assert.Equal(new[] { "K", "C", "A", "B" }, Tags(document));
            Assert.Equal(handles, Handles(document));
            Run(session, "U");
            Assert.Equal(new[] { "A", "K", "B", "C" }, Tags(document));
        }

        [Fact]
        public void TheDialog_ListsTheDefinitionsNotConstant_AndItsOrderIsTheBlocks()
        {
            CadCommandSession session = Tag(out CadDocument document);
            var listed = new List<string>();
            session.UiRequested += (sender, e) =>
            {
                var request = (CadAttributeOrderRequest)e.Payload;
                listed.AddRange(request.Rows.Select(r => r.Tag));
                CadAttributeOrderRow last = request.Rows[2];
                request.Rows.RemoveAt(2);
                request.Rows.Insert(0, last);
                request.Action = CadDialogAction.Ok;
                e.Handled = true;
            };

            Run(session, "BATTORDER");

            Assert.Equal(new[] { "A", "B", "C" }, listed);
            Assert.Equal(new[] { "K", "C", "A", "B" }, Tags(document));
            Assert.False(session.IsRunning);
        }

        [Fact]
        public void CancelAndTheSameOrder_ChangeNothing()
        {
            CadCommandSession session = Tag(out CadDocument document);

            Run(session, "BATTORDER", Enter);
            Assert.False(document.BlockEditor.HasUnsavedChanges);

            session.UiRequested += (sender, e) =>
            {
                var request = (CadAttributeOrderRequest)e.Payload;
                request.Rows.RemoveAt(0);
                e.Handled = true;
            };
            Run(session, "BATTORDER");

            Assert.False(document.BlockEditor.HasUnsavedChanges);
            Assert.Equal(new[] { "A", "K", "B", "C" }, Tags(document));
        }

        [Fact]
        public void Insert_AsksTheValuesInTheOrderSaved()
        {
            CadCommandSession session = Tag(out CadDocument document);
            Run(session, "BATTORDER", "C,A,B", "BSAVE", "BCLOSE", "ATTDIA", "0", "ATTREQ", "1");

            Run(session, "-INSERT", "TAG", P(0, 0), "1", "1", "0", "three", "one", "two");

            DxfBlockReference insert = All<DxfBlockReference>(document.ModelSpace).Single();
            Assert.Equal(
                new[] { "C=three", "A=one", "B=two" },
                insert
                    .AttributeCollection.Cast<DxfAttributeReference>()
                    .Where(a => a.Tag != "K")
                    .Select(a => a.Tag + "=" + a.TextString)
            );
            AssertReopens(document);
        }

        [Fact]
        public void ATagNotOfTheBlock_IsRefused()
        {
            CadCommandSession session = Tag(out CadDocument document);

            Run(session, "BATTORDER", "C,Z");

            Assert.Contains("The block has no attribute Z.", session.History);
            Assert.Equal(new[] { "A", "K", "B", "C" }, Tags(document));
        }

        [Fact]
        public void Battorder_IsForTheBlockEditorAlone()
        {
            CadCommandSession session = Tag(out _);
            Run(session, "BCLOSE", "BATTORDER");

            Assert.Contains("** BATTORDER command only allowed in Block Editor. **", session.History);
        }
    }
}

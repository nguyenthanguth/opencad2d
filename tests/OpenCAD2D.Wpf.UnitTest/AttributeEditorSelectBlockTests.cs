using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The Enhanced Attribute Editor's Select block with a value typed and not applied: it asks whether to save, as AutoCAD
    /// asks of the attributes changed, in place of taking the value back without a word.
    /// </summary>
    public sealed class AttributeEditorSelectBlockTests
    {
        private static void Feed(CadCommandSession session, string input)
        {
            if (input.Length == 0)
            {
                session.Enter();
            }
            else
            {
                session.Feed(input);
            }
        }

        [Theory]
        [InlineData(true, "B")]
        [InlineData(false, "A")]
        public void SelectBlockAsksWhetherToSaveWhatWasTypedAndNotApplied(bool save, string kept)
        {
            CadDocument document = CadDocument.From(new DxfDatabase("AC1032"), "Drawing1.dxf");
            var session = new CadCommandSession(document) { PickAperture = 1.0 };

            foreach (string input in new[] { "-ATTDEF", "", "GRID", "Grid letter", "A", "0,0", "2.5", "0" })
            {
                Feed(session, input);
            }

            string definition = document.ModelSpace.Block.Single().Handle;
            session.Feed("-BLOCK");
            session.Feed("GB");
            session.Feed("0,0");
            session.FeedSelection(new[] { definition });
            session.Enter();

            foreach (string input in new[] { "-INSERT", "GB", "0,0", "", "", "", "A" })
            {
                Feed(session, input);
            }

            DxfBlockReference insert = document.ModelSpace.Block.OfType<DxfBlockReference>().Single();
            var asked = new List<string>();
            int shown = 0;
            session.UiRequested += (sender, e) =>
            {
                if (e.Name != "EATTEDIT")
                {
                    return;
                }

                var request = (CadAttributeEditRequest)e.Payload;

                if (shown++ == 0)
                {
                    var model = new AttributeEditorViewModel(request)
                    {
                        AskSaveChanges = block =>
                        {
                            asked.Add(block);
                            return save;
                        },
                    };
                    model.Selected.Value = "B";
                    Assert.True(model.TryClose(CadDialogAction.SelectBlock));
                }
                else
                {
                    request.Action = CadDialogAction.Cancel;
                }

                e.Handled = true;
            };

            session.Feed("EATTEDIT");
            session.FeedSelection(new[] { insert.Handle });
            session.Enter();

            Assert.Equal(new[] { "GB" }, asked);
            Assert.Equal(
                kept,
                document.ModelSpace.Block.OfType<DxfBlockReference>().Single().AttributeCollection.Single().TextString
            );
        }
    }
}

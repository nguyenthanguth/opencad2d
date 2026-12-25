using System.Linq;
using GeometryHelper.Dxf;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>The <c>&lt;style overrides&gt;</c> row of the Dimension Style Manager: Modify, Delete, Rename and Save to current style.</summary>
    public class DimStyleOverridesRowTests
    {
        private static CadDocument WithOverride(out string current)
        {
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "styles.dxf");
            current = CadDimStyleEditor.Current(document.Database);
            var values = new System.Collections.Generic.Dictionary<string, object> { ["Dimtxt"] = 7.0 };
            Assert.True(CadDimStyleEditor.Override(document, null, values).Succeeded);
            return document;
        }

        private static DimStyleManagerViewModel OnOverrides(CadDocument document)
        {
            var manager = new DimStyleManagerViewModel(document);
            manager.SelectedStyle = manager.Styles.Single(s => s.IsOverrides);
            return manager;
        }

        private static double HeaderTxt(CadDocument document) => document.Database.GetDimstyleData().Dimtxt;

        [Fact]
        public void Modify_OpensTheOverrideDialog_WhoseOkWritesTheOverrides()
        {
            CadDocument document = WithOverride(out string current);

            DimStyleEditViewModel editor = OnOverrides(document).CreateModify();

            Assert.NotNull(editor);
            Assert.Equal(DimStyleEditMode.Override, editor.Mode);
            Assert.Equal("Override current style: " + current, editor.Title);
            DimFieldViewModel height = editor.FieldsOf("Text").Single(f => f.Label == "Text height");
            height.Text = "9";
            Assert.True(editor.Ok());
            Assert.Equal(9.0, HeaderTxt(document));
            Assert.Equal(2.5, document.Database.DimStyleTable[current].Dimtxt);
        }

        [Fact]
        public void Delete_TakesTheOverridesAway_AndUndoBringsThemBack()
        {
            CadDocument document = WithOverride(out string current);
            DimStyleManagerViewModel manager = OnOverrides(document);

            Assert.True(manager.Delete());

            Assert.Equal(2.5, HeaderTxt(document));
            Assert.DoesNotContain(manager.Styles, s => s.IsOverrides);
            Assert.Equal(current, manager.SelectedStyle.Name);
            document.Undo();
            Assert.Equal(7.0, HeaderTxt(document));
        }

        [Fact]
        public void Rename_SavesTheOverridesToANewStyle_MadeCurrentInOneStep()
        {
            CadDocument document = WithOverride(out string current);
            DimStyleManagerViewModel manager = OnOverrides(document);

            Assert.True(manager.Rename("Big words"));

            Assert.Equal("Big words", CadDimStyleEditor.Current(document.Database));
            Assert.Equal(7.0, document.Database.DimStyleTable["Big words"].Dimtxt);
            Assert.Equal(2.5, document.Database.DimStyleTable[current].Dimtxt);
            Assert.DoesNotContain(manager.Styles, s => s.IsOverrides);
            document.Undo();
            Assert.False(document.Database.DimStyleTable.Has("Big words"));
            Assert.Equal(current, CadDimStyleEditor.Current(document.Database));
            Assert.Equal(7.0, HeaderTxt(document));
        }

        [Fact]
        public void SaveToCurrentStyle_WritesTheOverridesIntoTheStyle_AndUndoTakesThemOutAgain()
        {
            CadDocument document = WithOverride(out string current);
            DimStyleManagerViewModel manager = OnOverrides(document);

            Assert.True(manager.SaveToCurrentStyle());

            Assert.Equal(7.0, document.Database.DimStyleTable[current].Dimtxt);
            Assert.Equal(7.0, HeaderTxt(document));
            Assert.DoesNotContain(manager.Styles, s => s.IsOverrides);
            Assert.Equal(current, manager.SelectedStyle.Name);
            Assert.False(manager.SaveToCurrentStyle());
            document.Undo();
            Assert.Equal(2.5, document.Database.DimStyleTable[current].Dimtxt);
            Assert.Equal(7.0, HeaderTxt(document));
        }

        [Fact]
        public void Rename_ToANameThatIsTaken_IsRefused_AndNothingChanges()
        {
            CadDocument document = WithOverride(out string current);
            DimStyleManagerViewModel manager = OnOverrides(document);

            Assert.False(manager.Rename(current));

            Assert.True(manager.IsNoticeWarning);
            Assert.Equal(7.0, HeaderTxt(document));
        }
    }
}

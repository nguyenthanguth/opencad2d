using System.Linq;
using GeometryHelper.Dxf;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The Dimension Style Manager lists a child style beneath its parent, and New of the Multileader Style Manager, with no
    /// style to start from, starts from the Standard of the drawing's units.
    /// </summary>
    public sealed class Ds1StyleManagerTests
    {
        private static CadDocument Document(params string[] styles)
        {
            DxfDatabase database = CadTemplate.CreateMetric();

            foreach (string name in styles)
            {
                database.DimStyleTable.Add(new DxfDimStyleTableRecord { Name = name });
            }

            return CadDocument.From(database, "styles.dxf");
        }

        [Fact]
        public void TheDimensionStyleManager_ListsAChildBeneathItsParent_AndEveryOtherNameAsAStyle()
        {
            var model = new DimStyleManagerViewModel(Document("ABC$4", "ABC$2", "ABC", "ABC$1", "A$B", "NOP$0"));

            string[] rows = model.Styles.Select(s => (s.IsChild ? "  " : string.Empty) + s.Label).ToArray();

            int parent = System.Array.IndexOf(rows, "ABC");
            Assert.Equal(new[] { "ABC", "  Angular", "  Radial" }, rows.Skip(parent).Take(3));
            Assert.Contains("ABC$1", rows);
            Assert.Contains("A$B", rows);
            Assert.Contains("NOP$0", rows);
            Assert.Equal("ABC$2", model.Styles[parent + 1].Name);
        }

        [Fact]
        public void AChildSelected_IsModifiedItself_AndNewStartsFromItsParent()
        {
            CadDocument document = Document("ABC", "ABC$2");
            var model = new DimStyleManagerViewModel(document);
            model.SelectedStyle = model.Styles.Single(s => s.Name == "ABC$2");
            StyleNameViewModel asked = null;
            model.AskName = ask =>
            {
                asked = ask;
                return null;
            };

            model.CreateNew();

            Assert.Equal("ABC$2", model.CreateModify().StyleName);
            Assert.Equal("ABC", asked.StartWith);
            Assert.DoesNotContain("ABC$2", asked.StartWithOptions);
        }

        [Fact]
        public void ANewMultileaderStyle_WithNoStyleToStartFrom_ShowsTheStandardOfTheUnits()
        {
            var database = new DxfDatabase("AC1027");
            CadDocument document = CadDocument.From(database, "none.dxf");

            var editor = new MLeaderStyleEditViewModel(document, "NEW", null);
            editor.OkCommand.Execute(null);

            DxfMLeaderStyle made = CadMLeaderStyleEditor.Find(document.Database, "NEW");
            Assert.Equal(4.0, made.TextHeight, 9);
            Assert.Equal(4.0, made.ArrowSize, 9);
        }
    }
}

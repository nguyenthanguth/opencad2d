using System.Linq;
using GeometryHelper.Dxf;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// A pan or a zoom with nothing selected writes the View rows of Properties anew and leaves the other rows as they are, where
    /// it built the whole panel again.
    /// </summary>
    public sealed class ViewRowsOnZoomTests
    {
        private static string ViewValue(MainViewModel model, string label) =>
            model.PropertyGroups.Single(g => g.Title == "View").Rows.Single(r => r.Label == label).Value;

        [Fact]
        public void AZoomWithNothingSelectedChangesTheViewRowsAndNoOtherRow()
        {
            var model = new MainViewModel();
            model.OpenDocument(CadDocument.From(CadTemplate.CreateMetric(), "zoom.dxf"));
            model.View.ZoomTo(new DisplayBox(0, 0, 100, 100), 0.0);
            model.NotifyViewChangedByUser();
            var groups = model.PropertyGroups;
            var height = groups.Single(g => g.Title == "View").Rows.Single(r => r.Label == "Height");
            string before = height.Value;
            var raised = 0;
            height.PropertyChanged += (s, e) => raised += e.PropertyName == "Value" ? 1 : 0;

            model.View.ZoomTo(new DisplayBox(1000, 2000, 1600, 2600), 0.0);
            model.NotifyViewChangedByUser();

            Assert.Same(groups, model.PropertyGroups);
            Assert.NotEqual(before, ViewValue(model, "Height"));
            Assert.Equal(1, raised);
            Assert.Equal("1300.0000", ViewValue(model, "Center X"));
            Assert.Equal("2300.0000", ViewValue(model, "Center Y"));
            Assert.Equal(
                (model.View.VisibleBox.Height).ToString("0.0000", System.Globalization.CultureInfo.InvariantCulture),
                ViewValue(model, "Height")
            );
        }
    }
}

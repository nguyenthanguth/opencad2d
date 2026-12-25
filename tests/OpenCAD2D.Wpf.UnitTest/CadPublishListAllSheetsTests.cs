using System.Collections.Generic;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>PUBLISHALLSHEETS: 1, AutoCAD's start, lists the sheets of every open drawing in the Publish dialog; 0 those of the current one.</summary>
    public sealed class CadPublishListAllSheetsTests
    {
        [Theory]
        [InlineData(1, new[] { "site-Model", "site-Layout1", "annex-Model", "annex-Layout1" })]
        [InlineData(0, new[] { "site-Model", "site-Layout1" })]
        public void TheDialogListsTheSheetsByPublishAllSheets(int all, string[] expected)
        {
            using (var folder = new TestFolder())
            {
                var model = new MainViewModel();
                Assert.True(model.Open(folder.Write("annex.dxf", CadTemplate.CreateMetric())));
                Assert.True(model.Open(folder.Write("site.dxf", CadTemplate.CreateMetric())));
                var listed = new List<string[]>();
                model.ShowPublish = dialog =>
                {
                    listed.Add(dialog.List.Sheets.Select(s => s.Name).ToArray());
                    dialog.List.Options.PublishTo = CadPublishTo.Pdf;
                    dialog.List.Options.OutputFolder = Path.Combine(folder.FullPath, "out");
                    return true;
                };
                model.Execute("PUBLISHALLSHEETS");
                model.Execute(all.ToString());

                // Twice: the second dialog opens on the options of the first and lists the same drawings.
                model.Execute("PUBLISH");
                model.Execute("PUBLISH");

                Assert.Equal(expected, listed[0]);
                Assert.Equal(expected, listed[1]);
            }
        }
    }
}

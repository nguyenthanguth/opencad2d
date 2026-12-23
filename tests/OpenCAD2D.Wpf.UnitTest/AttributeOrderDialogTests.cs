using System;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Windows;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>The Attribute Order dialog of BATTORDER over its command, with no window shown.</summary>
    public class AttributeOrderDialogTests
    {
        private static MainViewModel Edit()
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            var block = new DxfBlockTableRecord { Name = "DOOR", Origin = new GeoPoint3(0, 0, 0) };
            database.BlockTable.Add(block);

            foreach (string tag in new[] { "MARK", "WIDTH", "FIRE_RATING" })
            {
                block.AppendEntity(
                    new DxfAttributeDefinition(new GeoPoint3(0, 0, 0), "", tag, tag, null) { Height = 5 }
                );
            }

            var model = new MainViewModel();
            model.OpenDocument(CadDocument.From(database, "door.dxf"));
            model.Execute("-BEDIT");
            model.Execute("DOOR");
            return model;
        }

        private static string[] Tags(MainViewModel model) =>
            model.Document.Database.BlockTable["DOOR"].OfType<DxfAttributeDefinition>().Select(a => a.Tag).ToArray();

        [Fact]
        public void MoveDownAndOk_GiveTheBlockTheOrderShown_AndCancelNone()
        {
            MainViewModel model = Edit();
            model.ShowAttributeOrder = dialog => dialog.MoveDownCommand.Execute(null);

            model.StartCommand("BATTORDER");

            Assert.Equal(new[] { "MARK", "WIDTH", "FIRE_RATING" }, Tags(model));

            model.ShowAttributeOrder = dialog =>
            {
                Assert.False(dialog.MoveUpCommand.CanExecute(null));
                dialog.MoveDownCommand.Execute(null);
                Assert.Equal("MARK", dialog.Selected.Tag);
                Assert.Equal(new[] { "WIDTH", "MARK", "FIRE_RATING" }, dialog.Rows.Select(r => r.Tag));
                dialog.Ok();
            };
            model.StartCommand("BATTORDER");

            Assert.Equal(new[] { "WIDTH", "MARK", "FIRE_RATING" }, Tags(model));
        }

        [Fact]
        public void TheDialog_DrawsItsThreeTags()
        {
            Exception failure = null;
            var thread = WpfTestSync.NewThread(() =>
            {
                try
                {
                    MainViewModel model = Edit();
                    model.ShowAttributeOrder = dialog =>
                    {
                        dialog.Selected = dialog.Rows[1];
                        var window = new AttributeOrderWindow(dialog);
                        FrameworkElement body = window.Body;
                        window.Content = null;
                        body.Measure(new Size(310, 270));
                        body.Arrange(new Rect(0, 0, 310, 270));
                        body.DataContext = dialog;
                        body.UpdateLayout();
                        Assert.True(body.DesiredSize.Height > 100);
                    };
                    model.StartCommand("BATTORDER");
                }
                catch (Exception exception)
                {
                    failure = exception;
                }
            });
            thread.SetApartmentState(System.Threading.ApartmentState.STA);
            thread.Start();
            Assert.True(thread.Join(TimeSpan.FromSeconds(60)));

            if (failure != null)
            {
                ExceptionDispatchInfo.Capture(failure).Throw();
            }
        }
    }
}

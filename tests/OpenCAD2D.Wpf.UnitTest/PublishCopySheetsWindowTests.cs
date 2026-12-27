using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Packaging;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Copy Selected Sheets in the Publish dialog (design board PublishCopySheets): the list takes several sheets, the copies
    /// are chosen and the first one's name ready to edit, and Remove, Move Up and Move Down act on all the sheets chosen.
    /// </summary>
    public sealed class PublishCopySheetsWindowTests
    {
        private static PublishViewModel Model(TestFolder folder)
        {
            string path = Path.Combine(folder.FullPath, "Plan.dxf");
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), path);
            CadLayouts.Add(document, "A", "ISO A3", true);
            CadLayouts.Add(document, "B", "ISO A3", true);
            document.SaveAs(path);
            var list = new CadPublishList(document);
            list.AddCurrentDrawing();
            return new PublishViewModel(list);
        }

        private static string[] Names(PublishViewModel model) => model.Rows.Select(r => r.Name).ToArray();

        private static string[] Chosen(PublishViewModel model) => model.SelectedRows.Select(r => r.Name).ToArray();

        private static void Choose(PublishViewModel model, params string[] names) =>
            model.Select(model.Rows.Where(r => names.Contains(r.Name)).ToList());

        [Fact]
        public void TheCopiesAreChosenAndTheFirstIsReadyToRename()
        {
            using (var folder = new TestFolder())
            {
                PublishViewModel model = Model(folder);
                var edit = new List<string>();
                model.EditName = row => edit.Add(row.Name);
                Assert.False(model.CanCopy);

                Choose(model, "Plan-B", "Plan-Model");
                Assert.True(model.CanCopy);
                Assert.Equal(2, model.CopySelected());

                Assert.Equal(
                    new[] { "Plan-Model", "Plan-Model-Copy(1)", "Plan-Layout1", "Plan-A", "Plan-B", "Plan-B-Copy(1)" },
                    Names(model)
                );
                Assert.Equal(new[] { "Plan-Model-Copy(1)", "Plan-B-Copy(1)" }, Chosen(model));
                Assert.Equal(new[] { "Plan-Model-Copy(1)" }, edit);
                Assert.Equal("2 sheets copied, 6 sheets listed", model.Message);
                Assert.False(model.HasProblem);

                // The next thing done takes the words away.
                model.Remove();
                Assert.Equal("4 sheets listed", model.Message);
            }
        }

        [Fact]
        public void MoveUpAndDownTakeTheChosenSheetsAsBlocks()
        {
            using (var folder = new TestFolder())
            {
                PublishViewModel model = Model(folder);
                Choose(model, "Plan-Model", "Plan-A");
                Assert.True(model.CanMoveUp);

                // The first has nowhere to go; the other moves up.
                model.MoveUp();
                Assert.Equal(new[] { "Plan-Model", "Plan-A", "Plan-Layout1", "Plan-B" }, Names(model));
                Assert.False(model.CanMoveUp);
                Assert.True(model.CanMoveDown);
                model.MoveDown();
                Assert.Equal(new[] { "Plan-Layout1", "Plan-Model", "Plan-A", "Plan-B" }, Names(model));
                Assert.Equal(new[] { "Plan-Model", "Plan-A" }, Chosen(model));

                Choose(model, "Plan-B", "Plan-A");
                Assert.False(model.CanMoveDown);
            }
        }

        [Fact]
        public void RemoveTakesAllTheChosenSheetsAndSelectsTheOneAfterThem()
        {
            using (var folder = new TestFolder())
            {
                PublishViewModel model = Model(folder);
                Choose(model, "Plan-Layout1", "Plan-A");
                model.Remove();

                Assert.Equal(new[] { "Plan-Model", "Plan-B" }, Names(model));
                Assert.Equal(new[] { "Plan-B" }, Chosen(model));
                model.Selected = null;
                Assert.False(model.CanRemove);
                Assert.False(model.CanCopy);
            }
        }

        [Fact]
        public void TheWindowHasTheButtonAndItsListTakesSeveralSheets()
        {
            using (var folder = new TestFolder())
            {
                PublishViewModel model = Model(folder);
                TextWindowTextBoxTests.OnSta(() =>
                {
                    _ = PackUriHelper.UriSchemePack;
                    var window = new PublishWindow(model);

                    try
                    {
                        Assert.Equal(670.0, window.Height);
                        FrameworkElement body = window.Body;
                        object context = window.DataContext;
                        window.Content = null;
                        body.DataContext = context;
                        body.Measure(new Size(800, 670));
                        body.Arrange(new Rect(0, 0, 800, 670));
                        body.UpdateLayout();

                        Button copy = Descendants(body)
                            .OfType<Button>()
                            .Single(b => b.Content as string == "Copy Selected Sheets");
                        Assert.False(copy.IsEnabled);
                        ListBox sheets = Descendants(body).OfType<ListBox>().Single(l => l.Name == "Sheets");
                        Assert.Equal(SelectionMode.Extended, sheets.SelectionMode);

                        // What is chosen in the list is chosen in the model, and the other way round.
                        sheets.SelectedItems.Add(sheets.Items[1]);
                        sheets.SelectedItems.Add(sheets.Items[3]);
                        Assert.Equal(new[] { "Plan-Layout1", "Plan-B" }, Chosen(model));
                        Assert.True(copy.IsEnabled);
                        model.CopySelected();
                        Assert.Equal(
                            new[] { "Plan-Layout1-Copy(1)", "Plan-B-Copy(1)" },
                            sheets.SelectedItems.Cast<PublishSheetRow>().Select(r => r.Name)
                        );
                        Assert.Contains(sheets.ContextMenu.Items.OfType<MenuItem>(), i =>
                            i.Header as string == "Copy Selected Sheets"
                        );
                    }
                    finally
                    {
                        window.Close();
                    }
                });
            }
        }

        private static IEnumerable<DependencyObject> Descendants(DependencyObject parent)
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            {
                DependencyObject child = VisualTreeHelper.GetChild(parent, i);
                yield return child;

                foreach (DependencyObject below in Descendants(child))
                {
                    yield return below;
                }
            }
        }
    }
}

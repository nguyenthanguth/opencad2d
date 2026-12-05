using System;
using System.Collections.Generic;
using System.IO.Packaging;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Quick Properties rows per object kind (U78-10): AutoCAD's CUIX lists in their own order, attributes and dynamic
    /// properties appended on block references, General fallback for mixed selections and unknown kinds, switching the
    /// selection combo, and the window's 12-row scroll cap, collapse to N rows + 12-high grip, and hover unroll/roll-up.
    /// </summary>
    public sealed class QuickPropertiesKindsTests
    {
        private static MainViewModel Open(TestFolder folder, DxfDatabase db)
        {
            var model = new MainViewModel();
            Assert.True(model.Open(folder.Write("qp-kinds.dxf", db)));
            model.QuickPropertiesMode = 1;
            return model;
        }

        private static string[] RowLabels(MainViewModel model) =>
            model.QuickPropertyRows.Select(r => r.Label).ToArray();

        private static void OnSta(Action action)
        {
            Exception failure = null;
            var thread = new Thread(() =>
            {
                try
                {
                    action();
                }
                catch (Exception ex)
                {
                    failure = ex;
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();

            if (failure != null)
            {
                throw new InvalidOperationException("STA test failed.", failure);
            }
        }

        private static void Layout(FrameworkElement element, double width, double height)
        {
            element.Measure(new Size(width, height));
            element.Arrange(new Rect(0, 0, width, height));
            element.UpdateLayout();
        }

        private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
        {
            int count = VisualTreeHelper.GetChildrenCount(root);

            for (int i = 0; i < count; i++)
            {
                DependencyObject child = VisualTreeHelper.GetChild(root, i);
                yield return child;

                foreach (DependencyObject grand in Descendants(child))
                {
                    yield return grand;
                }
            }
        }

        [Fact]
        public void Line_ShowsColorLayerLinetypeLengthInOrder()
        {
            using (var folder = new TestFolder())
            {
                DxfDatabase db = CadTemplate.CreateMetric();
                var line = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0));
                db.ModelSpace.AppendEntity(line);
                MainViewModel model = Open(folder, db);

                model.Document.Selection.Set(new[] { line.Handle });

                Assert.True(model.IsQuickPropertiesShown);
                Assert.Equal(new[] { "Color", "Layer", "Linetype", "Length" }, RowLabels(model));
            }
        }

        [Fact]
        public void Circle_ShowsNineLabelsInOrder_AndEditsTypedRadius()
        {
            using (var folder = new TestFolder())
            {
                DxfDatabase db = CadTemplate.CreateMetric();
                var circle = new DxfCircle(new GeoPoint3(10, 20, 0), GeoVector3.ZAxis, 25);
                db.ModelSpace.AppendEntity(circle);
                MainViewModel model = Open(folder, db);

                model.Document.Selection.Set(new[] { circle.Handle });

                Assert.Equal(
                    new[]
                    {
                        "Color",
                        "Layer",
                        "Linetype",
                        "Center X",
                        "Center Y",
                        "Radius",
                        "Diameter",
                        "Circumference",
                        "Area",
                    },
                    RowLabels(model)
                );

                PropertyRowViewModel radius = model.QuickPropertyRows.Single(r => r.Label == "Radius");
                Assert.True(radius.IsTyped);
                radius.Value = "40";
                Assert.Equal(40.0, model.Document.ModelSpace.Block.OfType<DxfCircle>().Single().Radius, 6);
            }
        }

        [Fact]
        public void TextNonAnnotative_OmitsAnnotativeOnlyRows_AndAnnotativeMText_IncludesAnnotativeScale()
        {
            using (var folder = new TestFolder())
            {
                DxfDatabase db = CadTemplate.CreateMetric();
                db.Cannoscale = "1:50";
                var text = new DxfDBText
                {
                    Position = new GeoPoint3(0, 0, 0),
                    TextString = "Note",
                    Height = 2.5,
                };
                var mtext = new DxfMText
                {
                    Location = new GeoPoint3(0, 20, 0),
                    Contents = "Title",
                    TextHeight = 5.0,
                };
                db.ModelSpace.AppendEntity(text);
                db.ModelSpace.AppendEntity(mtext);
                MainViewModel model = Open(folder, db);

                string textHandle = model.Document.ModelSpace.Block.OfType<DxfDBText>().Single().Handle;
                string mtextHandle = model.Document.ModelSpace.Block.OfType<DxfMText>().Single().Handle;
                Assert.True(
                    CadPropertyEditor.Set(model.Document, new[] { mtextHandle }, "Annotative", "Yes").Succeeded
                );

                model.Document.Selection.Set(new[] { textHandle });
                string[] textLabels = RowLabels(model);
                Assert.DoesNotContain("Paper text height", textLabels);
                Assert.DoesNotContain("Annotative scale", textLabels);
                Assert.Equal(new[] { "Layer", "Contents", "Style", "Annotative", "Height", "Rotation" }, textLabels);

                model.Document.Selection.Set(new[] { mtextHandle });
                string[] mtextLabels = RowLabels(model);
                Assert.Contains("Annotative scale", mtextLabels);
                Assert.Equal(
                    new[]
                    {
                        "Layer",
                        "Contents",
                        "Style",
                        "Annotative",
                        "Annotative scale",
                        "Justify",
                        "Text height",
                        "Rotation",
                    },
                    mtextLabels
                );
            }
        }

        [Fact]
        public void RotatedDimension_HasNoColorOrLayerRow()
        {
            using (var folder = new TestFolder())
            {
                DxfDatabase db = CadTemplate.CreateMetric();
                MainViewModel model = Open(folder, db);
                model.Execute("DIMLINEAR");
                model.Execute("0,0");
                model.Execute("100,0");
                model.Execute("50,20");
                string handle = Assert.Single(model.Document.Database.ModelSpace.OfType<DxfRotatedDimension>()).Handle;

                model.Document.Selection.Set(new[] { handle });

                string[] labels = RowLabels(model);
                Assert.DoesNotContain("Color", labels);
                Assert.DoesNotContain("Layer", labels);
                Assert.Equal(new[] { "Dim style", "Annotative", "Measurement", "Text override" }, labels);
            }
        }

        [Fact]
        public void BlockReference_EndsWithAttributesInBlockOrder_ThenDynamicProperties()
        {
            using (var folder = new TestFolder())
            {
                DxfDatabase db = CadTemplate.CreateMetric();
                var block = new DxfBlockTableRecord { Name = "DOOR_TAG", Origin = new GeoPoint3(0, 0, 0) };
                db.BlockTable.Add(block);
                var leaf = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0));
                block.AppendEntity(leaf);
                DxfBlockLinearParameter width = block.AddLinearParameter(
                    "Width",
                    null,
                    new GeoPoint3(0, 0, 0),
                    new GeoPoint3(100, 0, 0),
                    -20,
                    DxfBlockParameterValueSet.List(new[] { 100.0, 150.0, 200.0 })
                );
                block.AddStretchAction(width, new GeoPoint2(90, -10), new GeoPoint2(110, 10), new[] { leaf });

                var insert = new DxfBlockReference(new GeoPoint3(0, 0, 0), block);
                insert.AttributeCollection.AppendAttribute(
                    new DxfAttributeReference(new GeoPoint3(0, 0, 0), "D-101", "MARK", null) { Height = 2.5 }
                );
                insert.AttributeCollection.AppendAttribute(
                    new DxfAttributeReference(new GeoPoint3(0, -5, 0), "60 min", "FIRE", null) { Height = 2.5 }
                );
                db.ModelSpace.AppendEntity(insert);

                MainViewModel model = Open(folder, db);
                string handle = model.Document.ModelSpace.Block.OfType<DxfBlockReference>().Single().Handle;
                model.Document.Selection.Set(new[] { handle });

                Assert.Equal(new[] { "Layer", "Name", "Rotation", "MARK", "FIRE", "Width" }, RowLabels(model));
            }
        }

        [Fact]
        public void MixedSelection_ShowsGeneral_AndChoosingCircleInCombo_ShowsCircleList()
        {
            using (var folder = new TestFolder())
            {
                DxfDatabase db = CadTemplate.CreateMetric();
                var line = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0));
                var circle = new DxfCircle(new GeoPoint3(50, 50, 0), GeoVector3.ZAxis, 20);
                db.ModelSpace.AppendEntity(line);
                db.ModelSpace.AppendEntity(circle);
                MainViewModel model = Open(folder, db);

                string lineHandle = model.Document.ModelSpace.Block.OfType<DxfLine>().Single().Handle;
                string circleHandle = model.Document.ModelSpace.Block.OfType<DxfCircle>().Single().Handle;
                model.Document.Selection.Set(new[] { lineHandle, circleHandle });

                Assert.Equal("All (2)", model.SelectedKind);
                Assert.Equal(new[] { "Color", "Layer" }, RowLabels(model));

                model.SelectedKind = "Circle (1)";
                Assert.Equal(
                    new[]
                    {
                        "Color",
                        "Layer",
                        "Linetype",
                        "Center X",
                        "Center Y",
                        "Radius",
                        "Diameter",
                        "Circumference",
                        "Area",
                    },
                    RowLabels(model)
                );
            }
        }

        [Fact]
        public void UnknownKindXline_FallsBackToGeneralColorAndLayer()
        {
            using (var folder = new TestFolder())
            {
                DxfDatabase db = CadTemplate.CreateMetric();
                var xline = new DxfXline { BasePoint = new GeoPoint3(0, 0, 0), UnitDir = new GeoVector3(1, 0, 0) };
                db.ModelSpace.AppendEntity(xline);
                MainViewModel model = Open(folder, db);

                model.Document.Selection.Set(new[] { xline.Handle });

                Assert.Equal(new[] { "Color", "Layer" }, RowLabels(model));
            }
        }

        [Fact]
        public void OtherKinds_MatchPropertiesLabelsInCuixOrder()
        {
            using (var folder = new TestFolder())
            {
                DxfDatabase db = CadTemplate.CreateMetric();
                var arc = new DxfArc(new GeoPoint3(0, 0, 0), GeoVector3.ZAxis, 20, 0, Math.PI / 2);
                var poly = new DxfPolyline();
                poly.AddVertexAt(0, new GeoPoint2(0, 0), 0, 0, 0);
                poly.AddVertexAt(1, new GeoPoint2(50, 0), 0, 0, 0);
                var attdef = new DxfAttributeDefinition
                {
                    Position = new GeoPoint3(0, 10, 0),
                    Tag = "CODE",
                    Prompt = "Enter code",
                    TextString = "A1",
                    Height = 2.5,
                };
                db.ModelSpace.AppendEntity(arc);
                db.ModelSpace.AppendEntity(poly);
                db.ModelSpace.AppendEntity(attdef);
                MainViewModel model = Open(folder, db);
                string polyHandle = model.Document.ModelSpace.Block.OfType<DxfPolyline>().Single().Handle;
                model.Execute("RECTANG");
                model.Execute("0,0");
                model.Execute("10,10");
                model.Execute("-HATCH");
                model.Execute("S");
                model.Execute("L");
                model.Execute(string.Empty);
                model.Execute(string.Empty);
                Assert.False(model.IsCommandRunning);

                model.Document.Selection.Set(
                    new[] { model.Document.ModelSpace.Block.OfType<DxfArc>().Single().Handle }
                );
                Assert.Equal(
                    new[] { "Color", "Layer", "Linetype", "Center X", "Center Y", "Radius" },
                    RowLabels(model)
                );

                model.Document.Selection.Set(new[] { polyHandle });
                Assert.Equal(new[] { "Color", "Layer", "Linetype", "Global width", "Closed" }, RowLabels(model));

                model.Document.Selection.Set(
                    new[] { model.Document.ModelSpace.Block.OfType<DxfAttributeDefinition>().Single().Handle }
                );
                Assert.Equal(
                    new[] { "Color", "Layer", "Tag", "Prompt", "Contents", "Style", "Height" },
                    RowLabels(model)
                );

                model.Document.Selection.Set(
                    new[] { model.Document.ModelSpace.Block.OfType<DxfHatch>().Single().Handle }
                );
                Assert.Equal(
                    new[]
                    {
                        "Color",
                        "Layer",
                        "Type",
                        "Pattern name",
                        "Annotative",
                        "Angle",
                        "Scale",
                        "Associative",
                        "Background color",
                    },
                    RowLabels(model)
                );
            }
        }

        [Fact]
        public void QuickPropertiesWindow_CollapsesToMinRowsWithGrip_UnrollsOnHover_AndScrollsPastTwelveRows()
        {
            using (var folder = new TestFolder())
            {
                OnSta(() =>
                {
                    _ = PackUriHelper.UriSchemePack;
                    DxfDatabase db = CadTemplate.CreateMetric();
                    var circle = new DxfCircle(new GeoPoint3(0, 0, 0), GeoVector3.ZAxis, 25);
                    var xline = new DxfXline { BasePoint = new GeoPoint3(0, 0, 0), UnitDir = new GeoVector3(1, 0, 0) };

                    var block = new DxfBlockTableRecord { Name = "MANY_ATTRS", Origin = new GeoPoint3(0, 0, 0) };
                    db.BlockTable.Add(block);
                    block.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)));
                    var insert = new DxfBlockReference(new GeoPoint3(0, 0, 0), block);

                    for (int i = 1; i <= 12; i++)
                    {
                        insert.AttributeCollection.AppendAttribute(
                            new DxfAttributeReference(new GeoPoint3(0, i * 5, 0), "V" + i, "TAG" + i, null)
                            {
                                Height = 2.5,
                            }
                        );
                    }

                    db.ModelSpace.AppendEntity(circle);
                    db.ModelSpace.AppendEntity(xline);
                    db.ModelSpace.AppendEntity(insert);

                    MainViewModel model = Open(folder, db);
                    string circleHandle = model.Document.ModelSpace.Block.OfType<DxfCircle>().Single().Handle;
                    string xlineHandle = model.Document.ModelSpace.Block.OfType<DxfXline>().Single().Handle;
                    string blockHandle = model.Document.ModelSpace.Block.OfType<DxfBlockReference>().Single().Handle;

                    model.Document.Selection.Set(new[] { circleHandle });
                    var window = new QuickPropertiesWindow(model);
                    Assert.Equal(240.0, window.Width);

                    var body = (FrameworkElement)window.Content;
                    window.Content = null;
                    body.DataContext = window.DataContext;
                    Layout(body, 240, 600);

                    // Default settings: Collapse = true, MinRows = 3 -> 9-row Circle collapses to 3 rows + 12-high grip.
                    Assert.True(window.IsCollapsed);
                    Assert.True(window.IsGripShown);
                    Assert.Equal(new[] { "Color", "Layer", "Linetype" }, window.DisplayedRows.Select(r => r.Label));

                    // MouseEnter unrolls all 9 rows and hides the grip; Radius is an editable TextBox.
                    window.OnHoverEnter();
                    Layout(body, 240, 600);
                    Assert.False(window.IsCollapsed);
                    Assert.False(window.IsGripShown);
                    Assert.Equal(9, window.DisplayedRows.Count);
                    TextBox radiusBox = Descendants(body)
                        .OfType<TextBox>()
                        .Single(tb => "Radius".Equals(AutomationProperties.GetName(tb)));
                    Assert.Equal(Visibility.Visible, radiusBox.Visibility);

                    // MouseLeave + 1 s timer tick rolls back up to 3 rows + grip.
                    window.OnHoverLeave();
                    window.CompleteCollapseDelay();
                    Assert.True(window.IsCollapsed);
                    Assert.True(window.IsGripShown);
                    Assert.Equal(3, window.DisplayedRows.Count);

                    // Collapse disabled: shows all rows with no grip.
                    GlobalSettings noCollapse = model.Settings.Clone();
                    noCollapse.QuickPropertiesCollapse = false;
                    model.ApplySettings(noCollapse);
                    Assert.False(window.IsCollapsed);
                    Assert.False(window.IsGripShown);
                    Assert.Equal(9, window.DisplayedRows.Count);

                    // More than 12 rows (3 block rows + 12 attributes = 15 rows): capped at 12 * 22 = 264 and scrolls.
                    model.Document.Selection.Set(new[] { blockHandle });
                    Layout(body, 240, 600);
                    ItemsControl rowsList = Descendants(body)
                        .OfType<ItemsControl>()
                        .Single(ic => ic.Name == "RowsList");
                    Assert.Equal(264.0, rowsList.MaxHeight);
                    ScrollViewer scroller = Descendants(rowsList).OfType<ScrollViewer>().First();
                    Assert.True(scroller.ScrollableHeight > 0);

                    // Re-enable collapse: a 2-row General selection (<= 3) does not collapse and shows no grip.
                    GlobalSettings withCollapse = model.Settings.Clone();
                    withCollapse.QuickPropertiesCollapse = true;
                    withCollapse.QuickPropertiesMinRows = 3;
                    model.ApplySettings(withCollapse);
                    model.Document.Selection.Set(new[] { xlineHandle });
                    Assert.False(window.IsCollapsed);
                    Assert.False(window.IsGripShown);
                    Assert.Equal(2, window.DisplayedRows.Count);

                    window.Close();
                });
            }
        }
    }
}

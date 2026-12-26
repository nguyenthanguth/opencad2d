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
            var thread = WpfTestSync.NewThread(() =>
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
            WpfTestSync.JoinOrFail(thread);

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
        public void TextNonAnnotative_HasNoPaperTextHeight_AndAnnotativeMText_HasPaperAndModelTextHeight()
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
                var annoText = new DxfDBText
                {
                    Position = new GeoPoint3(0, 10, 0),
                    TextString = "AnnoNote",
                    Height = 125.0,
                };
                var mtext = new DxfMText
                {
                    Location = new GeoPoint3(0, 20, 0),
                    Contents = "Title",
                    TextHeight = 125.0,
                };
                db.ModelSpace.AppendEntity(text);
                db.ModelSpace.AppendEntity(annoText);
                db.ModelSpace.AppendEntity(mtext);
                MainViewModel model = Open(folder, db);

                DxfDBText[] texts = model.Document.ModelSpace.Block.OfType<DxfDBText>().ToArray();
                string textHandle = texts.Single(t => t.TextString == "Note").Handle;
                string annoTextHandle = texts.Single(t => t.TextString == "AnnoNote").Handle;
                string mtextHandle = model.Document.ModelSpace.Block.OfType<DxfMText>().Single().Handle;
                Assert.True(
                    CadPropertyEditor.Set(model.Document, new[] { annoTextHandle }, "Annotative", "Yes").Succeeded
                );
                Assert.True(
                    CadPropertyEditor.Set(model.Document, new[] { mtextHandle }, "Annotative", "Yes").Succeeded
                );

                // Spec test: Text non-annotative has no Paper text height.
                model.Document.Selection.Set(new[] { textHandle });
                string[] textLabels = RowLabels(model);
                Assert.DoesNotContain("Paper text height", textLabels);
                Assert.DoesNotContain("Model text height", textLabels);
                Assert.DoesNotContain("Annotative scale", textLabels);
                Assert.Equal(
                    new[] { "Layer", "Contents", "Style", "Annotative", "Justify", "Height", "Rotation" },
                    textLabels
                );

                // Spec test: MText annotative has Paper text height (and Model text height, no Text height).
                model.Document.Selection.Set(new[] { mtextHandle });
                string[] mtextLabels = RowLabels(model);
                Assert.Contains("Paper text height", mtextLabels);
                Assert.Contains("Model text height", mtextLabels);
                Assert.DoesNotContain("Text height", mtextLabels);
                Assert.Equal(
                    new[]
                    {
                        "Layer",
                        "Contents",
                        "Style",
                        "Annotative",
                        "Annotative scale",
                        "Justify",
                        "Paper text height",
                        "Model text height",
                        "Rotation",
                    },
                    mtextLabels
                );
                Assert.Equal("2.5000", model.QuickPropertyRows.Single(r => r.Label == "Paper text height").Value);
                Assert.Equal("125.0000", model.QuickPropertyRows.Single(r => r.Label == "Model text height").Value);

                // Annotative Text also has Paper text height and Model text height, and no plain Height.
                model.Document.Selection.Set(new[] { annoTextHandle });
                string[] annoTextLabels = RowLabels(model);
                Assert.Equal(
                    new[]
                    {
                        "Layer",
                        "Contents",
                        "Style",
                        "Annotative",
                        "Annotative scale",
                        "Justify",
                        "Paper text height",
                        "Model text height",
                        "Rotation",
                    },
                    annoTextLabels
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
                Assert.Equal(
                    new[] { "Associative", "Dim style", "Annotative", "Measurement", "Text override" },
                    labels
                );
            }
        }

        [Fact]
        public void BlockReference_ShowsDynamicPropertiesBeforeAttributesInBlockOrder()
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

                Assert.Equal(new[] { "Layer", "Name", "Rotation", "Width", "MARK", "FIRE" }, RowLabels(model));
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
                    Assert.True(CommitOnEnter.GetEnabled(radiusBox));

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

        [Fact]
        public void Spline_ShowsMethodBeforeClosed_InCuixOrder()
        {
            using (var folder = new TestFolder())
            {
                DxfDatabase db = CadTemplate.CreateMetric();
                var spline = new DxfSpline();
                db.ModelSpace.AppendEntity(spline);
                spline.FitData = new DxfFitData(
                    new[]
                    {
                        new GeoPoint3(0, 0, 0),
                        new GeoPoint3(10, 10, 0),
                        new GeoPoint3(20, 0, 0),
                        new GeoPoint3(30, 10, 0),
                    },
                    3,
                    0.0
                );
                MainViewModel model = Open(folder, db);

                string handle = model.Document.ModelSpace.Block.OfType<DxfSpline>().Single().Handle;
                model.Document.Selection.Set(new[] { handle });

                Assert.Equal(
                    new[] { "Color", "Layer", "Linetype", "Knot parameterization", "CV frame", "Method", "Closed" },
                    QuickPropertyLists.For("Spline")
                );
                Assert.Equal(
                    new[] { "Color", "Layer", "Linetype", "Knot parameterization", "Method", "Closed" },
                    RowLabels(model)
                );
            }
        }

        [Fact]
        public void Viewport_ShowsVisualStyle_AndShadePlotWhenPresent()
        {
            using (var folder = new TestFolder())
            {
                DxfDatabase db = CadTemplate.CreateMetric();
                DxfLayout layout = db.Layouts.First(l => l.LayoutName == "Layout1");
                layout.Initialize();
                var viewport = new DxfViewport
                {
                    CenterPoint = new GeoPoint3(150, 100, 0),
                    Width = 200,
                    Height = 150,
                    ViewHeight = 3000,
                    ViewCenter = new GeoPoint2(0, 0),
                };
                layout.BlockTableRecord.AppendEntity(viewport);
                viewport.On = true;

                MainViewModel model = Open(folder, db);
                CadSpace paper = model.Document.Spaces.First(s => !s.IsModel);
                model.SelectSpace(paper);
                string handle = paper.Block.OfType<DxfViewport>().Last().Handle;
                model.Document.Selection.Set(new[] { handle });

                Assert.Equal(
                    new[]
                    {
                        "Layer",
                        "Display locked",
                        "Annotation scale",
                        "Standard scale",
                        "Custom scale",
                        "Layer property overrides",
                        "Visual style",
                        "Shade plot",
                    },
                    RowLabels(model)
                );

                var withShadePlot = new List<PropertyGroupViewModel>(model.PropertyGroups)
                {
                    new PropertyGroupViewModel(
                        "MiscExtra",
                        new[]
                        {
                            new PropertyRowViewModel(
                                new CadPropertyRow("Shade plot", "As Displayed", true),
                                null,
                                null
                            ),
                        }
                    ),
                };
                Assert.Equal(
                    new[]
                    {
                        "Layer",
                        "Display locked",
                        "Annotation scale",
                        "Standard scale",
                        "Custom scale",
                        "Layer property overrides",
                        "Visual style",
                        "Shade plot",
                    },
                    QuickPropertyLists.SelectRows("Viewport", withShadePlot).Select(r => r.Label).ToArray()
                );
            }
        }

        [Fact]
        public void TextAndMText_IncludeMatchOrientationToLayout_AndTextJustify_OnlyWhenPropertiesHasRow()
        {
            using (var folder = new TestFolder())
            {
                DxfDatabase db = CadTemplate.CreateMetric();
                var text = new DxfDBText
                {
                    Position = new GeoPoint3(0, 0, 0),
                    TextString = "Label",
                    Height = 2.5,
                };
                var mtext = new DxfMText
                {
                    Location = new GeoPoint3(0, 20, 0),
                    Contents = "Note",
                    TextHeight = 5.0,
                };
                db.ModelSpace.AppendEntity(text);
                db.ModelSpace.AppendEntity(mtext);
                MainViewModel model = Open(folder, db);

                string textHandle = model.Document.ModelSpace.Block.OfType<DxfDBText>().Single().Handle;
                string mtextHandle = model.Document.ModelSpace.Block.OfType<DxfMText>().Single().Handle;

                // Properties has a Text Justify row but no "Match orientation to layout" row, so only Justify appears.
                model.Document.Selection.Set(new[] { textHandle });
                Assert.DoesNotContain("Match orientation to layout", RowLabels(model));
                Assert.Contains("Justify", RowLabels(model));

                var textWithExtras = new List<PropertyGroupViewModel>(model.PropertyGroups)
                {
                    new PropertyGroupViewModel(
                        "TextExtras",
                        new[]
                        {
                            new PropertyRowViewModel(new CadPropertyRow("Justify", "Left", false), null, null),
                            new PropertyRowViewModel(
                                new CadPropertyRow("Match orientation to layout", "No", false),
                                null,
                                null
                            ),
                        }
                    ),
                };
                Assert.Equal(
                    new[]
                    {
                        "Layer",
                        "Contents",
                        "Style",
                        "Annotative",
                        "Justify",
                        "Height",
                        "Match orientation to layout",
                        "Rotation",
                    },
                    QuickPropertyLists.SelectRows("Text", textWithExtras).Select(r => r.Label).ToArray()
                );

                model.Document.Selection.Set(new[] { mtextHandle });
                Assert.DoesNotContain("Match orientation to layout", RowLabels(model));

                var mtextWithExtras = new List<PropertyGroupViewModel>(model.PropertyGroups)
                {
                    new PropertyGroupViewModel(
                        "TextExtras",
                        new[]
                        {
                            new PropertyRowViewModel(
                                new CadPropertyRow("Match orientation to layout", "No", false),
                                null,
                                null
                            ),
                        }
                    ),
                };
                Assert.Equal(
                    new[]
                    {
                        "Layer",
                        "Contents",
                        "Style",
                        "Annotative",
                        "Justify",
                        "Text height",
                        "Match orientation to layout",
                        "Rotation",
                    },
                    QuickPropertyLists.SelectRows("MText", mtextWithExtras).Select(r => r.Label).ToArray()
                );
            }
        }

        [Fact]
        public void Point3AngularDimension_IncludesColorAndLayer_WhileTwoLineAngularDimensionOmitsThem()
        {
            using (var folder = new TestFolder())
            {
                DxfDatabase db = CadTemplate.CreateMetric();
                var line = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0));
                var threePoint = new DxfPoint3AngularDimension(
                    new GeoPoint3(0, 0, 0),
                    new GeoPoint3(100, 0, 0),
                    new GeoPoint3(0, 100, 0),
                    new GeoPoint3(40, 40, 0),
                    string.Empty,
                    null
                );
                var twoLine = new DxfLineAngularDimension2(
                    new GeoPoint3(200, 0, 0),
                    new GeoPoint3(300, 0, 0),
                    new GeoPoint3(200, 0, 0),
                    new GeoPoint3(260, 80, 0),
                    new GeoPoint3(260, 30, 0),
                    string.Empty,
                    null
                );
                db.ModelSpace.AppendEntity(line);
                var threePointBlock = new DxfBlockTableRecord { Name = "*D" };
                db.BlockTable.Add(threePointBlock);
                threePoint.DimBlock = threePointBlock;
                db.ModelSpace.AppendEntity(threePoint);
                var twoLineBlock = new DxfBlockTableRecord { Name = "*D" };
                db.BlockTable.Add(twoLineBlock);
                twoLine.DimBlock = twoLineBlock;
                db.ModelSpace.AppendEntity(twoLine);

                MainViewModel model = Open(folder, db);
                string lineHandle = model.Document.ModelSpace.Block.OfType<DxfLine>().Single().Handle;
                string threePointHandle = model
                    .Document.ModelSpace.Block.OfType<DxfPoint3AngularDimension>()
                    .Single()
                    .Handle;
                string twoLineHandle = model
                    .Document.ModelSpace.Block.OfType<DxfLineAngularDimension2>()
                    .Single()
                    .Handle;

                model.Document.Selection.Set(new[] { threePointHandle });
                Assert.Equal(
                    new[]
                    {
                        "Color",
                        "Layer",
                        "Associative",
                        "Dim style",
                        "Annotative",
                        "Measurement",
                        "Text override",
                    },
                    RowLabels(model)
                );

                model.Document.Selection.Set(new[] { twoLineHandle });
                Assert.Equal(
                    new[] { "Associative", "Dim style", "Annotative", "Measurement", "Text override" },
                    RowLabels(model)
                );

                // Choosing Angular Dimension in a mixed selection of a Line + 3-point angular dimension still shows Color and Layer.
                model.Document.Selection.Set(new[] { lineHandle, threePointHandle });
                Assert.Equal(new[] { "Color", "Layer" }, RowLabels(model));
                model.SelectedKind = "Angular Dimension (1)";
                Assert.Equal(
                    new[]
                    {
                        "Color",
                        "Layer",
                        "Associative",
                        "Dim style",
                        "Annotative",
                        "Measurement",
                        "Text override",
                    },
                    RowLabels(model)
                );
            }
        }

        [Fact]
        public void HoverOverShortPanel_StartsRollUpTimer_SoSubsequentTallSelectionCollapses()
        {
            using (var folder = new TestFolder())
            {
                OnSta(() =>
                {
                    _ = PackUriHelper.UriSchemePack;
                    DxfDatabase db = CadTemplate.CreateMetric();
                    var xline = new DxfXline { BasePoint = new GeoPoint3(0, 0, 0), UnitDir = new GeoVector3(1, 0, 0) };
                    var circle = new DxfCircle(new GeoPoint3(0, 0, 0), GeoVector3.ZAxis, 25);
                    db.ModelSpace.AppendEntity(xline);
                    db.ModelSpace.AppendEntity(circle);

                    MainViewModel model = Open(folder, db);
                    string xlineHandle = model.Document.ModelSpace.Block.OfType<DxfXline>().Single().Handle;
                    string circleHandle = model.Document.ModelSpace.Block.OfType<DxfCircle>().Single().Handle;

                    // Start with a 2-row Xline (CanCollapse is false), hover over the panel, then leave.
                    model.Document.Selection.Set(new[] { xlineHandle });
                    var window = new QuickPropertiesWindow(model);
                    window.OnHoverEnter();
                    window.OnHoverLeave();

                    // The roll-up timer must still start so _isExpanded cannot stick when a taller object is picked next.
                    Assert.True(window.IsCollapseTimerRunning);
                    window.CompleteCollapseDelay();
                    Assert.False(window.IsCollapseTimerRunning);

                    // Selecting a 9-row Circle while the panel stays open opens collapsed to 3 rows with its grip.
                    model.Document.Selection.Set(new[] { circleHandle });
                    Assert.True(model.IsQuickPropertiesShown);
                    Assert.True(window.IsCollapsed);
                    Assert.True(window.IsGripShown);
                    Assert.Equal(3, window.DisplayedRows.Count);

                    window.Close();
                });
            }
        }

        [Fact]
        public void RefreshRowsWhileVisible_ClampsGrowingPanelToMonitorWorkArea()
        {
            using (var folder = new TestFolder())
            {
                OnSta(() =>
                {
                    _ = PackUriHelper.UriSchemePack;
                    DxfDatabase db = CadTemplate.CreateMetric();
                    var xline = new DxfXline { BasePoint = new GeoPoint3(0, 0, 0), UnitDir = new GeoVector3(1, 0, 0) };
                    var circle = new DxfCircle(new GeoPoint3(0, 0, 0), GeoVector3.ZAxis, 25);
                    db.ModelSpace.AppendEntity(xline);
                    db.ModelSpace.AppendEntity(circle);

                    MainViewModel model = Open(folder, db);
                    GlobalSettings noCollapse = model.Settings.Clone();
                    noCollapse.QuickPropertiesCollapse = false;
                    model.ApplySettings(noCollapse);

                    string xlineHandle = model.Document.ModelSpace.Block.OfType<DxfXline>().Single().Handle;
                    string circleHandle = model.Document.ModelSpace.Block.OfType<DxfCircle>().Single().Handle;

                    model.Document.Selection.Set(new[] { xlineHandle });
                    var window = new QuickPropertiesWindow(model);
                    var workArea = new Rect(0, 0, 1280, 720);
                    window.Left = 100;
                    window.Top = 640;
                    window.VisibleWorkArea = () => workArea;

                    model.Document.Selection.Set(new[] { circleHandle });
                    Assert.Equal(9, window.DisplayedRows.Count);
                    Assert.True(window.Top < 640, "Expected growing panel to clamp upward, got Top=" + window.Top);
                    Assert.True(
                        window.Top + window.Body.DesiredSize.Height <= workArea.Bottom + 0.001,
                        "Expected panel bottom within workArea.Bottom"
                    );

                    window.Close();
                });
            }
        }
    }
}

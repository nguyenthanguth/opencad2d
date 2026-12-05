using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// General rows of the Properties panel (Color, Layer, Linetype, Linetype scale, Plot style, Lineweight, Transparency,
    /// Hyperlink, Thickness) and <see cref="CadPropertyRow.VariesText"/> (<c>*VARIES*</c>, as AutoCAD 2021 writes it) when
    /// several objects are selected, with every edit applied to all selected objects as one undo step.
    /// </summary>
    public sealed class PropertiesGeneralVariesTests
    {
        private static CadPropertyRow Row(CadSelectionInfo info, string group, string label) =>
            info.Groups.Single(g => g.Title == group).Rows.Single(r => r.Label == label);

        private static string[] Labels(CadSelectionInfo info, string group) =>
            info.Groups.Single(g => g.Title == group).Rows.Select(r => r.Label).ToArray();

        [Fact]
        public void VariesTextMatchesAutoCad2021()
        {
            Assert.Equal("*VARIES*", CadPropertyRow.VariesText);
        }

        [Fact]
        public void GeneralRowsOfALineAndAnMTextFollowAutoCadOrder_ThicknessOnlyOnKindsThatHaveOne()
        {
            CadDocument document = Blank();
            var line = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0))
            {
                Thickness = 5.0,
                Transparency = new DxfTransparency(127),
            };
            line.Hyperlinks.Add(CadHyperlinks.Make("https://example.com/a", string.Empty, "Detail A"));
            document.Database.ModelSpace.AppendEntity(line);

            var mtext = new DxfMText
            {
                Location = new GeoPoint3(0, 20, 0),
                TextHeight = 5.0,
                Contents = "Note",
            };
            document.Database.ModelSpace.AppendEntity(mtext);

            CadSelectionInfo lineInfo = CadProperties.Describe(document, null, new[] { line.Handle });
            Assert.Equal(
                new[]
                {
                    "Color",
                    "Layer",
                    "Linetype",
                    "Linetype scale",
                    "Plot style",
                    "Lineweight",
                    "Transparency",
                    "Hyperlink",
                    "Thickness",
                },
                Labels(lineInfo, "General")
            );
            Assert.Equal("ByColor", Row(lineInfo, "General", "Plot style").Value);
            Assert.True(Row(lineInfo, "General", "Plot style").IsReadOnly);
            Assert.Equal("50", Row(lineInfo, "General", "Transparency").Value);
            Assert.Equal("Detail A", Row(lineInfo, "General", "Hyperlink").Value);
            Assert.Equal("5.0000", Row(lineInfo, "General", "Thickness").Value);

            CadSelectionInfo mtextInfo = CadProperties.Describe(document, null, new[] { mtext.Handle });
            Assert.Equal(
                new[]
                {
                    "Color",
                    "Layer",
                    "Linetype",
                    "Linetype scale",
                    "Plot style",
                    "Lineweight",
                    "Transparency",
                    "Hyperlink",
                },
                Labels(mtextInfo, "General")
            );

            // Mixing an entity with thickness and one without omits Thickness from the shared General group.
            CadSelectionInfo mixedInfo = CadProperties.Describe(document, null, new[] { line.Handle, mtext.Handle });
            Assert.Equal("All (2)", mixedInfo.Label);
            Assert.DoesNotContain(mixedInfo.Groups.Single(g => g.Title == "General").Rows, r => r.Label == "Thickness");
        }

        [Fact]
        public void DifferingGeneralValuesShowVaries_AndSettingAppliesToEverySelectedObjectInOneUndoStep()
        {
            CadDocument document = Blank();
            document.Database.LayerTable.Add(new DxfLayerTableRecord { Name = "A" });
            document.Database.LayerTable.Add(new DxfLayerTableRecord { Name = "B" });
            document.Database.LinetypeTable.Add(new DxfLinetypeTableRecord { Name = "DASHED" });

            var first = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0))
            {
                Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 1),
                Layer = "A",
                Linetype = "Continuous",
                LinetypeScale = 1.0,
                LineWeight = DxfLineWeight.LineWeight025,
                Transparency = new DxfTransparency(204), // 20 %
                Thickness = 2.0,
            };
            first.Hyperlinks.Add(CadHyperlinks.Make("https://example.com/1", string.Empty, string.Empty));
            document.Database.ModelSpace.AppendEntity(first);

            var second = new DxfLine(new GeoPoint3(0, 10, 0), new GeoPoint3(20, 10, 0))
            {
                Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 3),
                Layer = "B",
                Linetype = "DASHED",
                LinetypeScale = 2.0,
                LineWeight = DxfLineWeight.LineWeight050,
                Transparency = new DxfTransparency(102), // 60 %
                Thickness = 8.0,
            };
            second.Hyperlinks.Add(CadHyperlinks.Make("https://example.com/2", string.Empty, string.Empty));
            document.Database.ModelSpace.AppendEntity(second);

            string[] both = { first.Handle, second.Handle };
            CadSelectionInfo info = CadProperties.Describe(document, null, both);
            Assert.Equal("Line (2)", info.Label);

            foreach (
                string label in new[]
                {
                    "Color",
                    "Layer",
                    "Linetype",
                    "Linetype scale",
                    "Lineweight",
                    "Transparency",
                    "Hyperlink",
                    "Thickness",
                }
            )
            {
                CadPropertyRow row = Row(info, "General", label);
                Assert.Equal("*VARIES*", row.Value);
                Assert.True(row.Varies);
            }

            // Transparency on both -> one undo step.
            Assert.True(CadPropertyEditor.Set(document, both, "Transparency", "30").Succeeded);
            Assert.Equal("30", Row(CadProperties.Describe(document, null, both), "General", "Transparency").Value);
            Assert.Equal(178, Entity<DxfLine>(document, first.Handle).Transparency.Alpha);
            Assert.Equal(178, Entity<DxfLine>(document, second.Handle).Transparency.Alpha);
            Assert.True(document.Undo());
            Assert.Equal(
                "*VARIES*",
                Row(CadProperties.Describe(document, null, both), "General", "Transparency").Value
            );
            Assert.Equal(204, Entity<DxfLine>(document, first.Handle).Transparency.Alpha);
            Assert.Equal(102, Entity<DxfLine>(document, second.Handle).Transparency.Alpha);

            // Thickness on both -> one undo step (negative thickness allowed as AutoCAD).
            Assert.True(CadPropertyEditor.Set(document, both, "Thickness", "-3.5").Succeeded);
            Assert.Equal("-3.5000", Row(CadProperties.Describe(document, null, both), "General", "Thickness").Value);
            Assert.Equal(-3.5, Entity<DxfLine>(document, first.Handle).Thickness, 9);
            Assert.Equal(-3.5, Entity<DxfLine>(document, second.Handle).Thickness, 9);
            Assert.True(document.Undo());
            Assert.Equal(2.0, Entity<DxfLine>(document, first.Handle).Thickness, 9);
            Assert.Equal(8.0, Entity<DxfLine>(document, second.Handle).Thickness, 9);

            // Hyperlink on both -> one undo step, and clearing removes it from both.
            Assert.True(CadPropertyEditor.Set(document, both, "Hyperlink", "https://example.com/shared").Succeeded);
            Assert.Equal(
                "https://example.com/shared",
                Row(CadProperties.Describe(document, null, both), "General", "Hyperlink").Value
            );
            Assert.True(CadPropertyEditor.Set(document, both, "Hyperlink", string.Empty).Succeeded);
            Assert.Empty(Entity<DxfLine>(document, first.Handle).Hyperlinks);
            Assert.Empty(Entity<DxfLine>(document, second.Handle).Hyperlinks);
            Assert.True(document.Undo());
            Assert.Equal(
                "https://example.com/shared",
                Entity<DxfLine>(document, first.Handle).Hyperlinks[0].DisplayString
            );
            Assert.True(document.Undo());
            Assert.Equal("https://example.com/1", Entity<DxfLine>(document, first.Handle).Hyperlinks[0].DisplayString);
            Assert.Equal("https://example.com/2", Entity<DxfLine>(document, second.Handle).Hyperlinks[0].DisplayString);

            // Kind-specific row (End X) varies and sets both in one undo step.
            Assert.Equal("*VARIES*", Row(CadProperties.Describe(document, null, both), "Geometry", "End X").Value);
            Assert.True(CadPropertyEditor.Set(document, both, "End X", "50").Succeeded);
            Assert.Equal(50.0, Entity<DxfLine>(document, first.Handle).EndPoint.X, 9);
            Assert.Equal(50.0, Entity<DxfLine>(document, second.Handle).EndPoint.X, 9);
            Assert.True(document.Undo());
            Assert.Equal(10.0, Entity<DxfLine>(document, first.Handle).EndPoint.X, 9);
            Assert.Equal(20.0, Entity<DxfLine>(document, second.Handle).EndPoint.X, 9);
        }

        [Fact]
        public void NamedPlotStyleDrawingShowsEditablePlotStyleWithVariesAndOneUndoStep()
        {
            var db = new DxfDatabase("AC1027");
            db.SetHeader("$PSTYLEMODE", new DxfTypedValue(290, "0"));
            string styleName = db.PlotStyleNameDictionary.First().Key;

            var first = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0));
            var second = new DxfLine(new GeoPoint3(0, 10, 0), new GeoPoint3(10, 10, 0));
            db.ModelSpace.AppendEntity(first);
            db.ModelSpace.AppendEntity(second);

            CadDocument document = CadDocument.From(db, "plot.dxf");
            Run(Session(document), "CHPROP", new[] { first.Handle }, Enter, "PL", styleName, Enter);

            string[] both = { first.Handle, second.Handle };
            CadPropertyRow row = Row(CadProperties.Describe(document, null, both), "General", "Plot style");
            Assert.False(row.IsReadOnly);
            Assert.Equal("*VARIES*", row.Value);
            Assert.Contains("ByLayer", row.Choices);
            Assert.Contains(styleName, row.Choices);

            Assert.True(CadPropertyEditor.Set(document, both, "Plot style", styleName).Succeeded);
            Assert.Equal(styleName, Row(CadProperties.Describe(document, null, both), "General", "Plot style").Value);
            Assert.True(document.Undo());
            Assert.Equal("*VARIES*", Row(CadProperties.Describe(document, null, both), "General", "Plot style").Value);
        }
    }
}

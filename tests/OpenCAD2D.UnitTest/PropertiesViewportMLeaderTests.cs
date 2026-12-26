using System;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// AutoCAD 2021 Properties rows for a layout viewport (On, Clipped, Display locked, Annotation scale, Standard scale,
    /// Custom scale, UCS per viewport, Visual style, Shade plot) and for a multileader (Leader type, color, linetype,
    /// lineweight, arrowhead, arrowhead size, horizontal landing, landing distance, content type, text rows and block rows),
    /// each edit one undo step.
    /// </summary>
    public sealed class PropertiesViewportMLeaderTests
    {
        private static CadSelectionInfo Info(CadDocument document, params string[] handles) =>
            CadProperties.Describe(document, null, handles);

        private static CadPropertyRow Row(CadDocument document, string handle, string label) =>
            Info(document, handle).Groups.SelectMany(g => g.Rows).Single(r => r.Label == label);

        private static string[] Labels(CadDocument document, string handle, string group) =>
            Info(document, handle).Groups.Single(g => g.Title == group).Rows.Select(r => r.Label).ToArray();

        private static void Set(CadDocument document, string handle, string label, string value)
        {
            CadEditResult result = CadPropertyEditor.Set(document, new[] { handle }, label, value);
            Assert.True(result.Succeeded, label + ": " + result.Message);
        }

        [Fact]
        public void ViewportMiscRowsMatchAutoCad2021Order_AndEditInOneUndoStepEach()
        {
            CadDocument document = LayoutTests.TwoViewports();
            CadSpace plan = document.Spaces.Single(s => s.Name == "Plan");
            string handle = document
                .GetDisplay(plan)
                .Items.OfType<DisplayViewport2>()
                .OrderBy(v => v.CenterX)
                .First()
                .Handle;

            Assert.Equal(
                new[]
                {
                    "On",
                    "Clipped",
                    "Display locked",
                    "Annotation scale",
                    "Standard scale",
                    "Custom scale",
                    "UCS per viewport",
                    "Layer property overrides",
                    "Visual style",
                    "Shade plot",
                },
                Labels(document, handle, "Misc")
            );
            Assert.True(Row(document, handle, "Clipped").IsReadOnly);
            Assert.True(Row(document, handle, "Visual style").IsReadOnly);
            Assert.Equal("2D Wireframe", Row(document, handle, "Visual style").Value);

            // Annotation scale sets the viewport's scale as one undo step (refused when locked).
            Set(document, handle, "Annotation scale", "1:50");
            Assert.Equal(0.02, Entity<DxfViewport>(document, handle).CustomScale, 12);
            Assert.Equal("1:50", Row(document, handle, "Annotation scale").Value);
            Assert.Equal("1:50", Row(document, handle, "Standard scale").Value);
            Assert.True(document.Undo());
            Assert.NotEqual(0.02, Entity<DxfViewport>(document, handle).CustomScale);

            // Locked viewport refuses Annotation scale edit.
            Set(document, handle, "Display locked", "Yes");
            Assert.True(CadPropertyEditor.Set(document, new[] { handle }, "Annotation scale", "1:50").Refused);
            Assert.True(document.Undo());

            // UCS per viewport sets UcsPerViewport in one undo step.
            bool ucsBefore = Entity<DxfViewport>(document, handle).UcsPerViewport;
            Set(document, handle, "UCS per viewport", ucsBefore ? "No" : "Yes");
            Assert.Equal(!ucsBefore, Entity<DxfViewport>(document, handle).UcsPerViewport);
            Assert.True(document.Undo());
            Assert.Equal(ucsBefore, Entity<DxfViewport>(document, handle).UcsPerViewport);

            // Shade plot lists AutoCAD's choices and sets ShadePlot in one undo step.
            CadPropertyRow shade = Row(document, handle, "Shade plot");
            Assert.Equal(new[] { "As Displayed", "Legacy wireframe", "Legacy hidden", "Rendered" }, shade.Choices);
            Set(document, handle, "Shade plot", "Legacy hidden");
            Assert.Equal(DxfShadePlotType.Hidden, Entity<DxfViewport>(document, handle).ShadePlot);
            Assert.Equal("Legacy hidden", Row(document, handle, "Shade plot").Value);
            Assert.True(document.Undo());
            Assert.Equal(DxfShadePlotType.AsDisplayed, Entity<DxfViewport>(document, handle).ShadePlot);
            Assert.True(CadPropertyEditor.Set(document, new[] { handle }, "Shade plot", "Sketchy").Refused);
        }

        [Fact]
        public void MultileaderShowsLeaderContentAndTextRows_AndEditsEachInOneUndoStep()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "MLEADER", P(0, 0), P(20, 20), "NOTE");
            string handle = Assert.Single(All<DxfMLeader>(document.ModelSpace)).Handle;

            Assert.Contains("Multileader style", Labels(document, handle, "Misc"));
            Assert.Contains("Overall scale", Labels(document, handle, "Misc"));
            Assert.Contains("Content type", Labels(document, handle, "Misc"));
            Assert.Equal(
                new[]
                {
                    "Leader type",
                    "Leader color",
                    "Leader linetype",
                    "Leader lineweight",
                    "Arrowhead",
                    "Arrowhead Size",
                    "Horizontal landing",
                    "Landing distance",
                    "Extend leader to text",
                },
                Labels(document, handle, "Leaders")
            );
            Assert.Equal(
                new[]
                {
                    "Contents",
                    "Text style",
                    "Justify",
                    "Text height",
                    "Rotation",
                    "Defined width",
                    "Text color",
                    "Text frame",
                    "Landing gap",
                    "Attachment type",
                    "Left Attachment",
                    "Right Attachment",
                },
                Labels(document, handle, "Text")
            );
            Assert.True(Row(document, handle, "Leader linetype").IsReadOnly);

            // Leader color, lineweight, arrowhead size, extend leader to text.
            Set(document, handle, "Leader color", "Red");
            Assert.Equal(1, Entity<DxfMLeader>(document, handle).LeaderLineColor.ColorIndex);
            Assert.Equal("Red", Row(document, handle, "Leader color").Value);

            Set(document, handle, "Leader lineweight", "0.35 mm");
            Assert.Equal(DxfLineWeight.LineWeight035, Entity<DxfMLeader>(document, handle).LeaderLineWeight);

            Set(document, handle, "Arrowhead Size", "4.5");
            Assert.Equal(4.5, Entity<DxfMLeader>(document, handle).ArrowSize, 9);

            Set(document, handle, "Extend leader to text", "No");
            Assert.False(Entity<DxfMLeader>(document, handle).ExtendLeaderToText);

            Set(document, handle, "Overall scale", "2");
            Assert.Equal(2.0, Entity<DxfMLeader>(document, handle).Scale, 9);

            // Text rows: Justify, Text color, Text frame, Landing gap, Defined width, Rotation, Left Attachment.
            Set(document, handle, "Justify", "Center");
            Assert.Equal(DxfTextAlignmentType.CenterAlignment, Entity<DxfMLeader>(document, handle).TextAlignmentType);

            Set(document, handle, "Text color", "Blue");
            Assert.Equal(5, Entity<DxfMLeader>(document, handle).TextColor.ColorIndex);

            Set(document, handle, "Text frame", "Yes");
            Assert.True(Entity<DxfMLeader>(document, handle).EnableFrameText);

            Set(document, handle, "Landing gap", "3.5");
            Assert.Equal(3.5, Entity<DxfMLeader>(document, handle).LandingGap, 9);

            Set(document, handle, "Defined width", "40");
            Assert.Equal(40.0, Entity<DxfMLeader>(document, handle).MText.Width, 9);

            Set(document, handle, "Left Attachment", "Middle of text");
            Assert.Equal(
                DxfTextAttachmentType.AttachmentMiddle,
                Entity<DxfMLeader>(document, handle).GetTextAttachmentType(DxfLeaderDirectionType.LeftLeader)
            );

            // Undo all 11 edits one by one.
            for (int i = 0; i < 11; i++)
            {
                Assert.True(document.Undo());
            }

            DxfMLeader restored = Entity<DxfMLeader>(document, handle);
            Assert.False(restored.EnableFrameText);
            Assert.Equal(1.0, restored.Scale, 9);
            Assert.Equal(DxfColor.ByBlock, restored.LeaderLineColor);
        }

        [Fact]
        public void MultileaderContentTypeAndBlockRowsEditInOneUndoStep()
        {
            CadDocument document = Blank();
            var block = new DxfBlockTableRecord { Name = "TAG" };
            document.Database.BlockTable.Add(block);
            block.AppendEntity(new DxfCircle(GeoPoint3.Origin, GeoVector3.ZAxis, 5.0));

            CadCommandSession session = Session(document);
            Run(session, "MLEADER", P(0, 0), P(20, 20), "NOTE");
            string handle = Assert.Single(All<DxfMLeader>(document.ModelSpace)).Handle;

            // Content type -> None removes the Text group; Undo brings MText back.
            Set(document, handle, "Content type", "None");
            Assert.Equal(DxfContentType.NoneContent, Entity<DxfMLeader>(document, handle).ContentType);
            Assert.Equal("None", Row(document, handle, "Content type").Value);
            Assert.DoesNotContain(Info(document, handle).Groups, g => g.Title == "Text");
            Assert.True(document.Undo());
            Assert.Equal(DxfContentType.MTextContent, Entity<DxfMLeader>(document, handle).ContentType);

            // Switch to block content in code, then verify Block rows & edits.
            DxfMLeader mleader = Entity<DxfMLeader>(document, handle);
            mleader.BlockContent = document.Database.BlockTable["TAG"];
            Assert.Equal(
                new[] { "Source block", "Attachment", "Block color", "Block scale", "Block rotation" },
                Labels(document, handle, "Block")
            );
            Assert.Equal(new[] { "Center Extents", "Insertion point" }, Row(document, handle, "Attachment").Choices);
            Assert.Equal("Center Extents", Row(document, handle, "Attachment").Value);
            Set(document, handle, "Attachment", "Insertion point");
            Assert.Equal(DxfBlockConnectionType.ConnectBase, Entity<DxfMLeader>(document, handle).BlockConnectionType);
            Set(document, handle, "Attachment", "Center Extents");
            Assert.Equal(
                DxfBlockConnectionType.ConnectExtents,
                Entity<DxfMLeader>(document, handle).BlockConnectionType
            );
            Set(document, handle, "Attachment", "Insertion point");
            Assert.Equal(DxfBlockConnectionType.ConnectBase, Entity<DxfMLeader>(document, handle).BlockConnectionType);
            Set(document, handle, "Block color", "Green");
            Assert.Equal(3, Entity<DxfMLeader>(document, handle).BlockColor.ColorIndex);
            Set(document, handle, "Block scale", "2");
            Assert.Equal(2.0, Entity<DxfMLeader>(document, handle).BlockScale.X, 9);
            Set(document, handle, "Block rotation", "90");
            Assert.Equal(Math.PI / 2.0, Entity<DxfMLeader>(document, handle).BlockRotation, 9);

            for (int i = 0; i < 6; i++)
            {
                Assert.True(document.Undo());
            }

            Assert.Equal(
                DxfBlockConnectionType.ConnectExtents,
                Entity<DxfMLeader>(document, handle).BlockConnectionType
            );
        }

        [Fact]
        public void ViewportAnnotationScaleShowsCustomRatioWhenNotInDrawingScaleList()
        {
            CadDocument document = LayoutTests.TwoViewports();
            CadSpace plan = document.Spaces.Single(s => s.Name == "Plan");
            string handle = document
                .GetDisplay(plan)
                .Items.OfType<DisplayViewport2>()
                .OrderBy(v => v.CenterX)
                .First()
                .Handle;

            // 1:37 is not in the default metric scale list; Annotation scale shows the viewport's own ratio, not CANNOSCALE.
            Set(
                document,
                handle,
                "Custom scale",
                (1.0 / 37.0).ToString("R", System.Globalization.CultureInfo.InvariantCulture)
            );
            Assert.Equal("Custom", Row(document, handle, "Standard scale").Value);
            Assert.Equal("1:37", Row(document, handle, "Annotation scale").Value);

            // A custom enlarging scale not in the list also shows its own ratio.
            Set(document, handle, "Custom scale", "2.5");
            Assert.Equal("2.5:1", Row(document, handle, "Annotation scale").Value);
        }

        [Fact]
        public void MultileaderAttachmentsFollowAutoCadPropertiesOrderCasingAndNameMapping()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "MLEADER", P(0, 0), P(20, 20), "NOTE");
            string handle = Assert.Single(All<DxfMLeader>(document.ModelSpace)).Handle;

            string[] expected =
            {
                "Top of top line",
                "Middle of top line",
                "Bottom of top line",
                "Underline top line",
                "Middle of text",
                "Middle of bottom line",
                "Bottom of bottom line",
                "Underline bottom line",
                "Underline all text",
            };
            Assert.Equal(expected, Row(document, handle, "Left Attachment").Choices);
            Assert.Equal(expected, Row(document, handle, "Right Attachment").Choices);

            // Each label maps to its enum value by name, not drop-down index.
            var pairs = new[]
            {
                new System.Collections.Generic.KeyValuePair<string, DxfTextAttachmentType>(
                    "Bottom of top line",
                    DxfTextAttachmentType.AttachmentBottomOfTop
                ),
                new System.Collections.Generic.KeyValuePair<string, DxfTextAttachmentType>(
                    "Underline top line",
                    DxfTextAttachmentType.AttachmentBottomOfTopLine
                ),
                new System.Collections.Generic.KeyValuePair<string, DxfTextAttachmentType>(
                    "Middle of text",
                    DxfTextAttachmentType.AttachmentMiddle
                ),
                new System.Collections.Generic.KeyValuePair<string, DxfTextAttachmentType>(
                    "Underline bottom line",
                    DxfTextAttachmentType.AttachmentBottomLine
                ),
                new System.Collections.Generic.KeyValuePair<string, DxfTextAttachmentType>(
                    "Underline all text",
                    DxfTextAttachmentType.AttachmentAllLine
                ),
            };

            foreach (System.Collections.Generic.KeyValuePair<string, DxfTextAttachmentType> pair in pairs)
            {
                Set(document, handle, "Left Attachment", pair.Key);
                Assert.Equal(
                    pair.Value,
                    Entity<DxfMLeader>(document, handle).GetTextAttachmentType(DxfLeaderDirectionType.LeftLeader)
                );
                Assert.Equal(pair.Key, Row(document, handle, "Left Attachment").Value);

                Set(document, handle, "Right Attachment", pair.Key);
                Assert.Equal(
                    pair.Value,
                    Entity<DxfMLeader>(document, handle).GetTextAttachmentType(DxfLeaderDirectionType.RightLeader)
                );
                Assert.Equal(pair.Key, Row(document, handle, "Right Attachment").Value);
            }

            // Vertical attachment uses AutoCAD's casing ("Top Attachment", "Bottom Attachment").
            Set(document, handle, "Attachment type", "Vertical");
            Assert.Contains("Top Attachment", Labels(document, handle, "Text"));
            Assert.Contains("Bottom Attachment", Labels(document, handle, "Text"));
            Set(document, handle, "Top Attachment", "Overline and center");
            Assert.Equal(
                DxfTextAttachmentType.AttachmentLinedCenter,
                Entity<DxfMLeader>(document, handle).GetTextAttachmentType(DxfLeaderDirectionType.TopLeader)
            );
            Set(document, handle, "Bottom Attachment", "Underline and center");
            Assert.Equal(
                DxfTextAttachmentType.AttachmentLinedCenter,
                Entity<DxfMLeader>(document, handle).GetTextAttachmentType(DxfLeaderDirectionType.BottomLeader)
            );
        }

        [Fact]
        public void MultileaderSwitchingContentTypeToMtextBuildsMTextWhenAbsentAndRestoresTextGroup()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "MLEADER", P(0, 0), P(20, 20), "NOTE");
            string handle = Assert.Single(All<DxfMLeader>(document.ModelSpace)).Handle;

            // Set Content type to None and clear MText to cover the branch that creates a fresh DxfMText.
            Set(document, handle, "Content type", "None");
            Entity<DxfMLeader>(document, handle).MText = null;
            Assert.Null(Entity<DxfMLeader>(document, handle).MText);
            Assert.Equal(DxfContentType.NoneContent, Entity<DxfMLeader>(document, handle).ContentType);
            Assert.DoesNotContain(Info(document, handle).Groups, g => g.Title == "Text");

            Set(document, handle, "Content type", "Mtext");
            DxfMLeader after = Entity<DxfMLeader>(document, handle);
            Assert.Equal(DxfContentType.MTextContent, after.ContentType);
            Assert.NotNull(after.MText);
            Assert.Equal("Mtext", Row(document, handle, "Content type").Value);
            Assert.Contains(Info(document, handle).Groups, g => g.Title == "Text");

            // One Undo returns Content type to None.
            Assert.True(document.Undo());
            Assert.Equal(DxfContentType.NoneContent, Entity<DxfMLeader>(document, handle).ContentType);
            Assert.DoesNotContain(Info(document, handle).Groups, g => g.Title == "Text");
        }
    }
}

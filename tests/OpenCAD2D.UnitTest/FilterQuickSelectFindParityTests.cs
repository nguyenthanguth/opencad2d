using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Parity tests for FILTER ('FILTER transparent invocation, Thickness/Elevation/NormalVector/transparency alpha),
    /// QSELECT (hidden/not-drawn filtering, Multiple/union properties, Previous memory), and FIND (invisible entities,
    /// XREF exclusion, formatted and measured dimension text, ATTDEF tag/prompt/default, MLEADER block attributes).
    /// </summary>
    public class FilterQuickSelectFindParityTests
    {
        [Fact]
        public void H8_TransparentFilterAndFi_JoinParentSelectionAndResumeParentPrompt()
        {
            var db = new DxfDatabase("AC1027");
            var circle = new DxfCircle(new GeoPoint3(0, 0, 0), GeoVector3.ZAxis, 5);
            var line1 = new DxfLine(new GeoPoint3(0, 20, 0), new GeoPoint3(10, 20, 0));
            var line2 = new DxfLine(new GeoPoint3(0, 40, 0), new GeoPoint3(10, 40, 0));
            db.ModelSpace.AppendEntity(circle);
            db.ModelSpace.AppendEntity(line1);
            db.ModelSpace.AppendEntity(line2);
            CadDocument document = CadDocument.From(db, "h8.dxf");
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;

            session.UiRequested += (_, e) =>
            {
                if (e.Name == "FILTER" && e.Payload is CadSelectionFilter filter)
                {
                    filter.Lines.Clear();
                    filter.Lines.Add(new CadFilterLine(CadFilterProperty.Object, "Line"));
                    e.Answer = "Apply";
                    e.Handled = true;
                }
            };

            // Start MOVE, select the circle first, then invoke 'FILTER transparently to add only the lines.
            Run(session, "MOVE");
            session.FeedSelection(new[] { circle.Handle });
            Run(session, "'FILTER");

            Assert.DoesNotContain("** That command may not be invoked transparently **", session.History);
            Assert.True(session.IsTransparent);
            Assert.Equal("FILTER", session.Current.Name);
            Assert.Equal(">>Select objects:", session.PromptText);

            Run(session, "ALL", Enter);

            Assert.False(session.IsTransparent);
            Assert.Equal("MOVE", session.Current.Name);
            Assert.Equal("Select objects:", session.PromptText);
            Assert.Contains("1 was filtered out", session.History);
            Assert.Contains("Exiting filtered selection.", session.History);
            Assert.Contains("Resuming MOVE command.", session.History);

            // Finish MOVE: all three entities (circle picked earlier + two filtered lines) move by (10, 0).
            Run(session, Enter, P(0, 0), P(10, 0));
            Assert.False(session.IsRunning);
            Near(new GeoPoint3(10, 0, 0), circle.Center);
            Near(new GeoPoint3(10, 20, 0), line1.StartPoint);
            Near(new GeoPoint3(10, 40, 0), line2.StartPoint);

            // 'FI alias works transparently too (ERASE only the lines via 'FI).
            Run(session, "ERASE", "'FI");
            Assert.True(session.IsTransparent);
            Assert.Equal("FILTER", session.Current.Name);
            Run(session, "ALL", Enter, Enter);
            Assert.False(session.IsRunning);
            Assert.Null(document.FindEntity(line1.Handle));
            Assert.Null(document.FindEntity(line2.Handle));
            Assert.NotNull(document.FindEntity(circle.Handle));
        }

        [Fact]
        public void H8_NestedTransparentFilterInsideTransparentFilter_IsRefused()
        {
            var db = new DxfDatabase("AC1027");
            var circle = new DxfCircle(new GeoPoint3(0, 0, 0), GeoVector3.ZAxis, 5);
            var line = new DxfLine(new GeoPoint3(0, 20, 0), new GeoPoint3(10, 20, 0));
            db.ModelSpace.AppendEntity(circle);
            db.ModelSpace.AppendEntity(line);
            CadDocument document = CadDocument.From(db, "h8-nested.dxf");
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;

            int dialogs = 0;
            session.UiRequested += (_, e) =>
            {
                if (e.Name == "FILTER" && e.Payload is CadSelectionFilter filter)
                {
                    dialogs++;
                    filter.Lines.Clear();
                    filter.Lines.Add(new CadFilterLine(CadFilterProperty.Object, "Line"));
                    e.Answer = "Apply";
                    e.Handled = true;
                }
            };

            Run(session, "MOVE");
            session.FeedSelection(new[] { circle.Handle });
            Run(session, "'FILTER");
            Assert.Equal(1, dialogs);
            Assert.True(session.IsTransparent);
            Assert.Equal("FILTER", session.Current.Name);

            // Invoking 'FILTER or 'FI again inside the active transparent FILTER must be refused.
            Run(session, "'FILTER");
            Assert.Equal(1, dialogs);
            Assert.Contains("** That command may not be invoked transparently **", session.History);
            Assert.Equal("FILTER", session.Current.Name);
            Assert.Equal(">>Select objects:", session.PromptText);

            Run(session, "'FI");
            Assert.Equal(1, dialogs);

            // Complete the first 'FILTER and MOVE cleanly.
            Run(session, "ALL", Enter, Enter, P(0, 0), P(5, 0));
            Assert.False(session.IsRunning);
            Near(new GeoPoint3(5, 0, 0), circle.Center);
            Near(new GeoPoint3(5, 20, 0), line.StartPoint);
        }

        [Fact]
        public void H8_TransparentFilterWithoutWindow_ReportsDialogMessageAndResumesParent()
        {
            var db = new DxfDatabase("AC1027");
            var line = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0));
            db.ModelSpace.AppendEntity(line);
            CadDocument document = CadDocument.From(db, "h8-nowin.dxf");
            CadCommandSession session = Session(document);

            Run(session, "MOVE");
            session.FeedSelection(new[] { line.Handle });
            Run(session, "'FILTER");

            Assert.DoesNotContain("** That command may not be invoked transparently **", session.History);
            Assert.Contains("Object Selection Filters is shown by the window.", session.History);
            Assert.Contains("Resuming MOVE command.", session.History);
            Assert.False(session.IsTransparent);
            Assert.Equal("MOVE", session.Current.Name);
            Assert.Equal("Select objects:", session.PromptText);
        }

        [Fact]
        public void M5_FilterThicknessElevationNormalAndNflTransparencyAlpha_MatchAutoCad2021()
        {
            DxfDatabase db = BlankWithMLeaderStyle().Database;
            var solid = new DxfSolid(
                new GeoPoint3(0, 0, 0),
                new GeoPoint3(5, 0, 0),
                new GeoPoint3(0, 5, 0),
                new GeoPoint3(5, 5, 0)
            )
            {
                Thickness = 2.5,
            };
            var p2d = new DxfPolyline2d(
                DxfPoly2dType.SimplePoly,
                new[] { new GeoPoint3(0, 10, 0), new GeoPoint3(10, 10, 0), new GeoPoint3(10, 20, 0) },
                15.0,
                false,
                0.0,
                0.0,
                null
            )
            {
                Thickness = 2.5,
            };
            var lw = new DxfPolyline { Elevation = 15.0 };
            lw.AddVertexAt(0, new GeoPoint2(0, 30), 0, 0, 0);
            lw.AddVertexAt(1, new GeoPoint2(10, 30), 0, 0, 0);
            var hatch = new DxfHatch { Elevation = 15.0 };
            hatch.SetHatchPattern(DxfHatchPatternType.PreDefined, "SOLID");
            var ellipse = new DxfEllipse(
                new GeoPoint3(0, 40, 0),
                GeoVector3.ZAxis,
                new GeoVector3(5, 0, 0),
                0.5,
                0,
                Math.PI * 2
            );
            var dimBlock = new DxfBlockTableRecord { Name = "*D" };
            db.BlockTable.Add(dimBlock);
            var dim = new DxfAlignedDimension(
                new GeoPoint3(0, 50, 0),
                new GeoPoint3(10, 50, 0),
                new GeoPoint3(5, 55, 0),
                string.Empty,
                null
            )
            {
                DimBlock = dimBlock,
            };
            var leader = new DxfLeader();
            leader.AppendVertex(new GeoPoint3(0, 60, 0));
            leader.AppendVertex(new GeoPoint3(10, 65, 0));
            var tolerance = new DxfTolerance { Location = new GeoPoint3(0, 70, 0), Text = "{\\Fgdt;j}%%v0.1" };
            var planarSpline = new DxfSpline(
                2,
                false,
                false,
                false,
                new[] { new GeoPoint3(0, 80, 0), new GeoPoint3(5, 85, 0), new GeoPoint3(10, 80, 0) },
                new[] { 0.0, 0.0, 0.0, 1.0, 1.0, 1.0 },
                null,
                1e-6,
                1e-6
            );
            var nonPlanarSpline = new DxfSpline(
                3,
                false,
                false,
                false,
                new[]
                {
                    new GeoPoint3(0, 90, 0),
                    new GeoPoint3(5, 95, 3),
                    new GeoPoint3(10, 90, 0),
                    new GeoPoint3(15, 95, 5),
                },
                new[] { 0.0, 0.0, 0.0, 0.0, 1.0, 1.0, 1.0, 1.0 },
                null,
                1e-6,
                1e-6
            );
            var mleader = new DxfMLeader();
            db.ModelSpace.AppendEntity(mleader);
            mleader.MText = new DxfMText
            {
                Contents = "ML",
                Location = new GeoPoint3(10, 100, 0),
                TextHeight = 2.5,
            };

            DxfEntity[] entities =
            {
                solid,
                p2d,
                lw,
                hatch,
                ellipse,
                dim,
                leader,
                tolerance,
                planarSpline,
                nonPlanarSpline,
            };
            foreach (DxfEntity entity in entities)
            {
                db.ModelSpace.AppendEntity(entity);
            }

            CadDocument document = CadDocument.From(db, "m5.dxf");
            string[] all = entities.Concat(new DxfEntity[] { mleader }).Select(e => e.Handle).ToArray();

            // Thickness covers SOLID and heavy 2D POLYLINE.
            var thickFilter = new CadSelectionFilter();
            thickFilter.Lines.Add(new CadFilterLine(CadFilterProperty.Thickness, "2.5"));
            Assert.Equal(new[] { solid.Handle, p2d.Handle }, thickFilter.Apply(document, all));

            // Elevation matches LWPOLYLINE and heavy 2D POLYLINE, not HATCH.
            var elevFilter = new CadSelectionFilter();
            elevFilter.Lines.Add(new CadFilterLine(CadFilterProperty.Elevation, "15"));
            Assert.Equal(new[] { p2d.Handle, lw.Handle }, elevFilter.Apply(document, all));

            // NormalVector covers ELLIPSE, SOLID, POLYLINE 2D, DIMENSION, LEADER, TOLERANCE, planar SPLINE; not non-planar SPLINE or MLEADER (AutoCAD 2021 ML_210=nil).
            var normalFilter = new CadSelectionFilter();
            normalFilter.Lines.Add(new CadFilterLine(CadFilterProperty.NormalVector, "0,0,1"));
            IReadOnlyList<string> normalPassed = normalFilter.Apply(document, all);
            Assert.Contains(ellipse.Handle, normalPassed);
            Assert.Contains(solid.Handle, normalPassed);
            Assert.Contains(p2d.Handle, normalPassed);
            Assert.Contains(dim.Handle, normalPassed);
            Assert.Contains(leader.Handle, normalPassed);
            Assert.Contains(tolerance.Handle, normalPassed);
            Assert.Contains(planarSpline.Handle, normalPassed);
            Assert.DoesNotContain(mleader.Handle, normalPassed);
            Assert.DoesNotContain(nonPlanarSpline.Handle, normalPassed);

            // filter.nfl transparency alpha uses floor: 10% -> 229, 50% -> 127, 90% -> 25.
            var trFilter = new CadSelectionFilter();
            trFilter.Lines.Add(new CadFilterLine(CadFilterProperty.Transparency, "10"));
            trFilter.Lines.Add(new CadFilterLine(CadFilterProperty.Transparency, "50"));
            trFilter.Lines.Add(new CadFilterLine(CadFilterProperty.Transparency, "90"));
            Assert.Null(trFilter.SaveAs("AlphaFloor"));
            string nfl = trFilter.ToNfl();
            Assert.Contains("(440 . " + (0x02000000 | 229) + ")", nfl);
            Assert.Contains("(440 . " + (0x02000000 | 127) + ")", nfl);
            Assert.Contains("(440 . " + (0x02000000 | 25) + ")", nfl);

            var reloaded = new CadSelectionFilter();
            Assert.Null(reloaded.LoadNfl(nfl));
            Assert.True(reloaded.Restore("AlphaFloor"));
            Assert.Equal(new[] { "10", "50", "90" }, reloaded.Lines.Select(l => l.Value));
        }

        [Fact]
        public void M4_QuickSelect_SkipsHiddenAndNotDrawn_ListsFullMultipleAndUnionProperties_AndRemembersPrevious()
        {
            var db = new DxfDatabase("AC1027");
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "FROZ", IsFrozen = true });
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "OFFL", IsOff = true });

            var visible = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)) { Layer = "0" };
            var hidden = new DxfLine(new GeoPoint3(0, 10, 0), new GeoPoint3(10, 10, 0))
            {
                Layer = "0",
                Visible = false,
            };
            var frozen = new DxfLine(new GeoPoint3(0, 20, 0), new GeoPoint3(10, 20, 0)) { Layer = "FROZ" };
            var off = new DxfLine(new GeoPoint3(0, 30, 0), new GeoPoint3(10, 30, 0)) { Layer = "OFFL" };

            var solidHatch = new DxfHatch();
            solidHatch.SetHatchPattern(DxfHatchPatternType.PreDefined, "SOLID");
            var patternHatch = new DxfHatch();
            patternHatch.SetHatchPattern(DxfHatchPatternType.PreDefined, "ANSI31");
            patternHatch.PatternScale = 2.0;
            patternHatch.PatternAngle = 0.5;

            db.ModelSpace.AppendEntity(visible);
            db.ModelSpace.AppendEntity(hidden);
            db.ModelSpace.AppendEntity(frozen);
            db.ModelSpace.AppendEntity(off);
            db.ModelSpace.AppendEntity(solidHatch);
            db.ModelSpace.AppendEntity(patternHatch);

            CadDocument document = CadDocument.From(db, "m4.dxf");
            var quick = new CadQuickSelect(document);

            // Hidden (group 60=1) and frozen-layer entities are skipped; off-layer entities remain in scope (no AutoCAD transcript shows QSELECT skipping off layers).
            IReadOnlyList<string> lines = quick.Match(
                "Line",
                null,
                CadQuickSelectOperator.SelectAll,
                null,
                true,
                Tolerance.Default
            );
            Assert.Equal(new[] { visible.Handle, off.Handle }, lines);

            // Multiple lists Plot style, Transparency, and Hyperlink.
            IReadOnlyList<string> multipleProps = quick.PropertiesOf(CadQuickSelect.Multiple);
            Assert.Contains("Plot style", multipleProps);
            Assert.Contains("Transparency", multipleProps);
            Assert.Contains("Hyperlink", multipleProps);

            // PropertiesOf("Hatch") is the union across all Hatch entities (SOLID first, ANSI31 second -> has Scale & Angle in panel order).
            IReadOnlyList<string> hatchProps = quick.PropertiesOf("Hatch");
            Assert.Contains("Scale", hatchProps);
            Assert.Contains("Angle", hatchProps);
            Assert.True(hatchProps.ToList().IndexOf("Angle") < hatchProps.ToList().IndexOf("Elevation"));

            // Apply with session remembers Previous for subsequent commands (_P).
            CadCommandSession session = Session(document);
            quick.Apply(lines, false, session);
            Assert.Equal(new[] { visible.Handle, off.Handle }, session.PreviousSelection);
        }

        [Fact]
        public void M4_QuickSelect_MergedPropertiesKeepPanelOrder()
        {
            CadDocument document = BlankWithMLeaderStyle();
            DxfDatabase db = document.Database;
            CadAnnotationScale.EnsureList(db);
            var plainText = new DxfDBText
            {
                TextString = "Plain",
                Height = 2.5,
                Position = GeoPoint3.Origin,
            };
            var annoText = new DxfDBText
            {
                TextString = "Anno",
                Height = 2.5,
                Position = new GeoPoint3(0, 10, 0),
            };
            db.ModelSpace.AppendEntity(plainText);
            db.ModelSpace.AppendEntity(annoText);
            annoText.Annotative = DxfAnnotativeStates.True;

            var quick = new CadQuickSelect(CadDocument.From(db, "m4-order.dxf"));
            var textProps = quick.PropertiesOf("Text").ToList();

            Assert.Contains("Height", textProps);
            Assert.Contains("Annotative scale", textProps);
            Assert.Contains("Paper text height", textProps);
            Assert.Contains("Model text height", textProps);
            // Merged annotative rows must appear in the Text group (before Position X), not appended after Position Z.
            Assert.True(textProps.IndexOf("Annotative scale") > textProps.IndexOf("Annotative"));
            Assert.True(textProps.IndexOf("Annotative scale") < textProps.IndexOf("Position X"));
            Assert.True(textProps.IndexOf("Paper text height") < textProps.IndexOf("Position X"));
            Assert.True(textProps.IndexOf("Model text height") < textProps.IndexOf("Position X"));
        }

        [Fact]
        public void M4_QuickSelect_LeaderPropertiesIncludeAnnotativeScaleWhenAnnotativeLeaderReadFromDxf()
        {
            // AutoCAD 2021 (accoreconsole, pd1.utf8.txt): a LEADER with AcadAnnotative xdata read from DXF audits cleanly
            // (0 errors) and LIST reports "Annotative: Yes". PropertiesOf("Leader") must merge Annotative scale when a
            // plain LEADER precedes an annotative LEADER.
            var db = new DxfDatabase("AC1027");
            CadAnnotationScale.EnsureList(db);
            // Register AcadAnnotative APPID via an erased temporary annotative text so the DXF is completely valid.
            var reg = new DxfDBText { TextString = "tmp", Height = 2.5 };
            db.ModelSpace.AppendEntity(reg);
            reg.Annotative = DxfAnnotativeStates.True;
            reg.Erase();

            var plainLeader = new DxfLeader();
            plainLeader.AppendVertex(new GeoPoint3(0, 0, 0));
            plainLeader.AppendVertex(new GeoPoint3(10, 10, 0));
            db.ModelSpace.AppendEntity(plainLeader);

            var secondLeader = new DxfLeader();
            secondLeader.AppendVertex(new GeoPoint3(0, 30, 0));
            secondLeader.AppendVertex(new GeoPoint3(10, 40, 0));
            db.ModelSpace.AppendEntity(secondLeader);

            string dxfText = db.ToText();
            int firstLeaderMarker = dxfText.IndexOf("AcDbLeader", StringComparison.Ordinal);
            Assert.True(firstLeaderMarker >= 0);
            int secondLeaderMarker = dxfText.IndexOf("AcDbLeader", firstLeaderMarker + 1, StringComparison.Ordinal);
            Assert.True(secondLeaderMarker > firstLeaderMarker);
            int nextEntity = dxfText.IndexOf("\n  0\n", secondLeaderMarker, StringComparison.Ordinal);
            Assert.True(nextEntity > secondLeaderMarker);
            string xdata = "\n1001\nAcadAnnotative\n1000\nAnnotativeData\n1002\n{\n1070\n     1\n1070\n     1\n1002\n}";
            DxfDatabase parsed = DxfDatabase.Parse(dxfText.Insert(nextEntity, xdata));

            var leaders = parsed.ModelSpace.OfType<DxfLeader>().ToList();
            Assert.Equal(2, leaders.Count);
            Assert.Equal(DxfAnnotativeStates.False, leaders[0].Annotative);
            Assert.Equal(DxfAnnotativeStates.True, leaders[1].Annotative);

            var quick = new CadQuickSelect(CadDocument.From(parsed, "m4-leader.dxf"));
            var leaderProps = quick.PropertiesOf("Leader").ToList();
            Assert.Contains("Annotative", leaderProps);
            Assert.Contains("Annotative scale", leaderProps);
            Assert.True(leaderProps.IndexOf("Annotative scale") > leaderProps.IndexOf("Annotative"));
        }

        [Fact]
        public void M6_Find_SkipsInvisibleAndXref_ReadsFormattedAndMeasuredDim_AndSearchesAttDefAndMLeaderBlock()
        {
            DxfDatabase db = BlankWithMLeaderStyle().Database;
            var hiddenText = new DxfDBText
            {
                TextString = "HIDDEN_TOKEN",
                Height = 2.5,
                Visible = false,
            };
            db.ModelSpace.AppendEntity(hiddenText);

            // XREF block containing text.
            DxfBlockTableRecord xrefBlock = db.AttachXref("plan.dwg", "XREF_PLAN");
            var xrefText = new DxfDBText { TextString = "XREF_TOKEN", Height = 2.5 };
            xrefBlock.AppendEntity(xrefText);
            var xrefInsert = new DxfBlockReference(new GeoPoint3(0, 10, 0), xrefBlock);
            db.ModelSpace.AppendEntity(xrefInsert);

            // Dimension with MTEXT-formatted DimensionText.
            var fmtDimBlock = new DxfBlockTableRecord { Name = "*D" };
            db.BlockTable.Add(fmtDimBlock);
            var fmtDim = new DxfAlignedDimension(
                new GeoPoint3(0, 20, 0),
                new GeoPoint3(100, 20, 0),
                new GeoPoint3(50, 25, 0),
                "\\A1;{\\C1;SPAN 100}",
                null
            )
            {
                DimBlock = fmtDimBlock,
            };
            db.ModelSpace.AppendEntity(fmtDim);

            // Dimension with empty DimensionText (measured value = 125).
            var autoDimBlock = new DxfBlockTableRecord { Name = "*D" };
            db.BlockTable.Add(autoDimBlock);
            var autoDim = new DxfAlignedDimension(
                new GeoPoint3(0, 40, 0),
                new GeoPoint3(125, 40, 0),
                new GeoPoint3(60, 45, 0),
                string.Empty,
                null
            )
            {
                DimBlock = autoDimBlock,
            };
            db.ModelSpace.AppendEntity(autoDim);

            // Dimension with <> placeholder in override (length 125 -> "125.0000 TYP").
            var hybridDimBlock = new DxfBlockTableRecord { Name = "*D" };
            db.BlockTable.Add(hybridDimBlock);
            var hybridDim = new DxfAlignedDimension(
                new GeoPoint3(0, 50, 0),
                new GeoPoint3(125, 50, 0),
                new GeoPoint3(60, 55, 0),
                "<> TYP",
                null
            )
            {
                DimBlock = hybridDimBlock,
            };
            db.ModelSpace.AppendEntity(hybridDim);

            // Block definition containing a constant ATTDEF: must NOT be searched via INSERT (depth > 0).
            var constBlock = new DxfBlockTableRecord { Name = "CONST_BLK" };
            db.BlockTable.Add(constBlock);
            constBlock.AppendEntity(
                new DxfAttributeDefinition(GeoPoint3.Origin, "CONST_BLK_TOKEN", "CTAG", "Prompt", null)
                {
                    Height = 2.5,
                    Constant = true,
                }
            );
            db.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 55, 0), constBlock));

            // Standalone ATTDEF with tag, prompt, and default.
            var attDef = new DxfAttributeDefinition(
                new GeoPoint3(0, 60, 0),
                "DEF_ALPHA",
                "TAG_ALPHA",
                "Prompt alpha",
                null
            )
            {
                Height = 2.5,
            };
            db.ModelSpace.AppendEntity(attDef);

            // MLEADER with BlockContent and block attribute value.
            var callout = new DxfBlockTableRecord { Name = "CALLOUT" };
            db.BlockTable.Add(callout);
            var calloutAttDef = new DxfAttributeDefinition(GeoPoint3.Origin, "B00", "NUM", "Number", null)
            {
                Height = 2.5,
            };
            callout.AppendEntity(calloutAttDef);
            var mleader = new DxfMLeader();
            db.ModelSpace.AppendEntity(mleader);
            mleader.BlockContent = callout;
            mleader.BlockPosition = new GeoPoint3(20, 80, 0);
            mleader.SetBlockAttribute(
                calloutAttDef,
                new DxfAttributeReference { Tag = "NUM", TextString = "ML_VAL_42" }
            );

            CadDocument document = CadDocument.From(db, "m6.dxf");
            var options = new CadFindOptions();

            // 1. Invisible entity skipped when IgnoreHidden = true, found when false.
            Assert.Empty(CadFind.Find(document, "HIDDEN_TOKEN", options, CadFindScope.EntireDrawing));
            Assert.Single(
                CadFind.Find(
                    document,
                    "HIDDEN_TOKEN",
                    new CadFindOptions { IgnoreHidden = false },
                    CadFindScope.EntireDrawing
                )
            );

            // 2. XREF block never searched or replaced.
            Assert.Empty(CadFind.Find(document, "XREF_TOKEN", options, CadFindScope.EntireDrawing));
            var forgedXref = new CadFindResult(
                xrefInsert.Handle,
                xrefBlock.Name,
                "Text",
                "XREF_TOKEN",
                xrefText.Handle,
                -1,
                -1,
                1
            );
            CadFind.ReplaceAll(document, new[] { forgedXref }, "XREF_TOKEN", "BROKEN", options);
            Assert.Equal("XREF_TOKEN", xrefText.TextString);

            // 3a. Formatted dimension text searched via plain MTEXT reading and replaced preserving formatting codes.
            IReadOnlyList<CadFindResult> fmtHits = CadFind.Find(
                document,
                "SPAN 100",
                options,
                CadFindScope.EntireDrawing
            );
            Assert.Single(fmtHits);
            Assert.Equal("SPAN 100", fmtHits[0].Text);
            Assert.True(CadFind.ReplaceAll(document, fmtHits, "100", "200", options).Succeeded);
            Assert.Equal("\\A1;{\\C1;SPAN 200}", fmtDim.DimensionText);

            // 3b. Empty dimension text and <> override searched by measured value (find only — Replace leaves DimensionText untouched).
            IReadOnlyList<CadFindResult> autoHits = CadFind.Find(document, "125", options, CadFindScope.EntireDrawing);
            Assert.Equal(2, autoHits.Count);
            Assert.Contains(autoHits, h => h.Handle == autoDim.Handle);
            Assert.Contains(autoHits, h => h.Handle == hybridDim.Handle && h.Text.Contains("TYP"));
            CadFind.ReplaceAll(document, autoHits, "125", "999", options);
            Assert.Equal(string.Empty, autoDim.DimensionText);
            Assert.Equal("<> TYP", hybridDim.DimensionText);

            // Replacing literal part of <> override still works.
            IReadOnlyList<CadFindResult> typHits = CadFind.Find(document, "TYP", options, CadFindScope.EntireDrawing);
            Assert.Single(typHits);
            Assert.True(CadFind.ReplaceAll(document, typHits, "TYP", "REF", options).Succeeded);
            Assert.Equal("<> REF", hybridDim.DimensionText);

            // Constant ATTDEF inside a block definition is not searched via INSERT.
            Assert.Empty(CadFind.Find(document, "CONST_BLK_TOKEN", options, CadFindScope.EntireDrawing));

            // 4a. Standalone ATTDEF searched in tag, prompt, and default; tag replace enforces valid uppercase tag (skips spaces).
            IReadOnlyList<CadFindResult> attDefHits = CadFind.Find(
                document,
                "ALPHA",
                options,
                CadFindScope.EntireDrawing
            );
            Assert.Equal(3, attDefHits.Count);
            CadFindResult tagHit = attDefHits.Single(h => h.Text == "TAG_ALPHA");
            CadFind.Replace(document, tagHit, "ALPHA", "b c", options);
            Assert.Equal("TAG_ALPHA", attDef.Tag);

            Assert.True(CadFind.ReplaceAll(document, attDefHits, "ALPHA", "beta", options).Succeeded);
            Assert.Equal("TAG_BETA", attDef.Tag);
            Assert.Equal("Prompt beta", attDef.Prompt);
            Assert.Equal("DEF_beta", attDef.TextString);

            // 4b. MLEADER block attribute value searched (and replaceable).
            IReadOnlyList<CadFindResult> mlHits = CadFind.Find(
                document,
                "ML_VAL_42",
                options,
                CadFindScope.EntireDrawing
            );
            Assert.Single(mlHits);
            Assert.Equal(mleader.Handle, mlHits[0].Handle);
            Assert.True(CadFind.ReplaceAll(document, mlHits, "42", "99", options).Succeeded);
            Assert.Equal("ML_VAL_99", mleader.GetBlockAttribute(calloutAttDef).TextString);
        }
    }
}

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// AutoCAD 2021 parity tests for audit59 package mp59a (rows H1, H2, H3, H9, M1, L4):
    /// MATCHPROP text/mtext/attdef properties, dimension/leader/tolerance style and DSTYLE overrides,
    /// heavy 2D polyline width/plinegen/thickness, viewport On/ShadePlot without Locked,
    /// MATCHMODE system variable and pre-selection / locked-layer wording, and Current active settings formatting.
    /// </summary>
    public class Audit59MatchPropTests
    {
        private const string AllActiveSettingsLine =
            "Current active settings:  Color Layer Ltype Ltscale Lineweight Transparency Thickness PlotStyle Dim Text Hatch Polyline Viewport Table Material Multileader Center object";

        // H1: TEXT/ATTDEF targets take Rotation and 71 mirror flags; MTEXT->MTEXT copies width, attachment,
        // rotation, line spacing style/factor and background mask; cross-kind copies rotation.
        [Fact]
        public void H1_MatchProp_Text_CopiesRotationMirrorFlagsAndMTextLayoutAndBackgroundMask()
        {
            CadDocument document = Blank();
            DxfDatabase db = document.Database;
            db.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = "ST_A" });
            db.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = "ST_B" });

            var textSrc = new DxfDBText
            {
                Position = new GeoPoint3(0, 0, 0),
                TextString = "SRC",
                TextStyleName = "ST_A",
                Height = 5.0,
                Rotation = 0.5,
                WidthFactor = 1.5,
                Oblique = 0.25,
                IsMirroredInX = true,
                IsMirroredInY = true,
                HorizontalMode = DxfTextHorizontalMode.TextCenter,
                VerticalMode = DxfTextVerticalMode.TextVerticalMid,
                AlignmentPoint = new GeoPoint3(0, 0, 0),
                Thickness = 3.0,
            };
            var textDst = new DxfDBText
            {
                Position = new GeoPoint3(20, 0, 0),
                TextString = "DST",
                TextStyleName = "ST_B",
                Height = 2.0,
                Rotation = 0.0,
                WidthFactor = 0.8,
                Oblique = 0.0,
            };
            var mtextFromText = new DxfMText
            {
                Location = new GeoPoint3(40, 0, 0),
                Contents = "MT1",
                TextStyleName = "ST_B",
                TextHeight = 2.0,
                Width = 30.0,
                Attachment = DxfAttachmentPoint.MiddleCenter,
                Rotation = 0.0,
            };
            var attDefFromText = new DxfAttributeDefinition(
                new GeoPoint3(60, 0, 0),
                "DEF1",
                "TAG1",
                "PRM1",
                db.TextStyleTable["ST_B"]
            )
            {
                Height = 2.0,
                Rotation = 0.0,
                WidthFactor = 0.8,
                Oblique = 0.0,
            };

            var mtextSrc = new DxfMText
            {
                Location = new GeoPoint3(0, 20, 0),
                Contents = "SRC_MT",
                TextStyleName = "ST_A",
                TextHeight = 6.0,
                Width = 50.0,
                Attachment = DxfAttachmentPoint.BottomRight,
                Rotation = 0.4,
                LineSpacingStyle = DxfLineSpacingStyle.Exactly,
                LineSpacingFactor = 1.5,
                BackgroundFill = true,
                BackgroundFillColor = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 3),
                BackgroundScaleFactor = 1.25,
            };
            var mtextDst = new DxfMText
            {
                Location = new GeoPoint3(40, 20, 0),
                Contents = "MT2",
                TextStyleName = "ST_B",
                TextHeight = 2.0,
                Width = 15.0,
                Attachment = DxfAttachmentPoint.TopLeft,
                Rotation = 0.0,
                LineSpacingStyle = DxfLineSpacingStyle.AtLeast,
                LineSpacingFactor = 1.0,
            };
            var textFromMText = new DxfDBText
            {
                Position = new GeoPoint3(20, 20, 0),
                TextString = "T2",
                TextStyleName = "ST_B",
                Height = 2.0,
                Rotation = 0.0,
                WidthFactor = 0.8,
                Oblique = 0.1,
            };
            var attDefFromMText = new DxfAttributeDefinition(
                new GeoPoint3(60, 20, 0),
                "DEF2",
                "TAG2",
                "PRM2",
                db.TextStyleTable["ST_B"]
            )
            {
                Height = 2.0,
                Rotation = 0.0,
            };

            var mtextNoBg = new DxfMText
            {
                Location = new GeoPoint3(0, 40, 0),
                Contents = "NOBG",
                TextStyleName = "ST_B",
                TextHeight = 3.0,
                Width = 0.0,
                Attachment = DxfAttachmentPoint.MiddleCenter,
                Rotation = 0.2,
                LineSpacingStyle = DxfLineSpacingStyle.AtLeast,
                LineSpacingFactor = 1.0,
            };

            var attDefSrc = new DxfAttributeDefinition(
                new GeoPoint3(0, 60, 0),
                "DEFS",
                "TAGS",
                "PRMS",
                db.TextStyleTable["ST_A"]
            )
            {
                Height = 4.5,
                Rotation = 0.6,
                WidthFactor = 1.3,
                Oblique = 0.2,
                IsMirroredInY = true,
            };
            var mtextFromAttDef = new DxfMText
            {
                Location = new GeoPoint3(20, 60, 0),
                Contents = "MT_AD",
                TextStyleName = "ST_B",
                TextHeight = 2.0,
                Rotation = 0.0,
            };
            var attDefDst = new DxfAttributeDefinition(
                new GeoPoint3(40, 60, 0),
                "DEFD",
                "TAGD",
                "PRMD",
                db.TextStyleTable["ST_B"]
            )
            {
                Height = 2.0,
                Rotation = 0.0,
            };

            document.ApplyEdit("draw", null, s =>
            {
                s.Append(document.ModelSpace, textSrc);
                s.Append(document.ModelSpace, textDst);
                s.Append(document.ModelSpace, mtextFromText);
                s.Append(document.ModelSpace, attDefFromText);
                s.Append(document.ModelSpace, mtextSrc);
                s.Append(document.ModelSpace, mtextDst);
                s.Append(document.ModelSpace, textFromMText);
                s.Append(document.ModelSpace, attDefFromMText);
                s.Append(document.ModelSpace, mtextNoBg);
                s.Append(document.ModelSpace, attDefSrc);
                s.Append(document.ModelSpace, mtextFromAttDef);
                s.Append(document.ModelSpace, attDefDst);
            });

            CadCommandSession session = Session(document);

            // TEXT -> TEXT, MTEXT, ATTDEF
            Run(
                session,
                "MATCHPROP",
                new[] { textSrc.Handle },
                new[] { textDst.Handle, mtextFromText.Handle, attDefFromText.Handle },
                Enter
            );

            DxfDBText matchedText = Entity<DxfDBText>(document, textDst.Handle);
            Assert.Equal("ST_A", matchedText.TextStyleName);
            Assert.Equal(5.0, matchedText.Height, 9);
            Assert.Equal(0.5, matchedText.Rotation, 9);
            Assert.Equal(1.5, matchedText.WidthFactor, 9);
            Assert.Equal(0.25, matchedText.Oblique, 9);
            Assert.True(matchedText.IsMirroredInX);
            Assert.True(matchedText.IsMirroredInY);
            Assert.Equal(DxfTextHorizontalMode.TextLeft, matchedText.HorizontalMode);
            Assert.Equal(DxfTextVerticalMode.TextBase, matchedText.VerticalMode);

            DxfMText matchedMTextFromText = Entity<DxfMText>(document, mtextFromText.Handle);
            Assert.Equal("ST_A", matchedMTextFromText.TextStyleName);
            Assert.Equal(5.0, matchedMTextFromText.TextHeight, 9);
            Assert.Equal(0.5, matchedMTextFromText.Rotation, 9);
            Assert.Equal(30.0, matchedMTextFromText.Width, 9);
            Assert.Equal(DxfAttachmentPoint.MiddleCenter, matchedMTextFromText.Attachment);

            DxfAttributeDefinition matchedAttDefFromText = Entity<DxfAttributeDefinition>(
                document,
                attDefFromText.Handle
            );
            Assert.Equal("ST_A", matchedAttDefFromText.TextStyleName);
            Assert.Equal(5.0, matchedAttDefFromText.Height, 9);
            Assert.Equal(0.5, matchedAttDefFromText.Rotation, 9);
            Assert.Equal(1.5, matchedAttDefFromText.WidthFactor, 9);
            Assert.Equal(0.25, matchedAttDefFromText.Oblique, 9);
            Assert.True(matchedAttDefFromText.IsMirroredInX);
            Assert.True(matchedAttDefFromText.IsMirroredInY);

            // MTEXT -> MTEXT, TEXT, ATTDEF
            Run(
                session,
                "MATCHPROP",
                new[] { mtextSrc.Handle },
                new[] { mtextDst.Handle, textFromMText.Handle, attDefFromMText.Handle },
                Enter
            );

            DxfMText matchedMText = Entity<DxfMText>(document, mtextDst.Handle);
            Assert.Equal("ST_A", matchedMText.TextStyleName);
            Assert.Equal(6.0, matchedMText.TextHeight, 9);
            Assert.Equal(50.0, matchedMText.Width, 9);
            Assert.Equal(DxfAttachmentPoint.BottomRight, matchedMText.Attachment);
            Assert.Equal(0.4, matchedMText.Rotation, 9);
            Assert.Equal(DxfLineSpacingStyle.Exactly, matchedMText.LineSpacingStyle);
            Assert.Equal(1.5, matchedMText.LineSpacingFactor, 9);
            Assert.True(matchedMText.BackgroundFill);
            Assert.False(matchedMText.UseBackgroundColor);
            Assert.Equal(3, matchedMText.BackgroundFillColor.ColorIndex);
            Assert.Equal(1.25, matchedMText.BackgroundScaleFactor, 9);

            DxfDBText matchedTextFromMText = Entity<DxfDBText>(document, textFromMText.Handle);
            Assert.Equal("ST_A", matchedTextFromMText.TextStyleName);
            Assert.Equal(6.0, matchedTextFromMText.Height, 9);
            Assert.Equal(0.4, matchedTextFromMText.Rotation, 9);
            Assert.Equal(0.8, matchedTextFromMText.WidthFactor, 9);
            Assert.Equal(0.1, matchedTextFromMText.Oblique, 9);

            DxfAttributeDefinition matchedAttDefFromMText = Entity<DxfAttributeDefinition>(
                document,
                attDefFromMText.Handle
            );
            Assert.Equal("ST_A", matchedAttDefFromMText.TextStyleName);
            Assert.Equal(6.0, matchedAttDefFromMText.Height, 9);
            Assert.Equal(0.4, matchedAttDefFromMText.Rotation, 9);

            // MTEXT without background mask and Width=0 clears mask and sets Width=0 on destination MTEXT.
            Run(session, "MATCHPROP", new[] { mtextNoBg.Handle }, new[] { mtextDst.Handle }, Enter);
            matchedMText = Entity<DxfMText>(document, mtextDst.Handle);
            Assert.Equal(0.0, matchedMText.Width, 9);
            Assert.Equal(DxfAttachmentPoint.MiddleCenter, matchedMText.Attachment);
            Assert.Equal(DxfLineSpacingStyle.AtLeast, matchedMText.LineSpacingStyle);
            Assert.Equal(1.0, matchedMText.LineSpacingFactor, 9);
            Assert.False(matchedMText.BackgroundFill);

            // ATTDEF -> MTEXT and ATTDEF
            Run(
                session,
                "MATCHPROP",
                new[] { attDefSrc.Handle },
                new[] { mtextFromAttDef.Handle, attDefDst.Handle },
                Enter
            );
            Assert.Equal(0.6, Entity<DxfMText>(document, mtextFromAttDef.Handle).Rotation, 9);
            DxfAttributeDefinition matchedAttDef = Entity<DxfAttributeDefinition>(document, attDefDst.Handle);
            Assert.Equal(0.6, matchedAttDef.Rotation, 9);
            Assert.Equal(1.3, matchedAttDef.WidthFactor, 9);
            Assert.Equal(0.2, matchedAttDef.Oblique, 9);
            Assert.False(matchedAttDef.IsMirroredInX);
            Assert.True(matchedAttDef.IsMirroredInY);
        }

        // H2: LEADER and TOLERANCE take part as source and target (style name and DSTYLE override xdata).
        [Fact]
        public void H2_MatchProp_Dimension_MatchesLeaderAndToleranceAsSourceAndTarget()
        {
            var db = new DxfDatabase("AC1027");
            db.DimStyleTable.Add(
                new DxfDimStyleTableRecord
                {
                    Name = "DS_A",
                    Dimtxt = 4.0,
                    Dimasz = 3.5,
                }
            );
            db.DimStyleTable.Add(
                new DxfDimStyleTableRecord
                {
                    Name = "DS_B",
                    Dimtxt = 1.5,
                    Dimasz = 1.0,
                }
            );

            var leaderDst = new DxfLeader { DimensionStyleName = "DS_B" };
            leaderDst.AppendVertex(new GeoPoint3(60, 0, 0));
            leaderDst.AppendVertex(new GeoPoint3(70, 5, 0));

            var tolDst = new DxfTolerance
            {
                Location = new GeoPoint3(80, 0, 0),
                Text = "%%v0.1",
                DimensionStyleName = "DS_B",
            };
            var tolClean = new DxfTolerance
            {
                Location = new GeoPoint3(100, 0, 0),
                Text = "%%v0.2",
                DimensionStyleName = "DS_A",
            };

            db.ModelSpace.AppendEntity(leaderDst);
            db.ModelSpace.AppendEntity(tolDst);
            db.ModelSpace.AppendEntity(tolClean);
            CadDocument document = CadDocument.From(db, "h2-dim.dxf");
            CadCommandSession session = Session(document);

            Run(session, "-DIMSTYLE", "Restore", "DS_A");
            Run(session, "DIMLINEAR", P(0, 0), P(20, 0), P(10, 5));
            DxfRotatedDimension dimSrc = document.ModelSpace.Block.OfType<DxfRotatedDimension>().Single();
            dimSrc.Dimclrd = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 5);
            string dimSrcHandle = dimSrc.Handle;

            Run(session, "-DIMSTYLE", "Restore", "DS_B");
            Run(session, "DIMLINEAR", P(30, 0), P(50, 0), P(40, 5));
            string dimDstHandle = document
                .ModelSpace.Block.OfType<DxfRotatedDimension>()
                .Single(d => d.Handle != dimSrcHandle)
                .Handle;

            // DIMENSION -> LEADER and TOLERANCE
            Run(session, "MATCHPROP", new[] { dimSrcHandle }, new[] { leaderDst.Handle, tolDst.Handle }, Enter);

            DxfLeader matchedLeader = Entity<DxfLeader>(document, leaderDst.Handle);
            Assert.Equal("DS_A", matchedLeader.DimensionStyleName);
            Assert.Equal(5, matchedLeader.GetDimstyleData().Dimclrd.ColorIndex);

            DxfTolerance matchedTol = Entity<DxfTolerance>(document, tolDst.Handle);
            Assert.Equal("DS_A", matchedTol.DimensionStyleName);
            Assert.Equal(5, matchedTol.GetDimstyleData().Dimclrd.ColorIndex);

            // LEADER -> DIMENSION (dimDst starts on DS_B with no overrides)
            Run(session, "MATCHPROP", new[] { leaderDst.Handle }, new[] { dimDstHandle }, Enter);

            DxfRotatedDimension matchedDim = Entity<DxfRotatedDimension>(document, dimDstHandle);
            Assert.Equal("DS_A", matchedDim.DimensionStyleName);
            Assert.Equal(5, matchedDim.GetDimstyleData().Dimclrd.ColorIndex);

            // Reset dimDst & leaderDst to DS_B with DIMCLRD=2 override, then TOLERANCE -> DIMENSION & LEADER
            matchedDim.DimensionStyleName = "DS_B";
            matchedDim.Dimclrd = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 2);
            matchedLeader.DimensionStyleName = "DS_B";
            DxfDimStyleTableRecord leaderData = matchedLeader.GetDimstyleData();
            leaderData.Dimclrd = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 2);
            matchedLeader.SetDimstyleData(leaderData);

            Run(session, "MATCHPROP", new[] { tolDst.Handle }, new[] { dimDstHandle, leaderDst.Handle }, Enter);

            Assert.Equal("DS_A", Entity<DxfRotatedDimension>(document, dimDstHandle).DimensionStyleName);
            Assert.Equal(5, Entity<DxfRotatedDimension>(document, dimDstHandle).GetDimstyleData().Dimclrd.ColorIndex);
            Assert.Equal("DS_A", Entity<DxfLeader>(document, leaderDst.Handle).DimensionStyleName);
            Assert.Equal(5, Entity<DxfLeader>(document, leaderDst.Handle).GetDimstyleData().Dimclrd.ColorIndex);

            // Source without overrides clears existing DSTYLE overrides on DIMENSION, LEADER, and TOLERANCE.
            Run(
                session,
                "MATCHPROP",
                new[] { tolClean.Handle },
                new[] { dimDstHandle, leaderDst.Handle, tolDst.Handle },
                Enter
            );

            Assert.Equal(0, Entity<DxfRotatedDimension>(document, dimDstHandle).GetDimstyleData().Dimclrd.ColorIndex);
            Assert.Equal(0, Entity<DxfLeader>(document, leaderDst.Handle).GetDimstyleData().Dimclrd.ColorIndex);
            Assert.Equal(0, Entity<DxfTolerance>(document, tolDst.Handle).GetDimstyleData().Dimclrd.ColorIndex);
            Assert.Null(Entity<DxfRotatedDimension>(document, dimDstHandle).GetXDataForApplication("ACAD"));
            Assert.Null(Entity<DxfLeader>(document, leaderDst.Handle).GetXDataForApplication("ACAD"));
            Assert.Null(Entity<DxfTolerance>(document, tolDst.Handle).GetXDataForApplication("ACAD"));
        }

        // H3: Heavy 2D POLYLINE as source and target (constant width on header and every VERTEX, Plinegen, thickness).
        [Fact]
        public void H3_MatchProp_Polyline_MatchesHeavy2dPolylineBothWays_AndPreservesWidthWhenSourceVaries()
        {
            CadDocument document = Blank();

            var lwConst = new DxfPolyline { Plinegen = true, Thickness = 4.0 };
            lwConst.AddVertexAt(0, new GeoPoint2(0, 0), 0.0, 2.5, 2.5);
            lwConst.AddVertexAt(1, new GeoPoint2(10, 0), 0.0, 2.5, 2.5);
            lwConst.AddVertexAt(2, new GeoPoint2(20, 10), 0.0, 2.5, 2.5);
            lwConst.ConstantWidth = 2.5;

            var p2dDstFromLw = new DxfPolyline2d(
                DxfPoly2dType.SimplePoly,
                new[] { new GeoPoint3(40, 0, 0), new GeoPoint3(50, 0, 0), new GeoPoint3(60, 10, 0) },
                0.0,
                false,
                0.0,
                0.0,
                null
            );

            var p2dConstSrc = new DxfPolyline2d(
                DxfPoly2dType.SimplePoly,
                new[] { new GeoPoint3(0, 30, 0), new GeoPoint3(10, 30, 0), new GeoPoint3(20, 40, 0) },
                0.0,
                false,
                3.0,
                3.0,
                null
            )
            {
                LinetypeGenerationOn = true,
                Thickness = 3.5,
            };

            var lwDstFromP2d = new DxfPolyline();
            lwDstFromP2d.AddVertexAt(0, new GeoPoint2(40, 30), 0.0, 0.0, 0.0);
            lwDstFromP2d.AddVertexAt(1, new GeoPoint2(50, 30), 0.0, 0.0, 0.0);

            var p2dDstFromP2d = new DxfPolyline2d(
                DxfPoly2dType.SimplePoly,
                new[] { new GeoPoint3(80, 30, 0), new GeoPoint3(90, 30, 0) },
                0.0,
                false,
                0.0,
                0.0,
                null
            );

            var p2dVaryingSrc = new DxfPolyline2d(
                DxfPoly2dType.SimplePoly,
                new[] { new GeoPoint3(0, 60, 0), new GeoPoint3(10, 60, 0), new GeoPoint3(20, 70, 0) },
                0.0,
                false,
                1.0,
                3.0,
                null
            )
            {
                LinetypeGenerationOn = true,
                Thickness = 2.5,
            };

            var lwDstFromVarying = new DxfPolyline();
            lwDstFromVarying.AddVertexAt(0, new GeoPoint2(40, 60), 0.0, 5.0, 5.0);
            lwDstFromVarying.AddVertexAt(1, new GeoPoint2(50, 60), 0.0, 5.0, 5.0);
            lwDstFromVarying.ConstantWidth = 5.0;

            document.ApplyEdit("draw", null, s =>
            {
                s.Append(document.ModelSpace, lwConst);
                s.Append(document.ModelSpace, p2dDstFromLw);
                s.Append(document.ModelSpace, p2dConstSrc);
                s.Append(document.ModelSpace, lwDstFromP2d);
                s.Append(document.ModelSpace, p2dDstFromP2d);
                s.Append(document.ModelSpace, p2dVaryingSrc);
                s.Append(document.ModelSpace, lwDstFromVarying);
            });

            CadCommandSession session = Session(document);

            // LWPOLYLINE (constant width 2.5) -> heavy 2D POLYLINE
            Run(session, "MATCHPROP", new[] { lwConst.Handle }, new[] { p2dDstFromLw.Handle }, Enter);
            DxfPolyline2d matchedP2d = Entity<DxfPolyline2d>(document, p2dDstFromLw.Handle);
            Assert.True(matchedP2d.LinetypeGenerationOn);
            Assert.Equal(4.0, matchedP2d.Thickness, 9);
            Assert.Equal(2.5, matchedP2d.DefaultStartWidth, 9);
            Assert.Equal(2.5, matchedP2d.DefaultEndWidth, 9);
            Assert.All(matchedP2d, v =>
            {
                Assert.Equal(2.5, v.StartWidth, 9);
                Assert.Equal(2.5, v.EndWidth, 9);
            });

            // Heavy 2D POLYLINE (constant width 3.0) -> LWPOLYLINE and heavy 2D POLYLINE
            Run(
                session,
                "MATCHPROP",
                new[] { p2dConstSrc.Handle },
                new[] { lwDstFromP2d.Handle, p2dDstFromP2d.Handle },
                Enter
            );
            DxfPolyline matchedLw = Entity<DxfPolyline>(document, lwDstFromP2d.Handle);
            Assert.True(matchedLw.Plinegen);
            Assert.Equal(3.5, matchedLw.Thickness, 9);
            Assert.Equal(3.0, matchedLw.ConstantWidth, 9);
            Assert.Equal(3.0, matchedLw.GetStartWidthAt(0), 9);
            Assert.Equal(3.0, matchedLw.GetEndWidthAt(0), 9);

            DxfPolyline2d matchedP2d2 = Entity<DxfPolyline2d>(document, p2dDstFromP2d.Handle);
            Assert.True(matchedP2d2.LinetypeGenerationOn);
            Assert.Equal(3.5, matchedP2d2.Thickness, 9);
            Assert.Equal(3.0, matchedP2d2.DefaultStartWidth, 9);
            Assert.Equal(3.0, matchedP2d2.DefaultEndWidth, 9);
            Assert.All(matchedP2d2, v =>
            {
                Assert.Equal(3.0, v.StartWidth, 9);
                Assert.Equal(3.0, v.EndWidth, 9);
            });

            // Heavy 2D POLYLINE (varying width 1..3) -> LWPOLYLINE (width 5.0): preserves width 5.0, copies Plinegen + Thickness
            Run(session, "MATCHPROP", new[] { p2dVaryingSrc.Handle }, new[] { lwDstFromVarying.Handle }, Enter);
            DxfPolyline keptLw = Entity<DxfPolyline>(document, lwDstFromVarying.Handle);
            Assert.True(keptLw.Plinegen);
            Assert.Equal(2.5, keptLw.Thickness, 9);
            Assert.Equal(5.0, keptLw.ConstantWidth, 9);
        }

        // H9: Viewport does NOT copy Locked; copies Display On/Off and ShadePlot (both directions).
        [Fact]
        public void H9_MatchProp_Viewport_DoesNotCopyLocked_CopiesDisplayOnOffAndShadePlot()
        {
            CadDocument document = LayoutTests.TwoViewports();
            CadSpace plan = document.Spaces.Single(s => s.Name == "Plan");
            List<string> handles = document
                .GetDisplay(plan)
                .Items.OfType<DisplayViewport2>()
                .OrderBy(v => v.CenterX)
                .Select(v => v.Handle)
                .ToList();

            DxfViewport vp0 = Entity<DxfViewport>(document, handles[0]);
            DxfViewport vp1 = Entity<DxfViewport>(document, handles[1]);

            // Source vp1: Locked=true, On=false, ShadePlot=Hidden; Target vp0: Locked=false, On=true, ShadePlot=AsDisplayed.
            vp1.Locked = true;
            vp1.On = false;
            vp1.ShadePlot = DxfShadePlotType.Hidden;
            vp1.HiddenLinesRemoved = true;
            vp0.Locked = false;
            vp0.On = true;
            vp0.ShadePlot = DxfShadePlotType.AsDisplayed;
            vp0.HiddenLinesRemoved = false;

            CadCommandSession session = Session(document);
            Run(session, "MATCHPROP", new[] { handles[1] }, new[] { handles[0] }, Enter);

            vp0 = Entity<DxfViewport>(document, handles[0]);
            Assert.False(vp0.Locked);
            Assert.False(vp0.On);
            Assert.Equal(DxfShadePlotType.Hidden, vp0.ShadePlot);
            Assert.True(vp0.HiddenLinesRemoved);

            // Reverse: Source vp1 Unlocked + On + Wireframe -> Target vp0 Locked + Off + Hidden:
            // Target keeps Locked=true, becomes On=true and ShadePlot=Wireframe.
            vp1 = Entity<DxfViewport>(document, handles[1]);
            vp1.Locked = false;
            vp1.On = true;
            vp1.ShadePlot = DxfShadePlotType.Wireframe;
            vp1.HiddenLinesRemoved = false;
            vp0.Locked = true;

            Run(session, "MATCHPROP", new[] { handles[1] }, new[] { handles[0] }, Enter);

            vp0 = Entity<DxfViewport>(document, handles[0]);
            Assert.True(vp0.Locked);
            Assert.True(vp0.On);
            Assert.Equal(DxfShadePlotType.Wireframe, vp0.ShadePlot);
            Assert.False(vp0.HiddenLinesRemoved);
        }

        // Of a viewport of a file of another program whose shade plot (170) and flag of hidden lines (0x800 of group 90) disagree,
        // the shade plot is copied, by which AutoCAD 2021 plots.
        [Theory]
        [InlineData(DxfShadePlotType.Hidden, false)]
        [InlineData(DxfShadePlotType.AsDisplayed, true)]
        [InlineData(DxfShadePlotType.Wireframe, true)]
        [InlineData(DxfShadePlotType.Rendered, true)]
        public void MatchProp_OfAViewportWhoseHiddenFlagDisagrees_CopiesTheShadePlot(DxfShadePlotType shade, bool flag)
        {
            CadDocument document = LayoutTests.TwoViewports();
            CadSpace plan = document.Spaces.Single(s => s.Name == "Plan");
            List<string> handles = document
                .GetDisplay(plan)
                .Items.OfType<DisplayViewport2>()
                .OrderBy(v => v.CenterX)
                .Select(v => v.Handle)
                .ToList();
            Entity<DxfViewport>(document, handles[1]).ShadePlot = shade;
            string[] lines = document.Database.ToText().Replace("\r\n", "\n").Split('\n');
            int at = Enumerable
                .Range(0, lines.Length / 2)
                .First(i => lines[2 * i].Trim() == "5" && lines[2 * i + 1].Trim() == handles[1]);

            while (lines[2 * at].Trim() != "90")
            {
                at++;
            }

            int status = int.Parse(lines[2 * at + 1], CultureInfo.InvariantCulture);
            status = flag ? status | 0x800 : status & ~0x800;
            lines[2 * at + 1] = status.ToString(CultureInfo.InvariantCulture);
            document = CadDocument.From(DxfDatabase.Parse(string.Join("\n", lines)));
            DxfViewport source = Entity<DxfViewport>(document, handles[1]);
            Assert.Equal(shade, source.ShadePlot);
            Assert.Equal(flag, source.HiddenLinesRemoved);

            Run(Session(document), "MATCHPROP", new[] { handles[1] }, new[] { handles[0] }, Enter);

            Assert.Equal(shade, Entity<DxfViewport>(document, handles[0]).ShadePlot);
        }

        // M1: MATCHMODE system variable (default 262143, AutoCAD bits), pre-selection 2+ message,
        // and per-object locked-layer destination message.
        [Fact]
        public void M1_MatchProp_MatchModeVariable_PreSelection2Plus_AndLockedTargetMessage()
        {
            CadDocument document = Blank();
            DxfDatabase db = document.Database;
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "L1" });
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "LOCK1", IsLocked = true });

            var src = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0))
            {
                Layer = "L1",
                Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 1),
                Thickness = 5.0,
            };
            var dst = new DxfLine(new GeoPoint3(0, 10, 0), new GeoPoint3(10, 10, 0));
            var lk1 = new DxfLine(new GeoPoint3(0, 20, 0), new GeoPoint3(10, 20, 0)) { Layer = "LOCK1" };
            var lk2 = new DxfLine(new GeoPoint3(0, 30, 0), new GeoPoint3(10, 30, 0)) { Layer = "LOCK1" };
            document.ApplyEdit("draw", null, s =>
            {
                s.Append(document.ModelSpace, src);
                s.Append(document.ModelSpace, dst);
                s.Append(document.ModelSpace, lk1);
                s.Append(document.ModelSpace, lk2);
            });

            CadCommandSession session = Session(document);

            // 1. MATCHMODE variable registered, App storage, default 262143, range 0..262143.
            CadSystemVariable variable = session.Registry.FindVariable("MATCHMODE");
            Assert.NotNull(variable);
            Assert.Equal(CadVariableStorage.App, variable.Storage);
            Assert.Equal("262143", variable.GetValue(session));

            Run(session, "MATCHMODE");
            Assert.Equal("Enter new value for MATCHMODE <262143>:", session.PromptText);
            Run(session, "-1");
            Assert.True(session.IsRunning);
            Run(session, "262144");
            Assert.True(session.IsRunning);
            // Bit 1 (Layer = 2) + Bit 3 (Thickness = 8) = 10 -> Color (bit 0 = 1) OFF.
            Run(session, "10");
            Assert.False(session.IsRunning);
            Assert.Equal("10", variable.GetValue(session));
            Assert.Equal(CadMatchProperties.Layer | CadMatchProperties.Thickness, session.MatchProperties);

            // Copying honours MATCHMODE=10 (Layer + Thickness, NOT Color).
            Run(session, "MATCHPROP", new[] { src.Handle }, new[] { dst.Handle }, Enter);
            Assert.Contains("Current active settings:  Layer Thickness", session.History);
            DxfLine matchedDst = Entity<DxfLine>(document, dst.Handle);
            Assert.Equal("L1", matchedDst.Layer);
            Assert.Equal(5.0, matchedDst.Thickness, 9);
            Assert.True(matchedDst.Color.IsByLayer);

            // Restore via SETVAR MATCHMODE 262143.
            Run(session, "SETVAR", "MATCHMODE", "262143");
            Assert.Equal(CadMatchProperties.All, session.MatchProperties);

            // 2. Pre-selection of 2+ entities writes "Only one entity can be selected as source object." and prompts for source.
            document.Selection.Set(new[] { src.Handle, dst.Handle });
            Run(session, "MATCHPROP");
            Assert.Contains("Only one entity can be selected as source object.", session.History);
            Assert.Equal("Select source object:", session.PromptText);
            Run(session, Esc);

            // 3. Locked destination objects print per-object AutoCAD wording.
            int beforeLocked = session.History.Count;
            Run(session, "MATCHPROP", new[] { src.Handle }, new[] { lk1.Handle, lk2.Handle }, Enter);
            List<string> lockedLines = session
                .History.Skip(beforeLocked)
                .Where(h => h == "Destination object on a locked layer. Cannot be updated.")
                .ToList();
            Assert.Equal(2, lockedLines.Count);
            Assert.DoesNotContain("2 were on a locked layer.", session.History.Skip(beforeLocked));
        }

        // L4: "Current active settings:" has two spaces after the colon and includes PlotStyle on CTB drawings too.
        [Fact]
        public void L4_MatchProp_CurrentActiveSettings_HasTwoSpacesAndListsPlotStyleOnCtb()
        {
            CadDocument ctb = Blank();
            var line = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0));
            ctb.ApplyEdit("draw", null, s => s.Append(ctb.ModelSpace, line));
            Assert.True(ctb.Database.PlotStyleMode);

            CadCommandSession ctbSession = Session(ctb);
            Run(ctbSession, "MATCHPROP", new[] { line.Handle }, Esc);
            Assert.Contains(AllActiveSettingsLine, ctbSession.History);

            // STB drawing produces the exact same active settings line.
            var stbDb = new DxfDatabase("AC1027");
            stbDb.SetHeader("$PSTYLEMODE", new DxfTypedValue(290, "0"));
            var stbLine = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0));
            stbDb.ModelSpace.AppendEntity(stbLine);
            CadDocument stb = CadDocument.From(stbDb, "stb.dxf");
            CadCommandSession stbSession = Session(stb);
            Run(stbSession, "MATCHPROP", new[] { stbLine.Handle }, Esc);
            Assert.Contains(AllActiveSettingsLine, stbSession.History);
        }

        [Fact]
        public void MatchPropertiesSetter_KeepsTheMatchmodeBitsTheFlagsDoNotModel()
        {
            CadCommandSession session = Session(Blank());

            session.MatchProperties = session.MatchProperties;

            // Material (8192), Shadow display (16384) and Center object (131072) stay set, as AutoCAD 2021's 262143.
            Assert.Equal("262143", session.Registry.FindVariable("MATCHMODE").GetValue(session));
        }
    }
}

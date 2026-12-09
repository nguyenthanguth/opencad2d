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
    /// Parity checks for CHANGE and CHPROP against AutoCAD 2021 (audit59 H4, H5, M2, M3, L1, L3): Properties Elev,
    /// change point on TEXT/ATTDEF and LINE, Thickness refusal notices, Color validation messages and Material lookup.
    /// </summary>
    public class ChangeParityTests
    {
        private static CadCommandSession Start(CadDocument document, params object[] inputs)
        {
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            return Run(session, inputs);
        }

        [Fact]
        public void ChangeElev_RefusesTiltedLineWithDifferingZCoordinatesMessage_AndMovesFlatLine()
        {
            CadDocument document = Blank();
            var tilted1 = new DxfLine(new GeoPoint3(0, 40, 0), new GeoPoint3(10, 40, 5));
            var tilted2 = new DxfLine(new GeoPoint3(0, 50, 1), new GeoPoint3(10, 50, 6));
            var flat = new DxfLine(new GeoPoint3(0, 60, 2), new GeoPoint3(10, 60, 2));
            document.ApplyEdit("draw", null, s =>
            {
                s.Append(document.ModelSpace, tilted1);
                s.Append(document.ModelSpace, tilted2);
                s.Append(document.ModelSpace, flat);
            });

            CadCommandSession session = Start(
                document,
                "CHANGE",
                new[] { tilted1.Handle, tilted2.Handle, flat.Handle },
                Enter,
                "P",
                "E",
                "10",
                Enter
            );

            Assert.Single(session.History, line =>
                line == "Cannot change elevation of objects with differing Z coordinates."
            );

            DxfLine afterTilted1 = Entity<DxfLine>(document, tilted1.Handle);
            Near(new GeoPoint3(0, 40, 0), afterTilted1.StartPoint);
            Near(new GeoPoint3(10, 40, 5), afterTilted1.EndPoint);

            DxfLine afterTilted2 = Entity<DxfLine>(document, tilted2.Handle);
            Near(new GeoPoint3(0, 50, 1), afterTilted2.StartPoint);
            Near(new GeoPoint3(10, 50, 6), afterTilted2.EndPoint);

            DxfLine afterFlat = Entity<DxfLine>(document, flat.Handle);
            Near(new GeoPoint3(0, 60, 10), afterFlat.StartPoint);
            Near(new GeoPoint3(10, 60, 10), afterFlat.EndPoint);
        }

        [Fact]
        public void ChangeElev_MovesSolidRayXlineSplineLeaderAndDimensionToNewZ()
        {
            CadDocument document = Blank();
            var solid = new DxfSolid(
                new GeoPoint3(0, 50, 0),
                new GeoPoint3(5, 50, 0),
                new GeoPoint3(0, 55, 0),
                new GeoPoint3(5, 55, 0)
            );
            var ray = new DxfRay { BasePoint = new GeoPoint3(0, 60, 0), UnitDir = new GeoVector3(1, 0, 0) };
            var xline = new DxfXline { BasePoint = new GeoPoint3(0, 65, 0), UnitDir = new GeoVector3(1, 0, 0) };
            var spline = new DxfSpline(
                2,
                true,
                false,
                false,
                new[] { new GeoPoint3(0, 75, 0), new GeoPoint3(5, 80, 0), new GeoPoint3(10, 75, 0) },
                new[] { 0.0, 0.0, 0.0, 1.0, 1.0, 1.0 },
                new[] { 1.0, 1.0, 1.0 },
                1E-10,
                1E-9
            );
            var leader = new DxfLeader { DimensionStyleName = "Standard" };
            leader.AppendVertex(new GeoPoint3(0, 85, 0));
            leader.AppendVertex(new GeoPoint3(5, 90, 0));

            CadEditResult added = document.ApplyEdit("draw", null, s =>
            {
                s.Append(document.ModelSpace, solid);
                s.Append(document.ModelSpace, ray);
                s.Append(document.ModelSpace, xline);
                s.Append(document.ModelSpace, spline);
                s.Append(document.ModelSpace, leader);
            });
            Assert.True(added.Succeeded, added.Message);

            Start(document, "DIMLINEAR", P(0, 115), P(10, 115), P(5, 120));
            DxfRotatedDimension dim = Assert.Single(All<DxfRotatedDimension>(document.ModelSpace));

            CadCommandSession session = Start(
                document,
                "CHANGE",
                new[] { solid.Handle, ray.Handle, xline.Handle, spline.Handle, leader.Handle, dim.Handle },
                Enter,
                "P",
                "E"
            );
            Assert.Equal("Specify new elevation <0.0000>:", session.PromptText);
            Run(session, "12.5", Enter);

            DxfSolid afterSolid = Entity<DxfSolid>(document, solid.Handle);
            for (short i = 0; i < 4; i++)
            {
                Assert.Equal(12.5, afterSolid.GetPointAt(i).Z, 9);
            }

            Assert.Equal(12.5, Entity<DxfRay>(document, ray.Handle).BasePoint.Z, 9);
            Assert.Equal(12.5, Entity<DxfXline>(document, xline.Handle).BasePoint.Z, 9);

            DxfSpline afterSpline = Entity<DxfSpline>(document, spline.Handle);
            for (int i = 0; i < afterSpline.NumControlPoints; i++)
            {
                Assert.Equal(12.5, afterSpline.GetControlPointAt(i).Z, 9);
            }

            DxfLeader afterLeader = Entity<DxfLeader>(document, leader.Handle);
            for (int i = 0; i < afterLeader.NumVertices; i++)
            {
                Assert.Equal(12.5, afterLeader.VertexAt(i).Z, 9);
            }

            DxfRotatedDimension afterDim = Entity<DxfRotatedDimension>(document, dim.Handle);
            Assert.Equal(12.5, afterDim.Elevation, 9);
            Assert.Equal(12.5, afterDim.XLine1Point.Z, 9);
            Assert.Equal(12.5, afterDim.XLine2Point.Z, 9);
            Assert.Equal(12.5, afterDim.DimLinePoint.Z, 9);
        }

        [Fact]
        public void ChangeElev_RefusesToleranceAndMlineWithAutoCadMessages()
        {
            CadDocument document = Blank();
            var tolerance = new DxfTolerance
            {
                Location = new GeoPoint3(40, 10, 0),
                Text = "%%v0.1",
                DimensionStyleName = "Standard",
            };
            document.ApplyEdit("draw-tol", null, s => s.Append(document.ModelSpace, tolerance));

            CadCommandSession drawMline = Start(document, "MLINE", P(0, 30), P(10, 30), Enter);
            Assert.False(drawMline.IsRunning);
            DxfEntity mline = Assert.Single(document.ModelSpace.Block, e =>
                string.Equals(e.DxfName, "MLINE", StringComparison.OrdinalIgnoreCase)
            );

            CadCommandSession session = Start(
                document,
                "CHANGE",
                new[] { tolerance.Handle, mline.Handle },
                Enter,
                "P",
                "E",
                "15.0",
                Enter
            );

            Assert.Contains("Cannot change elevation of TOLERANCE.", session.History);
            Assert.Contains("Cannot change elevation of MLINE.", session.History);
            Assert.Equal(0.0, Entity<DxfTolerance>(document, tolerance.Handle).Location.Z, 9);
            Assert.DoesNotContain(((DxfUnknownEntity)document.FindEntity(mline.Handle)).Groups, g =>
                g.TypeCode == 31
                && Math.Abs(double.Parse(g.Value, System.Globalization.CultureInfo.InvariantCulture) - 15.0) < 1E-6
            );
        }

        [Fact]
        public void ChangeElev_RemovesHatchAssociativityWithNotice_AndLeavesNonAssociativeQuiet()
        {
            CadDocument document = Blank();
            var rect1 = new DxfPolyline { Closed = true };
            rect1.AddVertexAt(0, P(0, 10), 0, 0, 0);
            rect1.AddVertexAt(1, P(10, 10), 0, 0, 0);
            rect1.AddVertexAt(2, P(10, 20), 0, 0, 0);
            rect1.AddVertexAt(3, P(0, 20), 0, 0, 0);

            var assocHatch = new DxfHatch();
            assocHatch.SetHatchPattern(DxfHatchPatternType.PreDefined, "SOLID");

            var nonAssocHatch = new DxfHatch { Associative = false };
            nonAssocHatch.SetHatchPattern(DxfHatchPatternType.PreDefined, "SOLID");

            document.ApplyEdit("draw", null, s =>
            {
                s.Append(document.ModelSpace, rect1);
                s.Append(document.ModelSpace, assocHatch);
                assocHatch.AppendLoop(
                    DxfHatchLoopTypes.External | DxfHatchLoopTypes.Polyline,
                    new[] { P(0, 10), P(10, 10), P(10, 20), P(0, 20) },
                    null
                );
                assocHatch.SetAssociatedObjects(new[] { new DxfEntity[] { rect1 } });
                s.Append(document.ModelSpace, nonAssocHatch);
                nonAssocHatch.AppendLoop(
                    DxfHatchLoopTypes.External | DxfHatchLoopTypes.Polyline,
                    new[] { P(20, 10), P(30, 10), P(30, 20), P(20, 20) },
                    null
                );
            });

            Assert.True(Entity<DxfHatch>(document, assocHatch.Handle).Associative);

            CadCommandSession session1 = Start(
                document,
                "CHANGE",
                new[] { assocHatch.Handle },
                Enter,
                "P",
                "E",
                "15.0",
                Enter
            );
            Assert.Contains("Hatch boundary associativity removed.", session1.History);
            DxfHatch afterAssoc = Entity<DxfHatch>(document, assocHatch.Handle);
            Assert.Equal(15.0, afterAssoc.Elevation, 9);
            Assert.False(afterAssoc.Associative);

            CadCommandSession session2 = Start(
                document,
                "CHANGE",
                new[] { nonAssocHatch.Handle },
                Enter,
                "P",
                "E",
                "15.0",
                Enter
            );
            Assert.DoesNotContain("Hatch boundary associativity removed.", session2.History);
            Assert.Equal(15.0, Entity<DxfHatch>(document, nonAssocHatch.Handle).Elevation, 9);
        }

        [Fact]
        public void ChangeElev_MovesInsertToNewZ_WhileKeepingAttributesAtOriginalZ()
        {
            CadDocument document = Blank();
            var def = new DxfBlockTableRecord { Name = "BLK_E" };
            document.Database.BlockTable.Add(def);
            def.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(5, 0, 0)));

            var insert = new DxfBlockReference(new GeoPoint3(20, 10, 0), def);
            var attrib = new DxfAttributeReference
            {
                Tag = "T",
                TextString = "VAL1",
                Height = 1.0,
                Position = new GeoPoint3(21, 11, 0),
            };

            document.ApplyEdit("draw", null, s =>
            {
                s.Append(document.ModelSpace, insert);
                insert.AttributeCollection.AppendAttribute(attrib);
            });

            Start(document, "CHANGE", new[] { insert.Handle }, Enter, "P", "E", "15.0", Enter);

            DxfBlockReference afterInsert = Entity<DxfBlockReference>(document, insert.Handle);
            Assert.Equal(15.0, afterInsert.Position.Z, 9);
            DxfAttributeReference afterAttrib = Assert.Single(afterInsert.AttributeCollection);
            Assert.Equal(0.0, afterAttrib.Position.Z, 9);

            Assert.True(document.Undo());
            Assert.Equal(0.0, Entity<DxfBlockReference>(document, insert.Handle).Position.Z, 9);
            Assert.Equal(
                0.0,
                Assert.Single(Entity<DxfBlockReference>(document, insert.Handle).AttributeCollection).Position.Z,
                9
            );
        }

        [Fact]
        public void ChangeText_WithFixedHeightStyle_SkipsHeightPromptAndAppliesStyleHeight()
        {
            CadDocument document = Blank();
            document.Database.TextStyleTable.Add(
                new DxfTextStyleTableRecord
                {
                    Name = "ST_VAR",
                    FileName = "txt.shx",
                    TextSize = 0.0,
                }
            );
            document.Database.TextStyleTable.Add(
                new DxfTextStyleTableRecord
                {
                    Name = "ST_FIX",
                    FileName = "txt.shx",
                    TextSize = 6.0,
                }
            );
            var text = new DxfDBText
            {
                Position = new GeoPoint3(0, 0, 0),
                Height = 2.5,
                TextString = "FIXME",
                TextStyleName = "ST_VAR",
            };
            document.ApplyEdit("draw", null, s => s.Append(document.ModelSpace, text));

            CadCommandSession session = Start(document, "CHANGE", new[] { text.Handle }, Enter, Enter, Enter, "ST_FIX");
            Assert.Equal("Specify new rotation angle <0>:", session.PromptText);
            Run(session, "45", "FIXED");
            Assert.False(session.IsRunning);

            DxfDBText after = Entity<DxfDBText>(document, text.Handle);
            Assert.Equal("ST_FIX", after.TextStyleName);
            Assert.Equal(6.0, after.Height, 9);
            Assert.Equal(45.0 * Math.PI / 180.0, after.Rotation, 9);
            Assert.Equal("FIXED", after.TextString);

            // Keeping an existing fixed-height style also skips the height prompt.
            session = Start(document, "CHANGE", new[] { text.Handle }, Enter, Enter, Enter, Enter);
            Assert.Equal("Specify new rotation angle <45>:", session.PromptText);
            Run(session, "0", "STILLFIX");
            Assert.False(session.IsRunning);

            // Switching from fixed-height back to variable-height asks the height prompt again.
            session = Start(document, "CHANGE", new[] { text.Handle }, Enter, Enter, Enter, "ST_VAR");
            Assert.Equal("Specify new height <6.0000>:", session.PromptText);
            Run(session, "3.5", Enter, Enter);
            Assert.Equal(3.5, Entity<DxfDBText>(document, text.Handle).Height, 9);
        }

        [Fact]
        public void ChangeText_AlignedSkipsHeightAndRotation_AndFitSkipsRotation()
        {
            CadDocument document = Blank();
            document.Database.TextStyleTable.Add(
                new DxfTextStyleTableRecord
                {
                    Name = "ST_VAR",
                    FileName = "txt.shx",
                    TextSize = 0.0,
                }
            );
            document.Database.TextStyleTable.Add(
                new DxfTextStyleTableRecord
                {
                    Name = "ST_FIX",
                    FileName = "txt.shx",
                    TextSize = 6.0,
                }
            );

            var aligned = new DxfDBText
            {
                Position = new GeoPoint3(0, 10, 0),
                AlignmentPoint = new GeoPoint3(10, 10, 0),
                HorizontalMode = DxfTextHorizontalMode.TextAlign,
                Height = 2.5,
                TextString = "ALIGNED",
                TextStyleName = "ST_VAR",
            };
            var fit = new DxfDBText
            {
                Position = new GeoPoint3(0, 20, 0),
                AlignmentPoint = new GeoPoint3(10, 20, 0),
                HorizontalMode = DxfTextHorizontalMode.TextFit,
                Height = 2.5,
                TextString = "FITTED",
                TextStyleName = "ST_VAR",
            };
            document.ApplyEdit("draw", null, s =>
            {
                s.Append(document.ModelSpace, aligned);
                s.Append(document.ModelSpace, fit);
            });

            // Aligned skips both height and rotation.
            CadCommandSession session = Start(
                document,
                "CHANGE",
                new[] { aligned.Handle },
                Enter,
                Enter,
                Enter,
                "ST_VAR"
            );
            Assert.Equal("Enter new text <ALIGNED>:", session.PromptText);
            Run(session, "NEWALIGN");
            Assert.False(session.IsRunning);
            DxfDBText afterAligned = Entity<DxfDBText>(document, aligned.Handle);
            Assert.Equal("NEWALIGN", afterAligned.TextString);
            Assert.NotEqual(2.5, afterAligned.Height);

            // Fit with variable-height style asks height, skips rotation, and updates width factor.
            session = Start(document, "CHANGE", new[] { fit.Handle }, Enter, Enter, Enter, "ST_VAR");
            Assert.Equal("Specify new height <2.5000>:", session.PromptText);
            Run(session, "5.0");
            Assert.Equal("Enter new text <FITTED>:", session.PromptText);
            Run(session, "NEWFIT");
            Assert.False(session.IsRunning);
            DxfDBText afterFit = Entity<DxfDBText>(document, fit.Handle);
            Assert.Equal(5.0, afterFit.Height, 9);
            Assert.Equal("NEWFIT", afterFit.TextString);
            Assert.NotEqual(1.0, afterFit.WidthFactor);

            // Fit switched to a fixed-height style skips both height and rotation and applies style height.
            session = Start(document, "CHANGE", new[] { fit.Handle }, Enter, Enter, Enter, "ST_FIX");
            Assert.Equal("Enter new text <NEWFIT>:", session.PromptText);
            Run(session, "FITFIX");
            Assert.False(session.IsRunning);
            DxfDBText afterFitFix = Entity<DxfDBText>(document, fit.Handle);
            Assert.Equal("ST_FIX", afterFitFix.TextStyleName);
            Assert.Equal(6.0, afterFitFix.Height, 9);
            Assert.Equal("FITFIX", afterFitFix.TextString);
        }

        [Fact]
        public void ChangeAttdef_ConstantSkipsPromptAndAsksNewValue()
        {
            CadDocument document = Blank();
            var constant = new DxfAttributeDefinition
            {
                Position = new GeoPoint3(0, 40, 0),
                Height = 2.5,
                Tag = "CTAG",
                Prompt = string.Empty,
                TextString = "CVAL",
                Constant = true,
            };
            document.ApplyEdit("draw", null, s => s.Append(document.ModelSpace, constant));

            CadCommandSession session = Start(
                document,
                "CHANGE",
                new[] { constant.Handle },
                Enter,
                Enter,
                Enter,
                Enter,
                "3.0",
                "0"
            );
            Assert.Equal("Enter new tag <CTAG>:", session.PromptText);
            Run(session, "CTAG2");
            Assert.Equal("New value <CVAL>:", session.PromptText);
            Run(session, "CVAL2");
            Assert.False(session.IsRunning);

            DxfAttributeDefinition after = Entity<DxfAttributeDefinition>(document, constant.Handle);
            Assert.Equal("CTAG2", after.Tag);
            Assert.Equal("CVAL2", after.TextString);
            Assert.Equal(3.0, after.Height, 9);
        }

        [Fact]
        public void ChangeLine_EquidistantPointMovesEndPoint_AndMovedEndTakesTypedZ()
        {
            CadDocument document = Blank();
            var equidistant = new DxfLine(new GeoPoint3(0, 0, 2), new GeoPoint3(10, 0, 2));
            var tilted = new DxfLine(new GeoPoint3(0, 20, 2), new GeoPoint3(10, 20, 8));
            document.ApplyEdit("draw", null, s =>
            {
                s.Append(document.ModelSpace, equidistant);
                s.Append(document.ModelSpace, tilted);
            });

            // Equidistant 2D point (5,5) moves EndPoint (not StartPoint) and takes current ELEVATION (0).
            Start(document, "CHANGE", new[] { equidistant.Handle }, Enter, P(5, 5));
            DxfLine afterEq = Entity<DxfLine>(document, equidistant.Handle);
            Near(new GeoPoint3(0, 0, 2), afterEq.StartPoint);
            Near(new GeoPoint3(5, 5, 0), afterEq.EndPoint);

            // Typed 3D point (12,23,4) gives the moved EndPoint Z = 4.
            Start(document, "CHANGE", new[] { tilted.Handle }, Enter, "12,23,4");
            DxfLine afterTilted = Entity<DxfLine>(document, tilted.Handle);
            Near(new GeoPoint3(0, 20, 2), afterTilted.StartPoint);
            Near(new GeoPoint3(12, 23, 4), afterTilted.EndPoint);
        }

        [Fact]
        public void ChPropThickness_PrintsOneMessagePerUnsupportedKindWithAutoCadNames()
        {
            CadDocument document = BlankWithMLeaderStyle();
            var blockDef = new DxfBlockTableRecord { Name = "B1" };
            document.Database.BlockTable.Add(blockDef);
            blockDef.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(1, 0, 0)));

            var line = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0));
            var mtext1 = new DxfMText
            {
                Location = new GeoPoint3(0, 10, 0),
                TextHeight = 2.0,
                Contents = "M1",
            };
            var mtext2 = new DxfMText
            {
                Location = new GeoPoint3(10, 10, 0),
                TextHeight = 2.0,
                Contents = "M2",
            };
            var ellipse = new DxfEllipse(
                new GeoPoint3(0, 20, 0),
                new GeoVector3(0, 0, 1),
                new GeoVector3(5, 0, 0),
                0.5,
                0,
                2 * Math.PI
            );
            var spline = new DxfSpline(
                2,
                true,
                false,
                false,
                new[] { new GeoPoint3(0, 30, 0), new GeoPoint3(5, 35, 0), new GeoPoint3(10, 30, 0) },
                new[] { 0.0, 0.0, 0.0, 1.0, 1.0, 1.0 },
                new[] { 1.0, 1.0, 1.0 },
                1E-10,
                1E-9
            );
            var leader = new DxfLeader { DimensionStyleName = "Standard" };
            leader.AppendVertex(new GeoPoint3(0, 40, 0));
            leader.AppendVertex(new GeoPoint3(5, 45, 0));
            var hatch = new DxfHatch();
            hatch.SetHatchPattern(DxfHatchPatternType.PreDefined, "SOLID");
            var insert = new DxfBlockReference(new GeoPoint3(0, 60, 0), blockDef);
            var tolerance = new DxfTolerance
            {
                Location = new GeoPoint3(0, 80, 0),
                Text = "%%v0.1",
                DimensionStyleName = "Standard",
            };
            var ray = new DxfRay { BasePoint = new GeoPoint3(0, 90, 0), UnitDir = new GeoVector3(1, 0, 0) };
            var xline = new DxfXline { BasePoint = new GeoPoint3(0, 95, 0), UnitDir = new GeoVector3(1, 0, 0) };

            CadEditResult added = document.ApplyEdit("draw", null, s =>
            {
                s.Append(document.ModelSpace, line);
                s.Append(document.ModelSpace, mtext1);
                s.Append(document.ModelSpace, mtext2);
                s.Append(document.ModelSpace, ellipse);
                s.Append(document.ModelSpace, spline);
                s.Append(document.ModelSpace, leader);
                s.Append(document.ModelSpace, hatch);
                hatch.AppendLoop(
                    DxfHatchLoopTypes.External | DxfHatchLoopTypes.Polyline,
                    new[] { P(0, 50), P(5, 50), P(5, 55), P(0, 55) },
                    null
                );
                s.Append(document.ModelSpace, insert);
                s.Append(document.ModelSpace, tolerance);
                s.Append(document.ModelSpace, ray);
                s.Append(document.ModelSpace, xline);
            });
            Assert.True(added.Succeeded, added.Message);

            Start(document, "DIMLINEAR", P(0, 70), P(10, 70), P(5, 75));
            DxfRotatedDimension dim = Assert.Single(All<DxfRotatedDimension>(document.ModelSpace));

            Start(document, "MLINE", P(0, 100), P(10, 100), Enter);
            DxfEntity mline = Assert.Single(document.ModelSpace.Block, e =>
                string.Equals(e.DxfName, "MLINE", StringComparison.OrdinalIgnoreCase)
            );
            Start(document, "MLEADER", P(0, 110), P(10, 115), "MLT");
            DxfMLeader mleader = Assert.Single(All<DxfMLeader>(document.ModelSpace));

            string[] handles =
            {
                line.Handle,
                mtext1.Handle,
                mtext2.Handle,
                ellipse.Handle,
                spline.Handle,
                leader.Handle,
                hatch.Handle,
                insert.Handle,
                dim.Handle,
                mline.Handle,
                tolerance.Handle,
                ray.Handle,
                xline.Handle,
                mleader.Handle,
            };

            CadCommandSession session = Start(document, "CHPROP", handles, Enter, "T", "3.5", Enter);

            Assert.Equal(3.5, Entity<DxfLine>(document, line.Handle).Thickness, 9);

            string[] expectedKinds =
            {
                "MTEXT",
                "ELLIPSE",
                "SPLINE",
                "LEADER",
                "HATCH",
                "BLOCKs",
                "DIMENSION",
                "MLINE",
                "TOLERANCE",
                "RAY",
                "XLINE",
                "MULTILEADER",
            };

            foreach (string kind in expectedKinds)
            {
                Assert.Single(session.History, h => h == "Cannot change thickness for " + kind + ".");
            }
        }

        [Fact]
        public void ChPropColor_NonColorTextWritesRequiredMessage_WhileOutOfRangeIntegerWritesInvalidColorNumber()
        {
            CadDocument document = Plan();
            CadCommandSession session = Start(document, "CHPROP", new[] { "A1" }, Enter, "C");

            Run(session, "abc");
            Assert.Contains("A color number or standard color name is required.", session.History);
            Assert.Equal("New color [Truecolor/COlorbook] <BYLAYER>:", session.PromptText);

            Run(session, "1.5");
            Assert.Equal(2, session.History.Count(h => h == "A color number or standard color name is required."));

            Run(session, "0");
            Assert.Contains("Invalid color number.", session.History);
            Run(session, "256");
            Assert.Equal(2, session.History.Count(h => h == "Invalid color number."));
            Run(session, "2", Enter);
            Assert.Equal(2, Entity<DxfLine>(document, "A1").Color.ColorIndex);
        }

        [Fact]
        public void ChPropMaterial_UnknownNamePrintsCannotFindAndReprompts_KnownNameAccepted()
        {
            CadDocument document = Plan();
            CadCommandSession session = Start(document, "CHPROP", new[] { "A1" }, Enter, "M");

            Assert.Equal("Enter new material name <ByLayer>:", session.PromptText);
            Run(session, "NOSUCHMAT");
            Assert.Contains("Cannot find material \"NOSUCHMAT\".", session.History);
            Assert.Equal("Enter new material name <ByLayer>:", session.PromptText);

            Run(session, "Global");
            Assert.Equal(
                "Enter property to change [Color/LAyer/LType/ltScale/LWeight/Thickness/TRansparency/Material/Annotative]:",
                session.PromptText
            );
            Run(session, Enter);
            Assert.False(session.IsRunning);
        }
    }
}

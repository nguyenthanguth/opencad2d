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
            Assert.Contains(document.NextUndo.Records, r =>
                r.Handle == assocHatch.Handle
                && r.Kind == CadEditRecordKind.PropertyChanged
                && r.Property == "Associative"
            );
            Assert.True(document.Undo());
            DxfHatch undoneAssoc = Entity<DxfHatch>(document, assocHatch.Handle);
            Assert.True(undoneAssoc.Associative);
            Assert.Equal(0.0, undoneAssoc.Elevation, 9);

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
        public void ChangeElev_MovesFlat3DFaceToNewZ_AndRefusesNonFlat3DFace()
        {
            CadDocument document = Blank();
            var flatFace = new DxfFace(
                new GeoPoint3(0, 120, 0),
                new GeoPoint3(5, 120, 0),
                new GeoPoint3(5, 125, 0),
                new GeoPoint3(0, 125, 0),
                true,
                true,
                true,
                true
            );
            var tiltedFace = new DxfFace(
                new GeoPoint3(0, 100, 0),
                new GeoPoint3(5, 100, 0),
                new GeoPoint3(5, 105, 3),
                new GeoPoint3(0, 105, 0),
                true,
                true,
                true,
                true
            );
            CadEditResult added = document.ApplyEdit("draw", null, s =>
            {
                s.Append(document.ModelSpace, flatFace);
                s.Append(document.ModelSpace, tiltedFace);
            });
            Assert.True(added.Succeeded, added.Message);

            // Flat 3DFACE offers <0.0000>, moves all 4 corners to Z=8 with no refusal line (AutoCAD 2021 probe2:122, rv:117).
            CadCommandSession flatSession = Start(document, "CHANGE", new[] { flatFace.Handle }, Enter, "P", "E");
            Assert.Equal("Specify new elevation <0.0000>:", flatSession.PromptText);
            Run(flatSession, "8", Enter);
            Assert.DoesNotContain(flatSession.History, h =>
                h.StartsWith("Cannot change elevation", StringComparison.Ordinal)
            );
            DxfFace afterFlat = Entity<DxfFace>(document, flatFace.Handle);
            for (short i = 0; i < 4; i++)
            {
                Assert.Equal(8.0, afterFlat.GetVertexAt(i).Z, 9);
            }

            // Non-flat 3DFACE offers <varies>, stays unchanged and writes the differing-Z message (AutoCAD 2021 probe-r2:152-158).
            CadCommandSession tiltedSession = Start(document, "CHANGE", new[] { tiltedFace.Handle }, Enter, "P", "E");
            Assert.Equal("Specify new elevation <varies>:", tiltedSession.PromptText);
            Run(tiltedSession, "8", Enter);
            Assert.Single(tiltedSession.History, h =>
                h == "Cannot change elevation of objects with differing Z coordinates."
            );
            DxfFace afterTilted = Entity<DxfFace>(document, tiltedFace.Handle);
            Assert.Equal(0.0, afterTilted.GetVertexAt(0).Z, 9);
            Assert.Equal(0.0, afterTilted.GetVertexAt(1).Z, 9);
            Assert.Equal(3.0, afterTilted.GetVertexAt(2).Z, 9);
            Assert.Equal(0.0, afterTilted.GetVertexAt(3).Z, 9);
        }

        [Fact]
        public void Change_DropsNonPlanar3DSplineAtSelection_WhileChPropAcceptsIt()
        {
            CadDocument document = Blank();
            var spline3dA = new DxfSpline(
                3,
                false,
                false,
                false,
                new[]
                {
                    new GeoPoint3(0, 120, 0),
                    new GeoPoint3(3, 125, 2),
                    new GeoPoint3(6, 125, 2),
                    new GeoPoint3(10, 120, 0),
                },
                new[] { 0.0, 0.0, 0.0, 0.0, 1.0, 1.0, 1.0, 1.0 },
                Array.Empty<double>(),
                1E-10,
                1E-9
            );
            var spline3dB = new DxfSpline(
                3,
                false,
                false,
                false,
                new[]
                {
                    new GeoPoint3(0, 130, 0),
                    new GeoPoint3(3, 135, 2),
                    new GeoPoint3(6, 135, 2),
                    new GeoPoint3(10, 130, 0),
                },
                new[] { 0.0, 0.0, 0.0, 0.0, 1.0, 1.0, 1.0, 1.0 },
                Array.Empty<double>(),
                1E-10,
                1E-9
            );
            var flatLine = new DxfLine(new GeoPoint3(0, 140, 0), new GeoPoint3(10, 140, 0));
            CadEditResult added = document.ApplyEdit("draw", null, s =>
            {
                s.Append(document.ModelSpace, spline3dA);
                s.Append(document.ModelSpace, spline3dB);
                s.Append(document.ModelSpace, flatLine);
            });
            Assert.True(added.Succeeded, added.Message);

            // CHANGE rejects non-planar 3D splines right at selection with AutoCAD's UCS-parallel notice (probe-r2:190-204).
            CadCommandSession changeSession = Start(
                document,
                "CHANGE",
                new[] { spline3dA.Handle },
                new[] { spline3dB.Handle, flatLine.Handle },
                Enter,
                "P",
                "E"
            );
            Assert.Equal("Specify new elevation <0.0000>:", changeSession.PromptText);
            Assert.Equal(2, changeSession.History.Count(h => h == "1 was not parallel to the UCS."));
            Run(changeSession, "5", Enter);
            Assert.DoesNotContain(
                "Cannot change elevation of objects with differing Z coordinates.",
                changeSession.History
            );
            Assert.Equal(0.0, Entity<DxfSpline>(document, spline3dA.Handle).GetControlPointAt(0).Z, 9);
            Assert.Equal(5.0, Entity<DxfLine>(document, flatLine.Handle).StartPoint.Z, 9);

            // CHPROP does not filter 3D splines and changes their colour normally (probe-r2:215-226).
            Start(document, "CHPROP", new[] { spline3dA.Handle }, Enter, "C", "1", Enter);
            Assert.Equal(1, Entity<DxfSpline>(document, spline3dA.Handle).Color.ColorIndex);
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

            // Aligned skips both height and rotation and refits height to the 10 mm span
            // (10 / (8 * 0.6) = 2.083333 with fallback metrics; AutoCAD txt.shx 06b:103 gives 40=1.30435).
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
            Assert.Equal(10.0 / (8.0 * 0.6), afterAligned.Height, 6);
            Assert.Equal(10.0, new DisplayBuilder(document.Database, document).WidthOf(afterAligned), 4);

            // Fit with variable-height style asks height, skips rotation, and refits width factor to the 10 mm span
            // (10 / (6 * 5 * 0.6) = 0.555556 with fallback metrics; AutoCAD txt.shx 06b:129 gives 41=0.352941).
            session = Start(document, "CHANGE", new[] { fit.Handle }, Enter, Enter, Enter, "ST_VAR");
            Assert.Equal("Specify new height <2.5000>:", session.PromptText);
            Run(session, "5.0");
            Assert.Equal("Enter new text <FITTED>:", session.PromptText);
            Run(session, "NEWFIT");
            Assert.False(session.IsRunning);
            DxfDBText afterFit = Entity<DxfDBText>(document, fit.Handle);
            Assert.Equal(5.0, afterFit.Height, 9);
            Assert.Equal("NEWFIT", afterFit.TextString);
            Assert.Equal(10.0 / (6.0 * 5.0 * 0.6), afterFit.WidthFactor, 6);
            Assert.Equal(10.0, new DisplayBuilder(document.Database, document).WidthOf(afterFit), 4);

            // Fit switched to a fixed-height style skips both height and rotation and applies style height.
            session = Start(document, "CHANGE", new[] { fit.Handle }, Enter, Enter, Enter, "ST_FIX");
            Assert.Equal("Enter new text <NEWFIT>:", session.PromptText);
            Run(session, "FITFIX");
            Assert.False(session.IsRunning);
            DxfDBText afterFitFix = Entity<DxfDBText>(document, fit.Handle);
            Assert.Equal("ST_FIX", afterFitFix.TextStyleName);
            Assert.Equal(6.0, afterFitFix.Height, 9);
            Assert.Equal("FITFIX", afterFitFix.TextString);
            Assert.Equal(10.0 / (6.0 * 6.0 * 0.6), afterFitFix.WidthFactor, 6);
            Assert.Equal(10.0, new DisplayBuilder(document.Database, document).WidthOf(afterFitFix), 4);
        }

        private static double BaselineInkSpan(CadDocument document, DxfDBText text)
        {
            DisplayText2 disp = document
                .GetDisplay(document.ModelSpace)
                .Items.OfType<DisplayText2>()
                .Single(t => t.Handle == text.Handle);
            double cos = Math.Cos(text.Rotation);
            double sin = Math.Sin(text.Rotation);
            return disp
                .Strokes.SelectMany(s =>
                    Enumerable
                        .Range(0, s.Length / 2)
                        .Select(i => (s[i * 2] - text.Position.X) * cos + (s[i * 2 + 1] - text.Position.Y) * sin)
                )
                .Max();
        }

        [Fact]
        public void ChangeText_AlignedAndFit_ChangePointMovesNearerEndpointAndRealigns()
        {
            CadDocument document = Blank();
            document.Database.TextStyleTable["Standard"].FileName = "opencad2d.shx";
            document.Fonts = new CadFonts(null, CadFonts.BuiltInName, null);

            var alignedAsked = new DxfDBText
            {
                Position = new GeoPoint3(0, 10, 0),
                AlignmentPoint = new GeoPoint3(10, 10, 0),
                HorizontalMode = DxfTextHorizontalMode.TextAlign,
                Height = 2.5,
                TextString = "ALN",
                TextStyleName = "Standard",
            };
            var fitAsked = new DxfDBText
            {
                Position = new GeoPoint3(0, 50, 0),
                AlignmentPoint = new GeoPoint3(10, 50, 0),
                HorizontalMode = DxfTextHorizontalMode.TextFit,
                Height = 2.5,
                TextString = "FIT",
                TextStyleName = "Standard",
            };
            var alignedLone = new DxfDBText
            {
                Position = new GeoPoint3(0, 90, 0),
                AlignmentPoint = new GeoPoint3(10, 90, 0),
                HorizontalMode = DxfTextHorizontalMode.TextAlign,
                Height = 2.5,
                TextString = "LONE",
                TextStyleName = "Standard",
            };
            var alignedNearFirst = new DxfDBText
            {
                Position = new GeoPoint3(0, 130, 0),
                AlignmentPoint = new GeoPoint3(10, 130, 0),
                HorizontalMode = DxfTextHorizontalMode.TextAlign,
                Height = 2.5,
                TextString = "ALN",
                TextStyleName = "Standard",
            };
            document.ApplyEdit("draw", null, s =>
            {
                s.Append(document.ModelSpace, alignedAsked);
                s.Append(document.ModelSpace, fitAsked);
                s.Append(document.ModelSpace, alignedLone);
                s.Append(document.ModelSpace, alignedNearFirst);
            });

            // AutoCAD 2021 (rv-ch59b-acad/probe.utf8.txt:52): Aligned 10=(0,10) 11=(10,10), asked point (20,30)
            // -> 10=(0,10) 11=(20,30) 50=0.785398 (45 deg), ink fits span 20*sqrt(2) (AutoCAD txt.shx 40=10.6066).
            Start(document, "CHANGE", new[] { alignedAsked.Handle }, Enter, Enter, P(20, 30), Enter, Enter);
            DxfDBText afterAln = Entity<DxfDBText>(document, alignedAsked.Handle);
            Near(new GeoPoint3(0, 10, 0), afterAln.Position);
            Near(new GeoPoint3(20, 30, 0), afterAln.AlignmentPoint);
            Assert.Equal(Math.PI / 4.0, afterAln.Rotation, 6);
            Assert.Equal(20.0 * Math.Sqrt(2.0), BaselineInkSpan(document, afterAln), 2);

            // AutoCAD 2021 (rv-ch59b-acad/probe.utf8.txt:73): Fit 10=(0,50) 11=(10,50) H=2.5, asked point (20,70)
            // -> 10=(0,50) 11=(20,70) 50=0.785398, ink fits span 20*sqrt(2) (AutoCAD txt.shx 41=4.84873).
            Start(document, "CHANGE", new[] { fitAsked.Handle }, Enter, Enter, P(20, 70), Enter, Enter, Enter);
            DxfDBText afterFit = Entity<DxfDBText>(document, fitAsked.Handle);
            Near(new GeoPoint3(0, 50, 0), afterFit.Position);
            Near(new GeoPoint3(20, 70, 0), afterFit.AlignmentPoint);
            Assert.Equal(Math.PI / 4.0, afterFit.Rotation, 6);
            Assert.Equal(2.5, afterFit.Height, 9);
            Assert.Equal(20.0 * Math.Sqrt(2.0), BaselineInkSpan(document, afterFit), 2);

            // AutoCAD 2021 (rv-ch59b-acad/probe.utf8.txt:92): lone Aligned 10=(0,90) 11=(10,90), change point (30,95)
            // -> 10=(0,90) 11=(30,95) 50=0.165149 (atan2(5,30)).
            Start(document, "CHANGE", new[] { alignedLone.Handle }, Enter, P(30, 95), Enter, Enter);
            DxfDBText afterLone = Entity<DxfDBText>(document, alignedLone.Handle);
            Near(new GeoPoint3(0, 90, 0), afterLone.Position);
            Near(new GeoPoint3(30, 95, 0), afterLone.AlignmentPoint);
            Assert.Equal(Math.Atan2(5.0, 30.0), afterLone.Rotation, 6);
            Assert.Equal(Math.Sqrt(925.0), BaselineInkSpan(document, afterLone), 2);

            // AutoCAD 2021 (probe-r2.utf8.txt:56): Aligned 10=(0,130) 11=(10,130), asked point (2,135) closer to 10
            // -> 10=(2,135) 11=(10,130) 50=5.72459 (2*pi + atan2(-5,8)).
            Start(document, "CHANGE", new[] { alignedNearFirst.Handle }, Enter, Enter, P(2, 135), Enter, Enter);
            DxfDBText afterNearFirst = Entity<DxfDBText>(document, alignedNearFirst.Handle);
            Near(new GeoPoint3(2, 135, 0), afterNearFirst.Position);
            Near(new GeoPoint3(10, 130, 0), afterNearFirst.AlignmentPoint);
            Assert.Equal(2.0 * Math.PI + Math.Atan2(-5.0, 8.0), afterNearFirst.Rotation, 6);
            Assert.Equal(Math.Sqrt(89.0), BaselineInkSpan(document, afterNearFirst), 2);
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

        /// <summary>The handle of the material an entity names (group 347), read from the DXF text the drawing writes; null for none.</summary>
        private static string MaterialOf(CadDocument document, string handle)
        {
            string text = document.Database.ToText();
            int start = text.IndexOf("\n  5\n" + handle + "\n", StringComparison.Ordinal);
            int end = text.IndexOf("100\nAcDbLine\n", start, StringComparison.Ordinal);
            string common = text.Substring(start, end - start);
            int at = common.IndexOf("347\n", StringComparison.Ordinal);
            return at < 0 ? null : common.Substring(at + 4).Split('\n')[0].Trim();
        }

        [Fact]
        public void ChPropMaterial_UnknownNamePrintsCannotFindAndReprompts_KnownNameWritesGroup347AndUpdatesDefault()
        {
            CadDocument document = Blank();
            var line = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0));
            document.ApplyEdit("draw", null, s => s.Append(document.ModelSpace, line));
            Assert.Null(document.Database.MaterialDictionary);

            CadCommandSession session = Start(document, "CHPROP", new[] { line.Handle }, Enter, "M");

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

            DxfDBDictionary materials = document.Database.MaterialDictionary;
            Assert.NotNull(materials);
            string globalHandle = materials.GetAt("Global").Handle;
            Assert.Equal(globalHandle, MaterialOf(document, line.Handle));

            // Second CHPROP offers <Global>, accepts ByBlock (group 347), then ByLayer clears group 347.
            session = Start(document, "CHPROP", new[] { line.Handle }, Enter, "M");
            Assert.Equal("Enter new material name <Global>:", session.PromptText);
            Run(session, "ByBlock", "M");
            Assert.Equal("Enter new material name <ByBlock>:", session.PromptText);
            Assert.Equal(materials.GetAt("ByBlock").Handle, MaterialOf(document, line.Handle));

            Run(session, "ByLayer", "M");
            Assert.Equal("Enter new material name <ByLayer>:", session.PromptText);
            Assert.Null(MaterialOf(document, line.Handle));
            Run(session, Enter, Enter);
            Assert.False(session.IsRunning);
        }
    }
}

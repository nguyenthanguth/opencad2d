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
    /// Regression tests for wave-3 package l1 command leftovers: ARRAYEDIT Key point and Expression spelling,
    /// DIMREASSOCIATE Select object on polyline segments, arcs and circles, TEXT height refusal wording,
    /// TEXT remembering the last justification across runs, and PURGE dialog Find Non-Purgeable reasons for Regapps.
    /// </summary>
    public class CommandLeftoversL1Tests
    {
        private static CadCommandSession Start(CadDocument document, params object[] inputs)
        {
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            return Run(session, inputs);
        }

        private static CadPurgeItem PurgeItem(IReadOnlyList<CadPurgeCategory> categories, string kind, string name) =>
            categories.Single(k => k.Name == kind).Items.Single(i => i.Name == name);

        [Fact]
        public void ArrayEditRowsElevationPrompt_MatchesAutoCadExpressonAndAcceptsExpressionInFull()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document, "LINE", P(0, 0), P(10, 0), Enter);
            string line = Assert.Single(All<DxfLine>(document.ModelSpace)).Handle;

            // ARRAYRECT prints AutoCAD's [Expresson] and accepts Expression typed in full.
            Run(session, "ARRAYRECT", new[] { line }, Enter, "AS", "Y", "COL", "2", "20", "R", "2", "15");
            Assert.Equal(
                "Specify the incrementing elevation between rows or [Expresson] <0.0000>:",
                session.PromptText
            );
            Run(session, "Expression");
            Assert.Equal("Enter expression<0.0000>:", session.PromptText);
            Run(session, "1+1", "X");
            DxfBlockReference arrayInsert = Assert.Single(All<DxfBlockReference>(document.ModelSpace));
            CadArrays.Record initRecord = CadArrays.Find(document.Database, arrayInsert);
            Assert.Equal(2.0, CadArrays.ReadArray(document, initRecord, out _).RowElevation, 6);

            // ARRAYEDIT prints AutoCAD's [Expresson] and accepts Expression typed in full as well as E / Expresson.
            Run(session, "ARRAYEDIT", new[] { arrayInsert.Handle }, "R", "2", "20");
            Assert.Equal(
                "Specify the incrementing elevation between rows or [Expresson] <2.0000>:",
                session.PromptText
            );

            Run(session, "Expression");
            Assert.Equal("Enter expression<2.0000>:", session.PromptText);

            Run(session, "2+3", "R", "2", "20", "Expresson", "3+4", "X");
            Assert.False(session.IsRunning);

            CadArrays.Record record = CadArrays.Find(document.Database, arrayInsert);
            Assert.NotNull(record);
            CadAssocArray model = CadArrays.ReadArray(document, record, out _);
            Assert.Equal(7.0, model.RowElevation, 6);
        }

        [Fact]
        public void ArrayEditBasePoint_KeyPointRefusesOffSourceAndRebasesToNearestConstraintPoint()
        {
            // Rectangular associative array: line (0,0)-(10,0), 3 columns 20 apart, default centroid base (5,0).
            CadDocument document = Blank();
            CadCommandSession session = Start(
                document,
                "LINE",
                P(0, 0),
                P(10, 0),
                Enter,
                "LINE",
                P(0, 50),
                P(10, 50),
                Enter
            );
            string line = All<DxfLine>(document.ModelSpace).Single(l => Math.Abs(l.StartPoint.Y) < 1E-6).Handle;

            // ARRAYRECT Key point: pick on another line vs empty space.
            Run(session, "ARRAYRECT", new[] { line }, Enter, "AS", "Y", "B", "K", P(5, 50));
            Assert.Contains("A key point on the source object of the array must be specified.", session.History);
            Assert.Equal("Specify a key point on a source object as the base point:", session.PromptText);
            int beforeRectEmpty = session.History.Count;
            Run(session, P(50, 50));
            Assert.Contains("No valid constraint point found.", session.History.Skip(beforeRectEmpty));
            Run(session, Enter, "COL", "3", "20", "R", "1", Enter, Enter, "X");

            DxfBlockReference rectInsert = Assert.Single(All<DxfBlockReference>(document.ModelSpace));
            Near(new GeoPoint3(5, 0, 0), rectInsert.Position, 1E-6);

            Run(session, "ARRAYEDIT", new[] { rectInsert.Handle }, "B");
            Assert.Equal("Specify base point or [Key point] :", session.PromptText);

            Run(session, "K");
            Assert.Equal("Specify a key point on a source object as the base point:", session.PromptText);

            int beforeEditEmpty = session.History.Count;
            Run(session, P(50, 50));
            Assert.Contains("No valid constraint point found.", session.History.Skip(beforeEditEmpty));
            Assert.Equal("Specify a key point on a source object as the base point:", session.PromptText);

            int beforeEditOther = session.History.Count;
            Run(session, P(5, 50));
            Assert.Contains(
                "A key point on the source object of the array must be specified.",
                session.History.Skip(beforeEditOther)
            );
            Assert.Equal("Specify a key point on a source object as the base point:", session.PromptText);

            // Pick near start (0,0) of source line (0,0)-(10,0): insert moves to (0,0,0).
            Run(session, P(1, 0), "X");
            Assert.False(session.IsRunning);
            Near(new GeoPoint3(0, 0, 0), rectInsert.Position, 1E-6);

            // Pick near end (30,0) of second item (20,0)-(30,0): resolves to end (10,0) on source item.
            Run(session, "ARRAYEDIT", new[] { rectInsert.Handle }, "B", "K", P(29, 0), "X");
            Assert.False(session.IsRunning);
            Near(new GeoPoint3(10, 0, 0), rectInsert.Position, 1E-6);

            // Path associative array: source (0,100)-(10,100) along path (0,200)-(100,200).
            // Measured in AutoCAD 2021 (probe_review2.out): picking path line (1,200) writes
            // "A key point on the source object of the array must be specified.", empty (50,50) writes
            // "No valid constraint point found.", and (3,100) snaps to midpoint (5,100) placing items at
            // (-5,200)-(5,200), (45,200)-(55,200), (95,200)-(105,200).
            CadDocument pathDoc = Blank();
            CadCommandSession pathSession = Start(
                pathDoc,
                "LINE",
                P(0, 100),
                P(10, 100),
                Enter,
                "LINE",
                P(0, 200),
                P(100, 200),
                Enter
            );
            DxfLine srcLine = All<DxfLine>(pathDoc.ModelSpace).Single(l => Math.Abs(l.StartPoint.Y - 100.0) < 1E-6);
            Run(
                pathSession,
                "ARRAYPATH",
                new[] { srcLine.Handle },
                Enter,
                P(10, 200),
                "AS",
                "Y",
                "I",
                "50",
                Enter,
                "X"
            );
            DxfBlockReference pathInsert = Assert.Single(All<DxfBlockReference>(pathDoc.ModelSpace));

            Run(pathSession, "ARRAYEDIT", new[] { pathInsert.Handle }, "B", "K", P(1, 200));
            Assert.Contains("A key point on the source object of the array must be specified.", pathSession.History);
            Run(pathSession, P(50, 50));
            Assert.Contains("No valid constraint point found.", pathSession.History);
            Run(pathSession, P(3, 100), "X");
            Assert.False(pathSession.IsRunning);
            DxfLine rebasedSource = Assert.IsType<DxfLine>(Assert.Single(CadArrays.SourcesOf(pathInsert)));
            Near(new GeoPoint3(-5, 0, 0), rebasedSource.StartPoint, 1E-6);
            Near(new GeoPoint3(5, 0, 0), rebasedSource.EndPoint, 1E-6);
            CadArrays.Record pathRec = CadArrays.Find(pathDoc.Database, pathInsert);
            CadArrays.ReadArray(pathDoc, pathRec, out List<CadArrayItem> pathItems);
            Assert.Equal(3, pathItems.Count);
            double[] expectedStarts = { -5.0, 45.0, 95.0 };

            for (int i = 0; i < expectedStarts.Length; i++)
            {
                GeoTransform3 itemWorld = pathInsert.BlockTransform * pathItems[i].Matrix;
                Near(new GeoPoint3(expectedStarts[i], 200, 0), itemWorld.Transform(rebasedSource.StartPoint), 1E-6);
                Near(
                    new GeoPoint3(expectedStarts[i] + 10.0, 200, 0),
                    itemWorld.Transform(rebasedSource.EndPoint),
                    1E-6
                );
            }
        }

        [Fact]
        public void DimReassociateSelectObject_AcceptsPolylineSegmentArcAndCircleAndRefusesPoint()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(
                document,
                "PLINE",
                P(0, 0),
                P(30, 0),
                P(30, 20),
                Enter,
                "PLINE",
                P(0, 40),
                P(10, 40),
                "A",
                "S",
                P(20, 30),
                P(30, 40),
                Enter,
                "ARC",
                "C",
                P(50, 0),
                P(60, 0),
                P(50, 10),
                "CIRCLE",
                P(100, 0),
                "10",
                "POINT",
                P(150, 0),
                "DIMLINEAR",
                P(0, -20),
                P(10, -20),
                P(5, -30),
                "DIMLINEAR",
                P(-20, 0),
                P(-20, 10),
                P(-30, 5),
                "DIMALIGNED",
                P(0, -80),
                P(10, -70),
                P(-5, -65)
            );

            List<DxfPolyline> polylines = All<DxfPolyline>(document.ModelSpace);
            string straightPl = polylines.Single(p => Math.Abs(p.GetPoint2dAt(0).Y) < 1E-6).Handle;
            string arcPl = polylines.Single(p => Math.Abs(p.GetPoint2dAt(0).Y - 40.0) < 1E-6).Handle;
            string arcHandle = Assert.Single(All<DxfArc>(document.ModelSpace)).Handle;
            string circleHandle = Assert.Single(All<DxfCircle>(document.ModelSpace)).Handle;

            List<DxfRotatedDimension> rotatedDims = All<DxfRotatedDimension>(document.ModelSpace);
            string horizHandle = rotatedDims.Single(d => Math.Abs(d.Rotation) < 1E-6).Handle;
            string vertHandle = rotatedDims.Single(d => Math.Abs(d.Rotation - Math.PI / 2.0) < 1E-6).Handle;
            string alignedHandle = Assert.Single(All<DxfAlignedDimension>(document.ModelSpace)).Handle;

            // Unsupported object (POINT) is refused and Select object is asked again.
            Run(session, "DIMREASSOCIATE", new[] { horizHandle }, Enter, "S", P(150, 0));
            Assert.Contains("Object selected is not a line, arc or circle", session.History);
            Assert.True(session.IsRunning);
            Assert.Equal("Select object:", session.PromptText);

            // Polyline straight segment (segment 1 of straightPl).
            Run(session, P(15, 0));
            Assert.False(session.IsRunning);
            DxfRotatedDimension horiz = Entity<DxfRotatedDimension>(document, horizHandle);
            Near(new GeoPoint3(0, 0, 0), horiz.XLine1Point, 1E-6);
            Near(new GeoPoint3(30, 0, 0), horiz.XLine2Point, 1E-6);
            Assert.Equal(30.0, horiz.Measurement, 4);
            DxfOsnapPointRef[] plRefs = horiz.DimAssoc.PointReferences.ToArray();
            Assert.Equal(2, plRefs.Length);
            Assert.Equal(straightPl, plRefs[0].ObjectHandle);
            Assert.Equal(DxfOsnapType.StartPoint, plRefs[0].OsnapType);
            Assert.Equal(1, plRefs[0].GsMarker);
            Assert.Equal(0.0, plRefs[0].NearParameter, 6);
            Assert.Equal(straightPl, plRefs[1].ObjectHandle);
            Assert.Equal(DxfOsnapType.Endpoint, plRefs[1].OsnapType);
            Assert.Equal(1, plRefs[1].GsMarker);
            Assert.Equal(1.0, plRefs[1].NearParameter, 6);

            // Polyline arc segment (CCW segment 2 of arcPl).
            Run(session, "DIMREASSOCIATE", new[] { horizHandle }, Enter, "S", P(20, 30));
            horiz = Entity<DxfRotatedDimension>(document, horizHandle);
            Near(new GeoPoint3(10, 40, 0), horiz.XLine1Point, 1E-6);
            Near(new GeoPoint3(30, 40, 0), horiz.XLine2Point, 1E-6);
            DxfOsnapPointRef[] plArcRefs = horiz.DimAssoc.PointReferences.ToArray();
            Assert.Equal(arcPl, plArcRefs[0].ObjectHandle);
            Assert.Equal(DxfOsnapType.StartPoint, plArcRefs[0].OsnapType);
            Assert.Equal(2, plArcRefs[0].GsMarker);
            Assert.Equal(Math.PI, plArcRefs[0].NearParameter, 6);
            Assert.Equal(arcPl, plArcRefs[1].ObjectHandle);
            Assert.Equal(DxfOsnapType.Endpoint, plArcRefs[1].OsnapType);
            Assert.Equal(2, plArcRefs[1].GsMarker);
            Assert.Equal(2.0 * Math.PI, plArcRefs[1].NearParameter, 6);

            // Arc chord ends.
            GeoPoint2 arcPick = P(50.0 + 10.0 / Math.Sqrt(2.0), 10.0 / Math.Sqrt(2.0));
            Run(session, "DIMREASSOCIATE", new[] { horizHandle }, Enter, "S", arcPick);
            horiz = Entity<DxfRotatedDimension>(document, horizHandle);
            Near(new GeoPoint3(60, 0, 0), horiz.XLine1Point, 1E-6);
            Near(new GeoPoint3(50, 10, 0), horiz.XLine2Point, 1E-6);
            DxfOsnapPointRef[] arcRefs = horiz.DimAssoc.PointReferences.ToArray();
            Assert.Equal(arcHandle, arcRefs[0].ObjectHandle);
            Assert.Equal(DxfOsnapType.StartPoint, arcRefs[0].OsnapType);
            Assert.Equal(0.0, arcRefs[0].NearParameter, 6);
            Assert.Equal(arcHandle, arcRefs[1].ObjectHandle);
            Assert.Equal(DxfOsnapType.Endpoint, arcRefs[1].OsnapType);
            Assert.Equal(Math.PI / 2.0, arcRefs[1].NearParameter, 6);

            // Circle on horizontal DIMLINEAR: Quadrant at 0 and pi.
            GeoPoint2 circlePick = P(100.0 + 10.0 / Math.Sqrt(2.0), 10.0 / Math.Sqrt(2.0));
            Run(session, "DIMREASSOCIATE", new[] { horizHandle }, Enter, "S", circlePick);
            horiz = Entity<DxfRotatedDimension>(document, horizHandle);
            Near(new GeoPoint3(110, 0, 0), horiz.XLine1Point, 1E-6);
            Near(new GeoPoint3(90, 0, 0), horiz.XLine2Point, 1E-6);
            Assert.Equal(20.0, horiz.Measurement, 4);
            DxfOsnapPointRef[] cHRefs = horiz.DimAssoc.PointReferences.ToArray();
            Assert.All(cHRefs, r =>
            {
                Assert.Equal(circleHandle, r.ObjectHandle);
                Assert.Equal(DxfOsnapType.Quadrant, r.OsnapType);
            });
            Assert.Equal(0.0, cHRefs[0].NearParameter, 6);
            Assert.Equal(Math.PI, cHRefs[1].NearParameter, 6);

            // Circle on vertical DIMLINEAR: Quadrant at pi/2 and 3*pi/2.
            Run(session, "DIMREASSOCIATE", new[] { vertHandle }, Enter, "S", circlePick);
            DxfRotatedDimension vert = Entity<DxfRotatedDimension>(document, vertHandle);
            Near(new GeoPoint3(100, 10, 0), vert.XLine1Point, 1E-6);
            Near(new GeoPoint3(100, -10, 0), vert.XLine2Point, 1E-6);
            Assert.Equal(20.0, vert.Measurement, 4);
            DxfOsnapPointRef[] cVRefs = vert.DimAssoc.PointReferences.ToArray();
            Assert.All(cVRefs, r =>
            {
                Assert.Equal(circleHandle, r.ObjectHandle);
                Assert.Equal(DxfOsnapType.Quadrant, r.OsnapType);
            });
            Assert.Equal(Math.PI / 2.0, cVRefs[0].NearParameter, 6);
            Assert.Equal(3.0 * Math.PI / 2.0, cVRefs[1].NearParameter, 6);

            // Non-orthogonal rotated DIMLINEARs (30, 45, -30 deg) on circle: AutoCAD 2021 (probe_review2.out) ties
            // every non-zero rotation to the vertical quadrants (pi/2 and 3*pi/2), regardless of pick location.
            GeoPoint2 circlePickOther = P(100.0 + 10.0 * Math.Cos(-Math.PI / 6.0), 10.0 * Math.Sin(-Math.PI / 6.0));

            foreach (string angleText in new[] { "30", "45", "-30" })
            {
                Run(session, "DIMLINEAR", P(0, -50), P(10, -50), "R", angleText, P(5, -60));
                string rotHandle = All<DxfRotatedDimension>(document.ModelSpace).Last().Handle;
                Run(session, "DIMREASSOCIATE", new[] { rotHandle }, Enter, "S", circlePickOther);
                Assert.False(session.IsRunning);
                DxfRotatedDimension rotDim = Entity<DxfRotatedDimension>(document, rotHandle);
                Near(new GeoPoint3(100, 10, 0), rotDim.XLine1Point, 1E-6);
                Near(new GeoPoint3(100, -10, 0), rotDim.XLine2Point, 1E-6);
                DxfOsnapPointRef[] rotRefs = rotDim.DimAssoc.PointReferences.ToArray();
                Assert.All(rotRefs, r =>
                {
                    Assert.Equal(circleHandle, r.ObjectHandle);
                    Assert.Equal(DxfOsnapType.Quadrant, r.OsnapType);
                });
                Assert.Equal(Math.PI / 2.0, rotRefs[0].NearParameter, 6);
                Assert.Equal(3.0 * Math.PI / 2.0, rotRefs[1].NearParameter, 6);
                Run(session, "ERASE", new[] { rotHandle }, Enter);
            }

            // Circle on 45-degree DIMALIGNED picked at -30 degrees (clear of horiz/vert dim lines): preserves dimension direction (5*pi/4 and pi/4).
            Run(session, "DIMREASSOCIATE", new[] { alignedHandle }, Enter, "S", circlePickOther);
            DxfAlignedDimension aligned = Entity<DxfAlignedDimension>(document, alignedHandle);
            double d = 10.0 / Math.Sqrt(2.0);
            Near(new GeoPoint3(100.0 - d, -d, 0), aligned.XLine1Point, 1E-6);
            Near(new GeoPoint3(100.0 + d, d, 0), aligned.XLine2Point, 1E-6);
            Assert.Equal(20.0, aligned.Measurement, 4);
            DxfOsnapPointRef[] cARefs = aligned.DimAssoc.PointReferences.ToArray();
            Assert.All(cARefs, r =>
            {
                Assert.Equal(circleHandle, r.ObjectHandle);
                Assert.Equal(DxfOsnapType.Quadrant, r.OsnapType);
            });
            Assert.Equal(5.0 * Math.PI / 4.0, cARefs[0].NearParameter, 6);
            Assert.Equal(Math.PI / 4.0, cARefs[1].NearParameter, 6);
        }

        [Fact]
        public void TextHeightPrompt_RefusesNonNumericTextWithAutoCadMessage()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document);

            Run(session, "TEXT", P(0, 0), "abc");

            Assert.Contains("Requires numeric distance or second point.", session.History);
            Assert.DoesNotContain("Requires numeric distance, second point, or option keyword.", session.History);
            Assert.True(session.IsRunning);
            Assert.Equal("Specify height <2.5000>:", session.PromptText);

            Run(session, "5", "0", "OK", Enter);
            Assert.False(session.IsRunning);
            DxfDBText text = Assert.Single(All<DxfDBText>(document.ModelSpace));
            Assert.Equal(5.0, text.Height, 6);
            Assert.Equal("OK", text.TextString);
        }

        [Fact]
        public void TextCommand_RemembersLastJustificationForNextRun()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document);

            Run(session, "TEXT", "J", "MC", P(10, 10), "5", "0", "FIRST", Enter);

            int beforeMc = session.History.Count;
            Run(session, "TEXT");
            Assert.Contains(
                "Current text style:  \"Standard\"  Text height:  5.0000  Annotative:  No  Justify:  MC",
                session.History.Skip(beforeMc)
            );
            Assert.Equal("Specify middle point of text or [Justify/Style]:", session.PromptText);

            Run(session, P(20, 20), "5", "0", "SECOND", Enter);
            DxfDBText second = All<DxfDBText>(document.ModelSpace).Single(t => t.TextString == "SECOND");
            Assert.Equal(DxfAttachmentPoint.MiddleCenter, second.Justify);
            Near(new GeoPoint3(20, 20, 0), second.AlignmentPoint, 1E-6);

            // LISP (command "TEXT" ...) starts from Left and does not overwrite the remembered MC justification.
            int beforeLisp = session.History.Count;
            Run(session, "(command \"TEXT\" '(20 20) 5 0 \"LSP\")");
            Assert.Contains(
                "Current text style:  \"Standard\"  Text height:  5.0000  Annotative:  No  Justify:  Left",
                session.History.Skip(beforeLisp)
            );
            DxfDBText lispLeft = All<DxfDBText>(document.ModelSpace).Single(t => t.TextString == "LSP");
            Assert.Equal(DxfAttachmentPoint.BaseLeft, lispLeft.Justify);

            Run(session, "(command \"TEXT\" \"J\" \"TR\" '(30 30) 5 0 \"LSPTR\")");
            DxfDBText lispTr = All<DxfDBText>(document.ModelSpace).Single(t => t.TextString == "LSPTR");
            Assert.Equal(DxfAttachmentPoint.TopRight, lispTr.Justify);

            int afterLisp = session.History.Count;
            Run(session, "TEXT");
            Assert.Contains(
                "Current text style:  \"Standard\"  Text height:  5.0000  Annotative:  No  Justify:  MC",
                session.History.Skip(afterLisp)
            );
            Assert.Equal("Specify middle point of text or [Justify/Style]:", session.PromptText);
            Run(session, Esc);

            // Align (two-point justification) is also remembered and prompts for first baseline endpoint.
            Run(session, "TEXT", "J", "A", P(0, 30), P(20, 30), "ALIGN1", Enter);
            int beforeAlign = session.History.Count;
            Run(session, "TEXT");
            Assert.Contains(
                "Current text style:  \"Standard\"  Text height:  5.0000  Annotative:  No  Justify:  Align",
                session.History.Skip(beforeAlign)
            );
            Assert.Equal("Specify first endpoint of text baseline or [Justify/Style]:", session.PromptText);

            Run(session, P(0, 35), P(20, 35), "ALIGN2", Enter);
            DxfDBText align2 = All<DxfDBText>(document.ModelSpace).Single(t => t.TextString == "ALIGN2");
            Assert.Equal(DxfAttachmentPoint.BaseAlign, align2.Justify);
            Near(new GeoPoint3(0, 35, 0), align2.Position, 1E-6);
            Near(new GeoPoint3(20, 35, 0), align2.AlignmentPoint, 1E-6);

            // Choosing Left restores the default prompt and banner.
            Run(session, "TEXT", "J", "L", P(0, 50), "5", "0", "LEFT1", Enter);
            int beforeLeft = session.History.Count;
            Run(session, "TEXT");
            Assert.Contains(
                "Current text style:  \"Standard\"  Text height:  5.0000  Annotative:  No  Justify:  Left",
                session.History.Skip(beforeLeft)
            );
            Assert.Equal("Specify start point of text or [Justify/Style]:", session.PromptText);
        }

        [Fact]
        public void PurgeDialog_FindNonPurgeable_ListsRegappsWithReasonsAndSelectsUsingObjects()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document);

            foreach (
                string app in new[]
                {
                    "UNUSED_APP",
                    "USED_ENT",
                    "USED_LAY",
                    "USED_BLK",
                    "USED_ATTR",
                    "USED_OBJ",
                    "XREF_TEMP",
                }
            )
            {
                Run(session, "(regapp \"" + app + "\")");
            }

            var line = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0));
            document.ModelSpace.Block.AppendEntity(line);
            line.XData = new[] { new DxfTypedValue(1001, "USED_ENT"), new DxfTypedValue(1000, "e") };

            var walls = new DxfLayerTableRecord { Name = "WALLS" };
            document.Database.LayerTable.Add(walls);
            walls.XData = new[] { new DxfTypedValue(1001, "USED_LAY"), new DxfTypedValue(1000, "l") };

            var block = new DxfBlockTableRecord { Name = "BLK_X" };
            document.Database.BlockTable.Add(block);
            var blockLine = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(5, 0, 0));
            block.AppendEntity(blockLine);
            blockLine.XData = new[] { new DxfTypedValue(1001, "USED_BLK"), new DxfTypedValue(1000, "b") };

            var attrBlock = new DxfBlockTableRecord { Name = "BLK_ATTR" };
            document.Database.BlockTable.Add(attrBlock);
            attrBlock.AppendEntity(
                new DxfAttributeDefinition
                {
                    Tag = "T1",
                    Prompt = "P",
                    TextString = "V",
                }
            );
            var insert = new DxfBlockReference(new GeoPoint3(0, 0, 0), attrBlock);
            document.ModelSpace.Block.AppendEntity(insert);
            var attrib = new DxfAttributeReference { Tag = "T1", TextString = "V" };
            insert.AttributeCollection.AppendAttribute(attrib);
            attrib.XData = new[] { new DxfTypedValue(1001, "USED_ATTR"), new DxfTypedValue(1000, "a") };

            document.Database.NamedObjectsDictionary.XData = new[]
            {
                new DxfTypedValue(1001, "USED_OBJ"),
                new DxfTypedValue(1000, "o"),
            };

            string lineHandle = line.Handle;
            string dxf = document.Database.ToText().Replace("XREF_TEMP", "XREF|APP");
            document = CadDocument.From(DxfDatabase.Parse(dxf), "regapps.dxf");
            session = Start(document);
            CadPurgeRequest request = null;
            session.UiRequested += (sender, e) =>
            {
                if (e.Name == "PURGE")
                {
                    request = (CadPurgeRequest)e.Payload;
                    CadPurgeItem usedEnt = request
                        .InUse.Single(k => k.Name == "Registered Applications")
                        .Items.FirstOrDefault(i => i.Name == "USED_ENT");
                    request.Selected = usedEnt;
                    request.Action = CadDialogAction.SelectObjects;
                    e.Handled = true;
                }
            };

            Run(session, "PURGE");

            Assert.NotNull(request);
            Assert.Contains(request.Purgeable.Single(k => k.Name == "Registered Applications").Items, i =>
                i.Name == "UNUSED_APP"
            );
            Assert.DoesNotContain(request.InUse.Single(k => k.Name == "Registered Applications").Items, i =>
                i.Name == "UNUSED_APP"
            );
            Assert.Equal(
                new[] { "Registered application ACAD cannot be purged: AutoCAD keeps it in every drawing." },
                PurgeItem(request.InUse, "Registered Applications", "ACAD").Reasons
            );
            Assert.Equal(
                new[] { "Used by 1 object in model space and 0 in layouts." },
                PurgeItem(request.InUse, "Registered Applications", "USED_ENT").Reasons
            );
            Assert.Equal(
                new[] { "Used by layer WALLS." },
                PurgeItem(request.InUse, "Registered Applications", "USED_LAY").Reasons
            );
            Assert.Equal(
                new[] { "Referenced by block BLK_X." },
                PurgeItem(request.InUse, "Registered Applications", "USED_BLK").Reasons
            );
            Assert.Equal(
                new[] { "Used by 1 object in model space and 0 in layouts." },
                PurgeItem(request.InUse, "Registered Applications", "USED_ATTR").Reasons
            );
            Assert.Equal(
                new[] { "It is referenced by another named object." },
                PurgeItem(request.InUse, "Registered Applications", "USED_OBJ").Reasons
            );
            Assert.Equal(
                new[] { "Registered application XREF|APP comes from an external reference." },
                PurgeItem(request.InUse, "Registered Applications", "XREF|APP").Reasons
            );
            Assert.Equal(new[] { lineHandle }, document.Selection.Handles);
        }
    }
}

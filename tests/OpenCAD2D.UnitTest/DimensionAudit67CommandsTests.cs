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
    /// Regression tests for audit67 package da67c (rows 6, 7, 9, 10, 11, 12, 16, 17, 18), verified against AutoCAD 2021
    /// headless accoreconsole transcripts.
    /// </summary>
    public class DimensionAudit67CommandsTests
    {
        private static readonly ObjectSnap Snaps = new ObjectSnap(Tolerance.Default)
        {
            Modes =
                CadSnapModes.Endpoint
                | CadSnapModes.Midpoint
                | CadSnapModes.Center
                | CadSnapModes.Quadrant
                | CadSnapModes.Insertion
                | CadSnapModes.ApparentIntersection,
        };

        private static CadCommandSession Start(CadDocument document, params object[] inputs)
        {
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            return Run(session, inputs);
        }

        private static void Snap(CadCommandSession session, GeoPoint2 cursor)
        {
            CadSnapResult result = Snaps.Snap(session.Document.GetPickIndex(session.Document.ModelSpace), cursor, 2.0);
            Assert.NotNull(result);
            Assert.NotEqual(CadSnapKind.None, result.Kind);
            Assert.True(session.Feed(result, false));
        }

        private static void Near(GeoPoint3 expected, GeoPoint3 actual)
        {
            Assert.True(
                (expected - actual).Length <= Tolerance.Default.EqualPoint,
                $"Expected {expected}, got {actual}."
            );
        }

        private static void FeedTyped(CadCommandSession session, params string[] words)
        {
            foreach (string word in words)
            {
                session.FeedTyped(word);
            }
        }

        private static (
            CadDocument Doc,
            CadCommandSession Session,
            DxfLine Line,
            DxfRotatedDimension Dim
        ) LineAndAssocDim()
        {
            CadDocument doc = Blank();
            StandardCurrent(doc.Database);
            CadCommandSession s = Start(doc, "LINE", P(0, 0), P(100, 0), Enter);
            DxfLine line = Assert.Single(All<DxfLine>(doc.ModelSpace));
            Run(s, "DIMLINEAR");
            Snap(s, P(0, 0));
            Snap(s, P(100, 0));
            Run(s, P(50, 20));
            DxfRotatedDimension dim = Assert.Single(All<DxfRotatedDimension>(doc.ModelSpace));
            Assert.NotNull(dim.DimAssoc);
            return (doc, s, line, dim);
        }

        [Fact]
        public void Row06_EraseAndExplode_AssociativeDimension_RemovesDimAssocAndReactors()
        {
            // AutoCAD 2021 (p4-extra.utf8.txt:208-226, p2b-modify.utf8.txt:741-755):
            // ERASE and EXPLODE on an associative dimension immediately strip the 330 DIMASSOC reactor from source entities
            // and release the DIMASSOC object (even inside an open edit group before Save/Clean runs).
            (CadDocument doc, CadCommandSession s, DxfLine line, DxfRotatedDimension dim) = LineAndAssocDim();
            string assocHandle = dim.DimAssoc.Handle;
            Assert.Single(line.GetPersistentReactorIds());
            Assert.True(doc.Database.TryGetObject(assocHandle, out _));

            // 1. ERASE inside an open group (before Commit/Keep/Clean) immediately strips the reactor and DIMASSOC.
            doc.BeginGroup("EraseGroup");
            try
            {
                Run(s, "ERASE", new[] { dim.Handle }, Enter);
                Assert.Empty(line.GetPersistentReactorIds());
                Assert.False(doc.Database.TryGetObject(assocHandle, out _));
            }
            finally
            {
                doc.EndGroup();
            }

            // UNDO restores the dimension, its DimAssoc and the source line reactor.
            Run(s, "UNDO", "1");
            DxfRotatedDimension restored = Entity<DxfRotatedDimension>(doc, dim.Handle);
            Assert.NotNull(restored);
            Assert.NotNull(restored.DimAssoc);
            string restoredAssoc = restored.DimAssoc.Handle;
            Assert.Single(Entity<DxfLine>(doc, line.Handle).GetPersistentReactorIds());

            // 2. EXPLODE inside an open group also immediately strips the reactor and DIMASSOC.
            doc.BeginGroup("ExplodeGroup");
            try
            {
                Run(s, "EXPLODE", new[] { dim.Handle }, Enter);
                Assert.Empty(Entity<DxfLine>(doc, line.Handle).GetPersistentReactorIds());
                Assert.False(doc.Database.TryGetObject(restoredAssoc, out _));
            }
            finally
            {
                doc.EndGroup();
            }
        }

        [Fact]
        public void Row07_PropertiesAndQuickSelect_ExposeAssociativeOnDimensions()
        {
            // AutoCAD 2021: Properties Misc and QSELECT expose read-only "Associative" (Yes/No) on dimensions.
            (CadDocument doc, CadCommandSession s, DxfLine _, DxfRotatedDimension dAssoc) = LineAndAssocDim();

            // Partial associative dimension (1 snapped + 1 unsnapped).
            Run(s, "DIMLINEAR");
            Snap(s, P(0, 0));
            Run(s, P(100, 10), P(50, 35));
            DxfRotatedDimension dPartial = All<DxfRotatedDimension>(doc.ModelSpace)
                .Single(d => d.Handle != dAssoc.Handle);

            // Non-associative dimension (DIMASSOC=1).
            Run(s, "DIMASSOC", "1", "DIMLINEAR", P(0, 0), P(100, 0), P(50, -20), "DIMASSOC", "2");
            DxfRotatedDimension dNonAssoc = All<DxfRotatedDimension>(doc.ModelSpace)
                .Single(d => d.Handle != dAssoc.Handle && d.Handle != dPartial.Handle);

            CadPropertyRow AssocRow(DxfDimension d)
            {
                CadPropertyGroup misc = CadProperties
                    .Describe(doc, doc.ModelSpace, new[] { d.Handle })
                    .Groups.Single(g => g.Title == "Misc");
                return Assert.Single(misc.Rows, r => r.Label == "Associative");
            }

            CadPropertyRow rAssoc = AssocRow(dAssoc);
            Assert.True(rAssoc.IsReadOnly);
            Assert.Equal("Yes", rAssoc.Value);

            CadPropertyRow rPartial = AssocRow(dPartial);
            Assert.True(rPartial.IsReadOnly);
            Assert.Equal("Yes", rPartial.Value);

            CadPropertyRow rNonAssoc = AssocRow(dNonAssoc);
            Assert.True(rNonAssoc.IsReadOnly);
            Assert.Equal("No", rNonAssoc.Value);

            // QSELECT lists "Associative" and filters Yes vs No.
            var qs = new CadQuickSelect(doc);
            Assert.Contains("Associative", qs.PropertiesOf("Rotated Dimension"));

            IReadOnlyList<string> yes = qs.Match(
                "Rotated Dimension",
                "Associative",
                CadQuickSelectOperator.EqualTo,
                "Yes",
                true,
                Tolerance.Default
            );
            Assert.Equal(2, yes.Count);
            Assert.Contains(dAssoc.Handle, yes);
            Assert.Contains(dPartial.Handle, yes);

            IReadOnlyList<string> no = qs.Match(
                "Rotated Dimension",
                "Associative",
                CadQuickSelectOperator.EqualTo,
                "No",
                true,
                Tolerance.Default
            );
            Assert.Equal(new[] { dNonAssoc.Handle }, no);
        }

        [Fact]
        public void Row09_List_WritesPartialForPartiallyAssociativeDimensions()
        {
            // AutoCAD 2021 (p1-create.utf8.txt:683, p3c-trans-update.utf8.txt:710,762, probe1.utf8.txt:190,243,287):
            // LIST reports "associative: yes" when all required points are tied, "associative: partial" when only a
            // subset is tied, and "associative: no" when untied.
            CadDocument doc = Blank();
            StandardCurrent(doc.Database);
            CadCommandSession s = Start(
                doc,
                "LINE",
                P(0, 0),
                P(100, 0),
                Enter,
                "LINE",
                P(0, 0),
                P(0, 60),
                Enter,
                "CIRCLE",
                P(200, 0),
                "20",
                "ARC",
                "C",
                P(300, 0),
                P(320, 0),
                P(280, 0)
            );
            List<DxfLine> lines = All<DxfLine>(doc.ModelSpace);
            DxfLine l1 = lines[0];
            DxfLine l2 = lines[1];
            DxfCircle circle = Assert.Single(All<DxfCircle>(doc.ModelSpace));
            DxfArc arc = Assert.Single(All<DxfArc>(doc.ModelSpace));

            // 1. Linear full, partial, non-associative (snap to l1 at (100,0) so erasing l2 does not affect them).
            Run(s, "DIMLINEAR");
            Snap(s, P(0, 0));
            Snap(s, P(100, 0));
            Run(s, P(50, 20));
            DxfRotatedDimension dFull = Assert.Single(All<DxfRotatedDimension>(doc.ModelSpace));

            Run(s, "DIMLINEAR");
            Snap(s, P(100, 0));
            Run(s, P(200, 10), P(150, 35));
            DxfRotatedDimension dPartial = All<DxfRotatedDimension>(doc.ModelSpace)
                .Single(d => d.Handle != dFull.Handle);

            Run(s, "DIMASSOC", "1", "DIMLINEAR", P(0, 0), P(100, 0), P(50, -20), "DIMASSOC", "2");
            DxfRotatedDimension dNone = All<DxfRotatedDimension>(doc.ModelSpace)
                .Single(d => d.Handle != dFull.Handle && d.Handle != dPartial.Handle);

            // 2. 3-point angular partial (2 of 3 points tied).
            Run(s, "DIMANGULAR", Enter);
            Snap(s, P(0, 0));
            Snap(s, P(100, 0));
            Run(s, P(0, 50), P(30, 30));
            DxfPoint3AngularDimension dAng3Part = Assert.Single(All<DxfPoint3AngularDimension>(doc.ModelSpace));

            // 3. 2-line angular partial after erasing one of the two lines (separate lines so dFull stays full).
            Run(s, "LINE", P(0, 200), P(100, 200), Enter, "LINE", P(0, 200), P(0, 260), Enter);
            List<DxfLine> allLines = All<DxfLine>(doc.ModelSpace);
            DxfLine l3 = allLines[2];
            DxfLine l4 = allLines[3];
            Run(s, "DIMANGULAR", new[] { l3.Handle }, new[] { l4.Handle }, P(25, 225));
            DxfLineAngularDimension2 dAng2 = Assert.Single(All<DxfLineAngularDimension2>(doc.ModelSpace));
            Run(s, "ERASE", new[] { l4.Handle }, Enter);

            // 4. Ordinate (Model Space 90=2), Radial (90=2), Arc length (90=7) are all fully associative ("yes").
            Run(s, "DIMORDINATE");
            Snap(s, P(100, 0));
            Run(s, P(100, -20));
            DxfOrdinateDimension dOrd = Assert.Single(All<DxfOrdinateDimension>(doc.ModelSpace));

            Run(s, "DIMRADIUS", new[] { circle.Handle }, P(230, 10));
            DxfRadialDimension dRad = Assert.Single(All<DxfRadialDimension>(doc.ModelSpace));

            Run(s, "DIMARC", new[] { arc.Handle }, P(300, 30));
            DxfArcDimension dArc = Assert.Single(All<DxfArcDimension>(doc.ModelSpace));

            string ListAssocLine(string handle)
            {
                int before = s.History.Count;
                Run(s, "LIST", new[] { handle }, Enter);
                return s.History.Skip(before).Single(line => line.StartsWith("associative:", StringComparison.Ordinal));
            }

            Assert.Equal("associative: yes", ListAssocLine(dFull.Handle));
            Assert.Equal("associative: partial", ListAssocLine(dPartial.Handle));
            Assert.Equal("associative: no", ListAssocLine(dNone.Handle));
            Assert.Equal("associative: partial", ListAssocLine(dAng3Part.Handle));
            Assert.Equal("associative: partial", ListAssocLine(dAng2.Handle));
            Assert.Equal("associative: yes", ListAssocLine(dOrd.Handle));
            Assert.Equal("associative: yes", ListAssocLine(dRad.Handle));
            Assert.Equal("associative: yes", ListAssocLine(dArc.Handle));
        }

        [Fact]
        public void Row10_DimReassociate_DisassociatedOption_IncludesPartiallyAssociativeDimensions()
        {
            // AutoCAD 2021 (p3b-details.utf8.txt:316-335):
            // DIMREASSOCIATE -> [Disassociated] selects both partial and non-associative dimensions, skipping fully associative ones.
            (CadDocument doc, CadCommandSession s, DxfLine _, DxfRotatedDimension dFull) = LineAndAssocDim();

            // Fully associative ordinate dimension (90=2) must be skipped by [Disassociated].
            Run(s, "DIMORDINATE");
            Snap(s, P(0, 0));
            Run(s, P(0, -20));

            // Partial linear dimension (90=1).
            Run(s, "DIMLINEAR");
            Snap(s, P(0, 0));
            Run(s, P(100, 0), P(50, 40));
            DxfRotatedDimension dPartial = All<DxfRotatedDimension>(doc.ModelSpace)
                .Single(d => d.Handle != dFull.Handle);

            // Non-associative linear dimension (DIMASSOC=1).
            Run(s, "DIMASSOC", "1", "DIMLINEAR", P(0, 0), P(100, 0), P(50, 60), "DIMASSOC", "2");
            DxfRotatedDimension dNone = All<DxfRotatedDimension>(doc.ModelSpace)
                .Single(d => d.Handle != dFull.Handle && d.Handle != dPartial.Handle);

            Run(s, "DIMREASSOCIATE", "D");
            Assert.True(s.IsRunning);
            Assert.StartsWith("Specify first extension line origin", s.PromptText);

            // First dimension prompted is dPartial: skip 1st point, reassociate 2nd point to (100,0).
            Run(s, Enter);
            Assert.StartsWith("Specify second extension line origin", s.PromptText);
            Snap(s, P(100, 0));

            // Second dimension prompted is dNone: skip both points to finish.
            Assert.True(s.IsRunning);
            Assert.StartsWith("Specify first extension line origin", s.PromptText);
            Run(s, Enter, Enter);
            Assert.False(s.IsRunning);

            // dPartial is now fully associative (both point 0 and point 1 tied).
            DxfRotatedDimension updated = Entity<DxfRotatedDimension>(doc, dPartial.Handle);
            Assert.NotNull(updated.DimAssoc);
            Assert.Equal(2, updated.DimAssoc.PointReferences.Count);
        }

        [Fact]
        public void Row11_DimReassociate_AcceptsPerpendicularAndTangentSnaps()
        {
            // AutoCAD 2021 (p3b-details.utf8.txt:202-276, probe1.utf8.txt:407-619):
            // DIMREASSOCIATE accepts _PER and _TAN snaps, stores 72=8 / 72=9 with 75=0 (no LastPointReference), and follows moves.
            CadDocument doc = Blank();
            StandardCurrent(doc.Database);
            CadCommandSession s = Start(
                doc,
                "LINE",
                P(0, 0),
                P(100, 0),
                Enter,
                "LINE",
                P(200, -50),
                P(200, 50),
                Enter,
                "CIRCLE",
                P(300, 50),
                "25"
            );
            List<DxfLine> lines = All<DxfLine>(doc.ModelSpace);
            DxfLine l1 = lines[0];
            DxfLine l3 = lines[1];
            DxfCircle c1 = Assert.Single(All<DxfCircle>(doc.ModelSpace));

            Run(s, "DIMLINEAR");
            Snap(s, P(0, 0));
            Snap(s, P(100, 0));
            Run(s, P(50, 20));
            DxfRotatedDimension dLin = Assert.Single(All<DxfRotatedDimension>(doc.ModelSpace));

            // 1. Reassociate linear 2nd point with _PER to vertical line l3 (1st point _NON keeps (0,0)).
            int beforePer = s.History.Count;
            Run(s, "DIMREASSOCIATE", new[] { dLin.Handle }, Enter);
            FeedTyped(s, "_NON", "10,10", "_PER", "200,20");
            Assert.False(s.IsRunning);
            Assert.Equal(1, s.History.Skip(beforePer).Count(h => h == "Dimension point not reassociated."));
            DxfRotatedDimension afterPer = Entity<DxfRotatedDimension>(doc, dLin.Handle);
            Assert.NotNull(afterPer.DimAssoc);
            DxfOsnapPointRef perRef = Assert.Single(afterPer.DimAssoc.PointReferences, r => r.PointIndex == 1);
            Assert.Equal(DxfOsnapType.Perpendicular, perRef.OsnapType);
            Assert.Equal(l3.Handle, perRef.ObjectHandle);
            Assert.Null(perRef.LastPointReference);
            Near(new GeoPoint3(200, 0, 0), afterPer.XLine2Point);

            // Moving l3 moves the reassociated perpendicular point with it.
            Run(s, "MOVE", new[] { l3.Handle }, Enter, P(0, 0), P(20, 0));
            Near(new GeoPoint3(220, 0, 0), Entity<DxfRotatedDimension>(doc, dLin.Handle).XLine2Point);

            // 2. Reassociate linear 2nd point with _TAN to circle c1.
            int beforeTan = s.History.Count;
            Run(s, "DIMREASSOCIATE", new[] { dLin.Handle }, Enter);
            FeedTyped(s, "_END", "100,0", "_TAN", "300,75");
            Assert.False(s.IsRunning);
            Assert.DoesNotContain("Dimension point not reassociated.", s.History.Skip(beforeTan));
            DxfRotatedDimension afterTan = Entity<DxfRotatedDimension>(doc, dLin.Handle);
            DxfOsnapPointRef tanRef = Assert.Single(afterTan.DimAssoc.PointReferences, r => r.PointIndex == 1);
            Assert.Equal(DxfOsnapType.Tangent, tanRef.OsnapType);
            Assert.Equal(c1.Handle, tanRef.ObjectHandle);
            Assert.Null(tanRef.LastPointReference);
            GeoPoint3 tanBefore = afterTan.XLine2Point;

            Run(s, "MOVE", new[] { c1.Handle }, Enter, P(0, 0), P(0, 10));
            Near(
                new GeoPoint3(tanBefore.X, tanBefore.Y + 10.0, tanBefore.Z),
                Entity<DxfRotatedDimension>(doc, dLin.Handle).XLine2Point
            );

            // 3. Reassociate ordinate dimension feature location with _PER to l3.
            Run(s, "DIMORDINATE");
            Snap(s, P(0, 0));
            Run(s, P(0, -20));
            DxfOrdinateDimension dOrd = Assert.Single(All<DxfOrdinateDimension>(doc.ModelSpace));
            int beforeOrd = s.History.Count;
            Run(s, "DIMREASSOCIATE", new[] { dOrd.Handle }, Enter);
            FeedTyped(s, "_PER", "220,10");
            Assert.False(s.IsRunning);
            Assert.DoesNotContain("Dimension point not reassociated.", s.History.Skip(beforeOrd));
            DxfOsnapPointRef ordRef = Assert.Single(
                Entity<DxfOrdinateDimension>(doc, dOrd.Handle).DimAssoc.PointReferences
            );
            Assert.Equal(DxfOsnapType.Perpendicular, ordRef.OsnapType);
            Assert.Equal(l3.Handle, ordRef.ObjectHandle);
            Assert.Null(ordRef.LastPointReference);
        }

        [Fact]
        public void Row12_InsertionAndApparentIntersection_AssociativeCreationAndFollow()
        {
            // AutoCAD 2021 (p4-extra.utf8.txt:96-137, probe2.utf8.txt:222-460, probe3.utf8.txt:68-147):
            // _INS (72=7) on TEXT (left & MC), MTEXT, ATTDEF, INSERT and _APP (72=11) on two non-intersecting lines
            // create associative dimensions that follow moves.
            DxfDatabase db = Blank().Database;
            StandardCurrent(db);

            var textLeft = new DxfDBText
            {
                TextString = "HELLO",
                Height = 5.0,
                Position = new GeoPoint3(100, 100, 0),
            };
            var textMc = new DxfDBText
            {
                TextString = "CENTERED",
                Height = 5.0,
                HorizontalMode = DxfTextHorizontalMode.TextCenter,
                VerticalMode = DxfTextVerticalMode.TextVerticalMid,
                Position = new GeoPoint3(90, 128, 0),
                AlignmentPoint = new GeoPoint3(100, 130, 0),
            };
            var mtext = new DxfMText
            {
                Contents = "MTXT",
                TextHeight = 5.0,
                Location = new GeoPoint3(150, 110, 0),
                Width = 30.0,
            };
            var attdef = new DxfAttributeDefinition
            {
                Tag = "TAG1",
                Prompt = "PROMPT1",
                TextString = "VAL1",
                Height = 5.0,
                Position = new GeoPoint3(250, 100, 0),
            };
            var blockRec = new DxfBlockTableRecord { Name = "BLK1" };
            db.BlockTable.Add(blockRec);
            blockRec.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)));
            var insert = new DxfBlockReference(new GeoPoint3(200, 100, 0), blockRec);

            var la = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(40, 0, 0));
            var lb = new DxfLine(new GeoPoint3(60, 20, 0), new GeoPoint3(60, 60, 0));

            foreach (DxfEntity e in new DxfEntity[] { textLeft, textMc, mtext, attdef, insert, la, lb })
            {
                db.ModelSpace.AppendEntity(e);
            }

            CadDocument doc = CadDocument.From(db, "ins-app.dxf");
            CadCommandSession s = Start(doc);

            // 1. _INS on Left TEXT + MTEXT.
            int h1 = s.History.Count;
            FeedTyped(s, "DIMLINEAR", "_INS", "100,100", "_INS", "150,110", "125,125");
            Assert.DoesNotContain("Non-associative dimension created.", s.History.Skip(h1));
            DxfRotatedDimension dTxtMt = Assert.Single(All<DxfRotatedDimension>(doc.ModelSpace));
            Assert.NotNull(dTxtMt.DimAssoc);
            Assert.Equal(2, dTxtMt.DimAssoc.PointReferences.Count);
            Assert.All(dTxtMt.DimAssoc.PointReferences, r => Assert.Equal(DxfOsnapType.Insertion, r.OsnapType));

            Run(s, "MOVE", new[] { textLeft.Handle }, Enter, P(0, 0), P(10, 5));
            Run(s, "MOVE", new[] { mtext.Handle }, Enter, P(0, 0), P(5, 10));
            Near(new GeoPoint3(110, 105, 0), Entity<DxfRotatedDimension>(doc, dTxtMt.Handle).XLine1Point);
            Near(new GeoPoint3(155, 120, 0), Entity<DxfRotatedDimension>(doc, dTxtMt.Handle).XLine2Point);

            // 2. _INS on MC-justified TEXT + ATTDEF.
            FeedTyped(s, "DIMLINEAR", "_INS", "100,130", "_INS", "250,100", "175,145");
            DxfRotatedDimension dMcAd = All<DxfRotatedDimension>(doc.ModelSpace).Single(d => d.Handle != dTxtMt.Handle);
            Assert.NotNull(dMcAd.DimAssoc);
            Assert.All(dMcAd.DimAssoc.PointReferences, r => Assert.Equal(DxfOsnapType.Insertion, r.OsnapType));
            Near(new GeoPoint3(100, 130, 0), dMcAd.XLine1Point);
            Near(new GeoPoint3(250, 100, 0), dMcAd.XLine2Point);

            Run(s, "MOVE", new[] { textMc.Handle }, Enter, P(0, 0), P(0, 10));
            Run(s, "MOVE", new[] { attdef.Handle }, Enter, P(0, 0), P(10, 0));
            Near(new GeoPoint3(100, 140, 0), Entity<DxfRotatedDimension>(doc, dMcAd.Handle).XLine1Point);
            Near(new GeoPoint3(260, 100, 0), Entity<DxfRotatedDimension>(doc, dMcAd.Handle).XLine2Point);

            // 3. _INS on BlockReference (INSERT).
            FeedTyped(s, "DIMLINEAR", "_INS", "200,100", "_END", "0,0", "100,50");
            DxfRotatedDimension dBlk = All<DxfRotatedDimension>(doc.ModelSpace)
                .Single(d => d.Handle != dTxtMt.Handle && d.Handle != dMcAd.Handle);
            Assert.NotNull(dBlk.DimAssoc);
            Assert.Equal(DxfOsnapType.Insertion, dBlk.DimAssoc.PointReferences[0].OsnapType);
            Run(s, "MOVE", new[] { insert.Handle }, Enter, P(0, 0), P(15, 5));
            Near(new GeoPoint3(215, 105, 0), Entity<DxfRotatedDimension>(doc, dBlk.Handle).XLine1Point);

            // 4. _APP (72=11) on two non-intersecting lines la and lb (extended intersection at (60,0)).
            int hApp = s.History.Count;
            FeedTyped(s, "DIMLINEAR", "_APP", "40,0", "60,20", "_END", "0,0", "30,30");
            Assert.DoesNotContain("Non-associative dimension created.", s.History.Skip(hApp));
            DxfRotatedDimension dApp = All<DxfRotatedDimension>(doc.ModelSpace)
                .Single(d => d.Handle != dTxtMt.Handle && d.Handle != dMcAd.Handle && d.Handle != dBlk.Handle);
            Assert.NotNull(dApp.DimAssoc);
            DxfOsnapPointRef appRef = Assert.Single(dApp.DimAssoc.PointReferences, r => r.PointIndex == 0);
            Assert.Equal(DxfOsnapType.ApparentIntersection, appRef.OsnapType);
            Assert.Equal(la.Handle, appRef.ObjectHandle);
            Assert.Equal(lb.Handle, appRef.IntersectionObjectHandle);
            Assert.True(Math.Abs(appRef.NearParameter - 1.5) <= 1E-6);
            Near(new GeoPoint3(60, 0, 0), dApp.XLine1Point);

            // Moving lb shifts the apparent intersection from (60,0) to (70,0).
            Run(s, "MOVE", new[] { lb.Handle }, Enter, P(0, 0), P(10, 0));
            DxfRotatedDimension dAppMoved = Entity<DxfRotatedDimension>(doc, dApp.Handle);
            Near(new GeoPoint3(70, 0, 0), dAppMoved.XLine1Point);
            Assert.True(Math.Abs(dAppMoved.Measurement - 70.0) <= Tolerance.Default.EqualPoint);
        }

        [Fact]
        public void Row12_TwoClickRunningSnapApparentIntersection_TiesClickedFirstAs331AndFollowsMove()
        {
            // Running-snap two-click Apparent Intersection (ObjectSnap.TakeFirstObject + hover over second object):
            // the snap result keeps Handle = object under cursor (lb) and SecondHandle = clicked-first object (la),
            // while CadDimAssociation.ApparentCrossing stores the clicked-first object as 331 (parameter 1.5) and lb as 332.
            CadDocument doc = Blank();
            StandardCurrent(doc.Database);
            CadCommandSession s = Start(doc, "LINE", P(0, 0), P(40, 0), Enter, "LINE", P(60, 20), P(60, 60), Enter);
            List<DxfLine> lines = All<DxfLine>(doc.ModelSpace);
            DxfLine la = lines[0];
            DxfLine lb = lines[1];

            var appSnap = new ObjectSnap(Tolerance.Default) { Modes = CadSnapModes.ApparentIntersection };
            PickIndex index = doc.GetPickIndex(doc.ModelSpace);

            // Click first on la, then hover over lb to get the extended apparent intersection at (60, 0).
            CadSnapResult offered = appSnap.Snap(index, P(20, 0.3), 2.0);
            Assert.NotNull(offered);
            Assert.Equal(CadSnapKind.ExtendedApparentIntersection, offered.Kind);
            Assert.Equal(la.Handle, offered.Handle);
            Assert.True(appSnap.TakeFirstObject(offered));

            CadSnapResult crossing = appSnap.Snap(index, P(60.3, 30), 2.0);
            Assert.NotNull(crossing);
            Assert.Equal(CadSnapKind.ApparentIntersection, crossing.Kind);
            Assert.Equal(lb.Handle, crossing.Handle);
            Assert.Equal(la.Handle, crossing.SecondHandle);
            Assert.True((crossing.Point - P(60, 0)).Length <= Tolerance.Default.EqualPoint);

            int before = s.History.Count;
            Run(s, "DIMLINEAR");
            Assert.True(s.Feed(crossing, false));
            Snap(s, P(0, 0));
            Run(s, P(30, 30));
            Assert.False(s.IsRunning);
            Assert.DoesNotContain("Non-associative dimension created.", s.History.Skip(before));

            DxfRotatedDimension dim = Assert.Single(All<DxfRotatedDimension>(doc.ModelSpace));
            Assert.NotNull(dim.DimAssoc);
            DxfOsnapPointRef appRef = Assert.Single(dim.DimAssoc.PointReferences, r => r.PointIndex == 0);
            Assert.Equal(DxfOsnapType.ApparentIntersection, appRef.OsnapType);
            Assert.Equal(la.Handle, appRef.ObjectHandle);
            Assert.Equal(lb.Handle, appRef.IntersectionObjectHandle);
            Assert.True(Math.Abs(appRef.NearParameter - 1.5) <= 1E-6);
            Near(new GeoPoint3(60, 0, 0), dim.XLine1Point);

            // Moving lb shifts the crossing to (70, 0); moving la shifts it to (70, 5).
            Run(s, "MOVE", new[] { lb.Handle }, Enter, P(0, 0), P(10, 0));
            DxfRotatedDimension afterLb = Entity<DxfRotatedDimension>(doc, dim.Handle);
            Near(new GeoPoint3(70, 0, 0), afterLb.XLine1Point);
            Assert.True(Math.Abs(afterLb.Measurement - 70.0) <= Tolerance.Default.EqualPoint);

            Run(s, "MOVE", new[] { la.Handle }, Enter, P(0, 0), P(0, 5));
            Near(new GeoPoint3(70, 5, 0), Entity<DxfRotatedDimension>(doc, dim.Handle).XLine1Point);
        }

        [Fact]
        public void Row16_DimAso_SystemVariable_SyncsDimAssocAndPrintsNotice()
        {
            // AutoCAD 2021 (p4-extra.utf8.txt:143-182, probe1.utf8.txt:49-99, probe2.utf8.txt:44-75):
            // DIMASO is an ON/OFF system variable; setting it prints the deprecation notice and sets DIMASSOC to 0 or 1,
            // even when DIMASO was already ON while DIMASSOC was 2. Setting DIMASSOC does not alter DIMASO.
            CadDocument doc = Blank();
            CadCommandSession s = Start(doc);

            CadSystemVariable dimaso = s.Registry.FindVariable("DIMASO");
            Assert.NotNull(dimaso);
            Assert.Equal("ON", dimaso.GetValue(s));
            Assert.Equal(2, doc.Database.DimAssoc);

            // Command-line OFF sets DIMASO=false, DIMASSOC=0 and writes exact AutoCAD notice.
            int h = s.History.Count;
            Run(s, "DIMASO", "OFF");
            Assert.Contains("DIMASO support will be discontinued, DIMASSOC has been set to 0.", s.History.Skip(h));
            Assert.False(doc.Database.Dimaso);
            Assert.Equal(0, doc.Database.DimAssoc);

            // Command-line ON sets DIMASO=true, DIMASSOC=1 and writes notice.
            h = s.History.Count;
            Run(s, "DIMASO", "ON");
            Assert.Contains("DIMASO support will be discontinued, DIMASSOC has been set to 1.", s.History.Skip(h));
            Assert.True(doc.Database.Dimaso);
            Assert.Equal(1, doc.Database.DimAssoc);

            // Setting DIMASSOC=2 leaves DIMASO=ON.
            Run(s, "DIMASSOC", "2");
            Assert.True(doc.Database.Dimaso);
            Assert.Equal(2, doc.Database.DimAssoc);

            // Setting DIMASO=1 when DIMASO is already ON still writes notice and drops DIMASSOC to 1.
            h = s.History.Count;
            Run(s, "DIMASO", "1");
            Assert.Contains("DIMASO support will be discontinued, DIMASSOC has been set to 1.", s.History.Skip(h));
            Assert.Equal(1, doc.Database.DimAssoc);

            // Invalid input refused with AutoCAD's switch refusal message.
            h = s.History.Count;
            Run(s, "DIMASO", "foo", Enter);
            Assert.Contains("Requires 0 or 1 only, or option keyword.", s.History.Skip(h));

            // The command refused above is a step of no edits (AutoCAD 2021 makes one of every command), so UNDO 2 restores DIMASSOC=2.
            Run(s, "UNDO", "2");
            Assert.Equal(2, doc.Database.DimAssoc);

            // AutoLISP (setvar "DIMASO" 0) / (getvar "DIMASO").
            h = s.History.Count;
            Run(s, "(setvar \"DIMASO\" 0)");
            Assert.Contains("DIMASO support will be discontinued, DIMASSOC has been set to 0.", s.History.Skip(h));
            Assert.False(doc.Database.Dimaso);
            Assert.Equal(0, doc.Database.DimAssoc);
        }

        [Fact]
        public void Row17_DimReassociate_ExactMessagesAndPointRefusals()
        {
            // AutoCAD 2021 (p3a-reassoc-disassoc.utf8.txt:299,343,524; p5b-final.utf8.txt:106; probe2.utf8.txt:554-633):
            CadDocument doc = Blank();
            StandardCurrent(doc.Database);
            CadCommandSession s = Start(doc, "LINE", P(0, 0), P(100, 0), Enter, "CIRCLE", P(200, 0), "25");
            DxfLine line = Assert.Single(All<DxfLine>(doc.ModelSpace));
            DxfCircle circle = Assert.Single(All<DxfCircle>(doc.ModelSpace));

            Run(s, "DIMRADIUS", new[] { circle.Handle }, P(240, 10));
            DxfRadialDimension dRad = Assert.Single(All<DxfRadialDimension>(doc.ModelSpace));

            Run(s, "DIMLINEAR", P(0, 0), P(100, 0), P(50, 20));
            DxfRotatedDimension dLin = Assert.Single(All<DxfRotatedDimension>(doc.ModelSpace));

            Run(s, "DIMANGULAR", Enter, P(0, 100), P(50, 100), P(0, 150), P(30, 130));
            DxfPoint3AngularDimension dAng3 = Assert.Single(All<DxfPoint3AngularDimension>(doc.ModelSpace));

            Run(s, "DIMORDINATE", P(0, 0), P(0, -20));
            DxfOrdinateDimension dOrd = Assert.Single(All<DxfOrdinateDimension>(doc.ModelSpace));

            // 1. Radial non-arc/circle refusal says "arc or circle" (not "circle or arc").
            int h = s.History.Count;
            Run(s, "DIMREASSOCIATE", new[] { dRad.Handle }, Enter, new[] { line.Handle }, Enter);
            Assert.Contains("Object selected is not an arc or circle.", s.History.Skip(h));

            // 2. Linear <next> prompts refuse bad text with "Invalid input." (1st) and "Invalid point input." (2nd).
            h = s.History.Count;
            Run(s, "DIMREASSOCIATE", new[] { dLin.Handle }, Enter, "next", Enter, "bar", Enter);
            List<string> linOut = s.History.Skip(h).ToList();
            Assert.Contains("Invalid input.", linOut);
            Assert.Contains("Invalid point input.", linOut);

            // 3. 3-point angular <next> prompts: vertex "Invalid input.", 1st endpoint "Invalid input.", 2nd "Invalid point input.".
            h = s.History.Count;
            Run(s, "DIMREASSOCIATE", new[] { dAng3.Handle }, Enter, "foo", Enter, "bar", Enter, "baz", Enter);
            List<string> angOut = s.History.Skip(h).ToList();
            Assert.Equal(2, angOut.Count(m => m == "Invalid input."));
            Assert.Equal(1, angOut.Count(m => m == "Invalid point input."));

            // 4. Ordinate <next> prompt: "Invalid point input.".
            h = s.History.Count;
            Run(s, "DIMREASSOCIATE", new[] { dOrd.Handle }, Enter, "foo", Enter);
            Assert.Contains("Invalid point input.", s.History.Skip(h));
        }

        [Fact]
        public void Row18_DashDimDisassociate_IsUnknownCommand()
        {
            // AutoCAD 2021 (p3a-reassoc-disassoc.utf8.txt:774-775):
            // Unknown command "-DIMDISASSOCIATE".  Press F1 for help.
            CadDocument doc = Blank();
            CadCommandSession s = Start(doc);

            Assert.Null(s.Registry.Find("-DIMDISASSOCIATE"));
            Assert.NotNull(s.Registry.Find("DIMDISASSOCIATE"));

            int h = s.History.Count;
            Run(s, "-DIMDISASSOCIATE");
            Assert.Contains("Unknown command \"-DIMDISASSOCIATE\".  Press F1 for help.", s.History.Skip(h));
        }
    }
}

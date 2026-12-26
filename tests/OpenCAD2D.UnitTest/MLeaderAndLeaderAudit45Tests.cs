using System;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Audit45 package m45b regressions measured against AutoCAD 2021 accoreconsole:
    /// rows 5 (AIMLEADEREDITADD, AIMLEADEREDITREMOVE, MLEADEREDIT details),
    /// 8 (LEADER/QLEADER Copy MTEXT properties and invalid-object refusal),
    /// 10 (MLEADERALIGN with Content=None and command-line prompts),
    /// 12 (LEADER/QLEADER hook suppressed when DIMASZ is 0),
    /// 13 (TOLERANCE keeps Z / ELEVATION),
    /// 14 (LEADER prompt refusals and Format Exit handling),
    /// and 17 (MLEADERCOLLECT Wrap clamps negative width to 0).
    /// </summary>
    public class MLeaderAndLeaderAudit45Tests
    {
        private static readonly Tolerance Tol = Tolerance.Default;

        private static CadDocument Metric()
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            database.DimStyleTable[database.Dimstyle].Dimtad = 0;
            database.Dimtad = 0;
            return CadDocument.From(database, "metric.dxf");
        }

        private static CadDocument WithStandardMLeaderStyle()
        {
            CadDocument document = BlankWithMLeaderStyle();
            DxfMLeaderStyle style = CadMLeaderStyleEditor.Find(document.Database, "Standard");
            style.TextHeight = 0.18;
            style.LandingGap = 0.09;
            style.DoglegLength = 0.36;
            style.ArrowSize = 0.18;
            style.Scale = 1.0;
            return document;
        }

        // ---- Row 5: AIMLEADEREDITADD, AIMLEADEREDITREMOVE, and MLEADEREDIT details

        [Fact]
        public void Row5_MLeaderEdit_LoopsOnNonMLeaderAndLockedLayer_UsesAutoCadPrompts_AndKeepsMLeaderZ()
        {
            CadDocument document = WithStandardMLeaderStyle();
            document.ApplyEdit("setup", null, s =>
            {
                s.Database.LayerTable.Add(new DxfLayerTableRecord { Name = "LOCKED", IsLocked = true });
                s.Database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)));
            });
            string lineHandle = Assert.Single(All<DxfLine>(document.ModelSpace)).Handle;

            // Create a multileader at ELEVATION = 5, plus a locked multileader.
            Run(Session(document), "ELEVATION", "5");
            Run(Session(document), "MLD", P(0, 10), P(10, 20), "MLZ5");
            string mlz5 = All<DxfMLeader>(document.ModelSpace).Last().Handle;
            Run(Session(document), "ELEVATION", "0");
            Run(Session(document), "MLD", P(0, 30), P(10, 40), "MLLOCK");
            string mlLock = All<DxfMLeader>(document.ModelSpace).Last().Handle;
            document.ApplyEdit("lock", null, s => s.Document.FindEntity(mlLock).Layer = "LOCKED");

            // Selecting LINE then locked multileader prints AutoCAD 2021 messages and loops "Select a multileader:".
            CadCommandSession session = Run(Session(document), "MLEADEREDIT", new[] { lineHandle });
            Assert.Contains("Object selected was not a multileader.", session.History);
            Assert.True(session.IsRunning);
            Assert.Equal("Select a multileader:", session.PromptText);

            Run(session, (object)new[] { mlLock });
            Assert.Contains("1 was on a locked layer.", session.History);
            Assert.True(session.IsRunning);
            Assert.Equal("Select a multileader:", session.PromptText);

            // Selecting mlz5 (at Z=5) while ELEVATION=9 still projects the new arrowhead onto the multileader's plane (Z=5).
            Run(Session(document), "ELEVATION", "9");
            Run(session, new[] { mlz5 }, P(0, 25));
            DxfMLeader afterAdd = Entity<DxfMLeader>(document, mlz5);
            Assert.Equal(2, afterAdd.LeaderLineCount);
            GeoPoint3 addedArrow = afterAdd
                .GetLeaderIndexes()
                .SelectMany(afterAdd.GetLeaderLineIndexes)
                .Select(afterAdd.GetFirstVertex)
                .First(p => Math.Abs(p.Y - 25.0) < 1E-6);
            Assert.Equal(5.0, addedArrow.Z, 6);

            // Switching to Remove leaders uses AutoCAD's "Specify leaders to remove or [Add leaders]:" prompt.
            Run(session, "R");
            Assert.Equal("Specify leaders to remove or [Add leaders]:", session.PromptText);
            Run(session, Enter);
            Assert.False(session.IsRunning);
        }

        [Fact]
        public void Row5_AiMLeaderEditAddAndRemove_AreRegisteredAndStartInAddOrRemoveMode()
        {
            CadDocument document = WithStandardMLeaderStyle();
            document.ApplyEdit("line", null, s =>
                s.Database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)))
            );
            string lineHandle = Assert.Single(All<DxfLine>(document.ModelSpace)).Handle;
            Run(Session(document), "MLD", P(0, 10), P(10, 20), "ML1");
            string ml = Assert.Single(All<DxfMLeader>(document.ModelSpace)).Handle;

            // AIMLEADEREDITADD starts in add mode and loops on invalid selection.
            CadCommandSession add = Run(Session(document), "AIMLEADEREDITADD", new[] { lineHandle });
            Assert.Contains("Object selected was not a multileader.", add.History);
            Assert.Equal("Select a multileader:", add.PromptText);
            Run(add, (object)new[] { ml });
            Assert.Equal("Specify leader arrowhead location or [Remove leaders]:", add.PromptText);
            Run(add, P(0, 25), Enter);
            Assert.Equal(2, Entity<DxfMLeader>(document, ml).LeaderLineCount);

            // AIMLEADEREDITREMOVE starts directly in remove mode ("Specify leaders to remove or [Add leaders]:").
            CadCommandSession remove = Run(Session(document), "AIMLEADEREDITREMOVE", new[] { ml });
            Assert.Equal("Specify leaders to remove or [Add leaders]:", remove.PromptText);
            Run(remove, P(0, 25), Enter);
            Assert.Equal(1, Entity<DxfMLeader>(document, ml).LeaderLineCount);
        }

        // ---- Row 8: LEADER/QLEADER Copy keeps MTEXT properties and refuses invalid objects

        [Fact]
        public void Row8_LeaderCopy_KeepsMTextProperties_ResetsRotation_AndRefusesInvalidSelection()
        {
            CadDocument document = Metric();
            string lineHandle = null;
            string mtextHandle = null;
            string textHandle = null;
            document.ApplyEdit("setup", null, s =>
            {
                s.Database.LayerTable.Add(new DxfLayerTableRecord { Name = "L1" });
                s.Database.LayerTable.Add(new DxfLayerTableRecord { Name = "L2" });
                s.Database.LinetypeTable.Add(new DxfLinetypeTableRecord { Name = "MYDASH" });
                s.Database.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = "TS1", FileName = "arial.ttf" });

                var line = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0));
                s.Append(document.ModelSpace, line);
                lineHandle = line.Handle;

                var mtext = new DxfMText
                {
                    Layer = "L1",
                    Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 1),
                    Linetype = "MYDASH",
                    LinetypeScale = 2.0,
                    LineWeight = DxfLineWeight.LineWeight050,
                    Location = new GeoPoint3(200, 200, 0),
                    TextHeight = 2.5,
                    Width = 20.0,
                    Contents = "RichMText",
                    TextStyleName = "TS1",
                    Rotation = Math.PI / 4.0,
                    LineSpacingStyle = DxfLineSpacingStyle.Exactly,
                    LineSpacingFactor = 1.5,
                    BackgroundFill = true,
                    BackgroundFillColor = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 3),
                    BackgroundScaleFactor = 1.5,
                };
                s.Append(document.ModelSpace, mtext);
                mtextHandle = mtext.Handle;

                var dbText = new DxfDBText
                {
                    Layer = "L1",
                    Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 2),
                    Position = new GeoPoint3(200, 220, 0),
                    Height = 2.5,
                    TextString = "RichText",
                    TextStyleName = "TS1",
                };
                s.Append(document.ModelSpace, dbText);
                textHandle = dbText.Handle;

                s.Database.Clayer = "L2";
                s.Database.Cecolor = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 4);
                s.Database.Dimclrt = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 6);
            });

            // Selecting LINE at "Select an object to copy:" prints AutoCAD's refusal and stays at that prompt.
            CadCommandSession session = Run(
                Session(document),
                "LEADER",
                P(0, 60),
                P(10, 70),
                Enter,
                Enter,
                "C",
                new[] { lineHandle }
            );
            Assert.Contains("Please select an mtext, text, block reference, or tolerance object.", session.History);
            Assert.Equal("Select an object to copy:", session.PromptText);

            // Picking the rich MTEXT copies all its entity and MText properties (except placement/rotation).
            Run(session, (object)new[] { mtextHandle });
            Assert.False(session.IsRunning);

            DxfLeader leader = Assert.Single(All<DxfLeader>(document.ModelSpace));
            DxfMText copied = Assert.IsType<DxfMText>(leader.Annotation);
            Assert.Equal("L1", copied.Layer);
            Assert.Equal(1, copied.Color.ColorIndex);
            Assert.Equal("MYDASH", copied.Linetype);
            Assert.Equal(2.0, copied.LinetypeScale, 6);
            Assert.Equal(DxfLineWeight.LineWeight050, copied.LineWeight);
            Assert.Equal(2.5, copied.TextHeight, 6);
            Assert.Equal(20.0, copied.Width, 6);
            Assert.Equal("RichMText", copied.Contents);
            Assert.Equal("TS1", copied.TextStyleName);
            Assert.Equal(0.0, copied.Rotation, 6);
            Assert.Equal(DxfLineSpacingStyle.Exactly, copied.LineSpacingStyle);
            Assert.Equal(1.5, copied.LineSpacingFactor, 6);
            Assert.True(copied.BackgroundFill);
            Assert.Equal(3, copied.BackgroundFillColor.ColorIndex);
            Assert.Equal(1.5, copied.BackgroundScaleFactor, 6);

            // Copying TEXT still creates an MTEXT on current layer/color (L2 / color 4), matching AutoCAD 2021.
            Run(Session(document), "LEADER", P(0, 80), P(10, 90), Enter, Enter, "C", new[] { textHandle });
            DxfMText fromText = Assert.IsType<DxfMText>(All<DxfLeader>(document.ModelSpace).Last().Annotation);
            Assert.Equal("L2", fromText.Layer);
            Assert.Equal(4, fromText.Color.ColorIndex);
            Assert.Equal(0.0, fromText.Width, 6);
            Assert.Equal("RichText", fromText.Contents);

            // Pressing Enter at "Select an object to copy:" returns to "Enter an annotation option ...".
            CadCommandSession empty = Run(Session(document), "LEADER", P(0, 100), P(10, 110), Enter, Enter, "C", Enter);
            Assert.Equal("Enter an annotation option [Tolerance/Copy/Block/None/Mtext] <Mtext>:", empty.PromptText);
            Run(empty, "N");
            Assert.False(empty.IsRunning);
        }

        [Fact]
        public void Row8_QLeaderCopyObject_RefusesInvalidSelection_AndKeepsMTextProperties()
        {
            CadDocument document = Metric();
            string lineHandle = null;
            string mtextHandle = null;
            document.ApplyEdit("setup", null, s =>
            {
                s.Database.LayerTable.Add(new DxfLayerTableRecord { Name = "QL1" });
                var settings = CadQLeaderSettings.Read(s.Database);
                settings.Annotation = CadQLeaderAnnotation.CopyObject;
                settings.Write(s.Database);

                var line = new DxfLine(new GeoPoint3(300, 300, 0), new GeoPoint3(310, 300, 0));
                s.Append(document.ModelSpace, line);
                lineHandle = line.Handle;

                var mtext = new DxfMText
                {
                    Layer = "QL1",
                    Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 1),
                    Location = new GeoPoint3(200, 200, 0),
                    TextHeight = 2.5,
                    Width = 20.0,
                    Contents = "QRichMText",
                    LineSpacingStyle = DxfLineSpacingStyle.Exactly,
                    LineSpacingFactor = 1.5,
                };
                s.Append(document.ModelSpace, mtext);
                mtextHandle = mtext.Handle;
            });

            CadCommandSession session = Run(
                Session(document),
                "QLEADER",
                P(0, 400),
                P(10, 410),
                Enter,
                new[] { lineHandle }
            );
            Assert.Contains("Please select an mtext, text, block reference, or tolerance object.", session.History);
            Assert.Equal("Select an object to copy:", session.PromptText);

            Run(session, (object)new[] { mtextHandle });
            Assert.False(session.IsRunning);

            DxfMText copied = Assert.IsType<DxfMText>(Assert.Single(All<DxfLeader>(document.ModelSpace)).Annotation);
            Assert.Equal("QL1", copied.Layer);
            Assert.Equal(1, copied.Color.ColorIndex);
            Assert.Equal(20.0, copied.Width, 6);
            Assert.Equal(DxfLineSpacingStyle.Exactly, copied.LineSpacingStyle);
            Assert.Equal(1.5, copied.LineSpacingFactor, 6);
        }

        // ---- Row 10: MLEADERALIGN accepts Content=None and fixes prompts

        [Fact]
        public void Row10_MLeaderAlign_AcceptsContentNone_AndMatchesAutoCadPrompts()
        {
            CadDocument document = WithStandardMLeaderStyle();
            document.ApplyEdit("line", null, s =>
                s.Database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)))
            );
            string lineHandle = Assert.Single(All<DxfLine>(document.ModelSpace)).Handle;

            // Create an MText multileader and a Content=None multileader.
            Run(Session(document), "MLD", P(0, 100), P(30, 110), "MR");
            string mr = All<DxfMLeader>(document.ModelSpace).Last().Handle;
            Run(Session(document), "MLD", "O", "C", "N", "X", P(0, 120), P(10, 130));
            string nr = All<DxfMLeader>(document.ModelSpace).Last().Handle;
            Assert.Equal(DxfContentType.NoneContent, Entity<DxfMLeader>(document, nr).ContentType);

            // 1) Selecting LINE + MR + NR filters only the LINE ("1 was filtered out" with NO trailing period)
            //    and keeps NR (Content=None).
            CadCommandSession session = Run(Session(document), "MLEADERALIGN", new[] { lineHandle, mr, nr }, Enter);
            Assert.Contains("1 was filtered out", session.History);
            Assert.DoesNotContain("1 was filtered out.", session.History);
            Assert.Equal(1, session.History.Count(l => l.StartsWith("Current mode:", StringComparison.Ordinal)));

            // 2) Options -> Spacing refuses "abc" with "Requires numeric value or option keyword.",
            //    and returning from Options does NOT print "Current mode:" a second time.
            Run(session, "O", "S", "abc");
            Assert.Contains("Requires numeric value or option keyword.", session.History);
            Run(session, "10");
            Assert.Equal(1, session.History.Count(l => l.StartsWith("Current mode:", StringComparison.Ordinal)));

            // Switch back to Use current spacing, pick LINE at reference prompt -> silent re-prompt (no error text).
            Run(session, "O", "U");
            int historyBefore = session.History.Count;
            Run(session, (object)new[] { lineHandle });
            Assert.Equal("Select multileader to align to or [Options]:", session.PromptText);
            Assert.DoesNotContain(session.History.Skip(historyBefore), l =>
                l.Contains("Object selected is not a multileader")
            );

            // Align vertically along (0, 1) to MR (anchor at 30.36, 110): NR's landing moves from (10, 130) to (30, 130).
            Run(session, new[] { mr }, P(30.36, 200));
            Assert.False(session.IsRunning);

            DxfMLeader nrAfter = Entity<DxfMLeader>(document, nr);
            int lineIdx = nrAfter.GetLeaderLineIndexes(nrAfter.GetLeaderIndexes()[0])[0];
            GeoPoint3 landing = nrAfter.GetLastVertex(lineIdx);
            Assert.Equal(30.0, landing.X, 5);
            Assert.Equal(130.0, landing.Y, 5);
        }

        [Fact]
        public void Row10_MLeaderAlign_SpacingAndParallelWorkWithContentNone()
        {
            CadDocument document = WithStandardMLeaderStyle();
            NoFont(document);
            Run(Session(document), "MLD", P(0, 300), P(10, 310), "S1");
            string sm1 = All<DxfMLeader>(document.ModelSpace).Last().Handle;
            Run(Session(document), "MLD", "O", "C", "N", "X", P(0, 320), P(25, 330));
            string sn1 = All<DxfMLeader>(document.ModelSpace).Last().Handle;
            Run(Session(document), "MLD", "O", "C", "M", "X", P(0, 340), P(40, 350), "S2");
            string sm2 = All<DxfMLeader>(document.ModelSpace).Last().Handle;

            // Vertical spacing = 10: SM1 height 0.18 (Up=0.09), SN1 has zero box -> SN1 at Y=320.09, SM2 at Y=330.18.
            Run(
                Session(document),
                "MLEADERALIGN",
                new[] { sm1, sn1, sm2 },
                Enter,
                "O",
                "S",
                "10",
                new[] { sm1 },
                P(10.36, 400)
            );

            DxfMLeader sn1After = Entity<DxfMLeader>(document, sn1);
            int snLine = sn1After.GetLeaderLineIndexes(sn1After.GetLeaderIndexes()[0])[0];
            Assert.Equal(320.09, sn1After.GetLastVertex(snLine).Y, 3);
            DxfMLeader sm2After = Entity<DxfMLeader>(document, sm2);
            int sm2Line = sm2After.GetLeaderLineIndexes(sm2After.GetLeaderIndexes()[0])[0];
            Assert.Equal(330.18, sm2After.GetLastVertex(sm2Line).Y, 3);

            // Parallel mode also turns Content=None leader to match the reference angle (45 deg).
            Run(Session(document), "MLD", P(0, 400), P(10, 410), "P1");
            string pm1 = All<DxfMLeader>(document.ModelSpace).Last().Handle;
            Run(Session(document), "MLD", "O", "C", "N", "X", P(0, 420), P(30, 420));
            string pn1 = All<DxfMLeader>(document.ModelSpace).Last().Handle;

            Run(Session(document), "MLEADERALIGN", new[] { pm1, pn1 }, Enter, "O", "P", new[] { pm1 });
            DxfMLeader pn1After = Entity<DxfMLeader>(document, pn1);
            int pnLine = pn1After.GetLeaderLineIndexes(pn1After.GetLeaderIndexes()[0])[0];
            GeoPoint3 pnEnd = pn1After.GetLastVertex(pnLine);
            Assert.Equal(30.0 / Math.Sqrt(2.0), pnEnd.X, 4);
            Assert.Equal(420.0 + 30.0 / Math.Sqrt(2.0), pnEnd.Y, 4);
        }

        // ---- Row 12: LEADER / QLEADER hook with DIMASZ = 0

        [Fact]
        public void Row12_LeaderAndQLeader_WithDimaszZeroOnSteepLastSegment_HaveNoHookAndTwoVertices()
        {
            CadDocument document = Metric();
            document.ApplyEdit("dimasz", null, s => s.Database.Dimasz = 0.0);

            Run(Session(document), "LEADER", P(0, 60), P(10, 70), Enter, "ZeroAsz", Enter);
            DxfLeader leader = Assert.Single(All<DxfLeader>(document.ModelSpace));
            Assert.False(leader.HasHookLine);
            Assert.Equal(2, leader.NumVertices);
            Near(new GeoPoint3(0, 60, 0), leader.VertexAt(0));
            Near(new GeoPoint3(10, 70, 0), leader.VertexAt(1));

            Run(Session(document), "QLEADER", P(0, 140), P(10, 150), Enter, "0", "QZero", Enter);
            DxfLeader qleader = All<DxfLeader>(document.ModelSpace).Last();
            Assert.False(qleader.HasHookLine);
            Assert.Equal(2, qleader.NumVertices);
            Near(new GeoPoint3(0, 140, 0), qleader.VertexAt(0));
            Near(new GeoPoint3(10, 150, 0), qleader.VertexAt(1));
        }

        // ---- Row 13: TOLERANCE keeps Z / ELEVATION

        [Fact]
        public void Row13_Tolerance_KeepsElevationUcsZAndObjectSnapZ()
        {
            CadDocument document = Metric();
            string snapLineHandle = null;
            document.ApplyEdit("line", null, s =>
            {
                var line = new DxfLine(new GeoPoint3(0, 0, 12), new GeoPoint3(20, 0, 12));
                s.Append(document.ModelSpace, line);
                snapLineHandle = line.Handle;
            });
            CadCommandSession session = Session(document);
            session.UiRequested += (s, e) =>
            {
                if (e.Payload is CadToleranceRequest request)
                {
                    request.Rows[0].Symbol = 'j';
                    request.Rows[0].Tolerance1.Value = "0.1";
                    request.Action = CadDialogAction.Ok;
                    e.Handled = true;
                }
            };

            // ELEVATION = 5 -> 2D point gets Z = 5.
            Run(session, "ELEVATION", "5");
            Run(session, "TOLERANCE", P(10, 20));
            DxfTolerance byElev = Assert.Single(All<DxfTolerance>(document.ModelSpace));
            Assert.Equal(5.0, byElev.Location.Z, 6);

            // UCS origin Z = 3 with ELEVATION = 5 -> construction plane Z = 8.
            document.Ucs.SetCurrent(new CadUcs(new GeoPoint3(0, 0, 3), GeoVector3.XAxis, GeoVector3.YAxis));
            Run(session, "TOLERANCE", P(10, 20));
            DxfTolerance byUcs = All<DxfTolerance>(document.ModelSpace).Last();
            Assert.Equal(8.0, byUcs.Location.Z, 6);

            // Object-snapped point on a Z=12 line keeps Z = 12 when OSNAPZ = 0, and projects to Z = 8 when OSNAPZ = 1.
            Run(session, "TOLERANCE");
            session.Feed(new CadSnapResult(CadSnapKind.Endpoint, new GeoPoint2(0, 0), snapLineHandle), false);
            DxfTolerance bySnap = All<DxfTolerance>(document.ModelSpace).Last();
            Assert.Equal(12.0, bySnap.Location.Z, 6);

            Run(session, "OSNAPZ", "1");
            Run(session, "TOLERANCE");
            session.Feed(new CadSnapResult(CadSnapKind.Endpoint, new GeoPoint2(0, 0), snapLineHandle), false);
            DxfTolerance byOsnapZ = All<DxfTolerance>(document.ModelSpace).Last();
            Assert.Equal(8.0, byOsnapZ.Location.Z, 6);
        }

        // ---- Row 14: LEADER prompt refusals and Format Exit

        [Fact]
        public void Row14_Leader_RefusesInvalidInputWithAutoCadText_AndFormatRejectsXButAcceptsEAndExit()
        {
            CadDocument document = Metric();
            CadCommandSession session = Run(Session(document), "LEADER", "abc");
            Assert.Equal("Invalid Input.", session.History.Last());
            Assert.Equal("Specify leader start point:", session.PromptText);

            Run(session, P(0, 0), "abc");
            Assert.Equal("Invalid Input.", session.History.Last());
            Assert.Equal("Specify next point:", session.PromptText);

            Run(session, P(10, 10), "abc");
            Assert.Equal("Invalid Input.", session.History.Last());
            Assert.Equal("Specify next point or [Annotation/Format/Undo] <Annotation>:", session.PromptText);

            // Format prompt: [Spline/STraight/Arrow/None] <Exit>: refuses "abc" and "X" with "Invalid Input.", accepts "E" and "Exit".
            Run(session, "F");
            Assert.Equal("Enter leader format option [Spline/STraight/Arrow/None] <Exit>:", session.PromptText);

            Run(session, "abc");
            Assert.Equal("Invalid Input.", session.History.Last());
            Assert.Equal("Enter leader format option [Spline/STraight/Arrow/None] <Exit>:", session.PromptText);

            Run(session, "X");
            Assert.Equal("Invalid Input.", session.History.Last());
            Assert.Equal("Enter leader format option [Spline/STraight/Arrow/None] <Exit>:", session.PromptText);

            Run(session, "E");
            Assert.Equal("Specify next point or [Annotation/Format/Undo] <Annotation>:", session.PromptText);

            Run(session, "F", "Exit");
            Assert.Equal("Specify next point or [Annotation/Format/Undo] <Annotation>:", session.PromptText);

            // Annotation option prompt also refuses invalid text with "Invalid Input.".
            Run(session, "A", Enter, "abc");
            Assert.Equal("Invalid Input.", session.History.Last());
            Assert.Equal("Enter an annotation option [Tolerance/Copy/Block/None/Mtext] <Mtext>:", session.PromptText);

            Run(session, "N");
            Assert.False(session.IsRunning);
        }

        // ---- Row 17: MLEADERCOLLECT Wrap clamps negative width to 0

        [Fact]
        public void Row17_MLeaderCollect_WrapNegativeWidth_ClampsToZero_NotNegativeDefault()
        {
            CadDocument document = WithStandardMLeaderStyle();
            DxfDatabase database = document.Database;
            var tag = new DxfBlockTableRecord { Name = "TAG" };
            database.BlockTable.Add(tag);
            tag.AppendEntity(new DxfCircle(GeoPoint3.Origin, new GeoVector3(0, 0, 1), 5));
            DxfMLeaderStyle style = CadMLeaderStyleEditor.Find(database, "Standard");
            style.ContentType = DxfContentType.BlockContent;
            style.Block = tag;

            Run(Session(document), "MLD", P(0, 0), P(10, 10));
            Run(Session(document), "MLD", P(0, 20), P(15, 30));
            Run(Session(document), "MLD", P(0, 40), P(20, 50));
            string[] handles = All<DxfMLeader>(document.ModelSpace).Select(m => m.Handle).ToArray();

            // Set width 25 -> shows <25.000000>; then enter -10 -> clamps stored width to 0 (<0.000000>), not <-10.000000>.
            CadCommandSession session = Run(Session(document), "MLEADERCOLLECT", handles, Enter, "W", "25", "W");
            Assert.Equal("Specify wrap width or [Number]: <25.000000>", session.PromptText);

            Run(session, "-10", "W");
            Assert.Equal("Specify wrap width or [Number]: <0.000000>", session.PromptText);

            // Placing with Enter keeps 0 width -> stacks 1 block per row.
            Run(session, Enter, P(150, 150));
            Assert.False(session.IsRunning);
            double[] xs = handles.Select(h => Entity<DxfMLeader>(document, h).BlockPosition.X).ToArray();
            double[] ys = handles.Select(h => Entity<DxfMLeader>(document, h).BlockPosition.Y).ToArray();
            Assert.Equal(new[] { 155.0, 155.0, 155.0 }, xs);
            Assert.Equal(new[] { 145.0, 135.0, 125.0 }, ys);
        }

        // ---- Round 2 review findings

        [Fact]
        public void Round2_QLeaderReuseCurrent_UsesCurrentLayerAndColor_WhileCopyKeepsMTextProperties()
        {
            CadDocument document = Metric();
            string mtextHandle = null;
            document.ApplyEdit("setup", null, s =>
            {
                s.Database.LayerTable.Add(new DxfLayerTableRecord { Name = "SRC" });
                s.Database.LayerTable.Add(new DxfLayerTableRecord { Name = "NEW" });
                var settings = CadQLeaderSettings.Read(s.Database);
                settings.Annotation = CadQLeaderAnnotation.CopyObject;
                settings.Reuse = CadQLeaderReuse.ReuseNext;
                settings.Write(s.Database);

                var mtext = new DxfMText
                {
                    Layer = "SRC",
                    Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 1),
                    Location = new GeoPoint3(200, 200, 0),
                    TextHeight = 2.5,
                    Width = 20.0,
                    Contents = "ReusedWords",
                };
                s.Append(document.ModelSpace, mtext);
                mtextHandle = mtext.Handle;
            });

            // Copy path keeps SRC layer, color 1, width 20.
            Run(Session(document), "QLEADER", P(0, 0), P(10, 10), Enter, new[] { mtextHandle });
            DxfMText firstCopy = Assert.IsType<DxfMText>(Assert.Single(All<DxfLeader>(document.ModelSpace)).Annotation);
            Assert.Equal("SRC", firstCopy.Layer);
            Assert.Equal(1, firstCopy.Color.ColorIndex);
            Assert.Equal(20.0, firstCopy.Width, 6);

            // Switch current layer/color; Reuse Current keeps its old behaviour (current layer NEW, current color 3).
            document.ApplyEdit("current", null, s =>
            {
                s.Database.Clayer = "NEW";
                s.Database.Cecolor = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 3);
            });
            Run(Session(document), "QLEADER", P(0, 50), P(10, 60), Enter);
            DxfMText reused = Assert.IsType<DxfMText>(All<DxfLeader>(document.ModelSpace).Last().Annotation);
            Assert.Equal("NEW", reused.Layer);
            Assert.Equal(3, reused.Color.ColorIndex);
            Assert.Equal("ReusedWords", reused.Contents);
        }

        [Fact]
        public void Round2_MLeaderAlign_SpecifySpacing_RefusesTypedPointPickedPointAndEntity()
        {
            CadDocument document = WithStandardMLeaderStyle();
            string lineHandle = null;
            document.ApplyEdit("line", null, s =>
            {
                var line = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0));
                s.Append(document.ModelSpace, line);
                lineHandle = line.Handle;
            });
            Run(Session(document), "MLD", P(0, 10), P(10, 20), "A");
            Run(Session(document), "MLD", P(0, 30), P(20, 40), "B");
            string[] handles = All<DxfMLeader>(document.ModelSpace).Select(m => m.Handle).ToArray();

            CadCommandSession session = Session(document);
            Run(session, "(setq ln1 (handent \"" + lineHandle + "\"))");
            Run(session, "MLEADERALIGN", handles, Enter, "O", "S");
            Assert.Equal("Specify spacing <0.000000>:", session.PromptText);

            // Typed 2D point "0,0" must be refused, not start "Specify second point:".
            Run(session, "0,0");
            Assert.Equal("Requires numeric value or option keyword.", session.History.Last());
            Assert.Equal("Specify spacing <0.000000>:", session.PromptText);

            // Picked canvas point must also be refused.
            Run(session, P(10, 0));
            Assert.Equal("Requires numeric value or option keyword.", session.History.Last());
            Assert.Equal("Specify spacing <0.000000>:", session.PromptText);

            // Direct selection and LISP entity (!ln1) must also be refused.
            Run(session, (object)new[] { lineHandle });
            Assert.Equal("Requires numeric value or option keyword.", session.History.Last());
            Assert.Equal("Specify spacing <0.000000>:", session.PromptText);

            Run(session, "!ln1");
            Assert.Equal("Requires numeric value or option keyword.", session.History.Last());
            Assert.Equal("Specify spacing <0.000000>:", session.PromptText);

            // A plain numeric value is still accepted.
            Run(session, "12");
            Assert.Equal("Select multileader to align to or [Options]:", session.PromptText);
        }

        [Fact]
        public void Round2_MLeaderEdit_MissAtSpecifyLeadersToRemove_WritesObjectSelectedWasNotAMultileader()
        {
            CadDocument document = WithStandardMLeaderStyle();
            Run(Session(document), "MLD", P(0, 10), P(10, 20), "ML1");
            string ml = Assert.Single(All<DxfMLeader>(document.ModelSpace)).Handle;
            Run(Session(document), "AIMLEADEREDITADD", new[] { ml }, P(0, 25), Enter);
            Assert.Equal(2, Entity<DxfMLeader>(document, ml).LeaderLineCount);

            CadCommandSession session = Run(Session(document), "AIMLEADEREDITREMOVE", new[] { ml }, P(500, 500));
            Assert.Equal("Object selected was not a multileader.", session.History.Last());
            Assert.Equal("Specify leaders to remove or [Add leaders]:", session.PromptText);
            Assert.Equal(2, Entity<DxfMLeader>(document, ml).LeaderLineCount);
        }

        [Fact]
        public void Round2_LeaderCopy_AnnotativeMText_DropsAnnotativeStateAndScaleContexts()
        {
            // AutoCAD 2021 (probe4-anno.utf8.txt): copying an annotative MTEXT in LEADER -> Copy drops AcadAnnotative
            // (Annotative=False) and drops the extension dictionary / scale contexts while keeping Layer, Color, Width.
            CadDocument document = Metric();
            DxfObjectContextCollection scales = document.Database.ObjectContextManager.GetContextCollection(
                "ACDB_ANNOTATIONSCALES"
            );
            DxfObjectContext scale12 = scales.GetContext("1:2");
            DxfObjectContext scale14 = scales.GetContext("1:4");

            string mtextHandle = null;
            document.ApplyEdit("setup", null, s =>
            {
                s.Database.LayerTable.Add(new DxfLayerTableRecord { Name = "L1" });
                s.Database.Cannoscale = "1:2";
                var mtext = new DxfMText
                {
                    Layer = "L1",
                    Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 1),
                    Location = new GeoPoint3(200, 200, 0),
                    TextHeight = 2.5,
                    Width = 20.0,
                    Contents = "AnnoMText",
                };
                s.Append(document.ModelSpace, mtext);
                mtext.Annotative = DxfAnnotativeStates.True;
                mtext.AddContext(scale14);
                mtextHandle = mtext.Handle;
            });

            DxfMText source = Entity<DxfMText>(document, mtextHandle);
            Assert.Equal(DxfAnnotativeStates.True, source.Annotative);
            Assert.True(source.HasContext(scale12));
            Assert.True(source.HasContext(scale14));

            Run(Session(document), "LEADER", P(0, 0), P(10, 10), Enter, Enter, "C", new[] { mtextHandle });

            DxfLeader leader = Assert.Single(All<DxfLeader>(document.ModelSpace));
            DxfMText copied = Assert.IsType<DxfMText>(leader.Annotation);
            Assert.Equal(DxfAnnotativeStates.False, copied.Annotative);
            Assert.False(copied.HasContext(scale12));
            Assert.False(copied.HasContext(scale14));
            Assert.Equal("L1", copied.Layer);
            Assert.Equal(1, copied.Color.ColorIndex);
            Assert.Equal(20.0, copied.Width, 6);
            Assert.Equal(DxfAttachmentPoint.MiddleLeft, copied.Attachment);
            Near(new GeoPoint3(10.0 + document.Database.Dimgap, 10.0, 0.0), copied.Location);
            AssertReopens(document);
        }
    }
}

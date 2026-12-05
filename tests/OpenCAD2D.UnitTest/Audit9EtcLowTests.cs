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
    public class Audit9EtcLowTests
    {
        private static readonly Tolerance Tol = new Tolerance(1e-6, 1e-6);

        private static CadCommandSession Start(CadDocument document, params object[] inputs)
        {
            CadCommandSession session = Session(document);
            session.Tolerance = Tol;
            return Run(session, inputs);
        }

        // #114: MATCHPROP aggregates locked-layer message as "N were on a locked layer." instead of N separate lines
        [Fact]
        public void MatchProp_MultipleTargetsOnLockedLayer_WritesSingleAggregatedCount()
        {
            var db = new DxfDatabase("AC1027");
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "LK", IsLocked = true });
            var src = new DxfLine(new GeoPoint3(0, 20, 0), new GeoPoint3(10, 20, 0));
            var t1 = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)) { Layer = "LK" };
            var t2 = new DxfLine(new GeoPoint3(0, 5, 0), new GeoPoint3(10, 5, 0)) { Layer = "LK" };
            var t3 = new DxfLine(new GeoPoint3(0, 10, 0), new GeoPoint3(10, 10, 0)) { Layer = "LK" };
            db.ModelSpace.AppendEntity(src);
            db.ModelSpace.AppendEntity(t1);
            db.ModelSpace.AppendEntity(t2);
            db.ModelSpace.AppendEntity(t3);
            CadDocument doc = CadDocument.From(db, "matchprop-locked.dxf");

            CadCommandSession session = Start(
                doc,
                "MATCHPROP",
                new[] { src.Handle },
                new[] { t1.Handle, t2.Handle, t3.Handle },
                Enter
            );

            Assert.Contains("3 were on a locked layer.", session.History);
            Assert.DoesNotContain("1 was on a locked layer.", session.History);
        }

        // #117 (part 2): CLASSICGROUP Esc during Highlight rolls back uncommitted edits and clears selection
        [Fact]
        public void ClassicGroup_EscapeDuringHighlight_RollsBackEditsAndClearsSelection()
        {
            var db = new DxfDatabase("AC1027");
            var l1 = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0));
            db.ModelSpace.AppendEntity(l1);
            CadDocument doc = CadDocument.From(db, "classicgroup-esc.dxf");
            Start(doc, "-GROUP", "Create", "G1", Enter, new[] { l1.Handle }, Enter);

            CadCommandSession session = Session(doc);
            session.Tolerance = Tol;
            session.UiRequested += (s, e) =>
            {
                if (e.Name == "CLASSICGROUP")
                {
                    var req = (CadGroupManagerRequest)e.Payload;
                    req.Selected = "G1";
                    req.GroupName = "G1_RENAMED";
                    req.Changing("Rename", null);
                    req.Selected = "G1_RENAMED";
                    req.Pick = "Highlight";
                    req.Action = CadDialogAction.SelectObjects;
                    e.Handled = true;
                }
            };

            Run(session, "CLASSICGROUP");
            Assert.True(session.IsRunning);
            Assert.NotEmpty(doc.Selection.Handles);

            Run(session, Esc);
            Assert.False(session.IsRunning);
            Assert.Empty(doc.Selection.Handles);
            Assert.True(doc.Database.GroupDictionary.Contains("G1"));
            Assert.False(doc.Database.GroupDictionary.Contains("G1_RENAMED"));
        }

        // #117 (part 4): BURST copies Thickness from DxfAttributeReference to DxfDBText
        [Fact]
        public void Burst_CopiesThicknessFromAttributeReferenceToText()
        {
            string block = TestDrawings.Block(
                "TB",
                TestDrawings.Line(0, 0, 10, 0),
                TestDrawings.Entity(
                    "ATTDEF",
                    "0",
                    256,
                    null,
                    "10",
                    0.0,
                    "20",
                    0.0,
                    "30",
                    0.0,
                    "39",
                    5.0,
                    "40",
                    5.0,
                    "1",
                    "VAL",
                    "3",
                    "P",
                    "2",
                    "T",
                    "70",
                    0
                )
            );
            string insert =
                "0\nINSERT\n5\nB1\n8\n0\n66\n1\n2\nTB\n10\n0\n20\n0\n30\n0\n41\n1\n42\n1\n43\n1\n"
                + TestDrawings.Entity(
                    "ATTRIB",
                    "0",
                    1,
                    "B2",
                    "10",
                    0.0,
                    "20",
                    0.0,
                    "30",
                    0.0,
                    "39",
                    5.0,
                    "40",
                    5.0,
                    "1",
                    "VAL",
                    "2",
                    "T",
                    "70",
                    0
                )
                + "0\nSEQEND\n5\nB5\n8\n0\n";
            CadDocument doc = CadDocument.From(TestDrawings.Drawing(null, block, insert), "burst-thickness.dxf");

            Start(doc, "BURST", new[] { "B1" }, Enter);

            DxfDBText text = Assert.Single(doc.ModelSpace.Block.OfType<DxfDBText>());
            Assert.Equal(5.0, text.Thickness, 6);
        }

        // #118: SETVAR ? supports full AutoCAD wildcards (comma list, ~, [...]) via CadWildcard.IsMatch
        [Fact]
        public void SetVarList_SupportsCommaSeparatedAndBracketWildcards()
        {
            var db = new DxfDatabase("AC1027");
            CadDocument doc = CadDocument.From(db, "setvar-wildcards.dxf");

            CadCommandSession session = Start(doc, "SETVAR", "?", "CLAYER,CECOLOR");
            Assert.Contains(session.History, l => l.StartsWith("CLAYER", StringComparison.Ordinal));
            Assert.Contains(session.History, l => l.StartsWith("CECOLOR", StringComparison.Ordinal));

            CadCommandSession bracket = Start(doc, "SETVAR", "?", "USER[IR]1");
            Assert.Contains(bracket.History, l => l.StartsWith("USERI1", StringComparison.Ordinal));
            Assert.Contains(bracket.History, l => l.StartsWith("USERR1", StringComparison.Ordinal));
        }

        // #119 (parts 1-5): small edge cases in UNITS, CDATE, CENTERLAYER
        [Fact]
        public void UnitsTyped_WithNegativeLuprec_ClampsFractionDenominatorDefault()
        {
            var raw = new DxfDatabase("AC1027");
            raw.SetHeader("$LUPREC", new DxfTypedValue(70, "-1"));
            CadDocument doc = CadDocument.From(raw, "units-luprec-neg.dxf");

            CadCommandSession session = Start(doc, "-UNITS", "4");
            Assert.Contains("<1>:", session.PromptText);
        }

        [Fact]
        public void UnitsDialog_PickAngleUnderRotatedUcs_ComputesAngleInUcs()
        {
            var db = new DxfDatabase("AC1027");
            CadDocument doc = CadDocument.From(db, "units-pick-ucs.dxf");
            CadCommandSession session = Session(doc);
            session.Tolerance = Tol;
            Run(session, "UCS", "Z", "30");

            int calls = 0;
            double pickedAngle = -1.0;
            session.UiRequested += (s, e) =>
            {
                if (e.Name == "UNITS")
                {
                    var req = (CadUnitsRequest)e.Payload;
                    calls++;
                    if (calls == 1)
                    {
                        req.Action = CadDialogAction.SelectObjects;
                    }
                    else
                    {
                        pickedAngle = req.BaseAngle;
                        req.Action = CadDialogAction.Ok;
                    }

                    e.Handled = true;
                }
            };

            // Pick (0,0) -> (10,0) in UCS (which is at 30 deg in WCS): UCS angle must be 0 rad, not 30 deg.
            Run(session, "UNITS", "0,0", "10,0");

            Assert.Equal(0.0, pickedAngle, 6);
        }

        [Fact]
        public void CDate_UsesDocumentTimesClockConsistentWithDate()
        {
            var db = new DxfDatabase("AC1027");
            CadDocument doc = CadDocument.From(db, "cdate-clock.dxf");
            var fixedTime = new DateTime(2025, 1, 2, 3, 4, 5, 678, DateTimeKind.Local);
            doc.Times.Clock = () => fixedTime;
            CadCommandSession session = Session(doc);

            string cdate = session.Registry.FindVariable("CDATE").GetValue(session);

            Assert.Equal("20250102.030405678", cdate);
        }

        [Fact]
        public void CenterLayer_TrimsWhitespaceBeforeCheckingDot()
        {
            var db = new DxfDatabase("AC1027");
            CadDocument doc = CadDocument.From(db, "centerlayer-dot.dxf");
            CadCommandSession session = Session(doc);
            string refusal = session.Registry.FindVariable("CENTERLAYER").SetFromText(session, " . ");

            Assert.Null(refusal);
            Assert.Equal(".", doc.Database.CenterLayer);
        }
    }
}

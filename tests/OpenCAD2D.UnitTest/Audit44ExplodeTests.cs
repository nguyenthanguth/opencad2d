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
    /// Parity tests for audit44 package b44c (rows 7, 8, 10, 17), measured against AutoCAD 2021 accoreconsole:
    /// XPLODE, EXPLMODE, -INSERT *&lt;block&gt;, and EXPLODE messages/filtering for 280=0 blocks and MINSERT.
    /// </summary>
    public sealed class Audit44ExplodeTests
    {
        private static CadCommandSession Start(CadDocument document, params object[] inputs)
        {
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            return Run(session, inputs);
        }

        private static CadDocument WithBlocks(bool explodable = true)
        {
            var db = new DxfDatabase("AC1032") { Insunits = DxfUnits.Millimeters };
            db.LayerTable.Add(
                new DxfLayerTableRecord { Name = "L1", Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 1) }
            );
            db.LayerTable.Add(
                new DxfLayerTableRecord { Name = "L2", Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 2) }
            );

            var geo = new DxfBlockTableRecord
            {
                Name = "B_GEO",
                Units = DxfUnits.Millimeters,
                Explodable = explodable,
            };
            db.BlockTable.Add(geo);
            geo.AppendEntity(
                new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0))
                {
                    Layer = "0",
                    Color = DxfColor.ByBlock,
                    Linetype = "ByBlock",
                    LineWeight = DxfLineWeight.ByBlock,
                }
            );
            geo.AppendEntity(
                new DxfCircle(new GeoPoint3(5, 0, 0), new GeoVector3(0, 0, 1), 2.0)
                {
                    Layer = "L1",
                    Color = DxfColor.ByLayer,
                    Linetype = "ByLayer",
                    LineWeight = DxfLineWeight.ByLayer,
                }
            );
            geo.AppendEntity(
                new DxfDBText
                {
                    Position = new GeoPoint3(1, 1, 0),
                    TextString = "HI",
                    Height = 2.0,
                    Layer = "0",
                    Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 3),
                    Linetype = "Continuous",
                    LineWeight = DxfLineWeight.LineWeight050,
                }
            );

            var noExp = new DxfBlockTableRecord
            {
                Name = "B_NOEXP",
                Units = DxfUnits.Millimeters,
                Explodable = false,
            };
            db.BlockTable.Add(noExp);
            noExp.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(5, 0, 0)));

            var inch = new DxfBlockTableRecord
            {
                Name = "B_IN",
                Units = DxfUnits.Inches,
                Explodable = true,
            };
            db.BlockTable.Add(inch);
            inch.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(1, 0, 0)));

            return CadDocument.From(db, "b44c.dxf");
        }

        private static DxfBlockReference AppendInsert(
            CadDocument document,
            string blockName,
            GeoPoint3 position,
            GeoVector3 scale,
            string layer = "0",
            DxfColor color = null,
            string linetype = "ByLayer",
            DxfLineWeight lineWeight = DxfLineWeight.ByLayer
        )
        {
            DxfBlockReference insert = null;
            document.ApplyEdit("add insert", null, s =>
            {
                insert = new DxfBlockReference(position, s.Database.BlockTable[blockName])
                {
                    ScaleFactors = scale,
                    Layer = layer,
                    Color = color ?? DxfColor.ByLayer,
                    Linetype = linetype,
                    LineWeight = lineWeight,
                };
                s.Append(s.Document.ModelSpace, insert);
            });
            return insert;
        }

        // Row 8: EXPLMODE system variable registration, bounds, Lisp access, and undo.
        [Fact]
        public void Row8_ExplmodeVariable_DefaultsToOne_ValidatesZeroOrOne_AndWorksFromLisp()
        {
            CadDocument doc = Blank();
            CadCommandSession session = Start(doc, "EXPLMODE");

            Assert.Equal("Enter new value for EXPLMODE <1>:", session.PromptText);
            Run(session, "-1");
            Assert.Equal("Requires 0 or 1 only.", session.History.Last());
            Run(session, "2");
            Assert.Equal("Requires 0 or 1 only.", session.History.Last());
            Run(session, "0");
            Assert.False(session.IsRunning);

            Run(session, "(getvar \"EXPLMODE\")");
            Assert.Contains("0", session.History.Last());

            Run(session, "U");
            Run(session, "(getvar \"EXPLMODE\")");
            Assert.Contains("1", session.History.Last());

            // AutoLISP setvar + undo on its own step, and out-of-range refusal.
            CadCommandSession lispSession = Session(Blank());
            Run(lispSession, "(setvar \"EXPLMODE\" 0)");
            Run(lispSession, "(getvar \"EXPLMODE\")");
            Assert.Contains("0", lispSession.History.Last());

            Run(lispSession, "U");
            Run(lispSession, "(getvar \"EXPLMODE\")");
            Assert.Contains("1", lispSession.History.Last());
        }

        // Row 8: EXPLODE honours EXPLMODE=0 for non-uniform and negative inserts, allowing uniform positive inserts.
        [Theory]
        [InlineData(2.0, 3.0, 2.0)]
        [InlineData(-1.0, 1.0, 1.0)]
        [InlineData(-1.0, -1.0, -1.0)]
        [InlineData(2.0, 2.0, 1.0)]
        public void Row8_ExplodeWithExplmodeZero_RejectsNonUniformOrNegativeInsertAtSelection(
            double sx,
            double sy,
            double sz
        )
        {
            CadDocument doc = WithBlocks();
            DxfBlockReference insert = AppendInsert(doc, "B_GEO", GeoPoint3.Origin, new GeoVector3(sx, sy, sz));
            CadCommandSession session = Start(doc, "EXPLMODE", "0");

            Run(session, "EXPLODE", new[] { insert.Handle });
            int foundAt = session.History.ToList().IndexOf("1 found");
            int msgAt = session.History.ToList().IndexOf("1 was not uniformly and positively scaled.");
            Assert.True(foundAt >= 0 && msgAt == foundAt + 1);

            Run(session, Enter);
            Assert.Equal("None found.", session.History.Last());
            Assert.NotNull(doc.FindEntity(insert.Handle));
        }

        [Fact]
        public void Row8_ExplodeWithExplmodeZero_ExplodesUniformPositiveAndFiltersMixed()
        {
            CadDocument doc = WithBlocks();
            DxfBlockReference uniform = AppendInsert(doc, "B_GEO", GeoPoint3.Origin, new GeoVector3(2, 2, 2));
            DxfBlockReference nonUniform = AppendInsert(doc, "B_GEO", new GeoPoint3(20, 0, 0), new GeoVector3(2, 3, 2));
            DxfBlockReference nonUniform2 = AppendInsert(
                doc,
                "B_GEO",
                new GeoPoint3(40, 0, 0),
                new GeoVector3(2, 3, 2)
            );
            CadCommandSession session = Start(doc, "EXPLMODE", "0");

            Run(session, "EXPLODE", new[] { uniform.Handle, nonUniform.Handle, nonUniform2.Handle }, Enter);

            Assert.Contains("2 were not uniformly and positively scaled.", session.History);
            Assert.DoesNotContain("None found.", session.History);
            Assert.Null(doc.FindEntity(uniform.Handle));
            Assert.NotNull(doc.FindEntity(nonUniform.Handle));
            Assert.NotNull(doc.FindEntity(nonUniform2.Handle));
        }

        // Row 17: EXPLODE messages and selection-time filtering for 280=0 blocks and MINSERT.
        [Fact]
        public void Row17_ExplodeOfNonExplodableBlock_KeepsInSelectionAndSaysCouldNotBeExplodedAfterEnter()
        {
            CadDocument doc = WithBlocks();
            DxfBlockReference noExp1 = AppendInsert(doc, "B_NOEXP", GeoPoint3.Origin, new GeoVector3(1, 1, 1));
            DxfBlockReference noExp2 = AppendInsert(doc, "B_NOEXP", new GeoPoint3(10, 0, 0), new GeoVector3(1, 1, 1));

            CadCommandSession s1 = Start(doc, "EXPLODE", new[] { noExp1.Handle });
            Assert.DoesNotContain("1 was not able to be exploded.", s1.History);
            Assert.DoesNotContain("1 could not be exploded.", s1.History);
            Run(s1, Enter);
            Assert.Equal("1 could not be exploded.", s1.History.Last());
            Assert.DoesNotContain("None found.", s1.History);
            Assert.NotNull(doc.FindEntity(noExp1.Handle));

            CadCommandSession s2 = Start(doc, "EXPLODE", new[] { noExp1.Handle, noExp2.Handle }, Enter);
            Assert.Equal("2 could not be exploded.", s2.History.Last());
            Assert.DoesNotContain("None found.", s2.History);
        }

        [Fact]
        public void Row17_ExplodeOfMInsert_FiltersDuringSelectionAndSaysNoneFoundOnEnter()
        {
            CadDocument doc = WithBlocks();
            CadCommandSession session = Start(doc, "MINSERT", "B_GEO", P(0, 0), "1", "1", "0", "2", "2", "10", "10");
            DxfMInsertBlock array = All<DxfBlockReference>(doc.ModelSpace).OfType<DxfMInsertBlock>().Single();

            Run(session, "EXPLODE", new[] { array.Handle });
            int foundAt = session.History.ToList().LastIndexOf("1 found");
            int minsertAt = session.History.ToList().LastIndexOf("1 was minserted.");
            Assert.True(foundAt >= 0 && minsertAt == foundAt + 1);

            Run(session, Enter);
            Assert.Equal("None found.", session.History.Last());
            Assert.NotNull(doc.FindEntity(array.Handle));
        }

        // Row 10: -INSERT *<block> with 280=0 and normal prompt flow.
        [Fact]
        public void Row10_InsertStarOfNonExplodableBlock_PromptsInsertAsBlockYesNo()
        {
            CadDocument doc = WithBlocks();
            CadCommandSession sNo = Start(doc, "-INSERT", "*B_NOEXP");

            Assert.Equal("Block cannot be exploded. Insert as block? [Yes/No] <N>:", sNo.PromptText);
            Run(sNo, "10,0");
            Assert.Equal("Yes or No, please.", sNo.History.Last());
            Assert.Equal("Block cannot be exploded. Insert as block? [Yes/No] <N>:", sNo.PromptText);
            Run(sNo, Enter);
            Assert.False(sNo.IsRunning);
            Assert.Empty(All<DxfBlockReference>(doc.ModelSpace));

            CadCommandSession sYes = Start(doc, "-INSERT", "*B_NOEXP", "Y");
            Assert.Contains(sYes.History, l => l.StartsWith("Units: Millimeters", StringComparison.Ordinal));
            Assert.Equal("Specify insertion point or [Basepoint/Scale/X/Y/Z/Rotate/Explode/REpeat]:", sYes.PromptText);
            Run(sYes, P(10, 20), "2", "3", "45");
            Assert.False(sYes.IsRunning);
            DxfBlockReference placed = Assert.Single(All<DxfBlockReference>(doc.ModelSpace));
            Assert.Equal("B_NOEXP", placed.Name);
            Near(new GeoPoint3(10, 20, 0), placed.Position);
            Near(
                new GeoPoint3(2, 3, 2),
                new GeoPoint3(placed.ScaleFactors.X, placed.ScaleFactors.Y, placed.ScaleFactors.Z),
                Tolerance.Default.EqualPoint
            );
        }

        [Fact]
        public void Row10_InsertStarOfExplodableBlock_OmitsUnitsAndKeywordsAndRequiresPositiveScale()
        {
            CadDocument doc = WithBlocks();
            CadCommandSession session = Start(doc, "-INSERT", "*B_GEO");

            Assert.DoesNotContain(session.History, l => l.StartsWith("Units:", StringComparison.Ordinal));
            Assert.Equal("Specify insertion point for block:", session.PromptText);

            Run(session, P(5, 5));
            Assert.Equal("Specify scale factor for XYZ axes:", session.PromptText);

            Run(session, "-2");
            Assert.Equal("Value must be positive and nonzero.", session.History.Last());
            Assert.Equal("Specify scale factor for XYZ axes:", session.PromptText);

            Run(session, "0");
            Assert.Equal("Value must be positive and nonzero.", session.History.Last());

            Run(session, Enter);
            Assert.Equal("Specify rotation angle <0>:", session.PromptText);
            Run(session, Enter);

            Assert.False(session.IsRunning);
            Assert.Empty(All<DxfBlockReference>(doc.ModelSpace));
            DxfLine line = Assert.Single(All<DxfLine>(doc.ModelSpace));
            Near(new GeoPoint3(5, 5, 0), line.StartPoint);
            Near(new GeoPoint3(15, 5, 0), line.EndPoint);

            // Next -INSERT offers <*B_GEO> as the default, and Enter explodes it again.
            Run(session, "-INSERT");
            Assert.Equal("Enter block name or [?] <*B_GEO>:", session.PromptText);
            Run(session, Enter);
            Assert.Equal("Specify insertion point for block:", session.PromptText);
            Run(session, P(25, 5), Enter, Enter);
            Assert.False(session.IsRunning);
            Assert.Equal(2, All<DxfLine>(doc.ModelSpace).Count);

            // Unit conversion still applies silently for *B_IN in mm drawing (1 inch -> 25.4 mm).
            CadCommandSession inchSession = Start(doc, "-INSERT", "*B_IN", P(0, 0), "1", "0");
            Assert.DoesNotContain(inchSession.History, l => l.StartsWith("Units:", StringComparison.Ordinal));
            DxfLine inchLine = All<DxfLine>(doc.ModelSpace).Last();
            Near(new GeoPoint3(25.4, 0, 0), inchLine.EndPoint, 1E-6);
        }

        // Row 7: XPLODE command (single, Globally, Individually, All, Color, LAyer, LType, LWeight, Inherit, Explode).
        [Fact]
        public void Row7_XPlodeSingleObject_SkipsGlobalPromptAndSupportsInherit()
        {
            CadDocument doc = WithBlocks();
            DxfBlockReference insert = AppendInsert(
                doc,
                "B_GEO",
                GeoPoint3.Origin,
                new GeoVector3(1, 1, 1),
                layer: "L2",
                color: DxfColor.FromColorIndex(DxfColorMethod.ByAci, 5),
                linetype: "Continuous",
                lineWeight: DxfLineWeight.LineWeight030
            );

            CadCommandSession session = Start(doc, "XPLODE");
            Assert.Contains("Select objects to XPlode.", session.History);
            Run(session, new[] { insert.Handle }, Enter);

            Assert.Contains("1 objects found.", session.History);
            Assert.Equal(
                "Enter an option [All/Color/LAyer/LType/LWeight/Inherit from parent block/Explode] <Explode>:",
                session.PromptText
            );

            Run(session, "I");
            Assert.False(session.IsRunning);
            Assert.Equal("Object exploded.", session.History.Last());
            Assert.Empty(All<DxfBlockReference>(doc.ModelSpace));

            DxfLine line = Assert.Single(All<DxfLine>(doc.ModelSpace));
            DxfCircle circle = Assert.Single(All<DxfCircle>(doc.ModelSpace));
            DxfDBText text = Assert.Single(All<DxfDBText>(doc.ModelSpace));

            // LINE was on layer 0 + BYBLOCK color -> inherits L2 + color 5; keeps ByBlock linetype/lineweight (AutoCAD 2021).
            Assert.Equal("L2", line.Layer);
            Assert.Equal(5, line.Color.ColorIndex);
            Assert.Equal("ByBlock", line.Linetype);
            Assert.Equal(DxfLineWeight.ByBlock, line.LineWeight);

            // CIRCLE was on layer L1 + BYLAYER -> keeps L1 + BYLAYER.
            Assert.Equal("L1", circle.Layer);
            Assert.True(circle.Color.IsByLayer);

            // TEXT was on layer 0 + explicit color 3 -> inherits L2, keeps color 3.
            Assert.Equal("L2", text.Layer);
            Assert.Equal(3, text.Color.ColorIndex);
        }

        [Fact]
        public void Row7_XPlodeGloballyAndIndividually_SupportsAllColorLayerLtypeLweightAndExplode()
        {
            CadDocument doc = WithBlocks();
            DxfBlockReference a = AppendInsert(doc, "B_GEO", GeoPoint3.Origin, new GeoVector3(1, 1, 1));
            DxfBlockReference b = AppendInsert(doc, "B_GEO", new GeoPoint3(20, 0, 0), new GeoVector3(1, 1, 1));

            // Globally -> All.
            CadCommandSession sGlobal = Start(doc, "XPLODE", new[] { a.Handle, b.Handle }, Enter);
            Assert.Contains("2 objects found.", sGlobal.History);
            Assert.Equal("XPlode Individually/<Globally>:", sGlobal.PromptText);

            Run(sGlobal, "G", "A");
            Assert.Equal("New Color [Truecolor/COlorbook] <BYLAYER>:", sGlobal.PromptText);
            Run(sGlobal, "badcolor");
            Assert.Equal("A color number or standard color name is required.", sGlobal.History.Last());
            Run(sGlobal, "6");

            Assert.Equal("Enter new linetype name for exploded objects <ByLayer> :", sGlobal.PromptText);
            Run(sGlobal, "NO_SUCH_LT");
            Assert.Equal("Invalid linetype name.", sGlobal.History.Last());
            Run(sGlobal, "Continuous");

            Assert.Equal("Enter new lineweight <ByLayer>:", sGlobal.PromptText);
            Run(sGlobal, "0.50");

            Assert.Equal("Enter new layer name for exploded objects <0>:", sGlobal.PromptText);
            Run(sGlobal, "NO_SUCH_LAYER");
            Assert.Equal("Invalid layer name.", sGlobal.History.Last());
            Run(sGlobal, "L2");

            Assert.False(sGlobal.IsRunning);
            Assert.Equal(
                "Objects exploded with color of magenta, linetype of Continuous, and layer L2.",
                sGlobal.History.Last()
            );
            Assert.Equal(2, All<DxfLine>(doc.ModelSpace).Count);
            Assert.All(All<DxfLine>(doc.ModelSpace), l =>
            {
                Assert.Equal("L2", l.Layer);
                Assert.Equal(6, l.Color.ColorIndex);
                Assert.Equal("Continuous", l.Linetype);
                Assert.Equal(DxfLineWeight.LineWeight050, l.LineWeight);
            });

            // Undo whole XPLODE in one step.
            Assert.Equal("XPLODE", doc.NextUndo.Name);
            Assert.True(doc.Undo());
            Assert.Equal(2, All<DxfBlockReference>(doc.ModelSpace).Count);

            // Individually -> first Color red, second LAyer L1.
            CadCommandSession sInd = Start(
                doc,
                "XPLODE",
                new[] { a.Handle, b.Handle },
                Enter,
                "I",
                "C",
                "red",
                "LA",
                "L1"
            );
            Assert.False(sInd.IsRunning);
            Assert.Contains("Object exploded with color of red.", sInd.History);
            Assert.Equal("Object exploded onto layer L1.", sInd.History.Last());

            List<DxfLine> lines = All<DxfLine>(doc.ModelSpace);
            Assert.Equal(2, lines.Count);
            Assert.Equal(1, lines[0].Color.ColorIndex);
            Assert.Equal("0", lines[0].Layer);
            Assert.Equal("L1", lines[1].Layer);
            Assert.True(lines[1].Color.IsByBlock);
        }

        [Fact]
        public void Row7_XPlodeEdgeCases_HandlesInvalidNoExpAndExplmodeZero()
        {
            CadDocument doc = WithBlocks();
            DxfLine rawLine = null;
            doc.ApplyEdit("add line", null, s =>
            {
                rawLine = new DxfLine(new GeoPoint3(0, 20, 0), new GeoPoint3(10, 20, 0));
                s.Append(s.Document.ModelSpace, rawLine);
            });

            // 1 invalid LINE -> "1 objects found. 1 invalid." and exit.
            CadCommandSession sInv = Start(doc, "XPLODE", new[] { rawLine.Handle }, Enter);
            Assert.False(sInv.IsRunning);
            Assert.Equal("1 objects found. 1 invalid.", sInv.History.Last());

            // 280=0 block -> accepted as 1 objects found, then "Cannot explode that block."
            DxfBlockReference noExp = AppendInsert(doc, "B_NOEXP", GeoPoint3.Origin, new GeoVector3(1, 1, 1));
            CadCommandSession sNoExp = Start(doc, "XPLODE", new[] { noExp.Handle }, Enter, Enter);
            Assert.False(sNoExp.IsRunning);
            Assert.Contains("1 objects found.", sNoExp.History);
            Assert.Equal("Cannot explode that block.", sNoExp.History.Last());
            Assert.NotNull(doc.FindEntity(noExp.Handle));

            // EXPLMODE=0 with non-uniform insert -> exact tail ("The object is not uniformly and positively scaled.",
            // "None found.") then loops "Select object:" until Enter; non-uniform pick repeats both lines,
            // and a uniform pick (F1a, AutoCAD 08-round2-f1-f6b:86-104) writes "None found." without exploding it.
            DxfBlockReference nonUni = AppendInsert(doc, "B_GEO", new GeoPoint3(10, 0, 0), new GeoVector3(2, 3, 2));
            DxfBlockReference uniform = AppendInsert(doc, "B_GEO", new GeoPoint3(40, 0, 0), new GeoVector3(1, 1, 1));
            CadCommandSession sMode0 = Start(doc, "EXPLMODE", "0", "XPLODE", new[] { nonUni.Handle }, Enter, "E");
            Assert.True(sMode0.IsRunning);
            Assert.Equal("Select object:", sMode0.PromptText);
            Assert.Equal(
                new[] { "The object is not uniformly and positively scaled.", "None found." },
                sMode0.History.Skip(sMode0.History.Count - 2).ToArray()
            );

            int beforeRepick = sMode0.History.Count;
            sMode0.FeedSelection(new[] { nonUni.Handle });
            Assert.True(sMode0.IsRunning);
            Assert.Equal("Select object:", sMode0.PromptText);
            Assert.Equal(
                new[] { "Select object:", "The object is not uniformly and positively scaled.", "None found." },
                sMode0.History.Skip(beforeRepick).ToArray()
            );

            int beforeUniformPick = sMode0.History.Count;
            sMode0.FeedSelection(new[] { uniform.Handle });
            Assert.True(sMode0.IsRunning);
            Assert.Equal("Select object:", sMode0.PromptText);
            Assert.Equal(new[] { "Select object:", "None found." }, sMode0.History.Skip(beforeUniformPick).ToArray());
            Assert.NotNull(doc.FindEntity(uniform.Handle));

            Run(sMode0, Enter);
            Assert.False(sMode0.IsRunning);
            Assert.NotNull(doc.FindEntity(nonUni.Handle));
            Assert.NotNull(doc.FindEntity(uniform.Handle));

            // Two non-uniform inserts Globally under EXPLMODE=0 prompt "Select object:" once per blocked insert (09-round3).
            // Known parked difference: AutoCAD 2021 also writes "Objects exploded." between the two loops; OpenCAD2D omits it.
            DxfBlockReference nonUni2 = AppendInsert(doc, "B_GEO", new GeoPoint3(70, 0, 0), new GeoVector3(2, 3, 2));
            CadCommandSession sTwo = Start(
                doc,
                "EXPLMODE",
                "0",
                "XPLODE",
                new[] { nonUni.Handle, nonUni2.Handle },
                Enter,
                "G",
                "E"
            );
            Assert.True(sTwo.IsRunning);
            Assert.Equal("Select object:", sTwo.PromptText);
            Assert.Equal(
                new[] { "The object is not uniformly and positively scaled.", "None found." },
                sTwo.History.Skip(sTwo.History.Count - 2).ToArray()
            );

            int beforeFirstEnter = sTwo.History.Count;
            Run(sTwo, Enter);
            Assert.True(sTwo.IsRunning);
            Assert.Equal("Select object:", sTwo.PromptText);
            string[] betweenLoops = sTwo.History.Skip(beforeFirstEnter).ToArray();
            Assert.Contains("The object is not uniformly and positively scaled.", betweenLoops);
            Assert.Equal("None found.", betweenLoops[betweenLoops.Length - 1]);

            Run(sTwo, Enter);
            Assert.False(sTwo.IsRunning);
            Assert.NotNull(doc.FindEntity(nonUni.Handle));
            Assert.NotNull(doc.FindEntity(nonUni2.Handle));
        }

        [Fact]
        public void Row10_LeaderBlockAfterInsertStar_StripsLeadingAsteriskAndPlacesBlock()
        {
            CadDocument doc = WithBlocks();
            CadCommandSession session = Start(doc, "-INSERT", "*B_GEO", P(5, 5), Enter, Enter);
            Assert.False(session.IsRunning);

            // -INSERT still defaults to <*B_GEO>, while LEADER's Block option strips '*' to <B_GEO> and places it.
            Run(session, "LEADER", P(0, 0), P(10, 10), Enter, Enter, "B");
            Assert.Equal("Enter block name or [?] <B_GEO>:", session.PromptText);

            Run(session, Enter, P(10, 10), Enter, Enter, Enter);
            Assert.False(session.IsRunning);
            DxfBlockReference placed = Assert.Single(All<DxfBlockReference>(doc.ModelSpace));
            Assert.Equal("B_GEO", placed.Name);
        }

        [Fact]
        public void Row7_XPlodeColorDirectRgbAndColorbook_AndLineweightEmptyDefault_MatchAutoCad2021()
        {
            CadDocument doc = WithBlocks();
            DxfBlockReference first = AppendInsert(doc, "B_GEO", GeoPoint3.Origin, new GeoVector3(1, 1, 1));

            // Direct "10,20,30" at New Color is refused; COlorbook asks "Enter Color Book name:" and reports
            // "Color book not found."; Truecolor "T" -> "Red,Green,Blue:" accepts "10,20,30".
            CadCommandSession sColor = Start(doc, "XPLODE", new[] { first.Handle }, Enter, "C");
            Assert.Equal("New Color [Truecolor/COlorbook] <BYLAYER>:", sColor.PromptText);

            Run(sColor, "10,20,30");
            Assert.Equal("A color number or standard color name is required.", sColor.History.Last());
            Assert.Equal("New Color [Truecolor/COlorbook] <BYLAYER>:", sColor.PromptText);

            Run(sColor, "CO");
            Assert.Equal("Enter Color Book name:", sColor.PromptText);
            Run(sColor, "NOSUCHBOOK");
            Assert.Equal("Color book not found.", sColor.History.Last());
            Assert.Equal("Enter Color Book name:", sColor.PromptText);
            Run(sColor, Enter);
            Assert.Equal("New Color [Truecolor/COlorbook] <BYLAYER>:", sColor.PromptText);

            Run(sColor, "T", "10,20,30");
            Assert.False(sColor.IsRunning);
            Assert.Equal("Object exploded with color of 10,20,30.", sColor.History.Last());
            DxfLine tcLine = Assert.Single(All<DxfLine>(doc.ModelSpace));
            Assert.True(tcLine.Color.IsByColor);
            Assert.Equal(10, tcLine.Color.Red);
            Assert.Equal(20, tcLine.Color.Green);
            Assert.Equal(30, tcLine.Color.Blue);

            // LWeight prompt: <ByBlock> for CELWEIGHT=-2, and <> for numeric CELWEIGHT=25 (Enter still applies 0.25).
            DxfBlockReference second = AppendInsert(doc, "B_GEO", new GeoPoint3(20, 0, 0), new GeoVector3(1, 1, 1));
            CadCommandSession sByBlock = Start(doc, "CELWEIGHT", "-2", "XPLODE", new[] { second.Handle }, Enter, "LW");
            Assert.Equal("Enter new lineweight <ByBlock>:", sByBlock.PromptText);
            Run(sByBlock, Enter);
            Assert.False(sByBlock.IsRunning);

            DxfBlockReference third = AppendInsert(doc, "B_GEO", new GeoPoint3(40, 0, 0), new GeoVector3(1, 1, 1));
            CadCommandSession sNum = Start(doc, "CELWEIGHT", "25", "XPLODE", new[] { third.Handle }, Enter, "LW");
            Assert.Equal("Enter new lineweight <>:", sNum.PromptText);
            Run(sNum, Enter);
            Assert.False(sNum.IsRunning);
            Assert.Equal("Object exploded with lineweight of 0.25.", sNum.History.Last());
            Assert.Equal(DxfLineWeight.LineWeight025, All<DxfLine>(doc.ModelSpace).Last().LineWeight);
        }
    }
}

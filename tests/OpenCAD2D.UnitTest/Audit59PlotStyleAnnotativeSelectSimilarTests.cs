using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Audit59 rows H7a, H7b, L2 and H6 against AutoCAD 2021's accoreconsole:
    /// Annotative Yes/No in CHPROP and CHANGE Properties, Plot Style ByBlock (group 380 = 1 without 390) across CHPROP,
    /// Properties and MATCHPROP, the AutoCAD PLotstyle prompt/listing/refusal wording, and SELECTSIMILAR bits 32 (plot
    /// style on STB drawings) and 64 (MLINE style name).
    /// </summary>
    public class Audit59PlotStyleAnnotativeSelectSimilarTests
    {
        private static CadDocument NamedPlotStyleDrawing(out DxfLine first, out DxfLine second, out DxfLine third)
        {
            var db = new DxfDatabase("AC1027");
            db.SetHeader("$PSTYLEMODE", new DxfTypedValue(290, "0"));
            first = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0));
            second = new DxfLine(new GeoPoint3(0, 10, 0), new GeoPoint3(10, 10, 0));
            third = new DxfLine(new GeoPoint3(0, 20, 0), new GeoPoint3(10, 20, 0));
            db.ModelSpace.AppendEntity(first);
            db.ModelSpace.AppendEntity(second);
            db.ModelSpace.AppendEntity(third);
            return CadDocument.From(db, "stb.dxf");
        }

        private static string CommonGroup(CadDocument document, string handle, int code)
        {
            string text = document.Database.ToText();
            int start = text.IndexOf("\n  5\n" + handle + "\n", StringComparison.Ordinal);

            if (start < 0)
            {
                return null;
            }

            int end = text.IndexOf("100\nAcDbLine\n", start, StringComparison.Ordinal);
            string common = text.Substring(start, end - start);
            string marker = code + "\n";
            int at = common.IndexOf(marker, StringComparison.Ordinal);
            return at < 0 ? null : common.Substring(at + marker.Length).Split('\n')[0].Trim();
        }

        private static void AssertAcadAnnotativeFlag(DxfEntity entity, string expectedFlag)
        {
            IReadOnlyList<DxfTypedValue> xdata = entity.GetXDataForApplication("AcadAnnotative");
            Assert.NotNull(xdata);
            Assert.Equal(6, xdata.Count);
            Assert.Equal(1001, xdata[0].TypeCode);
            Assert.Equal("AcadAnnotative", xdata[0].Value);
            Assert.Equal(1000, xdata[1].TypeCode);
            Assert.Equal("AnnotativeData", xdata[1].Value);
            Assert.Equal(1002, xdata[2].TypeCode);
            Assert.Equal("{", xdata[2].Value);
            Assert.Equal(1070, xdata[3].TypeCode);
            Assert.Equal("1", xdata[3].Value.Trim());
            Assert.Equal(1070, xdata[4].TypeCode);
            Assert.Equal(expectedFlag, xdata[4].Value.Trim());
            Assert.Equal(1002, xdata[5].TypeCode);
            Assert.Equal("}", xdata[5].Value);
        }

        private static double? DStyleDimscaleOverride(DxfDimension dimension)
        {
            IReadOnlyList<DxfTypedValue> acad = dimension.GetXDataForApplication("ACAD");

            if (acad == null)
            {
                return null;
            }

            bool inDstyle = false;

            for (int i = 0; i < acad.Count; i++)
            {
                if (acad[i].TypeCode == 1000 && acad[i].Value == "DSTYLE")
                {
                    inDstyle = true;
                }
                else if (inDstyle && acad[i].TypeCode == 1002 && acad[i].Value == "}")
                {
                    inDstyle = false;
                }
                else if (
                    inDstyle
                    && acad[i].TypeCode == 1070
                    && acad[i].Value.Trim() == "40"
                    && i + 1 < acad.Count
                    && acad[i + 1].TypeCode == 1040
                    && double.TryParse(
                        acad[i + 1].Value,
                        System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture,
                        out double value
                    )
                )
                {
                    return value;
                }
            }

            return null;
        }

        [Fact]
        public void H7a_ChPropAndChange_AnnotativeYesNo_SetsAndClearsAllowedKinds()
        {
            CadDocument document = Blank();
            DxfDatabase db = document.Database;
            var text = new DxfDBText
            {
                Position = new GeoPoint3(0, 10, 0),
                Height = 2.5,
                TextString = "HELLO",
            };
            var mtext = new DxfMText
            {
                Location = new GeoPoint3(0, 20, 0),
                TextHeight = 2.5,
                Contents = "MT",
            };
            var attdef = new DxfAttributeDefinition
            {
                Position = new GeoPoint3(0, 30, 0),
                Height = 2.5,
                Tag = "TAG1",
                Prompt = "Prompt1",
                TextString = "Val1",
            };
            var hatch = new DxfHatch();
            hatch.SetHatchPattern(DxfHatchPatternType.PreDefined, "SOLID");
            hatch.AppendLoop(
                DxfHatchLoopTypes.Default,
                new[] { new GeoPoint2(0, 60), new GeoPoint2(10, 60), new GeoPoint2(10, 70), new GeoPoint2(0, 70) },
                new double[4]
            );
            db.ModelSpace.AppendEntity(text);
            db.ModelSpace.AppendEntity(mtext);
            db.ModelSpace.AppendEntity(attdef);
            db.ModelSpace.AppendEntity(hatch);

            CadCommandSession session = Session(document);
            Run(session, "DIMLINEAR", P(0, 80), P(10, 80), P(5, 85));
            DxfDimension dim = All<DxfDimension>(document.ModelSpace).Single();
            Run(session, "MLEADER", P(0, 95), P(10, 100), "ML");
            DxfMLeader mleader = All<DxfMLeader>(document.ModelSpace).Single();

            DxfEntity[] xdataKinds = { text, mtext, attdef, hatch, dim };
            string[] allHandles = xdataKinds.Select(e => e.Handle).Append(mleader.Handle).ToArray();

            Run(session, "CHPROP", allHandles, Enter, "A");
            Assert.Equal("Make Annotative? [Yes/No] <No>:", session.PromptText);
            Run(session, "Y", Enter);

            foreach (DxfEntity entity in xdataKinds)
            {
                DxfEntity live = document.FindEntity(entity.Handle);
                Assert.Equal(DxfAnnotativeStates.True, live.Annotative);
                AssertAcadAnnotativeFlag(live, "1");
            }

            // Known GeometryHelper difference: AutoCAD 2021 leaves MULTILEADER group 293 = 0 and tracks annotative state
            // in its extension-dictionary context, whereas GeometryHelper's MakeEntityAnnotative sets group 293 = 1
            // (EnableAnnotationScale) alongside the scale context.
            DxfMLeader liveMLeader = Entity<DxfMLeader>(document, mleader.Handle);
            Assert.Equal(DxfAnnotativeStates.True, liveMLeader.Annotative);
            Assert.True(liveMLeader.EnableAnnotationScale);

            Run(session, "CHANGE", allHandles, Enter, "P", "A");
            Assert.Equal("Make Annotative? [Yes/No] <Yes>:", session.PromptText);
            Run(session, "N", Enter);

            foreach (DxfEntity entity in xdataKinds)
            {
                DxfEntity live = document.FindEntity(entity.Handle);
                Assert.Equal(DxfAnnotativeStates.False, live.Annotative);
                AssertAcadAnnotativeFlag(live, "0");
            }

            double? dimscaleOff = DStyleDimscaleOverride(Entity<DxfDimension>(document, dim.Handle));
            Assert.NotNull(dimscaleOff);
            Assert.Equal(1.0, dimscaleOff.Value, 9);

            DxfMLeader offMLeader = Entity<DxfMLeader>(document, mleader.Handle);
            Assert.Equal(DxfAnnotativeStates.False, offMLeader.Annotative);
            Assert.False(offMLeader.EnableAnnotationScale);
            Assert.Null(offMLeader.GetXDataForApplication("AcadAnnotative"));

            Assert.True(document.Undo());
            Assert.Equal(DxfAnnotativeStates.True, document.FindEntity(text.Handle).Annotative);
        }

        [Fact]
        public void M1_ALeaderIsMadeAnnotative_AndAToleranceIsReadOnlyAndRefused()
        {
            CadDocument document = Blank();
            DxfDatabase db = document.Database;
            var text = new DxfDBText
            {
                Position = new GeoPoint3(0, 10, 0),
                Height = 2.5,
                TextString = "HELLO",
            };
            var leader = new DxfLeader();
            leader.AppendVertex(new GeoPoint3(0, 40, 0));
            leader.AppendVertex(new GeoPoint3(10, 45, 0));
            var tolerance = new DxfTolerance { Location = new GeoPoint3(0, 60, 0), Text = "%%v0.1" };
            db.ModelSpace.AppendEntity(text);
            db.ModelSpace.AppendEntity(leader);
            db.ModelSpace.AppendEntity(tolerance);

            // Properties offers Annotative for a LEADER, as AutoCAD 2021 does, and keeps it read-only for TOLERANCE.
            CadPropertyRow Annotative(string handle) =>
                CadProperties
                    .Describe(document, null, new[] { handle })
                    .Groups.SelectMany(g => g.Rows)
                    .Single(r => r.Label == "Annotative");

            Assert.False(Annotative(leader.Handle).IsReadOnly);
            Assert.True(Annotative(tolerance.Handle).IsReadOnly);
            Assert.False(CadPropertyEditor.Set(document, new[] { tolerance.Handle }, "Annotative", "Yes").Succeeded);

            CadCommandSession session = Session(document);
            int beforeLeader = session.History.Count;
            Run(session, "CHPROP", new[] { leader.Handle }, Enter, "A", "Y", Enter);
            Assert.DoesNotContain(
                "Annotative LEADER/TOLERANCE are not supported yet.",
                session.History.Skip(beforeLeader)
            );
            Assert.Equal(DxfAnnotativeStates.True, document.FindEntity(leader.Handle).Annotative);
            Assert.NotNull(document.FindEntity(leader.Handle).GetXDataForApplication("AcadAnnotative"));

            int beforeTol = session.History.Count;
            Run(session, "CHANGE", new[] { tolerance.Handle }, Enter, "P", "A", "Y", Enter);
            Assert.Contains("Annotative LEADER/TOLERANCE are not supported yet.", session.History.Skip(beforeTol));
            Assert.Equal(DxfAnnotativeStates.False, document.FindEntity(tolerance.Handle).Annotative);
            Assert.Null(document.FindEntity(tolerance.Handle).GetXDataForApplication("AcadAnnotative"));

            // Mixed TEXT + TOLERANCE converts TEXT, leaves TOLERANCE untouched, and prints the refusal once.
            int beforeMixed = session.History.Count;
            Run(session, "CHPROP", new[] { text.Handle, tolerance.Handle }, Enter, "A", "Y", Enter);
            Assert.Equal(DxfAnnotativeStates.True, document.FindEntity(text.Handle).Annotative);
            Assert.Equal(DxfAnnotativeStates.False, document.FindEntity(tolerance.Handle).Annotative);
            Assert.Equal(
                1,
                session.History.Skip(beforeMixed).Count(h => h == "Annotative LEADER/TOLERANCE are not supported yet.")
            );
        }

        [Fact]
        public void H7a_ChPropAnnotative_OnLineAndBlockRefs_MatchesAutoCad2021()
        {
            CadDocument document = Blank();
            DxfDatabase db = document.Database;
            var line = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0));
            var text = new DxfDBText
            {
                Position = new GeoPoint3(0, 10, 0),
                Height = 2.5,
                TextString = "NOTE",
            };
            var plainBlock = new DxfBlockTableRecord { Name = "B_PLAIN" };
            db.BlockTable.Add(plainBlock);
            plainBlock.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(5, 0, 0)));
            var annoBlock = new DxfBlockTableRecord { Name = "B_ANNO" };
            db.BlockTable.Add(annoBlock);
            annoBlock.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(5, 0, 0)));
            annoBlock.Annotative = DxfAnnotativeStates.True;

            var plainInsert = new DxfBlockReference(new GeoPoint3(0, 20, 0), plainBlock);
            var annoInsert = new DxfBlockReference(new GeoPoint3(0, 30, 0), annoBlock);
            db.ModelSpace.AppendEntity(line);
            db.ModelSpace.AppendEntity(text);
            db.ModelSpace.AppendEntity(plainInsert);
            db.ModelSpace.AppendEntity(annoInsert);

            CadCommandSession session = Session(document);
            int beforeHistory = session.History.Count;
            Run(session, "CHPROP", new[] { line.Handle }, Enter, "A", "Y", Enter);

            Assert.Equal(DxfAnnotativeStates.NotApplicable, document.FindEntity(line.Handle).Annotative);
            Assert.Null(document.FindEntity(line.Handle).GetXDataForApplication("AcadAnnotative"));
            Assert.DoesNotContain(session.History.Skip(beforeHistory), h =>
                h.IndexOf("not changed", StringComparison.OrdinalIgnoreCase) >= 0
            );

            // An INSERT of an annotative block offers <Yes>; one of a non-annotative block offers <No> and stays non-annotative.
            Run(session, "CHPROP", new[] { annoInsert.Handle }, Enter, "A");
            Assert.Equal("Make Annotative? [Yes/No] <Yes>:", session.PromptText);
            Run(session, "N", Enter);
            Assert.Equal(DxfAnnotativeStates.True, document.FindEntity(annoInsert.Handle).Annotative);

            Run(session, "CHPROP", new[] { plainInsert.Handle }, Enter, "A");
            Assert.Equal("Make Annotative? [Yes/No] <No>:", session.PromptText);
            Run(session, "Y", Enter);
            Assert.Equal(DxfAnnotativeStates.False, document.FindEntity(plainInsert.Handle).Annotative);

            // Mixed LINE + TEXT makes the TEXT annotative while leaving the LINE unchanged.
            Run(session, "CHPROP", new[] { line.Handle, text.Handle }, Enter, "A", "Y", Enter);
            Assert.Equal(DxfAnnotativeStates.True, document.FindEntity(text.Handle).Annotative);
            Assert.Null(document.FindEntity(line.Handle).GetXDataForApplication("AcadAnnotative"));
        }

        [Fact]
        public void L2_ChPropPlotStyle_UsesAutoCadPromptListingAndUnknownMessage()
        {
            CadDocument document = NamedPlotStyleDrawing(out DxfLine first, out _, out _);
            CadCommandSession session = Session(document);

            Run(session, "CHPROP", new[] { first.Handle }, Enter, "PL");
            Assert.Equal("Enter Plot Style or [?] <ByLayer>:", session.PromptText);

            int beforeList = session.History.Count;
            Run(session, "?");
            string[] listed = session.History.Skip(beforeList).ToArray();
            int headerAt = Array.IndexOf(listed, "Plot Styles:");
            Assert.True(headerAt >= 0, "Expected 'Plot Styles:' header in ? output.");
            Assert.Equal("-----------------", listed[headerAt + 1]);
            Assert.Equal("ByLayer", listed[headerAt + 2]);
            Assert.Equal("ByBlock", listed[headerAt + 3]);
            Assert.Equal("Normal", listed[headerAt + 4]);
            Assert.Equal("Enter Plot Style or [?] <ByLayer>:", session.PromptText);

            Run(session, "NOSUCHPS");
            Assert.Contains("Unknown plot style.", session.History);
            Assert.Equal("Enter Plot Style or [?] <ByLayer>:", session.PromptText);
            Run(session, Enter, Enter);
        }

        [Fact]
        public void H7b_PlotStyleByBlock_WritesGroup380Without390_InChPropPropertiesAndMatchProp()
        {
            CadDocument document = NamedPlotStyleDrawing(out DxfLine first, out DxfLine second, out DxfLine third);
            string normalHandle = document.Database.PlotStyleNameDictionary.GetAt("Normal").Handle;
            CadCommandSession session = Session(document);

            // CHPROP accepts ByBlock (case-insensitive), writes group 380 = 1 without 390, and offers <ByBlock>.
            Run(session, "CHPROP", new[] { first.Handle }, Enter, "PL", "byblock", "PL");
            Assert.Equal("1", CommonGroup(document, first.Handle, 380));
            Assert.Null(CommonGroup(document, first.Handle, 390));
            Assert.Equal("Enter Plot Style or [?] <ByBlock>:", session.PromptText);
            Run(session, Enter, Enter);

            // CadProperties reads ByBlock and offers it in Choices; CadPropertyEditor writes ByBlock and Normal.
            CadPropertyRow row = CadProperties
                .Describe(document, null, new[] { first.Handle })
                .Groups.Single(g => g.Title == "General")
                .Rows.Single(r => r.Label == "Plot style");
            Assert.Equal("ByBlock", row.Value);
            Assert.Contains("ByBlock", row.Choices);

            Assert.True(CadPropertyEditor.Set(document, new[] { second.Handle }, "Plot style", "Normal").Succeeded);
            Assert.Null(CommonGroup(document, second.Handle, 380));
            Assert.Equal(normalHandle, CommonGroup(document, second.Handle, 390));
            Assert.Equal(
                "Normal",
                CadProperties.EntityPlotStyleText(document.Database, document.FindEntity(second.Handle))
            );

            Assert.True(CadPropertyEditor.Set(document, new[] { second.Handle }, "Plot style", "ByBlock").Succeeded);
            Assert.Equal("1", CommonGroup(document, second.Handle, 380));
            Assert.Null(CommonGroup(document, second.Handle, 390));

            // MATCHPROP copies ByBlock (380=1, no 390), Normal (no 380, 390=<handle>, matching AutoCAD 2021 entget),
            // and ByLayer (clears 380/390).
            Run(session, "CHPROP", new[] { second.Handle }, Enter, "PL", "Normal", Enter);
            Run(session, "MATCHPROP", new[] { first.Handle }, new[] { third.Handle }, Enter);
            Assert.Equal("1", CommonGroup(document, third.Handle, 380));
            Assert.Null(CommonGroup(document, third.Handle, 390));

            Run(session, "MATCHPROP", new[] { second.Handle }, new[] { third.Handle }, Enter);
            Assert.Null(CommonGroup(document, third.Handle, 380));
            Assert.Equal(normalHandle, CommonGroup(document, third.Handle, 390));

            Run(session, "CHPROP", new[] { first.Handle }, Enter, "PL", "ByLayer", Enter);
            Assert.Null(CommonGroup(document, first.Handle, 380));
            Assert.Null(CommonGroup(document, first.Handle, 390));

            Run(session, "MATCHPROP", new[] { first.Handle }, new[] { third.Handle }, Enter);
            Assert.Null(CommonGroup(document, third.Handle, 380));
            Assert.Null(CommonGroup(document, third.Handle, 390));
        }

        [Fact]
        public void H6_SelectSimilar_Bit32ComparesPlotStyleOnStb()
        {
            CadDocument stb = NamedPlotStyleDrawing(
                out DxfLine byBlock1,
                out DxfLine normalLine,
                out DxfLine byLayerLine
            );
            var byBlock2 = new DxfLine(new GeoPoint3(0, 30, 0), new GeoPoint3(10, 30, 0));
            stb.Database.ModelSpace.AppendEntity(byBlock2);
            CadCommandSession stbSession = Session(stb);

            Run(stbSession, "CHPROP", new[] { byBlock1.Handle, byBlock2.Handle }, Enter, "PL", "ByBlock", Enter);
            Run(stbSession, "CHPROP", new[] { normalLine.Handle }, Enter, "PL", "Normal", Enter);
            Run(stbSession, "SELECTSIMILARMODE", "32");

            Run(stbSession, "SELECTSIMILAR", new[] { byBlock1.Handle }, Enter);
            Assert.Equal(
                new[] { byBlock1.Handle, byBlock2.Handle }.OrderBy(h => h).ToArray(),
                stb.Selection.Handles.OrderBy(h => h).ToArray()
            );

            stb.Selection.Clear();
            Run(stbSession, "SELECTSIMILAR", new[] { normalLine.Handle }, Enter);
            Assert.Equal(new[] { normalLine.Handle }, stb.Selection.Handles.ToArray());

            stb.Selection.Clear();
            Run(stbSession, "SELECTSIMILAR", new[] { byLayerLine.Handle }, Enter);
            Assert.Equal(new[] { byLayerLine.Handle }, stb.Selection.Handles.ToArray());
        }

        [Fact]
        public void H6_SelectSimilar_Bit64ComparesMlineStyleName()
        {
            CadDocument doc = Blank();
            DxfDatabase db = doc.Database;
            db.AddMlineStyle("Standard", new DxfMlineStyleSettings());
            db.AddMlineStyle("WALL2", new DxfMlineStyleSettings());

            CadCommandSession session = Session(doc);
            Run(session, "CMLSTYLE", "Standard", "MLINE", P(0, 0), P(10, 0), Enter);
            Run(session, "MLINE", P(0, 10), P(10, 10), Enter);
            Run(session, "CMLSTYLE", "WALL2", "MLINE", P(0, 20), P(10, 20), Enter);

            DxfUnknownEntity[] mlines = doc
                .ModelSpace.Block.OfType<DxfUnknownEntity>()
                .Where(u => u.DxfName == "MLINE")
                .ToArray();
            Assert.Equal(3, mlines.Length);
            DxfUnknownEntity mlStd1 = mlines[0];
            DxfUnknownEntity mlStd2 = mlines[1];
            DxfUnknownEntity mlWall = mlines[2];

            Run(session, "SELECTSIMILARMODE", "64", "SELECTSIMILAR", new[] { mlStd1.Handle }, Enter);
            Assert.Equal(
                new[] { mlStd1.Handle, mlStd2.Handle }.OrderBy(h => h).ToArray(),
                doc.Selection.Handles.OrderBy(h => h).ToArray()
            );

            doc.Selection.Clear();
            Run(session, "SELECTSIMILAR", new[] { mlWall.Handle }, Enter);
            Assert.Equal(new[] { mlWall.Handle }, doc.Selection.Handles.ToArray());
        }
    }
}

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
    /// The words of an annotative MULTILEADER changed by a row of Properties or by FIND. AutoCAD 2021 keeps the words of each
    /// scale in that scale's own context, and draws from it their text style and direction, their colour from the entity's
    /// Text color (probed in its console, ml1 w1 and w2). Its palette writes Text color, Text style and Defined width at every
    /// scale and Rotation to the scale shown (setpropertyvalue, ml1 rev r3 and r4). So does OpenCAD2D, FIND's Replace and the
    /// width grip included.
    /// </summary>
    public class MLeaderEachScaleRowsTests
    {
        private const string Green = "-1023410173";

        /// <summary>An annotative multileader shown at 1:50, the scale it is made at, and at 1:100, with 1:50 current.</summary>
        private static CadDocument TwoScales(out DxfMLeader mleader)
        {
            CadDocument document = BlankWithMLeaderStyle();
            document.Database.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = "S2", FileName = "romans.shx" });
            DxfObjectContextCollection scales = document.Database.ObjectContextManager.GetContextCollection(
                "ACDB_ANNOTATIONSCALES"
            );

            foreach (double d in new[] { 1.0, 50.0, 100.0 })
            {
                scales.AddContext(
                    new DxfAnnotationScale
                    {
                        Name = "1:" + d.ToString("0"),
                        PaperUnits = 1,
                        DrawingUnits = d,
                    }
                );
            }

            CadMLeaderStyleEditor.Find(document.Database, CadMLeaderStyleEditor.Current(document.Database)).Annotative =
                DxfAnnotativeStates.True;
            document.Database.Cannoscale = "1:50";
            Run(Session(document), "MLEADER", P(0, 0), P(30, 20), "Hello");
            mleader = Assert.Single(All<DxfMLeader>(document.ModelSpace));
            Run(Session(document), "-OBJECTSCALE", new[] { mleader.Handle }, Enter, "A", "1:100", Enter);
            return document;
        }

        /// <summary>A group of the words the context object of a scale holds, as the drawing is written.</summary>
        private static string Kept(CadDocument document, DxfMLeader mleader, string scale, int code)
        {
            // The context object of a scale opens with that scale as its overall scale (40): 100 of 1:100.
            string factor = scale.Substring(2);
            string[] lines = document.Database.ToText().Replace("\r\n", "\n").Split('\n');
            var groups = new List<KeyValuePair<int, string>>();

            for (int i = 0; i + 1 < lines.Length; i += 2)
            {
                int key = int.Parse(lines[i].Trim(), CultureInfo.InvariantCulture);
                string value = lines[i + 1].Trim();

                if (key == 0)
                {
                    if (groups.Any(g => g.Key == 304) && groups.First(g => g.Key == 40).Value == factor)
                    {
                        break;
                    }

                    groups.Clear();
                    groups.Add(new KeyValuePair<int, string>(key, value));
                }
                else if (
                    groups.Count > 0
                    && groups[0].Value.StartsWith("ACDB_MLEADEROBJECTCONTEXT", StringComparison.Ordinal)
                )
                {
                    groups.Add(new KeyValuePair<int, string>(key, value));
                }
            }

            int words = groups.FindIndex(g => g.Key == 304);
            return groups.Skip(words).First(g => g.Key == code).Value;
        }

        private static double Number(string value) => double.Parse(value, CultureInfo.InvariantCulture);

        private static string Row(CadDocument document, DxfMLeader mleader, string label) =>
            CadProperties.RowValue(document, mleader, label);

        private static void Set(CadDocument document, DxfMLeader mleader, string label, string value)
        {
            CadEditResult result = CadPropertyEditor.Set(document, new[] { mleader.Handle }, label, value);
            Assert.True(result.Succeeded, result.Message);
        }

        [Fact]
        public void TextColor_IsWrittenAtEveryScale_InOneUndoStep()
        {
            CadDocument document = TwoScales(out DxfMLeader mleader);
            string before = Kept(document, mleader, "1:100", 90);

            Set(document, mleader, "Text color", "3");

            Assert.Equal(3, mleader.MText.ColorIndex);
            Assert.Equal(Green, Kept(document, mleader, "1:100", 90));
            Assert.True(document.Undo());
            mleader = Entity<DxfMLeader>(document, mleader.Handle);
            Assert.Equal(before, Kept(document, mleader, "1:100", 90));
            Assert.True(mleader.TextColor.IsByBlock);
        }

        [Fact]
        public void TextStyle_IsWrittenAtEveryScale_InOneUndoStep()
        {
            CadDocument document = TwoScales(out DxfMLeader mleader);
            string standard = document.Database.TextStyleTable["Standard"].Handle;
            string s2 = document.Database.TextStyleTable["S2"].Handle;

            Set(document, mleader, "Text style", "S2");

            Assert.Equal("S2", mleader.MText.TextStyleName);
            Assert.Equal(s2, Kept(document, mleader, "1:100", 340));
            Assert.True(mleader.TextColor.IsByBlock);
            Assert.True(document.Undo());
            mleader = Entity<DxfMLeader>(document, mleader.Handle);
            Assert.Equal(standard, Kept(document, mleader, "1:100", 340));
        }

        [Theory]
        [InlineData("1:50")]
        [InlineData("1:100")]
        public void Rotation_IsWrittenToTheScaleShownAlone_AndReadFromIt(string shown)
        {
            CadDocument document = TwoScales(out DxfMLeader mleader);
            document.Database.Cannoscale = shown;

            Set(document, mleader, "Rotation", "30");

            bool record = shown == "1:50";
            Assert.Equal("30", Row(document, mleader, "Rotation"));
            Assert.Equal(record ? Math.PI / 6.0 : 0.0, mleader.MText.Rotation, 6);
            Assert.Equal(record ? 1.0 : Math.Cos(Math.PI / 6.0), Number(Kept(document, mleader, "1:100", 13)), 6);
            document.Database.Cannoscale = record ? "1:100" : "1:50";
            Assert.Equal("0", Row(document, mleader, "Rotation"));
            document.Database.Cannoscale = shown;
            Assert.True(document.Undo());
            mleader = Entity<DxfMLeader>(document, mleader.Handle);
            Assert.Equal("0", Row(document, mleader, "Rotation"));
        }

        [Theory]
        [InlineData("1:50")]
        [InlineData("1:100")]
        public void DefinedWidth_IsWrittenAtEveryScale_InOneUndoStep(string shown)
        {
            CadDocument document = TwoScales(out DxfMLeader mleader);
            document.Database.Cannoscale = shown;

            Set(document, mleader, "Defined width", "900");

            Assert.Equal(900.0, Number(Row(document, mleader, "Defined width")), 6);
            Assert.Equal(900.0, mleader.MText.Width, 6);
            Assert.Equal(900.0, Number(Kept(document, mleader, "1:100", 43)), 6);
            Assert.True(mleader.TextColor.IsByBlock);
            Assert.True(document.Undo());
            mleader = Entity<DxfMLeader>(document, mleader.Handle);
            Assert.Equal(0.0, mleader.MText.Width, 6);
            Assert.Equal(0.0, Number(Kept(document, mleader, "1:100", 43)), 6);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void TheWidthGrip_WritesEveryScale_AndLeavesTheTextColorByBlock(bool withAnotherGrip)
        {
            CadDocument document = TwoScales(out DxfMLeader mleader);
            Set(document, mleader, "Defined width", "40");
            IReadOnlyList<CadGrip> grips = CadGrips.Of(mleader);
            CadGrip width = grips.Single(g => g.Kind == CadGripKind.MLeaderTextWidth);

            CadEditResult result = withAnotherGrip
                ? CadGrips.DragMany(
                    document,
                    mleader.Handle,
                    new[] { width.Index, grips[0].Index },
                    new GeoVector2(10, 0)
                )
                : CadGrips.Drag(document, mleader.Handle, width.Index, P(width.Point.X + 10, width.Point.Y));

            Assert.True(result.Succeeded, result.Message);
            mleader = Entity<DxfMLeader>(document, mleader.Handle);
            Assert.True(mleader.MText.Width > 0.0);
            Assert.Equal(mleader.MText.Width, Number(Kept(document, mleader, "1:100", 43)), 6);
            Assert.True(mleader.TextColor.IsByBlock);
        }

        [Fact]
        public void QuickSelect_ReadsRotationFromTheScaleShown()
        {
            CadDocument document = TwoScales(out DxfMLeader mleader);
            document.Database.Cannoscale = "1:100";
            Set(document, mleader, "Rotation", "30");

            var quick = new CadQuickSelect(document);
            string kind = CadProperties.KindOf(mleader);

            Assert.Equal(
                new[] { mleader.Handle },
                quick.Match(kind, "Rotation", CadQuickSelectOperator.EqualTo, "30", true, Tolerance.Default)
            );
        }

        [Fact]
        public void FindsReplace_WritesTheWordsOfEveryScale_AsTheEditorDoes_InOneUndoStep()
        {
            CadDocument document = TwoScales(out DxfMLeader mleader);
            var options = new CadFindOptions();
            IReadOnlyList<CadFindResult> found = CadFind.Find(document, "Hello", options, CadFindScope.EntireDrawing);

            CadEditResult result = CadFind.ReplaceAll(document, found, "Hello", "A longer line", options);

            Assert.True(result.Succeeded, result.Message);
            Assert.Equal("A longer line", mleader.MText.Contents);
            Assert.Equal("A longer line", Kept(document, mleader, "1:100", 304));
            Assert.True(mleader.TextColor.IsByBlock);

            // The words, their box and the landing of each scale are those MLEADERCONTENTEDIT leaves.
            CadDocument edited = TwoScales(out DxfMLeader same);
            Run(Session(edited), "MLEADERCONTENTEDIT", new[] { same.Handle }, "A longer line", Enter);
            Assert.Equal(edited.Database.ToText(), document.Database.ToText());

            Assert.True(document.Undo());
            mleader = Entity<DxfMLeader>(document, mleader.Handle);
            Assert.Equal("Hello", mleader.MText.Contents);
            Assert.Equal("Hello", Kept(document, mleader, "1:100", 304));
        }

        [Fact]
        public void FindsReplace_LeavesTheTextColorByBlock()
        {
            CadDocument document = BlankWithMLeaderStyle();
            Run(Session(document), "MLEADER", P(0, 0), P(30, 20), "Hello");
            DxfMLeader mleader = Assert.Single(All<DxfMLeader>(document.ModelSpace));
            Assert.True(mleader.TextColor.IsByBlock);
            var options = new CadFindOptions();
            IReadOnlyList<CadFindResult> found = CadFind.Find(document, "Hello", options, CadFindScope.EntireDrawing);

            Assert.True(CadFind.ReplaceAll(document, found, "Hello", "Bye", options).Succeeded);

            Assert.Equal("Bye", mleader.MText.Contents);
            Assert.True(mleader.TextColor.IsByBlock);
        }
    }
}

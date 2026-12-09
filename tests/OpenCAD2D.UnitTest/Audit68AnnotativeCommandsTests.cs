using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Audit68 rows 4, 5, 10 and 11 against AutoCAD 2021's accoreconsole:
    /// turning Annotative off on a dimension (DIMSCALE 1/scale and active scale picture),
    /// ANNORESET and ANNOUPDATE, -OBJECTSCALE / AIOBJECTSCALEADD / AIOBJECTSCALEREMOVE parity,
    /// and CHPROP / CHANGE Annotative accepting the default on Enter.
    /// </summary>
    public class Audit68AnnotativeCommandsTests
    {
        private static CadDocument MetricScaled(string cannoscale = "1:50")
        {
            DxfDatabase db = CadTemplate.CreateMetric();
            db.Cannoscale = cannoscale;
            return CadDocument.From(db, "an68b.dxf");
        }

        private static DxfAnnotationScale Scale(CadDocument document, string name) =>
            (DxfAnnotationScale)
                document.Database.ObjectContextManager.GetContextCollection("ACDB_ANNOTATIONSCALES").GetContext(name);

        private static CadCommandSession Start(CadDocument document, params object[] inputs) =>
            Run(Session(document), inputs);

        private static DxfDimStyleTableRecord AddAnnotativeDimStyle(
            CadDocument document,
            string name,
            double dimtxt = 0.18
        )
        {
            var style = new DxfDimStyleTableRecord
            {
                Name = name,
                Dimtxt = dimtxt,
                Dimasz = dimtxt,
                Dimexe = dimtxt,
                Dimexo = 0.0625,
                Dimgap = 0.09,
                Dimcen = 0.09,
            };
            document.Database.DimStyleTable.Add(style);
            style.Annotative = DxfAnnotativeStates.True;
            document.Database.Dimstyle = name;
            document.Database.SetDimstyleData(style);
            return style;
        }

        private static DxfTextStyleTableRecord AddTextStyle(
            CadDocument document,
            string name,
            bool annotative,
            double height = 0.0,
            bool matchOrientation = false
        )
        {
            var style = new DxfTextStyleTableRecord
            {
                Name = name,
                FileName = "txt.shx",
                TextSize = height,
            };
            document.Database.TextStyleTable.Add(style);

            if (annotative)
            {
                style.Annotative = DxfAnnotativeStates.True;
                if (matchOrientation)
                {
                    style.XData = new[] { new DxfTypedValue(1001, "AcadAnnoPO"), new DxfTypedValue(1070, "1") };
                }
            }

            return style;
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
                        NumberStyles.Float,
                        CultureInfo.InvariantCulture,
                        out double value
                    )
                )
                {
                    return value;
                }
            }

            return null;
        }

        private static double BlockMTextHeight(DxfDimension dimension)
        {
            Assert.NotNull(dimension.DimBlock);
            DxfMText words = dimension.DimBlock.OfType<DxfMText>().Single(e => !e.IsErased);
            return words.TextHeight;
        }

        private static DxfDBDictionary ContextDictionaryOf(DxfEntity entity)
        {
            DxfDBDictionary ext = entity.ExtensionDictionary;
            var mgr =
                ext != null && ext.Contains("AcDbContextDataManager")
                    ? ext.GetAt("AcDbContextDataManager") as DxfDBDictionary
                    : null;
            return mgr != null && mgr.Contains("ACDB_ANNOTATIONSCALES")
                ? mgr.GetAt("ACDB_ANNOTATIONSCALES") as DxfDBDictionary
                : null;
        }

        private static List<KeyValuePair<int, string>> ParseObjectGroups(string dxfText, string handle)
        {
            string[] lines = dxfText.Replace("\r\n", "\n").Split('\n');
            int start = -1;

            for (int i = 0; i + 1 < lines.Length; i += 2)
            {
                if (
                    lines[i].Trim() == "5"
                    && string.Equals(lines[i + 1].Trim(), handle, StringComparison.OrdinalIgnoreCase)
                )
                {
                    start = i;
                    break;
                }
            }

            Assert.True(start >= 0, $"Object handle {handle} not found in DXF text.");
            var groups = new List<KeyValuePair<int, string>>();

            for (int i = start; i + 1 < lines.Length; i += 2)
            {
                if (!int.TryParse(lines[i].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int code))
                {
                    break;
                }

                if (code == 0)
                {
                    break;
                }

                groups.Add(new KeyValuePair<int, string>(code, lines[i + 1].Trim()));
            }

            return groups;
        }

        private static string ScaleHandleInDxf(string dxfText, string scaleName)
        {
            string[] lines = dxfText.Replace("\r\n", "\n").Split('\n');

            for (int i = 0; i + 1 < lines.Length; i += 2)
            {
                if (lines[i].Trim() != "0" || lines[i + 1].Trim() != "SCALE")
                {
                    continue;
                }

                string handle = null;
                string name = null;

                for (int j = i + 2; j + 1 < lines.Length; j += 2)
                {
                    string code = lines[j].Trim();
                    string value = lines[j + 1].Trim();

                    if (code == "0")
                    {
                        break;
                    }

                    if (code == "5")
                    {
                        handle = value;
                    }
                    else if (code == "300")
                    {
                        name = value;
                    }
                }

                if (string.Equals(name, scaleName, StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(handle))
                {
                    return handle;
                }
            }

            Assert.Fail($"SCALE object '{scaleName}' not found in DXF text.");
            return null;
        }

        private static string ContextHandleForScale(DxfDatabase db, DxfEntity entity, string scaleName)
        {
            DxfDBDictionary dict = ContextDictionaryOf(entity);
            Assert.NotNull(dict);
            string dxfText = db.ToText();
            string scaleHandle = ScaleHandleInDxf(dxfText, scaleName);

            foreach (DxfDBDictionaryEntry entry in dict)
            {
                string handle = entry.Value?.Handle;
                if (string.IsNullOrEmpty(handle))
                {
                    continue;
                }

                string marker = null;

                foreach (KeyValuePair<int, string> group in ParseObjectGroups(dxfText, handle))
                {
                    if (group.Key == 100)
                    {
                        marker = group.Value;
                    }
                    else if (
                        marker == "AcDbAnnotScaleObjectContextData"
                        && group.Key == 340
                        && string.Equals(group.Value, scaleHandle, StringComparison.OrdinalIgnoreCase)
                    )
                    {
                        return handle;
                    }
                }
            }

            Assert.Fail($"No context for scale {scaleName} found on {entity.Handle}.");
            return null;
        }

        private static string ReplaceContextGroup(
            string dxfText,
            string contextHandle,
            string targetMarker,
            int code,
            double value
        )
        {
            string[] lines = dxfText.Replace("\r\n", "\n").Split('\n');
            int start = -1;

            for (int i = 0; i + 1 < lines.Length; i += 2)
            {
                if (
                    lines[i].Trim() == "5"
                    && string.Equals(lines[i + 1].Trim(), contextHandle, StringComparison.OrdinalIgnoreCase)
                )
                {
                    start = i;
                    break;
                }
            }

            Assert.True(start >= 0, $"Context handle {contextHandle} not found.");
            string marker = null;

            for (int i = start; i + 1 < lines.Length; i += 2)
            {
                if (!int.TryParse(lines[i].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int c))
                {
                    break;
                }

                if (c == 0)
                {
                    break;
                }

                if (c == 100)
                {
                    marker = lines[i + 1].Trim();
                }
                else if (marker == targetMarker && c == code)
                {
                    lines[i + 1] = value.ToString("R", CultureInfo.InvariantCulture);
                    return string.Join("\n", lines);
                }
            }

            Assert.Fail($"Group {code} under {targetMarker} not found in context {contextHandle}.");
            return dxfText;
        }

        private static double ReadContextGroup(DxfDatabase db, string contextHandle, string targetMarker, int code)
        {
            string marker = null;

            foreach (KeyValuePair<int, string> group in ParseObjectGroups(db.ToText(), contextHandle))
            {
                if (group.Key == 100)
                {
                    marker = group.Value;
                }
                else if (marker == targetMarker && group.Key == code)
                {
                    return double.Parse(group.Value, CultureInfo.InvariantCulture);
                }
            }

            Assert.Fail($"Group {code} under {targetMarker} not found in context {contextHandle}.");
            return 0.0;
        }

        // --- Row 4: Turning Annotative off on a DxfDimension ---

        [Fact]
        public void Row4_DimensionAnnotativeOff_At1To50_WritesDimscale50AndKeepsTextHeight9()
        {
            CadDocument document = MetricScaled("1:50");
            AddAnnotativeDimStyle(document, "ADIM", 0.18);
            CadCommandSession session = Start(document, "DIMLINEAR", P(0, 0), P(100, 0), P(50, 20));
            DxfDimension dim = All<DxfDimension>(document.ModelSpace).Single();
            Assert.Equal(DxfAnnotativeStates.True, dim.Annotative);
            Assert.Equal(9.0, BlockMTextHeight(dim), 6);

            Run(session, "CHPROP", new[] { dim.Handle }, Enter, "A", "N", Enter);

            DxfDimension off = Entity<DxfDimension>(document, dim.Handle);
            Assert.Equal(DxfAnnotativeStates.False, off.Annotative);
            double? dimscale = DStyleDimscaleOverride(off);
            Assert.NotNull(dimscale);
            Assert.Equal(50.0, dimscale.Value, 6);
            Assert.Equal(9.0, BlockMTextHeight(off), 6);
        }

        [Fact]
        public void Row4_DimensionAnnotativeOff_TwoScalesAt1To100_SwitchesTo1To100BlockAndWritesDimscale100()
        {
            CadDocument document = MetricScaled("1:50");
            AddAnnotativeDimStyle(document, "ADIM", 0.18);
            CadCommandSession session = Start(document, "DIMLINEAR", P(0, 0), P(100, 0), P(50, 20));
            DxfDimension dim = All<DxfDimension>(document.ModelSpace).Single();
            Run(session, "-OBJECTSCALE", new[] { dim.Handle }, Enter, "A", "1:100", Enter);

            document.Database.Cannoscale = "1:100";
            Run(session, "CHPROP", new[] { dim.Handle }, Enter, "A", "N", Enter);

            DxfDimension off = Entity<DxfDimension>(document, dim.Handle);
            Assert.Equal(DxfAnnotativeStates.False, off.Annotative);
            double? dimscale = DStyleDimscaleOverride(off);
            Assert.NotNull(dimscale);
            Assert.Equal(100.0, dimscale.Value, 6);
            Assert.Equal(18.0, BlockMTextHeight(off), 6);
        }

        [Fact]
        public void Row4_DimensionAnnotativeOff_Only1To50WhileCannoscaleIs1To100_KeepsScale50()
        {
            CadDocument document = MetricScaled("1:50");
            AddAnnotativeDimStyle(document, "ADIM", 0.18);
            CadCommandSession session = Start(document, "DIMLINEAR", P(0, 0), P(100, 0), P(50, 20));
            DxfDimension dim = All<DxfDimension>(document.ModelSpace).Single();

            document.Database.Cannoscale = "1:100";
            CadEditResult result = CadPropertyEditor.Set(document, new[] { dim.Handle }, "Annotative", "No");
            Assert.True(result.Succeeded, result.Message);

            DxfDimension off = Entity<DxfDimension>(document, dim.Handle);
            Assert.Equal(DxfAnnotativeStates.False, off.Annotative);
            double? dimscale = DStyleDimscaleOverride(off);
            Assert.NotNull(dimscale);
            Assert.Equal(50.0, dimscale.Value, 6);
            Assert.Equal(9.0, BlockMTextHeight(off), 6);
        }

        [Fact]
        public void Row4_DimensionAnnotativeOff_StandardDimMadeAnnotativeAt50ThenOffAt100_WritesDimscale100()
        {
            CadDocument document = MetricScaled("1:50");
            StandardCurrent(document.Database);
            CadCommandSession session = Start(document, "DIMLINEAR", P(0, 100), P(100, 100), P(50, 120));
            DxfDimension dim = All<DxfDimension>(document.ModelSpace).Single();
            double originalHeight = BlockMTextHeight(dim);

            Run(session, "CHPROP", new[] { dim.Handle }, Enter, "A", "Y", Enter);
            Run(session, "-OBJECTSCALE", new[] { dim.Handle }, Enter, "A", "1:100", Enter);

            document.Database.Cannoscale = "1:100";
            Run(session, "CHPROP", new[] { dim.Handle }, Enter, "A", "N", Enter);

            DxfDimension off = Entity<DxfDimension>(document, dim.Handle);
            Assert.Equal(DxfAnnotativeStates.False, off.Annotative);
            double? dimscale = DStyleDimscaleOverride(off);
            Assert.NotNull(dimscale);
            Assert.Equal(100.0, dimscale.Value, 6);
            Assert.Equal(originalHeight * 2.0, BlockMTextHeight(off), 6);
        }

        [Fact]
        public void Row4_DimensionAnnotativeOff_InPaperSpace_WritesDimscale1()
        {
            CadDocument document = MetricScaled("1:50");
            AddAnnotativeDimStyle(document, "ADIM", 0.18);
            document.CurrentSpace = document.Spaces.First(s => !s.IsModel);

            CadCommandSession session = Start(document, "DIMLINEAR", P(0, 0), P(50, 0), P(25, 10));
            DxfDimension dim = All<DxfDimension>(document.CurrentSpace).Single();
            Assert.Equal(0.18, BlockMTextHeight(dim), 6);

            Run(session, "CHPROP", new[] { dim.Handle }, Enter, "A", "N", Enter);

            DxfDimension off = Entity<DxfDimension>(document, dim.Handle);
            Assert.Equal(DxfAnnotativeStates.False, off.Annotative);
            double? dimscale = DStyleDimscaleOverride(off);
            Assert.NotNull(dimscale);
            Assert.Equal(1.0, dimscale.Value, 6);
            Assert.Equal(0.18, BlockMTextHeight(off), 6);
        }

        // --- Row 5: ANNORESET and ANNOUPDATE ---

        [Fact]
        public void Row5_AnnoReset_ResetsAlternateScalePositionAndRotation_OnTextMTextAndBlockRef()
        {
            CadDocument document = MetricScaled("1:50");
            AddTextStyle(document, "ATXT", true);
            document.Database.Textstyle = "ATXT";

            var text = new DxfDBText
            {
                Position = new GeoPoint3(10, 20, 0),
                Height = 125.0,
                Rotation = 0.0,
                TextString = "T1",
                TextStyleName = "ATXT",
            };
            document.Database.ModelSpace.AppendEntity(text);
            text.Annotative = DxfAnnotativeStates.True;

            var mtext = new DxfMText
            {
                Location = new GeoPoint3(10, 60, 0),
                TextHeight = 125.0,
                Width = 50.0,
                Direction = new GeoVector3(1, 0, 0),
                Contents = "MT1",
                TextStyleName = "ATXT",
            };
            document.Database.ModelSpace.AppendEntity(mtext);
            mtext.Annotative = DxfAnnotativeStates.True;

            var seed = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0));
            document.Database.ModelSpace.AppendEntity(seed);
            CadCommandSession session = Start(
                document,
                "-BLOCK",
                "ABLK",
                "A",
                "Y",
                "N",
                P(0, 0),
                new[] { seed.Handle },
                Enter
            );
            Run(session, "-INSERT", "ABLK", P(10, 100), "1", "0");
            DxfBlockReference insert = All<DxfBlockReference>(document.ModelSpace).Single();

            DxfAnnotationScale scale100 = Scale(document, "1:100");
            text.AddContext(scale100);
            mtext.AddContext(scale100);
            insert.AddContext(scale100);

            string textCtx100 = ContextHandleForScale(document.Database, text, "1:100");
            string mtextCtx100 = ContextHandleForScale(document.Database, mtext, "1:100");
            string insCtx100 = ContextHandleForScale(document.Database, insert, "1:100");
            string textHandle = text.Handle;
            string mtextHandle = mtext.Handle;
            string insertHandle = insert.Handle;

            string mutated = document.Database.ToText();
            mutated = ReplaceContextGroup(mutated, textCtx100, "AcDbAnnotScaleObjectContextData", 10, 999.0);
            mutated = ReplaceContextGroup(mutated, textCtx100, "AcDbAnnotScaleObjectContextData", 20, 888.0);
            mutated = ReplaceContextGroup(mutated, textCtx100, "AcDbAnnotScaleObjectContextData", 50, 0.5);
            mutated = ReplaceContextGroup(mutated, mtextCtx100, "AcDbAnnotScaleObjectContextData", 11, 555.0);
            mutated = ReplaceContextGroup(mutated, mtextCtx100, "AcDbAnnotScaleObjectContextData", 21, 444.0);
            mutated = ReplaceContextGroup(mutated, mtextCtx100, "AcDbAnnotScaleObjectContextData", 10, 0.0);
            mutated = ReplaceContextGroup(mutated, mtextCtx100, "AcDbAnnotScaleObjectContextData", 20, 1.0);
            mutated = ReplaceContextGroup(mutated, insCtx100, "AcDbAnnotScaleObjectContextData", 10, 333.0);
            mutated = ReplaceContextGroup(mutated, insCtx100, "AcDbAnnotScaleObjectContextData", 20, 222.0);
            mutated = ReplaceContextGroup(mutated, insCtx100, "AcDbAnnotScaleObjectContextData", 50, 1.0);

            document = CadDocument.From(DxfDatabase.Parse(mutated), "an68b.dxf");
            session = Session(document);
            int before = session.History.Count;
            Run(session, "ANNORESET", new[] { textHandle, mtextHandle, insertHandle }, Enter);
            string[] lines = session.History.Skip(before).ToArray();

            Assert.Contains("Reset alternate scale representations to current position", lines);
            Assert.Contains("3 found", lines);
            Assert.DoesNotContain(lines, l => l.Contains("not annotative"));

            string textAfter = ContextHandleForScale(
                document.Database,
                Entity<DxfDBText>(document, textHandle),
                "1:100"
            );
            Assert.Equal(
                10.0,
                ReadContextGroup(document.Database, textAfter, "AcDbAnnotScaleObjectContextData", 10),
                6
            );
            Assert.Equal(
                20.0,
                ReadContextGroup(document.Database, textAfter, "AcDbAnnotScaleObjectContextData", 20),
                6
            );
            Assert.Equal(0.0, ReadContextGroup(document.Database, textAfter, "AcDbAnnotScaleObjectContextData", 50), 6);

            string mtextAfter = ContextHandleForScale(
                document.Database,
                Entity<DxfMText>(document, mtextHandle),
                "1:100"
            );
            Assert.Equal(
                10.0,
                ReadContextGroup(document.Database, mtextAfter, "AcDbAnnotScaleObjectContextData", 11),
                6
            );
            Assert.Equal(
                60.0,
                ReadContextGroup(document.Database, mtextAfter, "AcDbAnnotScaleObjectContextData", 21),
                6
            );
            Assert.Equal(
                1.0,
                ReadContextGroup(document.Database, mtextAfter, "AcDbAnnotScaleObjectContextData", 10),
                6
            );
            Assert.Equal(
                0.0,
                ReadContextGroup(document.Database, mtextAfter, "AcDbAnnotScaleObjectContextData", 20),
                6
            );
            Assert.Equal(
                100.0,
                ReadContextGroup(document.Database, mtextAfter, "AcDbAnnotScaleObjectContextData", 40),
                6
            );

            string insAfter = ContextHandleForScale(
                document.Database,
                Entity<DxfBlockReference>(document, insertHandle),
                "1:100"
            );
            Assert.Equal(10.0, ReadContextGroup(document.Database, insAfter, "AcDbAnnotScaleObjectContextData", 10), 6);
            Assert.Equal(
                100.0,
                ReadContextGroup(document.Database, insAfter, "AcDbAnnotScaleObjectContextData", 20),
                6
            );
            Assert.Equal(0.0, ReadContextGroup(document.Database, insAfter, "AcDbAnnotScaleObjectContextData", 50), 6);
            Assert.Equal(
                100.0,
                ReadContextGroup(document.Database, insAfter, "AcDbAnnotScaleObjectContextData", 41),
                6
            );

            Assert.True(document.Undo());
            string textUndone = ContextHandleForScale(
                document.Database,
                Entity<DxfDBText>(document, textHandle),
                "1:100"
            );
            Assert.Equal(
                999.0,
                ReadContextGroup(document.Database, textUndone, "AcDbAnnotScaleObjectContextData", 10),
                6
            );
        }

        [Fact]
        public void Row5_AnnoReset_Dimension_ResetsAlternateScaleWordsAndDefaultFlag()
        {
            CadDocument document = MetricScaled("1:50");
            AddAnnotativeDimStyle(document, "ADIM", 0.18);
            CadCommandSession session = Start(document, "DIMLINEAR", P(0, 200), P(100, 200), P(50, 220));
            DxfDimension dim = All<DxfDimension>(document.ModelSpace).Single();
            string dimHandle = dim.Handle;
            Run(session, "-OBJECTSCALE", new[] { dimHandle }, Enter, "A", "1:100", Enter);

            string dimCtx100 = ContextHandleForScale(
                document.Database,
                Entity<DxfDimension>(document, dimHandle),
                "1:100"
            );
            double originalX = ReadContextGroup(document.Database, dimCtx100, "AcDbDimensionObjectContextData", 10);
            double originalY = ReadContextGroup(document.Database, dimCtx100, "AcDbDimensionObjectContextData", 20);

            string mutated = document.Database.ToText();
            mutated = ReplaceContextGroup(mutated, dimCtx100, "AcDbDimensionObjectContextData", 10, 444.0);
            mutated = ReplaceContextGroup(mutated, dimCtx100, "AcDbDimensionObjectContextData", 20, 333.0);
            mutated = ReplaceContextGroup(mutated, dimCtx100, "AcDbDimensionObjectContextData", 294, 0.0);

            document = CadDocument.From(DxfDatabase.Parse(mutated), "an68b.dxf");
            session = Session(document);
            Run(session, "ANNORESET", new[] { dimHandle }, Enter);

            string dimAfter = ContextHandleForScale(
                document.Database,
                Entity<DxfDimension>(document, dimHandle),
                "1:100"
            );
            Assert.Equal(
                originalX,
                ReadContextGroup(document.Database, dimAfter, "AcDbDimensionObjectContextData", 10),
                6
            );
            Assert.Equal(
                originalY,
                ReadContextGroup(document.Database, dimAfter, "AcDbDimensionObjectContextData", 20),
                6
            );
            Assert.Equal(1.0, ReadContextGroup(document.Database, dimAfter, "AcDbDimensionObjectContextData", 294), 6);
        }

        [Fact]
        public void Row5_AnnoReset_CountsNonAnnotativeLockedAndPaperSpace()
        {
            CadDocument document = MetricScaled("1:50");
            document.Database.LayerTable.Add(new DxfLayerTableRecord { Name = "LOCKL", IsLocked = true });

            var t1 = new DxfDBText
            {
                Position = GeoPoint3.Origin,
                Height = 125.0,
                TextString = "T1",
            };
            var tLocked = new DxfDBText
            {
                Layer = "LOCKL",
                Position = new GeoPoint3(0, 10, 0),
                Height = 125.0,
                TextString = "T2",
            };
            var ln1 = new DxfLine(GeoPoint3.Origin, new GeoPoint3(10, 0, 0));
            var ln2 = new DxfLine(new GeoPoint3(0, 5, 0), new GeoPoint3(10, 5, 0));
            document.Database.ModelSpace.AppendEntity(t1);
            document.Database.ModelSpace.AppendEntity(tLocked);
            document.Database.ModelSpace.AppendEntity(ln1);
            document.Database.ModelSpace.AppendEntity(ln2);
            t1.Annotative = DxfAnnotativeStates.True;
            tLocked.Annotative = DxfAnnotativeStates.True;

            CadCommandSession session = Start(document, "ANNORESET", new[] { t1.Handle, ln1.Handle }, Enter);
            Assert.Contains("2 found, 1 was not annotative", session.History);

            int before = session.History.Count;
            Run(session, "ANNORESET", new[] { t1.Handle, ln1.Handle, ln2.Handle }, Enter);
            Assert.Contains("3 found, 2 were not annotative", session.History.Skip(before));

            before = session.History.Count;
            Run(session, "ANNORESET", new[] { tLocked.Handle }, Enter);
            Assert.Contains("1 found, 1 was not annotative", session.History.Skip(before));

            // Empty selection exits cleanly without printing a found line.
            before = session.History.Count;
            Run(session, "ANNORESET", Enter);
            Assert.DoesNotContain(session.History.Skip(before), l => l.Contains("found"));

            // Paper space rejects ANNORESET.
            document.CurrentSpace = document.Spaces.First(s => !s.IsModel);
            before = session.History.Count;
            Run(session, "ANNORESET");
            Assert.False(session.IsRunning);
            Assert.Contains("** Command only valid in Model space **", session.History.Skip(before));
        }

        [Fact]
        public void Row5_AnnoUpdate_UpdatesHeightPaperOrientationAndAnnotativeState_AndSkipsLocked()
        {
            CadDocument document = MetricScaled("1:50");
            document.Database.LayerTable.Add(new DxfLayerTableRecord { Name = "LOCKL", IsLocked = true });
            DxfTextStyleTableRecord atxt = AddTextStyle(document, "ATXT", true, 0.0, false);
            DxfTextStyleTableRecord ptxt = AddTextStyle(document, "PTXT", false, 0.0, false);

            var t1 = new DxfDBText
            {
                Position = GeoPoint3.Origin,
                Height = 125.0,
                TextString = "T1",
                TextStyleName = "ATXT",
            };
            var tLocked = new DxfDBText
            {
                Layer = "LOCKL",
                Position = new GeoPoint3(0, 10, 0),
                Height = 125.0,
                TextString = "T2",
                TextStyleName = "ATXT",
            };
            var m1 = new DxfMText
            {
                Location = new GeoPoint3(0, 20, 0),
                TextHeight = 125.0,
                Contents = "M1",
                TextStyleName = "ATXT",
            };
            var a1 = new DxfAttributeDefinition
            {
                Position = new GeoPoint3(0, 30, 0),
                Height = 125.0,
                Tag = "TAG",
                Prompt = "P",
                TextString = "V",
                TextStyleName = "ATXT",
            };
            var ln = new DxfLine(GeoPoint3.Origin, new GeoPoint3(10, 0, 0));
            var p1 = new DxfDBText
            {
                Position = new GeoPoint3(0, 40, 0),
                Height = 2.5,
                TextString = "P1",
                TextStyleName = "PTXT",
            };
            document.Database.ModelSpace.AppendEntity(t1);
            document.Database.ModelSpace.AppendEntity(tLocked);
            document.Database.ModelSpace.AppendEntity(m1);
            document.Database.ModelSpace.AppendEntity(a1);
            document.Database.ModelSpace.AppendEntity(ln);
            document.Database.ModelSpace.AppendEntity(p1);
            t1.Annotative = DxfAnnotativeStates.True;
            tLocked.Annotative = DxfAnnotativeStates.True;
            m1.Annotative = DxfAnnotativeStates.True;
            a1.Annotative = DxfAnnotativeStates.True;

            // No change -> 0 were updated.
            CadCommandSession session = Start(document, "ANNOUPDATE", new[] { t1.Handle }, Enter);
            Assert.Contains("1 found 0 were updated", session.History);

            // Change ATXT to fixed height 5.0 + MatchOrientation = true.
            atxt.TextSize = 5.0;
            atxt.XData = new[] { new DxfTypedValue(1001, "AcadAnnoPO"), new DxfTypedValue(1070, "1") };

            int before = session.History.Count;
            Run(session, "ANNOUPDATE", new[] { t1.Handle, tLocked.Handle, m1.Handle, a1.Handle, ln.Handle }, Enter);
            Assert.Contains("5 found 3 were updated", session.History.Skip(before));

            Assert.Equal(250.0, Entity<DxfDBText>(document, t1.Handle).Height, 6);
            Assert.Equal(DxfPaperOrientationStates.True, Entity<DxfDBText>(document, t1.Handle).PaperOrientation);
            Assert.Equal(125.0, Entity<DxfDBText>(document, tLocked.Handle).Height, 6);
            Assert.Equal(DxfPaperOrientationStates.False, Entity<DxfDBText>(document, tLocked.Handle).PaperOrientation);
            Assert.Equal(250.0, Entity<DxfMText>(document, m1.Handle).TextHeight, 6);
            Assert.Equal(DxfPaperOrientationStates.True, Entity<DxfMText>(document, m1.Handle).PaperOrientation);
            Assert.Equal(250.0, Entity<DxfAttributeDefinition>(document, a1.Handle).Height, 6);
            Assert.Equal(
                DxfPaperOrientationStates.True,
                Entity<DxfAttributeDefinition>(document, a1.Handle).PaperOrientation
            );

            // Turn MatchOrientation off -> removes AcadAnnoPO.
            atxt.XData = new[] { new DxfTypedValue(1001, "AcadAnnoPO") };
            before = session.History.Count;
            Run(session, "ANNOUPDATE", new[] { t1.Handle }, Enter);
            Assert.Contains("1 found 1 was updated", session.History.Skip(before));
            Assert.Equal(DxfPaperOrientationStates.False, Entity<DxfDBText>(document, t1.Handle).PaperOrientation);
            Assert.Null(Entity<DxfDBText>(document, t1.Handle).GetXDataForApplication("AcadAnnoPO"));

            // Turn ATXT Annotative off (fixed height 5.0) -> entity becomes non-annotative with height 5.0.
            atxt.Annotative = DxfAnnotativeStates.False;
            before = session.History.Count;
            Run(session, "ANNOUPDATE", new[] { t1.Handle }, Enter);
            Assert.Contains("1 found 1 was updated", session.History.Skip(before));
            Assert.Equal(DxfAnnotativeStates.False, Entity<DxfDBText>(document, t1.Handle).Annotative);
            Assert.Equal(5.0, Entity<DxfDBText>(document, t1.Handle).Height, 6);

            // Turn PTXT Annotative on (fixed height 3.0, MatchOrientation = true) -> p1 becomes annotative at 150.0.
            ptxt.Annotative = DxfAnnotativeStates.True;
            ptxt.TextSize = 3.0;
            ptxt.XData = new[] { new DxfTypedValue(1001, "AcadAnnoPO"), new DxfTypedValue(1070, "1") };
            before = session.History.Count;
            Run(session, "ANNOUPDATE", new[] { p1.Handle }, Enter);
            Assert.Contains("1 found 1 was updated", session.History.Skip(before));
            Assert.Equal(DxfAnnotativeStates.True, Entity<DxfDBText>(document, p1.Handle).Annotative);
            Assert.Equal(150.0, Entity<DxfDBText>(document, p1.Handle).Height, 6);
            Assert.Equal(DxfPaperOrientationStates.True, Entity<DxfDBText>(document, p1.Handle).PaperOrientation);

            // Paper space rejects ANNOUPDATE.
            document.CurrentSpace = document.Spaces.First(s => !s.IsModel);
            before = session.History.Count;
            Run(session, "ANNOUPDATE");
            Assert.False(session.IsRunning);
            Assert.Contains("** Command only valid in Model space **", session.History.Skip(before));
        }

        // --- Row 10: -OBJECTSCALE / AIOBJECTSCALEADD / AIOBJECTSCALEREMOVE ---

        [Fact]
        public void Row10_ObjectScaleAndAiAdd_RejectPaperSpace_WhileAiRemoveRunsInPaperSpace()
        {
            CadDocument document = MetricScaled("1:50");
            document.CurrentSpace = document.Spaces.First(s => !s.IsModel);

            var psText = new DxfDBText
            {
                Position = new GeoPoint3(10, 10, 0),
                Height = 2.5,
                TextString = "PS",
            };
            document.Database.PaperSpace.AppendEntity(psText);
            psText.Annotative = DxfAnnotativeStates.True;

            CadCommandSession session = Start(document, "-OBJECTSCALE");
            Assert.False(session.IsRunning);
            Assert.Contains("** Command only valid in Model space **", session.History);

            int before = session.History.Count;
            Run(session, "AIOBJECTSCALEADD");
            Assert.False(session.IsRunning);
            Assert.Contains("** Command only valid in Model space **", session.History.Skip(before));

            before = session.History.Count;
            Run(session, "AIOBJECTSCALEREMOVE", new[] { psText.Handle }, Enter);
            string[] removeLines = session.History.Skip(before).ToArray();
            Assert.Contains("0 objects scale removed.", removeLines);
            Assert.Contains("1 object doesn't support annotation scale <1:1>.", removeLines);
            Assert.Contains("1 objects cannot remove scale.", removeLines);
        }

        [Fact]
        public void Row10_PartialDelete_PrintsRefusedMessages_InObjectScaleAndAiRemove()
        {
            CadDocument document = MetricScaled("1:50");
            var t1 = new DxfDBText
            {
                Position = GeoPoint3.Origin,
                Height = 125.0,
                TextString = "T1",
            };
            var t2 = new DxfDBText
            {
                Position = new GeoPoint3(0, 10, 0),
                Height = 125.0,
                TextString = "T2",
            };
            document.Database.ModelSpace.AppendEntity(t1);
            document.Database.ModelSpace.AppendEntity(t2);
            t1.Annotative = DxfAnnotativeStates.True;
            t2.Annotative = DxfAnnotativeStates.True;
            t1.AddContext(Scale(document, "1:100"));

            CadCommandSession session = Start(
                document,
                "-OBJECTSCALE",
                new[] { t1.Handle, t2.Handle },
                Enter,
                "D",
                "1:100",
                Enter
            );
            Assert.Contains("1 object scale removed.", session.History);
            Assert.Contains("1 object doesn't support annotation scale <1:100>.", session.History);
            Assert.Contains("1 objects cannot remove scale.", session.History);

            // Re-add 1:100 to t1 only and verify AIOBJECTSCALEREMOVE prints all 3 lines too.
            Entity<DxfDBText>(document, t1.Handle).AddContext(Scale(document, "1:100"));
            document.Database.Cannoscale = "1:100";
            int before = session.History.Count;
            Run(session, "AIOBJECTSCALEREMOVE", new[] { t1.Handle, t2.Handle }, Enter);
            string[] lines = session.History.Skip(before).ToArray();
            Assert.Contains("1 object scale removed.", lines);
            Assert.Contains("1 object doesn't support annotation scale <1:100>.", lines);
            Assert.Contains("1 objects cannot remove scale.", lines);
        }

        [Fact]
        public void Row10_ObjectScale_QuestionMarkAtScalePrompt_PrintsFourColumnTable()
        {
            CadDocument document = MetricScaled("1:50");
            var t1 = new DxfDBText
            {
                Position = GeoPoint3.Origin,
                Height = 125.0,
                TextString = "T1",
            };
            document.Database.ModelSpace.AppendEntity(t1);
            t1.Annotative = DxfAnnotativeStates.True;

            CadCommandSession session = Start(document, "-OBJECTSCALE", new[] { t1.Handle }, Enter, "A", "?");
            Assert.Contains(session.History, l => l.Contains("Scale Name") && l.Contains("Effective Scale"));
            Assert.DoesNotContain(session.History, l => l.StartsWith("Annotation scales:", StringComparison.Ordinal));
            Assert.Equal("Enter named scale to add or [?]:", session.PromptText);
            Run(session, Enter);
        }

        [Fact]
        public void Row10_ObjectScale_EmptyExitsSilently_NonAnnotativeStillPromptsAndPrintsZero()
        {
            CadDocument document = MetricScaled("1:50");
            var line = new DxfLine(GeoPoint3.Origin, new GeoPoint3(10, 0, 0));
            document.Database.ModelSpace.AppendEntity(line);

            // Empty selection exits silently.
            CadCommandSession session = Start(document, "-OBJECTSCALE", Enter);
            Assert.False(session.IsRunning);
            Assert.DoesNotContain("No annotative objects found.", session.History);

            // Non-annotative selection still asks Add/Delete and reports 0 objects updated / removed.
            int before = session.History.Count;
            Run(session, "-OBJECTSCALE", new[] { line.Handle }, Enter);
            Assert.True(session.IsRunning);
            Assert.Equal("Enter an option [Add/Delete/?] <Add>:", session.PromptText);
            Run(session, "A", "1:100", Enter);
            Assert.Contains("0 objects updated to support annotation scale <1:100>.", session.History.Skip(before));

            before = session.History.Count;
            Run(session, "-OBJECTSCALE", new[] { line.Handle }, Enter, "D", "1:50", Enter);
            string[] delLines = session.History.Skip(before).ToArray();
            Assert.Contains("0 objects scale removed.", delLines);
            Assert.DoesNotContain(delLines, l => l.Contains("doesn't support"));

            before = session.History.Count;
            Run(session, "AIOBJECTSCALEADD", new[] { line.Handle }, Enter);
            Assert.Contains("0 objects updated to support annotation scale <1:50>.", session.History.Skip(before));

            before = session.History.Count;
            Run(session, "AIOBJECTSCALEREMOVE", new[] { line.Handle }, Enter);
            Assert.Contains("0 objects scale removed.", session.History.Skip(before));
        }

        [Fact]
        public void Row10_ObjectScale_ScaleNameOver64Chars_PrintsTooLongBeforeNotFoundOnAddOnly()
        {
            CadDocument document = MetricScaled("1:50");
            var t1 = new DxfDBText
            {
                Position = GeoPoint3.Origin,
                Height = 125.0,
                TextString = "T1",
            };
            document.Database.ModelSpace.AppendEntity(t1);
            t1.Annotative = DxfAnnotativeStates.True;

            string longName = new string('9', 65);
            CadCommandSession session = Start(
                document,
                "-OBJECTSCALE",
                new[] { t1.Handle },
                Enter,
                "A",
                longName,
                Enter
            );
            List<string> history = session.History.ToList();
            int tooLongIdx = history.IndexOf("Scale name too long.");
            int notFoundIdx = history.IndexOf("Scale " + longName + " not found.");
            Assert.True(tooLongIdx >= 0, "Expected 'Scale name too long.' on Add.");
            Assert.True(notFoundIdx > tooLongIdx, "Expected 'Scale ... not found.' after 'Scale name too long.'.");

            int before = session.History.Count;
            Run(session, "-OBJECTSCALE", new[] { t1.Handle }, Enter, "D", longName, Enter);
            string[] delLines = session.History.Skip(before).ToArray();
            Assert.DoesNotContain("Scale name too long.", delLines);
            Assert.Contains("Scale " + longName + " not found.", delLines);
        }

        // --- Row 11: CHPROP / CHANGE Annotative Enter accepts default ---

        [Fact]
        public void Row11_ChPropAndChange_AnnotativeEnterAcceptsDefaultYesOnMixedSelection()
        {
            CadDocument document = MetricScaled("1:50");
            var anno = new DxfDBText
            {
                Position = GeoPoint3.Origin,
                Height = 125.0,
                TextString = "A",
            };
            var plain1 = new DxfDBText
            {
                Position = new GeoPoint3(0, 10, 0),
                Height = 2.5,
                TextString = "P1",
            };
            var plain2 = new DxfDBText
            {
                Position = new GeoPoint3(0, 20, 0),
                Height = 2.5,
                TextString = "P2",
            };
            document.Database.ModelSpace.AppendEntity(anno);
            document.Database.ModelSpace.AppendEntity(plain1);
            document.Database.ModelSpace.AppendEntity(plain2);
            anno.Annotative = DxfAnnotativeStates.True;

            CadCommandSession session = Start(document, "CHPROP", new[] { anno.Handle, plain1.Handle }, Enter, "A");
            Assert.Equal("Make Annotative? [Yes/No] <Yes>:", session.PromptText);
            Run(session, Enter, Enter);
            Assert.Equal(DxfAnnotativeStates.True, Entity<DxfDBText>(document, plain1.Handle).Annotative);

            Run(session, "CHANGE", new[] { anno.Handle, plain2.Handle }, Enter, "P", "A");
            Assert.Equal("Make Annotative? [Yes/No] <Yes>:", session.PromptText);
            Run(session, Enter, Enter);
            Assert.Equal(DxfAnnotativeStates.True, Entity<DxfDBText>(document, plain2.Handle).Annotative);
        }
    }
}

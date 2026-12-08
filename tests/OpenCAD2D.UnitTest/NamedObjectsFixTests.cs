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
    /// Regression tests for named-object command fixes: -OVERKILL Ignore mapping (Ltype, ltScale, LWeight),
    /// -PURGE Regapps and the PURGE dialog's Registered Applications row, and -LAYER ? listing as AutoCAD 2021 writes it.
    /// </summary>
    public sealed class NamedObjectsFixTests
    {
        private static CadDocument TwoLines(Action<CadDocument, DxfLine, DxfLine> configure)
        {
            CadDocument document = Blank();
            DxfLine first = new DxfLine { StartPoint = new GeoPoint3(0, 0, 0), EndPoint = new GeoPoint3(10, 0, 0) };
            DxfLine second = new DxfLine { StartPoint = new GeoPoint3(0, 0, 0), EndPoint = new GeoPoint3(10, 0, 0) };
            document.ModelSpace.Block.AppendEntity(first);
            document.ModelSpace.Block.AppendEntity(second);
            configure(document, first, second);
            return document;
        }

        private static string[] AllHandles(CadDocument document) =>
            document.ModelSpace.Block.OfType<DxfLine>().Select(l => l.Handle).ToArray();

        private static bool HasAppId(CadCommandSession session, string name)
        {
            int before = session.History.Count;
            Run(session, "(tblsearch \"APPID\" \"" + name + "\")");
            string last = session.History.Skip(before).LastOrDefault() ?? string.Empty;
            return !string.Equals(last.Trim(), "nil", StringComparison.OrdinalIgnoreCase);
        }

        private static void RegisterApp(CadCommandSession session, string name)
        {
            Run(session, "(regapp \"" + name + "\")");
            Assert.True(HasAppId(session, name));
        }

        #region CMD-06: -OVERKILL Ignore

        [Theory]
        [InlineData("LT", CadOverkillIgnore.Linetype)]
        [InlineData("Ltype", CadOverkillIgnore.Linetype)]
        [InlineData("S", CadOverkillIgnore.LinetypeScale)]
        [InlineData("ltScale", CadOverkillIgnore.LinetypeScale)]
        [InlineData("LW", CadOverkillIgnore.Lineweight)]
        [InlineData("LWeight", CadOverkillIgnore.Lineweight)]
        public void OverkillIgnore_MapsLtypeLtScaleAndLWeight_AndDeletesMatchingDuplicates(
            string keyword,
            CadOverkillIgnore expected
        )
        {
            CadDocument document = TwoLines(
                (doc, a, b) =>
                {
                    if (expected == CadOverkillIgnore.Linetype)
                    {
                        if (!doc.Database.LinetypeTable.Has("DASHED"))
                        {
                            var dashed = new DxfLinetypeTableRecord { Name = "DASHED" };
                            doc.Database.LinetypeTable.Add(dashed);
                        }

                        a.Linetype = "Continuous";
                        b.Linetype = "DASHED";
                    }
                    else if (expected == CadOverkillIgnore.LinetypeScale)
                    {
                        a.LinetypeScale = 1.0;
                        b.LinetypeScale = 2.0;
                    }
                    else
                    {
                        a.LineWeight = DxfLineWeight.LineWeight025;
                        b.LineWeight = DxfLineWeight.LineWeight050;
                    }
                }
            );

            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(session, "-OVERKILL", AllHandles(document), Enter, "I", keyword, Enter);

            Assert.False(session.IsRunning);
            Assert.Equal(expected, session.Overkill.Ignore);
            Assert.Contains("1 duplicate(s) deleted", session.History);
            Assert.Single(All<DxfLine>(document.ModelSpace));
        }

        [Fact]
        public void OverkillIgnore_ReplacesPreviousChoice_AsAutoCadDoes()
        {
            CadDocument document = TwoLines((_, __, ___) => { });
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;

            Run(session, "-OVERKILL", AllHandles(document), Enter, "I", "C", "I", "LA", Enter);

            Assert.False(session.IsRunning);
            Assert.Equal(CadOverkillIgnore.Layer, session.Overkill.Ignore);
        }

        #endregion

        #region CMD-07: -PURGE Regapps and PURGE dialog

        [Fact]
        public void PurgeRegapps_DeletesUnusedApp_KeepsAcadAndReferencedApps_AndUndoesCleanly()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;

            RegisterApp(session, "UNUSED_APP_TEST");
            RegisterApp(session, "USED_ENT");
            RegisterApp(session, "USED_LAY");
            RegisterApp(session, "USED_OBJ");
            RegisterApp(session, "USED_BLK");
            RegisterApp(session, "USED_LOT");
            RegisterApp(session, "USED_ATTR");

            // 1. Entity in Model Space
            var line = new DxfLine
            {
                StartPoint = new GeometryHelper.Geometry.GeoPoint3(0, 0, 0),
                EndPoint = new GeometryHelper.Geometry.GeoPoint3(10, 0, 0),
            };
            document.ModelSpace.Block.AppendEntity(line);
            line.XData = new[] { new DxfTypedValue(1001, "USED_ENT"), new DxfTypedValue(1000, "e") };

            // 2. Table record (Layer 0)
            document.Database.LayerTable["0"].XData = new[]
            {
                new DxfTypedValue(1001, "USED_LAY"),
                new DxfTypedValue(1000, "l"),
            };

            // 3. Object in OBJECTS section (Named Objects Dictionary)
            document.Database.NamedObjectsDictionary.XData = new[]
            {
                new DxfTypedValue(1001, "USED_OBJ"),
                new DxfTypedValue(1000, "o"),
            };

            // 4. Entity inside a block definition (not inserted)
            var block = new DxfBlockTableRecord { Name = "BLK_XDATA" };
            document.Database.BlockTable.Add(block);
            var blockLine = new DxfLine
            {
                StartPoint = new GeometryHelper.Geometry.GeoPoint3(0, 0, 0),
                EndPoint = new GeometryHelper.Geometry.GeoPoint3(5, 0, 0),
            };
            block.AppendEntity(blockLine);
            blockLine.XData = new[] { new DxfTypedValue(1001, "USED_BLK"), new DxfTypedValue(1000, "b") };

            // 5. Layout object
            DxfLayout layout = document.Database.Layouts.First(l =>
                !string.Equals(l.LayoutName, "Model", StringComparison.OrdinalIgnoreCase)
            );
            layout.XData = new[] { new DxfTypedValue(1001, "USED_LOT"), new DxfTypedValue(1000, "t") };

            // 6. Follower record (ATTRIB on an INSERT)
            var attrBlock = new DxfBlockTableRecord { Name = "BLK_ATTR" };
            document.Database.BlockTable.Add(attrBlock);
            var attDef = new DxfAttributeDefinition
            {
                Tag = "T1",
                Prompt = "P",
                TextString = "V",
            };
            attrBlock.AppendEntity(attDef);
            var insert = new DxfBlockReference(new GeoPoint3(0, 0, 0), attrBlock);
            document.ModelSpace.Block.AppendEntity(insert);
            var attrib = new DxfAttributeReference { Tag = "T1", TextString = "V" };
            insert.AttributeCollection.AppendAttribute(attrib);
            attrib.XData = new[] { new DxfTypedValue(1001, "USED_ATTR"), new DxfTypedValue(1000, "a") };

            // Reload cleanly so undo snapshots include all setup entities and XDATA.
            document = CadDocument.From(DxfDatabase.Parse(document.Database.ToText()), "regapps.dxf");
            session = Session(document);
            session.Tolerance = Tolerance.Default;

            string before = document.Database.ToText();
            Run(session, "-PURGE", "R", "*", "N");

            Assert.False(session.IsRunning);
            Assert.Contains("Deleting registered application \"UNUSED_APP_TEST\".", session.History);
            Assert.Contains("1 registered application deleted.", session.History);

            Assert.False(HasAppId(session, "UNUSED_APP_TEST"));
            Assert.True(HasAppId(session, "ACAD"));
            Assert.True(HasAppId(session, "USED_ENT"));
            Assert.True(HasAppId(session, "USED_LAY"));
            Assert.True(HasAppId(session, "USED_OBJ"));
            Assert.True(HasAppId(session, "USED_BLK"));
            Assert.True(HasAppId(session, "USED_LOT"));
            Assert.True(HasAppId(session, "USED_ATTR"));

            AssertReopens(document);
            Assert.True(document.Undo());
            Assert.True(HasAppId(session, "UNUSED_APP_TEST"));
            Assert.Equal(before, document.Database.ToText());
        }

        [Fact]
        public void PurgeRegapps_WithVerifyAndWildcard_RespectsPatternAndDecline()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;

            RegisterApp(session, "APP_A");
            RegisterApp(session, "APP_B");
            RegisterApp(session, "OTHER_1");

            Run(session, "-PURGE", "R", "APP_*", "Y");
            Assert.Equal("Purge registered application \"APP_A\"? <N>", session.PromptText);
            Run(session, "Y");
            Assert.Equal("Purge registered application \"APP_B\"? <N>", session.PromptText);
            Run(session, "N");

            Assert.False(session.IsRunning);
            Assert.False(HasAppId(session, "APP_A"));
            Assert.True(HasAppId(session, "APP_B"));
            Assert.True(HasAppId(session, "OTHER_1"));
            Assert.DoesNotContain("Deleting registered application \"APP_A\".", session.History);
            Assert.DoesNotContain("1 registered application deleted.", session.History);
        }

        [Fact]
        public void PurgeRegapps_WhenOnlyEntityUsingAppIsErased_AppBecomesPurgeable()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;

            RegisterApp(session, "TEMP_APP");
            var line = new DxfLine
            {
                StartPoint = new GeometryHelper.Geometry.GeoPoint3(0, 0, 0),
                EndPoint = new GeometryHelper.Geometry.GeoPoint3(10, 0, 0),
            };
            document.ModelSpace.Block.AppendEntity(line);
            line.XData = new[] { new DxfTypedValue(1001, "TEMP_APP"), new DxfTypedValue(1000, "x") };

            Run(session, "-PURGE", "R", "*", "N");
            Assert.Equal("No unreferenced registered applications found.", session.History.Last());
            Assert.True(HasAppId(session, "TEMP_APP"));

            Run(session, "ERASE", new[] { line.Handle }, Enter);
            Run(session, "-PURGE", "R", "*", "N");

            Assert.Contains("Deleting registered application \"TEMP_APP\".", session.History);
            Assert.False(HasAppId(session, "TEMP_APP"));
        }

        [Fact]
        public void PurgeAll_LeavesUnusedRegappsUntouched_AsAutoCadDoes()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;

            RegisterApp(session, "UNUSED_ALL");
            Run(session, "-PURGE", "A", "*", "N");

            Assert.True(HasAppId(session, "UNUSED_ALL"));
        }

        [Fact]
        public void PurgeDialog_ListsAndPurgesUnusedRegisteredApplications()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;

            RegisterApp(session, "DIALOG_UNUSED");
            RegisterApp(session, "DIALOG_USED");
            var line = new DxfLine
            {
                StartPoint = new GeometryHelper.Geometry.GeoPoint3(0, 0, 0),
                EndPoint = new GeometryHelper.Geometry.GeoPoint3(10, 0, 0),
            };
            document.ModelSpace.Block.AppendEntity(line);
            line.XData = new[] { new DxfTypedValue(1001, "DIALOG_USED"), new DxfTypedValue(1000, "u") };

            bool reached = false;
            int purged = 0;
            session.UiRequested += (sender, e) =>
            {
                if (e.Name == "PURGE")
                {
                    var request = (CadPurgeRequest)e.Payload;
                    request.ConfirmEach = false;
                    CadPurgeCategory regapps = request.Purgeable.Single(k => k.Name == "Registered Applications");
                    Assert.Equal(new[] { "DIALOG_UNUSED" }, regapps.Items.Select(i => i.Name));

                    purged = request.Purge(new[] { regapps.Items[0] });

                    Assert.Empty(request.Purgeable.Single(k => k.Name == "Registered Applications").Items);
                    reached = true;
                    e.Handled = true;
                }
            };

            Run(session, "PURGE");

            Assert.True(reached);
            Assert.Equal(1, purged);
            Assert.False(HasAppId(session, "DIALOG_UNUSED"));
            Assert.True(HasAppId(session, "DIALOG_USED"));
            Assert.True(HasAppId(session, "ACAD"));
        }

        [Fact]
        public void PurgeRegapps_DeletesUnusedAppsInAutoCadAlphabeticalOrder()
        {
            // Measured in AutoCAD 2021 (regapp_keep.console.txt): ACAD_DSTYLE_DIMARC_LENGTH_SYMBOL,
            // ACAD_PSEXT, AcadAnnotative — underscore precedes letters.
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;

            RegisterApp(session, "ACAD_PSEXT");
            RegisterApp(session, "AcadAnnotative");
            RegisterApp(session, "ACAD_DSTYLE_DIMARC_LENGTH_SYMBOL");

            int before = session.History.Count;
            Run(session, "-PURGE", "R", "*", "N");

            Assert.False(session.IsRunning);
            List<string> lines = session
                .History.Skip(before)
                .SkipWhile(l => !l.StartsWith("Deleting registered application ", StringComparison.Ordinal))
                .ToList();
            Assert.Equal(
                new[]
                {
                    "Deleting registered application \"ACAD_DSTYLE_DIMARC_LENGTH_SYMBOL\".",
                    "Deleting registered application \"ACAD_PSEXT\".",
                    "Deleting registered application \"AcadAnnotative\".",
                    "3 registered applications deleted.",
                },
                lines
            );
            Assert.True(HasAppId(session, "ACAD"));
        }

        [Fact]
        public void PurgeRegapps_AndLayerQuestionMark_FollowAutoCadStringSortOrder()
        {
            // Measured in AutoCAD 2021 (sort_order2.console.txt): A-B, A_B, A0, AB, Ab_x, abc, ABD.
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;

            foreach (string name in new[] { "abc", "ABD", "Ab_x", "AB", "A_B", "A-B", "A0" })
            {
                RegisterApp(session, name);
            }

            int beforePurge = session.History.Count;
            Run(session, "-PURGE", "R", "*", "N");
            List<string> purgedLines = session
                .History.Skip(beforePurge)
                .SkipWhile(l => !l.StartsWith("Deleting registered application ", StringComparison.Ordinal))
                .ToList();
            Assert.Equal(
                new[]
                {
                    "Deleting registered application \"A-B\".",
                    "Deleting registered application \"A_B\".",
                    "Deleting registered application \"A0\".",
                    "Deleting registered application \"AB\".",
                    "Deleting registered application \"Ab_x\".",
                    "Deleting registered application \"abc\".",
                    "Deleting registered application \"ABD\".",
                    "7 registered applications deleted.",
                },
                purgedLines
            );

            Run(session, "-LAYER", "N", "abc,ABD,Ab_x,AB,A_B,A-B,A0");
            int beforeLayer = session.History.Count;
            Run(session, "?", Enter);
            List<string> layerRows = session
                .History.Skip(beforeLayer)
                .SkipWhile(l => !l.StartsWith("\"0\"", StringComparison.Ordinal))
                .TakeWhile(l => l.Length > 0)
                .Select(l => l.Substring(1, l.IndexOf('"', 1) - 1))
                .ToList();
            Assert.Equal(new[] { "0", "A-B", "A_B", "A0", "AB", "Ab_x", "abc", "ABD" }, layerRows);
            Run(session, Enter);
        }

        [Fact]
        public void LayerQuestionMark_AndPurgeRegapps_MatchAutoCadPunctuationOrders()
        {
            // Measured in AutoCAD 2021 (accoreconsole): -LAYER ? prints 0, A B, a!, A#B, A-B, A.B, A_B, A0, AB
            // (symbols by ASCII code), whereas -PURGE Regapps prints A-B before A B (Windows SORT_STRINGSORT).
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;

            string[] given = { "A_B", "AB", "A.B", "A0", "A-B", "A#B", "a!", "A B" };
            string[] expectedLayer = { "A B", "a!", "A#B", "A-B", "A.B", "A_B", "A0", "AB" };
            string[] expectedPurge = { "A-B", "A B", "a!", "A#B", "A.B", "A_B", "A0", "AB" };

            Run(session, "-LAYER", "N", string.Join(",", given));
            int beforeLayer = session.History.Count;
            Run(session, "?", Enter);
            List<string> layerRows = session
                .History.Skip(beforeLayer)
                .SkipWhile(l => !l.StartsWith("\"0\"", StringComparison.Ordinal))
                .TakeWhile(l => l.Length > 0)
                .Select(l => l.Substring(1, l.IndexOf('"', 1) - 1))
                .ToList();
            Assert.Equal(new[] { "0" }.Concat(expectedLayer), layerRows);
            Run(session, Enter);

            foreach (string name in given)
            {
                RegisterApp(session, name);
            }

            int beforePurge = session.History.Count;
            Run(session, "-PURGE", "R", "*", "N");
            List<string> purgedLines = session
                .History.Skip(beforePurge)
                .SkipWhile(l => !l.StartsWith("Deleting registered application ", StringComparison.Ordinal))
                .ToList();
            Assert.Equal(
                expectedPurge
                    .Select(n => "Deleting registered application \"" + n + "\".")
                    .Concat(new[] { "8 registered applications deleted." }),
                purgedLines
            );
        }

        [Fact]
        public void PurgeRegapps_OrdersHyphensApostrophesSpacesDigitsCaseAndUnderscoresAsAutoCadDoes()
        {
            // Measured in AutoCAD 2021 (accoreconsole): exact -PURGE R order across apostrophes, hyphens, spaces,
            // ASCII punctuation, '+', digits, case, underscores and prefixes.
            string[] expected =
            {
                "'A",
                "-A",
                "!A",
                "#A",
                "$A",
                "%A",
                "&A",
                "(A",
                ")A",
                ".A",
                "@A",
                "[A",
                "]A",
                "^A",
                "_A",
                "{A",
                "}A",
                "~A",
                "+A",
                "0",
                "01",
                "1",
                "10",
                "2",
                "9",
                "A''B",
                "A'-B",
                "A'B",
                "A-'B",
                "A--B",
                "A- B",
                "A-1",
                "A-2",
                "A-A",
                "a-a1",
                "A-B",
                "a-b-c",
                "a-bc",
                "A-C",
                "A -B",
                "A  B",
                "A 1",
                "A A",
                "a a1",
                "A B",
                "a b c",
                "a bc",
                "A C",
                "A$B",
                "A.B",
                "A_1",
                "a_a1",
                "A_B",
                "A+B",
                "A0",
                "A1",
                "A10",
                "A2",
                "AA",
                "aa1",
                "AB",
                "ab-c",
                "ab c",
                "abc",
                "AC",
                "b-a",
                "B A",
                "BA",
                "co'op",
                "co-op",
                "co op",
                "co.op",
                "co_op",
                "co+op",
                "coop",
                "x",
                "x'",
                "x-",
                "x--",
                "x-a",
                "x.",
                "x_",
                "xa",
            };

            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;

            // Register in reverse order so insertion order can never mask sort bugs.
            for (int i = expected.Length - 1; i >= 0; i--)
            {
                RegisterApp(session, expected[i]);
            }

            int beforePurge = session.History.Count;
            Run(session, "-PURGE", "R", "*", "N");
            List<string> purgedLines = session
                .History.Skip(beforePurge)
                .SkipWhile(l => !l.StartsWith("Deleting registered application ", StringComparison.Ordinal))
                .ToList();
            Assert.Equal(
                expected
                    .Select(n => "Deleting registered application \"" + n + "\".")
                    .Concat(new[] { expected.Length + " registered applications deleted." }),
                purgedLines
            );
        }

        [Fact]
        public void PurgeRegapps_OrdersNonAsciiNamesAsAutoCadDoes_WithoutChangingLayerOrVplayer()
        {
            // Measured in AutoCAD 2021 (accoreconsole, LISPSYS=1, UTF-8 .lsp): -PURGE R * N sorts non-ASCII Latin
            // letters with their base ASCII letter (primary pass, then diacritic pass, e.g. ETUDE < ÉTUDE < ETUDF,
            // Ä_Auml < A_plain, EA < EÁ < ÉA < ÉÁ, ligatures Æ/Œ/ß/Þ expanded as AE/OE/SS/TH) and places non-Latin
            // scripts (Greek Ω, Cyrillic, CJK) after Latin Z.
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;

            string[] expectedPurge =
            {
                "'A",
                "-A",
                "!A",
                "_A",
                "+A",
                "0A",
                "9A",
                "A'B",
                "A-B",
                "A B",
                "A!B",
                "Ä_Auml",
                "A_plain",
                "A+B",
                "A0",
                "A9",
                "AA",
                "ÄA",
                "AB",
                "ÄB",
                "AD",
                "AE",
                "ÆA",
                "AF",
                "D",
                "Ď",
                "Đ",
                "Ð",
                "Đ_Dstroke",
                "đ_l",
                "D_plain",
                "Đ_u",
                "DA",
                "ĐA",
                "DB",
                "ĐB",
                "E",
                "É",
                "È",
                "Ê",
                "Ë",
                "Ế",
                "Ệ",
                "É_Eacute",
                "e_l",
                "é_l",
                "E_plain",
                "E_u",
                "É_u",
                "EA",
                "EÁ",
                "ÉA",
                "ÉÁ",
                "EB",
                "ÉB",
                "ETUDE",
                "ÉTUDE",
                "ETUDF",
                "EU",
                "EZ",
                "ÉZ",
                "I",
                "ı",
                "İ",
                "N",
                "NA",
                "NZ",
                "Ŋ",
                "O",
                "Ó",
                "Ò",
                "Ô",
                "Ö",
                "Ø",
                "Ơ",
                "Ớ",
                "Ö_Ouml",
                "O_plain",
                "OA",
                "ÖA",
                "OB",
                "ÖB",
                "OD",
                "OE",
                "ŒA",
                "OF",
                "S",
                "SA",
                "SR",
                "SS",
                "ßA",
                "ST",
                "ſ",
                "T",
                "TA",
                "TG",
                "TH",
                "ÞA",
                "TI",
                "Ŧ",
                "U",
                "Ú",
                "Ù",
                "Û",
                "Ü",
                "Ư",
                "Ứ",
                "ư_l",
                "U_plain",
                "Ư_u",
                "Ư_Uhorn",
                "UA",
                "ƯA",
                "UB",
                "ƯB",
                "Z_plain",
                "ZA",
                "ZB",
                "ZEBRA",
                "Α_gr",
                "ω_l",
                "Ω_Omega",
                "Ω_u",
                "ΩA",
                "ΩB",
                "А_cy",
                "Я_cy",
                "中_cj",
                "日_cj",
            };

            // Register in reverse order so the output cannot rely on insertion order.
            for (int i = expectedPurge.Length - 1; i >= 0; i--)
            {
                RegisterApp(session, expectedPurge[i]);
            }

            int beforePurge = session.History.Count;
            Run(session, "-PURGE", "R", "*", "N");
            List<string> purgedLines = session
                .History.Skip(beforePurge)
                .SkipWhile(l => !l.StartsWith("Deleting registered application ", StringComparison.Ordinal))
                .ToList();
            Assert.Equal(
                expectedPurge
                    .Select(n => "Deleting registered application \"" + n + "\".")
                    .Concat(new[] { expectedPurge.Length + " registered applications deleted." }),
                purgedLines
            );

            // -LAYER ? must remain unchanged (CompareListedNames: non-ASCII letters stay after Z by upper code point).
            string[] layerInput = { "É_Eacute", "Z_plain", "Ä_Auml", "E_plain", "A-B", "A B" };
            Run(session, "-LAYER", "N", string.Join(",", layerInput));
            int beforeLayer = session.History.Count;
            Run(session, "?", Enter);
            List<string> layerRows = session
                .History.Skip(beforeLayer)
                .SkipWhile(l => !l.StartsWith("\"0\"", StringComparison.Ordinal))
                .TakeWhile(l => l.Length > 0)
                .Select(l => l.Substring(1, l.IndexOf('"', 1) - 1))
                .ToList();
            Assert.Equal(new[] { "0", "A B", "A-B", "E_plain", "Z_plain", "Ä_Auml", "É_Eacute" }, layerRows);
            Run(session, Enter);

            // VPLAYER Ltype ? must remain unchanged (CompareListedNames).
            document.Database.LinetypeTable.Add(new DxfLinetypeTableRecord { Name = "É_LT" });
            document.Database.LinetypeTable.Add(new DxfLinetypeTableRecord { Name = "Z_LT" });
            document.Database.LinetypeTable.Add(new DxfLinetypeTableRecord { Name = "A-LT" });
            document.Database.LinetypeTable.Add(new DxfLinetypeTableRecord { Name = "A LT" });
            document.CurrentSpace = document.Spaces.Single(s => !s.IsModel);
            int beforeVpLtype = session.History.Count;
            Run(session, "VPLAYER", "L", "?", Enter, Enter);
            List<string> ltypeRows = session
                .History.Skip(beforeVpLtype)
                .SkipWhile(l => !l.StartsWith("----------------", StringComparison.Ordinal))
                .Skip(1)
                .TakeWhile(l => l.StartsWith("\"", StringComparison.Ordinal))
                .Select(l => l.Substring(1, l.IndexOf('"', 1) - 1))
                .ToList();
            Assert.Equal(new[] { "A LT", "A-LT", "Continuous", "Z_LT", "É_LT" }, ltypeRows);
        }

        #endregion

        #region CMD-21: -LAYER ?

        [Fact]
        public void LayerQuestionMark_ListsMatchingLayersWithAutoCadColumns_AndReturnsToOptionPrompt()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;

            Run(
                session,
                "-LAYER",
                "N",
                "OFF_L,FRZ_L,RGB_L,B_LOCK,DEFPOINTS,ACI_10,FRZ_OFF",
                "C",
                "1",
                "OFF_L",
                "LW",
                "0.30",
                "OFF_L",
                "OFF",
                "OFF_L",
                "C",
                "250",
                "FRZ_L",
                "LW",
                "0.00",
                "FRZ_L",
                "F",
                "FRZ_L",
                "LO",
                "FRZ_L",
                "P",
                "N",
                "FRZ_L",
                "C",
                "T",
                "255,128,0",
                "RGB_L",
                "LW",
                "1.00",
                "RGB_L",
                "C",
                "5",
                "B_LOCK",
                "LO",
                "B_LOCK",
                "C",
                "10",
                "ACI_10",
                "OFF",
                "FRZ_OFF",
                "F",
                "FRZ_OFF"
            );

            int before = session.History.Count;
            Run(session, "?");
            Assert.Equal("Enter layer name(s) to list <*>:", session.PromptText);

            Run(session, Enter);
            Assert.True(session.IsRunning);
            Assert.StartsWith("Enter an option [?/Make/Set/", session.PromptText, StringComparison.Ordinal);

            List<string> lines = session
                .History.Skip(before)
                .SkipWhile(l => !l.StartsWith("    Layer name", StringComparison.Ordinal))
                .ToList();
            Assert.Equal(
                new[]
                {
                    "    Layer name        State          Color         Linetype     Lineweight",
                    "------------------ ----------- ------------------ ------------ ------------",
                    "\"0\"                on       -P   7 (white)        \"Continuous\"   Default",
                    "\"ACI_10\"           on       -P  10                \"Continuous\"   Default",
                    "\"B_LOCK\"           on     -L-P   5 (blue)         \"Continuous\"   Default",
                    "\"DEFPOINTS\"        on            7 (white)        \"Continuous\"   Default",
                    "\"FRZ_L\"            Frozen -L   250                \"Continuous\"  0.000 mm.",
                    "\"FRZ_OFF\"          Frozen   -P   7 (white)        \"Continuous\"   Default",
                    "\"OFF_L\"            off      -P   1 (red)          \"Continuous\"  0.300 mm.",
                    "\"RGB_L\"            on       -P 255,128,0          \"Continuous\"  1.000 mm.",
                    string.Empty,
                    "Current layer: \"0\"",
                },
                lines
            );

            Run(session, Enter);
            Assert.False(session.IsRunning);
        }

        [Fact]
        public void LayerQuestionMark_FiltersWithCommaWildcards_AndSaysNoneFoundWhenNoMatch()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;

            Run(session, "-LAYER", "N", "OFF_L,OTHER_L", "OFF", "OFF_L");

            int beforeMatch = session.History.Count;
            Run(session, "?", "OFF_*,0");
            List<string> matched = session.History.Skip(beforeMatch).ToList();
            int idx0 = matched.FindIndex(l => l.StartsWith("\"0\"", StringComparison.Ordinal));
            int idxOff = matched.FindIndex(l => l.StartsWith("\"OFF_L\"", StringComparison.Ordinal));
            Assert.True(idx0 >= 0 && idxOff > idx0, "Expected \"0\" listed before \"OFF_L\".");
            Assert.DoesNotContain(matched, l => l.StartsWith("\"OTHER_L\"", StringComparison.Ordinal));

            int beforeNone = session.History.Count;
            Run(session, "?", "ZZZ*");
            List<string> none = session.History.Skip(beforeNone).ToList();
            Assert.Contains("No matching layer names found.", none);
            Assert.True(session.IsRunning);
            Assert.StartsWith("Enter an option [?/Make/Set/", session.PromptText, StringComparison.Ordinal);

            Run(session, Enter);
            Assert.False(session.IsRunning);
        }

        [Fact]
        public void PurgeRegapps_FoldsRomanianSCommaTCommaDecomposedAccentsAndFullwidthLatin_AsAutoCadDoes()
        {
            // Measured in AutoCAD 2021 (item5-regapps.txt & item5-regapps-v2.txt):
            // - Romanian Ș/ș (U+0218/U+0219) fold to S after Ş; Ț/ț (U+021A/U+021B) fold to T after Ţ.
            // - Decomposed combining accents (E + U+0301) match precomposed É (E_0 < É_0 < É_1 < É_2 < É_3 < È_4),
            //   and uncomposed combining marks on X sort between X_0 and X_9 in Windows diacritic order.
            // - Fullwidth Latin letters (U+FF21..U+FF3A, U+FF41..U+FF5A) and digits (U+FF10..U+FF19) fold to ASCII.
            //   Names that differ only in width (AA, AＡ, ＡA, ＡＡ) are left out: AutoCAD lists them in an order no sort
            //   gives (AＡ, ＡＡ, AA, ＡA, but ＡB before AB), so the presenter keeps code order among them.
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;

            string[] expected =
            {
                "0A",
                "\uFF10A",
                "1A",
                "\uFF11A",
                "A_1",
                "\uFF21_2",
                "\uFF41_3",
                "\u00C1_4",
                "A_5",
                "\uFF21_6",
                "\uFF22_1",
                "B_2",
                "\uFF42_3",
                "E_0",
                "\u00C9_0",
                "E\u0301_1",
                "\u00C9_2",
                "E\u0301_3",
                "\u00C8_4",
                "E\u0302\u0301A",
                "EB",
                "S",
                "\u015E",
                "\u0218",
                "S_01",
                "\u015A_03",
                "\u015C_04",
                "\u0160_05",
                "\u015E_06",
                "\u0218_07",
                "\u0219_08",
                "SA",
                "\u015EA",
                "\u0218A",
                "SZ",
                "\u017F_09",
                "T",
                "\u0162",
                "\u021A",
                "T_01",
                "\u0164_02",
                "\u0162_03",
                "\u021A_04",
                "\u021B_05",
                "TA",
                "\u0162A",
                "\u021AA",
                "TZ",
                "\u0166_06",
                "X_0",
                "X\u0301_0",
                "X\u0300_0",
                "X\u0307_0",
                "X\u0302_0",
                "X\u0308_0",
                "X\u030C_0",
                "X\u0306_0",
                "X\u0304_0",
                "X\u0303_0",
                "X\u030A_0",
                "X\u0328_0",
                "X\u0327_0",
                "X\u030B_0",
                "X\u0309_0",
                "X\u031B_0",
                "X\u0323_0",
                "X\u0326_0",
                "X_9",
                "ZA",
                "\uFF3AA",
            };

            // Register in reverse order so insertion order cannot satisfy the assertion.
            for (int i = expected.Length - 1; i >= 0; i--)
            {
                RegisterApp(session, expected[i]);
            }

            int beforePurge = session.History.Count;
            Run(session, "-PURGE", "R", "*", "N");
            List<string> purgedLines = session
                .History.Skip(beforePurge)
                .SkipWhile(l => !l.StartsWith("Deleting registered application ", StringComparison.Ordinal))
                .ToList();
            Assert.Equal(
                expected
                    .Select(n => "Deleting registered application \"" + n + "\".")
                    .Concat(new[] { expected.Length + " registered applications deleted." }),
                purgedLines
            );
        }

        [Fact]
        public void PurgeRegapps_FoldsGreekTonosAndDialytika_AsAutoCadDoes()
        {
            // Measured in AutoCAD 2021 (misc44-acad/greek-prompt.txt & greek-full.txt):
            // - Greek tonos/dialytika/polytonic forms fold to their base Greek letter (Α..Ω) in primary pass,
            //   then order by combining-mark weights in pass 2 (e.g. ΑA < ΆA < ΑB < ΈA, ΑA < άa < ΑB < ΈA,
            //   Α < Ά < Ὰ < Ἀ < Ἁ, Ι < Ί < Ϊ < ΐ, ΑΑ < ΑΆ < ΆΑ < ΆΆ < ΑΒ).
            // ΆA and άa collide case-insensitively in one APPID table, so test the lowercase prompt case in its own drawing.
            CadDocument lowerDoc = Blank();
            CadCommandSession lowerSession = Session(lowerDoc);
            lowerSession.Tolerance = Tolerance.Default;

            string[] promptLowerExpected = { "\u0391A", "\u03ACa", "\u0391B", "\u0388A" };

            for (int i = promptLowerExpected.Length - 1; i >= 0; i--)
            {
                RegisterApp(lowerSession, promptLowerExpected[i]);
            }

            int beforeLower = lowerSession.History.Count;
            Run(lowerSession, "-PURGE", "R", "*", "N");
            List<string> lowerPurged = lowerSession
                .History.Skip(beforeLower)
                .SkipWhile(l => !l.StartsWith("Deleting registered application ", StringComparison.Ordinal))
                .ToList();
            Assert.Equal(
                promptLowerExpected
                    .Select(n => "Deleting registered application \"" + n + "\".")
                    .Concat(new[] { promptLowerExpected.Length + " registered applications deleted." }),
                lowerPurged
            );

            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;

            string[] expected =
            {
                "\u0391", // Α
                "\u0386", // Ά
                "\u1FBA", // Ὰ
                "\u1F08", // Ἀ
                "\u1F09", // Ἁ
                "\u0391_1", // Α_1
                "\u0386_2", // Ά_2
                "\u03AC_3", // ά_3
                "\u0391\u0301_4", // Α + U+0301 _4
                "\u1F08_5", // Ἀ_5
                "\u1F09_6", // Ἁ_6
                "\u1FBA_7", // Ὰ_7
                "\u1FBB_8", // Ά_8
                "\u0391_9", // Α_9
                "\u0391A", // ΑA
                "\u0386A", // ΆA
                "\u0391B", // ΑB
                "\u0391\u0391", // ΑΑ
                "\u0391\u0386", // ΑΆ
                "\u0386\u0391", // ΆΑ
                "\u0386\u0386", // ΆΆ
                "\u0391\u0392", // ΑΒ
                "\u0392_0", // Β_0
                "\u0395A", // ΕA
                "\u0388A", // ΈA
                "\u0395B", // ΕB
                "\u0388B", // ΈB
                "\u0396A", // ΖA
                "\u0397A", // ΗA
                "\u0389A", // ΉA
                "\u0397B", // ΗB
                "\u0399", // Ι
                "\u038A", // Ί
                "\u03AA", // Ϊ
                "\u0390", // ΐ
                "\u0399_1", // Ι_1
                "\u038A_2", // Ί_2
                "\u03AA_3", // Ϊ_3
                "\u0390_4", // ΐ_4
                "\u03CA_5", // ϊ_5
                "\u0399_6", // Ι_6
                "\u0399A", // ΙA
                "\u038AA", // ΊA
                "\u03AAA", // ΪA
                "\u0390A", // ΐA
                "\u0399B", // ΙB
                "\u039AA", // ΚA
                "\u039FA", // ΟA
                "\u038CA", // ΌA
                "\u039FB", // ΟB
                "\u03A3_1", // Σ_1
                "\u03C2_2", // ς_2
                "\u03C3_3", // σ_3
                "\u03A3_4", // Σ_4
                "\u03A3A", // ΣA
                "\u03A5A", // ΥA
                "\u038EA", // ΎA
                "\u03ABA", // ΫA
                "\u03B0A", // ΰA
                "\u03A5B", // ΥB
                "\u03A9A", // ΩA
                "\u038FA", // ΏA
                "\u03A9B", // ΩB
            };

            for (int i = expected.Length - 1; i >= 0; i--)
            {
                RegisterApp(session, expected[i]);
            }

            int beforePurge = session.History.Count;
            Run(session, "-PURGE", "R", "*", "N");
            List<string> purgedLines = session
                .History.Skip(beforePurge)
                .SkipWhile(l => !l.StartsWith("Deleting registered application ", StringComparison.Ordinal))
                .ToList();
            Assert.Equal(
                expected
                    .Select(n => "Deleting registered application \"" + n + "\".")
                    .Concat(new[] { expected.Length + " registered applications deleted." }),
                purgedLines
            );
        }

        #endregion
    }
}

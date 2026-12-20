using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The user's acad.pgp: REINIT reads the file the window keeps where no support folder has one and tells the window, and
    /// the alias editor writes changes back without touching the comments and external commands of the file; and the default
    /// keys are AutoCAD 2021's (Ctrl+2 ADCENTER, Ctrl+3 TOOLPALETTES, Ctrl+4 SHEETSET, Ctrl+8 QUICKCALC, Ctrl+B, F, G, L and U
    /// the toggles, Ctrl+K HYPERLINK, Ctrl+Q QUIT).
    /// </summary>
    public sealed class PgpFileTests : IDisposable
    {
        private readonly string _folder = Path.Combine(
            Path.GetTempPath(),
            "gk-pgpfile-" + Guid.NewGuid().ToString("N")
        );

        public PgpFileTests() => Directory.CreateDirectory(_folder);

        public void Dispose() => Directory.Delete(_folder, true);

        private static Dictionary<string, string> Set(params string[] pairs)
        {
            var set = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < pairs.Length; i += 2)
            {
                set[pairs[i]] = pairs[i + 1];
            }

            return set;
        }

        private static HashSet<string> Removed(params string[] aliases) =>
            new HashSet<string>(aliases, StringComparer.OrdinalIgnoreCase);

        [Fact]
        public void TheDefaultKeys_AreAutoCad2021s_WhereThePresenterHasTheCommand()
        {
            IReadOnlyDictionary<string, string> keys = CadShortcuts.Default.Keys;

            Assert.Equal("ADCENTER", keys["Ctrl+2"]);
            Assert.Equal("TOOLPALETTES", keys["Ctrl+3"]);
            Assert.Equal("SHEETSET", keys["Ctrl+4"]);
            Assert.Equal("QUICKCALC", keys["Ctrl+8"]);
            Assert.Equal("ORTHO", keys["Ctrl+L"]);
            Assert.Equal("GRID", keys["Ctrl+G"]);
            Assert.Equal("SNAP", keys["Ctrl+B"]);
            Assert.Equal("OSNAP", keys["Ctrl+F"]);
            Assert.Equal("POLAR", keys["Ctrl+U"]);
            Assert.Equal("QUIT", keys["Ctrl+Q"]);
            Assert.Equal("HYPERLINK", keys["Ctrl+K"]);
        }

        [Fact]
        public void DrawingsAndRibbon_HaveNoDefaultKey_AndCoordsIsLeftOutForWantOfACommand()
        {
            IReadOnlyDictionary<string, string> keys = CadShortcuts.Default.Keys;

            Assert.DoesNotContain(keys, p => p.Value == "DRAWINGS" || p.Value == "RIBBON" || p.Value == "COORDS");
            Assert.False(keys.ContainsKey("Ctrl+I"));
        }

        [Fact]
        public void TheCommandsOfTheNewKeys_AreInTheRegistry_ButQuit_WhichTheWindowAdds()
        {
            CadCommandRegistry registry = CadCommandRegistry.CreateDefault();

            foreach (string command in new[] { "ADCENTER", "TOOLPALETTES", "SHEETSET", "QUICKCALC", "HYPERLINK" })
            {
                Assert.NotNull(registry.Find(command));
            }

            Assert.Null(registry.Find("QUIT"));
        }

        [Fact]
        public void Reinit_ReadsTheFileTheWindowKeeps_WhereNoSupportFolderHasOne()
        {
            string pgp = Path.Combine(_folder, "acad.pgp");
            File.WriteAllText(pgp, "QQ, *LINE\n");
            CadCommandSession session = Session(Blank());
            session.UserPgpPathSource = () => pgp;
            Assert.Null(session.Registry.Find("QQ"));

            Run(session, "REINIT");

            Assert.Equal("LINE", session.Registry.Find("QQ")?.Name);
        }

        [Fact]
        public void Reinit_TellsTheWindow_WhetherOrNotAFileIsThere()
        {
            string pgp = Path.Combine(_folder, "acad.pgp");
            CadCommandSession session = Session(Blank());
            session.UserPgpPathSource = () => pgp;
            int told = 0;
            session.PgpReloaded += (s, e) => told++;

            Run(session, "REINIT");
            Assert.Equal(1, told);

            File.WriteAllText(pgp, "QQ, *LINE\n");
            Run(session, "REINIT");
            Assert.Equal(2, told);

            Run(session, "RE-INIT", "16");
            Assert.Equal(3, told);
        }

        [Fact]
        public void TheFileTheWindowKeeps_IsReadOverTheFirstOfTheSupportFolders()
        {
            string support = Path.Combine(_folder, "support");
            Directory.CreateDirectory(support);
            File.WriteAllText(Path.Combine(support, "acad.pgp"), "QQ, *CIRCLE\nWW, *ARC\n");
            string own = Path.Combine(_folder, "acad.pgp");
            File.WriteAllText(own, "QQ, *LINE\n");
            CadDocument document = Blank();
            document.SupportFolders = new[] { support };
            CadCommandSession session = Session(document);
            session.UserPgpPathSource = () => own;

            Assert.True(CadCommands.ReloadPgp(session));

            Assert.Equal("LINE", session.Registry.Find("QQ")?.Name);
            Assert.Equal("ARC", session.Registry.Find("WW")?.Name);
            Assert.Equal(new[] { Path.Combine(support, "acad.pgp"), own }, CadPgpFile.FilesOf(new[] { support }, own));
        }

        [Fact]
        public void TheDrawingsOwnFolder_IsNotLookedInForAnAcadPgp()
        {
            string drawings = Path.Combine(_folder, "drawings");
            Directory.CreateDirectory(drawings);
            File.WriteAllText(Path.Combine(drawings, "acad.pgp"), "QQ, *CIRCLE\n");
            string elsewhere = Path.Combine(_folder, "elsewhere");
            Directory.CreateDirectory(elsewhere);
            CadDocument document = CadDocument.From(new GeometryHelper.Dxf.DxfDatabase("AC1027"), "plan.dxf");
            document.SupportFolders = new[] { elsewhere };
            CadCommandSession session = Session(document);

            CadCommands.ReloadPgp(session);

            Assert.Null(session.Registry.Find("QQ"));
        }

        [Fact]
        public void ReadingAgain_TakesBackWhatTheFileGaveAndNoLongerHolds_AndRestoresWhatItReplaced()
        {
            string pgp = Path.Combine(_folder, "acad.pgp");
            File.WriteAllText(pgp, "QQ, *LINE\nL, *CIRCLE\n");
            CadCommandSession session = Session(Blank());
            session.UserPgpPathSource = () => pgp;
            Assert.Equal("LINE", session.Registry.Find("L")?.Name);

            CadCommands.ReloadPgp(session);
            Assert.Equal("LINE", session.Registry.Find("QQ")?.Name);
            Assert.Equal("CIRCLE", session.Registry.Find("L")?.Name);

            File.WriteAllText(pgp, "WW, *ARC\n");
            CadCommands.ReloadPgp(session);

            Assert.Null(session.Registry.Find("QQ"));
            Assert.Equal("LINE", session.Registry.Find("L")?.Name);
            Assert.Equal("ARC", session.Registry.Find("WW")?.Name);

            File.Delete(pgp);
            CadCommands.ReloadPgp(session);
            Assert.Null(session.Registry.Find("WW"));
        }

        [Fact]
        public void AFileThatCannotBeRead_ChangesNothing()
        {
            string pgp = Path.Combine(_folder, "acad.pgp");
            File.WriteAllText(pgp, "QQ, *LINE\n");
            CadCommandSession session = Session(Blank());
            session.UserPgpPathSource = () => pgp;
            CadCommands.ReloadPgp(session);

            using (new FileStream(pgp, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                Assert.False(CadCommands.ReloadPgp(session));
            }

            Assert.Equal("LINE", session.Registry.Find("QQ")?.Name);
        }

        [Fact]
        public void Edit_KeepsCommentsExternalCommandsAndLinesNobodyChanged_AndAChangedLinesTrailingComment()
        {
            string[] lines =
            {
                "; my aliases",
                "NOTEPAD, START NOTEPAD, 1,*File to edit: ,",
                "L, *LINE ; the line",
                "QQ, *CIRCLE   ; the circle of mine",
                "3DX, *NOSUCHCOMMAND",
            };

            List<string> after = CadPgpFile.Edit(lines, Set("QQ", "ARC", "L", "LINE"), Removed());

            Assert.Equal(
                new[]
                {
                    "; my aliases",
                    "NOTEPAD, START NOTEPAD, 1,*File to edit: ,",
                    "L, *LINE ; the line",
                    "QQ, *ARC   ; the circle of mine",
                    "3DX, *NOSUCHCOMMAND",
                },
                after
            );
        }

        [Fact]
        public void Edit_DropsTheAliasesRemoved_AndAddsTheNewOnesInAlphabeticalOrderUnderTheUserSection()
        {
            string[] lines = { "QQ, *CIRCLE", "ZZ, *LINE" };

            List<string> after = CadPgpFile.Edit(lines, Set("mm", "MOVE", "AB", "ARC"), Removed("qq"));

            Assert.Equal("ZZ, *LINE", after[0]);
            Assert.Contains("User Defined Command Aliases", after[2]);
            Assert.Equal(new[] { "AB, *ARC", "MM, *MOVE" }, after.Skip(3));

            List<string> again = CadPgpFile.Edit(after, Set("CC", "COPY"), Removed());
            Assert.Equal(after.Concat(new[] { "CC, *COPY" }), again);
        }

        [Fact]
        public void Edit_OfNoLines_WritesAHeaderAndTheChangedAliasesAlone()
        {
            List<string> after = CadPgpFile.Edit(Array.Empty<string>(), Set("M", "MOVE", "C", "CIRCLE"), Removed());

            Assert.StartsWith("; acad.pgp", after[0]);
            Assert.Contains("User Defined Command Aliases", after[2]);
            Assert.Equal(new[] { "C, *CIRCLE", "M, *MOVE" }, after.Skip(3));
            Assert.Empty(CadPgpFile.Edit(Array.Empty<string>(), Set(), Removed("M")));
        }

        [Fact]
        public void ReadingAgain_DoesNotGiveBackWhatTheFileReplacedWhereItsCommandIsGone()
        {
            string pgp = Path.Combine(_folder, "acad.pgp");
            CadCommandSession session = Session(Blank());
            session.UserPgpPathSource = () => pgp;
            var aliases = session.Registry.Shortcuts.Aliases.ToDictionary(p => p.Key, p => p.Value);
            aliases["QQ"] = "GONECOMMAND";
            session.Registry.Shortcuts = new CadShortcuts(aliases, session.Registry.Shortcuts.Keys);
            File.WriteAllText(pgp, "QQ, *LINE\n");
            CadCommands.ReloadPgp(session);
            Assert.Equal("LINE", session.Registry.Shortcuts.Aliases["QQ"]);

            File.Delete(pgp);
            CadCommands.ReloadPgp(session);

            Assert.False(session.Registry.Shortcuts.Aliases.ContainsKey("QQ"));
        }

        [Fact]
        public void Edit_KeepsTheAliasOfAChangedLineAsItIs_WhateverItsBytes()
        {
            string alias = "\u00e4x";
            List<string> after = CadPgpFile.Edit(
                new[] { alias + ", *LINE ; c" },
                Set(alias.ToUpperInvariant(), "ARC"),
                Removed()
            );

            Assert.Equal(new[] { alias + ", *ARC ; c" }, after);
        }

        [Fact]
        public void Edit_DoesNotAddTheAliasesItIsToldNotToAdd_ButChangesALineTheyHave()
        {
            string[] lines = { "M, *COPY" };

            List<string> after = CadPgpFile.Edit(
                lines,
                Set("M", "MOVE", "C", "CIRCLE", "QQ", "ARC"),
                Removed(),
                new HashSet<string>(new[] { "M", "C" }, StringComparer.OrdinalIgnoreCase)
            );

            Assert.Equal("M, *MOVE", after[0]);
            Assert.DoesNotContain("C, *CIRCLE", after);
            Assert.Equal("QQ, *ARC", after.Last());
            Assert.Empty(
                CadPgpFile.Edit(
                    Array.Empty<string>(),
                    Set("C", "CIRCLE"),
                    Removed(),
                    new HashSet<string>(new[] { "C" }, StringComparer.OrdinalIgnoreCase)
                )
            );
        }

        [Fact]
        public void Write_MakesTheFile_ChangesItInPlace_AndLeavesItAloneWhereNothingChanges()
        {
            string path = Path.Combine(_folder, "made", "acad.pgp");

            Assert.Null(CadPgpFile.Write(path, Set("QQ", "LINE"), Removed(), null, out bool changed));
            Assert.True(changed);
            Assert.Equal("QQ, *LINE", File.ReadAllLines(path).Last());

            DateTime stamp = new DateTime(2020, 1, 2, 3, 4, 5, DateTimeKind.Utc);
            File.SetLastWriteTimeUtc(path, stamp);
            Assert.Null(CadPgpFile.Write(path, Set("QQ", "LINE"), Removed(), null, out changed));
            Assert.False(changed);
            Assert.Equal(stamp, File.GetLastWriteTimeUtc(path));

            Assert.Null(CadPgpFile.Write(path, Set(), Removed("QQ"), null, out _));
            Assert.DoesNotContain("QQ, *LINE", File.ReadAllLines(path));
        }

        [Fact]
        public void Write_KeepsAnAnsiFileByteForByte_ItsLineEndingsAndItsComments()
        {
            string path = Path.Combine(_folder, "acad.pgp");
            byte[] original = Latin1(
                "; Befehle f\u00fcr M\u00fcller\r\nL, *LINE ; Linie \u00e4\r\nQQ, *CIRCLE ; \u00dfx\r\n"
            );
            File.WriteAllBytes(path, original);

            Assert.Null(CadPgpFile.Write(path, Set("QQ", "ARC", "WW", "MOVE"), Removed(), null, out _));

            byte[] after = File.ReadAllBytes(path);
            byte[] kept = Latin1("; Befehle f\u00fcr M\u00fcller\r\nL, *LINE ; Linie \u00e4\r\nQQ, *ARC ; \u00dfx\r\n");
            Assert.Equal(kept, after.Take(kept.Length));
            string text = Latin1String(after);
            Assert.EndsWith("WW, *MOVE\r\n", text);
            Assert.DoesNotContain("\uFFFD", text, StringComparison.Ordinal);
            Assert.DoesNotContain("\n", text.Replace("\r\n", string.Empty), StringComparison.Ordinal);
        }

        [Fact]
        public void Write_KeepsAUtf8MarkAndLfLineEndings_AndAFileWithNoFinalNewline()
        {
            string path = Path.Combine(_folder, "acad.pgp");
            File.WriteAllBytes(
                path,
                new byte[] { 0xEF, 0xBB, 0xBF }
                    .Concat(new System.Text.UTF8Encoding(false).GetBytes("; M\u00fcller\nQQ, *LINE"))
                    .ToArray()
            );

            Assert.Null(CadPgpFile.Write(path, Set("QQ", "ARC"), Removed(), null, out _));

            byte[] after = File.ReadAllBytes(path);
            Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }, after.Take(3));
            string text = new System.Text.UTF8Encoding(false).GetString(after, 3, after.Length - 3);
            Assert.Equal("; M\u00fcller\nQQ, *ARC", text);
        }

        [Fact]
        public void Write_ToAFileThatCannotBeWritten_SaysWhy_AndKeepsTheOldFile()
        {
            string path = Path.Combine(_folder, "acad.pgp");
            File.WriteAllText(path, "QQ, *LINE\n");

            using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                string error = CadPgpFile.Write(path, Set("QQ", "ARC"), Removed(), null, out bool changed);
                Assert.False(string.IsNullOrEmpty(error));
                Assert.False(changed);
            }

            Assert.Equal("QQ, *LINE", File.ReadAllLines(path).Single());
        }

        private static byte[] Latin1(string text) => System.Text.Encoding.GetEncoding(28591).GetBytes(text);

        private static string Latin1String(byte[] bytes) => System.Text.Encoding.GetEncoding(28591).GetString(bytes);
    }
}

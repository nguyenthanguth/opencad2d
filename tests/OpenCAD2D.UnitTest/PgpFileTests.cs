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
        public void Reinit_TellsTheWindow_ButOnlyWhereItReadAFile()
        {
            string pgp = Path.Combine(_folder, "acad.pgp");
            CadCommandSession session = Session(Blank());
            session.UserPgpPathSource = () => pgp;
            int told = 0;
            session.PgpReloaded += (s, e) => told++;

            Run(session, "REINIT");
            Assert.Equal(0, told);

            File.WriteAllText(pgp, "QQ, *LINE\n");
            Run(session, "REINIT");
            Assert.Equal(1, told);

            Run(session, "RE-INIT", "16");
            Assert.Equal(2, told);
        }

        [Fact]
        public void ASupportFolderFile_WinsOverTheOneTheWindowKeeps()
        {
            string support = Path.Combine(_folder, "support");
            Directory.CreateDirectory(support);
            File.WriteAllText(Path.Combine(support, "acad.pgp"), "QQ, *CIRCLE\n");
            string own = Path.Combine(_folder, "acad.pgp");
            File.WriteAllText(own, "QQ, *LINE\n");
            CadDocument document = Blank();
            document.SupportFolders = new[] { support };
            CadCommandSession session = Session(document);
            session.UserPgpPathSource = () => own;

            Assert.True(CadCommands.ReloadPgp(session));

            Assert.Equal("CIRCLE", session.Registry.Find("QQ")?.Name);
            Assert.Equal(Path.Combine(support, "acad.pgp"), CadCommands.FindPgp(session));
        }

        [Fact]
        public void Edit_KeepsCommentsExternalCommandsAndLinesNobodyChanged()
        {
            string[] lines =
            {
                "; my aliases",
                "NOTEPAD, START NOTEPAD, 1,*File to edit: ,",
                "L, *LINE ; the line",
                "QQ, *CIRCLE",
                "3DX, *NOSUCHCOMMAND",
            };

            List<string> after = CadPgpFile.Edit(lines, Set("QQ", "ARC", "L", "LINE"), Removed());

            Assert.Equal(
                new[]
                {
                    "; my aliases",
                    "NOTEPAD, START NOTEPAD, 1,*File to edit: ,",
                    "L, *LINE ; the line",
                    "QQ, *ARC",
                    "3DX, *NOSUCHCOMMAND",
                },
                after
            );
        }

        [Fact]
        public void Edit_DropsTheAliasesRemoved_AndAddsTheNewOnesInAlphabeticalOrderAtTheEnd()
        {
            string[] lines = { "QQ, *CIRCLE", "ZZ, *LINE" };

            List<string> after = CadPgpFile.Edit(lines, Set("mm", "MOVE", "AB", "ARC"), Removed("qq"));

            Assert.Equal(new[] { "ZZ, *LINE", "AB, *ARC", "MM, *MOVE" }, after);
        }

        [Fact]
        public void Edit_OfNoLines_BeginsWithAComment_AndWritesEveryAliasOnce()
        {
            List<string> after = CadPgpFile.Edit(Array.Empty<string>(), Set("M", "MOVE", "C", "CIRCLE"), Removed());

            Assert.StartsWith("; acad.pgp", after[0]);
            Assert.Equal(new[] { "C, *CIRCLE", "M, *MOVE" }, after.Skip(1));
        }

        [Fact]
        public void Write_MakesTheFile_ChangesItInPlace_AndLeavesItAloneWhereNothingChanges()
        {
            string path = Path.Combine(_folder, "made", "acad.pgp");

            Assert.True(CadPgpFile.Write(path, Set("QQ", "LINE"), Removed(), out string error));
            Assert.Null(error);
            Assert.Equal("QQ, *LINE", File.ReadAllLines(path).Last());

            DateTime stamp = new DateTime(2020, 1, 2, 3, 4, 5, DateTimeKind.Utc);
            File.SetLastWriteTimeUtc(path, stamp);
            Assert.True(CadPgpFile.Write(path, Set("QQ", "LINE"), Removed(), out _));
            Assert.Equal(stamp, File.GetLastWriteTimeUtc(path));

            Assert.True(CadPgpFile.Write(path, Set(), Removed("QQ"), out _));
            Assert.DoesNotContain("QQ, *LINE", File.ReadAllLines(path));
        }

        [Fact]
        public void Write_ToAFileThatCannotBeWritten_SaysWhy_AndKeepsTheOldFile()
        {
            string path = Path.Combine(_folder, "acad.pgp");
            File.WriteAllText(path, "QQ, *LINE\n");

            using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                Assert.False(CadPgpFile.Write(path, Set("QQ", "ARC"), Removed(), out string error));
                Assert.False(string.IsNullOrEmpty(error));
            }

            Assert.Equal("QQ, *LINE", File.ReadAllLines(path).Single());
        }
    }
}

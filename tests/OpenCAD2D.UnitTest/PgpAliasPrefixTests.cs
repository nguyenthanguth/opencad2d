using System;
using System.IO;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>An acad.pgp line may name its command as a menu macro does, "A, *_ARC" or "A, *.ARC": the alias runs the command.</summary>
    public sealed class PgpAliasPrefixTests
    {
        [Theory]
        [InlineData("*_ARC")]
        [InlineData("*.ARC")]
        [InlineData("*._arc")]
        [InlineData("* _.ARC")]
        public void AnAliasOfACommandWithItsPrefix_RunsTheCommand(string target)
        {
            string folder = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);

            try
            {
                string pgp = Path.Combine(folder, "acad.pgp");
                File.WriteAllText(pgp, "QQ, " + target + "\n");
                CadCommandSession session = Session(Blank());
                session.UserPgpPathSource = () => pgp;

                Run(session, "REINIT", "QQ");

                Assert.Equal("ARC", session.Current?.Name);
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [Theory]
        [InlineData("QQ, *-LAYER", "-LAYER", 0)]
        [InlineData("QQ, *_-LAYER", "-LAYER", 0)]
        [InlineData("QQ, *_.", null, 1)]
        public void TheHyphenIsKept_AndAPrefixAloneIsNoCommand(string line, string command, int unread)
        {
            var read = CadShortcuts.ReadPgp(new[] { line }, out int refused);

            Assert.Equal(unread, refused);
            Assert.Equal(command, read.Count == 0 ? null : read[0].Value);
        }
    }
}

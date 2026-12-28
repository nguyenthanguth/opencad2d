using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The DWG files OpenCAD2D 5.1.0 saved list the start of a leader's hook line as a vertex and give no group 75: they are
    /// told by their AcDb:AppInfo, which names GeometryHelper 15.0.0 or earlier, and the hook lines are given back as they
    /// are opened. A drawing of any other writer is left as AutoCAD 2021 reads it, the last segment an elbow of its own.
    /// </summary>
    public sealed class LeaderHookOfAnOlderDwgTests : IDisposable
    {
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "c50-" + Guid.NewGuid().ToString("N"));

        public LeaderHookOfAnOlderDwgTests() => Directory.CreateDirectory(_folder);

        public void Dispose()
        {
            WaitingRoutines.EndAll();
            Directory.Delete(_folder, true);
        }

        private static CadCommandSession Start(CadDocument document = null)
        {
            if (document == null)
            {
                DxfDatabase database = CadTemplate.CreateMetric();
                DxfDimStyleTableRecord style = database.DimStyleTable[database.Dimstyle];
                style.Dimasz = database.Dimasz = 2.5;
                style.Dimtxt = database.Dimtxt = 2.5;
                style.Dimgap = database.Dimgap = 0.625;
                style.Dimtad = database.Dimtad = 0;
                style.Dimscale = database.Dimscale = 1.0;
                document = CadDocument.From(database, "leader.dxf");
            }

            return Session(document);
        }

        private static DxfLeader Leader(CadDocument document) =>
            document.ModelSpace.Block.OfType<DxfLeader>().Single(l => !l.IsErased);

        private static string Shown(DxfLeader leader) =>
            string.Join(
                " ",
                Enumerable
                    .Range(0, leader.NumVertices)
                    .Select(leader.VertexAt)
                    .Select(p => FormattableString.Invariant($"({p.X:0.###}, {p.Y:0.###})"))
            );

        // A DXF of a leader and its note as 5.1.0 wrote their DWG: the start of the hook line a vertex, no hook line said.
        private string Listed(params GeoPoint2[] points)
        {
            CadCommandSession session = Start();
            var inputs = new List<object> { "LEADER" };
            inputs.AddRange(points.Cast<object>());
            Run(session, inputs.ToArray());
            Run(session, Enter, "ABC", Enter);
            string dxf = Path.Combine(_folder, "made.dxf");
            session.Document.SaveAs(dxf);

            string[] lines = File.ReadAllLines(dxf);
            bool leader = false;

            for (int i = 0; i + 1 < lines.Length; i += 2)
            {
                string code = lines[i].Trim();
                leader = code == "0" ? lines[i + 1].Trim() == "LEADER" : leader;

                if (leader && code == "75")
                {
                    lines[i + 1] = "0";
                }
            }

            File.WriteAllLines(dxf, lines);
            return dxf;
        }

        private string Dwg(string dxf, string version = "AC1032")
        {
            string path = Path.Combine(_folder, "old-" + version + ".dwg");
            CadDocument.Open(dxf).SaveAs(path, version, null);

            if (version != "AC1015" && version != "AC1021")
            {
                // As 5.1.0 named itself; a file of this build says the release after it.
                Rewrite(path, Named(), "15.0.0.0");
            }

            return path;
        }

        // The version a file this build writes names in its AcDb:AppInfo: the library's, past the last that listed a start.
        private static string Named() => typeof(DxfDatabase).Assembly.GetName().Version.ToString();

        // Puts another text of the same length in place of one of the file's, held as UTF-16.
        private static void Rewrite(string path, string text, string by)
        {
            Assert.Equal(text.Length, by.Length);
            byte[] file = File.ReadAllBytes(path);
            byte[] sought = Encoding.Unicode.GetBytes(text);
            int at = Enumerable
                .Range(0, file.Length - sought.Length)
                .First(i => file.Skip(i).Take(sought.Length).SequenceEqual(sought));
            Encoding.Unicode.GetBytes(by).CopyTo(file, at);
            File.WriteAllBytes(path, file);
        }

        private static void MoveNote(CadCommandSession session)
        {
            DxfMText note = session.Document.ModelSpace.Block.OfType<DxfMText>().Single();
            Run(session, "MOVE", new[] { note.Handle }, Enter, P(0, 0), P(0, 10));
        }

        [Theory]
        [InlineData("AC1018")]
        [InlineData("AC1024")]
        [InlineData("AC1027")]
        [InlineData("AC1032")]
        public void ADwgOfOurOlderWriter_HasItsHookLineBack(string version)
        {
            CadDocument document = CadDocument.Open(Dwg(Listed(P(0, 0), P(20, 20)), version));

            Assert.Equal("(0, 0) (17.5, 20) (20, 20)", Shown(Leader(document)));
            Assert.True(Leader(document).HasHookLine);
            CadCommandSession session = Start(document);
            Assert.Equal(0, session.History.Count(line => line == "Regenerating model."));
            MoveNote(session);
            Assert.Equal("(0, 0) (17.5, 30) (20, 30)", Shown(Leader(document)));
        }

        [Fact]
        public void TheDrawingOpened_IsNotChanged_AndSavedAgainIsRight()
        {
            CadDocument document = CadDocument.Open(Dwg(Listed(P(0, 0), P(20, 20))));
            Assert.False(document.IsModified);

            string again = Path.Combine(_folder, "again.dwg");
            document.SaveAs(again, "AC1032", null);
            Rewrite(again, "Written by GeometryHelper", "Written by AnotherProgram");
            CadCommandSession session = Start(CadDocument.Open(again));

            // Read now as AutoCAD 2021 reads it, with no help: a hook line, its start not listed.
            Assert.True(Leader(session.Document).HasHookLine);
            Assert.Equal("(0, 0) (20, 20)", Shown(Leader(session.Document)));
            MoveNote(session);
            Assert.Equal("(0, 0) (20, 30)", Shown(Leader(session.Document)));
        }

        [Fact]
        public void ADwgSavedNow_IsNotTakenForAnOlderOne()
        {
            CadCommandSession session = Start(CadDocument.Open(Listed(P(0, 0), P(20, 20))));
            string path = Path.Combine(_folder, "now.dwg");
            session.Document.SaveAs(path, "AC1032", null);

            // The elbow as long as the arrow is the user's own: this build's writer says which vertices are a hook line's.
            Assert.False(Leader(CadDocument.Open(path)).HasHookLine);
        }

        [Fact]
        public void ADwgHeldByAProgramThatMayDeleteIt_HasItsHookLineBackToo()
        {
            string path = Dwg(Listed(P(0, 0), P(20, 20)));

            // Read through a share of its own, as the drawing is: without one for deleting, the writer could not be told.
            using var held = new FileStream(
                path,
                FileMode.Open,
                FileAccess.ReadWrite,
                FileShare.ReadWrite | FileShare.Delete,
                4096,
                FileOptions.DeleteOnClose
            );

            Assert.True(Leader(CadDocument.Open(path)).HasHookLine);
        }

        [Fact]
        public void WordsLeftOfTheLeader_HaveTheirHookLineBackToo()
        {
            CadDocument document = CadDocument.Open(Dwg(Listed(P(0, 0), P(-20, 20))));

            Assert.True(Leader(document).HasHookLine);
            CadCommandSession session = Start(document);
            MoveNote(session);
            Assert.Equal("(0, 0) (-17.5, 30) (-20, 30)", Shown(Leader(document)));
        }

        [Theory]
        [InlineData("Written by GeometryHelper", "Written by AnotherProgram")]
        [InlineData("15.0.0.0", "15.0.0.1")]
        [InlineData("AppInfoDataList", "AppInfoDataLost")]
        public void ADwgOfAnotherWriter_KeepsItsElbow(string text, string by)
        {
            string path = Dwg(Listed(P(0, 0), P(20, 20)));
            Rewrite(path, text, by);
            CadCommandSession session = Start(CadDocument.Open(path));

            Assert.Equal("(0, 0) (17.5, 20) (20, 20)", Shown(Leader(session.Document)));
            MoveNote(session);
            Assert.Equal("(0, 0) (17.5, 20) (17.5, 30) (20, 30)", Shown(Leader(session.Document)));
        }

        [Theory]
        // Longer than the arrow.
        [InlineData(15.0)]
        // Shorter than the arrow.
        [InlineData(18.5)]
        public void AnElbowNotAsLongAsTheArrow_Stays(double elbow)
        {
            CadCommandSession session = Start(CadDocument.Open(Dwg(Listed(P(0, 0), P(elbow, 20), P(20, 20)))));
            MoveNote(session);

            Assert.Equal(
                FormattableString.Invariant($"(0, 0) ({elbow}, 20) (17.5, 30) (20, 30)"),
                Shown(Leader(session.Document))
            );
        }

        [Fact]
        public void ALeaderThatDoesNotFitItsNote_Stays()
        {
            string dxf = Listed(P(0, 0), P(20, 20));
            CadDocument made = CadDocument.Open(dxf);
            DxfMText note = made.ModelSpace.Block.OfType<DxfMText>().Single();
            note.Location = new GeoPoint3(40, 20, 0);
            string path = Path.Combine(_folder, "unfit.dwg");
            made.SaveAs(path, "AC1032", null);

            Assert.Equal("(0, 0) (17.5, 20) (20, 20)", Shown(Leader(CadDocument.Open(path))));
            Assert.False(Leader(CadDocument.Open(path)).HasHookLine);
        }

        [Fact]
        public void ADwgWithoutANamedWriter_IsLeft()
        {
            CadDocument document = CadDocument.Open(Dwg(Listed(P(0, 0), P(20, 20)), "AC1015"));
            Assert.False(Leader(document).HasHookLine);
        }

        [Fact]
        public void ALeaderOfABlockDefinition_HasItsHookLineBackToo()
        {
            string dxf = Listed(P(0, 0), P(20, 20));
            CadCommandSession made = Start(CadDocument.Open(dxf));
            Run(made, "-BLOCK", "K", "0,0", "ALL", Enter);
            string path = Path.Combine(_folder, "block.dwg");
            made.Document.SaveAs(path, "AC1032", null);
            Rewrite(path, Named(), "15.0.0.0");

            CadDocument document = CadDocument.Open(path);

            Assert.True(document.Database.BlockTable["K"].OfType<DxfLeader>().Single().HasHookLine);
        }
    }
}

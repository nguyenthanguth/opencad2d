using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// COPYCLIP, CUTCLIP, WBLOCK, INSERT of a drawing, xref Bind and REFEDIT of a reference tell their copy's progress and are
    /// stopped by Esc within it, the drawing, the Clipboard and the file left as they were; and the copy made so is the copy
    /// made as before.
    /// </summary>
    public sealed class LongCopiesC61Tests : IDisposable
    {
        private const int Lines = 3000;

        private readonly string _folder = Path.Combine(Path.GetTempPath(), "c61-" + Guid.NewGuid().ToString("N"));

        public LongCopiesC61Tests()
        {
            Directory.CreateDirectory(_folder);
        }

        public void Dispose() => Directory.Delete(_folder, true);

        private static DxfDatabase Many()
        {
            var database = new DxfDatabase("AC1032");

            for (int i = 0; i < Lines; i++)
            {
                database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, i, 0), new GeoPoint3(10, i + 0.5, 0)));
            }

            return database;
        }

        private static string[] All(CadDocument document) =>
            document.ModelSpace.Block.Where(e => !e.IsErased).Select(e => e.Handle).ToArray();

        private string Source(string name)
        {
            string path = Path.Combine(_folder, name + ".dxf");
            Many().Save(path);
            return path;
        }

        // A session whose meters are asked at every step; Esc goes down once a meter shows a percent within the range.
        private static CadCommandSession Watched(CadDocument document, int from, int to, List<int> seen)
        {
            CadCommandSession session = Session(document);
            int now = 0;
            session.Progress.Clock = () => now += 100;
            session.Progress.CancelPoll = () =>
            {
                CadProgressMeter meter = session.Progress.Shown;

                if (meter == null || meter.Percent < 0)
                {
                    return false;
                }

                seen.Add(meter.Percent);
                return meter.Percent >= from && meter.Percent <= to;
            };
            return session;
        }

        private object[] Inputs(string name, CadDocument document, out string file)
        {
            string written = Path.Combine(_folder, "written-" + name + ".dxf");
            file = written;
            string[] all = All(document);

            switch (name)
            {
                case "COPYCLIP":
                case "CUTCLIP":
                    return new object[] { name, all, Enter };
                case "WBLOCK":
                    return new object[] { "-WBLOCK", written, Enter, P(0, 0), all, Enter };
                case "INSERT":
                    return new object[] { "-INSERT", Source("inserted"), P(0, 0), "1", "1", "0" };
                default:
                    throw new ArgumentException(name);
            }
        }

        [Theory]
        [InlineData("COPYCLIP")]
        [InlineData("CUTCLIP")]
        [InlineData("WBLOCK")]
        [InlineData("INSERT")]
        public void TheCopy_TellsItsProgress_AndEscWithinItLeavesEverythingAsItWas(string name)
        {
            CadDocument document = name == "INSERT" ? Blank() : CadDocument.From(Many(), "many.dxf");
            var seen = new List<int>();
            Run(Watched(document, 101, 101, seen), Inputs(name, document, out string file));
            Assert.Contains(seen, p => p > 0 && p < 30);

            // The same again, Esc pressed while the copy is being checked.
            document = name == "INSERT" ? Blank() : CadDocument.From(Many(), "many.dxf");
            object[] inputs = Inputs(name, document, out file);
            File.Delete(file);
            string before = document.Database.ToText();
            int undo = document.UndoPosition;
            CadCommandSession session = Watched(document, 1, 20, new List<int>());

            foreach (object input in inputs)
            {
                Run(session, input);

                if (session.History.Contains("*Cancel*"))
                {
                    break;
                }
            }

            Assert.Contains("*Cancel*", session.History);
            Assert.DoesNotContain(session.History, line => line.Contains("*Error*"));
            Assert.Null(session.Clipboard.GetData());
            Assert.False(File.Exists(file));
            Assert.Equal(Lines * (name == "INSERT" ? 0 : 1), All(document).Length);
            Assert.False(document.Database.BlockTable.Has("inserted"));

            if (name != "INSERT")
            {
                Assert.Equal(before, document.Database.ToText());
                Assert.Equal(undo, document.UndoPosition);
            }
        }

        // The reference's file, attached to a new drawing.
        private CadDocument Host()
        {
            string path = Source("ref");
            CadDocument host = CadDocument.From(new DxfDatabase("AC1032"), Path.Combine(_folder, "host.dxf"), true);
            Run(Session(host), "-XREF", "A", path, P(0, 0), Enter, Enter, Enter);
            Assert.True(host.Database.BlockTable.Has("ref"));
            return host;
        }

        [Fact]
        public void XrefBind_HearsEsc_AndBindsNothing()
        {
            CadDocument host = Host();
            CadCommandSession session = Session(host);
            session.Progress.CancelPoll = () => session.Progress.Shown?.Label == "Binding xrefs";
            int now = 0;
            session.Progress.Clock = () => now += 100;

            Run(session, "-XREF", "B", "ref");

            Assert.Contains("*Cancel*", session.History);
            Assert.True(host.Database.BlockTable["ref"].IsFromExternalReference);
        }

        [Fact]
        public void RefEditOfAReference_TellsItsProgress_AndEscLeavesItClosed()
        {
            CadDocument host = Host();
            string before = host.Database.ToText();
            CadCommandSession session = Watched(host, 1, 40, new List<int>());

            Run(session, "-REFEDIT", P(5, 0.25), "O", "A");

            Assert.Contains("*Cancel*", session.History);
            Assert.Null(host.RefEdit);
            Assert.Equal(before, host.Database.ToText());
        }

        // A drawing of what a copy follows from one object to another: a block with an attribute, a LEADER and the MTEXT it
        // points at, a dimension tied to a line, an associative hatch about a circle, a group.
        private static CadDocument Rich()
        {
            CadDocument document = CadDocument.From(
                new DxfDatabase("AC1032") { Insunits = DxfUnits.Millimeters },
                "rich.dxf"
            );
            Run(
                Session(document),
                "LINE",
                P(0, 0),
                P(100, 0),
                Enter,
                "CIRCLE",
                P(50, 50),
                "10",
                "DIMLINEAR",
                Enter,
                P(50, 0),
                P(50, -10),
                "-HATCH",
                "S",
                P(60, 50),
                Enter,
                Enter,
                "LEADER",
                P(0, 20),
                P(20, 40),
                Enter,
                "note",
                Enter,
                "-BLOCK",
                "B1",
                P(0, 0),
                new string[0],
                Enter
            );
            DxfBlockTableRecord block = new DxfBlockTableRecord { Name = "PART" };
            document.Database.BlockTable.Add(block);
            block.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(5, 5, 0)));
            document.Database.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(200, 0, 0), block));
            return document;
        }

        [Theory]
        [InlineData(false, false)]
        [InlineData(true, false)]
        [InlineData(false, true)]
        public void TheCopyWithAStop_IsTheCopyWithout(bool moved, bool leaderAlone)
        {
            CadDocument document = Rich();
            List<DxfEntity> entities = document
                .ModelSpace.Block.Where(e => !e.IsErased && (!leaderAlone || e is DxfLeader))
                .ToList();
            Assert.Contains(entities, e => e is DxfLeader);
            GeoTransform3 move = moved ? GeoTransform3.Translation(new GeoVector3(-5, -7, 0)) : null;
            var texts = new List<string>();
            var counts = new List<int>();

            foreach (double share in new[] { 0.0, 1.0 })
            {
                var into = new DxfDatabase("AC1032");
                var seen = new List<int>();
                CadCommandSession session = Watched(document, 101, 101, seen);

                using (session.Progress.Start("Copying", "objects", true).MakeCurrent())
                {
                    CadBodies.Clone(
                        document.Database,
                        entities,
                        into.ModelSpace,
                        move,
                        true,
                        share,
                        out IReadOnlyList<DxfEntity> brought
                    );
                    counts.Add(brought.Count);
                }

                // The dates and the GUIDs of a new drawing differ from one to the next: the objects are what is compared.
                string text = into.ToText();
                texts.Add(text.Substring(text.IndexOf("\nCLASSES\n", StringComparison.Ordinal)));
            }

            Assert.Equal(counts[0], counts[1]);
            Assert.Equal(texts[0], texts[1]);
        }
    }
}

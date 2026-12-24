using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    public partial class ConstraintsCarriedByCopiesTests
    {
        // A line 50 long under a horizontal constraint and a length d1, and one of 25 above it, parallel to it and d2 = d1/2 long.
        private static CadDocument Two(out string lower, out string upper, string form = "1", string version = "AC1027")
        {
            CadDocument document =
                version == "AC1027" ? Blank() : CadDocument.From(new DxfDatabase(version), "two.dxf");
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(session, "CCONSTRAINTFORM", form);
            Run(session, "LINE", P(0, 0), P(50, 0), Enter);
            Run(session, "LINE", P(0, 20), P(25, 20), Enter);
            lower = LineAt(document, 0, 0).Handle;
            upper = LineAt(document, 0, 20).Handle;
            Run(session, "GCHORIZONTAL", P(10, 0));
            Run(session, "GCPARALLEL", P(10, 0), P(10, 20));
            Run(session, "DCHORIZONTAL", P(0, 0), P(50, 0), P(25, -10), Enter);
            Run(session, "DCHORIZONTAL", P(0, 20), P(25, 20), P(12, 30), "d1/2");
            return document;
        }

        private static DxfLine LineAt(CadDocument document, double x, double y) =>
            Assert.Single(document.ModelSpace.Block.OfType<DxfLine>(), l =>
                !l.IsErased && l.StartPoint.IsEqualTo(new GeoPoint3(x, y, 0), Tolerance.Default)
            );

        private static List<DxfDimension> Dimensions(DxfBlockTableRecord block) =>
            block.OfType<DxfDimension>().Where(d => !d.IsErased).ToList();

        private static string Named(CadConstraintSet set) =>
            string.Join(
                " ",
                set.Parameters.Select(p => p.Name + "=" + p.Expression).OrderBy(n => n, StringComparer.Ordinal)
            );

        private static string Kinds(CadConstraintSet set) =>
            string.Join(" ", set.Geometric.Select(g => g.Kind.ToString()).OrderBy(n => n, StringComparer.Ordinal));

        // The drawing "host" placing the drawing given as an external reference at (1000, 0), both in the folder.
        private static CadCommandSession Hosted(
            CadDocument site,
            string folder,
            double x = 1.0,
            double y = 1.0,
            double turn = 0.0
        )
        {
            Directory.CreateDirectory(folder);
            site.Database.Save(Path.Combine(folder, "site.dxf"));
            DxfDatabase host = CadTemplate.CreateMetric();
            var insert = new DxfBlockReference(new GeoPoint3(1000, 0, 0), host.AttachXref(".\\site.dxf", "SITE"));
            insert.ScaleFactors = new GeoVector3(x, y, Math.Abs(x));
            insert.Rotation = turn;
            host.ModelSpace.AppendEntity(insert);
            host.Save(Path.Combine(folder, "host.dxf"));
            CadCommandSession session = Session(CadDocument.Open(Path.Combine(folder, "host.dxf")));
            session.Tolerance = Tolerance.Default;
            return session;
        }

        private static CadDocument Site(string folder) =>
            CadDocument.From(DxfDatabase.Open(Path.Combine(folder, "site.dxf")), "site.dxf");

        private static void InFolder(Action<string> test)
        {
            string folder = Path.Combine(Path.GetTempPath(), "constraints-carried-" + Guid.NewGuid().ToString("N"));

            try
            {
                test(folder);
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        // AutoCAD 2021: the block defined again holds the group and the length of the new line, the old ones gone.
        [Fact]
        public void BlockDefinedAgain_HoldsTheConstraintsOfTheNewObjects_AndNoneOfTheOld()
        {
            CadDocument document = Two(out string lower, out string upper, "0");
            CadCommandSession session = Session(document);
            Run(session, "-BLOCK", "B", P(0, 0), new[] { lower, upper }, Enter);
            Run(session, "LINE", P(200, 0), P(270, 0), Enter);
            Run(session, "GCHORIZONTAL", P(210, 0));
            Run(session, "DCHORIZONTAL", P(200, 0), P(270, 0), P(235, -10), Enter);
            string line = LineAt(document, 200, 0).Handle;
            string before = document.Database.ToText();

            Run(session, "-BLOCK", "B", "Y", P(200, 0), new[] { line }, Enter);

            AssertCarried70(document);
            Assert.True(document.Undo());
            Assert.Equal(before, document.Database.ToText());
            Assert.True(document.Redo());
            AssertCarried70(document);

            void AssertCarried70(CadDocument held)
            {
                CadConstraintSet set = Set(held, "B");
                Assert.Equal("Horizontal", Kinds(set));
                Assert.Equal("d1", Assert.Single(set.Dimensional).Name);
                Assert.Equal(70.0, Assert.Single(set.Parameters).Value, 6);
                Assert.Single(Dimensions(held.Database.BlockTable["B"]));
            }
        }

        // AutoCAD 2021: -INSERT "two=two.dwg" gives the block its group, d1 and d2 = d1/2 once more, under the same names.
        [Fact]
        public void InsertOfAFileThatDefinesItsBlockAgain_KeepsTheConstraintsUnderTheirNames()
        {
            InFolder(folder =>
            {
                Directory.CreateDirectory(folder);
                string file = Path.Combine(folder, "two.dxf");
                Two(out _, out _).Database.Save(file);
                CadDocument document = Blank();
                CadCommandSession session = Session(document);
                Run(session, "-INSERT", file, P(0, 0), "1", "1", "0");

                Run(session, "-INSERT", "two=" + file, "Y", P(0, 100), "1", "1", "0");

                CadConstraintSet set = Set(document, "two");
                Assert.Equal("Horizontal Parallel", Kinds(set));
                Assert.Equal("d1=50 d2=d1/2", Named(set));
                Assert.Equal(2, Dimensions(document.Database.BlockTable["two"]).Count);
            });
        }

        // AutoCAD 2021 leaves a constraint dimension whose geometry is not blocked where it is, constraint and all.
        [Fact]
        public void BlockWithTheDimensionOfAnotherLine_LeavesThatDimensionInTheDrawing()
        {
            CadDocument document = Two(out string lower, out _, "0");
            CadCommandSession session = Session(document);
            string other = Set(document, "*Model_Space").Dimensional.Single(d => d.Name == "d2").DimensionHandle;

            Run(session, "-BLOCK", "B", P(0, 0), new[] { lower, other }, Enter);

            Assert.Equal("d1", Assert.Single(Set(document, "B").Dimensional).Name);
            Assert.Single(Dimensions(document.Database.BlockTable["B"]));
            Assert.Equal(other, Assert.Single(Dimensions(document.ModelSpace.Block)).Handle);
            Assert.Equal("d2", Assert.Single(Set(document, "*Model_Space").Dimensional).Name);
        }

        // AutoCAD 2021 discarded the DXF ("Invalid Block Name:*D2") that had the picture of a dynamic length after its block.
        [Fact]
        public void ThePictureOfADynamicLengthOfABlock_IsWrittenBeforeTheBlock()
        {
            InFolder(folder =>
            {
                CadDocument document = Two(out string lower, out _, "0");
                CadCommandSession session = Session(document);
                Run(session, "-BLOCK", "B", P(0, 0), new[] { lower }, Enter);
                string before = document.Database.ToText();
                Directory.CreateDirectory(folder);
                string path = Path.Combine(folder, "b.dxf");

                CadDrawingFile.Save(document.Database, path);

                Assert.Equal(before, document.Database.ToText());
                CadDocument read = CadDocument.Open(path);
                DxfDimension length = Assert.Single(Dimensions(read.Database.BlockTable["B"]));
                Assert.Equal("*ADSK_CONSTRAINTS", length.Layer);
                Assert.NotEmpty(length.DimBlock);
                Assert.Equal("d1", Assert.Single(Set(read, "B").Dimensional).Name);
                Assert.Equal("d2", Assert.Single(Set(read, "*Model_Space").Dimensional).Name);
                string[] lines = File.ReadAllLines(path).Select(l => l.Trim()).ToArray();
                int section = Array.IndexOf(lines, "BLOCKS");
                int picture = Array.IndexOf(lines, length.DimBlock.Name, section);
                Assert.InRange(picture, section, Array.IndexOf(lines, "B", section));
            });
        }

        // One of the two lines edited: the other and what ties them stay in the file, and no dimension is there twice.
        [Theory]
        [InlineData(0.0)]
        [InlineData(20.0)]
        public void RefeditOfOneConstrainedLine_KeepsTheConstraintsOfTheOthersInTheFile(double y)
        {
            InFolder(folder =>
            {
                CadCommandSession session = Hosted(Two(out _, out _), folder);

                Run(session, "REFEDIT", P(1025, 0), "N", P(1020, y), Enter, Enter);
                Assert.Single(session.Document.ModelSpace.Block.OfType<DxfLine>());
                Assert.Single(Dimensions(session.Document.ModelSpace.Block));
                Run(session, "REFCLOSE", "S");

                CadConstraintSet set = Set(Site(folder), "*Model_Space");
                Assert.Equal("Horizontal Parallel", Kinds(set));
                Assert.Equal("d1=50 d2=d1/2", Named(set));
                Assert.Equal(2, set.Dimensional.Count);
                Assert.Equal(2, Dimensions(Site(folder).ModelSpace.Block).Count);
                AssertNone(session.Document);
                Assert.Empty(Set(session.Document, "*Model_Space").Parameters);
            });
        }

        // The upper line, left in the file, is horizontal and parallel to the one turned: no place meets both, so nothing is
        // saved, and the edit stays open to be put right.
        [Fact]
        public void RefeditThatNoPlaceInTheFileMeets_IsNotSaved_AndStaysOpen()
        {
            InFolder(folder =>
            {
                CadDocument site = Blank();
                CadCommandSession made = Session(site);
                made.Tolerance = Tolerance.Default;
                Run(made, "LINE", P(0, 0), P(50, 0), Enter);
                Run(made, "LINE", P(0, 20), P(25, 20), Enter);
                Run(made, "GCPARALLEL", P(10, 0), P(10, 20));
                Run(made, "GCHORIZONTAL", P(10, 20));
                Assert.Equal("Horizontal Parallel", Kinds(Set(site, "*Model_Space")));
                CadCommandSession session = Hosted(site, folder);
                byte[] before = File.ReadAllBytes(Path.Combine(folder, "site.dxf"));
                Run(session, "REFEDIT", P(1025, 0), "N", P(1020, 0), Enter, Enter);
                string line = LineAt(session.Document, 1000, 0).Handle;
                Run(session, "ROTATE", new[] { line }, Enter, P(1000, 0), "30");

                Run(session, "REFCLOSE", "S");

                Assert.Contains(CadConstraints.CannotSatisfy, string.Join(" ", session.History));
                Assert.Equal(before, File.ReadAllBytes(Path.Combine(folder, "site.dxf")));
                Assert.NotNull(session.Document.RefEdit);
                Assert.NotNull(session.Document.FindEntity(line));
                Run(session, "REFCLOSE", "D");
                Assert.Null(session.Document.RefEdit);
                Assert.Equal(before, File.ReadAllBytes(Path.Combine(folder, "site.dxf")));
            });
        }

        // The dimensions stand on the layer *ADSK_CONSTRAINTS as they are made, a name no layer of the session can be given.
        [Theory]
        [InlineData("A")]
        [InlineData("N")]
        public void RefeditOfLinesWithDynamicDimensions_IsMade_AndKeepsTheirLayer(string nesting)
        {
            InFolder(folder =>
            {
                CadCommandSession session = Hosted(Two(out _, out _, "0"), folder);
                object[] rest = nesting == "N" ? new object[] { P(1020, 0), Enter, Enter } : new object[0];

                Run(
                    session,
                    new object[] { "REFEDIT", P(1025, 0), nesting }
                        .Concat(rest)
                        .ToArray()
                );
                string line = LineAt(session.Document, 1000, 0).Handle;
                Run(session, "MOVE", new[] { line }, Enter, P(0, 0), P(0, -5));
                Run(session, "REFCLOSE", "S");

                AssertNone(session.Document);
                Assert.False(session.Document.Database.LayerTable.Has("*ADSK_CONSTRAINTS"));
                CadConstraintSet set = Set(Site(folder), "*Model_Space");
                Assert.Equal("Horizontal Parallel", Kinds(set));
                Assert.Equal("d1=50 d2=d1/2", Named(set));
                Assert.All(set.Dimensional, d => Assert.True(d.Dynamic));
                Assert.All(Dimensions(Site(folder).ModelSpace.Block), d => Assert.Equal("*ADSK_CONSTRAINTS", d.Layer));
                Assert.Equal(-5.0, LineAt(Site(folder), 0, -5).EndPoint.Y, 6);
            });
        }

        // d1 changed to 80 in the working set takes d2 = d1/2, which was not taken, to 40 in the file.
        [Fact]
        public void RefeditThatChangesALength_TakesTheObjectsOfTheFileTiedToItAlong()
        {
            InFolder(folder =>
            {
                CadCommandSession session = Hosted(Two(out _, out _), folder);
                Run(session, "REFEDIT", P(1025, 0), "N", P(1020, 0), Enter, Enter);

                Run(session, "-PARAMETERS", "Edit", "d1", "80");
                Run(session, "REFCLOSE", "S");

                CadDocument file = Site(folder);
                Assert.Equal(80.0, LineAt(file, 0, 0).EndPoint.X, 6);
                Assert.Equal(40.0, LineAt(file, 0, 20).EndPoint.X, 6);
                Assert.Equal("d1=80 d2=d1/2", Named(Set(file, "*Model_Space")));
            });
        }

        // d1 went with its line; d2 = d1/2 keeps its expression, and d1 its value, as an erase in the file itself leaves them.
        [Fact]
        public void RefeditThatErasesALine_LeavesTheLengthThatReadsItsOwn()
        {
            InFolder(folder =>
            {
                CadCommandSession session = Hosted(Two(out _, out _), folder);
                Run(session, "REFEDIT", P(1025, 0), Enter);

                Run(session, "ERASE", new[] { LineAt(session.Document, 1000, 0).Handle }, Enter);
                Run(session, "REFCLOSE", "S");

                AssertNone(session.Document);
                Assert.Single(session.Document.ModelSpace.Block);
                CadConstraintSet set = Set(Site(folder), "*Model_Space");
                Assert.Empty(set.Geometric);
                Assert.Equal("d2", Assert.Single(set.Dimensional).Name);
                Assert.Equal("d1=50 d2=d1/2", Named(set));
                Assert.Single(Site(folder).ModelSpace.Block.OfType<DxfLine>());
            });
        }

        // A drawing of R2000 cannot be given constraints by hand, yet the copies hold theirs: the file has each once after.
        [Fact]
        public void RefeditInADrawingOfR2000_PutsEachConstraintBackOnce()
        {
            InFolder(folder =>
            {
                Hosted(Two(out _, out _), folder);
                var host = new DxfDatabase("AC1015");
                host.ModelSpace.AppendEntity(
                    new DxfBlockReference(new GeoPoint3(1000, 0, 0), host.AttachXref(".\\site.dxf", "SITE"))
                );
                host.Save(Path.Combine(folder, "host.dxf"));
                CadCommandSession session = Session(CadDocument.Open(Path.Combine(folder, "host.dxf")));
                session.Tolerance = Tolerance.Default;

                Run(session, "REFEDIT", P(1025, 0), Enter);
                Run(session, "REFCLOSE", "S");

                CadConstraintSet set = Set(Site(folder), "*Model_Space");
                Assert.Equal("Horizontal Parallel", Kinds(set));
                Assert.Equal(2, set.Dimensional.Count);
                Assert.Equal(2, Dimensions(Site(folder).ModelSpace.Block).Count);
            });
        }

        // The names of the file and the expressions that read its user parameters come back though the drawing had a d1.
        [Theory]
        [InlineData("S")]
        [InlineData("D")]
        public void Refedit_KeepsTheConstraintsOfTheDrawingItself_AndTheNamesOfTheFile(string close)
        {
            InFolder(folder =>
            {
                CadDocument site = Two(out _, out _);
                Run(Session(site), "-PARAMETERS", "New", "Wide", "7", "eXit");
                Run(Session(site), "-PARAMETERS", "Edit", "d1", "Wide*8");
                CadCommandSession session = Hosted(site, folder);
                CadDocument document = session.Document;
                Run(session, "LINE", P(0, 500), P(60, 500), Enter);
                Run(session, "GCHORIZONTAL", P(10, 500));
                Run(session, "DCHORIZONTAL", P(0, 500), P(60, 500), P(30, 480), Enter);
                string own = Assert.Single(Dimensions(document.ModelSpace.Block)).Handle;

                Run(session, "REFEDIT", P(1025, 0), Enter);
                Assert.Equal(3, Set(document, "*Model_Space").Dimensional.Count);
                Run(session, "REFCLOSE", close);

                CadConstraintSet kept = Set(document, "*Model_Space");
                Assert.Equal("Horizontal", Kinds(kept));
                Assert.Equal("d1=60", Named(kept));
                Assert.Equal(own, Assert.Single(kept.Dimensional).DimensionHandle);
                CadConstraintSet set = Set(Site(folder), "*Model_Space");
                Assert.Equal("Horizontal Parallel", Kinds(set));
                Assert.Equal("Wide=7 d1=Wide*8 d2=d1/2", Named(set));
                Assert.Equal(
                    new[] { "d1=Wide*8", "d2=d1/2" },
                    Dimensions(Site(folder).ModelSpace.Block).Select(d => d.DimensionText).OrderBy(t => t)
                );
            });
        }

        // A network says the highest index its actions have had before how many it lists: AutoCAD leaves 5 and 3 where two
        // constraints were erased. Read as the count, it kept the next constraint out of the list, and all were lost.
        [Fact]
        public void ConstraintsOfANetworkThatLostSome_AreReadAndWritten()
        {
            CadDocument made = Two(out _, out _, "0");
            string text = made.Database.ToText().Replace("\r", string.Empty);
            int at = text.LastIndexOf("AcDbAssocNetwork", StringComparison.Ordinal);
            string[] tail = text.Substring(at).Split('\n');
            Assert.Equal("3", tail[4].Trim());
            Assert.Equal("3", tail[6].Trim());
            tail[4] = "7";
            CadDocument document = CadDocument.From(
                DxfDatabase.Parse(text.Substring(0, at) + string.Join("\n", tail)),
                "two.dxf"
            );
            Assert.Equal("d1=50 d2=d1/2", Named(Set(document, "*Model_Space")));

            Run(Session(document), "-PARAMETERS", "Edit", "d1", "80");

            CadConstraintSet set = Set(document, "*Model_Space");
            Assert.Equal("Horizontal Parallel", Kinds(set));
            Assert.Equal("d1=80 d2=d1/2", Named(set));
            Assert.Equal(40.0, LineAt(document, 0, 20).EndPoint.X, 6);
        }

        // Scaled, the copies hold no length: the file keeps its own. A reference scaled along one axis is not edited in place.
        [Theory]
        [InlineData(2.0, 2.0, 0.0)]
        [InlineData(-1.0, 1.0, 0.0)]
        [InlineData(1.0, 1.0, 0.5)]
        [InlineData(0.5, -0.5, 2.0)]
        public void RefeditOfAReferenceScaledOrTurned_KeepsTheConstraintsOfTheFile(double x, double y, double turn)
        {
            InFolder(folder =>
            {
                CadCommandSession session = Hosted(Two(out _, out _), folder, x, y, turn);

                Run(session, "REFEDIT", P(1000 + 25 * x * Math.Cos(turn), 25 * x * Math.Sin(turn)), Enter);
                Assert.Equal(2, session.Document.ModelSpace.Block.OfType<DxfLine>().Count());
                Run(session, "REFCLOSE", "S");
                AssertNone(session.Document);
                Assert.True(LineAt(Site(folder), 0, 0).EndPoint.IsEqualTo(new GeoPoint3(50, 0, 0), Tolerance.Default));
                Assert.True(
                    LineAt(Site(folder), 0, 20).EndPoint.IsEqualTo(new GeoPoint3(25, 20, 0), Tolerance.Default)
                );

                CadConstraintSet set = Set(Site(folder), "*Model_Space");
                Assert.Equal("Horizontal Parallel", Kinds(set));
                Assert.Equal("d1=50 d2=d1/2", Named(set));
                Assert.Equal(2, set.Dimensional.Count);
                Assert.Equal(2, Dimensions(Site(folder).ModelSpace.Block).Count);
            });
        }

        // A leader edited alone brings its text, and the file has each once after.
        [Fact]
        public void RefeditOfALeaderAlone_BringsItsText_AndTheFileHoldsItOnce()
        {
            InFolder(folder =>
            {
                CadDocument site = Blank();
                Run(Session(site), "LEADER", P(0, 200), P(20, 220), Enter, "Note", Enter);
                GeoPoint3 place = Assert.Single(site.ModelSpace.Block.OfType<DxfMText>()).Location;
                CadCommandSession session = Hosted(site, folder);

                Run(session, "REFEDIT", P(1010, 210), "N", P(1010, 210), Enter, Enter);
                Assert.Equal(
                    place.X + 1000,
                    Assert.Single(session.Document.ModelSpace.Block.OfType<DxfMText>()).Location.X,
                    6
                );
                Run(session, "REFCLOSE", "S");

                DxfBlockTableRecord file = Site(folder).ModelSpace.Block;
                Assert.Equal(place.X, Assert.Single(file.OfType<DxfMText>()).Location.X, 6);
                Assert.IsType<DxfMText>(Assert.Single(file.OfType<DxfLeader>()).Annotation);
            });
        }

        // The text of a leader and the boundary of a clipped viewport, copied without being picked, go where the copy goes.
        [Fact]
        public void WhatComesAlongWithoutBeingPicked_IsMovedOnce_WithTheCopy()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Clipboard = new CadMemoryClipboard();
            Run(session, "LEADER", P(0, 200), P(20, 220), Enter, "Note", Enter);
            string leader = Assert.Single(document.ModelSpace.Block.OfType<DxfLeader>()).Handle;
            GeoPoint3 place = Assert.Single(document.ModelSpace.Block.OfType<DxfMText>()).Location;
            string file = File_("wblock-leader");

            try
            {
                Run(session, "-WBLOCK", file, Enter, P(10, 10), new[] { leader }, Enter);
                DxfMText written = Assert.Single(DxfDatabase.Open(file).ModelSpace.OfType<DxfMText>());
                Assert.Equal(place.X - 10, written.Location.X, 6);
                Assert.Equal(place.Y - 10, written.Location.Y, 6);
            }
            finally
            {
                File.Delete(file);
            }

            // -WBLOCK takes what it wrote out of the drawing.
            Assert.True(document.Undo());
            Run(session, "COPYBASE", P(0, 0), new[] { leader }, Enter);
            string before = document.Database.ToText();
            Run(session, "PASTECLIP", P(100, 0));
            Assert.Equal(
                new[] { place.X, place.X + 100 },
                document.ModelSpace.Block.OfType<DxfMText>().Select(t => Math.Round(t.Location.X, 6)).OrderBy(x => x)
            );
            Assert.True(document.Undo());
            Assert.Equal(before, document.Database.ToText());
        }

        // AutoCAD 2021 discarded a DXF of R2010 that held the group as R2013 lists it ("Premature end of object").
        [Fact]
        public void ConstraintsOfADrawingOfR2010_AreWrittenInItsLayout_AndRead()
        {
            CadDocument document = Two(out _, out _, "0", "AC1024");
            string[] lines = document.Database.ToText().Replace("\r", string.Empty).Split('\n');
            int group = Array.LastIndexOf(lines, "ACDBASSOC2DCONSTRAINTGROUP");
            int action = Array.IndexOf(lines, "AcDbAssocAction", group);
            Assert.Equal("1", lines[action + 2].Trim());

            // Each node after its class and its group, as the first layout has them.
            int node = Array.IndexOf(lines, "AcConstrainedBoundedLine", group);
            Assert.Equal("330", lines[node + 1].Trim());

            CadDocument read = CadDocument.From(DxfDatabase.Parse(document.Database.ToText()), "read.dxf");
            CadConstraintSet set = Set(read, "*Model_Space");
            Assert.Null(set.Refusal);
            Assert.Equal("Horizontal Parallel", Kinds(set));
            Assert.Equal("d1=50 d2=d1/2", Named(set));
            Run(Session(read), "-PARAMETERS", "Edit", "d1", "80");
            Assert.Equal(40.0, LineAt(read, 0, 20).EndPoint.X, 6);
        }
    }
}

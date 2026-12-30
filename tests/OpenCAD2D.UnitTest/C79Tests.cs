using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using GeometryHelper;
using GeometryHelper.Dwg;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// What the review of C76 left: a clip XCLIP or its grip turns inside out is written as AutoCAD 2021 writes one (the ring in
    /// the filter, the plain boundary and the ring again under ACAD_XREC_ROUNDTRIP of its extension dictionary), REDO writes the
    /// header as the first run did, and the variables a command's options set are told.
    /// </summary>
    public sealed class C79Tests : IDisposable
    {
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "gh-c79-" + Guid.NewGuid().ToString("N"));

        public C79Tests() => Directory.CreateDirectory(_folder);

        public void Dispose()
        {
            WaitingRoutines.EndAll();

            try
            {
                Directory.Delete(_folder, true);
            }
            catch (IOException) { }
        }

        // A block of the square 1000 by 800, inserted at (100, 50), and the session that made them.
        private static CadCommandSession Square(out CadDocument document, out string handle)
        {
            document = Blank();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(session, "LINE", P(0, 0), P(1000, 0), P(1000, 800), P(0, 800), "C");
            string[] lines = document.ModelSpace.Block.Select(e => e.Handle).ToArray();
            Run(session, "-BLOCK", "B", P(0, 0), lines, Enter);
            Run(session, "-INSERT", "B", P(100, 50), "1", "1", "0");
            handle = document.ModelSpace.Block.OfType<DxfBlockReference>().Single().Handle;
            return session;
        }

        private static void Invert(CadCommandSession session, string handle) =>
            Run(session, "XCLIP", new[] { handle }, Enter, "N", "I", "R", P(300, 200), P(600, 500));

        private static DxfSpatialFilter FilterOf(CadDocument document, string handle) =>
            ((DxfBlockReference)document.FindEntity(handle)).SpatialFilter;

        private static void AssertPoints(IReadOnlyList<GeoPoint2> expected, IReadOnlyList<GeoPoint2> actual)
        {
            Assert.Equal(expected.Count, actual.Count);

            for (int i = 0; i < expected.Count; i++)
            {
                Near(expected[i], actual[i], 1E-6);
            }
        }

        // The ring AutoCAD 2021 wrote for the rectangle (300, 200)-(600, 500) turned inside out on this reference.
        private static readonly GeoPoint2[] AcadRing =
        {
            P(300, 200),
            P(599.99996, 200),
            P(599.99996, 10),
            P(50, 10),
            P(50, 890),
            P(1150, 890),
            P(1150, 10),
            P(600, 10),
            P(600, 200),
            P(600, 500),
            P(300, 500),
        };

        private static void AssertInverted(CadDocument document, string handle, params GeoPoint2[] plain)
        {
            DxfSpatialFilter filter = FilterOf(document, handle);
            Assert.True(filter.IsInverted, "not flagged inverted");
            AssertPoints(plain, filter.InvertedBoundary);
            var record = Assert.IsType<DxfXrecord>(filter.ExtensionDictionary.GetAt("ACAD_XREC_ROUNDTRIP"));
            string[] markers = record.Data.Where(g => g.TypeCode == 102).Select(g => g.Value).ToArray();
            Assert.Equal(new[] { "ACAD_INVERTEDCLIP_ROUNDTRIP", "ACAD_INVERTEDCLIP_ROUNDTRIP_COMPARE" }, markers);
            Assert.Equal(plain.Length + filter.Points.Count, record.Data.Count(g => g.TypeCode == 10));
        }

        private static void AssertPlain(CadDocument document, string handle)
        {
            DxfSpatialFilter filter = FilterOf(document, handle);
            Assert.False(filter.IsInverted);
            Assert.True(
                filter.ExtensionDictionary == null || !filter.ExtensionDictionary.Contains("ACAD_XREC_ROUNDTRIP")
            );
        }

        [Fact]
        public void XclipInvert_WritesTheRingAndTheRoundTripAsAutoCadDoes()
        {
            CadCommandSession session = Square(out CadDocument document, out string handle);

            Invert(session, handle);

            AssertPoints(AcadRing, FilterOf(document, handle).Points);
            AssertInverted(document, handle, P(300, 200), P(600, 500));
        }

        [Fact]
        public void XclipInvert_OfAPolygon_KeepsThePolygon()
        {
            CadCommandSession session = Square(out CadDocument document, out string handle);

            Run(session, "XCLIP", new[] { handle }, Enter, "N", "I", "P", P(300, 200), P(900, 200), P(600, 700), Enter);

            AssertInverted(document, handle, P(300, 200), P(900, 200), P(600, 700));
        }

        [Fact]
        public void XclipNew_WithoutInvert_AndDelete_LeaveNoRoundTrip()
        {
            CadCommandSession session = Square(out CadDocument document, out string handle);
            Invert(session, handle);

            Run(session, "XCLIP", new[] { handle }, Enter, "N", "Y", "R", P(300, 200), P(600, 500));
            AssertPlain(document, handle);

            Run(session, "XCLIP", new[] { handle }, Enter, "N", "Y", "I", "R", P(300, 200), P(600, 500));
            AssertInverted(document, handle, P(300, 200), P(600, 500));
            Run(session, "XCLIP", new[] { handle }, Enter, "D");
            Assert.Null(FilterOf(document, handle));
        }

        [Fact]
        public void TheFlipArrow_TurnsTheRoundTripOffAndOn()
        {
            CadCommandSession session = Square(out CadDocument document, out string handle);
            Invert(session, handle);

            Assert.True(Flip(document, handle).Succeeded);
            AssertPlain(document, handle);
            Assert.Equal(2, FilterOf(document, handle).Points.Count);

            Assert.True(Flip(document, handle).Succeeded);
            AssertPoints(AcadRing, FilterOf(document, handle).Points);
            AssertInverted(document, handle, P(300, 200), P(600, 500));
        }

        private static CadEditResult Flip(CadDocument document, string handle)
        {
            IReadOnlyList<CadGrip> grips = CadGrips.Of(document.FindEntity(handle));
            int arrow = grips.Select((g, i) => (g, i)).First(p => p.g.Kind == CadGripKind.ClipFlip).i;
            return CadGrips.ClickClipFlip(document, handle, arrow);
        }

        [Fact]
        public void AVertexDragged_KeepsTheClipInvertedAndItsRectangleTwoCorners()
        {
            CadCommandSession session = Square(out CadDocument document, out string handle);
            Invert(session, handle);
            IReadOnlyList<CadGrip> grips = CadGrips.Of(document.FindEntity(handle));
            int corner = grips
                .Select((g, i) => (g, i))
                .First(p => p.g.Kind == CadGripKind.ClipVertex && p.g.Point.DistanceTo(P(300, 200)) < 1E-6)
                .i;

            CadEditResult dragged = CadGrips.Drag(document, handle, corner, P(350, 220));
            Assert.True(dragged.Succeeded, dragged.Message);

            AssertInverted(document, handle, P(350, 220), P(600, 500));
        }

        [Theory]
        [InlineData("h2010.dxf", "AC1024")]
        [InlineData("h2018.dxf", "AC1032")]
        [InlineData("h2010.dwg", "AC1024")]
        [InlineData("h2018.dwg", "AC1032")]
        public void AnInvertedClip_IsReadBackFromDxfAndDwg(string file, string version)
        {
            CadCommandSession session = Square(out CadDocument document, out string handle);
            Invert(session, handle);
            string path = Path.Combine(_folder, file);

            document.Database.Save(path, version);
            CadDocument read = CadDocument.From(
                file.EndsWith("dwg") ? DwgReader.Open(path) : DxfDatabase.Open(path),
                path
            );

            AssertInverted(read, handle, P(300, 200), P(600, 500));
            AssertPoints(AcadRing, FilterOf(read, handle).Points);
        }

        [Fact]
        public void UndoAndRedoOfAnInvertedClip_GiveTheSameDrawing()
        {
            CadCommandSession session = Square(out CadDocument document, out string handle);
            string unclipped = Text(document);
            Invert(session, handle);
            string inverted = Text(document);
            Assert.True(Flip(document, handle).Succeeded);
            string turned = Text(document);

            Assert.True(document.Undo());
            Assert.Equal(inverted, Text(document));
            AssertInverted(document, handle, P(300, 200), P(600, 500));
            Assert.True(document.Undo());
            Assert.Equal(unclipped, Text(document));
            Assert.True(document.Redo());
            Assert.Equal(inverted, Text(document));
            Assert.True(document.Redo());
            Assert.Equal(turned, Text(document));
        }

        [Fact]
        public void ACopyAndAWblock_KeepTheClipInverted()
        {
            CadCommandSession session = Square(out CadDocument document, out string handle);
            Invert(session, handle);
            string path = Path.Combine(_folder, "out.dxf");

            Run(session, "COPY", new[] { handle }, Enter, P(0, 0), P(5000, 0), Enter);
            Run(session, "-WBLOCK", path, Enter, P(0, 0), new[] { handle }, Enter);

            string copy = document.ModelSpace.Block.OfType<DxfBlockReference>().Last().Handle;
            DxfSpatialFilter copied = FilterOf(document, copy);
            Assert.True(
                copied.IsInverted,
                "copy: "
                    + copied.ExtensionDictionary?.Count
                    + " "
                    + string.Join(" ", copied.Points.Select(p => p.X + "," + p.Y))
            );
            AssertInverted(document, copy, P(300, 200), P(600, 500));
            CadDocument written = CadDocument.From(DxfDatabase.Open(path), path);
            AssertInverted(
                written,
                written.ModelSpace.Block.OfType<DxfBlockReference>().Single().Handle,
                P(300, 200),
                P(600, 500)
            );
        }

        // A block of three clipped inserts of the square (plain, turned inside out, a triangle's, switched off with planes),
        // inserted by itself. AutoCAD 2021 explodes it with each clip verbatim where the insert's scales are alike in size, to
        // 1E-12 (mirrored or turned too), and with none where they are not.
        private static CadCommandSession Holder(out CadDocument document, string x, string y, string turn)
        {
            CadCommandSession session = Square(out document, out string first);
            Invert(session, first);
            Run(session, "-INSERT", "B", P(2000, 50), "1", "1", "0");
            string second = document.ModelSpace.Block.OfType<DxfBlockReference>().Last().Handle;
            Run(session, "XCLIP", new[] { second }, Enter, "N", "P", P(2100, 300), P(2900, 300), P(2500, 700), Enter);
            Run(session, "XCLIP", new[] { second }, Enter, "C", "D", "5", "D", "-5");
            Run(session, "XCLIP", new[] { second }, Enter, "OFF");
            Run(session, "-INSERT", "B", P(4000, 50), "1", "1", "30");
            Run(session, "-BLOCK", "OUTER", P(0, 0), "ALL", Enter);
            Run(session, "-INSERT", "OUTER", P(0, 10000), x, y, turn);
            return session;
        }

        private static List<string> Clips(IEnumerable<DxfBlockReference> references) =>
            references
                .Select(r =>
                {
                    DxfSpatialFilter f = r.SpatialFilter;
                    return f == null
                        ? "none"
                        : string.Join(" ", f.Points.Select(p => p.X + "," + p.Y))
                            + " inverted "
                            + f.IsInverted
                            + " "
                            + string.Join(" ", f.InvertedBoundary.Select(p => p.X + "," + p.Y))
                            + " on "
                            + f.IsEnabled
                            + " planes "
                            + f.FrontClip
                            + " "
                            + f.BackClip
                            + " "
                            + string.Join(" ", f.WorldToClip)
                            + " "
                            + string.Join(" ", f.InverseBlockTransform);
                })
                .ToList();

        private static List<string> NestedClips(CadDocument document) =>
            Clips(document.Database.BlockTable["OUTER"].OfType<DxfBlockReference>());

        private static List<string> ModelClips(CadDocument document) =>
            Clips(document.ModelSpace.Block.OfType<DxfBlockReference>().Where(r => !r.IsErased));

        [Theory]
        [InlineData("EXPLODE", "1", "1", "0")]
        [InlineData("EXPLODE", "1", "1", "90")]
        [InlineData("EXPLODE", "2", "2", "0")]
        [InlineData("EXPLODE", "-1", "1", "0")]
        [InlineData("EXPLODE", "1", "-1", "30")]
        [InlineData("BURST", "1", "1", "45")]
        [InlineData("XPLODE", "1", "1", "45")]
        public void ExplodingABlock_KeepsTheClipsOfTheInsertsItHolds(string command, string x, string y, string turn)
        {
            CadCommandSession session = Holder(out CadDocument document, x, y, turn);
            List<string> nested = NestedClips(document);
            string outer = document.ModelSpace.Block.OfType<DxfBlockReference>().Single().Handle;
            string before = Text(document);
            Assert.Equal(2, nested.Count(c => c != "none"));

            if (command == "XPLODE")
            {
                Run(session, command, new[] { outer }, Enter, "E");
            }
            else
            {
                Run(session, command, new[] { outer }, Enter);
            }

            Assert.Equal(nested, ModelClips(document));
            string after = Text(document);
            Assert.True(document.Undo());
            Assert.Equal(before, Text(document));
            Assert.True(document.Redo());
            Assert.Equal(after, Text(document));
            Assert.Equal(nested, ModelClips(document));

            foreach (string version in new[] { "AC1024", "AC1032" })
            {
                foreach (string kind in new[] { ".dxf", ".dwg" })
                {
                    string path = Path.Combine(_folder, version + kind);
                    document.Database.Save(path, version);
                    CadDocument read = CadDocument.From(
                        kind == ".dwg" ? DwgReader.Open(path) : DxfDatabase.Open(path),
                        path
                    );
                    Assert.Equal(nested.Count(c => c != "none"), ModelClips(read).Count(c => c != "none"));
                    Assert.Equal(
                        1,
                        read.ModelSpace.Block.OfType<DxfBlockReference>()
                            .Count(r => r.SpatialFilter?.IsInverted == true)
                    );
                }
            }
        }

        [Theory]
        [InlineData("2", "3")]
        [InlineData("1.00000000001", "1")]
        public void ExplodingABlockScaledUnevenly_DropsTheClips(string x, string y)
        {
            CadCommandSession session = Holder(out CadDocument document, x, y, "0");
            string outer = document.ModelSpace.Block.OfType<DxfBlockReference>().Single().Handle;

            Run(session, "EXPLODE", new[] { outer }, Enter);

            Assert.All(ModelClips(document), c => Assert.Equal("none", c));
        }

        [Fact]
        public void ReferenceEditingTheHolder_KeepsTheClips()
        {
            CadCommandSession session = Holder(out CadDocument document, "1", "1", "0");
            List<string> nested = NestedClips(document);

            Run(session, "-REFEDIT", P(100, 10050), "O", "A", "N");
            Run(session, "REFCLOSE", "S");

            Assert.Equal(nested, NestedClips(document));
        }

        // A tool turns the clip of an external reference inside out (OpenCAD2D.Mgd's Inverted): the ring goes round what the
        // drawing holds and the rectangle stays two corners under the round trip.
        [Fact]
        public void ATool_InvertingTheClipOfAnXref_KeepsItsRectangle()
        {
            string far = Path.Combine(_folder, "far.dwg");
            DxfDatabase held = CadTemplate.CreateMetric();
            held.ModelSpace.AppendEntity(new DxfCircle(new GeoPoint3(1000, 800, 0), GeoVector3.ZAxis, 5));
            held.Save(far);
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), Path.Combine(_folder, "host.dwg"));
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(session, "-XREF", "A", far, P(100, 50), "1", "1", "0");
            string handle = document.ModelSpace.Block.OfType<DxfBlockReference>().Single().Handle;
            Run(session, "XCLIP", new[] { handle }, Enter, "N", "R", P(90, 40), P(140, 90));

            CadSpatialClips.Invert(FilterOf(document, handle), true, document);

            AssertInverted(document, handle, P(90, 40), P(140, 90));
            Assert.True(FilterOf(document, handle).Points.Max(p => p.X) >= 1105);
        }

        [Fact]
        public void AnXrefTurnedInsideOut_KeepsItsRectangle_AndBindKeepsIt()
        {
            string far = Path.Combine(_folder, "far.dwg");
            DxfDatabase held = CadTemplate.CreateMetric();
            held.ModelSpace.AppendEntity(new DxfCircle(new GeoPoint3(1000, 800, 0), GeoVector3.ZAxis, 5));
            held.Save(far);
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), Path.Combine(_folder, "host.dwg"));
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(session, "-XREF", "A", far, P(100, 50), "1", "1", "0");
            string handle = document.ModelSpace.Block.OfType<DxfBlockReference>().Single().Handle;

            Run(session, "XCLIP", new[] { handle }, Enter, "N", "I", "R", P(90, 40), P(140, 90));
            AssertInverted(document, handle, P(90, 40), P(140, 90));
            Assert.True(FilterOf(document, handle).Points.Max(p => p.X) >= 1105);

            Run(session, "-XREF", "B", "far");
            AssertInverted(document, handle, P(90, 40), P(140, 90));
        }

        // LINE, then a group that switches to a layout and writes there: REDO put $TILEMODE and $PLIMMIN in another order.
        [Theory]
        [InlineData("(setvar \"CTAB\" \"Layout1\")|ORTHOMODE|0|(if (entlast) (entdel (entlast)))")]
        [InlineData("(setvar \"CTAB\" \"Layout1\")|(if (entlast) (entdel (entlast)))")]
        [InlineData("(setvar \"CTAB\" \"Layout1\")|LINE|0,0|4,4||(setvar \"LTSCALE\" 3)")]
        [InlineData("(setvar \"CTAB\" \"Layout1\")|(setvar \"CTAB\" \"Model\")|(setvar \"INSUNITS\" 1)")]
        [InlineData("ORTHOMODE|1|(setvar \"CTAB\" \"Layout1\")|(setvar \"PSLTSCALE\" 0)")]
        public void RedoFromTheStart_WritesTheHeaderAsTheFirstRunDid(string group)
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            string start = Text(document);
            Feed(session, "LINE|0,0|10,10||UNDO|BE|" + group + "|UNDO|E");
            string end = Text(document);
            int undone = 0;

            while (document.CanUndo)
            {
                Assert.True(document.Undo());
                undone++;
            }

            Assert.Equal(start, Text(document));

            for (int i = 0; i < undone; i++)
            {
                Assert.True(document.Redo());
            }

            Assert.Equal(end, Text(document));
        }

        private static void Feed(CadCommandSession session, string lines)
        {
            foreach (string line in lines.Split('|'))
            {
                if (line.Length == 0)
                {
                    session.Enter();
                }
                else
                {
                    session.Feed(line);
                }
            }
        }

        private static string Text(CadDocument document)
        {
            var bytes = new MemoryStream();
            document.Database.Save(bytes);
            string[] lines = Encoding.UTF8.GetString(bytes.ToArray()).Replace("\r", "").Split('\n');

            for (int i = 0; i + 2 < lines.Length; i++)
            {
                string name = lines[i].Trim();

                if (name.StartsWith("$TD") || name is "$VERSIONGUID" or "$FINGERPRINTGUID" or "$HANDSEED")
                {
                    lines[i + 2] = string.Empty;
                }
            }

            return string.Join("\n", lines);
        }

        // The options of commands that set a variable, against what AutoCAD 2021 tells for the same lines (vlr-sysvar-reactor).
        [Theory]
        [InlineData("-LWEIGHT|0.5", "CELWEIGHT")]
        [InlineData("MLINE|ST|C79|0,0|10,10|", "CMLSTYLE")]
        [InlineData("DIM|LA|L79||", "DIMLAYER")]
        [InlineData("SKETCH|T|P|", "SKPOLY")]
        [InlineData("SKETCH|I|3|", "SKETCHINC")]
        [InlineData("SKETCH|L|0.4|", "SKTOLERANCE")]
        [InlineData("SPLINE|M|CV|0,0|10,10|20,0|", "SPLMETHOD")]
        [InlineData("SPLINE|M|F|K|S|0,0|10,10|20,0|", "SPLKNOTS")]
        [InlineData("EXTEND|O|S||", "TRIMEXTENDMODE")]
        [InlineData("ELEV|5|2", "ELEVATION,THICKNESS")]
        [InlineData("LIMITS|1,1|100,100", "LIMMAX,LIMMIN")]
        [InlineData("LIMITS|ON", "LIMCHECK")]
        [InlineData("BASE|5,5", "INSBASE")]
        [InlineData("FILL|OFF", "FILLMODE")]
        [InlineData("QTEXT|ON", "QTEXTMODE")]
        [InlineData("UCSICON|OFF", "UCSICON")]
        [InlineData("ATTDISP|OFF", "ATTMODE")]
        [InlineData("TRACE|3|0,0|10,0|", "TRACEWID")]
        [InlineData("WIPEOUT|F|OFF", "WIPEOUTFRAME")]
        public void AnOptionThatSetsAVariable_TellsItOnce(string typed, string names)
        {
            CadCommandSession session = WithAStyleAndALayer(out List<string> told);

            Feed(session, typed);
            session.Escape();

            Assert.Equal(names.Split(','), told);
        }

        // AutoCAD 2021 tells none of these, though the value changes.
        [Theory]
        [InlineData("OFFSET|5|")]
        [InlineData("FILLET|T|N|")]
        [InlineData("POLYGON|7|500,500|I|10")]
        [InlineData("CIRCLE|500,500|12")]
        [InlineData("DONUT|3|6|700,600|")]
        public void AnOptionAutoCadDoesNotTell_TellsNothing(string typed)
        {
            CadCommandSession session = WithAStyleAndALayer(out List<string> told);

            Feed(session, typed);
            session.Escape();

            Assert.Empty(told);
        }

        // Paper space has its own limits, elevation and insertion base: a switch of space tells none of them.
        [Fact]
        public void ASwitchOfSpace_TellsNoVariableThatEachSpaceHasOfItsOwn()
        {
            CadCommandSession session = WithAStyleAndALayer(out List<string> told);
            Feed(session, "LIMITS|1,1|100,100|ELEV|5|2|BASE|5,5");
            told.Clear();

            Feed(session, "LAYOUT|S|Layout1|LAYOUT|S|Model");

            Assert.Equal(new[] { "TILEMODE", "TILEMODE" }, told);
        }

        private static CadCommandSession WithAStyleAndALayer(out List<string> told)
        {
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric());
            CadCommandSession session = Session(document);
            Feed(
                session,
                "(progn (dictadd (cdr (assoc -1 (dictsearch (namedobjdict) \"ACAD_MLINESTYLE\"))) \"C79\" (entmakex '((0 . \"MLINESTYLE\") (100 . \"AcDbMlineStyle\") (2 . \"C79\") (70 . 0) (3 . \"\") (62 . 256) (51 . 1.5707963) (52 . 1.5707963) (71 . 2) (49 . 0.5) (62 . 256) (6 . \"BYLAYER\") (49 . -0.5) (62 . 256) (6 . \"BYLAYER\")))) (princ))"
                    + "|-LAYER|N|L79|"
            );
            var names = new List<string>();
            session.SystemVariableChanged += (s, name) => names.Add(name);
            told = names;
            return session;
        }
    }
}

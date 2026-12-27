using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The sizes of a primitive 3DSOLID in Properties and in LISP, under AutoCAD 2021's names (dumpallproperties and
    /// setpropertyvalue in accoreconsole).
    /// </summary>
    public sealed class SolidPrimitivePropertiesTests
    {
        private static CadDocument Drawing(out string[] solids)
        {
            DxfDatabase database = SolidPrimitiveSamples.Open();
            solids = database
                .ModelSpace.OfType<DxfUnknownEntity>()
                .Where(e => e.DxfName == "3DSOLID")
                .Select(e => e.Handle)
                .ToArray();
            return CadDocument.From(database, "solids.dxf");
        }

        private static DxfSolidPrimitive Primitive(CadDocument document, string handle) =>
            ((DxfUnknownEntity)document.FindEntity(handle)).GetSolidPrimitive();

        private static string Rows(CadDocument document, params string[] handles) =>
            string.Join(
                "; ",
                CadProperties
                    .Describe(document, null, handles)
                    .Groups.Where(g => g.Title == "Geometry" || g.Title == "Solid History")
                    .SelectMany(g => g.Rows)
                    .Where(r => !r.Label.StartsWith("Min") && !r.Label.StartsWith("Max"))
                    .Select(r => r.Label + "=" + r.Value)
            );

        private static CadEditResult Set(CadDocument document, string label, string value, params string[] handles) =>
            CadPropertyEditor.Set(document, handles, label, value);

        private const string History = "Show History=No; Record History=Yes";

        [Fact]
        public void TheRowsAreThoseOfTheKind()
        {
            CadDocument document = Drawing(out string[] solids);

            Assert.Equal(
                "Solid type=Box; Position X=5.0000; Position Y=10.0000; Position Z=0.0000; Length=10.0000; "
                    + "Width=20.0000; Height=30.0000; "
                    + History,
                Rows(document, solids[0])
            );
            Assert.Contains("Solid type=Cylinder; ", Rows(document, solids[1]));
            Assert.Contains("Radius=5.0000; Height=30.0000; " + History, Rows(document, solids[1]));
            Assert.Contains(
                "Base radius=10.0000; Top radius=0.0000; Height=30.0000; Sides=4",
                Rows(document, solids[2])
            );
            Assert.Contains("Base radius=8.0000; Top radius=3.0000; Height=30.0000", Rows(document, solids[3]));
            Assert.Contains("Radius=7.0000", Rows(document, solids[4]));
            Assert.Contains("Torus radius=20.0000; Tube radius=5.0000", Rows(document, solids[5]));
            Assert.Equal("History=Record", Rows(document, solids[7]));

            // Several solids: the rows they share, *VARIES* where they differ.
            string both = Rows(document, solids[0], solids[6]);
            Assert.Contains("Solid type=*VARIES*", both);
            Assert.Contains("Length=10.0000; Width=20.0000; Height=30.0000", both);
            Assert.DoesNotContain("Solid type", Rows(document, solids[0], solids[7]));
        }

        [Fact]
        public void ASizeSetIsOneUndoStepAndRedrawsTheSolid()
        {
            CadDocument document = Drawing(out string[] solids);
            string box = solids[0];
            var view = new CadCommandSession(document);
            string before = Extents(document, box);

            Assert.True(Set(document, "Length", "16", box).Succeeded);
            Assert.True(Set(document, "Position X", "105", box).Succeeded);

            Assert.Equal(16.0, Primitive(document, box).Length, 6);
            Assert.Equal("97,0,0 113,20,30", Extents(document, box));
            document.Undo();
            document.Undo();
            Assert.Equal(before, Extents(document, box));
            document.Redo();
            Assert.Equal(16.0, Primitive(document, box).Length, 6);

            Assert.True(Set(document, "Height", "40", box, solids[6]).Succeeded);
            Assert.Equal(40.0, Primitive(document, box).Height, 6);
            Assert.Equal(40.0, Primitive(document, solids[6]).Height, 6);
            document.Undo();
            Assert.Equal(30.0, Primitive(document, solids[6]).Height, 6);

            Assert.True(Set(document, "Sides", "6", solids[2]).Succeeded);
            Assert.Equal(6, Primitive(document, solids[2]).Sides);
            Assert.True(Set(document, "Show History", "Yes", box).Succeeded);
            Assert.True(Primitive(document, box).ShowHistory);
        }

        [Fact]
        public void ASizeAutoCadRefusesIsRefusedInItsWords()
        {
            CadDocument document = Drawing(out string[] solids);

            Assert.Equal("Value must be positive and nonzero.", Set(document, "Length", "-5", solids[0]).Message);
            Assert.Equal("Value must be nonzero.", Set(document, "Height", "0", solids[0]).Message);
            Assert.Equal("Value must be positive and nonzero.", Set(document, "Radius", "0", solids[1]).Message);
            Assert.True(Set(document, "Sides", "2", solids[2]).Refused);
            Assert.True(Set(document, "Height", "x", solids[0]).Refused);
            Assert.True(Set(document, "Height", "-10", solids[0]).Succeeded);
        }

        [Fact]
        public void LispReadsAndSetsBySetpropertyvalueNames()
        {
            CadDocument document = Drawing(out string[] solids);
            CadCommandSession session = Session(document);

            string Ask(string form)
            {
                int before = session.History.Count;
                session.Feed(form);
                return string.Join("\n", session.History.Skip(before + 1).Select(l => l.TrimEnd()));
            }

            string Box(string rest) => "(getpropertyvalue (handent \"" + solids[0] + "\") \"" + rest + "\")";

            Assert.Equal("\"Box\"", Ask(Box("SolidType")));
            Assert.Equal("10.0", Ask(Box("Length")));
            Assert.Equal("5.0", Ask(Box("SolidPosition/X")));
            Assert.Equal("1", Ask(Box("IsPrimitive")));
            Assert.Equal("1", Ask(Box("RecordHistory")));
            Ask("(setpropertyvalue (handent \"" + solids[0] + "\") \"Width\" 26.0)");
            Assert.Equal(26.0, Primitive(document, solids[0]).Width, 6);
            Assert.Contains(
                "ADS request error",
                Ask("(setpropertyvalue (handent \"" + solids[0] + "\") \"Width\" 0.0)")
            );
            Assert.Contains("ADS request error", Ask(Box("Radius")));
            Assert.Contains(
                "SolidType (type: AcString)  (RO)  (LocalName: Solid type) = Box",
                Ask("(dumpallproperties (handent \"" + solids[0] + "\"))")
            );
            Assert.Equal("0", Ask("(getpropertyvalue (handent \"" + solids[7] + "\") \"IsPrimitive\")"));
            Assert.Contains(
                "ADS request error",
                Ask("(getpropertyvalue (handent \"" + solids[7] + "\") \"SolidType\")")
            );
        }

        [Theory]
        [InlineData("Width", "0.0")]
        [InlineData("Height", "0.0")]
        [InlineData("Length", "-3.0")]
        public void ASizeRefusedFromLisp_LeavesNoUndoStep(string name, string value)
        {
            CadDocument document = Drawing(out string[] solids);
            CadCommandSession session = Session(document);
            session.Feed("(setq e (handent \"" + solids[0] + "\"))");
            CadUndoStep before = document.NextUndo;
            string extents = Extents(document, solids[0]);
            int from = session.History.Count;

            session.Feed("(setpropertyvalue e \"" + name + "\" " + value + ")");

            bool refused = string.Join("\n", session.History.Skip(from)).Contains("ADS request error");
            // A length below nought is taken by AutoCAD and the library (the box turns over) or refused; either way no
            // half step is left.
            if (refused)
            {
                Assert.True(
                    document.NextUndo == before || document.NextUndo.Records.Count == 0,
                    document.NextUndo?.Name
                );
                Assert.Equal(extents, Extents(document, solids[0]));
            }
            else
            {
                Assert.Equal("-3.0", value);
            }
        }

        [Fact]
        public void ASolidInABlockIsSetWhereItIs()
        {
            CadDocument document = Drawing(out string[] solids);
            CadCommandSession session = Session(document);
            Run(session, "-BLOCK", "PART", P(0, 0), new[] { solids[0] }, Enter);
            DxfBlockTableRecord block = document.Database.BlockTable["PART"];

            session.Feed("(setpropertyvalue (cdr (assoc -2 (tblsearch \"BLOCK\" \"PART\"))) \"Length\" 44.0)");

            Assert.Equal(44.0, block.OfType<DxfUnknownEntity>().Single().GetSolidPrimitive().Length, 6);
            Run(session, "-BEDIT", "PART");
            string shown = document.CurrentSpace.Block.OfType<DxfUnknownEntity>().Single().Handle;
            Assert.True(Set(document, "Width", "12", shown).Succeeded);
            Assert.Equal(12.0, Primitive(document, shown).Width, 6);
        }

        private static string Extents(CadDocument document, string handle)
        {
            GeoAabb3 box = CadSolids.BoxOf((DxfUnknownEntity)document.FindEntity(handle)).Value;
            return Point(box.Min) + " " + Point(box.Max);
        }

        private static string Point(GeoPoint3 p) =>
            System.Math.Round(p.X, 3) + "," + System.Math.Round(p.Y, 3) + "," + System.Math.Round(p.Z, 3);
    }
}

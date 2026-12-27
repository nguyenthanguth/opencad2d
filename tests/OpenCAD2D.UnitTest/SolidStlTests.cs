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
    /// <summary>STLOUT of 3D solids, with AutoCAD 2021's prompts, placing and counts of triangles; and FACETRES.</summary>
    public class SolidStlTests : IDisposable
    {
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "stl-" + Guid.NewGuid().ToString("N"));

        public SolidStlTests() => Directory.CreateDirectory(_folder);

        public void Dispose() => Directory.Delete(_folder, true);

        private string At(string file) => Path.Combine(_folder, file);

        private static CadCommandSession Start(params string[][] samples) =>
            Session(CadDocument.From(SolidSamples.Drawing(samples), "solids.dxf"));

        private static string[] Handles(CadCommandSession session) =>
            session.Document.ModelSpace.Block.Select(e => e.Handle).ToArray();

        private void Write(CadCommandSession session, string binary, string file)
        {
            Run(session, "STLOUT");
            Assert.Equal("Select solids or watertight meshes:", session.PromptText);
            Run(session, Handles(session), Enter);
            Assert.Equal("Create a binary STL file? [Yes/No] <Y>:", session.PromptText);
            Run(session, binary == null ? Enter : binary);
            Assert.StartsWith("Enter STL file name <", session.PromptText);
            Run(session, At(file));
            Assert.False(session.IsRunning);
        }

        private List<GeoPoint3> Corners(string file)
        {
            byte[] bytes = File.ReadAllBytes(At(file));
            int count = BitConverter.ToInt32(bytes, 80);
            Assert.Equal(84 + 50 * count, bytes.Length);
            var corners = new List<GeoPoint3>();

            for (int i = 0; i < count; i++)
            {
                for (int k = 0; k < 3; k++)
                {
                    int at = 96 + 50 * i + 12 * k;
                    corners.Add(
                        new GeoPoint3(
                            BitConverter.ToSingle(bytes, at),
                            BitConverter.ToSingle(bytes, at + 4),
                            BitConverter.ToSingle(bytes, at + 8)
                        )
                    );
                }
            }

            return corners;
        }

        private static string Extents(IReadOnlyList<GeoPoint3> points) =>
            FormattableString.Invariant(
                $"{points.Min(p => p.X):0.######},{points.Min(p => p.Y):0.######},{points.Min(p => p.Z):0.######} {points.Max(p => p.X):0.###},{points.Max(p => p.Y):0.###},{points.Max(p => p.Z):0.###}"
            );

        [Fact]
        public void StlOut_WritesABoxBinary_MovedUpWhereItReachesBelowNought()
        {
            CadCommandSession session = Start(SolidSamples.Box);

            Write(session, null, "box");

            List<GeoPoint3> corners = Corners("box.stl");
            Assert.Equal(12 * 3, corners.Count);
            Assert.Equal("0.000001,0.000001,0.000001 20,20,10", Extents(corners));
        }

        [Fact]
        public void StlOut_AnswerNoWritesText_AndASolidAllAboveNoughtStays()
        {
            CadCommandSession session = Start(SolidSamples.Cylinder);

            Write(session, "N", "cylinder.stl");

            string[] lines = File.ReadAllLines(At("cylinder.stl"));
            Assert.StartsWith("solid ", lines[0]);
            Assert.Equal(108, lines.Count(l => l.Trim() == "endfacet"));
            var corners = lines
                .Select(l => l.Trim().Split(' '))
                .Where(w => w[0] == "vertex")
                .Select(w => new GeoPoint3(Number(w[1]), Number(w[2]), Number(w[3])))
                .ToList();
            // X stays, from 95; Y from -5 is moved up.
            Assert.Equal("95,0.000001,0.000001 105,10,30", Extents(corners));
        }

        private static double Number(string text) =>
            double.Parse(text, System.Globalization.CultureInfo.InvariantCulture);

        [Theory]
        [InlineData("0.5", 28)]
        [InlineData("2", 55)]
        [InlineData("10", 122)]
        public void StlOut_CutsTheRimOfACylinderByFacetresAsAutoCadDoes(string facetres, int segments)
        {
            CadCommandSession session = Start(SolidSamples.Cylinder);
            Run(session, "FACETRES", facetres);

            Write(session, null, "cylinder.stl");

            // The corners at the foot of the cylinder, moved up along Y: each once, the middle of the cap none.
            List<GeoPoint3> rim = Corners("cylinder.stl")
                .Where(p =>
                    p.Z < 1e-3 && Math.Abs(new GeoPoint2(p.X, p.Y).DistanceTo(new GeoPoint2(100, 5)) - 5.0) < 1e-3
                )
                .Distinct()
                .ToList();
            Assert.Equal(segments, rim.Count);
        }

        [Fact]
        public void StlOut_TwoSolidsAreCutByTheBoxRoundBoth_AndMovedTogether()
        {
            CadCommandSession session = Start(SolidSamples.Box, SolidSamples.Cylinder);

            Write(session, null, "two.stl");

            List<GeoPoint3> corners = Corners("two.stl");
            Assert.True(corners.Count < (12 + 108) * 3);
            // The cylinder, the narrower of the two boxes, is moved along X with the box: from 105 to 115, its corners as near
            // the rim as the chord lets them lie.
            Assert.StartsWith("0.000001,0.000001,0.000001 ", Extents(corners));
            Assert.InRange(corners.Max(p => p.X), 114.8, 115.0);
            Assert.Equal(20.0, corners.Max(p => p.Y), 4);
            Assert.Equal(35.0, corners.Max(p => p.Z), 4);
        }

        [Fact]
        public void StlOut_FiltersWhatIsNoSolid_AndAsksAgainWhereNothingIsLeft()
        {
            CadCommandSession session = Start(SolidSamples.Box);
            session.Document.Database.ModelSpace.AppendEntity(
                new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(1, 0, 0))
            );
            string[] handles = Handles(session);

            Run(session, "STLOUT");
            Run(session, new[] { handles[1] }, Enter);
            Assert.Equal("1 was filtered out", session.History.Last());
            Assert.Equal("Select solids or watertight meshes:", session.PromptText);
            Run(session, handles, Enter);
            Assert.Contains("1 was filtered out", session.History);
            Assert.Equal("Create a binary STL file? [Yes/No] <Y>:", session.PromptText);
            Run(session, Esc);
            Assert.False(session.IsRunning);
        }

        [Fact]
        public void StlOut_NamesASolidThatDoesNotClose_AndWritesNoFile()
        {
            var database = new DxfDatabase("AC1032");
            var face = new DxfPolyline { Closed = true };
            face.AddVertexAt(0, new GeoPoint2(0, 0), 0.0, 0.0, 0.0);
            face.AddVertexAt(1, new GeoPoint2(60, 0), 0.0, 0.0, 0.0);
            face.AddVertexAt(2, new GeoPoint2(60, 40), 0.0, 0.0, 0.0);
            database.ModelSpace.AppendEntity(
                DxfUnknownEntity.CreateRegion(DxfRegionShape.Create(new DxfCurve[] { face }, null, Tight), database)
            );
            string text = database.ToText().Replace("\r\n", "\n");
            int at = text.IndexOf(
                "\nREGION\n",
                text.IndexOf("\nENTITIES\n", StringComparison.Ordinal),
                StringComparison.Ordinal
            );
            text = text.Substring(0, at) + "\n3DSOLID\n" + text.Substring(at + "\nREGION\n".Length);
            CadCommandSession session = Session(CadDocument.From(DxfDatabase.Parse(text), "open.dxf"));

            Write(session, null, "open.stl");

            Assert.Contains(session.History, line =>
                line.StartsWith("3DSOLID ", StringComparison.Ordinal) && line.Contains("cannot be written")
            );
            Assert.Contains("No STL file was written.", session.History);
            Assert.False(File.Exists(At("open.stl")));
        }

        [Fact]
        public void Facetres_IsOfTheDrawing_FromOneHundredthToTen_AndUTakesItBack()
        {
            CadCommandSession session = Start(SolidSamples.Box);

            Run(session, "FACETRES");
            Assert.Equal("Enter new value for FACETRES <0.5000>:", session.PromptText);
            Run(session, "0.001");
            Assert.Contains("Cannot set FACETRES to that value.", session.History);
            Assert.False(session.IsRunning);
            Run(session, "FACETRES", "11");
            Assert.Equal(0.5, session.Document.Database.Facetres);
            Run(session, "FACETRES", "10");
            Assert.Equal(10.0, session.Document.Database.Facetres);
            string path = At("fr.dwg");
            CadDrawingFile.Save(session.Document.Database, path);
            Assert.Equal(10.0, CadDrawingFile.Open(path).Facetres);
            Run(session, "U");
            Assert.Equal(0.5, session.Document.Database.Facetres);
        }
    }
}

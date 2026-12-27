using System;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// What a block reference holds as a cutter of dimensions and multilines, as AutoCAD 2021 (accoreconsole, 2026-12-27): its
    /// lines cut a multiline for TRIM and a dimension for DIMBREAK, not a dimension for TRIM; its words cut none of the three.
    /// </summary>
    public sealed class BlockWordsEdgeAcadTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        private static (CadDocument, CadCommandSession, string) Start(bool words, double y)
        {
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "edges.dxf");
            var block = new DxfBlockTableRecord { Name = "B" };
            document.Database.BlockTable.Add(block);
            block.AppendEntity(
                words
                    ? (DxfEntity)
                        new DxfDBText
                        {
                            Position = new GeoPoint3(-5, -3, 0),
                            Height = 6,
                            TextString = "HHH",
                        }
                    : new DxfLine(new GeoPoint3(0, -5, 0), new GeoPoint3(0, 5, 0))
            );
            var insert = new DxfBlockReference(new GeoPoint3(20, y, 0), block);
            document.Database.ModelSpace.AppendEntity(insert);
            CadCommandSession session = Run(Session(document), "SETVAR", "TRIMEXTENDMODE", "0");
            return (document, session, insert.Handle);
        }

        [Theory]
        [InlineData(false, 20.0)]
        [InlineData(true, 0.0)]
        public void DimbreakBreaksAtALineOfABlock_AndNotAtItsWords(bool words, double brokenAt)
        {
            (CadDocument document, CadCommandSession session, string insert) = Start(words, 20);
            Run(session, "DIMLINEAR", P(0, 0), P(100, 0), P(50, 20));
            DxfDimension made = document.ModelSpace.Block.OfType<DxfDimension>().Single();
            Run(session, "DIMBREAK", new[] { made.Handle }, new[] { insert }, Enter);

            bool broken = made
                .DimBlock.OfType<DxfLine>()
                .Any(l => Math.Abs(l.StartPoint.Y - 20) < 1e-6 && l.StartPoint.X > 19 && l.StartPoint.X < 22);
            Assert.Equal(brokenAt > 0, broken);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void TrimLeavesADimensionThatOnlyABlockCrosses(bool words)
        {
            (CadDocument document, CadCommandSession session, string insert) = Start(words, 0);
            Run(session, "DIMLINEAR", P(0, 0), P(100, 0), P(50, 20));
            Run(session, "TRIM", "T", new[] { insert }, Enter, P(8, 20), Enter);

            DxfRotatedDimension made = document.ModelSpace.Block.OfType<DxfRotatedDimension>().Single(d => !d.IsErased);
            Assert.Equal(0.0, made.XLine1Point.X, 6);
        }

        [Theory]
        [InlineData(false, 20.0)]
        [InlineData(true, 0.0)]
        public void TrimCutsAMultilineAtALineOfABlock_AndNotAtItsWords(bool words, double start)
        {
            (CadDocument document, CadCommandSession session, string insert) = Start(words, 40);
            Run(session, "CMLSCALE", "1", "MLINE", P(0, 40), P(100, 40), Enter);
            Run(session, "TRIM", "T", new[] { insert }, Enter, P(8, 40), Enter);

            // The first vertex of the one MLINE left, as the drawing writes it: its group 10 after the class marker.
            string[] text = document.Database.ToText().Split('\n').Select(l => l.Trim()).ToArray();
            int at = Array.LastIndexOf(text, "AcDbMline");
            int vertex = Array.IndexOf(text, "10", at);
            Assert.Equal(start, double.Parse(text[vertex + 1], System.Globalization.CultureInfo.InvariantCulture), 6);
        }
    }
}

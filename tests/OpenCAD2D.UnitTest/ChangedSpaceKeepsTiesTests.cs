using System;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// What is tied to objects that go to another space, measured in AutoCAD 2021's console: entmod of group 67 keeps the
    /// handle and every tie, CHSPACE scales associative arrays as SCALE does and unties a dimension parted from what it
    /// measures, and -ARRAY ties the copy of a dimension to the copy of its line.
    /// </summary>
    public class ChangedSpaceKeepsTiesTests
    {
        private sealed class Drawn
        {
            public CadDocument Document;
            public CadCommandSession Session;
            public string Line;
            public string Path;
            public string Dimension;
            public string PathArray;
            public string RectangularArray;
        }

        // Through a viewport of 1:2: a line of 50 with its length, a path array along a line of 100, a rectangular array.
        private static Drawn Draw()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            document.CurrentSpace = document.Spaces[1];
            Run(session, "MV", P(10, 10), P(210, 110));
            string viewport = All<DxfViewport>(document.CurrentSpace).Last().Handle;
            Assert.True(document.SetViewportView(viewport, P(100, 50), 200.0, "ZOOM").Succeeded);
            Assert.True(document.EnterViewport(viewport));
            Run(session, "DIMASSOC", "2", "LINE", P(0, 0), P(50, 0), Enter);
            Run(session, "DIMLINEAR", Enter, P(25, 0), P(25, -10));
            Run(session, "CIRCLE", P(0, 20), "2", "LINE", P(0, 40), P(100, 40), Enter);
            var lines = All<DxfLine>(document.ModelSpace).ToList();
            Run(
                session,
                "ARRAYPATH",
                new[] { All<DxfCircle>(document.ModelSpace).Single().Handle },
                Enter,
                new[] { lines[1].Handle },
                "eXit"
            );
            Run(session, "CIRCLE", P(0, 60), "2");
            Run(session, "ARRAYRECT", new[] { All<DxfCircle>(document.ModelSpace).Last().Handle }, Enter, "eXit");
            var inserts = All<DxfBlockReference>(document.ModelSpace).ToList();
            return new Drawn
            {
                Document = document,
                Session = session,
                Line = lines[0].Handle,
                Path = lines[1].Handle,
                Dimension = All<DxfDimension>(document.ModelSpace).Single().Handle,
                PathArray = inserts[0].Handle,
                RectangularArray = inserts[1].Handle,
            };
        }

        private static DxfDimension Dimension(Drawn drawn) => (DxfDimension)drawn.Document.FindEntity(drawn.Dimension);

        // How far up the items of an array reach.
        private static double Top(Drawn drawn, string array)
        {
            var insert = (DxfBlockReference)drawn.Document.FindEntity(array);
            return insert
                .BlockTableRecord.OfType<DxfBlockReference>()
                .Where(e => !e.IsErased)
                .Max(e => insert.BlockTransform.Transform(e.Position).Y);
        }

        private static void Move(Drawn drawn, string line, double x, double y) =>
            Run(
                drawn.Session,
                FormattableString.Invariant(
                    $"(progn (setq d (entget (handent \"{line}\"))) (entmod (subst (list 11 {x:0.0} {y:0.0} 0.0) (assoc 11 d) d)) (princ))"
                )
            );

        [Fact]
        public void Entmod_ToPaperSpace_KeepsTheHandlesAndTheTies()
        {
            Drawn drawn = Draw();
            Run(drawn.Session, "PSPACE");

            foreach (string handle in new[] { drawn.Line, drawn.Dimension, drawn.Path, drawn.PathArray })
            {
                Run(
                    drawn.Session,
                    "(progn (setq d (entget (handent \""
                        + handle
                        + "\"))) (entmod (subst (cons 67 1) (assoc 67 d) (append d (list (cons 67 1))))) (princ))"
                );
                Assert.False(drawn.Document.FindSpace(handle).IsModel);
            }

            Assert.NotNull(Dimension(drawn).DimAssoc);
            Assert.NotNull(CadArrays.TryRead(drawn.Document, drawn.PathArray));
            Move(drawn, drawn.Line, 80, 0);
            Move(drawn, drawn.Path, 0, 140);
            Assert.Equal(80.0, Dimension(drawn).Measurement, 6);
            Assert.True(Top(drawn, drawn.PathArray) > 100.0);
        }

        [Fact]
        public void ChSpace_OfEverything_KeepsTheArraysAndTheDimensionTied()
        {
            Drawn drawn = Draw();
            double before = Top(drawn, drawn.RectangularArray);

            Run(
                drawn.Session,
                "CHSPACE",
                new[] { drawn.Line, drawn.Dimension, drawn.Path, drawn.PathArray, drawn.RectangularArray },
                Enter
            );

            Assert.NotNull(Dimension(drawn).DimAssoc);
            CadAssocArray path = CadArrays.TryRead(drawn.Document, drawn.PathArray);
            Assert.False(path.PathUnlinked);
            CadAssocArray rectangular = CadArrays.TryRead(drawn.Document, drawn.RectangularArray);
            Assert.NotNull(rectangular);
            Assert.NotEqual(before, Top(drawn, drawn.RectangularArray));

            Run(drawn.Session, "U");
            Assert.NotNull(CadArrays.TryRead(drawn.Document, drawn.PathArray));
            Assert.Equal(before, Top(drawn, drawn.RectangularArray), 6);
            Assert.NotNull(Dimension(drawn).DimAssoc);
        }

        [Fact]
        public void ChSpace_OfAPathArrayWithoutItsPath_KeepsAnArrayOfItsOwnCurve()
        {
            Drawn drawn = Draw();

            Run(drawn.Session, "CHSPACE", new[] { drawn.PathArray }, Enter);

            Assert.True(CadArrays.TryRead(drawn.Document, drawn.PathArray).PathUnlinked);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void ChSpace_PartingADimensionFromItsLine_UntiesIt(bool moveTheDimension)
        {
            Drawn drawn = Draw();

            Run(drawn.Session, "CHSPACE", new[] { moveTheDimension ? drawn.Dimension : drawn.Line }, Enter);

            Assert.Contains("Dimension disassociated.", drawn.Session.History);
            Assert.Null(Dimension(drawn).DimAssoc);
            Run(drawn.Session, "U");
            Assert.NotNull(Dimension(drawn).DimAssoc);
        }

        [Fact]
        public void ArrayInTheCommandLine_TiesTheCopyOfADimensionToTheCopyOfItsLine()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "DIMASSOC", "2", "LINE", P(0, 0), P(50, 0), Enter);
            Run(session, "DIMLINEAR", Enter, P(25, 0), P(25, -10));
            string[] both = document.ModelSpace.Block.Select(e => e.Handle).ToArray();

            Run(session, "-ARRAY", both, Enter, "R", "2", "1", "50");

            DxfLine copy = All<DxfLine>(document.ModelSpace).Single(l => l.StartPoint.Y > 1.0);
            DxfDimension tied = All<DxfDimension>(document.ModelSpace).Single(d => !both.Contains(d.Handle));
            Assert.All(tied.DimAssoc.PointReferences, r => Assert.Equal(copy.Handle, r.ObjectHandle));
        }
    }
}

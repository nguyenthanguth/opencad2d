using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using GeometryHelper.UnitTest;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// COPY of a thousand dimensions in a drawing that has 10 000 pictures of dimensions already. Each copy is given a picture
    /// of its own, and AutoCAD's name for it (<c>*D10001</c>, <c>*D10002</c>, ...) was sought from <c>*D1</c> up each time, so
    /// that the thousand took 1.55 s; it is now sought from the last one given and they take 0.34 s, and the names, and the order
    /// of the pictures in the drawing, are as they were.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public class CopyAnonymousNameSpeedTests
    {
        /// <summary>
        /// A drawing of <paramref name="dimensions"/> level dimensions each drawn by a picture of its own, and
        /// <paramref name="fillers"/> more pictures (<c>*D</c> blocks) no dimension draws by.
        /// </summary>
        private static CadDocument Plan(int dimensions, int fillers, out List<string> handles)
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(session, "DLI", P(0, 0), P(100, 0), P(50, -30));
            DxfRotatedDimension first = Assert.Single(All<DxfRotatedDimension>(document.ModelSpace));
            DxfDatabase database = document.Database;
            var made = new List<DxfRotatedDimension>();

            document.ApplyEdit("plan", null, s =>
            {
                for (int i = 0; i < fillers; i++)
                {
                    database.BlockTable.Add(new DxfBlockTableRecord { Name = "*D" });
                }

                for (int i = 0; i < dimensions; i++)
                {
                    var next = (DxfRotatedDimension)first.Clone();
                    next.TransformBy(GeoTransform3.Translation(new GeoVector3(0, 60.0 * (i + 1), 0)));
                    CadCommands.CopyPicture(database, next, first.DimBlock);
                    s.Append(document.ModelSpace, next);
                    made.Add(next);
                }
            });

            handles = made.Select(d => d.Handle).ToList();
            return document;
        }

        private static List<string> Pictures(CadDocument document) =>
            document
                .Database.BlockTable.Select(b => b.Name)
                .Where(n => n.StartsWith("*D", StringComparison.OrdinalIgnoreCase))
                .ToList();

        [Fact]
        public void CopyOfDimensions_GivesTheirPicturesTheFirstFreeNumbers_InTheOrderOfTheCopies()
        {
            CadDocument document = Plan(6, 40, out List<string> handles);

            // Two numbers given back: the scan from 1 gives them to the first two copies, then the numbers after the last.
            document.Database.BlockTable["*D5"].Erase();
            document.Database.BlockTable["*D9"].Erase();
            var taken = new HashSet<int>(Pictures(document).Select(n => int.Parse(n.Substring(2))));
            var expected = new List<string>();

            for (int n = 1; expected.Count < handles.Count; n++)
            {
                if (!taken.Contains(n))
                {
                    expected.Add("*D" + n);
                }
            }

            Assert.Equal(new[] { "*D5", "*D9", "*D48" }, expected.Take(3));
            Run(Session(document), "COPY", handles.ToArray(), Enter, P(0, 0), P(500, 0), Enter);

            // The copies are appended to model space in the order of the selection, and each draws with the next number.
            List<string> copies = All<DxfRotatedDimension>(document.ModelSpace)
                .Where(d => !handles.Contains(d.Handle) && d.DimBlock.Name != "*D1")
                .Select(d => d.DimBlock.Name)
                .ToList();
            Assert.Equal(expected, copies);

            // The pictures of the table are the old ones, then the new ones in the same order.
            Assert.Equal(expected, Pictures(document).Skip(taken.Count).ToList());
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void CopyOfAThousandDimensions_InADrawingOfTenThousandPictures_TakesLessThanEightTenthsOfASecond()
        {
            SpeedGuard.AssertWithin(
                0.8,
                () =>
                {
                    CadDocument document = Plan(1000, 10000, out List<string> handles);
                    CadCommandSession session = Session(document);
                    session.Tolerance = Tolerance.Default;
                    return (session, handles);
                },
                state => Run(state.session, "COPY", state.handles.ToArray(), Enter, P(0, 0), P(500, 0), Enter),
                attempts: 3
            );
        }
    }
}

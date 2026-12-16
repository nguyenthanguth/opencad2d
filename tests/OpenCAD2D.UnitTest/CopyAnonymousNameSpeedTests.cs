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
        public void CopyOfDimensions_GivesTheirPicturesTheNextNumbersInOrder()
        {
            CadDocument document = Plan(6, 40, out List<string> handles);
            int before = Pictures(document).Count;

            Run(Session(document), "COPY", handles.ToArray(), Enter, P(0, 0), P(500, 0), Enter);

            List<string> after = Pictures(document);
            Assert.Equal(before + handles.Count, after.Count);
            Assert.Equal(
                Enumerable.Range(1, after.Count).Select(n => "*D" + n).OrderBy(n => n, StringComparer.Ordinal),
                after.OrderBy(n => n, StringComparer.Ordinal)
            );

            // Each copy draws with the picture after the last of the pictures there were.
            var copies = All<DxfRotatedDimension>(document.ModelSpace)
                .Where(d => int.Parse(d.DimBlock.Name.Substring(2)) > before)
                .ToList();
            Assert.Equal(
                Enumerable.Range(before + 1, handles.Count).Select(n => "*D" + n),
                copies.Select(d => d.DimBlock.Name).OrderBy(n => int.Parse(n.Substring(2)))
            );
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

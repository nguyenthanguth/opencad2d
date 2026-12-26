using System;
using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The display of an MTEXT on a tilted plane: its plane projected to the plan, as AutoCAD 2021 has it (asked in the
    /// console: "Abc Qj" 10 high on the normal (1, 1, 1), its direction (-1, 1, 0), reaches 30.756 up from its point in
    /// opencad2d.shx and not at all down, and on the normal (0, -1, 0) it has no height). What is expected here is the box
    /// of the same words lying flat, projected.
    /// </summary>
    public sealed class TiltedMTextPlaceTests
    {
        [Theory]
        [InlineData(0, -1, 0, 1, 0, 0)]
        [InlineData(1, 1, 1, -1, 1, 0)]
        [InlineData(0, 0.6, 0.8, 1, 0, 0)]
        [InlineData(0.6, 0, -0.8, 0, 1, 0)]
        public void AnMTextOnATiltedPlane_IsSeenAsThePlaneIs(
            double nx,
            double ny,
            double nz,
            double dx,
            double dy,
            double dz
        )
        {
            DisplayBox flat = BoxOf(0, 0, 1, 1, 0, 0);
            double n = Math.Sqrt((nx * nx) + (ny * ny) + (nz * nz));
            double d = Math.Sqrt((dx * dx) + (dy * dy) + (dz * dz));
            (nx, ny, nz) = (nx / n, ny / n, nz / n);
            (dx, dy, dz) = (dx / d, dy / d, dz / d);
            double upX = (ny * dz) - (nz * dy);
            double upY = (nz * dx) - (nx * dz);
            DisplayBox expected = DisplayBox.Empty;

            foreach (double u in new[] { flat.MinX - 100, flat.MaxX - 100 })
            foreach (double v in new[] { flat.MinY - 100, flat.MaxY - 100 })
            {
                expected = expected.Union(
                    new DisplayBox(
                        100 + (u * dx) + (v * upX),
                        100 + (u * dy) + (v * upY),
                        100 + (u * dx) + (v * upX),
                        100 + (u * dy) + (v * upY)
                    )
                );
            }

            DisplayBox box = BoxOf(nx, ny, nz, dx, dy, dz);

            double[] mine = { box.MinX, box.MinY, box.MaxX, box.MaxY };
            double[] flatProjected = { expected.MinX, expected.MinY, expected.MaxX, expected.MaxY };
            Assert.True(
                mine.Zip(flatProjected, (a, b) => Math.Abs(a - b)).All(off => off < 0.01),
                string.Join(" ", mine.Select(v => v.ToString("0.######", CultureInfo.InvariantCulture)))
                    + " for "
                    + string.Join(" ", flatProjected.Select(v => v.ToString("0.######", CultureInfo.InvariantCulture)))
            );
        }

        private static DisplayBox BoxOf(double nx, double ny, double nz, double dx, double dy, double dz)
        {
            var database = CadTemplate.CreateMetric();
            database.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = "Face", FileName = "arial.ttf" });
            CadDocument document = CadDocument.From(database);
            var session = new CadCommandSession(document);
            session.Feed(
                "!(entmake (list '(0 . \"MTEXT\") '(100 . \"AcDbEntity\") '(100 . \"AcDbMText\") '(1 . \"Abc Qj\")"
                    + " '(7 . \"Face\") '(40 . 10.0) '(10 100.0 100.0 0.0) '(71 . 1) "
                    + Point(210, nx, ny, nz)
                    + " "
                    + Point(11, dx, dy, dz)
                    + "))"
            );
            DxfMText text = database.ModelSpace.OfType<DxfMText>().Single();
            return document
                .GetDisplay(document.ModelSpace)
                .Items.Where(i => i.Handle == text.Handle)
                .Aggregate(DisplayBox.Empty, (all, item) => all.Union(CadTextExtents.Of(item)));
        }

        private static string Point(int code, double x, double y, double z)
        {
            double length = Math.Sqrt((x * x) + (y * y) + (z * z));
            return string.Format(
                CultureInfo.InvariantCulture,
                "(cons {0} (list {1:R} {2:R} {3:R}))",
                code,
                x / length,
                y / length,
                z / length
            );
        }
    }
}

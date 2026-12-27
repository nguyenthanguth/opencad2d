using System;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The periodic (2048) and planar (8) flags of a SPLINE as AutoCAD 2021 reads them from a DXF and from <c>entmake</c>:
    /// its clamped periodic cubic of 7 control points saved as 70 2059 is read as a closed spline, 2048 dropped, and the
    /// planar flag is what the points say.
    /// </summary>
    public sealed class SplinePeriodicFlagTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        private static readonly double[] Knots = { 0, 0, 0, 0, 30, 45, 55, 80, 80, 80, 80 };

        private static readonly double[] Points =
        {
            2.7279178478009,
            6.680303235858789,
            -1.055184256938641,
            3.236331569664901,
            0,
            0,
            33.34423507327991,
            17.56241426611796,
            14.65605371453325,
            14.81893004115226,
            5.880502935083835,
            9.550279624353697,
            2.727917847800890,
            6.680303235858789,
        };

        private static object[] Spline(int flags, double lift)
        {
            var codes = new System.Collections.Generic.List<object>
            {
                "100",
                "AcDbSpline",
                "70",
                flags,
                "71",
                3,
                "72",
                Knots.Length,
                "73",
                7,
                "74",
                0,
            };

            foreach (double knot in Knots)
            {
                codes.Add("40");
                codes.Add(knot);
            }

            for (int i = 0; i < Points.Length; i += 2)
            {
                codes.AddRange(new object[] { "10", Points[i], "20", Points[i + 1], "30", i == 4 ? lift : 0.0 });
            }

            return codes.ToArray();
        }

        private static int Flags(DxfSpline spline) =>
            int.Parse(Lisp(spline).Trim(), System.Globalization.CultureInfo.InvariantCulture);

        private static string Lisp(DxfSpline spline)
        {
            CadCommandSession session = Session(Blank());
            session.Document.Database.ModelSpace.AppendEntity((DxfSpline)spline.Clone());
            return Value(session, "(cdr (assoc 70 (entget (entlast))))");
        }

        private static string Value(CadCommandSession session, string form)
        {
            int before = session.History.Count;
            session.Feed(form);
            return string.Join("\n", session.History.Skip(before + 1).Select(l => l.TrimEnd()));
        }

        private static DxfSpline Opened(int flags, double lift)
        {
            DxfDatabase database = TestDrawings.Drawing(
                null,
                null,
                TestDrawings.Entity("SPLINE", "0", 256, "A1", Spline(flags, lift))
            );
            string path = Path.Combine(Path.GetTempPath(), "spline-" + Guid.NewGuid().ToString("N") + ".dxf");

            try
            {
                database.Save(path);

                using (FileStream stream = File.OpenRead(path))
                {
                    return All<DxfSpline>(CadDocument.Open(stream).ModelSpace).Single();
                }
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Theory]
        [InlineData(2059, 0.0, 11, false)]
        [InlineData(2051, 0.0, 11, false)]
        [InlineData(2059, 5.0, 3, false)]
        [InlineData(3, 0.0, 11, false)]
        public void AClampedSplineOfADxfIsNotPeriodicAndItsPlanarFlagIsOfItsPoints(
            int saved,
            double lift,
            int read,
            bool periodic
        )
        {
            DxfSpline spline = Opened(saved, lift);

            Assert.Equal(read, Flags(spline));
            Assert.Equal(periodic, spline.IsPeriodic);
        }

        [Fact]
        public void EntmakeAndEntmodReadItAsADxfDoesAndAnotherChangeLeavesTheFlags()
        {
            CadCommandSession session = Session(Blank());
            string data =
                "(list '(0 . \"SPLINE\") '(100 . \"AcDbEntity\") '(100 . \"AcDbSpline\") '(70 . 2059) '(71 . 3)";
            data += string.Concat(
                Knots.Select(k => " '(40 . " + k.ToString(System.Globalization.CultureInfo.InvariantCulture) + ".0)")
            );

            for (int i = 0; i < Points.Length; i += 2)
            {
                data += string.Format(
                    System.Globalization.CultureInfo.InvariantCulture,
                    " (list 10 {0:R} {1:R} 0.0)",
                    Points[i],
                    Points[i + 1]
                );
            }

            Value(session, "(progn (entmake " + data + ")) (setq e (entlast)) (princ))");

            Assert.Equal("11", Value(session, "(cdr (assoc 70 (entget e)))"));

            Value(session, "(setq l (entget e))");
            Value(session, "(progn (entmod (subst (cons 70 2059) (assoc 70 l) l)) (princ))");

            Assert.Equal("11", Value(session, "(cdr (assoc 70 (entget e)))"));
        }
    }
}

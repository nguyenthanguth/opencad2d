using System;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Lisp;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A periodic spline through what reads the drawing's own text back (U, REDO, the clipboard), which keeps it as held, and
    /// through <c>entmod</c>, after which AutoCAD 2021 gives it as not periodic (accoreconsole, 28 December 2026: 70 2059 given
    /// another layer alone, or its own list unchanged, is 70 11).
    /// </summary>
    [Collection("LispSerial")]
    public sealed class SplinePeriodicHeldTests : IDisposable
    {
        public void Dispose()
        {
            WaitingRoutines.EndAll();
            LispApplication.Reset();
        }

        private static CadCommandSession Periodic(out string handle)
        {
            CadCommandSession session = Session(CadDocument.From(new DxfDatabase("AC1027"), null));
            var spline = new DxfSpline();
            session.Document.Database.ModelSpace.AppendEntity(spline);
            spline.FitData = new DxfFitData(
                new[]
                {
                    new GeoPoint3(0, 0, 0),
                    new GeoPoint3(40, 1, 0),
                    new GeoPoint3(50, 30, 0),
                    new GeoPoint3(10, 25, 0),
                    new GeoPoint3(-20, 10, 0),
                },
                3,
                0.0
            )
            {
                KnotParam = DxfKnotParameterizationEnum.Chord,
                Periodic = true,
            };
            Assert.True(spline.IsPeriodic);
            handle = spline.Handle;
            return session;
        }

        private static DxfSpline[] Splines(CadCommandSession session) =>
            session.Document.Database.ModelSpace.OfType<DxfSpline>().ToArray();

        private static string Flags(CadCommandSession session, DxfSpline spline) =>
            session.Lisp.Run($"(cdr (assoc 70 (entget (handent \"{spline.Handle}\"))))").Output;

        [Fact]
        public void UndoAndRedo_KeepAPeriodicSplineOfFitPoints()
        {
            CadCommandSession session = Periodic(out string handle);
            string flags = Flags(session, Splines(session)[0]);
            Run(session, "MOVE", new[] { handle }, Enter, new GeoPoint2(0, 0), new GeoPoint2(100, 0));

            Run(session, "U");
            Assert.True(Splines(session)[0].IsPeriodic);
            Assert.Equal(flags, Flags(session, Splines(session)[0]));
            Assert.Equal(0.0, Splines(session)[0].FitData.GetFitPoints()[0].X, 9);

            Run(session, "REDO");
            Assert.True(Splines(session)[0].IsPeriodic);
            Assert.Equal(flags, Flags(session, Splines(session)[0]));
            Assert.Equal(100.0, Splines(session)[0].FitData.GetFitPoints()[0].X, 9);
        }

        [Fact]
        public void TheDrawingReadBackFromItsState_KeepsAPeriodicSplineOfFitPoints()
        {
            CadCommandSession session = Periodic(out _);

            DxfDatabase back = CadDrawingFile.StateOf(session.Document.Database);

            Assert.True(back.ModelSpace.OfType<DxfSpline>().Single().IsPeriodic);
        }

        // The periodic form of a cubic of four points: a knot for each and one for the end.
        private const string PeriodicForm =
            "(40 . 0.0) (40 . 30.0) (40 . 45.0) (40 . 55.0) (40 . 80.0) (10 0 0 0) (10 30 0 0) (10 30 15 0) (10 20 15 0)";

        private static CadCommandSession Made(int flags)
        {
            CadCommandSession session = Session(CadDocument.From(new DxfDatabase("AC1027"), null));
            string made = session
                .Lisp.Run(
                    $"(entmake '((0 . \"SPLINE\") (100 . \"AcDbEntity\") (100 . \"AcDbSpline\") (70 . {flags}) (71 . 3) (72 . 5) (73 . 4) {PeriodicForm}))"
                )
                .Output;
            Assert.NotEqual("nil", made);
            return session;
        }

        [Theory]
        [InlineData(2)]
        [InlineData(2051)]
        [InlineData(2059)]
        public void EntmakeOfThePeriodicForm_MakesAPeriodicSpline_AsAutoCadDoes(int flags)
        {
            // AutoCAD 2021 (accoreconsole, 28 December 2026): 70 2059, 11 knots, 7 control points, periodic.
            CadCommandSession session = Made(flags);
            DxfSpline spline = Splines(session).Single();

            Assert.True(spline.IsPeriodic);
            Assert.Equal("2059", Flags(session, spline));
            Assert.Equal(7, spline.NumControlPoints);
        }

        [Fact]
        public void AFileWithThePeriodicForm_OpensAsAPeriodicSpline_FromAStreamAndAFile()
        {
            byte[] bytes = System.Text.Encoding.UTF8.GetBytes(Made(2).Document.Database.ToText());
            string path = System.IO.Path.GetTempFileName() + ".dxf";

            try
            {
                System.IO.File.WriteAllBytes(path, bytes);

                foreach (
                    CadDocument document in new[]
                    {
                        CadDocument.Open(new System.IO.MemoryStream(bytes)),
                        CadDocument.Open(path),
                    }
                )
                {
                    Assert.True(document.Database.ModelSpace.OfType<DxfSpline>().Single().IsPeriodic);
                }
            }
            finally
            {
                System.IO.File.Delete(path);
            }
        }

        [Fact]
        public void EntmodWithThePeriodicForm_KeepsAPeriodicSpline_AsAutoCadDoes()
        {
            // AutoCAD 2021 (accoreconsole, 28 December 2026): 70 2059, 11 knots, 7 control points, periodic.
            CadCommandSession session = Made(2);
            session.Lisp.Run("(setq e (entlast))");

            string made = session
                .Lisp.Run(
                    $"(entmod (list (cons -1 e) '(0 . \"SPLINE\") '(100 . \"AcDbEntity\") '(100 . \"AcDbSpline\") '(70 . 2) '(71 . 3) '(72 . 5) '(73 . 4) '(74 . 0) {PeriodicForm.Replace("(10 ", "'(10 ").Replace("(40 ", "'(40 ").Replace("(10 20 15 0)", "(10 20 16 0)")}))"
                )
                .Output;

            Assert.NotEqual("nil", made);
            DxfSpline spline = Splines(session).Single();
            Assert.True(spline.IsPeriodic);
            Assert.Equal("2059", Flags(session, spline));
            Assert.Equal(7, spline.NumControlPoints);
            Assert.Equal(11, spline.Knots.Count);
        }

        [Fact]
        public void CopyclipAndPasteclip_KeepAPeriodicSplineOfFitPoints()
        {
            CadCommandSession session = Periodic(out string handle);
            string flags = Flags(session, Splines(session)[0]);

            Run(session, "COPYCLIP", new[] { handle }, Enter);
            Run(session, "PASTECLIP", new GeoPoint2(100, 100));

            Assert.Equal(2, Splines(session).Length);
            Assert.All(Splines(session), s => Assert.True(s.IsPeriodic));
            Assert.All(Splines(session), s => Assert.Equal(flags, Flags(session, s)));
        }

        [Fact]
        public void EntmodOfTheLayerAlone_LeavesAPeriodicSplineNotPeriodic_AsAutoCadDoes()
        {
            CadCommandSession session = Periodic(out string handle);

            string made = session
                .Lisp.Run(
                    $"(progn (setq l (entget (handent \"{handle}\"))) (entmod (subst '(8 . \"A\") (assoc 8 l) l)))"
                )
                .Output;

            Assert.NotEqual("nil", made);
            Assert.False(Splines(session)[0].IsPeriodic);
            Assert.Equal("A", Splines(session)[0].Layer);
        }
    }
}

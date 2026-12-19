using System;
using System.Globalization;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Lisp;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// <c>entmod</c> of a SPLINE of fit points, as AutoCAD 2021 answered it in accoreconsole (R.47, psp3 probes, control points
    /// and knots to 9 digits): the fit points, the tangents (12, 13) and the fit tolerance (44) are the spline, and a change in
    /// any of them fits the control points and knots again, the way <c>entmake</c> fits them; the control points, knots, degree
    /// and flags of the list are taken for nothing. The handle stays, and one U takes the change back.
    /// </summary>
    [Collection("LispSerial")]
    public sealed class LispFitSplineEntmodTests : IDisposable
    {
        public void Dispose()
        {
            WaitingRoutines.EndAll();
            LispApplication.Reset();
        }

        private const string Square4 = "(11 30 30 0) (11 70 30 0) (11 70 70 0) (11 30 70 0)";
        private const string Square5 = Square4 + " (11 30 30 0)";

        // The edits a routine makes of the list entget gives.
        private const string Helpers =
            "(defun setfit (l idx pt / n out g) (setq n -1 out nil) (foreach g l (if (= (car g) 11) (progn (setq n (1+ n)) (if (= n idx) (setq out (append out (list (cons 11 pt)))) (setq out (append out (list g))))) (setq out (append out (list g))))) out)"
            + "(defun setp (l idx pt / n out g) (setq n -1 out nil) (foreach g l (if (= (car g) 10) (progn (setq n (1+ n)) (if (= n idx) (setq out (append out (list (cons 10 pt)))) (setq out (append out (list g))))) (setq out (append out (list g))))) out)"
            + "(defun addfit (l pt) (append l (list (cons 11 pt))))"
            + "(defun dropfit (l idx / n out g) (setq n -1 out nil) (foreach g l (if (= (car g) 11) (progn (setq n (1+ n)) (if (/= n idx) (setq out (append out (list g))))) (setq out (append out (list g))))) out)"
            + "(defun setg (l code val) (if (assoc code l) (subst (cons code val) (assoc code l) l) (append l (list (cons code val)))))"
            + "(defun addtan (l t0 t1) (append l (if t0 (list (cons 12 t0)) nil) (if t1 (list (cons 13 t1)) nil)))"
            + "(defun dropgroups (l codes) (vl-remove-if (quote (lambda (g) (member (car g) codes))) l))";

        private static CadCommandSession Make(string groups, int count, int flags = 1064)
        {
            CadCommandSession session = Session(CadDocument.From(new DxfDatabase("AC1027"), null));
            session.Lisp.Run(Helpers);
            string made = session
                .Lisp.Run(
                    $"(entmake '((0 . \"SPLINE\") (100 . \"AcDbEntity\") (100 . \"AcDbSpline\") (70 . {flags}) (71 . 3) (74 . {count}) {groups}))"
                )
                .Output;
            Assert.NotEqual("nil", made);
            session.Lisp.Run("(setq e (entlast))");
            return session;
        }

        // The entmod of an edit of the list entget gives for the spline (l is the list).
        private static string Mod(CadCommandSession session, string edit) =>
            session.Lisp.Run($"(progn (setq l (entget e)) (entmod {edit}))").Output;

        private static DxfSpline Spline(CadCommandSession session) =>
            session.Document.Database.ModelSpace.OfType<DxfSpline>().Single();

        // The curve as the groups of the record say it (what entget gives and a saved file holds) and as the typed spline gives it.
        private static void Is(CadCommandSession session, double[] knots, double[][] controlPoints)
        {
            DxfSpline spline = Spline(session);
            Assert.Equal(knots.Length, spline.Knots.Count);
            Assert.Equal(controlPoints.Length, spline.ControlPoints.Count);

            string written = session
                .Lisp.Run(
                    "(progn (setq s \"\") (foreach g (entget e) (cond ((= (car g) 40) (setq s (strcat s \"K\" (rtos (cdr g) 2 9) \" \"))) ((= (car g) 10) (setq s (strcat s \"P\" (rtos (cadr g) 2 9) \",\" (rtos (caddr g) 2 9) \",\" (rtos (cadddr g) 2 9) \" \"))))) s)"
                )
                .Output.Trim('"');
            string[] words = written.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            double[] writtenKnots = words
                .Where(w => w[0] == 'K')
                .Select(w => double.Parse(w.Substring(1), CultureInfo.InvariantCulture))
                .ToArray();
            double[][] writtenPoints = words
                .Where(w => w[0] == 'P')
                .Select(w =>
                    w.Substring(1).Split(',').Select(v => double.Parse(v, CultureInfo.InvariantCulture)).ToArray()
                )
                .ToArray();
            Assert.Equal(knots.Length, writtenKnots.Length);
            Assert.Equal(controlPoints.Length, writtenPoints.Length);

            for (int i = 0; i < knots.Length; i++)
            {
                Assert.Equal(knots[i], spline.Knots[i], 6);
                Assert.Equal(knots[i], writtenKnots[i], 6);
            }

            for (int i = 0; i < controlPoints.Length; i++)
            {
                Assert.Equal(controlPoints[i][0], spline.ControlPoints[i].X, 6);
                Assert.Equal(controlPoints[i][1], spline.ControlPoints[i].Y, 6);
                Assert.Equal(controlPoints[i][2], spline.ControlPoints[i].Z, 6);

                for (int axis = 0; axis < 3; axis++)
                {
                    Assert.Equal(controlPoints[i][axis], writtenPoints[i][axis], 6);
                }
            }
        }

        private static double[] Knots(double end, params double[] inner) =>
            new[] { 0.0, 0.0, 0.0, 0.0 }.Concat(inner).Concat(Enumerable.Repeat(end, 4)).ToArray();

        private static double[] P(double x, double y, double z = 0.0) => new[] { x, y, z };

        private static readonly double[][] SquareOpen =
        {
            P(30, 30),
            P(46.0, 25.555555556),
            P(78.0, 16.666666667),
            P(78.0, 83.333333333),
            P(46.0, 74.444444444),
            P(30, 70),
        };

        [Fact]
        public void AFitPointMoved_FitsTheControlPointsAndKnotsAgain()
        {
            // AutoCAD (o1_move11): third of four fit points (70, 70) -> (80, 80), knots by the new chords.
            // The spline is put in the drawing outside the Lisp forms, so that one U has the entmod alone to take back.
            CadCommandSession session = Session(CadDocument.From(new DxfDatabase("AC1027"), null));
            session.Lisp.Run(Helpers);
            var square = new DxfSpline
            {
                FitData = new DxfFitData(
                    new[]
                    {
                        new GeoPoint3(30, 30, 0),
                        new GeoPoint3(70, 30, 0),
                        new GeoPoint3(70, 70, 0),
                        new GeoPoint3(30, 70, 0),
                    },
                    3,
                    1E-10
                ),
            };
            session.Document.Database.ModelSpace.AppendEntity(square);
            session.Lisp.Run("(setq e (handent \"" + square.Handle + "\"))");
            string handle = square.Handle;
            string before = session.Document.Database.ToText();

            Assert.NotEqual("nil", Mod(session, "(setfit l 2 '(80.0 80.0 0.0))"));

            DxfSpline spline = Spline(session);
            Is(
                session,
                new[]
                {
                    0.0,
                    0.0,
                    0.0,
                    0.0,
                    40.0,
                    90.990195136,
                    141.980390272,
                    141.980390272,
                    141.980390272,
                    141.980390272,
                },
                new[]
                {
                    P(30, 30),
                    P(44.939671387, 25.982639879),
                    P(78.923761755, 16.844130347),
                    P(93.042275498, 99.896157647),
                    P(51.014091833, 79.965385882),
                    P(30, 70),
                }
            );
            Assert.Equal(4, spline.NumFitPoints);
            Assert.Equal(80.0, spline.FitPoints[2].X, 9);
            Assert.Equal(handle, session.Lisp.Run("(cdr (assoc 5 (entget e)))").Output.Trim('"'));

            // One U takes it back, to the text.
            Run(session, "U");
            Assert.Equal(before, session.Document.Database.ToText());
        }

        [Fact]
        public void AFitPointAddedWithTheCountStale_IsFittedThroughAllFive()
        {
            // AutoCAD (o2_add11_74stale): group 74 still says 4, the spline has 5 fit points.
            CadCommandSession session = Make(Square4, 4);

            Assert.NotEqual("nil", Mod(session, "(addfit l '(10.0 50.0 0.0))"));

            DxfSpline spline = Spline(session);
            Assert.Equal(5, spline.NumFitPoints);
            Is(
                session,
                Knots(148.284271247, 40, 80, 120),
                new[]
                {
                    P(30, 30),
                    P(45.860803565, 25.661111748),
                    P(77.582410696, 16.983335243),
                    P(79.670357215, 82.066659028),
                    P(29.197076088, 75.464359119),
                    P(15.622693407, 57.458338107),
                    P(10, 50),
                }
            );
        }

        [Fact]
        public void AFitPointDroppedWithTheCountStale_IsFittedThroughThree()
        {
            // AutoCAD (o4_drop11_74stale): the fourth point gone, group 74 still 4.
            CadCommandSession session = Make(Square4, 4);

            Assert.NotEqual("nil", Mod(session, "(dropfit l 3)"));

            DxfSpline spline = Spline(session);
            Assert.Equal(3, spline.NumFitPoints);
            Is(
                session,
                new[] { 0.0, 0.0, 0.0, 0.0, 40.0, 80.0, 80.0, 80.0, 80.0 },
                new[] { P(30, 30), P(46.666666667, 26.666666667), P(80, 20), P(73.333333333, 53.333333333), P(70, 70) }
            );
        }

        [Fact]
        public void TheFirstFitPointDroppedWithTheCountGiven_IsFittedThroughTheOtherThree()
        {
            // AutoCAD (o6_drop_first_74ok)
            CadCommandSession session = Make(Square4, 4);

            Assert.NotEqual("nil", Mod(session, "(setg (dropfit l 0) 74 3)"));

            DxfSpline spline = Spline(session);
            Is(
                session,
                new[] { 0.0, 0.0, 0.0, 0.0, 40.0, 80.0, 80.0, 80.0, 80.0 },
                new[] { P(70, 30), P(73.333333333, 46.666666667), P(80, 80), P(46.666666667, 73.333333333), P(30, 70) }
            );
        }

        [Fact]
        public void BothTangentsAddedToAnOpenSpline_FitTheEndsToThem()
        {
            // AutoCAD (o7_add_tan_both): tangents (1, 0, 0) and (0, 1, 0) at the ends.
            CadCommandSession session = Make(Square4, 4);

            Assert.NotEqual("nil", Mod(session, "(addtan l '(1.0 0.0 0.0) '(0.0 1.0 0.0))"));

            DxfSpline spline = Spline(session);
            Assert.True(spline.FitData.TangentsExist);
            Is(
                session,
                Knots(120, 40, 80),
                new[]
                {
                    P(30, 30),
                    P(43.333333333, 30),
                    P(77.111111111, 12.222222222),
                    P(85.111111111, 92.222222222),
                    P(30, 56.666666667),
                    P(30, 70),
                }
            );
        }

        [Fact]
        public void TheStartTangentAloneAddedToAnOpenSpline_FitsTheStartToItAndLeavesTheEndFree()
        {
            // AutoCAD (o9_add_tan0_only)
            CadCommandSession session = Make(Square4, 4);

            Assert.NotEqual("nil", Mod(session, "(addtan l '(1.0 0.0 0.0) nil)"));

            Is(
                session,
                Knots(120, 40, 80),
                new[]
                {
                    P(30, 30),
                    P(43.333333333, 30),
                    P(79.230769231, 14.615384615),
                    P(77.692307692, 83.846153846),
                    P(45.897435897, 74.615384615),
                    P(30, 70),
                }
            );
        }

        [Fact]
        public void TheEndTangentAloneAddedToAnOpenSpline_FitsTheEndToItAndLeavesTheStartFree()
        {
            // AutoCAD (o10_add_tan1_only_70_1067): the flags of the list, 1067, are taken for nothing.
            CadCommandSession session = Make(Square4, 4);

            Assert.NotEqual("nil", Mod(session, "(setg (addtan l nil '(0.0 1.0 0.0)) 70 1067)"));

            Is(
                session,
                Knots(120, 40, 80),
                new[]
                {
                    P(30, 30),
                    P(45.384615385, 24.871794872),
                    P(76.153846154, 14.615384615),
                    P(85.384615385, 91.538461538),
                    P(30, 56.666666667),
                    P(30, 70),
                }
            );
        }

        [Fact]
        public void TheTangentsTakenOutOfAClosedSpline_FitItAgainWithTheSeamBentNoMore()
        {
            // AutoCAD (t1_drop_tan, 70 1067 to 1065 as well):
            // the closed square with both seam tangents, 12 and 13 taken out, is fitted again without them.
            CadCommandSession session = Make(
                "(12 0.707106781187 -0.707106781187 0.0) (13 0.707106781187 -0.707106781187 0.0) " + Square5,
                5,
                1067
            );

            Assert.NotEqual("nil", Mod(session, "(dropgroups l '(12 13))"));

            DxfSpline spline = Spline(session);
            Assert.Equal("nil", session.Lisp.Run("(assoc 12 (entget e))").Output);
            Assert.Equal("nil", session.Lisp.Run("(assoc 13 (entget e))").Output);
            Is(
                session,
                new[] { 0.0, 0.0, 0.0, 0.0, 40.0, 80.0, 120.0, 160.0, 160.0, 160.0, 160.0 },
                new[]
                {
                    P(30, 30),
                    P(45.714285714, 25.714285714),
                    P(77.142857143, 17.142857143),
                    P(81.428571429, 81.428571429),
                    P(17.142857143, 77.142857143),
                    P(25.714285714, 45.714285714),
                    P(30, 30),
                }
            );
        }

        [Fact]
        public void AMiddlePointOfAClosedSplineMoved_KeepsItClosedAndFitsItAgain()
        {
            // AutoCAD (c1_move_mid): (70, 70) -> (80, 80) of the closed square.
            CadCommandSession session = Make(Square5, 5, 1065);

            Assert.NotEqual("nil", Mod(session, "(setfit l 2 '(80.0 80.0 0.0))"));

            DxfSpline spline = Spline(session);
            Assert.True(spline.Closed);
            Is(
                session,
                new[]
                {
                    0.0,
                    0.0,
                    0.0,
                    0.0,
                    40.0,
                    90.990195136,
                    141.980390272,
                    181.980390272,
                    181.980390272,
                    181.980390272,
                    181.980390272,
                },
                new[]
                {
                    P(30, 30),
                    P(44.644501194, 26.081404257),
                    P(77.957151727, 17.167559475),
                    P(98.177802731, 98.177802731),
                    P(17.167559475, 77.957151727),
                    P(26.081404257, 44.644501194),
                    P(30, 30),
                }
            );
        }

        [Fact]
        public void TheFirstPointOfAClosedSplineMovedAlone_MakesItOpenThroughAllFive()
        {
            // AutoCAD (c2_move_first_only): the last point is no longer the first, so the spline is open (70 1064), 7 control
            // points through 5 fit points, flags 1065 of the list taken for nothing.
            CadCommandSession session = Make(Square5, 5, 1065);

            Assert.NotEqual("nil", Mod(session, "(setfit l 0 '(20.0 20.0 0.0))"));

            DxfSpline spline = Spline(session);
            Assert.False(spline.Closed);
            Assert.Equal(5, spline.NumFitPoints);
            Is(
                session,
                new[]
                {
                    0.0,
                    0.0,
                    0.0,
                    0.0,
                    50.990195136,
                    90.990195136,
                    130.990195136,
                    170.990195136,
                    170.990195136,
                    170.990195136,
                    170.990195136,
                },
                new[]
                {
                    P(20, 20),
                    P(39.941055226, 18.254740302),
                    P(75.525161179, 15.140386257),
                    P(81.721326658, 80.500230415),
                    P(17.069668336, 77.374942396),
                    P(25.689889445, 45.791647465),
                    P(30, 30),
                }
            );
        }

        [Fact]
        public void TheFirstAndLastPointsOfAClosedSplineMovedTogether_KeepItClosed()
        {
            // AutoCAD (c3_move_first_and_last)
            CadCommandSession session = Make(Square5, 5, 1065);

            Assert.NotEqual("nil", Mod(session, "(setfit (setfit l 0 '(20.0 20.0 0.0)) 4 '(20.0 20.0 0.0))"));

            DxfSpline spline = Spline(session);
            Assert.True(spline.Closed);
            Is(
                session,
                new[]
                {
                    0.0,
                    0.0,
                    0.0,
                    0.0,
                    50.990195136,
                    90.990195136,
                    130.990195136,
                    181.980390272,
                    181.980390272,
                    181.980390272,
                    181.980390272,
                },
                new[]
                {
                    P(20, 20),
                    P(40.050942130, 18.219242941),
                    P(75.831137366, 15.041545114),
                    P(80.798376121, 80.798376121),
                    P(15.041545114, 75.831137366),
                    P(18.219242941, 40.050942130),
                    P(20, 20),
                }
            );
        }

        [Fact]
        public void BothTangentsAddedToAClosedSpline_AreItsSeamTangents()
        {
            // AutoCAD (c7_add_tan_both): (0, 1, 0) at both ends of the closed square.
            CadCommandSession session = Make(Square5, 5, 1065);

            Assert.NotEqual("nil", Mod(session, "(addtan l '(0.0 1.0 0.0) '(0.0 1.0 0.0))"));

            Is(
                session,
                new[] { 0.0, 0.0, 0.0, 0.0, 40.0, 80.0, 120.0, 160.0, 160.0, 160.0, 160.0 },
                new[]
                {
                    P(30, 30),
                    P(30, 43.333333333),
                    P(84.285714286, 10),
                    P(80, 80),
                    P(15.714285714, 90),
                    P(30, 16.666666667),
                    P(30, 30),
                }
            );
        }

        [Fact]
        public void TheStartTangentAloneAddedToAClosedSpline_FitsThatEndOnly()
        {
            // AutoCAD (c8_add_tan0_only)
            CadCommandSession session = Make(Square5, 5, 1065);

            Assert.NotEqual("nil", Mod(session, "(addtan l '(0.0 1.0 0.0) nil)"));

            Is(
                session,
                new[] { 0.0, 0.0, 0.0, 0.0, 40.0, 80.0, 120.0, 160.0, 160.0, 160.0, 160.0 },
                new[]
                {
                    P(30, 30),
                    P(30, 43.333333333),
                    P(84.432989691, 8.969072165),
                    P(79.484536082, 83.608247423),
                    P(17.628865979, 76.597938144),
                    P(25.876288660, 45.532646048),
                    P(30, 30),
                }
            );
        }

        [Fact]
        public void TheLastPointOfAClosedSplineDroppedWithTheCountGiven_IsTheOpenSplineOfFour()
        {
            // AutoCAD (c5_drop_last_74ok)
            CadCommandSession session = Make(Square5, 5, 1065);

            Assert.NotEqual("nil", Mod(session, "(setg (dropfit l 4) 74 4)"));

            DxfSpline spline = Spline(session);
            Assert.False(spline.Closed);
            Is(session, Knots(120, 40, 80), SquareOpen);
        }

        [Fact]
        public void ControlPointsChangedAlone_AreTakenForNothingAsTheFitPointsAreTheSpline()
        {
            // AutoCAD (p1_move10): the second control point given (80, 10) and the spline is as it was.
            CadCommandSession session = Make(Square4, 4);

            Assert.NotEqual("nil", Mod(session, "(setp l 2 '(80.0 10.0 0.0))"));

            Is(session, Knots(120, 40, 80), SquareOpen);
            Assert.Equal(4, Spline(session).NumFitPoints);
        }

        [Theory]
        [InlineData("(setg l 70 1065)")]
        [InlineData("(setg l 70 1160)")]
        [InlineData("(setg l 70 0)")]
        [InlineData("(setg l 71 2)")]
        [InlineData("(setg l 74 9)")]
        [InlineData("(dropgroups l '(10 40 72 73))")]
        public void FlagsDegreeAndCountsOfTheList_AreTakenForNothing(string edit)
        {
            // AutoCAD (p5 to p10, p14, r2, p4): the spline is as it was, with the flags it had.
            CadCommandSession session = Make(Square4, 4);
            string flags = session.Lisp.Run("(cdr (assoc 70 (entget e)))").Output;

            Assert.NotEqual("nil", Mod(session, edit));

            Is(session, Knots(120, 40, 80), SquareOpen);
            Assert.Equal(flags, session.Lisp.Run("(cdr (assoc 70 (entget e)))").Output);
            Assert.Equal("3", session.Lisp.Run("(cdr (assoc 71 (entget e)))").Output);
        }

        [Fact]
        public void AFitPointMovedWithTheColourChanged_ChangesBoth()
        {
            // AutoCAD (r1_move_and_color)
            CadCommandSession session = Make(Square4, 4);

            Assert.NotEqual("nil", Mod(session, "(setg (setfit l 1 '(75.0 25.0 0.0)) 62 3)"));

            DxfSpline spline = Spline(session);
            Assert.Equal(3, spline.ColorIndex);
            Is(
                session,
                new[]
                {
                    0.0,
                    0.0,
                    0.0,
                    0.0,
                    45.276925691,
                    90.553851381,
                    130.553851381,
                    130.553851381,
                    130.553851381,
                    130.553851381,
                },
                new[]
                {
                    P(30, 30),
                    P(48.508490176, 22.804199537),
                    P(85.525470528, 8.412598611),
                    P(78.194434924, 83.321810214),
                    P(45.388128231, 74.253555917),
                    P(30, 70),
                }
            );
        }

        [Fact]
        public void AFitPointMovedOutOfPlane_FitsThroughItInSpace()
        {
            // AutoCAD (p16_move_z): second point (70, 30, 15).
            CadCommandSession session = Make(Square4, 4);

            Assert.NotEqual("nil", Mod(session, "(setfit l 1 '(70.0 30.0 15.0))"));

            Is(
                session,
                Knots(125.440037453, 42.720018727, 85.440037453),
                new[]
                {
                    P(30, 30),
                    P(45.913996125, 25.516498404, 8.017575718),
                    P(77.741988374, 16.549495212, 24.052727155),
                    P(79.004666815, 82.374677982, -5.568605092),
                    P(45.972835508, 74.033466784, -1.815060053),
                    P(30, 70),
                }
            );
        }

        [Fact]
        public void TwoFitPointsAreLeft_TheStraightCubicOfFourPointsAThirdApart()
        {
            // AutoCAD (o16_to_two_points)
            CadCommandSession session = Make(Square4, 4);

            Assert.NotEqual("nil", Mod(session, "(setg (dropfit (dropfit l 3) 2) 74 2)"));

            DxfSpline spline = Spline(session);
            Assert.Equal(2, spline.NumFitPoints);
            Is(
                session,
                new[] { 0.0, 0.0, 0.0, 0.0, 40.0, 40.0, 40.0, 40.0 },
                new[] { P(30, 30), P(43.333333333, 30), P(56.666666667, 30), P(70, 30) }
            );
        }

        [Fact]
        public void OneFitPointLeft_IsNilAndTheSplineIsAsItWas()
        {
            // AutoCAD (o15_to_one_point): nil, nothing changed.
            CadCommandSession session = Make(Square4, 4);
            string before = session.Document.Database.ToText();

            Assert.Equal("nil", Mod(session, "(setg (dropfit (dropfit (dropfit l 3) 2) 1) 74 1)"));

            Assert.Equal(before, session.Document.Database.ToText());
        }

        [Fact]
        public void EveryFitPointMovedOntoTheFirst_IsNilAndTheSplineIsAsItWas()
        {
            // AutoCAD makes a spline of one fit point of it (o17_all_same); a spline through points that are one point has no
            // length, and here the answer is nil with the spline as it was.
            CadCommandSession session = Make(Square4, 4);
            string before = session.Document.Database.ToText();

            Assert.Equal(
                "nil",
                Mod(session, "(setfit (setfit (setfit l 1 '(30.0 30.0 0.0)) 2 '(30.0 30.0 0.0)) 3 '(30.0 30.0 0.0))")
            );

            Assert.Equal(before, session.Document.Database.ToText());
        }

        // AutoCAD's record of a spline through the square with fit tolerance 5 (psp3 probe mk_tol5, 70 1064): its control points
        // are not the library's own interpolation, which passes through the points.
        private static readonly double[] Tol5Knots =
        {
            0.0,
            0.0,
            0.0,
            0.0,
            36.489666077,
            69.695585762,
            106.185251839,
            106.185251839,
            106.185251839,
            106.185251839,
        };

        private static readonly double[][] Tol5Points =
        {
            P(30, 30),
            P(44.595866431, 25.945592658),
            P(72.713914542, 23.031278453),
            P(72.713914542, 76.968721547),
            P(44.595866431, 74.054407342),
            P(30, 70),
        };

        private static CadCommandSession Tol5FromDxf()
        {
            string Pair(int code, string value) => code.ToString().PadLeft(3) + "\n" + value + "\n";
            string Point(int code, double[] p) =>
                Pair(code, p[0].ToString("R", CultureInfo.InvariantCulture))
                + Pair(code + 10, p[1].ToString("R", CultureInfo.InvariantCulture))
                + Pair(code + 20, p[2].ToString("R", CultureInfo.InvariantCulture));
            string entity =
                Pair(0, "SPLINE")
                + Pair(5, "A1F")
                + Pair(8, "0")
                + Pair(100, "AcDbEntity")
                + Pair(100, "AcDbSpline")
                + Pair(70, "1064")
                + Pair(71, "3")
                + Pair(72, "10")
                + Pair(73, "6")
                + Pair(74, "4")
                + Pair(42, "1E-09")
                + Pair(43, "1E-10")
                + Pair(44, "5")
                + string.Concat(Tol5Knots.Select(k => Pair(40, k.ToString("R", CultureInfo.InvariantCulture))))
                + string.Concat(Tol5Points.Select(p => Point(10, p)))
                + string.Concat(new[] { P(30, 30), P(70, 30), P(70, 70), P(30, 70) }.Select(p => Point(11, p)));
            string text = new DxfDatabase("AC1027").ToText();
            string marker = "ENTITIES\n";
            int at = text.IndexOf(marker, StringComparison.Ordinal) + marker.Length;
            CadCommandSession session = Session(
                CadDocument.From(DxfDatabase.Parse(text.Substring(0, at) + entity + text.Substring(at)), "tol5.dxf")
            );
            session.Lisp.Run(Helpers);
            session.Lisp.Run("(setq e (entlast))");
            return session;
        }

        [Theory]
        [InlineData("(setp l 2 '(80.0 10.0 0.0))")]
        [InlineData("(setg l 70 1065)")]
        [InlineData("(setg l 71 2)")]
        [InlineData("(dropgroups l '(10 40 72 73))")]
        [InlineData("(setg l 44 5)")]
        public void AnEditOfTheControlPointsFlagsOrDegreeOnly_KeepsTheCurveAsItWasEvenOfAFitToleranceAbove1E10(
            string edit
        )
        {
            // AutoCAD (p1_move10, p5 to p10, p14): the curve it holds is kept, not fitted again through the points; (44 . 5)
            // given as an integer is the 5.0 it holds.
            CadCommandSession session = Tol5FromDxf();
            Is(session, Tol5Knots, Tol5Points);
            string flags = session.Lisp.Run("(cdr (assoc 70 (entget e)))").Output;
            Assert.Equal("1064", flags);

            Assert.NotEqual("nil", Mod(session, edit));

            Is(session, Tol5Knots, Tol5Points);
            Assert.Equal(flags, session.Lisp.Run("(cdr (assoc 70 (entget e)))").Output);
            Assert.Equal("3", session.Lisp.Run("(cdr (assoc 71 (entget e)))").Output);
        }

        private static CadCommandSession WithoutFitPoints(DxfKnotParameterizationEnum knots, bool periodic)
        {
            // The spline OpenCAD2D writes for these parameters (and AutoCAD 2021): control points and knots, no fit points (74 0).
            CadCommandSession session = Session(CadDocument.From(new DxfDatabase("AC1027"), null));
            session.Lisp.Run(Helpers);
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
                KnotParam = knots,
                Periodic = periodic,
            };
            Assert.Equal("0", session.Lisp.Run("(cdr (assoc 74 (entget (handent \"" + spline.Handle + "\"))))").Output);
            session.Lisp.Run("(setq e (handent \"" + spline.Handle + "\"))");
            return session;
        }

        [Theory]
        [InlineData(DxfKnotParameterizationEnum.Uniform)]
        [InlineData(DxfKnotParameterizationEnum.SqrtChord)]
        public void FitPointsGivenToASplineOfSquareRootOrUniformKnots_FitItByTheChordAsAnyOther(
            DxfKnotParameterizationEnum knots
        )
        {
            // AutoCAD (uni_add11, sqrt_add11): the spline written with no fit points (70 1160 or 1096) given five, 70 1064 and
            // the knots by the chord, the same for both.
            CadCommandSession session = WithoutFitPoints(knots, false);

            Assert.NotEqual(
                "nil",
                Mod(session, "(append l '((11 0 0 0) (11 40 1 0) (11 50 30 0) (11 10 25 0) (11 -20 10 0)))")
            );

            Assert.Equal(5, Spline(session).NumFitPoints);
            Assert.False(Spline(session).IsPeriodic);
            Is(
                session,
                Knots(144.540529752, 40.012498047, 70.688221348, 110.999510089),
                new[]
                {
                    P(0, 0),
                    P(14.759780883, -4.240871120),
                    P(40.835200039, -11.733021100),
                    P(60.807941844, 43.755591235),
                    P(8.063112077, 25.523564611),
                    P(-11.235345706, 14.848310367),
                    P(-20, 10),
                }
            );
        }

        [Fact]
        public void FitPointsGivenToAPeriodicSpline_MakeItTheOpenChordFit()
        {
            // AutoCAD (per_add11) is open and not periodic too (70 1064), but its entget of the periodic record already
            // listed six fit points (it reads 3107 as a closed fit spline), so its curve differs; the numbers below are
            // the library's. That read difference is an open item.
            CadCommandSession session = WithoutFitPoints(DxfKnotParameterizationEnum.Chord, true);
            Assert.True(Spline(session).IsPeriodic);

            Assert.NotEqual(
                "nil",
                Mod(session, "(append l '((11 0 0 0) (11 40 1 0) (11 50 30 0) (11 10 25 0) (11 -20 10 0)))")
            );

            Assert.False(Spline(session).IsPeriodic);
            Assert.False(Spline(session).Closed);
            Assert.Equal(5, Spline(session).NumFitPoints);
            Is(
                session,
                Knots(144.540529752, 40.012498047, 70.688221348, 110.999510089),
                new[]
                {
                    P(0, 0),
                    P(14.759780883, -4.240871120),
                    P(40.835200039, -11.733021100),
                    P(60.807941844, 43.755591235),
                    P(8.063112077, 25.523564611),
                    P(-11.235345706, 14.848310367),
                    P(-20, 10),
                }
            );
        }

        [Fact]
        public void AFitPointMovedOntoItsNeighbour_IsTakenAsOnePoint()
        {
            // AutoCAD (o14_dup_adjacent): (70, 30) -> (30, 30) leaves three points, (30, 30), (70, 70), (30, 70).
            CadCommandSession session = Make(Square4, 4);

            Assert.NotEqual("nil", Mod(session, "(setfit l 1 '(30.0 30.0 0.0))"));

            DxfSpline spline = Spline(session);
            Assert.Equal(3, spline.NumFitPoints);
            Is(
                session,
                new[] { 0.0, 0.0, 0.0, 0.0, 56.568542495, 96.568542495, 96.568542495, 96.568542495, 96.568542495 },
                new[]
                {
                    P(30, 30),
                    P(52.761423749, 47.238576251),
                    P(91.617604581, 76.666666667),
                    P(48.047378541, 71.952621459),
                    P(30, 70),
                }
            );
        }

        [Fact]
        public void FitPointsGivenToASplineOfControlPoints_MakeItASplineOfFitPoints()
        {
            // AutoCAD (q2_cv_add_fit): the cubic through (0, 0), (15, 30), (30, 0), 70 1064; the control points of the list go.
            CadCommandSession session = Session(CadDocument.From(new DxfDatabase("AC1027"), null));
            session.Lisp.Run(Helpers);
            Assert.NotEqual(
                "nil",
                session
                    .Lisp.Run(
                        "(entmake '((0 . \"SPLINE\") (100 . \"AcDbEntity\") (100 . \"AcDbSpline\") (70 . 8) (71 . 3) (72 . 8) (73 . 4) (74 . 0) (40 . 0.0) (40 . 0.0) (40 . 0.0) (40 . 0.0) (40 . 1.0) (40 . 1.0) (40 . 1.0) (40 . 1.0) (10 0.0 0.0 0.0) (10 10.0 50.0 0.0) (10 20.0 50.0 0.0) (10 30.0 0.0 0.0)))"
                    )
                    .Output
            );

            session.Lisp.Run("(setq e (entlast))");
            Assert.NotEqual("nil", Mod(session, "(append l '((11 0 0 0) (11 15 30 0) (11 30 0 0)))"));

            DxfSpline spline = Spline(session);
            Assert.Equal(3, spline.NumFitPoints);
            Is(
                session,
                new[] { 0.0, 0.0, 0.0, 0.0, 33.541019662, 67.082039325, 67.082039325, 67.082039325, 67.082039325 },
                new[] { P(0, 0), P(5, 15), P(15, 45), P(25, 15), P(30, 0) }
            );
        }

        [Fact]
        public void ControlPointsOfASplineWithNoFitPointsMoved_AreTakenAsGiven()
        {
            // AutoCAD (q1_cv_move10): the spline of control points follows its 10 groups.
            CadCommandSession session = Session(CadDocument.From(new DxfDatabase("AC1027"), null));
            session.Lisp.Run(Helpers);
            session.Lisp.Run(
                "(entmake '((0 . \"SPLINE\") (100 . \"AcDbEntity\") (100 . \"AcDbSpline\") (70 . 8) (71 . 3) (72 . 8) (73 . 4) (74 . 0) (40 . 0.0) (40 . 0.0) (40 . 0.0) (40 . 0.0) (40 . 1.0) (40 . 1.0) (40 . 1.0) (40 . 1.0) (10 0.0 0.0 0.0) (10 10.0 50.0 0.0) (10 20.0 50.0 0.0) (10 30.0 0.0 0.0)))"
            );

            session.Lisp.Run("(setq e (entlast))");
            Assert.NotEqual("nil", Mod(session, "(setp l 1 '(10.0 60.0 0.0))"));

            DxfSpline spline = Spline(session);
            Assert.Equal(0, spline.NumFitPoints);
            Assert.Equal(60.0, spline.ControlPoints[1].Y, 9);
            Assert.Equal(4, spline.ControlPoints.Count);
        }

        [Fact]
        public void ANewColourAlone_LeavesTheSplineBitForBit()
        {
            // No fit data change: the control points are not fitted again, the text of the control points stays.
            CadCommandSession session = Make(Square4, 4);
            string controls = string.Join(
                ";",
                Spline(session).ControlPoints.Select(p => p.X.ToString("R") + "," + p.Y.ToString("R"))
            );

            Assert.NotEqual("nil", Mod(session, "(setg l 62 5)"));

            Assert.Equal(5, Spline(session).ColorIndex);
            Assert.Equal(
                controls,
                string.Join(";", Spline(session).ControlPoints.Select(p => p.X.ToString("R") + "," + p.Y.ToString("R")))
            );
        }
    }
}

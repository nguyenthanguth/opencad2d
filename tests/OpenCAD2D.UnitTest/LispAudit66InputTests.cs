using System;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Geometry;
using OpenCAD2D.Lisp;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// AutoCAD 2021 parity tests for audit66 rows 1, 2, 5, 8, 10 and 12 (AutoLISP <c>getangle</c>, <c>getorient</c>,
    /// <c>getdist</c>, <c>getpoint</c>, <c>getcorner</c> and <c>getreal</c>).
    /// </summary>
    public sealed class LispAudit66InputTests : IDisposable
    {
        private static readonly Tolerance Tol = new Tolerance(1e-5, 1e-5);

        public void Dispose() => WaitingRoutines.EndAll();

        private static CadCommandSession NewSession() => Session(Blank());

        private static string[] Lines(CadCommandSession session) => session.History.Select(l => l.TrimEnd()).ToArray();

        private static double Real(CadCommandSession session, string symbol) =>
            Assert.IsType<double>(session.Lisp.Run(symbol).Value);

        private static GeoPoint3 Point3(CadCommandSession session, string symbol)
        {
            var list = Assert.IsType<LispCons>(session.Lisp.Run(symbol).Value);
            double x = Convert.ToDouble(list.Car);
            var second = Assert.IsType<LispCons>(list.Cdr);
            double y = Convert.ToDouble(second.Car);
            var third = Assert.IsType<LispCons>(second.Cdr);
            double z = Convert.ToDouble(third.Car);
            Assert.Null(third.Cdr);
            return new GeoPoint3(x, y, z);
        }

        [Fact]
        public void Audit66_Row1_GetangleAndGetorient_RespectAngbaseAndAngdir()
        {
            // AutoCAD 2021 (audit66/08 L510-560, li66a/probe): all 4 (ANGBASE, ANGDIR) combinations.
            var cases = new[]
            {
                (
                    ab: 0.0,
                    ad: 0,
                    ga0: 0.0,
                    ga30: 0.523599,
                    gaE: 0.0,
                    gaN: 1.5708,
                    go0: 0.0,
                    go30: 0.523599,
                    goE: 0.0,
                    goN: 1.5708
                ),
                (
                    ab: Math.PI / 2.0,
                    ad: 0,
                    ga0: 0.0,
                    ga30: 0.523599,
                    gaE: 4.71239,
                    gaN: 0.0,
                    go0: 1.5708,
                    go30: 2.0944,
                    goE: 0.0,
                    goN: 1.5708
                ),
                (
                    ab: 0.0,
                    ad: 1,
                    ga0: 0.0,
                    ga30: 5.75959,
                    gaE: 0.0,
                    gaN: 1.5708,
                    go0: 0.0,
                    go30: 5.75959,
                    goE: 0.0,
                    goN: 1.5708
                ),
                (
                    ab: Math.PI / 2.0,
                    ad: 1,
                    ga0: 0.0,
                    ga30: 5.75959,
                    gaE: 4.71239,
                    gaN: 0.0,
                    go0: 1.5708,
                    go30: 1.0472,
                    goE: 0.0,
                    goN: 1.5708
                ),
            };

            foreach (var c in cases)
            {
                CadCommandSession s = NewSession();
                s.Document.Database.Angbase = c.ab;
                s.Document.Database.Angdir = c.ad != 0;

                Run(s, "(setq ga0 (getangle \"1: \"))", "0");
                Run(s, "(setq ga30 (getangle \"2: \"))", "30");
                Run(s, "(setq gae (getangle '(0 0) \"3: \"))", "1,0");
                Run(s, "(setq gan (getangle '(0 0) \"4: \"))", "0,1");
                Run(s, "(setq go0 (getorient \"5: \"))", "0");
                Run(s, "(setq go30 (getorient \"6: \"))", "30");
                Run(s, "(setq goe (getorient '(0 0) \"7: \"))", "1,0");
                Run(s, "(setq gon (getorient '(0 0) \"8: \"))", "0,1");

                Assert.Equal(c.ga0, Real(s, "ga0"), 4);
                Assert.Equal(c.ga30, Real(s, "ga30"), 4);
                Assert.Equal(c.gaE, Real(s, "gae"), 4);
                Assert.Equal(c.gaN, Real(s, "gan"), 4);
                Assert.Equal(c.go0, Real(s, "go0"), 4);
                Assert.Equal(c.go30, Real(s, "go30"), 4);
                Assert.Equal(c.goE, Real(s, "goe"), 4);
                Assert.Equal(c.goN, Real(s, "gon"), 4);
            }

            // << and <<< overrides bypass ANGBASE/ANGDIR for both getangle and getorient, and bit 2 checks the final angle.
            CadCommandSession ov = NewSession();
            ov.Document.Database.Angbase = Math.PI / 2.0;
            ov.Document.Database.Angdir = true;

            Run(ov, "(setq a2 (getangle \"A: \"))", "<<30");
            Run(ov, "(setq a3 (getangle \"A: \"))", "<<<30");
            Run(ov, "(setq o2 (getorient \"O: \"))", "<<30");
            Run(ov, "(setq o3 (getorient \"O: \"))", "<<<30");

            Assert.Equal(0.523599, Real(ov, "a2"), 4);
            Assert.Equal(0.523599, Real(ov, "a3"), 4);
            Assert.Equal(0.523599, Real(ov, "o2"), 4);
            Assert.Equal(0.523599, Real(ov, "o3"), 4);

            Run(ov, "(progn (initget 2) (setq r1 (getangle '(0 0) \"A: \")))", "0,1", "1,0");
            Assert.Contains("Value must be nonzero.", Lines(ov));
            Assert.Equal(4.71239, Real(ov, "r1"), 4);

            Run(ov, "(progn (initget 2) (setq r2 (getorient \"O: \")))", "90", "0");
            Assert.Equal(1.5708, Real(ov, "r2"), 4);

            Run(ov, "(progn (initget 2) (setq r3 (getorient '(0 0) \"O: \")))", "1,0", "0,1");
            Assert.Equal(1.5708, Real(ov, "r3"), 4);
        }

        [Fact]
        public void Audit66_Row2_Getdist_3DDistanceAndInitgetBit64()
        {
            // AutoCAD 2021 (audit66/01 L237-262, 08 L160-250, 11 L180-206, li66a/probe):
            // without bit 64, getdist measures 3D distance including base Z, typed Z and ELEVATION.
            CadCommandSession s = NewSession();
            Run(s, "(setq d1 (getdist '(0 0 0) \"D: \"))", "3,4,12");
            Assert.Equal(13.0, Real(s, "d1"), 4);

            Run(s, "(setq d2 (getdist '(0 0 10) \"D: \"))", "3,4");
            Assert.Equal(Math.Sqrt(125.0), Real(s, "d2"), 4);

            Run(s, "(setq d3 (getdist \"D: \"))", "0,0,0", "3,4,12");
            Assert.Equal(13.0, Real(s, "d3"), 4);

            Run(s, "(progn (initget 2) (setq d4 (getdist '(0 0 10) \"D: \")))", "0,0");
            Assert.Equal(10.0, Real(s, "d4"), 4);

            s.Document.Database.Elevation = 5.0;
            Run(s, "(setq d5 (getdist '(0 0 0) \"D: \"))", "3,4");
            Assert.Equal(Math.Sqrt(50.0), Real(s, "d5"), 4);

            Run(s, "(setq d6 (getdist \"D: \"))", "0,0,0", "@3,4");
            Assert.Equal(5.0, Real(s, "d6"), 4);

            Run(s, "(setq d7 (getdist \"D: \"))", "0,0", "3,4,12");
            Assert.Equal(Math.Sqrt(74.0), Real(s, "d7"), 4);

            // With (initget 64), 3D coordinates are refused and distance is projected to 2D.
            Run(s, "(progn (initget 64) (setq p1 (getdist '(0 0 0) \"D: \")))", "3,4");
            Assert.Equal(5.0, Real(s, "p1"), 4);

            s.Document.Database.Elevation = 0.0;
            Run(s, "(progn (initget 64) (setq p2 (getdist '(0 0 10) \"D: \")))", "3,4");
            Assert.Equal(5.0, Real(s, "p2"), 4);

            CadCommandSession refuseBase = NewSession();
            Run(
                refuseBase,
                "(progn (initget 64) (setq r (getdist '(0 0 0) \"D: \")))",
                "3,4,12",
                "10<0,5",
                "10<0<30",
                "@3,4,12",
                "@3,4"
            );
            Assert.Equal(4, Lines(refuseBase).Count(l => l == "Requires numeric distance or second point."));
            Assert.Equal(5.0, Real(refuseBase, "r"), 4);

            CadCommandSession refuseTwo = NewSession();
            Run(refuseTwo, "(progn (initget 64) (setq r (getdist \"D: \")))", "0,0,10", "0,0", "3,4,12", "3,4");
            Assert.Equal(2, Lines(refuseTwo).Count(l => l == "Requires numeric distance or two points."));
            Assert.Equal(5.0, Real(refuseTwo, "r"), 4);

            CadCommandSession b66 = NewSession();
            Run(b66, "(progn (initget 66) (setq r (getdist '(0 0 10) \"D: \")))", "0,0", "3,4");
            Assert.Contains("Value must be nonzero.", Lines(b66));
            Assert.Equal(5.0, Real(b66, "r"), 4);

            // Bit 64 does not restrict getpoint or getangle.
            CadCommandSession other = NewSession();
            Run(other, "(progn (initget 64) (setq pt (getpoint \"P: \")))", "1,2,3");
            Assert.True(Point3(other, "pt").IsEqualTo(new GeoPoint3(1.0, 2.0, 3.0), Tol));
            Run(other, "(progn (initget 64) (setq ang (getangle '(0 0 0) \"A: \")))", "1,1,5");
            Assert.Equal(Math.PI / 4.0, Real(other, "ang"), 4);
        }

        [Fact]
        public void Audit66_Row5_GetpointAndGetcorner_HonourLimcheckAndInitgetBit8()
        {
            // AutoCAD 2021 (audit66/01 L117-194, 11 L306-335, li66a/probe):
            // LIMCHECK=1 refuses points outside limits on getpoint/getcorner (even under bit 128) unless bit 8 is set;
            // getdist and getangle ignore LIMCHECK.
            CadCommandSession s = NewSession();
            s.Document.Database.Limmin = new GeoPoint2(0.0, 0.0);
            s.Document.Database.Limmax = new GeoPoint2(12.0, 9.0);
            s.Document.Database.Limcheck = true;

            Run(s, "(setq p1 (getpoint \"Pt1: \"))", "100,100");
            Assert.True(s.IsRunning);
            Assert.Equal("**Outside limits", Lines(s).Last());
            Run(s, "5,5");
            Assert.False(s.IsRunning);
            Assert.True(Point3(s, "p1").IsEqualTo(new GeoPoint3(5.0, 5.0, 0.0), Tol));

            Run(s, "(progn (initget 8) (setq p2 (getpoint \"Pt2: \")))", "100,100");
            Assert.False(s.IsRunning);
            Assert.True(Point3(s, "p2").IsEqualTo(new GeoPoint3(100.0, 100.0, 0.0), Tol));

            Run(s, "(setq c1 (getcorner '(0 0) \"Cor1: \"))", "100,100");
            Assert.True(s.IsRunning);
            Assert.Equal("**Outside limits", Lines(s).Last());
            Run(s, "5,5");
            Assert.False(s.IsRunning);
            Assert.True(Point3(s, "c1").IsEqualTo(new GeoPoint3(5.0, 5.0, 0.0), Tol));

            Run(s, "(progn (initget 8) (setq c2 (getcorner '(0 0) \"Cor2: \")))", "100,100");
            Assert.False(s.IsRunning);
            Assert.True(Point3(s, "c2").IsEqualTo(new GeoPoint3(100.0, 100.0, 0.0), Tol));

            Run(s, "(progn (initget 128) (setq p3 (getpoint \"Pt3: \")))", "100,100");
            Assert.True(s.IsRunning);
            Assert.Equal("**Outside limits", Lines(s).Last());
            Run(s, "5,5");
            Assert.False(s.IsRunning);
            Assert.True(Point3(s, "p3").IsEqualTo(new GeoPoint3(5.0, 5.0, 0.0), Tol));

            Run(s, "(setq gd (getdist \"D: \"))", "100,100", "103,104");
            Assert.Equal(5.0, Real(s, "gd"), 4);

            Run(s, "(setq ga (getangle '(0 0) \"A: \"))", "100,100");
            Assert.Equal(Math.PI / 4.0, Real(s, "ga"), 4);
        }

        [Fact]
        public void Audit66_Row8_GetdistGetangleGetorient_PreferNumbersOverNumericKeywords()
        {
            // AutoCAD 2021 (audit66/07 L787-856, 10 L158-183, li66a/probe):
            // numeric keywords return numbers on getdist/getangle/getorient while getkword/getpoint return the keyword.
            CadCommandSession s = NewSession();

            Run(s, "(progn (initget \"1 2 3\") (setq gd (getdist \"D: \")))", "2");
            Assert.Equal(2.0, Real(s, "gd"), 6);

            Run(s, "(progn (initget \"1 2 3\") (setq ga (getangle \"A: \")))", "2");
            Assert.Equal(2.0 * Math.PI / 180.0, Real(s, "ga"), 6);

            Run(s, "(progn (initget \"1 2 3\") (setq go (getorient \"O: \")))", "2");
            Assert.Equal(2.0 * Math.PI / 180.0, Real(s, "go"), 6);

            Run(s, "(progn (initget \"1 2 3\") (setq gk (getkword \"K: \")))", "2");
            Assert.Equal("2", s.Lisp.Run("gk").Value);

            Run(s, "(progn (initget \"1 2 3\") (setq gp (getpoint \"P: \")))", "2");
            Assert.Equal("2", s.Lisp.Run("gp").Value);

            Run(s, "(progn (initget \"1/2 2\") (setq gf (getdist \"D: \")))", "1/2");
            Assert.Equal(0.5, Real(s, "gf"), 6);

            Run(s, "(progn (initget 2 \"0 1 2\") (setq g0 (getdist \"D: \")))", "0", "2");
            Assert.Contains("Value must be nonzero.", Lines(s));
            Assert.Equal(2.0, Real(s, "g0"), 6);

            Run(s, "(progn (initget \"1 2 3\") (setq g2p (getdist \"D: \")))", "0,0", "2");
            Assert.Equal(2.0, Real(s, "g2p"), 6);

            Run(s, "(progn (initget \"Yes No\") (setq gn (getangle \"A: \")))", "N");
            Assert.Equal(Math.PI / 2.0, Real(s, "gn"), 4);

            Run(s, "(progn (initget \"Yes No\") (setq gno (getangle \"A: \")))", "No");
            Assert.Equal("No", s.Lisp.Run("gno").Value);

            s.Document.Database.Angbase = Math.PI / 2.0;
            s.Document.Database.Angdir = true;
            Run(s, "(progn (initget \"30 60\") (setq ga30 (getangle \"A: \")))", "30");
            Run(s, "(progn (initget \"30 60\") (setq go30 (getorient \"O: \")))", "30");
            Assert.Equal(5.75959, Real(s, "ga30"), 4);
            Assert.Equal(1.0472, Real(s, "go30"), 4);
        }

        [Fact]
        public void Audit66_Row10_Getpoint_CylindricalSphericalAndRelativeLastpointZ()
        {
            // AutoCAD 2021 (audit66/04 L70-119, 10 L208-228, li66a/probe):
            // cylindrical r<ang,z, spherical r<ang1<ang2 (absolute, relative, world, ANGBASE/ANGDIR, AUNITS),
            // and relative @ input without base point inherits LASTPOINT.Z instead of ELEVATION.
            CadCommandSession s = NewSession();

            Run(s, "(setq p1 (getpoint \"P: \"))", "10<0,7");
            Assert.True(Point3(s, "p1").IsEqualTo(new GeoPoint3(10.0, 0.0, 7.0), Tol));

            Run(s, "(setq p2 (getpoint \"P: \"))", "10<0<30");
            Assert.True(Point3(s, "p2").IsEqualTo(new GeoPoint3(10.0 * Math.Cos(Math.PI / 6.0), 0.0, 5.0), Tol));

            Run(s, "(setq p3 (getpoint '(1 2 3) \"P: \"))", "@10<0,5");
            Assert.True(Point3(s, "p3").IsEqualTo(new GeoPoint3(11.0, 2.0, 8.0), Tol));

            Run(s, "(setq p4 (getpoint '(1 2 3) \"P: \"))", "@10<0<30");
            Assert.True(Point3(s, "p4").IsEqualTo(new GeoPoint3(1.0 + 10.0 * Math.Cos(Math.PI / 6.0), 2.0, 8.0), Tol));

            // ANGBASE=pi/2, ANGDIR=1 applies to both azimuth and elevation angle of spherical coordinates.
            s.Document.Database.Angbase = Math.PI / 2.0;
            s.Document.Database.Angdir = true;
            Run(s, "(setq ab1 (getpoint \"P: \"))", "10<0,7");
            Run(s, "(setq ab2 (getpoint \"P: \"))", "10<30,7");
            Run(s, "(setq ab3 (getpoint \"P: \"))", "10<0<30");
            Run(s, "(setq ab4 (getpoint \"P: \"))", "10<<0<30");
            Run(s, "(setq ab5 (getpoint \"P: \"))", "10<0<-30");
            Assert.True(Point3(s, "ab1").IsEqualTo(new GeoPoint3(0.0, 10.0, 7.0), Tol));
            Assert.True(Point3(s, "ab2").IsEqualTo(new GeoPoint3(5.0, 10.0 * Math.Sin(Math.PI / 3.0), 7.0), Tol));
            Assert.True(Point3(s, "ab3").IsEqualTo(new GeoPoint3(0.0, 5.0, 10.0 * Math.Sin(Math.PI / 3.0)), Tol));
            Assert.True(Point3(s, "ab4").IsEqualTo(new GeoPoint3(5.0, 0.0, 10.0 * Math.Sin(Math.PI / 3.0)), Tol));
            Assert.True(Point3(s, "ab5").IsEqualTo(new GeoPoint3(0.0, -5.0, 10.0 * Math.Sin(Math.PI / 3.0)), Tol));

            // AUNITS=3 (radians) and explicit degree mark on spherical elevation angle.
            s.Document.Database.Angbase = 0.0;
            s.Document.Database.Angdir = false;
            s.Document.Database.Aunits = 3;
            Run(s, "(setq r1 (getpoint \"P: \"))", "10<0<0.5235987756");
            Run(s, "(setq r2 (getpoint \"P: \"))", "10<0<30d");
            Assert.True(Point3(s, "r1").IsEqualTo(new GeoPoint3(10.0 * Math.Cos(Math.PI / 6.0), 0.0, 5.0), Tol));
            Assert.True(Point3(s, "r2").IsEqualTo(new GeoPoint3(10.0 * Math.Cos(Math.PI / 6.0), 0.0, 5.0), Tol));
            s.Document.Database.Aunits = 0;

            // Relative input without base point inherits LASTPOINT.Z, not ELEVATION.
            s.Document.Database.Elevation = 5.0;
            Run(s, "(setvar \"LASTPOINT\" '(10.0 20.0 30.0))");
            Run(s, "(setq l1 (getpoint \"P: \"))", "@5,6");
            Run(s, "(setq l2 (getpoint \"P: \"))", "@");
            Run(s, "(setq l3 (getpoint \"P: \"))", "@10<0");
            Run(s, "(setq l4 (getpoint \"P: \"))", "@10<0,5");
            Run(s, "(setq l5 (getpoint \"P: \"))", "@10<0<30");
            Run(s, "(setq w2 (getpoint \"P: \"))", "*1,2");
            Assert.True(Point3(s, "l1").IsEqualTo(new GeoPoint3(15.0, 26.0, 30.0), Tol));
            Assert.True(Point3(s, "l2").IsEqualTo(new GeoPoint3(10.0, 20.0, 30.0), Tol));
            Assert.True(Point3(s, "l3").IsEqualTo(new GeoPoint3(20.0, 20.0, 30.0), Tol));
            Assert.True(Point3(s, "l4").IsEqualTo(new GeoPoint3(20.0, 20.0, 35.0), Tol));
            Assert.True(
                Point3(s, "l5").IsEqualTo(new GeoPoint3(10.0 + 10.0 * Math.Cos(Math.PI / 6.0), 20.0, 35.0), Tol)
            );
            Assert.True(Point3(s, "w2").IsEqualTo(new GeoPoint3(1.0, 2.0, 0.0), Tol));

            // World * prefix with translated UCS origin (10, 20, 5).
            s.Document.Database.Elevation = 0.0;
            s.Document.Ucs.SetCurrent(new CadUcs(new GeoPoint3(10.0, 20.0, 5.0), GeoVector3.XAxis, GeoVector3.YAxis));
            Run(s, "(setq u1 (getpoint \"P: \"))", "*10<0,7");
            Run(s, "(setq u2 (getpoint \"P: \"))", "*10<0<30");
            Run(s, "(setq u3 (getpoint \"P: \"))", "*1,2");
            Assert.True(Point3(s, "u1").IsEqualTo(new GeoPoint3(0.0, -20.0, 2.0), Tol));
            Assert.True(
                Point3(s, "u2").IsEqualTo(new GeoPoint3(10.0 * Math.Cos(Math.PI / 6.0) - 10.0, -20.0, 0.0), Tol)
            );
            Assert.True(Point3(s, "u3").IsEqualTo(new GeoPoint3(-9.0, -18.0, -5.0), Tol));
        }

        [Fact]
        public void Audit66_Row12_Getreal_FractionsNonZeroTinyValuesAndExponentBounds()
        {
            // AutoCAD 2021 (audit66/03 L263-355, 08 L626-679, li66a/probe):
            // fractions (1/2, -1/2, +1/2, 1-1/2), no feet/inches even in LUNITS=3/4,
            // exact nonzero check for bit 2/6 (1e-13, 1e-99), and exponent range [-99, 99].
            CadCommandSession s = NewSession();

            s.Document.Database.Lunits = 2;
            Run(s, "(setq f1 (getreal \"R: \"))", "1/2");
            Run(s, "(setq f2 (getreal \"R: \"))", "-1/2");
            Run(s, "(setq f3 (getreal \"R: \"))", "+1/2");
            Run(s, "(setq f4 (getreal \"R: \"))", "1-1/2");
            Assert.Equal(0.5, Real(s, "f1"), 9);
            Assert.Equal(-0.5, Real(s, "f2"), 9);
            Assert.Equal(0.5, Real(s, "f3"), 9);
            Assert.Equal(1.5, Real(s, "f4"), 9);

            Run(s, "(progn (initget \"1/2 2\") (setq fk (getreal \"R: \")))", "1/2");
            Assert.Equal(0.5, Real(s, "fk"), 9);

            s.Document.Database.Lunits = 4;
            Run(s, "(setq f5 (getreal \"R: \"))", "1'6\"", "1/2");
            Assert.Contains("Requires numeric value.", Lines(s));
            Assert.Equal(0.5, Real(s, "f5"), 9);

            s.Document.Database.Lunits = 2;
            Run(s, "(setq bad (getreal \"R: \"))", "1/0", "1.5/2", "1");
            Assert.Equal(1.0, Real(s, "bad"), 9);

            // Bit 2 and bit 6 accept tiny nonzero values such as 1e-13, -1e-13 and 1e-99.
            Run(s, "(progn (initget 2) (setq t1 (getreal \"R: \")))", "0", "0.0", "1e-13");
            Assert.Equal(1e-13, Real(s, "t1"));
            Run(s, "(progn (initget 2) (setq t2 (getreal \"R: \")))", "-1e-13");
            Assert.Equal(-1e-13, Real(s, "t2"));
            Run(s, "(progn (initget 2) (setq t3 (getreal \"R: \")))", "1e-99");
            Assert.Equal(1e-99, Real(s, "t3"));
            Run(s, "(progn (initget 6) (setq t4 (getreal \"R: \")))", "0", "-1", "1e-13");
            Assert.Equal(1e-13, Real(s, "t4"));
            Run(s, "(progn (initget 2) (setq td (getdist \"D: \")))", "1e-13");
            Assert.Equal(1e-13, Real(s, "td"));
            Run(s, "(progn (initget 2) (setq ta (getangle \"A: \")))", "1e-13");
            Assert.Equal(1e-13 * Math.PI / 180.0, Real(s, "ta"), 15);

            // Exponent bounds: [-99, 99] accepted, outside [-99, 99] refused.
            Run(s, "(setq e1 (getreal \"R: \"))", "1e-99");
            Run(s, "(setq e2 (getreal \"R: \"))", "1e99");
            Run(s, "(setq e3 (getreal \"R: \"))", "9.9e99");
            Run(s, "(setq e4 (getreal \"R: \"))", "0.5e-99");
            Run(s, "(setq e5 (getreal \"R: \"))", "1e099");
            Assert.Equal(1e-99, Real(s, "e1"));
            Assert.Equal(1e99, Real(s, "e2"));
            Assert.Equal(9.9e99, Real(s, "e3"));
            Assert.Equal(0.5e-99, Real(s, "e4"));
            Assert.Equal(1e99, Real(s, "e5"));

            CadCommandSession expRefuse = NewSession();
            Run(expRefuse, "(setq er (getreal \"R: \"))", "1e-100", "1e100", "0e200", "1");
            Assert.Equal(3, Lines(expRefuse).Count(l => l == "Requires numeric value."));
            Assert.Equal(1.0, Real(expRefuse, "er"), 9);
        }
    }
}

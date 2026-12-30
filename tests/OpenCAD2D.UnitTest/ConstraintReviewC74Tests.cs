using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// What the review of C74 found: a STRETCH of a tied line, a symmetry whose first line is rotated, and lines an edit of
    /// something else moved. The figures of the STRETCH and the symmetry are AutoCAD 2021's (accoreconsole).
    /// </summary>
    public sealed class ConstraintReviewC74Tests
    {
        private static (CadDocument, CadCommandSession) Two(string first, string second, string constraint)
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(
                session,
                "(command \"_.LINE\" " + first + " \"\")",
                "(command \"_.LINE\" " + second + " \"\")",
                constraint
            );
            return (document, session);
        }

        private const string A = "\"0,0\" \"100,20\"";
        private const string B = "\"150,80\" \"230,140\"";

        // STRETCH of the end, or the start, of the first line by 15,35.
        private static void Stretch(CadCommandSession session, string window) =>
            Run(session, "(command \"_.STRETCH\" \"_C\" " + window + " \"\" \"_non\" \"0,0\" \"_non\" \"15,35\")");

        private const string AtEnd = "\"_non\" \"99,19\" \"_non\" \"101,21\"";
        private const string AtStart = "\"_non\" \"-1,-1\" \"_non\" \"1,1\"";

        private static void IsLine(DxfLine line, double x1, double y1, double x2, double y2)
        {
            Near(new GeoPoint3(x1, y1, 0), line.StartPoint, 1E-4);
            Near(new GeoPoint3(x2, y2, 0), line.EndPoint, 1E-4);
        }

        private static DxfLine Line(CadDocument document, int index) => All<DxfLine>(document.ModelSpace)[index];

        [Fact]
        public void AParallelLineNamedFirstTurnsAboutItsStartAtAStretchOfTheOther()
        {
            (CadDocument document, CadCommandSession session) = Two(
                "\"20,20\" \"100,20\"",
                "\"30,60\" \"110,60\"",
                "(command \"_.GCPARALLEL\" \"54,60\" \"44,20\")"
            );

            Run(
                session,
                "(command \"_.STRETCH\" \"_C\" \"_non\" \"99,19\" \"_non\" \"101,21\" \"\" \"_non\" \"0,0\" \"_non\" \"15,35\")"
            );

            IsLine(Line(document, 1), 30, 60, 105.06744935, 87.65642871);
        }

        [Fact]
        public void APerpendicularLineTurnsAboutItsStartAtAStretchOfTheOther()
        {
            (CadDocument document, CadCommandSession session) = Two(
                "\"20,20\" \"100,20\"",
                "\"30,60\" \"110,60\"",
                "(command \"_.GCPERPENDICULAR\" \"44,20\" \"54,60\")"
            );

            Run(
                session,
                "(command \"_.STRETCH\" \"_C\" \"_non\" \"99,19\" \"_non\" \"101,21\" \"\" \"_non\" \"0,0\" \"_non\" \"15,35\")"
            );

            IsLine(Line(document, 1), 30, 60, 2.34357129, 135.06744935);
        }

        [Fact]
        public void ALineWithItsStartOnAStretchedLineKeepsItsEnd()
        {
            (CadDocument document, CadCommandSession session) = Two(
                A,
                B,
                "(command \"_.GCCOINCIDENT\" \"150,80\" \"_O\" \"30,6\")"
            );
            DxfLine on = Line(document, 0);
            GeoPoint3 end = on.EndPoint;
            GeoPoint3 tied = Line(document, 1).StartPoint;

            Run(
                session,
                "(command \"_.STRETCH\" \"_C\" \"_non\" (list "
                    + (end.X - 1).ToString("R", System.Globalization.CultureInfo.InvariantCulture)
                    + " "
                    + (end.Y - 1).ToString("R", System.Globalization.CultureInfo.InvariantCulture)
                    + ") \"_non\" (list "
                    + (end.X + 1).ToString("R", System.Globalization.CultureInfo.InvariantCulture)
                    + " "
                    + (end.Y + 1).ToString("R", System.Globalization.CultureInfo.InvariantCulture)
                    + ") \"\" \"_non\" \"0,0\" \"_non\" \"15,35\")"
            );

            // The other end stays, the length too, and the start goes to the line.
            DxfLine tie = Line(document, 1);
            Near(new GeoPoint3(230, 140, 0), tie.EndPoint, 1E-4);
            Assert.Equal(100.0, tie.StartPoint.DistanceTo(tie.EndPoint), 4);
            Assert.True(tie.StartPoint.DistanceTo(tied) > 10.0);
        }

        [Fact]
        public void ALineATwoPointLevelTiesToAStretchedEndKeepsItsOtherEnd()
        {
            (CadDocument document, CadCommandSession session) = Two(
                A,
                "\"150,20\" \"230,80\"",
                "(command \"_.GCHORIZONTAL\" \"_2P\" \"100,20\" \"150,20\")"
            );

            Stretch(session, AtEnd);

            IsLine(Line(document, 1), 133.17541634, 55, 230, 80);

            Assert.True(document.Undo());
            IsLine(Line(document, 1), 150, 20, 230, 80);
            Assert.True(document.Redo());
            IsLine(Line(document, 1), 133.17541634, 55, 230, 80);
        }

        [Fact]
        public void ACircleTangentToAStretchedLineFollowsIt()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(
                session,
                "(command \"_.LINE\" " + A + " \"\")",
                "(command \"_.CIRCLE\" \"150,80\" \"30\")",
                "(command \"_.GCTANGENT\" \"30,6\" \"132.34,104.25\")"
            );

            Stretch(session, AtEnd);

            IsLine(Line(document, 0), 0, 0, 115, 55);
            Near(new GeoPoint3(161.93338982, 44.19192874, 0), All<DxfCircle>(document.ModelSpace)[0].Center, 1E-4);
        }

        [Fact]
        public void ASymmetricLineKeepsItsLengthWhereTheFirstIsRotated()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(
                session,
                "(command \"_.LINE\" " + A + " \"\")",
                "(command \"_.LINE\" " + B + " \"\")",
                "(command \"_.LINE\" \"120,-50\" \"130,150\" \"\")",
                "(command \"_.GCSYMMETRIC\" \"30,6\" \"174,98\" \"123,10\")"
            );
            DxfLine first = Line(document, 0);

            Run(session, "(command \"_.ROTATE\" (handent \"" + first.Handle + "\") \"\" \"_non\" \"0,0\" \"30\")");

            IsLine(Line(document, 1), 175.17483085, 62.09398049, 243.33030661, -11.08273114);
            IsLine(Line(document, 2), 120, -50, 130, 150);

            double length = Line(document, 1).StartPoint.DistanceTo(Line(document, 1).EndPoint);
            Assert.True(document.Undo());
            IsLine(Line(document, 0), 0, 0, 100, 20);
            Assert.True(document.Redo());
            IsLine(Line(document, 1), 175.17483085, 62.09398049, 243.33030661, -11.08273114);
            Assert.Equal(100.0, length, 6);
        }

        [Theory]
        [InlineData(0.0)]
        [InlineData(1000000.0)]
        public void TwoCollinearLinesNobodyTouchedStayToTheBitWhenAnotherLineIsMoved(double away)
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            string At(double x, double y) =>
                "\""
                + (x + away).ToString("R", System.Globalization.CultureInfo.InvariantCulture)
                + ","
                + (y + away).ToString("R", System.Globalization.CultureInfo.InvariantCulture)
                + "\"";
            Run(
                session,
                "(command \"_.LINE\" " + At(0, 2000) + " " + At(100, 2020) + " \"\")",
                "(command \"_.LINE\" " + At(150, 2080) + " " + At(230, 2140) + " \"\")",
                "(command \"_.GCCOLLINEAR\" " + At(30, 2006) + " " + At(174, 2098) + ")",
                "(command \"_.LINE\" " + At(0, 0) + " " + At(100, 20) + " \"\")",
                "(command \"_.LINE\" " + At(150, 80) + " " + At(230, 140) + " \"\")",
                "(command \"_.GCPARALLEL\" " + At(30, 6) + " " + At(174, 98) + ")",
                "(command \"_.LINE\" " + At(400, 0) + " " + At(470, 13) + " \"\")",
                "(command \"_.CIRCLE\" " + At(500, 90) + " \"30\")",
                "(command \"_.GCTANGENT\" " + At(421, 3.9) + " " + At(470, 90) + ")",
                "(command \"_.GCFIX\" " + At(400, 0) + ")",
                "(command \"_.LINE\" " + At(600, 0) + " " + At(650, 70) + " \"\")",
                "(command \"_.LINE\" " + At(650, 70) + " " + At(720, 40) + " \"\")",
                "(command \"_.GCCOINCIDENT\" " + At(645, 63) + " " + At(657, 67) + ")",
                "(command \"_.GCFIX\" " + At(720, 40) + ")"
            );
            DxfLine one = Line(document, 0);
            DxfLine other = Line(document, 1);
            GeoPoint3 a = one.StartPoint;
            GeoPoint3 b = one.EndPoint;
            GeoPoint3 c = other.StartPoint;
            GeoPoint3 d = other.EndPoint;
            DxfLine moved = Line(document, 2);

            Run(
                session,
                "(command \"_.MOVE\" (handent \""
                    + moved.Handle
                    + "\") \"\" \"_non\" \"0,0\" \"_non\" \"39.22322703,7.84464541\")"
            );

            Assert.Equal(a, Line(document, 0).StartPoint);
            Assert.Equal(b, Line(document, 0).EndPoint);
            Assert.Equal(c, Line(document, 1).StartPoint);
            Assert.Equal(d, Line(document, 1).EndPoint);
        }
    }
}

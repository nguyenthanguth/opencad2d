using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>The grips of dimensions, as AutoCAD 2021 gives them, dragged with no window: the points rewritten, the picture drawn anew.</summary>
    public class DimensionGripTests
    {
        /// <summary>A blank drawing with a level dimension of 100 from (0, 0) to (100, 0), its line 30 below.</summary>
        private static CadDocument WithDimension(out CadCommandSession session, out string handle)
        {
            CadDocument document = Blank();
            document.Database.DimStyleTable["Standard"].Dimtad = 1;
            session = Session(document);
            Run(session, "DLI", P(0, 0), P(100, 0), P(50, -30));
            handle = Assert.Single(All<DxfRotatedDimension>(document.ModelSpace)).Handle;
            return document;
        }

        private static string Words(DxfDimension dimension) =>
            dimension.DimBlock.OfType<DxfMText>().Single(m => !m.IsErased).Contents;

        [Fact]
        public void ALinearDimensionHasItsTwoOriginsTheTwoEndsOfItsLineAndItsWords()
        {
            CadDocument document = WithDimension(out _, out string handle);
            IReadOnlyList<CadGrip> grips = CadGrips.Of(document.FindEntity(handle));

            Assert.Equal(
                new[]
                {
                    CadGripKind.DefinitionPoint,
                    CadGripKind.DefinitionPoint,
                    CadGripKind.DimensionLine,
                    CadGripKind.DimensionLine,
                    CadGripKind.Text,
                },
                grips.Select(g => g.Kind)
            );
            Near(P(0, 0), grips[0].Point);
            Near(P(100, 0), grips[1].Point);
            Near(P(0, -30), grips[2].Point);
            Near(P(100, -30), grips[3].Point);
            Assert.Equal(50, grips[4].Point.X, 9);
            Assert.True(grips[4].Point.Y > -30, "The words stand above the line at DIMTAD 1.");
        }

        [Fact]
        public void ASecondOriginDragged_MeasuresAnew_TheLineStaysWhereItWas_OneUndoStep()
        {
            CadDocument document = WithDimension(out _, out string handle);
            string start = document.Database.ToText();

            Assert.True(document.GripDrag(handle, 1, P(150, 10)).Succeeded);

            var dimension = Entity<DxfRotatedDimension>(document, handle);
            Near(new GeoPoint3(150, 10, 0), dimension.XLine2Point);
            Near(new GeoPoint3(150, -30, 0), dimension.DimLinePoint);
            Assert.Equal(150, dimension.Measurement, 9);
            Assert.Contains("150", Words(dimension), StringComparison.Ordinal);
            Assert.Equal("GRIP", document.NextUndo.Name);
            AssertReopens(document);

            Assert.True(document.Undo());
            Assert.Equal(start, document.Database.ToText());
        }

        [Fact]
        public void AnEndOfTheLineDragged_MovesTheLineThroughThePoint_AndWordsPlacedGoWithIt()
        {
            CadDocument document = WithDimension(out CadCommandSession session, out string handle);

            Assert.True(document.GripDrag(handle, 2, P(20, -60)).Succeeded);
            var dimension = Entity<DxfRotatedDimension>(document, handle);
            Near(new GeoPoint3(100, -60, 0), dimension.DimLinePoint);
            Assert.Equal(100, dimension.Measurement, 9);
            Near(P(0, -60), CadGrips.Of(dimension)[2].Point);

            // Words placed by DIMTEDIT at (80, -40) go down by the 20 the line goes down by.
            Run(session, "DIMTEDIT", new[] { handle }, P(80, -40));
            double line = Entity<DxfRotatedDimension>(document, handle).DimLinePoint.Y;
            Assert.True(document.GripDrag(handle, 3, P(100, line - 20)).Succeeded);
            dimension = Entity<DxfRotatedDimension>(document, handle);
            Assert.False(dimension.UsingDefaultTextPosition);
            Assert.Equal(line - 20, dimension.DimLinePoint.Y, 9);
            Near(new GeoPoint3(80, -60, 0), dimension.TextPosition);
        }

        [Fact]
        public void TheWordsDragged_GoWhereDimteditPutsThem_TheLineWithThemAtDimtmove0()
        {
            CadDocument document = WithDimension(out _, out string handle);
            var dimension = Entity<DxfRotatedDimension>(document, handle);
            DxfDimStyleTableRecord style = dimension.GetDimstyleData();
            double scale = style.Dimscale > 0.0 ? style.Dimscale : 1.0;
            double lift = Math.Abs(style.Dimgap) * scale + dimension.Dimtxt * scale / 2.0;

            Assert.True(document.GripDrag(handle, 4, P(60, -50)).Succeeded);

            dimension = Entity<DxfRotatedDimension>(document, handle);
            Assert.False(dimension.UsingDefaultTextPosition);
            // As AutoCAD 2021's DIMTEDIT: the line through the point, the words above it there.
            Near(new GeoPoint3(60, -50, 0), dimension.TextPosition);
            Near(new GeoPoint3(100, -50, 0), dimension.DimLinePoint);
            Near(
                new GeoPoint3(60, -50 + lift, 0),
                dimension.DimBlock.OfType<DxfMText>().Single(m => !m.IsErased).Location,
                0.05
            );
            Near(P(60, -50), CadGrips.Of(dimension)[4].Point);
        }

        [Fact]
        public void AnAlignedDimensionsOriginDragged_KeepsItsLineThroughThePointItHad()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "DAL", P(0, 0), P(60, 60), P(-20, 20));
            var dimension = Assert.Single(All<DxfAlignedDimension>(document.ModelSpace));

            Assert.True(document.GripDrag(dimension.Handle, 1, P(100, 0)).Succeeded);

            dimension = Entity<DxfAlignedDimension>(document, dimension.Handle);
            Assert.Equal(100, dimension.Measurement, 9);
            // AutoCAD 2021 (accoreconsole): group 10 was (40, 80), and the level line through it stays 80 up.
            Near(new GeoPoint3(100, 80, 0), dimension.DimLinePoint, 1E-9);
            AssertReopens(document);
        }

        [Fact]
        public void ARadiusChordPointGoesRoundItsCircle_AndADiametersTwoPointsTurnTogether()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "C", P(300, 0), "20");
            Run(session, "DRA", P(320, 0), P(340, 10));
            Run(session, "C", P(0, 0), "20");
            Run(session, "DDI", P(-20, 0), P(-40, -40));
            var radial = Assert.Single(All<DxfRadialDimension>(document.ModelSpace));
            var diametric = Assert.Single(All<DxfDiametricDimension>(document.ModelSpace));

            Assert.Equal(
                new[] { CadGripKind.DefinitionPoint, CadGripKind.DefinitionPoint, CadGripKind.Text },
                CadGrips.Of(radial).Select(g => g.Kind)
            );
            Assert.Equal(
                new[] { CadGripKind.DefinitionPoint, CadGripKind.DefinitionPoint, CadGripKind.Text },
                CadGrips.Of(diametric).Select(g => g.Kind)
            );

            Assert.True(document.GripDrag(radial.Handle, 0, P(300, 50)).Succeeded);
            radial = Entity<DxfRadialDimension>(document, radial.Handle);
            Near(new GeoPoint3(300, 20, 0), radial.ChordPoint, 1E-9);
            Assert.Equal(20, radial.Measurement, 9);

            Assert.True(document.GripDrag(diametric.Handle, 0, P(0, 100)).Succeeded);
            diametric = Entity<DxfDiametricDimension>(document, diametric.Handle);
            Near(new GeoPoint3(0, 20, 0), diametric.ChordPoint, 1E-9);
            Near(new GeoPoint3(0, -20, 0), diametric.FarChordPoint, 1E-9);
            Assert.Equal(40, diametric.Measurement, 9);

            Assert.True(document.GripDrag(radial.Handle, 0, P(300, 0)).Refused);
            AssertReopens(document);
        }

        [Fact]
        public void AnAnglesVertexLinePointsArcAndWords_AreItsGrips_AndALinePointDraggedMeasuresAnew()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "DAN", Enter, P(0, 0), P(100, 0), P(100, 100), P(40, 15));
            var angular = Assert.Single(All<DxfPoint3AngularDimension>(document.ModelSpace));
            IReadOnlyList<CadGrip> grips = CadGrips.Of(angular);

            Assert.Equal(
                new[]
                {
                    CadGripKind.DefinitionPoint,
                    CadGripKind.DefinitionPoint,
                    CadGripKind.DefinitionPoint,
                    CadGripKind.DimensionLine,
                    CadGripKind.Text,
                },
                grips.Select(g => g.Kind)
            );
            Near(P(0, 0), grips[0].Point);
            Assert.Equal(Math.PI / 4.0, angular.Measurement, 9);

            int line = (grips[2].Point - P(100, 100)).Length < 1E-9 ? 2 : 1;
            Assert.True(document.GripDrag(angular.Handle, line, P(0, 100)).Succeeded);
            angular = Entity<DxfPoint3AngularDimension>(document, angular.Handle);
            Assert.Equal(Math.PI / 2.0, angular.Measurement, 9);

            // The arc runs through the point dragged to; AutoCAD 2021 writes its arc point a third round from the first ray.
            Assert.True(document.GripDrag(angular.Handle, 3, P(60, 10)).Succeeded);
            GeoPoint3 arc = Entity<DxfPoint3AngularDimension>(document, angular.Handle).ArcPoint;
            Assert.Equal(52.6783, arc.X, 4);
            Assert.Equal(30.4138, arc.Y, 4);
            AssertReopens(document);
        }

        [Fact]
        public void AnOrdinatesFeatureAndLeaderEnd_AreItsGrips()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "DOR", P(300, 40), P(360, 45));
            var ordinate = Assert.Single(All<DxfOrdinateDimension>(document.ModelSpace));
            IReadOnlyList<CadGrip> grips = CadGrips.Of(ordinate);
            string words = Words(ordinate);

            Assert.Equal(4, grips.Count);
            Near(P(300, 40), grips[0].Point);
            Near(new GeoPoint2(ordinate.LeaderEndPoint.X, ordinate.LeaderEndPoint.Y), grips[1].Point);
            Near(new GeoPoint2(ordinate.Origin.X, ordinate.Origin.Y), grips[2].Point);
            Assert.Equal(CadGripKind.Text, grips[3].Kind);

            Assert.True(document.GripDrag(ordinate.Handle, 0, P(310, 47)).Succeeded);
            ordinate = Entity<DxfOrdinateDimension>(document, ordinate.Handle);
            Near(new GeoPoint3(310, 47, 0), ordinate.DefiningPoint);
            Assert.NotEqual(words, Words(ordinate));
        }

        [Fact]
        public void StretchOfAGripEdit_OnADimensionsOrigin_MeasuresAnewAsTheDragDoes()
        {
            CadDocument document = WithDimension(out CadCommandSession session, out string handle);

            Assert.True(session.StartGripEdit(new[] { new KeyValuePair<string, int>(handle, 1) }));
            Run(session, P(150, 10));

            var dimension = Entity<DxfRotatedDimension>(document, handle);
            Assert.False(session.IsRunning);
            Assert.Equal(150, dimension.Measurement, 9);
            Near(new GeoPoint3(150, -30, 0), dimension.DimLinePoint);
            Assert.Contains("150", Words(dimension), StringComparison.Ordinal);
        }

        [Fact]
        public void AnOriginDraggedOntoTheOther_WouldMeasureNothingAndIsRefused()
        {
            CadDocument document = WithDimension(out _, out string handle);

            CadEditResult refused = document.GripDrag(handle, 1, P(0, 40));

            Assert.True(refused.Refused);
            Assert.Equal("The dimension would measure nothing with its grip there.", refused.Message);
            Assert.Equal("DIMLINEAR", document.NextUndo.Name);
        }

        /// <summary>An arc from one angle to another and its arc length through a point, under the Standard style of a metric drawing with DIMTAD 1.</summary>
        private static CadDocument ArcMeasured(
            GeoPoint2 center,
            double radius,
            double from,
            double to,
            GeoPoint2 at,
            out CadCommandSession session,
            out string handle
        )
        {
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "arc.dxf");
            session = Session(document);
            GeoPoint2 Round(double degrees) =>
                new GeoPoint2(
                    center.X + radius * Math.Cos(degrees * Math.PI / 180.0),
                    center.Y + radius * Math.Sin(degrees * Math.PI / 180.0)
                );
            Run(session, "DIMTAD", "1", "DIMDSEP", ".");
            Run(session, "ARC", "C", center, Round(from), Round(to));
            Run(session, "DIMARC", Round(from + (((to - from) + 360.0) % 360.0) / 2.0), at);
            handle = Assert.Single(All<DxfArcDimension>(document.ModelSpace)).Handle;
            return document;
        }

        private static void Drag(CadDocument document, string handle, GeoPoint2 grip, GeoPoint2 to)
        {
            IReadOnlyList<CadGrip> grips = CadGrips.Of(document.FindEntity(handle));
            int at = Enumerable
                .Range(0, grips.Count)
                .OrderBy(i => (grips[i].Point - grip).Length)
                .ThenBy(i => i)
                .First();
            Assert.True(document.GripDrag(handle, at, to).Succeeded);
        }

        [Fact]
        public void AnArcLengthsEndDraggedOffItsRadius_HasItsArcPointBetweenWhereTheExtensionLinesMeetItsArc()
        {
            CadDocument document = ArcMeasured(
                P(-6.0645, 14.9514),
                29.1577,
                114.1443,
                166.2020,
                P(-34.6235, 38.7686),
                out _,
                out string handle
            );

            // The first origin dragged 3.3 further out than the second: AutoCAD 2021 writes these.
            Drag(document, handle, P(-17.9911, 41.5583), P(-18.2938, 45.0546));

            var arc = Entity<DxfArcDimension>(document, handle);
            Near(P(-30.2212, 43.2238), new GeoPoint2(arc.ArcPoint.X, arc.ArcPoint.Y), 2E-3);
            Assert.Contains("30.68", Words(arc), StringComparison.Ordinal);
            AssertReopens(document);
        }

        [Fact]
        public void AnArcLengthsEndDraggedPastTheOther_IsReadOnTheEndItsSweepStartsAt()
        {
            CadDocument document = ArcMeasured(
                P(4.3316, -12.1956),
                36.1260,
                256.6763,
                52.7542,
                P(41.8260, -29.9070),
                out CadCommandSession session,
                out string handle
            );
            Run(session, "ROTATE", new[] { handle }, Enter, P(2.0564, -5.0358), "90");

            // The second origin is 36.13 from the centre, the first dragged to 4.76 from it, and the arc point is on the
            // side that runs from the second to the first: 36.13 times 293.67 degrees.
            Drag(document, handle, P(9.2162, -2.7607), P(10.3340, 1.8681));

            var arc = Entity<DxfArcDimension>(document, handle);
            Near(P(-11.1125, -38.9029), new GeoPoint2(arc.ArcPoint.X, arc.ArcPoint.Y), 2E-3);
            Assert.Contains("185.16", Words(arc), StringComparison.Ordinal);
            AssertReopens(document);
        }

        /// <summary>A metric drawing whose dimensions read in Arial, as the AutoCAD drawings these numbers come from.</summary>
        private static CadCommandSession InArial(params (string Name, string Value)[] variables)
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            CadDocument document = CadDocument.From(database, "probe.dxf");
            database.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = "Probe", FileName = "arial.ttf" });
            CadCommandSession session = Session(document);
            Run(session, "DIMTXSTY", "Probe", "DIMDSEP", ".");

            foreach ((string name, string value) in variables)
            {
                Run(session, name, value);
            }

            return session;
        }

        private static GeoPoint2 Polar(GeoPoint2 from, double degrees, double distance) =>
            new GeoPoint2(
                from.X + distance * Math.Cos(degrees * Math.PI / 180.0),
                from.Y + distance * Math.Sin(degrees * Math.PI / 180.0)
            );

        private static double FromCentre(GeoPoint2 center, DxfDimension dimension) =>
            (new GeoPoint2(dimension.TextPosition.X, dimension.TextPosition.Y) - center).Length;

        /// <summary>A radius of 18.808 with its words placed 40 out, or where given.</summary>
        private static string Radius(CadCommandSession session, GeoPoint2 center, double words)
        {
            Run(session, "CIRCLE", center, "18.808");
            Run(session, "DIMRADIUS", Polar(center, 64.6328, 18.808), Polar(center, 64.6328, 40));
            string handle = Assert.Single(All<DxfRadialDimension>(session.Document.ModelSpace)).Handle;

            if (words != 40)
            {
                Assert.True(session.Document.GripDrag(handle, 2, Polar(center, 64.6328, words)).Succeeded);
            }

            return handle;
        }

        [Theory]
        [InlineData(40, 36, 32.4)]
        [InlineData(3, 2.7, 2.43)]
        public void ARadiussWordsPlacedByHand_ComeInATenthAtEveryDragOfItsChordPoint(
            double placed,
            double once,
            double twice
        )
        {
            CadCommandSession session = InArial();
            var center = P(18.0578, 16.4471);
            string handle = Radius(session, center, placed);
            CadDocument document = session.Document;

            Assert.True(document.GripDrag(handle, 0, Polar(center, 49.84, 18.808)).Succeeded);
            Assert.Equal(once, FromCentre(center, Entity<DxfRadialDimension>(document, handle)), 3);
            Assert.True(document.GripDrag(handle, 0, Polar(center, 30, 18.808)).Succeeded);
            Assert.Equal(twice, FromCentre(center, Entity<DxfRadialDimension>(document, handle)), 3);
            AssertReopens(document);
        }

        [Fact]
        public void ARadiussWordsPlacedByHand_AreRecordedWhereTheyAreDrawnOnceItsCentreMoves()
        {
            CadCommandSession session = InArial();
            var center = P(18.0578, 16.4471);
            string handle = Radius(session, center, 3);
            CadDocument document = session.Document;

            // AutoCAD 2021 brings words that stood by the old centre back inside the new circle: 8.01 from the new one.
            Assert.True(document.GripDrag(handle, 1, P(10, 20)).Succeeded);

            Assert.Equal(8.01, FromCentre(P(10, 20), Entity<DxfRadialDimension>(document, handle)), 2);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void AJoggedRadiussJog_StaysAsFarAlongFromHalfTheCentreDrawn_UnderTheChordPointAndTheWords(bool chord)
        {
            CadCommandSession session = InArial();
            var center = P(-18.1469, 4.5331);
            Run(session, "CIRCLE", center, "37.3022");
            var circle = Assert.Single(All<DxfCircle>(session.Document.ModelSpace));
            Run(
                session,
                "DIMJOGGED",
                new[] { circle.Handle },
                P(-3.6754, 8.1676),
                P(11.5367, 1.4647),
                P(1.5843, -1.0881)
            );
            CadDocument document = session.Document;
            string handle = Assert.Single(All<DxfRadialDimensionLarge>(document.ModelSpace)).Handle;

            Assert.True(document.GripDrag(handle, chord ? 0 : 3, Polar(center, 20, chord ? 37.3022 : 29.0)).Succeeded);

            var jogged = Entity<DxfRadialDimensionLarge>(document, handle);
            var jog = new GeoPoint2(jogged.JogPoint.X, jogged.JogPoint.Y);
            var along = Polar(center, 20, 1) - center;
            var across = new GeoVector2(-along.Y, along.X);
            Assert.Equal(22.542, (jog - center).X * along.X + (jog - center).Y * along.Y, 3);
            Assert.Equal(-0.767, (jog - center).X * across.X + (jog - center).Y * across.Y, 3);
            // Under the chord point the words come a tenth of the way to the jog's end on the radius.
            Assert.Equal(chord ? 28.816 : 29.0, FromCentre(center, jogged), 3);
            AssertReopens(document);
        }

        /// <summary>A radius or a diameter of 20 about the origin, chosen at 30 degrees, its words put 40 along it.</summary>
        private static string Placed(
            CadCommandSession session,
            string command,
            params (string Name, string Value)[] set
        )
        {
            foreach ((string name, string value) in set)
            {
                Run(session, name, value);
            }

            Run(session, "CIRCLE", P(0, 0), "20");
            var circle = Assert.Single(All<DxfCircle>(session.Document.ModelSpace));
            Run(session, command, new[] { circle.Handle }, Polar(P(0, 0), 30, 38));
            string handle = Assert.Single(All<DxfDimension>(session.Document.ModelSpace)).Handle;
            Run(session, "DIMTEDIT", new[] { handle }, Polar(P(0, 0), 30, 40));
            return handle;
        }

        private static GeoPoint2 WordsOf(CadDocument document, string handle)
        {
            GeoPoint3 words = ((DxfDimension)document.FindEntity(handle)).TextPosition;
            return new GeoPoint2(words.X, words.Y);
        }

        [Theory]
        [InlineData("DIMRADIUS", 0)]
        [InlineData("DIMDIAMETER", 0)]
        [InlineData("DIMDIAMETER", 1)]
        public void AGripOfAChordPointDraggedByNothing_LeavesTheWordsAndTheUndoAlone(string command, int grip)
        {
            CadCommandSession session = InArial();
            CadDocument document = session.Document;
            string handle = Placed(session, command);
            CadUndoStep before = document.NextUndo;

            Assert.True(
                document.GripDrag(handle, grip, CadGrips.Of(document.FindEntity(handle))[grip].Point).Succeeded
            );

            Near(Polar(P(0, 0), 30, 40), WordsOf(document, handle), 1E-6);
            Assert.Same(before, document.NextUndo);
        }

        [Theory]
        // The centre and the chord point, the chord point and the words, and a diameter's two chord points.
        [InlineData("DIMRADIUS", 0, 1)]
        [InlineData("DIMRADIUS", 0, 2)]
        [InlineData("DIMDIAMETER", 0, 1)]
        public void TwoGripsOfARadiusOrADiameterHot_MoveItWhole(string command, int one, int other)
        {
            CadCommandSession session = InArial();
            CadDocument document = session.Document;
            string handle = Placed(session, command);
            GeoPoint2 was = WordsOf(document, handle);

            Assert.True(CadGrips.DragMany(document, handle, new[] { one, other }, new GeoVector2(2, 1)).Succeeded);

            // AutoCAD 2021 moves it whole: the words go by the same 2 and 1.
            Near(was + new GeoVector2(2, 1), WordsOf(document, handle), 1E-6);
        }

        [Theory]
        // AutoCAD 2021's words, 36 from the middle: a chord point stretched off the circle, and a diameter's far end.
        [InlineData("DIMRADIUS", false, 28.682, 21.756)]
        [InlineData("DIMDIAMETER", false, 28.682, 21.756)]
        [InlineData("DIMDIAMETER", true, 33.131, 14.083)]
        public void StretchOfAChordPoint_BringsWordsPlacedByHandInATenth(string command, bool far, double x, double y)
        {
            CadCommandSession session = InArial();
            string handle = Placed(session, command);
            GeoPoint2 end = Polar(P(0, 0), far ? 210 : 30, 20);
            GeoVector2 around = new GeoVector2(0.2, 0.2);

            Run(session, "STRETCH", "C", end - around, end + around, Enter, P(0, 0), P(-1.5, 2));

            Near(P(x, y), WordsOf(session.Document, handle), 2E-3);
        }

        [Fact]
        public void LevelWordsOutsideACircle_AreNotBroughtInByItsChordPointsGrip()
        {
            CadCommandSession session = InArial();
            CadDocument document = session.Document;
            string handle = Placed(session, "DIMRADIUS", ("DIMTOH", "1"), ("DIMTIH", "1"));
            double was = (WordsOf(document, handle) - P(0, 0)).Length;

            Assert.True(document.GripDrag(handle, 0, Polar(P(0, 0), 50, 20)).Succeeded);

            // AutoCAD 2021 puts level words 45.77 out from 45.39: a tenth of the way in they would stand at 40.85.
            Assert.Equal(was, (WordsOf(document, handle) - P(0, 0)).Length, 6);
        }

        // AutoCAD 2021: "R40" 2.5 high breaks the line 1.9 off it and leaves it whole 6 off, under DIMTAD 0 and 1.
        [Theory]
        [InlineData("0", -6.0, 1)]
        [InlineData("0", -1.9, 2)]
        [InlineData("1", 1.2, 2)]
        [InlineData("1", 6.0, 1)]
        public void AJoggedRadiussWordsUnderDimtmove2_BreakItsLineWhereTheyReachIt(string tad, double off, int pieces)
        {
            CadCommandSession session = InArial(("DIMTAD", tad), ("DIMTMOVE", "2"));
            var center = P(0, 0);
            Run(session, "CIRCLE", center, "40");
            var circle = Assert.Single(All<DxfCircle>(session.Document.ModelSpace));
            Run(session, "DIMJOGGED", new[] { circle.Handle }, P(10, 12), P(30, 0), Polar(center, 8, 20));
            CadDocument document = session.Document;
            string handle = Assert.Single(All<DxfRadialDimensionLarge>(document.ModelSpace)).Handle;

            Run(session, "DIMTEDIT", new[] { handle }, P(28, off));

            var picture = Entity<DxfRadialDimensionLarge>(document, handle).DimBlock;
            int onRadius = picture
                .OfType<DxfLine>()
                .Count(l => Math.Abs(l.StartPoint.Y) < 1E-6 && Math.Abs(l.EndPoint.Y) < 1E-6);
            // AutoCAD draws the broken line as three pieces, one of them the run back from the jog that ours joins.
            Assert.Equal(pieces, Math.Min(onRadius, 2));
            AssertReopens(document);
        }

        [Fact]
        public void AJoggedRadiussWordsDraggedOutsideItsCircle_StayWhereTheyWere()
        {
            CadCommandSession session = InArial();
            var center = P(17.6276, 4.6408);
            Run(session, "CIRCLE", center, "31.9915");
            var circle = Assert.Single(All<DxfCircle>(session.Document.ModelSpace));
            Run(session, "DIMJOGGED", new[] { circle.Handle }, P(27.3384, -3.693), P(30.1772, -17.6643));
            Run(session, P(23.4615, -11.9592));
            CadDocument document = session.Document;
            var jogged = Assert.Single(All<DxfRadialDimensionLarge>(document.ModelSpace));
            GeoPoint3 words = jogged.TextPosition;
            GeoPoint3 chord = jogged.ChordPoint;

            Assert.True(document.GripDrag(jogged.Handle, 3, P(23.0996, -36.1254)).Succeeded);

            jogged = Entity<DxfRadialDimensionLarge>(document, jogged.Handle);
            Near(words, jogged.TextPosition);
            Near(chord, jogged.ChordPoint);
        }

        [Fact]
        public void AnArcLengthsEndStretchedOffItsRadius_HasItsArcPointBetweenWhereTheExtensionLinesMeetItsArc()
        {
            CadDocument document = ArcMeasured(
                P(-6.0645, 14.9514),
                29.1577,
                114.1443,
                166.2020,
                P(-34.6235, 38.7686),
                out CadCommandSession session,
                out string handle
            );
            var first = P(-17.9911, 41.5583);

            // The arc gone, so that the dimension alone is stretched: the same move as the grip's, and AutoCAD 2021 writes the
            // same arc point for both.
            Run(session, "ERASE", new[] { Assert.Single(All<DxfArc>(document.ModelSpace)).Handle }, Enter);
            Run(session, "STRETCH", "C", first - new GeoVector2(1, 1), first + new GeoVector2(1, 1), Enter);
            Run(session, first, P(-18.2938, 45.0546));

            var arc = Entity<DxfArcDimension>(document, handle);
            Near(P(-30.2212, 43.2238), new GeoPoint2(arc.ArcPoint.X, arc.ArcPoint.Y), 2E-3);
        }

        [Theory]
        [InlineData("3", 23.9, 1.902, 30.0)]
        [InlineData("4", -1.902, 66.1, 60.0)]
        public void AnArcLengthsSymbol_TakesNoRoomFromItsWordsOverAnExtensionLine(
            string just,
            double x,
            double y,
            double put
        )
        {
            CadCommandSession session = InArial(("DIMTAD", "1"), ("DIMJUST", just));
            Run(session, "ARC", "C", P(0, 0), P(40, 0), P(0, 40));
            Run(session, "DIMARC", Polar(P(0, 0), 45, 40), Polar(P(0, 0), 33.3, put));

            var arc = Assert.Single(All<DxfArcDimension>(session.Document.ModelSpace));
            DxfMText words = arc.DimBlock.OfType<DxfMText>().Single(m => !m.IsErased);
            Near(P(x, y), new GeoPoint2(words.Location.X, words.Location.Y), 2E-3);
        }

        [Theory]
        [InlineData("3", -15.8012, 5.2217, 28.7389, 269.7362, 30.1032, 22.5895, -17.015, -17.936, -45.235)]
        [InlineData("0", 19.181, 20.5065, 33.4042, 135.6469, 165.1987, -20.9082, 43.2592, -20.575, 54.136)]
        public void AnArcLengthUnderDimjust3_HasItsWordsOverItsFirstExtensionLine(
            string tad,
            double x,
            double y,
            double radius,
            double from,
            double to,
            double atX,
            double atY,
            double wordsX,
            double wordsY
        )
        {
            CadCommandSession session = InArial(("DIMTAD", tad == "0" ? "0" : "3"), ("DIMJUST", "3"));
            var center = P(x, y);
            Run(session, "ARC", "C", center, Polar(center, from, radius), Polar(center, to, radius));
            Run(session, "DIMARC", Polar(center, from + (to - from + 360.0) % 360.0 / 2.0, radius), P(atX, atY));

            var arc = Assert.Single(All<DxfArcDimension>(session.Document.ModelSpace));
            DxfMText words = arc.DimBlock.OfType<DxfMText>().Single(m => !m.IsErased);
            Near(P(wordsX, wordsY), new GeoPoint2(words.Location.X, words.Location.Y), 2E-3);
        }
    }
}

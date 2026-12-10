using System;
using System.Linq;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;
using static OpenCAD2D.UnitTest.LispEntityTests;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The faults Review 2 found in the core AutoLISP (area V6), each with what AutoCAD 2021's accoreconsole gave for the same
    /// forms (probes p1 to p6 of the review): <c>entmod</c> and <c>entdel</c> of an object on a locked layer, <c>entmod</c> of
    /// a dimension that cannot be drawn, <c>entmake</c> of extended data inside a block, a relation before a string in an
    /// <c>ssget</c> filter, the case of an ATTDEF prompt, <c>vl-cmdf</c> in a reactor callback and <c>vl-catch-all-apply</c>
    /// with the function alone.
    /// </summary>
    public sealed class LispReview2V6Tests : IDisposable
    {
        // Ends the routine a test left waiting, so no worker thread outlives its test.
        public void Dispose() => WaitingRoutines.EndAll();

        #region Locked layers

        // The plan drawing: A8 is a line on the locked layer Locked, A1 one on Steel, which is not.
        private static CadCommandSession OnALockedLayer()
        {
            CadCommandSession session = Session(Plan());
            Value(session, "(setq l (handent \"A8\"))");
            return session;
        }

        [Theory]
        [InlineData("(entmod (append (entget l) (list (cons 62 1))))")]
        [InlineData("(entmod (subst (list 10 1.0 40.0 0.0) (assoc 10 (entget l)) (entget l)))")]
        [InlineData("(entmod (subst (cons 8 \"NEWLAY\") (assoc 8 (entget l)) (entget l)))")]
        public void EntmodOfALineOnALockedLayer_GivesNilAndChangesNothing(string form)
        {
            CadCommandSession session = OnALockedLayer();
            string before = Value(session, "(entget l)");

            // AutoCAD 2021 (V6 p1): nil, the line as it was, and no layer NEWLAY
            Assert.Equal("nil", Value(session, form));
            Assert.Equal(before, Value(session, "(entget l)"));
            Assert.Equal("nil", Value(session, "(tblsearch \"LAYER\" \"NEWLAY\")"));
        }

        [Fact]
        public void EntdelOfALineOnALockedLayer_GivesNilAndTheLineStays()
        {
            CadCommandSession session = OnALockedLayer();
            string before = Value(session, "(entget l)");

            Assert.Equal("nil", Value(session, "(entdel l)"));
            Assert.Equal(before, Value(session, "(entget l)"));
            Assert.Equal("1", Value(session, "(sslength (ssget \"X\" '((8 . \"Locked\"))))"));
        }

        [Fact]
        public void EntmodAndEntdelOfALineOnAnUnlockedLayer_StillWork()
        {
            CadCommandSession session = Session(Plan());
            Value(session, "(setq l (handent \"A1\"))");

            Assert.NotEqual("nil", Value(session, "(entmod (append (entget l) (list (cons 62 1))))"));
            Assert.Equal("1", Value(session, "(cdr (assoc 62 (entget l)))"));
            Assert.NotEqual(
                "nil",
                Value(session, "(entmod (subst (cons 8 \"NEWLAY\") (assoc 8 (entget l)) (entget l)))")
            );
            Assert.NotEqual("nil", Value(session, "(tblsearch \"LAYER\" \"NEWLAY\")"));
            Assert.NotEqual("nil", Value(session, "(entdel l)"));
            Assert.Equal("nil", Value(session, "(entget l)"));
        }

        [Fact]
        public void EntmodOfAnAttributeWhoseBlockReferenceIsOnALockedLayer_GivesNilAndChangesNothing()
        {
            // a reference of GHB on the locked layer LK, whose attribute TAG is on layer 0
            string block = TestDrawings.Block(
                "GHB",
                TestDrawings.Entity(
                    "ATTDEF",
                    "0",
                    256,
                    null,
                    "10",
                    0.0,
                    "20",
                    0.0,
                    "30",
                    0.0,
                    "40",
                    2.5,
                    "1",
                    "D",
                    "3",
                    "P",
                    "2",
                    "TAG",
                    "70",
                    0
                )
            );
            string insert =
                "0\nINSERT\n5\nB1\n8\nLK\n66\n1\n2\nGHB\n10\n10\n20\n10\n30\n0\n"
                + TestDrawings.Entity(
                    "ATTRIB",
                    "0",
                    256,
                    "B2",
                    "10",
                    10.0,
                    "20",
                    10.0,
                    "30",
                    0.0,
                    "40",
                    2.5,
                    "1",
                    "OLD",
                    "2",
                    "TAG",
                    "70",
                    0
                )
                + "0\nSEQEND\n5\nB3\n8\n0\n";
            DxfDatabase database = TestDrawings.Drawing(TestDrawings.Layer("LK", 3), block, insert);
            database.LayerTable["LK"].IsLocked = true;
            CadCommandSession session = Session(CadDocument.From(database, "attrib.dxf"));
            Value(session, "(setq att (entnext (handent \"B1\")))");
            string before = Value(session, "(entget att)");

            Assert.Equal(
                "nil",
                Value(session, "(entmod (subst (cons 1 \"NEW\") (assoc 1 (entget att)) (entget att)))")
            );
            Assert.Equal(before, Value(session, "(entget att)"));
        }

        [Fact]
        public void EntmodOfAVertexWhosePolylineIsOnALockedLayer_GivesNilAndChangesNothing()
        {
            CadDocument document = Blank();
            document.Database.LayerTable.Add(new DxfLayerTableRecord { Name = "LK", ColorIndex = 3 });
            CadCommandSession session = Session(document);
            Value(session, "(entmake '((0 . \"POLYLINE\") (8 . \"LK\") (66 . 1) (10 0.0 0.0 0.0) (70 . 0)))");
            Value(session, "(entmake '((0 . \"VERTEX\") (8 . \"0\") (10 0.0 0.0 0.0)))");
            Value(session, "(entmake '((0 . \"VERTEX\") (8 . \"0\") (10 10.0 0.0 0.0)))");
            Value(session, "(entmake '((0 . \"SEQEND\")))");
            Value(session, "(setq pl (entlast) v (entnext pl))");
            document.Database.LayerTable["LK"].IsLocked = true;
            string before = Value(session, "(entget v)");

            Assert.Equal(
                "nil",
                Value(session, "(entmod (subst (cons 10 '(12.0 0.0 0.0)) (assoc 10 (entget v)) (entget v)))")
            );
            Assert.Equal(before, Value(session, "(entget v)"));
        }

        #endregion

        #region A dimension that cannot be drawn

        [Fact]
        public void EntmodOfADimensionToAZeroLength_GivesTheListAndDrawsZero()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "DIMLINEAR", "0,20", "10,20", "5,25");
            Value(session, "(setq d (entlast) dl (entget d))");
            string expected = Value(session, "(subst (cons 14 (cdr (assoc 13 dl))) (assoc 14 dl) dl)");

            // AutoCAD 2021 accepts 14 = 13, updates 14 and 42 to 0.0, and draws the dimension reading 0.
            string answer = Value(session, "(entmod (subst (cons 14 (cdr (assoc 13 dl))) (assoc 14 dl) dl))");

            Assert.Equal(expected, answer);
            Assert.Equal("(0.0 20.0 0.0)", Value(session, "(cdr (assoc 14 (entget d)))"));
            Assert.Equal("0.0", Value(session, "(cdr (assoc 42 (entget d)))"));
            DxfDimension linear = Assert.Single(All<DxfDimension>(document.ModelSpace));
            Assert.Equal("0", Assert.Single(linear.DimBlock.OfType<DxfMText>()).Contents);
            Assert.NotEmpty(linear.DimBlock.OfType<DxfLine>());
            Assert.NotEmpty(linear.DimBlock.OfType<DxfSolid>());

            Run(session, "DIMALIGNED", "0,40", "10,40", "5,45");
            Value(session, "(setq da (entlast) dla (entget da))");
            Assert.NotEqual(
                "nil",
                Value(session, "(entmod (subst (cons 14 (cdr (assoc 13 dla))) (assoc 14 dla) dla))")
            );
            Assert.Equal("(0.0 40.0 0.0)", Value(session, "(cdr (assoc 14 (entget da)))"));
            Assert.Equal("0.0", Value(session, "(cdr (assoc 42 (entget da)))"));
            DxfDimension aligned = All<DxfDimension>(document.ModelSpace)[1];
            Assert.Equal("0", Assert.Single(aligned.DimBlock.OfType<DxfMText>()).Contents);

            // Typed DIMLINEAR with two equal origins still refuses at the prompt.
            Run(session, "DIMLINEAR", "0,80", "0,80");
            Assert.Contains("*Invalid* The two origins are one point.", session.History);
            Assert.Equal(2, All<DxfDimension>(document.ModelSpace).Count);
        }

        [Fact]
        public void EntmodOfARadialOrDiametricDimensionToZeroRadius_GivesTheListAndDrawsZero()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "CIRCLE", "10,20", "15");
            Run(session, "DIMRADIUS", P(25, 20), P(35, 20));
            Value(session, "(setq dr (entlast) dlr (entget dr))");
            string expected = Value(session, "(subst (cons 15 (cdr (assoc 10 dlr))) (assoc 15 dlr) dlr)");

            string answer = Value(session, "(entmod (subst (cons 15 (cdr (assoc 10 dlr))) (assoc 15 dlr) dlr))");

            Assert.Equal(expected, answer);
            Assert.Equal("(10.0 20.0 0.0)", Value(session, "(cdr (assoc 15 (entget dr)))"));
            Assert.Equal("0.0", Value(session, "(cdr (assoc 42 (entget dr)))"));
            DxfDimension radial = All<DxfDimension>(document.ModelSpace)[0];
            Assert.Equal("R0", Assert.Single(radial.DimBlock.OfType<DxfMText>()).Contents);
            Assert.NotEmpty(radial.DimBlock.OfType<DxfSolid>());

            Run(session, "DIMDIAMETER", P(10, 35), P(10, 45));
            Value(session, "(setq dd (entlast) dld (entget dd))");
            string expectedDiametric = Value(session, "(subst (cons 15 (cdr (assoc 10 dld))) (assoc 15 dld) dld)");
            string answerDiametric = Value(
                session,
                "(entmod (subst (cons 15 (cdr (assoc 10 dld))) (assoc 15 dld) dld))"
            );
            // AutoCAD 2021: entmod returns its modified list, then prints the idle "Command:" prompt followed by
            // "Dimension disassociated." once when the chord point moves off the circle.
            Assert.Equal(expectedDiametric + "\nCommand:\nDimension disassociated.", answerDiametric);
            Assert.Equal("(10.0 5.0 0.0)", Value(session, "(cdr (assoc 15 (entget dd)))"));
            Assert.Equal("0.0", Value(session, "(cdr (assoc 42 (entget dd)))"));
            DxfDimension diametric = All<DxfDimension>(document.ModelSpace)[1];
            Assert.Equal("\u22050", Assert.Single(diametric.DimBlock.OfType<DxfMText>()).Contents);
        }

        [Fact]
        public void EntmodOfAnAssociativeRadiusOrDiameterToItsCentre_StaysTiedReadsZeroAndFollowsTheCircle()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "CIRCLE", "10,20", "15");
            DxfCircle circle = Assert.Single(All<DxfCircle>(document.ModelSpace));
            Run(session, "DIMRADIUS", P(25, 20), P(35, 20));
            var radial = Assert.Single(All<DxfRadialDimension>(document.ModelSpace));
            Assert.NotNull(radial.DimAssoc);
            Value(session, "(setq dr (entlast) dlr (entget dr))");

            Assert.NotEqual(
                "nil",
                Value(session, "(entmod (subst (cons 15 (cdr (assoc 10 dlr))) (assoc 15 dlr) dlr))")
            );

            // AutoCAD 2021 (accoreconsole): entmod of group 15 to the circle's centre keeps DIMRADIUS tied, reading R0.
            radial = Assert.Single(All<DxfRadialDimension>(document.ModelSpace));
            Assert.NotNull(radial.DimAssoc);
            Assert.Equal("0.0", Value(session, "(cdr (assoc 42 (entget dr)))"));
            Assert.Equal("R0", Assert.Single(radial.DimBlock.OfType<DxfMText>()).Contents);

            // DIMDIAMETER with both chord points moved to the circle's centre (10, 20) also stays tied and reads %%c0.
            Run(session, "DIMDIAMETER", P(10, 35), P(10, 45));
            Value(session, "(setq dd (entlast) dld (entget dd))");
            Assert.NotEqual(
                "nil",
                Value(
                    session,
                    "(entmod (subst '(10 10.0 20.0 0.0) (assoc 10 dld) (subst '(15 10.0 20.0 0.0) (assoc 15 dld) dld)))"
                )
            );
            var diametric = Assert.Single(All<DxfDiametricDimension>(document.ModelSpace));
            Assert.NotNull(diametric.DimAssoc);
            Assert.Equal("0.0", Value(session, "(cdr (assoc 42 (entget dd)))"));
            Assert.Equal("\u22050", Assert.Single(diametric.DimBlock.OfType<DxfMText>()).Contents);

            // Putting DIMDIAMETER's group 15 on group 10 (25, 20 — on the rim, off the centre) unties it, as AutoCAD 2021 does.
            Run(session, "DIMDIAMETER", P(-5, 20), P(-15, 20));
            Value(session, "(setq ddoff (entlast) dldoff (entget ddoff))");
            Assert.NotEqual(
                "nil",
                Value(session, "(entmod (subst (cons 15 (cdr (assoc 10 dldoff))) (assoc 15 dldoff) dldoff))")
            );
            DxfDiametricDimension offCentre = All<DxfDiametricDimension>(document.ModelSpace)[1];
            Assert.Null(offCentre.DimAssoc);
            Assert.Equal("\u22050", Assert.Single(offCentre.DimBlock.OfType<DxfMText>()).Contents);

            // Moving the circle carries both centred dimensions with it whole, staying tied and reading 0; the untied one stays put.
            document.Selection.Set(new[] { circle.Handle });
            Run(session, "MOVE", P(0, 0), P(50, 10));

            Assert.NotNull(radial.DimAssoc);
            Assert.Equal(60.0, radial.Center.X, 6);
            Assert.Equal(30.0, radial.Center.Y, 6);
            Assert.Equal(60.0, radial.ChordPoint.X, 6);
            Assert.Equal(30.0, radial.ChordPoint.Y, 6);
            Assert.Equal(85.0, radial.TextPosition.X, 6);
            Assert.Equal(30.0, radial.TextPosition.Y, 6);
            Assert.Equal("0.0", Value(session, "(cdr (assoc 42 (entget dr)))"));
            Assert.Equal("R0", Assert.Single(radial.DimBlock.OfType<DxfMText>()).Contents);

            Assert.NotNull(diametric.DimAssoc);
            Assert.Equal(60.0, diametric.FarChordPoint.X, 6);
            Assert.Equal(30.0, diametric.FarChordPoint.Y, 6);
            Assert.Equal(60.0, diametric.ChordPoint.X, 6);
            Assert.Equal(30.0, diametric.ChordPoint.Y, 6);
            Assert.Equal("0.0", Value(session, "(cdr (assoc 42 (entget dd)))"));
            Assert.Equal("\u22050", Assert.Single(diametric.DimBlock.OfType<DxfMText>()).Contents);

            Assert.Equal(25.0, offCentre.FarChordPoint.X, 6);
            Assert.Equal(20.0, offCentre.FarChordPoint.Y, 6);

            // Scaling the circle about the origin moves its centre and doubles its radius: AutoCAD 2021 moves both zero
            // dimensions with the centre and keeps them tied at 0 instead of snapping them back to the rim.
            document.Selection.Set(new[] { circle.Handle });
            Run(session, "SCALE", P(0, 0), "2");

            Assert.NotNull(radial.DimAssoc);
            Assert.Equal(120.0, radial.Center.X, 6);
            Assert.Equal(60.0, radial.Center.Y, 6);
            Assert.Equal(120.0, radial.ChordPoint.X, 6);
            Assert.Equal(60.0, radial.ChordPoint.Y, 6);
            Assert.Equal("0.0", Value(session, "(cdr (assoc 42 (entget dr)))"));
            Assert.Equal("R0", Assert.Single(radial.DimBlock.OfType<DxfMText>()).Contents);

            Assert.NotNull(diametric.DimAssoc);
            Assert.Equal(120.0, diametric.FarChordPoint.X, 6);
            Assert.Equal(60.0, diametric.FarChordPoint.Y, 6);
            Assert.Equal(120.0, diametric.ChordPoint.X, 6);
            Assert.Equal(60.0, diametric.ChordPoint.Y, 6);
            Assert.Equal("0.0", Value(session, "(cdr (assoc 42 (entget dd)))"));
            Assert.Equal("\u22050", Assert.Single(diametric.DimBlock.OfType<DxfMText>()).Contents);

            // Erasing the circle unties both dimensions while keeping them at 0.
            document.Selection.Set(new[] { circle.Handle });
            Run(session, "ERASE");

            Assert.Null(radial.DimAssoc);
            Assert.Null(diametric.DimAssoc);
            Assert.Equal("R0", Assert.Single(radial.DimBlock.OfType<DxfMText>()).Contents);
            Assert.Equal("\u22050", Assert.Single(diametric.DimBlock.OfType<DxfMText>()).Contents);
        }

        [Fact]
        public void EntmodOfAnAssociativeRadiusToAnotherRadius_KeepsItTiedAndFitsItBackToTheCircle()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "CIRCLE", "200,0", "25");
            Run(session, "DIMRADIUS", P(225, 0), P(240, 30));
            Value(session, "(setq dr (entlast) dlr (entget dr))");

            // AutoCAD 2021 (accoreconsole): the chord point put at (230, 0), 30 from the centre of a circle of 25, answers the
            // list, stays tied and is fitted back to (225, 0) reading R25, as it is when the circle is changed.
            Assert.NotEqual("nil", Value(session, "(entmod (subst '(15 230.0 0.0 0.0) (assoc 15 dlr) dlr))"));

            var radial = Assert.Single(All<DxfRadialDimension>(document.ModelSpace));
            Assert.NotNull(radial.DimAssoc);
            Assert.Equal(25.0, (radial.ChordPoint - radial.Center).Length, 6);
            Assert.Equal("25.0", Value(session, "(cdr (assoc 42 (entget dr)))"));
            Assert.Equal("R25", Assert.Single(radial.DimBlock.OfType<DxfMText>()).Contents);
        }

        [Fact]
        public void AnAssociativeRadiusScaledOnItsOwnAboutItsCircle_StaysTiedAndReadsTheRadiusOfTheCircle()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "CIRCLE", "200,0", "25");
            Run(session, "DIMRADIUS", P(225, 0), P(240, 30));
            var radial = Assert.Single(All<DxfRadialDimension>(document.ModelSpace));
            Assert.NotNull(radial.DimAssoc);
            document.Selection.Set(new[] { radial.Handle });

            Run(session, "SCALE", P(200, 0), "2");

            // AutoCAD 2021 (accoreconsole): the dimension scaled by 2 on its own about the centre of its circle of 25 stays tied
            // and is fitted back to the circle: group 42 is 25.0 and the chord point is 25 from the centre.
            radial = Assert.Single(All<DxfRadialDimension>(document.ModelSpace));
            Assert.NotNull(radial.DimAssoc);
            Assert.Equal(25.0, (radial.ChordPoint - radial.Center).Length, 6);
            Assert.Equal("R25", Assert.Single(radial.DimBlock.OfType<DxfMText>()).Contents);
        }

        [Fact]
        public void EntmodOfAJoggedRadiusDimensionToTheCentre_GivesTheListAndDrawsR0()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "CIRCLE", "0,0", "20");
            string circle = All<DxfCircle>(document.ModelSpace)[0].Handle;
            Run(session, "DIMJOGGED", new[] { circle }, P(0, -100), P(30, 32), P(15, -34));
            var jogged = Assert.Single(All<DxfRadialDimensionLarge>(document.ModelSpace));
            Value(session, "(setq dj (entlast) dlj (entget dj))");
            string expected = Value(session, "(subst (cons 15 (cdr (assoc 10 dlj))) (assoc 15 dlj) dlj)");

            string answer = Value(session, "(entmod (subst (cons 15 (cdr (assoc 10 dlj))) (assoc 15 dlj) dlj))");

            Assert.Equal(expected, answer);
            Assert.Equal("(0.0 0.0 0.0)", Value(session, "(cdr (assoc 15 (entget dj)))"));
            Assert.Equal("0.0", Value(session, "(cdr (assoc 42 (entget dj)))"));
            jogged = Assert.Single(All<DxfRadialDimensionLarge>(document.ModelSpace));
            Assert.Equal("R0", Assert.Single(jogged.DimBlock.OfType<DxfMText>()).Contents);
            Assert.NotEmpty(jogged.DimBlock.OfType<DxfSolid>());
        }

        [Fact]
        public void ARefusedEntmodOfADimensionThatSharesItsPicture_LeavesItsGroupsAndBlockTableAsTheyWere()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "DIMANGULAR", Enter, "0,0", "10,0", "0,10", "5,5");
            var first = (DxfPoint3AngularDimension)All<DxfDimension>(document.ModelSpace)[0];
            DxfBlockTableRecord shared = first.DimBlock;
            var second = (DxfPoint3AngularDimension)first.Clone();
            second.DimBlock = shared;
            document.ApplyEdit("TEST", null, s => s.Append(document.ModelSpace, second));
            int dBlocksBefore = document.Database.BlockTable.Count(b =>
                b.Name.StartsWith("*D", StringComparison.Ordinal)
            );
            Assert.Equal(1, dBlocksBefore);
            int parts = shared.Count();
            Value(session, "(setq d (entlast) dl (entget d))");
            string before = Value(session, "(entget d)");

            // Putting the arc point (10) on the vertex (15) gives an arc radius of 0, which cannot be drawn: nil, groups kept, and no *D block added.
            string answer = Value(session, "(entmod (subst (cons 10 (cdr (assoc 15 dl))) (assoc 10 dl) dl))");

            Assert.Equal("nil", answer);
            Assert.Equal(before, Value(session, "(entget d)"));
            Assert.Same(shared, second.DimBlock);
            Assert.Same(shared, first.DimBlock);
            Assert.Equal(parts, shared.Count());
            Assert.Equal(
                dBlocksBefore,
                document.Database.BlockTable.Count(b => b.Name.StartsWith("*D", StringComparison.Ordinal))
            );

            // A linear dimension given a span that overflows to infinity is also refused with its groups and *D block count kept.
            Run(session, "DIMLINEAR", "0,20", "10,20", "5,25");
            var linearFirst = (DxfRotatedDimension)All<DxfDimension>(document.ModelSpace).Last();
            var linearSecond = (DxfRotatedDimension)linearFirst.Clone();
            linearSecond.DimBlock = linearFirst.DimBlock;
            document.ApplyEdit("TEST", null, s => s.Append(document.ModelSpace, linearSecond));
            int dBlocksAfterLinear = document.Database.BlockTable.Count(b =>
                b.Name.StartsWith("*D", StringComparison.Ordinal)
            );
            Value(session, "(setq d2 (entlast) dl2 (entget d2))");
            string linearBefore = Value(session, "(entget d2)");
            Assert.Equal("nil", Value(session, "(entmod (subst '(14 1.7e308 1.7e308 0.0) (assoc 14 dl2) dl2))"));
            Assert.Equal(linearBefore, Value(session, "(entget d2)"));
            Assert.Equal(
                dBlocksAfterLinear,
                document.Database.BlockTable.Count(b => b.Name.StartsWith("*D", StringComparison.Ordinal))
            );
        }

        [Fact]
        public void AnAcceptedEntmodOfADimensionThatSharesItsPicture_GivesItABlockOfItsOwnAndKeepsTheSharedOne()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "DIMLINEAR", "0,20", "10,20", "5,25");
            var first = (DxfRotatedDimension)All<DxfDimension>(document.ModelSpace)[0];
            DxfBlockTableRecord shared = first.DimBlock;
            var second = (DxfRotatedDimension)first.Clone();
            second.DimBlock = shared;
            document.ApplyEdit("TEST", null, s => s.Append(document.ModelSpace, second));
            Value(session, "(setq d (entlast) dl (entget d))");

            string answer = Value(session, "(entmod (subst '(14 30.0 20.0 0.0) (assoc 14 dl) dl))");

            Assert.NotEqual("nil", answer);
            Assert.Same(shared, first.DimBlock);
            Assert.Equal("10", Assert.Single(shared.OfType<DxfMText>()).Contents);
            Assert.NotSame(shared, second.DimBlock);
            Assert.Equal("\"" + second.DimBlock.Name + "\"", Value(session, "(cdr (assoc 2 (entget d)))"));
            Assert.Equal("30", Assert.Single(second.DimBlock.OfType<DxfMText>()).Contents);
            Assert.Equal(2, document.Database.BlockTable.Count(b => b.Name.StartsWith("*D", StringComparison.Ordinal)));
        }

        [Fact]
        public void ARefusedEntmodOfADimensionThatNamesALayer_MakesNoLayer()
        {
            CadCommandSession session = Session(Blank());
            Run(session, "DIMANGULAR", Enter, "0,0", "10,0", "0,10", "5,5");
            Value(session, "(setq d (entlast) dl (entget d))");

            string answer = Value(
                session,
                "(entmod (subst (cons 8 \"NEWLAY\") (assoc 8 dl) (subst (cons 10 (cdr (assoc 15 dl))) (assoc 10 dl) dl)))"
            );

            Assert.Equal("nil", answer);
            Assert.Equal("nil", Value(session, "(tblsearch \"LAYER\" \"NEWLAY\")"));
        }

        [Fact]
        public void EntmodOfADimensionDrawnByANamedBlock_KeepsTheChange()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "DIMLINEAR", "0,20", "10,20", "5,25");
            // a picture that is no anonymous *D block is not ours to draw again: the change is kept, as before
            var named = new DxfBlockTableRecord { Name = "NAMED" };
            document.Database.BlockTable.Add(named);
            All<DxfDimension>(document.ModelSpace)[0].DimBlock = named;
            Value(session, "(setq d (entlast))");

            string answer = Value(session, "(entmod (append (entget d) (list (cons 62 1))))");

            Assert.NotEqual("nil", answer);
            Assert.Equal("1", Value(session, "(cdr (assoc 62 (entget d)))"));
        }

        #endregion

        #region Extended data inside a block

        [Fact]
        public void EntmakeOfALineWithExtendedDataInsideABlock_KeepsTheDataInTheBlock()
        {
            CadCommandSession session = Session(Blank());
            Value(session, "(regapp \"GHAPP\")");
            Value(session, "(entmake '((0 . \"BLOCK\") (2 . \"BX\") (70 . 0) (10 0.0 0.0 0.0)))");
            Value(
                session,
                "(entmake '((0 . \"LINE\") (10 0.0 0.0 0.0) (11 5.0 0.0 0.0) (-3 (\"GHAPP\" (1000 . \"inblock\")))))"
            );
            Value(session, "(entmake '((0 . \"ENDBLK\")))");

            // AutoCAD 2021 (V6 p3): (-3 ("GHAPP" (1000 . "inblock")))
            Assert.Equal(
                "(-3 (\"GHAPP\" (1000 . \"inblock\")))",
                Value(session, "(assoc -3 (entget (entnext (tblobjname \"BLOCK\" \"BX\")) '(\"GHAPP\")))")
            );
        }

        #endregion

        #region ssget filters

        // The drawing of probe p2: a TEXT "Hello" on layer 0 with the style Standard, a MTEXT, an ATTDEF with a prompt.
        private static CadCommandSession Texts()
        {
            CadCommandSession session = Session(Blank());
            Value(
                session,
                "(entmake '((0 . \"TEXT\") (10 0.0 10.0 0.0) (40 . 2.5) (1 . \"Hello\") (7 . \"Standard\")))"
            );
            Value(
                session,
                "(entmake '((0 . \"ATTDEF\") (10 0.0 50.0 0.0) (40 . 2.5) (1 . \"dflt\") (2 . \"TAG1\") (3 . \"Room Name\") (70 . 0)))"
            );
            return session;
        }

        [Theory]
        [InlineData("((0 . \"TEXT\") (-4 . \"/=\") (1 . \"xyz\"))", "nil")]
        [InlineData("((0 . \"TEXT\") (-4 . \"!=\") (1 . \"xyz\"))", "nil")]
        [InlineData("((0 . \"TEXT\") (-4 . \"<>\") (1 . \"xyz\"))", "nil")]
        [InlineData("((0 . \"TEXT\") (-4 . \"=\") (1 . \"Hello\"))", "nil")]
        [InlineData("((0 . \"TEXT\") (-4 . \"*\") (1 . \"xyz\"))", "nil")]
        [InlineData("((0 . \"TEXT\") (-4 . \"/=\") (8 . \"abc\"))", "nil")]
        [InlineData("((0 . \"TEXT\") (-4 . \"<\") (8 . \"Z\"))", "nil")]
        [InlineData("((0 . \"TEXT\") (-4 . \"/=\") (62 . 1))", "1")] // a number: the relation holds
        [InlineData("((-4 . \"/=\") (0 . \"TEXT\"))", "nil")] // group 0 is a string too (V6 p6)
        [InlineData("((-4 . \"!=\") (0 . \"LINE\"))", "nil")]
        [InlineData("((-4 . \"<AND\") (0 . \"TEXT\") (-4 . \"/=\") (1 . \"xyz\") (-4 . \"AND>\"))", "nil")]
        [InlineData("((0 . \"TEXT\") (1 . \"Hello\"))", "1")] // no relation: the text as written
        public void ARelationBeforeAStringGroup_SelectsNothing(string filter, string count)
        {
            CadCommandSession session = Texts();

            // AutoCAD 2021 (V6 p2 and p6): the relation is for numbers and points; before a string the test fails
            Assert.Equal(count, Value(session, "(if (setq s (ssget \"X\" '" + filter + ")) (sslength s))"));
        }

        [Theory]
        [InlineData("((0 . \"ATTDEF\") (3 . \"room*\"))", "nil")] // the prompt keeps its case (V6 p6)
        [InlineData("((0 . \"ATTDEF\") (3 . \"Room*\"))", "1")]
        [InlineData("((0 . \"TEXT\") (7 . \"standard\"))", "1")] // a style name does not
        public void TheCaseOfAnAttdefPrompt_IsKept(string filter, string count)
        {
            CadCommandSession session = Texts();

            Assert.Equal(count, Value(session, "(if (setq s (ssget \"X\" '" + filter + ")) (sslength s))"));
        }

        #endregion

        #region vl-cmdf in a callback and vl-catch-all-apply

        [Fact]
        public void VlCmdfInACallback_GivesNilStartsNothingAndTheCallbackGoesOn()
        {
            CadCommandSession session = Session(Blank());
            Run(
                session,
                "(setq res 'unset after nil)",
                "(defun pt (r a) (setq res (vl-cmdf \"_.POINT\" \"1,1\")) (setq after 1))",
                "(vlr-command-reactor nil '((:vlr-commandEnded . pt)))"
            );

            Run(session, "LINE", P(0, 0), P(10, 0), Enter);

            // AutoCAD 2021 (V6 p2): nil, no command made, no error, the rest of the callback runs
            Assert.Equal("nil", Value(session, "(eval (quote res))"));
            Assert.Equal("1", Value(session, "(eval (quote after))"));
            Assert.Empty(All<DxfDBPoint>(session.Document.ModelSpace));
            Assert.DoesNotContain(session.History, l => l.Contains("error"));
        }

        [Fact]
        public void VlCatchAllApplyWithTheFunctionAlone_CallsItWithNoArguments()
        {
            CadCommandSession session = Session(Blank());

            Assert.Equal("5", Value(session, "(vl-catch-all-apply '(lambda () 5))"));
            Assert.Equal(
                "\"divide by zero\"",
                Value(session, "(vl-catch-all-error-message (vl-catch-all-apply '(lambda () (/ 1 0))))")
            );
        }

        #endregion
    }
}

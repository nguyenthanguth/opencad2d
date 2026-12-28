using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// What AutoCAD 2021 did (accoreconsole, 2026-12-28) where a constraint had no nearer way to turn an object, where one
    /// of tied objects was edited, and where dimensions of level and upright distances were copied. Each case is its script
    /// and what AutoCAD's saved file reads as, checked with U and REDO as <see cref="ConstraintValuesC55AcadTests"/>.
    /// </summary>
    public sealed class ConstraintTurnsC57AcadTests
    {
        /// <summary>
        /// A line of its own ties: rotated about its start it keeps the new end; a circle moved past the line tangent to it
        /// takes the line to the nearer side; a line with a fixed end made level turns about that end.
        /// </summary>
        [Theory]
        [InlineData(
            "z1",
            0,
            "ellipse 60,60 30,10 0.5;do GCHORIZONTAL 90,70",
            "ELLIPSE (60.0000,60.0000) m(31.6228,0.0000) k0.5000;G Horizontal e0.Whole"
        )]
        [InlineData(
            "z2",
            0,
            "line 20,20 80,40;line 20,60 80,80;do GCPARALLEL 50,30 50,70;do GCHORIZONTAL 35,25",
            "LINE (20.0000,20.0000) (83.2456,20.0000) | LINE (20.0000,60.0000) (83.2456,60.0000);G Horizontal e0.Whole;G Parallel e0.Whole e1.Whole"
        )]
        [InlineData(
            "z4",
            0,
            "line 20,20 80,40;do DCALIGNED 20,20 80,40 60,10 -;do GCHORIZONTAL 35,25",
            "LINE (20.0000,20.0000) (83.2456,20.0000);D Aligned e0.Start e0.End;G Horizontal e0.Whole"
        )]
        [InlineData(
            "z5",
            0,
            "text 40,40 10 30;do GCHORIZONTAL 42,44",
            "TEXT (40.0000,40.0000) a0.0000;G Horizontal e0.Whole"
        )]
        [InlineData(
            "z6",
            0,
            "line 20,20 80,40;do GCFIX 80,40;do GCHORIZONTAL 35,25",
            "LINE (16.7544,40.0000) (80.0000,40.0000);G Fix e0.End;G Horizontal e0.Whole"
        )]
        [InlineData(
            "z7",
            0,
            "line 20,20 20,100;do GCFIX 20,100;do GCHORIZONTAL 20,30",
            "LINE (-60.0000,100.0000) (20.0000,100.0000);G Fix e0.End;G Horizontal e0.Whole"
        )]
        [InlineData(
            "z8",
            0,
            "circle 60,60 30;line 0,30 140,30;do GCTANGENT 90,60 20,30;do MOVE #1 - 0,0 0,50",
            "CIRCLE (60.0000,50.0000) r30.0000 | LINE (0.0000,80.0000) (140.0000,80.0000);G Tangent e0.Whole e1.Whole"
        )]
        [InlineData(
            "z9",
            0,
            "circle 60,60 30;line 0,30 140,30;do GCTANGENT 90,60 20,30;do MOVE #1 - 0,0 0,80",
            "CIRCLE (60.0000,80.0000) r30.0000 | LINE (0.0000,110.0000) (140.0000,110.0000);G Tangent e0.Whole e1.Whole"
        )]
        [InlineData(
            "za",
            0,
            "circle 60,60 30;line 0,30 140,30;do GCTANGENT 90,60 20,30;do MOVE #0 - 0,0 0,-80",
            "CIRCLE (60.0000,-20.0000) r30.0000 | LINE (0.0000,10.0000) (140.0000,10.0000);G Tangent e0.Whole e1.Whole"
        )]
        [InlineData(
            "zb",
            0,
            "line 20,20 100,20;do GCHORIZONTAL 40,20;do STRETCH C 90,10 110,30 - 0,0 10,15",
            "LINE (18.7586,35.0000) (110.0000,35.0000);G Horizontal e0.Whole"
        )]
        [InlineData(
            "zc",
            0,
            "line 20,20 100,20;do GCHORIZONTAL 40,20;do ROTATE #0 - 20,20 40",
            "LINE (1.2836,71.4230) (81.2836,71.4230);G Horizontal e0.Whole"
        )]
        [InlineData(
            "zd",
            0,
            "line 20,20 100,20;do GCHORIZONTAL 40,20;do ROTATE #0 - 0,0 90",
            "LINE (-20.0000,20.0000) (60.0000,20.0000);G Horizontal e0.Whole"
        )]
        [InlineData(
            "ze",
            0,
            "line 20,20 100,20;do GCHORIZONTAL 40,20;do ROTATE #0 - 0,0 180",
            "LINE (-20.0000,-20.0000) (-100.0000,-20.0000);G Horizontal e0.Whole"
        )]
        [InlineData(
            "zf",
            0,
            "line 20,20 80,40;do DCALIGNED 20,20 80,40 60,10 -;do ROTATE #0 - 0,0 40",
            "LINE (2.4651,28.1766) (35.5721,82.0648);D Aligned e0.Start e0.End"
        )]
        [InlineData(
            "zg",
            0,
            "line 20,20 80,40;do DCALIGNED 20,20 80,40 60,10 -;do SCALE #0 - 0,0 1.5",
            "LINE (30.0000,30.0000) (90.0000,50.0000);D Aligned e0.Start e0.End"
        )]
        [InlineData(
            "zh",
            0,
            "line 20,20 100,20;line 100,20 100,80;do GCCOINCIDENT 80,20 100,40;do GCHORIZONTAL 40,20;do ROTATE #0 - 20,20 40",
            "LINE (1.2836,71.4230) (81.2836,71.4230) | LINE (81.2836,41.4230) (81.2836,101.4230);G Coincident e0.End e1.Mid;G Horizontal e0.Whole"
        )]
        [InlineData(
            "zi",
            0,
            "line 20,20 80,40;line 20,60 80,80;do GCPARALLEL 50,30 50,70;do ROTATE #0 - 0,0 90",
            "LINE (-20.0000,20.0000) (-40.0000,80.0000) | LINE (20.0000,60.0000) (0.0000,120.0000);G Parallel e0.Whole e1.Whole"
        )]
        [InlineData(
            "zj",
            0,
            "line 20,20 80,40;line 120,20 100,80;do GCPERPENDICULAR 50,30 110,50;do ROTATE #0 - 0,0 90",
            "LINE (-20.0000,20.0000) (-40.0000,80.0000) | LINE (120.0000,20.0000) (60.0000,0.0000);G Perpendicular e0.Whole e1.Whole"
        )]
        [InlineData(
            "zk",
            0,
            "line 20,20 100,20;line 100,20 160,90;do GCCOINCIDENT 80,20 112,34;do GCVERTICAL 40,20",
            "LINE (20.0000,20.0000) (20.0000,100.0000) | LINE (20.0000,100.0000) (-50.0000,160.0000);G Coincident e0.End e1.Start;G Vertical e0.Whole"
        )]
        [InlineData(
            "zo",
            0,
            "line 20,20 100,20;line 30,60 50,120;do GCCOLLINEAR 40,20 35,75",
            "LINE (20.0000,20.0000) (100.0000,20.0000) | LINE (30.0000,20.0000) (93.2456,20.0000);G Collinear e0.Whole e1.Whole"
        )]
        public void A_rotated_stretched_or_moved_object_alone_yields_where_AutoCAD_yields(
            string tag,
            int removed,
            string script,
            string expected
        ) => ConstraintValuesC55AcadTests.Check(tag, removed, script, expected);

        /// <summary>
        /// A constraint put on what runs at right angles to it, where no way to turn is nearer than the other: AutoCAD 2021 turns
        /// a level line to +X, an upright one to +Y, a second line the way of the first, a perpendicular one 90 degrees
        /// counterclockwise of it, about the end picked. A line from (200, 100) to (200, 180) picked near its start and made
        /// level ends at (280, 100). What is joined to the end that moves turns with it, as one body.
        /// </summary>
        [Theory]
        [InlineData(
            "a1",
            0,
            "line 200,100 200,180;do GCHORIZONTAL 200,110",
            "LINE (200.0000,100.0000) (280.0000,100.0000);G Horizontal e0.Whole"
        )]
        [InlineData(
            "a2",
            0,
            "line 200,100 200,180;do GCHORIZONTAL 200,170",
            "LINE (120.0000,180.0000) (200.0000,180.0000);G Horizontal e0.Whole"
        )]
        [InlineData(
            "a3",
            0,
            "line 200,180 200,100;do GCHORIZONTAL 200,110",
            "LINE (120.0000,100.0000) (200.0000,100.0000);G Horizontal e0.Whole"
        )]
        [InlineData(
            "a4",
            0,
            "line 200,180 200,100;do GCHORIZONTAL 200,170",
            "LINE (200.0000,180.0000) (280.0000,180.0000);G Horizontal e0.Whole"
        )]
        [InlineData(
            "a5",
            0,
            "line 0,0 0,80;do GCHORIZONTAL 0,70",
            "LINE (-80.0000,80.0000) (0.0000,80.0000);G Horizontal e0.Whole"
        )]
        [InlineData(
            "a6",
            0,
            "line -200,-100 -200,-180;do GCHORIZONTAL -200,-110",
            "LINE (-200.0000,-100.0000) (-120.0000,-100.0000);G Horizontal e0.Whole"
        )]
        [InlineData(
            "b1",
            0,
            "line 20,30 120,30;do GCVERTICAL 30,30",
            "LINE (20.0000,30.0000) (20.0000,130.0000);G Vertical e0.Whole"
        )]
        [InlineData(
            "b2",
            0,
            "line 20,30 120,30;do GCVERTICAL 110,30",
            "LINE (120.0000,-70.0000) (120.0000,30.0000);G Vertical e0.Whole"
        )]
        [InlineData(
            "b3",
            0,
            "line 120,30 20,30;do GCVERTICAL 30,30",
            "LINE (20.0000,-70.0000) (20.0000,30.0000);G Vertical e0.Whole"
        )]
        [InlineData(
            "b4",
            0,
            "line 120,30 20,30;do GCVERTICAL 110,30",
            "LINE (120.0000,30.0000) (120.0000,130.0000);G Vertical e0.Whole"
        )]
        [InlineData(
            "b5",
            0,
            "line -120,-30 -20,-30;do GCVERTICAL -30,-30",
            "LINE (-20.0000,-130.0000) (-20.0000,-30.0000);G Vertical e0.Whole"
        )]
        [InlineData(
            "c1",
            0,
            "pl 20,20 120,20 120,80;do GCHORIZONTAL 120,30",
            "LWPOLYLINE (20.0000,20.0000) (120.0000,20.0000) (180.0000,20.0000);G Horizontal e0.s1.Whole"
        )]
        [InlineData(
            "c2",
            0,
            "pl 20,20 120,20 120,80;do GCHORIZONTAL 120,70",
            "LWPOLYLINE (20.0000,20.0000) (60.0000,80.0000) (120.0000,80.0000);G Horizontal e0.s1.Whole"
        )]
        [InlineData(
            "c3",
            0,
            "pl 20,20 120,20 120,80;do GCVERTICAL 30,20",
            "LWPOLYLINE (20.0000,20.0000) (20.0000,120.0000) (120.0000,80.0000);G Vertical e0.s0.Whole"
        )]
        [InlineData(
            "c4",
            0,
            "pl 20,20 120,20 120,80;do GCVERTICAL 110,20",
            "LWPOLYLINE (120.0000,-80.0000) (120.0000,20.0000) (120.0000,80.0000);G Vertical e0.s0.Whole"
        )]
        [InlineData(
            "c5",
            0,
            "plc 20,20 120,40 90,100 20,90;do GCHORIZONTAL 20,80",
            "LWPOLYLINE (90.0000,90.0000) (120.0000,40.0000) (90.0000,100.0000) (20.0000,90.0000);G Horizontal e0.s3.Whole"
        )]
        [InlineData(
            "c6",
            0,
            "pl 20,20 60,30 60,90 110,100;do GCHORIZONTAL 60,50",
            "LWPOLYLINE (20.0000,20.0000) (60.0000,30.0000) (120.0000,30.0000) (110.0000,100.0000);G Horizontal e0.s1.Whole"
        )]
        [InlineData(
            "c7",
            0,
            "pl 20,20 40,60 90,60 100,110;do GCVERTICAL 50,60",
            "LWPOLYLINE (20.0000,20.0000) (40.0000,60.0000) (40.0000,110.0000) (100.0000,110.0000);G Vertical e0.s1.Whole"
        )]
        [InlineData(
            "d1",
            0,
            "line 20,20 60,25;line 20,80 70,90;do GCHORIZONTAL 2Points 20,20 20,80",
            "LINE (20.0000,20.0000) (60.0000,25.0000) | LINE (20.0000,20.0000) (70.0000,30.0000);G Horizontal e0.Start e1.Start"
        )]
        [InlineData(
            "d2",
            0,
            "line 20,20 25,60;line 80,20 90,70;do GCVERTICAL 2Points 20,20 80,20",
            "LINE (20.0000,20.0000) (25.0000,60.0000) | LINE (20.0000,20.0000) (30.0000,70.0000);G Vertical e0.Start e1.Start"
        )]
        [InlineData(
            "d3",
            0,
            "line 200,100 200,180;do GCHORIZONTAL 2Points 200,100 200,180",
            "LINE (200.0000,100.0000) (280.0000,100.0000);G Horizontal e0.Start e0.End"
        )]
        [InlineData(
            "e1",
            0,
            "line 20,20 100,20;line 130,30 130,100;do GCPARALLEL 40,20 130,40",
            "LINE (20.0000,20.0000) (100.0000,20.0000) | LINE (130.0000,30.0000) (200.0000,30.0000);G Parallel e0.Whole e1.Whole"
        )]
        [InlineData(
            "e2",
            0,
            "line 20,20 100,20;line 130,30 130,100;do GCPARALLEL 40,20 130,90",
            "LINE (20.0000,20.0000) (100.0000,20.0000) | LINE (60.0000,100.0000) (130.0000,100.0000);G Parallel e0.Whole e1.Whole"
        )]
        [InlineData(
            "e3",
            0,
            "line 20,20 100,20;line 130,100 130,30;do GCPARALLEL 40,20 130,40",
            "LINE (20.0000,20.0000) (100.0000,20.0000) | LINE (60.0000,30.0000) (130.0000,30.0000);G Parallel e0.Whole e1.Whole"
        )]
        [InlineData(
            "e4",
            0,
            "line 130,30 130,100;line 20,20 100,20;do GCPARALLEL 130,40 40,20",
            "LINE (130.0000,30.0000) (130.0000,100.0000) | LINE (20.0000,20.0000) (20.0000,100.0000);G Parallel e0.Whole e1.Whole"
        )]
        [InlineData(
            "e5",
            0,
            "line 20,20 80,100;line 120,100 200,40;do GCPARALLEL 35,40 132,91",
            "LINE (20.0000,20.0000) (80.0000,100.0000) | LINE (120.0000,100.0000) (180.0000,180.0000);G Parallel e0.Whole e1.Whole"
        )]
        [InlineData(
            "e6",
            0,
            "line 20,20 80,100;line 120,100 200,40;do GCPARALLEL 35,40 188,49",
            "LINE (20.0000,20.0000) (80.0000,100.0000) | LINE (140.0000,-40.0000) (200.0000,40.0000);G Parallel e0.Whole e1.Whole"
        )]
        [InlineData(
            "f1",
            0,
            "line 20,20 100,20;line 20,60 100,60;do GCPERPENDICULAR 40,20 30,60",
            "LINE (20.0000,20.0000) (100.0000,20.0000) | LINE (20.0000,60.0000) (20.0000,140.0000);G Perpendicular e0.Whole e1.Whole"
        )]
        [InlineData(
            "f2",
            0,
            "line 20,20 100,20;line 100,60 20,60;do GCPERPENDICULAR 40,20 30,60",
            "LINE (20.0000,20.0000) (100.0000,20.0000) | LINE (20.0000,-20.0000) (20.0000,60.0000);G Perpendicular e0.Whole e1.Whole"
        )]
        [InlineData(
            "f3",
            0,
            "line 20,20 100,20;line 130,20 190,20;do GCPERPENDICULAR 40,20 140,20",
            "LINE (20.0000,20.0000) (100.0000,20.0000) | LINE (130.0000,20.0000) (130.0000,80.0000);G Perpendicular e0.Whole e1.Whole"
        )]
        [InlineData(
            "f4",
            0,
            "line 20,20 80,100;line 60,10 120,90;do GCPERPENDICULAR 35,40 108,74",
            "LINE (20.0000,20.0000) (80.0000,100.0000) | LINE (200.0000,30.0000) (120.0000,90.0000);G Perpendicular e0.Whole e1.Whole"
        )]
        [InlineData(
            "f5",
            0,
            "line 20,20 80,100;line 60,10 120,90;do GCPERPENDICULAR 65,80 69,22",
            "LINE (20.0000,20.0000) (80.0000,100.0000) | LINE (60.0000,10.0000) (-20.0000,70.0000);G Perpendicular e0.Whole e1.Whole"
        )]
        [InlineData(
            "g1",
            0,
            "line 20,20 100,20;line 60,-20 60,60;do GCCOLLINEAR 40,20 60,40",
            "LINE (20.0000,20.0000) (100.0000,20.0000) | LINE (60.0000,20.0000) (140.0000,20.0000);G Collinear e0.Whole e1.Whole"
        )]
        [InlineData(
            "g2",
            0,
            "line 20,20 100,20;line 130,30 130,100;do GCCOLLINEAR 40,20 130,40",
            "LINE (20.0000,20.0000) (100.0000,20.0000) | LINE (130.0000,20.0000) (200.0000,20.0000);G Collinear e0.Whole e1.Whole"
        )]
        [InlineData(
            "g3",
            0,
            "line 130,30 130,100;line 20,20 100,20;do GCCOLLINEAR 130,40 90,20",
            "LINE (130.0000,30.0000) (130.0000,100.0000) | LINE (130.0000,20.0000) (130.0000,100.0000);G Collinear e0.Whole e1.Whole"
        )]
        [InlineData(
            "h1",
            0,
            "line 0,0 100,0;line 0,0 0,80;do DCANGULAR 80,0 0,60 30,30 -;do -PARAMETERS Edit ang1 0 -",
            "LINE (0.0000,0.0000) (100.0000,0.0000) | LINE (0.0000,0.0000) (80.0000,0.0000);D Angular e0.Whole e1.Whole dir 1"
        )]
        [InlineData(
            "h2",
            0,
            "line 0,0 100,0;line 0,0 0,80;do DCANGULAR 80,0 0,60 30,30 -;do -PARAMETERS Edit ang1 180 -",
            "LINE (0.0000,0.0000) (100.0000,0.0000) | LINE (0.0000,0.0000) (-80.0000,-0.0000);D Angular e0.Whole e1.Whole dir 1"
        )]
        [InlineData(
            "h3",
            0,
            "line 0,0 100,0;line 0,0 50,86.6025;do DCANGULAR 80,0 40,69.282 30,15 -;do -PARAMETERS Edit ang1 0 -",
            "LINE (0.0000,0.0000) (100.0000,0.0000) | LINE (0.0000,0.0000) (100.0000,0.0000);D Angular e0.Whole e1.Whole dir 1"
        )]
        [InlineData(
            "h4",
            0,
            "line 0,0 100,0;line 0,0 50,86.6025;do DCANGULAR 80,0 40,69.282 30,15 -;do -PARAMETERS Edit ang1 180 -",
            "LINE (0.0000,0.0000) (100.0000,0.0000) | LINE (0.0000,0.0000) (-100.0000,-0.0000);D Angular e0.Whole e1.Whole dir 1"
        )]
        [InlineData(
            "h6",
            0,
            "line 0,0 100,0;line 0,0 -40,69.282;do DCANGULAR 80,0 -32,55.4256 10,30 -;do -PARAMETERS Edit ang1 0 -",
            "LINE (0.0000,0.0000) (100.0000,0.0000) | LINE (0.0000,0.0000) (80.0000,0.0000);D Angular e0.Whole e1.Whole dir 1"
        )]
        [InlineData(
            "i1",
            0,
            "ellipse 60,60 0,40 0.5;do GCHORIZONTAL 60,100",
            "ELLIPSE (60.0000,60.0000) m(40.0000,0.0000) k0.5000;G Horizontal e0.Whole"
        )]
        [InlineData(
            "i2",
            0,
            "ellipse 60,60 40,0 0.5;do GCVERTICAL 100,60",
            "ELLIPSE (60.0000,60.0000) m(0.0000,40.0000) k0.5000;G Vertical e0.Whole"
        )]
        [InlineData(
            "i3",
            0,
            "line 20,20 100,20;ellipse 60,60 0,40 0.5;do GCPARALLEL 40,20 60,100",
            "LINE (20.0000,20.0000) (100.0000,20.0000) | ELLIPSE (60.0000,60.0000) m(40.0000,0.0000) k0.5000;G Parallel e0.Whole e1.Whole"
        )]
        [InlineData(
            "i4",
            0,
            "line 20,20 100,20;ellipse 60,60 40,0 0.5;do GCPERPENDICULAR 40,20 100,60",
            "LINE (20.0000,20.0000) (100.0000,20.0000) | ELLIPSE (60.0000,60.0000) m(-0.0000,40.0000) k0.5000;G Perpendicular e0.Whole e1.Whole"
        )]
        [InlineData(
            "i6",
            0,
            "ellipse 60,60 0,-40 0.5;do GCHORIZONTAL 60,20",
            "ELLIPSE (60.0000,60.0000) m(40.0000,0.0000) k0.5000;G Horizontal e0.Whole"
        )]
        [InlineData(
            "j1",
            0,
            "text 40,40 10 90;do GCHORIZONTAL 36,50",
            "TEXT (40.0000,40.0000) a0.0000;G Horizontal e0.Whole"
        )]
        [InlineData(
            "j2",
            0,
            "text 40,40 10 0;do GCVERTICAL 45,44",
            "TEXT (40.0000,40.0000) a1.5708;G Vertical e0.Whole"
        )]
        [InlineData(
            "j3",
            0,
            "text 40,40 10 270;do GCHORIZONTAL 44,30",
            "TEXT (40.0000,40.0000) a0.0000;G Horizontal e0.Whole"
        )]
        [InlineData(
            "j4",
            0,
            "line 20,20 100,20;text 140,40 10 90;do GCPARALLEL 40,20 136,50",
            "LINE (20.0000,20.0000) (100.0000,20.0000) | TEXT (140.0000,40.0000) a0.0000;G Parallel e0.Whole e1.Whole"
        )]
        [InlineData(
            "j5",
            0,
            "line 20,20 100,20;text 140,40 10 0;do GCPERPENDICULAR 40,20 145,44",
            "LINE (20.0000,20.0000) (100.0000,20.0000) | TEXT (140.0000,40.0000) a1.5708;G Perpendicular e0.Whole e1.Whole"
        )]
        [InlineData(
            "k1",
            0,
            "line 20,20 20,100;line 20,100 90,130;do GCCOINCIDENT 20,90 27,103;do GCHORIZONTAL 20,30",
            "LINE (20.0000,20.0000) (100.0000,20.0000) | LINE (100.0000,20.0000) (130.0000,-50.0000);G Coincident e0.End e1.Start;G Horizontal e0.Whole"
        )]
        [InlineData(
            "k2",
            0,
            "line 20,20 20,100;line 20,100 90,130;do GCCOINCIDENT 20,90 27,103;do GCHORIZONTAL 20,90",
            "LINE (-60.0000,100.0000) (20.0000,100.0000) | LINE (20.0000,100.0000) (90.0000,130.0000);G Coincident e0.End e1.Start;G Horizontal e0.Whole"
        )]
        [InlineData(
            "k3",
            0,
            "line 20,20 20,100;line 20,100 90,100;do GCCOINCIDENT 20,90 30,100;do GCHORIZONTAL 60,100;do GCHORIZONTAL 20,30",
            "LINE (20.0000,20.0000) (100.0000,20.0000) | LINE (100.0000,20.0000) (170.0000,20.0000);G Coincident e0.End e1.Start;G Horizontal e0.Whole;G Horizontal e1.Whole"
        )]
        [InlineData(
            "k4",
            0,
            "line 20,20 20,100;line 20,100 90,100;do GCCOINCIDENT 20,90 30,100;do GCFIX 20,20;do GCHORIZONTAL 20,90",
            "LINE (20.0000,20.0000) (100.0000,20.0000) | LINE (100.0000,20.0000) (100.0000,-50.0000);G Coincident e0.End e1.Start;G Fix e0.Start;G Horizontal e0.Whole"
        )]
        [InlineData(
            "k5",
            0,
            "line 20,20 20,100;line 20,100 90,100;do GCCOINCIDENT 20,90 30,100;do GCFIX 20,100;do GCHORIZONTAL 20,30",
            "LINE (-60.0000,100.0000) (20.0000,100.0000) | LINE (20.0000,100.0000) (90.0000,100.0000);G Coincident e0.End e1.Start;G Fix e1.Start;G Horizontal e0.Whole"
        )]
        [InlineData(
            "k6",
            0,
            "line 20,20 20,100;line 20,100 90,100;do GCCOINCIDENT 20,90 30,100;do GCEQUAL 20,60 60,100;do GCHORIZONTAL 20,30",
            "LINE (20.0000,20.0000) (100.0000,20.0000) | LINE (100.0000,20.0000) (180.0000,20.0000);G Coincident e0.End e1.Start;G EqualLength e0.Whole e1.Whole;G Horizontal e0.Whole"
        )]
        [InlineData(
            "k7",
            0,
            "line 20,20 20,100;line 20,100 90,100;do GCCOINCIDENT 20,90 30,100;do GCPERPENDICULAR 20,60 60,100;do GCHORIZONTAL 20,30",
            "LINE (20.0000,20.0000) (100.0000,20.0000) | LINE (100.0000,20.0000) (100.0000,-50.0000);G Coincident e0.End e1.Start;G Horizontal e0.Whole;G Perpendicular e0.Whole e1.Whole"
        )]
        [InlineData(
            "k9",
            0,
            "line 20,20 20,100;line 20,20 -40,30;line 20,100 90,130;do GCCOINCIDENT 20,30 10,22;do GCCOINCIDENT 20,90 27,103;do GCHORIZONTAL 20,60",
            "LINE (20.0000,20.0000) (100.0000,20.0000) | LINE (20.0000,20.0000) (-40.0000,30.0000) | LINE (100.0000,20.0000) (130.0000,-50.0000);G Coincident e0.End e2.Start;G Coincident e0.Start e1.Start;G Horizontal e0.Whole"
        )]
        [InlineData(
            "k10",
            0,
            "line 20,30 120,30;line 120,30 150,90;do GCCOINCIDENT 110,30 123,36;do GCVERTICAL 30,30",
            "LINE (20.0000,30.0000) (20.0000,130.0000) | LINE (20.0000,130.0000) (-40.0000,160.0000);G Coincident e0.End e1.Start;G Vertical e0.Whole"
        )]
        [InlineData(
            "k12",
            0,
            "line 20,20 20,100;line 20,100 90,100;do GCCOINCIDENT 20,90 30,100;do GCPARALLEL 20,30 60,100",
            "LINE (20.0000,20.0000) (20.0000,100.0000) | LINE (20.0000,100.0000) (20.0000,170.0000);G Coincident e0.End e1.Start;G Parallel e0.Whole e1.Whole"
        )]
        [InlineData(
            "k16",
            0,
            "plc 20,20 100,20 100,80 20,80;do GCPERPENDICULAR 60,20 100,50;do GCHORIZONTAL 100,30",
            "LWPOLYLINE (100.0000,100.0000) (100.0000,20.0000) (160.0000,20.0000) (20.0000,80.0000);G Horizontal e0.s1.Whole;G Perpendicular e0.s0.Whole e0.s1.Whole"
        )]
        [InlineData(
            "k18",
            0,
            "line 20,20 20,100;line 20,100 90,100;do GCCOINCIDENT 20,90 30,100;do DCALIGNED Object 60,100 60,120 -;do GCHORIZONTAL 20,30",
            "LINE (20.0000,20.0000) (100.0000,20.0000) | LINE (100.0000,20.0000) (100.0000,-50.0000);D Aligned e1.Start e1.End;G Coincident e0.End e1.Start;G Horizontal e0.Whole"
        )]
        [InlineData(
            "m1",
            0,
            "line 20,20 60,89.282;line 60,89.282 130,119.282;do GCCOINCIDENT 56,82 67,92.282;do GCHORIZONTAL 28,33.856",
            "LINE (20.0000,20.0000) (100.0000,20.0000) | LINE (100.0000,20.0000) (160.9807,-25.6218);G Coincident e0.End e1.Start;G Horizontal e0.Whole"
        )]
        [InlineData(
            "m2",
            0,
            "line 20,20 60,89.282;line 60,89.282 130,119.282;do GCCOINCIDENT 56,82 67,92.282;do GCHORIZONTAL 52,75.426",
            "LINE (-20.0000,89.2820) (60.0000,89.2820) | LINE (60.0000,89.2820) (130.0000,119.2820);G Coincident e0.End e1.Start;G Horizontal e0.Whole"
        )]
        [InlineData(
            "m3",
            0,
            "line 20,20 60,89.282;line 60,89.282 130,119.282;do GCCOINCIDENT 56,82 67,92.282;do GCVERTICAL 28,33.856",
            "LINE (20.0000,20.0000) (20.0000,100.0000) | LINE (20.0000,100.0000) (65.6218,160.9807);G Coincident e0.End e1.Start;G Vertical e0.Whole"
        )]
        [InlineData(
            "m4",
            0,
            "line 20,20 60,89.282;line 60,89.282 140,89.282;do GCCOINCIDENT 56,82 70,89.282;do GCHORIZONTAL 100,89.282;do GCHORIZONTAL 28,33.856",
            "LINE (20.0000,20.0000) (100.0000,20.0000) | LINE (100.0000,20.0000) (180.0000,20.0000);G Coincident e0.End e1.Start;G Horizontal e0.Whole;G Horizontal e1.Whole"
        )]
        [InlineData(
            "m5",
            0,
            "line 20,20 60,89.282;line 60,89.282 140,89.282;do GCCOINCIDENT 56,82 70,89.282;do GCEQUAL 40,54.641 100,89.282;do GCHORIZONTAL 28,33.856",
            "LINE (20.0000,20.0000) (100.0000,20.0000) | LINE (100.0000,20.0000) (179.9999,20.0000);G Coincident e0.End e1.Start;G EqualLength e0.Whole e1.Whole;G Horizontal e0.Whole"
        )]
        [InlineData(
            "m6",
            0,
            "line 20,20 60,89.282;line 60,89.282 130,119.282;do GCCOINCIDENT 56,82 67,92.282;do GCFIX 20,20;do GCHORIZONTAL 52,75.426",
            "LINE (20.0000,20.0000) (100.0000,20.0000) | LINE (100.0000,20.0000) (160.9807,-25.6218);G Coincident e0.End e1.Start;G Fix e0.Start;G Horizontal e0.Whole"
        )]
        [InlineData(
            "m7",
            0,
            "line 20,20 60,89.282;line 60,89.282 130,119.282;line 130,119.282 180,80;do GCCOINCIDENT 56,82 67,92.282;do GCCOINCIDENT 120,115 137,113;do GCHORIZONTAL 28,33.856",
            "LINE (20.0000,20.0000) (100.0000,20.0000) | LINE (100.0000,20.0000) (160.9807,-25.6218) | LINE (160.9807,-25.6218) (151.9615,-88.5640);G Coincident e0.End e1.Start;G Coincident e1.End e2.Start;G Horizontal e0.Whole"
        )]
        [InlineData(
            "m8",
            0,
            "line 20,20 20,100;line 20,100 90,130;line 90,130 140,90;do GCCOINCIDENT 20,90 27,103;do GCCOINCIDENT 83,127 97,124;do GCHORIZONTAL 20,30",
            "LINE (20.0000,20.0000) (100.0000,20.0000) | LINE (100.0000,20.0000) (130.0000,-50.0000) | LINE (130.0000,-50.0000) (90.0000,-100.0000);G Coincident e0.End e1.Start;G Coincident e1.End e2.Start;G Horizontal e0.Whole"
        )]
        [InlineData(
            "m9",
            0,
            "line 20,20 20,100;line 20,100 90,130;line 90,130 140,90;do GCCOINCIDENT 20,90 27,103;do GCCOINCIDENT 83,127 97,124;do GCFIX Object 115,110;do GCHORIZONTAL 20,30",
            "LINE (20.0000,20.0000) (100.0000,20.0000) | LINE (100.0000,20.0000) (90.0000,130.0000) | LINE (90.0000,130.0000) (140.0000,90.0000);G Coincident e0.End e1.Start;G Coincident e1.End e2.Start;G Fix e2.Whole;G Horizontal e0.Whole"
        )]
        [InlineData(
            "m10",
            0,
            "line 20,20 20,100;line 50,30 50,90;do GCPARALLEL 20,30 50,40;do GCHORIZONTAL 20,30",
            "LINE (20.0000,20.0000) (100.0000,20.0000) | LINE (50.0000,30.0000) (110.0000,30.0000);G Horizontal e0.Whole;G Parallel e0.Whole e1.Whole"
        )]
        [InlineData(
            "m11",
            0,
            "line 20,20 20,100;line 50,30 110,30;do GCPERPENDICULAR 20,30 60,30;do GCHORIZONTAL 20,30",
            "LINE (20.0000,20.0000) (100.0000,20.0000) | LINE (50.0000,30.0000) (50.0000,-30.0000);G Horizontal e0.Whole;G Perpendicular e0.Whole e1.Whole"
        )]
        [InlineData(
            "n5",
            0,
            "line 20,20 60,25;line 40,80 90,100;do GCHORIZONTAL 2Points 20,20 40,80",
            "LINE (20.0000,20.0000) (60.0000,25.0000) | LINE (40.0000,20.0000) (90.0000,40.0000);G Horizontal e0.Start e1.Start"
        )]
        [InlineData(
            "n6",
            0,
            "line 20,20 60,25;line 40,80 90,100;do GCHORIZONTAL 2Points 20,20 90,100",
            "LINE (20.0000,20.0000) (60.0000,25.0000) | LINE (40.0000,0.0000) (90.0000,20.0000);G Horizontal e0.Start e1.End"
        )]
        [InlineData(
            "n7",
            0,
            "line 20,20 25,60;line 80,40 90,90;do GCVERTICAL 2Points 20,20 90,90",
            "LINE (20.0000,20.0000) (25.0000,60.0000) | LINE (10.0000,40.0000) (20.0000,90.0000);G Vertical e0.Start e1.End"
        )]
        public void A_turned_line_text_or_axis_goes_where_AutoCAD_turns_it(
            string tag,
            int removed,
            string script,
            string expected
        ) => ConstraintValuesC55AcadTests.Check(tag, removed, script, expected);

        /// <summary>
        /// Two lines joined end to start at a right angle, where the angle between the rays and the angle between the
        /// directions are both 90: AutoCAD 2021 takes the rays from the joint, so ang1 = 45 puts the second line's far end at
        /// (69.5, 50.5) and ang1 = 0 lays it back along the first.
        /// </summary>
        [Theory]
        [InlineData(
            "o0",
            0,
            "line 20,20 20,100;line 20,100 90,100;do GCCOINCIDENT 20,90 30,100;do DCANGULAR 20,30 80,100 40,80 -;do -PARAMETERS Edit ang1 0 -",
            "LINE (20.0000,20.0000) (20.0000,100.0000) | LINE (20.0000,100.0000) (20.0000,30.0000);D Angular e0.Whole e1.Whole dir 2;G Coincident e0.End e1.Start"
        )]
        [InlineData(
            "o1",
            0,
            "line 20,20 20,100;line 20,100 90,100;do GCCOINCIDENT 20,90 30,100;do DCANGULAR 20,30 80,100 40,80 -;do -PARAMETERS Edit ang1 45 -",
            "LINE (20.0000,20.0000) (20.0000,100.0000) | LINE (20.0000,100.0000) (69.4975,50.5025);D Angular e0.Whole e1.Whole dir 2;G Coincident e0.End e1.Start"
        )]
        [InlineData(
            "o2",
            0,
            "line 20,20 20,100;line 20,100 90,100;do GCCOINCIDENT 20,90 30,100;do DCANGULAR 20,30 80,100 40,80 -;do -PARAMETERS Edit ang1 180 -",
            "LINE (20.0000,20.0000) (20.0000,100.0000) | LINE (20.0000,100.0000) (20.0000,170.0000);D Angular e0.Whole e1.Whole dir 2;G Coincident e0.End e1.Start"
        )]
        [InlineData(
            "o3",
            0,
            "line 20,20 20,100;line 20,100 90,100;do GCCOINCIDENT 20,90 30,100;do DCANGULAR 20,30 80,100 40,80 -;do -PARAMETERS Edit ang1 135 -",
            "LINE (20.0000,20.0000) (20.0000,100.0000) | LINE (20.0000,100.0000) (69.4975,149.4975);D Angular e0.Whole e1.Whole dir 2;G Coincident e0.End e1.Start"
        )]
        [InlineData(
            "o4",
            0,
            "line 20,20 20,100;line 20,100 90,100;do GCCOINCIDENT 20,90 30,100;do DCANGULAR 80,100 20,30 40,80 -;do -PARAMETERS Edit ang1 0 -",
            "LINE (100.0000,100.0000) (20.0000,100.0000) | LINE (20.0000,100.0000) (90.0000,100.0000);D Angular e1.Whole e0.Whole dir -2;G Coincident e0.End e1.Start"
        )]
        [InlineData(
            "o5",
            0,
            "line 20,20 20,100;line 20,100 90,100;do GCCOINCIDENT 20,90 30,100;do DCANGULAR 80,100 20,30 40,80 -;do -PARAMETERS Edit ang1 45 -",
            "LINE (76.5685,43.4315) (20.0000,100.0000) | LINE (20.0000,100.0000) (90.0000,100.0000);D Angular e1.Whole e0.Whole dir -2;G Coincident e0.End e1.Start"
        )]
        [InlineData(
            "o6",
            0,
            "line 20,20 20,100;line 20,100 90,100;do DCANGULAR 20,30 80,100 40,80 -;do -PARAMETERS Edit ang1 0 -",
            "LINE (20.0000,20.0000) (20.0000,100.0000) | LINE (20.0000,100.0000) (20.0000,30.0000);D Angular e0.Whole e1.Whole dir 2"
        )]
        [InlineData(
            "o7",
            0,
            "line 20,20 20,100;line 20,100 90,100;do DCANGULAR 20,30 80,100 40,80 -;do -PARAMETERS Edit ang1 45 -",
            "LINE (20.0000,20.0000) (20.0000,100.0000) | LINE (20.0000,100.0000) (69.4975,50.5025);D Angular e0.Whole e1.Whole dir 2"
        )]
        [InlineData(
            "o8",
            0,
            "line 20,20 20,100;line 20,100 90,100;do DCANGULAR 20,30 80,100 40,80 -;do -PARAMETERS Edit ang1 180 -",
            "LINE (20.0000,20.0000) (20.0000,100.0000) | LINE (20.0000,100.0000) (20.0000,170.0000);D Angular e0.Whole e1.Whole dir 2"
        )]
        [InlineData(
            "k15",
            0,
            "line 20,20 20,100;line 20,100 90,100;do GCCOINCIDENT 20,90 30,100;do DCANGULAR 20,30 80,100 40,80 -;do -PARAMETERS Edit ang1 0 -",
            "LINE (20.0000,20.0000) (20.0000,100.0000) | LINE (20.0000,100.0000) (20.0000,30.0000);D Angular e0.Whole e1.Whole dir 2;G Coincident e0.End e1.Start"
        )]
        [InlineData(
            "gq1",
            0,
            "plc 0,0 100,0 120,80 0,80;do DCANGULAR 60,0 112,48 90,20 -;do -PARAMETERS Edit ang1 90 -;do -PARAMETERS Edit ang1 60 -",
            "LWPOLYLINE (0.0000,0.0000) (100.0000,0.0000) (58.7689,71.4143) (0.0000,80.0000);D Angular e0.s0.Whole e0.s1.Whole dir -2"
        )]
        [InlineData(
            "gq2",
            0,
            "plc 0,0 100,0 120,80 0,80;do DCANGULAR 112,48 60,0 90,20 -;do -PARAMETERS Edit ang1 90 -;do -PARAMETERS Edit ang1 60 -",
            "LWPOLYLINE (28.1100,69.5113) (100.0000,0.0000) (120.0000,80.0000) (0.0000,80.0000);D Angular e0.s1.Whole e0.s0.Whole dir 2"
        )]
        [InlineData(
            "m16",
            0,
            "plc 0,0 100,0 100,60 0,60;do GCHORIZONTAL 50,0;do DCANGULAR 60,0 100,40 80,20 -;do -PARAMETERS Edit ang1 70 -",
            "LWPOLYLINE (0.0000,0.0000) (100.0000,0.0000) (79.4788,56.3816) (0.0000,60.0000);D Angular e0.s0.Whole e0.s1.Whole dir -2;G Horizontal e0.s0.Whole"
        )]
        public void An_angle_between_joined_lines_keeps_the_sector_it_was_made_in(
            string tag,
            int removed,
            string script,
            string expected
        ) => ConstraintValuesC55AcadTests.Check(tag, removed, script, expected);

        /// <summary>
        /// ROTATE, SCALE, MOVE and STRETCH of one of joined or constrained objects: AutoCAD 2021 leaves the start of what was
        /// rotated where it was put, turns it back where a constraint of its own direction asks, and moves every other line
        /// bodily, its direction kept. A level line 80 long joined to an upright one 50 long, rotated by 40, stays 80 long.
        /// </summary>
        [Theory]
        [InlineData(
            "hrot0",
            0,
            "line 20,20 100,20;line 100,20 100,70;do GCHORIZONTAL 40,20;do GCVERTICAL 100,40;do GCCOINCIDENT 90,20 100,30;do ROTATE #0 - 0,0 40",
            "LINE (2.4651,28.1766) (82.4651,28.1766) | LINE (82.4651,28.1766) (82.4651,78.1766);G Coincident e0.End e1.Start;G Horizontal e0.Whole;G Vertical e1.Whole"
        )]
        [InlineData(
            "hrot1",
            0,
            "line 20,20 100,20;line 100,20 100,70;do GCHORIZONTAL 40,20;do GCVERTICAL 100,40;do GCCOINCIDENT 90,20 100,30;do ROTATE #1 - 0,0 40",
            "LINE (-16.2513,79.5996) (63.7487,79.5996) | LINE (63.7487,79.5996) (63.7487,129.5996);G Coincident e0.End e1.Start;G Horizontal e0.Whole;G Vertical e1.Whole"
        )]
        [InlineData(
            "hsca0",
            0,
            "line 20,20 100,20;line 100,20 100,70;do GCHORIZONTAL 40,20;do GCVERTICAL 100,40;do GCCOINCIDENT 90,20 100,30;do SCALE #0 - 0,0 1.5",
            "LINE (30.0000,30.0000) (150.0000,30.0000) | LINE (150.0000,30.0000) (150.0000,80.0000);G Coincident e0.End e1.Start;G Horizontal e0.Whole;G Vertical e1.Whole"
        )]
        [InlineData(
            "hsca1",
            0,
            "line 20,20 100,20;line 100,20 100,70;do GCHORIZONTAL 40,20;do GCVERTICAL 100,40;do GCCOINCIDENT 90,20 100,30;do SCALE #1 - 0,0 1.5",
            "LINE (70.0000,30.0000) (150.0000,30.0000) | LINE (150.0000,30.0000) (150.0000,105.0000);G Coincident e0.End e1.Start;G Horizontal e0.Whole;G Vertical e1.Whole"
        )]
        [InlineData(
            "hmov0",
            0,
            "line 20,20 100,20;line 100,20 100,70;do GCHORIZONTAL 40,20;do GCVERTICAL 100,40;do GCCOINCIDENT 90,20 100,30;do MOVE #0 - 0,0 10,15",
            "LINE (30.0000,35.0000) (110.0000,35.0000) | LINE (110.0000,35.0000) (110.0000,85.0000);G Coincident e0.End e1.Start;G Horizontal e0.Whole;G Vertical e1.Whole"
        )]
        [InlineData(
            "hmov1",
            0,
            "line 20,20 100,20;line 100,20 100,70;do GCHORIZONTAL 40,20;do GCVERTICAL 100,40;do GCCOINCIDENT 90,20 100,30;do MOVE #1 - 0,0 10,15",
            "LINE (30.0000,35.0000) (110.0000,35.0000) | LINE (110.0000,35.0000) (110.0000,85.0000);G Coincident e0.End e1.Start;G Horizontal e0.Whole;G Vertical e1.Whole"
        )]
        [InlineData(
            "prot0",
            0,
            "line 20,20 100,40;line 100,40 85,100;do GCPERPENDICULAR 40,25 96,56;do GCCOINCIDENT 90,37.5 97,52;do ROTATE #0 - 0,0 40",
            "LINE (2.4651,28.1766) (50.8929,94.9205) | LINE (50.8929,94.9205) (0.8350,131.2414);G Coincident e0.End e1.Start;G Perpendicular e0.Whole e1.Whole"
        )]
        [InlineData(
            "prot1",
            0,
            "line 20,20 100,40;line 100,40 85,100;do GCPERPENDICULAR 40,25 96,56;do GCCOINCIDENT 90,37.5 97,52;do ROTATE #1 - 0,0 40",
            "LINE (2.4651,28.1766) (50.8929,94.9205) | LINE (50.8929,94.9205) (0.8350,131.2414);G Coincident e0.End e1.Start;G Perpendicular e0.Whole e1.Whole"
        )]
        [InlineData(
            "psca0",
            0,
            "line 20,20 100,40;line 100,40 85,100;do GCPERPENDICULAR 40,25 96,56;do GCCOINCIDENT 90,37.5 97,52;do SCALE #0 - 0,0 1.5",
            "LINE (30.0000,30.0000) (150.0000,60.0000) | LINE (150.0000,60.0000) (135.0000,120.0000);G Coincident e0.End e1.Start;G Perpendicular e0.Whole e1.Whole"
        )]
        [InlineData(
            "psca1",
            0,
            "line 20,20 100,40;line 100,40 85,100;do GCPERPENDICULAR 40,25 96,56;do GCCOINCIDENT 90,37.5 97,52;do SCALE #1 - 0,0 1.5",
            "LINE (70.0000,40.0000) (150.0000,60.0000) | LINE (150.0000,60.0000) (127.5000,150.0000);G Coincident e0.End e1.Start;G Perpendicular e0.Whole e1.Whole"
        )]
        [InlineData(
            "pmov0",
            0,
            "line 20,20 100,40;line 100,40 85,100;do GCPERPENDICULAR 40,25 96,56;do GCCOINCIDENT 90,37.5 97,52;do MOVE #0 - 0,0 10,15",
            "LINE (30.0000,35.0000) (110.0000,55.0000) | LINE (110.0000,55.0000) (95.0000,115.0000);G Coincident e0.End e1.Start;G Perpendicular e0.Whole e1.Whole"
        )]
        [InlineData(
            "pmov1",
            0,
            "line 20,20 100,40;line 100,40 85,100;do GCPERPENDICULAR 40,25 96,56;do GCCOINCIDENT 90,37.5 97,52;do MOVE #1 - 0,0 10,15",
            "LINE (30.0000,35.0000) (110.0000,55.0000) | LINE (110.0000,55.0000) (95.0000,115.0000);G Coincident e0.End e1.Start;G Perpendicular e0.Whole e1.Whole"
        )]
        [InlineData(
            "erot0",
            0,
            "line 20,20 100,20;line 100,20 150,70;do GCCOINCIDENT 90,20 110,30;do GCEQUAL 40,20 130,50;do ROTATE #0 - 0,0 40",
            "LINE (2.4651,28.1766) (63.7487,79.5996) | LINE (63.7487,79.5996) (120.3172,136.1682);G Coincident e0.End e1.Start;G EqualLength e0.Whole e1.Whole"
        )]
        [InlineData(
            "erot1",
            0,
            "line 20,20 100,20;line 100,20 150,70;do GCCOINCIDENT 90,20 110,30;do GCEQUAL 40,20 130,50;do ROTATE #1 - 0,0 40",
            "LINE (-16.2513,79.5996) (63.7487,79.5996) | LINE (63.7487,79.5996) (70.7212,159.2952);G Coincident e0.End e1.Start;G EqualLength e0.Whole e1.Whole"
        )]
        [InlineData(
            "esca0",
            0,
            "line 20,20 100,20;line 100,20 150,70;do GCCOINCIDENT 90,20 110,30;do GCEQUAL 40,20 130,50;do SCALE #0 - 0,0 1.5",
            "LINE (30.0000,30.0000) (150.0000,30.0000) | LINE (150.0000,30.0000) (234.8528,114.8528);G Coincident e0.End e1.Start;G EqualLength e0.Whole e1.Whole"
        )]
        [InlineData(
            "esca1",
            0,
            "line 20,20 100,20;line 100,20 150,70;do GCCOINCIDENT 90,20 110,30;do GCEQUAL 40,20 130,50;do SCALE #1 - 0,0 1.5",
            "LINE (30.0000,30.0000) (150.0000,30.0000) | LINE (150.0000,30.0000) (234.8528,114.8528);G Coincident e0.End e1.Start;G EqualLength e0.Whole e1.Whole"
        )]
        [InlineData(
            "emov0",
            0,
            "line 20,20 100,20;line 100,20 150,70;do GCCOINCIDENT 90,20 110,30;do GCEQUAL 40,20 130,50;do MOVE #0 - 0,0 10,15",
            "LINE (30.0000,35.0000) (110.0000,35.0000) | LINE (110.0000,35.0000) (166.5685,91.5685);G Coincident e0.End e1.Start;G EqualLength e0.Whole e1.Whole"
        )]
        [InlineData(
            "emov1",
            0,
            "line 20,20 100,20;line 100,20 150,70;do GCCOINCIDENT 90,20 110,30;do GCEQUAL 40,20 130,50;do MOVE #1 - 0,0 10,15",
            "LINE (30.0000,35.0000) (110.0000,35.0000) | LINE (110.0000,35.0000) (166.5685,91.5685);G Coincident e0.End e1.Start;G EqualLength e0.Whole e1.Whole"
        )]
        [InlineData(
            "trot0",
            0,
            "circle 60,60 30;line 0,30 140,30;do GCTANGENT 90,60 20,30;do ROTATE #0 - 0,0 40",
            "CIRCLE (7.3954,84.5299) r30.0000 | LINE (0.0000,54.5299) (140.0000,54.5299);G Tangent e0.Whole e1.Whole"
        )]
        [InlineData(
            "trot1",
            0,
            "circle 60,60 30;line 0,30 140,30;do GCTANGENT 90,60 20,30;do ROTATE #1 - 0,0 40",
            "CIRCLE (64.7537,54.3348) r30.0000 | LINE (-19.2836,22.9813) (87.9626,112.9716);G Tangent e0.Whole e1.Whole"
        )]
        [InlineData(
            "tsca0",
            0,
            "circle 60,60 30;line 0,30 140,30;do GCTANGENT 90,60 20,30;do SCALE #0 - 0,0 1.5",
            "CIRCLE (90.0000,90.0000) r45.0000 | LINE (0.0000,45.0000) (140.0000,45.0000);G Tangent e0.Whole e1.Whole"
        )]
        [InlineData(
            "tsca1",
            0,
            "circle 60,60 30;line 0,30 140,30;do GCTANGENT 90,60 20,30;do SCALE #1 - 0,0 1.5",
            "CIRCLE (60.0000,75.0000) r30.0000 | LINE (0.0000,45.0000) (210.0000,45.0000);G Tangent e0.Whole e1.Whole"
        )]
        [InlineData(
            "tmov0",
            0,
            "circle 60,60 30;line 0,30 140,30;do GCTANGENT 90,60 20,30;do MOVE #0 - 0,0 10,15",
            "CIRCLE (70.0000,75.0000) r30.0000 | LINE (0.0000,45.0000) (140.0000,45.0000);G Tangent e0.Whole e1.Whole"
        )]
        [InlineData(
            "tmov1",
            0,
            "circle 60,60 30;line 0,30 140,30;do GCTANGENT 90,60 20,30;do MOVE #1 - 0,0 10,15",
            "CIRCLE (60.0000,75.0000) r30.0000 | LINE (10.0000,45.0000) (150.0000,45.0000);G Tangent e0.Whole e1.Whole"
        )]
        [InlineData(
            "qrot0",
            0,
            "line 20,20 100,20;line 30,60 110,60;do GCPARALLEL 40,20 50,60;do ROTATE #0 - 0,0 40",
            "LINE (2.4651,28.1766) (63.7487,79.5996) | LINE (30.0000,60.0000) (91.2836,111.4230);G Parallel e0.Whole e1.Whole"
        )]
        [InlineData(
            "qrot1",
            0,
            "line 20,20 100,20;line 30,60 110,60;do GCPARALLEL 40,20 50,60;do ROTATE #1 - 0,0 40",
            "LINE (20.0000,20.0000) (81.2836,71.4230) | LINE (-15.5859,65.2463) (45.6976,116.6693);G Parallel e0.Whole e1.Whole"
        )]
        [InlineData(
            "qsca0",
            0,
            "line 20,20 100,20;line 30,60 110,60;do GCPARALLEL 40,20 50,60;do SCALE #0 - 0,0 1.5",
            "LINE (30.0000,30.0000) (150.0000,30.0000) | LINE (30.0000,60.0000) (110.0000,60.0000);G Parallel e0.Whole e1.Whole"
        )]
        [InlineData(
            "qsca1",
            0,
            "line 20,20 100,20;line 30,60 110,60;do GCPARALLEL 40,20 50,60;do SCALE #1 - 0,0 1.5",
            "LINE (20.0000,20.0000) (100.0000,20.0000) | LINE (45.0000,90.0000) (165.0000,90.0000);G Parallel e0.Whole e1.Whole"
        )]
        [InlineData(
            "qmov0",
            0,
            "line 20,20 100,20;line 30,60 110,60;do GCPARALLEL 40,20 50,60;do MOVE #0 - 0,0 10,15",
            "LINE (30.0000,35.0000) (110.0000,35.0000) | LINE (30.0000,60.0000) (110.0000,60.0000);G Parallel e0.Whole e1.Whole"
        )]
        [InlineData(
            "qmov1",
            0,
            "line 20,20 100,20;line 30,60 110,60;do GCPARALLEL 40,20 50,60;do MOVE #1 - 0,0 10,15",
            "LINE (20.0000,20.0000) (100.0000,20.0000) | LINE (40.0000,75.0000) (120.0000,75.0000);G Parallel e0.Whole e1.Whole"
        )]
        [InlineData(
            "urot0",
            0,
            "line 20,20 100,20;line 100,20 100,80;do GCCOINCIDENT 90,20 100,30;do ROTATE #0 - 0,0 40",
            "LINE (2.4651,28.1766) (63.7487,79.5996) | LINE (63.7487,79.5996) (63.7487,139.5996);G Coincident e0.End e1.Start"
        )]
        [InlineData(
            "urot1",
            0,
            "line 20,20 100,20;line 100,20 100,80;do GCCOINCIDENT 90,20 100,30;do ROTATE #1 - 0,0 40",
            "LINE (-16.2513,79.5996) (63.7487,79.5996) | LINE (63.7487,79.5996) (25.1814,125.5623);G Coincident e0.End e1.Start"
        )]
        [InlineData(
            "usca0",
            0,
            "line 20,20 100,20;line 100,20 100,80;do GCCOINCIDENT 90,20 100,30;do SCALE #0 - 0,0 1.5",
            "LINE (30.0000,30.0000) (150.0000,30.0000) | LINE (150.0000,30.0000) (150.0000,90.0000);G Coincident e0.End e1.Start"
        )]
        [InlineData(
            "usca1",
            0,
            "line 20,20 100,20;line 100,20 100,80;do GCCOINCIDENT 90,20 100,30;do SCALE #1 - 0,0 1.5",
            "LINE (70.0000,30.0000) (150.0000,30.0000) | LINE (150.0000,30.0000) (150.0000,120.0000);G Coincident e0.End e1.Start"
        )]
        [InlineData(
            "umov0",
            0,
            "line 20,20 100,20;line 100,20 100,80;do GCCOINCIDENT 90,20 100,30;do MOVE #0 - 0,0 10,15",
            "LINE (30.0000,35.0000) (110.0000,35.0000) | LINE (110.0000,35.0000) (110.0000,95.0000);G Coincident e0.End e1.Start"
        )]
        [InlineData(
            "umov1",
            0,
            "line 20,20 100,20;line 100,20 100,80;do GCCOINCIDENT 90,20 100,30;do MOVE #1 - 0,0 10,15",
            "LINE (30.0000,35.0000) (110.0000,35.0000) | LINE (110.0000,35.0000) (110.0000,95.0000);G Coincident e0.End e1.Start"
        )]
        [InlineData(
            "hst0",
            0,
            "line 20,20 100,20;line 100,20 100,70;do GCHORIZONTAL 40,20;do GCVERTICAL 100,40;do GCCOINCIDENT 90,20 100,30;do STRETCH C 10,10 90,30 - 0,0 10,15",
            "LINE (30.0000,35.0000) (101.5891,35.0000) | LINE (101.5891,35.0000) (101.5891,85.0000);G Coincident e0.End e1.Start;G Horizontal e0.Whole;G Vertical e1.Whole"
        )]
        [InlineData(
            "hst1",
            0,
            "line 20,20 100,20;line 100,20 100,70;do GCHORIZONTAL 40,20;do GCVERTICAL 100,40;do GCCOINCIDENT 90,20 100,30;do STRETCH C 95,40 105,80 - 0,0 10,15",
            "LINE (30.0000,19.2353) (110.0000,19.2353) | LINE (110.0000,19.2353) (110.0000,85.0000);G Coincident e0.End e1.Start;G Horizontal e0.Whole;G Vertical e1.Whole"
        )]
        [InlineData(
            "hstk",
            0,
            "line 20,20 100,20;line 100,20 100,70;do GCHORIZONTAL 40,20;do GCVERTICAL 100,40;do GCCOINCIDENT 90,20 100,30;do STRETCH C 90,10 110,30 - 0,0 10,15",
            "LINE (18.7586,35.0000) (110.0000,35.0000) | LINE (110.0000,35.0000) (110.0000,71.4005);G Coincident e0.End e1.Start;G Horizontal e0.Whole;G Vertical e1.Whole"
        )]
        [InlineData(
            "hstf",
            0,
            "line 20,20 100,20;line 100,20 100,70;do GCHORIZONTAL 40,20;do GCVERTICAL 100,40;do GCCOINCIDENT 90,20 100,30;do STRETCH C 10,10 30,30 - 0,0 10,15",
            "LINE (30.0000,35.0000) (101.5891,35.0000) | LINE (101.5891,35.0000) (101.5891,85.0000);G Coincident e0.End e1.Start;G Horizontal e0.Whole;G Vertical e1.Whole"
        )]
        [InlineData(
            "hstg",
            0,
            "line 20,20 100,20;line 100,20 100,70;do GCHORIZONTAL 40,20;do GCVERTICAL 100,40;do GCCOINCIDENT 90,20 100,30;do STRETCH C 90,60 110,80 - 0,0 10,15",
            "LINE (30.0000,19.2353) (110.0000,19.2353) | LINE (110.0000,19.2353) (110.0000,85.0000);G Coincident e0.End e1.Start;G Horizontal e0.Whole;G Vertical e1.Whole"
        )]
        [InlineData(
            "pstf",
            0,
            "line 20,20 100,40;line 100,40 85,100;do GCPERPENDICULAR 40,25 96,56;do GCCOINCIDENT 90,37.5 97,52;do STRETCH C 10,10 30,30 - 0,0 10,15",
            "LINE (30.0000,35.0000) (100.0000,40.0000) | LINE (100.0000,40.0000) (95.5936,101.6894);G Coincident e0.End e1.Start;G Perpendicular e0.Whole e1.Whole"
        )]
        [InlineData(
            "pstg",
            0,
            "line 20,20 100,40;line 100,40 85,100;do GCPERPENDICULAR 40,25 96,56;do GCCOINCIDENT 90,37.5 97,52;do STRETCH C 75,90 95,110 - 0,0 10,15",
            "LINE (17.7205,34.5147) (100.0000,40.0000) | LINE (100.0000,40.0000) (95.0000,115.0000);G Coincident e0.End e1.Start;G Perpendicular e0.Whole e1.Whole"
        )]
        [InlineData(
            "estf",
            0,
            "line 20,20 100,20;line 100,20 150,70;do GCCOINCIDENT 90,20 110,30;do GCEQUAL 40,20 130,50;do STRETCH C 10,10 30,30 - 0,0 10,15",
            "LINE (30.0000,35.0000) (100.0000,20.0000) | LINE (100.0000,20.0000) (150.6211,70.6211);G Coincident e0.End e1.Start;G EqualLength e0.Whole e1.Whole"
        )]
        [InlineData(
            "estg",
            0,
            "line 20,20 100,20;line 100,20 150,70;do GCCOINCIDENT 90,20 110,30;do GCEQUAL 40,20 130,50;do STRETCH C 140,60 160,80 - 0,0 10,15",
            "LINE (2.2584,20.0000) (100.0000,20.0000) | LINE (100.0000,20.0000) (166.5685,91.5685);G Coincident e0.End e1.Start;G EqualLength e0.Whole e1.Whole"
        )]
        [InlineData(
            "tstg",
            0,
            "circle 60,60 30;line 0,30 140,30;do GCTANGENT 90,60 20,30;do STRETCH C 130,20 150,40 - 0,0 10,15",
            "CIRCLE (59.3911,66.0887) r30.0000 | LINE (0.0000,30.0000) (150.0000,45.0000);G Tangent e0.Whole e1.Whole"
        )]
        [InlineData(
            "qstg",
            0,
            "line 20,20 100,20;line 30,60 110,60;do GCPARALLEL 40,20 50,60;do STRETCH C 90,10 120,30 - 0,0 10,15",
            "LINE (20.0000,20.0000) (110.0000,35.0000) | LINE (30.0000,60.0000) (108.9115,73.1519);G Parallel e0.Whole e1.Whole"
        )]
        [InlineData(
            "arot0",
            0,
            "line 20,20 100,20;line 100,20 100,70;line 100,70 170,70;do GCHORIZONTAL 40,20;do GCVERTICAL 100,40;do GCHORIZONTAL 130,70;do GCCOINCIDENT 90,20 100,30;do GCCOINCIDENT 100,60 110,70;do ROTATE #0 - 0,0 40",
            "LINE (2.4651,28.1766) (82.4651,28.1766) | LINE (82.4651,28.1766) (82.4651,78.1766) | LINE (82.4651,78.1766) (152.4651,78.1766);G Coincident e0.End e1.Start;G Coincident e1.End e2.Start;G Horizontal e0.Whole;G Horizontal e2.Whole;G Vertical e1.Whole"
        )]
        [InlineData(
            "arot1",
            0,
            "line 20,20 100,20;line 100,20 100,70;line 100,70 170,70;do GCHORIZONTAL 40,20;do GCVERTICAL 100,40;do GCHORIZONTAL 130,70;do GCCOINCIDENT 90,20 100,30;do GCCOINCIDENT 100,60 110,70;do ROTATE #1 - 0,0 40",
            "LINE (-16.2513,79.5996) (63.7487,79.5996) | LINE (63.7487,79.5996) (63.7487,129.5996) | LINE (63.7487,129.5996) (133.7487,129.5996);G Coincident e0.End e1.Start;G Coincident e1.End e2.Start;G Horizontal e0.Whole;G Horizontal e2.Whole;G Vertical e1.Whole"
        )]
        [InlineData(
            "arot02",
            0,
            "line 20,20 100,20;line 100,20 100,70;line 100,70 170,70;do GCHORIZONTAL 40,20;do GCVERTICAL 100,40;do GCHORIZONTAL 130,70;do GCCOINCIDENT 90,20 100,30;do GCCOINCIDENT 100,60 110,70;do ROTATE #0,2 - 0,0 40",
            "LINE (2.4651,28.1766) (31.6093,28.1766) | LINE (31.6093,28.1766) (31.6093,117.9019) | LINE (31.6093,117.9019) (101.6093,117.9019);G Coincident e0.End e1.Start;G Coincident e1.End e2.Start;G Horizontal e0.Whole;G Horizontal e2.Whole;G Vertical e1.Whole"
        )]
        [InlineData(
            "asca0",
            0,
            "line 20,20 100,20;line 100,20 100,70;line 100,70 170,70;do GCHORIZONTAL 40,20;do GCVERTICAL 100,40;do GCHORIZONTAL 130,70;do GCCOINCIDENT 90,20 100,30;do GCCOINCIDENT 100,60 110,70;do SCALE #0 - 0,0 1.5",
            "LINE (30.0000,30.0000) (150.0000,30.0000) | LINE (150.0000,30.0000) (150.0000,80.0000) | LINE (150.0000,80.0000) (220.0000,80.0000);G Coincident e0.End e1.Start;G Coincident e1.End e2.Start;G Horizontal e0.Whole;G Horizontal e2.Whole;G Vertical e1.Whole"
        )]
        [InlineData(
            "asca1",
            0,
            "line 20,20 100,20;line 100,20 100,70;line 100,70 170,70;do GCHORIZONTAL 40,20;do GCVERTICAL 100,40;do GCHORIZONTAL 130,70;do GCCOINCIDENT 90,20 100,30;do GCCOINCIDENT 100,60 110,70;do SCALE #1 - 0,0 1.5",
            "LINE (70.0000,30.0000) (150.0000,30.0000) | LINE (150.0000,30.0000) (150.0000,105.0000) | LINE (150.0000,105.0000) (220.0000,105.0000);G Coincident e0.End e1.Start;G Coincident e1.End e2.Start;G Horizontal e0.Whole;G Horizontal e2.Whole;G Vertical e1.Whole"
        )]
        [InlineData(
            "asca01",
            0,
            "line 20,20 100,20;line 100,20 100,70;line 100,70 170,70;do GCHORIZONTAL 40,20;do GCVERTICAL 100,40;do GCHORIZONTAL 130,70;do GCCOINCIDENT 90,20 100,30;do GCCOINCIDENT 100,60 110,70;do SCALE #0,1 - 0,0 1.5",
            "LINE (30.0000,30.0000) (150.0000,30.0000) | LINE (150.0000,30.0000) (150.0000,105.0000) | LINE (150.0000,105.0000) (220.0000,105.0000);G Coincident e0.End e1.Start;G Coincident e1.End e2.Start;G Horizontal e0.Whole;G Horizontal e2.Whole;G Vertical e1.Whole"
        )]
        [InlineData(
            "asca02",
            0,
            "line 20,20 100,20;line 100,20 100,70;line 100,70 170,70;do GCHORIZONTAL 40,20;do GCVERTICAL 100,40;do GCHORIZONTAL 130,70;do GCCOINCIDENT 90,20 100,30;do GCCOINCIDENT 100,60 110,70;do SCALE #0,2 - 0,0 1.5",
            "LINE (30.0000,30.0000) (150.0000,30.0000) | LINE (150.0000,30.0000) (150.0000,105.0000) | LINE (150.0000,105.0000) (255.0000,105.0000);G Coincident e0.End e1.Start;G Coincident e1.End e2.Start;G Horizontal e0.Whole;G Horizontal e2.Whole;G Vertical e1.Whole"
        )]
        [InlineData(
            "amov0",
            0,
            "line 20,20 100,20;line 100,20 100,70;line 100,70 170,70;do GCHORIZONTAL 40,20;do GCVERTICAL 100,40;do GCHORIZONTAL 130,70;do GCCOINCIDENT 90,20 100,30;do GCCOINCIDENT 100,60 110,70;do MOVE #0 - 0,0 10,15",
            "LINE (30.0000,35.0000) (110.0000,35.0000) | LINE (110.0000,35.0000) (110.0000,85.0000) | LINE (110.0000,85.0000) (180.0000,85.0000);G Coincident e0.End e1.Start;G Coincident e1.End e2.Start;G Horizontal e0.Whole;G Horizontal e2.Whole;G Vertical e1.Whole"
        )]
        [InlineData(
            "amov01",
            0,
            "line 20,20 100,20;line 100,20 100,70;line 100,70 170,70;do GCHORIZONTAL 40,20;do GCVERTICAL 100,40;do GCHORIZONTAL 130,70;do GCCOINCIDENT 90,20 100,30;do GCCOINCIDENT 100,60 110,70;do MOVE #0,1 - 0,0 10,15",
            "LINE (30.0000,35.0000) (110.0000,35.0000) | LINE (110.0000,35.0000) (110.0000,85.0000) | LINE (110.0000,85.0000) (180.0000,85.0000);G Coincident e0.End e1.Start;G Coincident e1.End e2.Start;G Horizontal e0.Whole;G Horizontal e2.Whole;G Vertical e1.Whole"
        )]
        [InlineData(
            "brot0",
            0,
            "line 20,20 90,30;line 90,30 110,80;line 110,80 180,90;do GCCOINCIDENT 80,28.5 94,40;do GCCOINCIDENT 106,70 120,81.4;do GCPARALLEL 40,22.9 140,84.3;do ROTATE #0 - 0,0 40",
            "LINE (2.4651,28.1766) (49.6604,80.8322) | LINE (49.6604,80.8322) (69.6604,130.8322) | LINE (69.6604,130.8322) (116.8556,183.4878);G Coincident e0.End e1.Start;G Coincident e1.End e2.Start;G Parallel e0.Whole e2.Whole"
        )]
        [InlineData(
            "brot1",
            0,
            "line 20,20 90,30;line 90,30 110,80;line 110,80 180,90;do GCCOINCIDENT 80,28.5 94,40;do GCCOINCIDENT 106,70 120,81.4;do GCPARALLEL 40,22.9 140,84.3;do ROTATE #1 - 0,0 40",
            "LINE (-20.3396,70.8322) (49.6604,80.8322) | LINE (49.6604,80.8322) (32.8419,131.9902) | LINE (32.8419,131.9902) (102.8419,141.9902);G Coincident e0.End e1.Start;G Coincident e1.End e2.Start;G Parallel e0.Whole e2.Whole"
        )]
        [InlineData(
            "brot01",
            0,
            "line 20,20 90,30;line 90,30 110,80;line 110,80 180,90;do GCCOINCIDENT 80,28.5 94,40;do GCCOINCIDENT 106,70 120,81.4;do GCPARALLEL 40,22.9 140,84.3;do ROTATE #0,1 - 0,0 40",
            "LINE (2.4651,28.1766) (49.6604,80.8322) | LINE (49.6604,80.8322) (32.8419,131.9902) | LINE (32.8419,131.9902) (80.0371,184.6458);G Coincident e0.End e1.Start;G Coincident e1.End e2.Start;G Parallel e0.Whole e2.Whole"
        )]
        [InlineData(
            "brot02",
            0,
            "line 20,20 90,30;line 90,30 110,80;line 110,80 180,90;do GCCOINCIDENT 80,28.5 94,40;do GCCOINCIDENT 106,70 120,81.4;do GCPARALLEL 40,22.9 140,84.3;do ROTATE #0,2 - 0,0 40",
            "LINE (2.4651,28.1766) (49.6604,80.8322) | LINE (49.6604,80.8322) (32.8419,131.9902) | LINE (32.8419,131.9902) (80.0371,184.6458);G Coincident e0.End e1.Start;G Coincident e1.End e2.Start;G Parallel e0.Whole e2.Whole"
        )]
        [InlineData(
            "bsca0",
            0,
            "line 20,20 90,30;line 90,30 110,80;line 110,80 180,90;do GCCOINCIDENT 80,28.5 94,40;do GCCOINCIDENT 106,70 120,81.4;do GCPARALLEL 40,22.9 140,84.3;do SCALE #0 - 0,0 1.5",
            "LINE (30.0000,30.0000) (135.0000,45.0000) | LINE (135.0000,45.0000) (155.0000,95.0000) | LINE (155.0000,95.0000) (225.0000,105.0000);G Coincident e0.End e1.Start;G Coincident e1.End e2.Start;G Parallel e0.Whole e2.Whole"
        )]
        [InlineData(
            "bsca1",
            0,
            "line 20,20 90,30;line 90,30 110,80;line 110,80 180,90;do GCCOINCIDENT 80,28.5 94,40;do GCCOINCIDENT 106,70 120,81.4;do GCPARALLEL 40,22.9 140,84.3;do SCALE #1 - 0,0 1.5",
            "LINE (65.0000,35.0000) (135.0000,45.0000) | LINE (135.0000,45.0000) (165.0000,120.0000) | LINE (165.0000,120.0000) (235.0000,130.0000);G Coincident e0.End e1.Start;G Coincident e1.End e2.Start;G Parallel e0.Whole e2.Whole"
        )]
        [InlineData(
            "bsca01",
            0,
            "line 20,20 90,30;line 90,30 110,80;line 110,80 180,90;do GCCOINCIDENT 80,28.5 94,40;do GCCOINCIDENT 106,70 120,81.4;do GCPARALLEL 40,22.9 140,84.3;do SCALE #0,1 - 0,0 1.5",
            "LINE (30.0000,30.0000) (135.0000,45.0000) | LINE (135.0000,45.0000) (165.0000,120.0000) | LINE (165.0000,120.0000) (235.0000,130.0000);G Coincident e0.End e1.Start;G Coincident e1.End e2.Start;G Parallel e0.Whole e2.Whole"
        )]
        [InlineData(
            "bsca02",
            0,
            "line 20,20 90,30;line 90,30 110,80;line 110,80 180,90;do GCCOINCIDENT 80,28.5 94,40;do GCCOINCIDENT 106,70 120,81.4;do GCPARALLEL 40,22.9 140,84.3;do SCALE #0,2 - 0,0 1.5",
            "LINE (30.0000,30.0000) (135.0000,45.0000) | LINE (135.0000,45.0000) (165.0000,120.0000) | LINE (165.0000,120.0000) (270.0000,135.0000);G Coincident e0.End e1.Start;G Coincident e1.End e2.Start;G Parallel e0.Whole e2.Whole"
        )]
        [InlineData(
            "bmov0",
            0,
            "line 20,20 90,30;line 90,30 110,80;line 110,80 180,90;do GCCOINCIDENT 80,28.5 94,40;do GCCOINCIDENT 106,70 120,81.4;do GCPARALLEL 40,22.9 140,84.3;do MOVE #0 - 0,0 10,15",
            "LINE (30.0000,35.0000) (100.0000,45.0000) | LINE (100.0000,45.0000) (120.0000,95.0000) | LINE (120.0000,95.0000) (190.0000,105.0000);G Coincident e0.End e1.Start;G Coincident e1.End e2.Start;G Parallel e0.Whole e2.Whole"
        )]
        [InlineData(
            "bmov01",
            0,
            "line 20,20 90,30;line 90,30 110,80;line 110,80 180,90;do GCCOINCIDENT 80,28.5 94,40;do GCCOINCIDENT 106,70 120,81.4;do GCPARALLEL 40,22.9 140,84.3;do MOVE #0,1 - 0,0 10,15",
            "LINE (30.0000,35.0000) (100.0000,45.0000) | LINE (100.0000,45.0000) (120.0000,95.0000) | LINE (120.0000,95.0000) (190.0000,105.0000);G Coincident e0.End e1.Start;G Coincident e1.End e2.Start;G Parallel e0.Whole e2.Whole"
        )]
        [InlineData(
            "crot0",
            0,
            "line 20,20 90,20;line 90,20 90,90;line 90,90 160,90;do GCCOINCIDENT 80,20 90,30;do GCCOINCIDENT 90,80 100,90;do GCEQUAL 40,20 90,50;do GCEQUAL 90,50 130,90;do ROTATE #0 - 0,0 40",
            "LINE (2.4651,28.1766) (56.0882,73.1718) | LINE (56.0882,73.1718) (56.0882,143.1718) | LINE (56.0882,143.1718) (126.0882,143.1718);G Coincident e0.End e1.Start;G Coincident e1.End e2.Start;G EqualLength e0.Whole e1.Whole;G EqualLength e1.Whole e2.Whole"
        )]
        [InlineData(
            "crot1",
            0,
            "line 20,20 90,20;line 90,20 90,90;line 90,90 160,90;do GCCOINCIDENT 80,20 90,30;do GCCOINCIDENT 90,80 100,90;do GCEQUAL 40,20 90,50;do GCEQUAL 90,50 130,90;do ROTATE #1 - 0,0 40",
            "LINE (-13.9118,73.1718) (56.0882,73.1718) | LINE (56.0882,73.1718) (11.0931,126.7949) | LINE (11.0931,126.7949) (81.0931,126.7949);G Coincident e0.End e1.Start;G Coincident e1.End e2.Start;G EqualLength e0.Whole e1.Whole;G EqualLength e1.Whole e2.Whole"
        )]
        [InlineData(
            "crot01",
            0,
            "line 20,20 90,20;line 90,20 90,90;line 90,90 160,90;do GCCOINCIDENT 80,20 90,30;do GCCOINCIDENT 90,80 100,90;do GCEQUAL 40,20 90,50;do GCEQUAL 90,50 130,90;do ROTATE #0,1 - 0,0 40",
            "LINE (2.4651,28.1766) (56.0882,73.1718) | LINE (56.0882,73.1718) (11.0931,126.7949) | LINE (11.0931,126.7949) (81.0931,126.7949);G Coincident e0.End e1.Start;G Coincident e1.End e2.Start;G EqualLength e0.Whole e1.Whole;G EqualLength e1.Whole e2.Whole"
        )]
        [InlineData(
            "crot02",
            0,
            "line 20,20 90,20;line 90,20 90,90;line 90,90 160,90;do GCCOINCIDENT 80,20 90,30;do GCCOINCIDENT 90,80 100,90;do GCEQUAL 40,20 90,50;do GCEQUAL 90,50 130,90;do ROTATE #0,2 - 0,0 40",
            "LINE (2.4651,28.1766) (56.0882,73.1718) | LINE (56.0882,73.1718) (11.0931,126.7949) | LINE (11.0931,126.7949) (64.7162,171.7900);G Coincident e0.End e1.Start;G Coincident e1.End e2.Start;G EqualLength e0.Whole e1.Whole;G EqualLength e1.Whole e2.Whole"
        )]
        [InlineData(
            "csca0",
            0,
            "line 20,20 90,20;line 90,20 90,90;line 90,90 160,90;do GCCOINCIDENT 80,20 90,30;do GCCOINCIDENT 90,80 100,90;do GCEQUAL 40,20 90,50;do GCEQUAL 90,50 130,90;do SCALE #0 - 0,0 1.5",
            "LINE (30.0000,30.0000) (135.0000,30.0000) | LINE (135.0000,30.0000) (135.0000,135.0000) | LINE (135.0000,135.0000) (240.0000,135.0000);G Coincident e0.End e1.Start;G Coincident e1.End e2.Start;G EqualLength e0.Whole e1.Whole;G EqualLength e1.Whole e2.Whole"
        )]
        [InlineData(
            "csca1",
            0,
            "line 20,20 90,20;line 90,20 90,90;line 90,90 160,90;do GCCOINCIDENT 80,20 90,30;do GCCOINCIDENT 90,80 100,90;do GCEQUAL 40,20 90,50;do GCEQUAL 90,50 130,90;do SCALE #1 - 0,0 1.5",
            "LINE (30.0000,30.0000) (135.0000,30.0000) | LINE (135.0000,30.0000) (135.0000,135.0000) | LINE (135.0000,135.0000) (240.0000,135.0000);G Coincident e0.End e1.Start;G Coincident e1.End e2.Start;G EqualLength e0.Whole e1.Whole;G EqualLength e1.Whole e2.Whole"
        )]
        [InlineData(
            "csca01",
            0,
            "line 20,20 90,20;line 90,20 90,90;line 90,90 160,90;do GCCOINCIDENT 80,20 90,30;do GCCOINCIDENT 90,80 100,90;do GCEQUAL 40,20 90,50;do GCEQUAL 90,50 130,90;do SCALE #0,1 - 0,0 1.5",
            "LINE (30.0000,30.0000) (135.0000,30.0000) | LINE (135.0000,30.0000) (135.0000,135.0000) | LINE (135.0000,135.0000) (240.0000,135.0000);G Coincident e0.End e1.Start;G Coincident e1.End e2.Start;G EqualLength e0.Whole e1.Whole;G EqualLength e1.Whole e2.Whole"
        )]
        [InlineData(
            "csca02",
            0,
            "line 20,20 90,20;line 90,20 90,90;line 90,90 160,90;do GCCOINCIDENT 80,20 90,30;do GCCOINCIDENT 90,80 100,90;do GCEQUAL 40,20 90,50;do GCEQUAL 90,50 130,90;do SCALE #0,2 - 0,0 1.5",
            "LINE (30.0000,30.0000) (135.0000,30.0000) | LINE (135.0000,30.0000) (135.0000,135.0000) | LINE (135.0000,135.0000) (240.0000,135.0000);G Coincident e0.End e1.Start;G Coincident e1.End e2.Start;G EqualLength e0.Whole e1.Whole;G EqualLength e1.Whole e2.Whole"
        )]
        [InlineData(
            "cmov0",
            0,
            "line 20,20 90,20;line 90,20 90,90;line 90,90 160,90;do GCCOINCIDENT 80,20 90,30;do GCCOINCIDENT 90,80 100,90;do GCEQUAL 40,20 90,50;do GCEQUAL 90,50 130,90;do MOVE #0 - 0,0 10,15",
            "LINE (30.0000,35.0000) (100.0000,35.0000) | LINE (100.0000,35.0000) (100.0000,105.0000) | LINE (100.0000,105.0000) (170.0000,105.0000);G Coincident e0.End e1.Start;G Coincident e1.End e2.Start;G EqualLength e0.Whole e1.Whole;G EqualLength e1.Whole e2.Whole"
        )]
        [InlineData(
            "cmov01",
            0,
            "line 20,20 90,20;line 90,20 90,90;line 90,90 160,90;do GCCOINCIDENT 80,20 90,30;do GCCOINCIDENT 90,80 100,90;do GCEQUAL 40,20 90,50;do GCEQUAL 90,50 130,90;do MOVE #0,1 - 0,0 10,15",
            "LINE (30.0000,35.0000) (100.0000,35.0000) | LINE (100.0000,35.0000) (100.0000,105.0000) | LINE (100.0000,105.0000) (170.0000,105.0000);G Coincident e0.End e1.Start;G Coincident e1.End e2.Start;G EqualLength e0.Whole e1.Whole;G EqualLength e1.Whole e2.Whole"
        )]
        public void One_of_tied_objects_edited_keeps_the_others_as_they_ran(
            string tag,
            int removed,
            string script,
            string expected
        ) => ConstraintValuesC55AcadTests.Check(tag, removed, script, expected);

        /// <summary>
        /// GCPARALLEL of two segments of one polyline turns the second about its start, its length kept, the first standing;
        /// where the second runs into the first, its start slides to the line through the shared vertex. A circle tangent to a
        /// line that ROTATE takes across its centre stays on the side of the line where it is.
        /// </summary>
        [Theory]
        [InlineData(
            "g1",
            0,
            "plc 10,20 110,35 90,100 -5,70;do GCPARALLEL 60,27.5 2.5,45",
            "LWPOLYLINE (10.0000,20.0000) (110.0000,35.0000) (90.0000,100.0000) (2.6650,18.8998);G Parallel e0.s0.Whole e0.s3.Whole"
        )]
        [InlineData(
            "g2",
            0,
            "plc 10,20 110,35 90,100 -5,70;do GCPARALLEL 2.5,45 100,67.5",
            "LWPOLYLINE (10.0000,20.0000) (110.0000,35.0000) (90.4582,100.1392) (-5.0000,70.0000);G Parallel e0.s3.Whole e0.s1.Whole"
        )]
        [InlineData(
            "g3",
            0,
            "plc 10,20 110,35 90,100 -5,70;do GCPARALLEL 100,67.5 2.5,45",
            "LWPOLYLINE (10.3517,20.1069) (110.0000,35.0000) (90.0000,100.0000) (-5.0000,70.0000);G Parallel e0.s1.Whole e0.s3.Whole"
        )]
        [InlineData(
            "g4",
            0,
            "plc 10,20 110,35 90,100 -5,70;do GCPARALLEL 42.5,85 60,27.5",
            "LWPOLYLINE (10.0000,20.0000) (106.4251,50.4500) (90.0000,100.0000) (-5.0000,70.0000);G Parallel e0.s2.Whole e0.s0.Whole"
        )]
        [InlineData(
            "g5",
            0,
            "plc 0,0 90,10 30,70;do GCPARALLEL 45,5 15,35",
            "LWPOLYLINE (0.0000,0.0000) (90.0000,10.0000) (37.3171,4.1463);G Parallel e0.s0.Whole e0.s2.Whole"
        )]
        [InlineData(
            "g6",
            0,
            "plc 0,0 90,10 30,70;do GCPARALLEL 15,35 45,5",
            "LWPOLYLINE (0.0000,0.0000) (35.6709,83.2321) (30.0000,70.0000);G Parallel e0.s2.Whole e0.s0.Whole"
        )]
        [InlineData(
            "g7",
            0,
            "plc 10,20 110,35 90,100 -5,70;do GCPARALLEL 2.5,45 60,27.5",
            "LWPOLYLINE (10.0000,20.0000) (39.0563,-76.8542) (90.0000,100.0000) (-5.0000,70.0000);G Parallel e0.s3.Whole e0.s0.Whole"
        )]
        [InlineData(
            "g8",
            0,
            "plc 0,0 90,10 30,70;do GCPARALLEL 60,40 15,35",
            "LWPOLYLINE (83.8516,16.1484) (90.0000,10.0000) (30.0000,70.0000);G Parallel e0.s1.Whole e0.s2.Whole"
        )]
        [InlineData(
            "tro0",
            0,
            "circle 60,50 30;line 20,20 120,20;circle 110,40 20;do GCTANGENT 60,80 40,20;do GCTANGENT 110,60 80,20;do ROTATE #0 - 20,20 40",
            "CIRCLE (31.3581,68.6928) r30.0000 | LINE (20.0000,38.6928) (120.0000,38.6928) | CIRCLE (110.0000,58.6928) r20.0000;G Tangent e0.Whole e1.Whole;G Tangent e2.Whole e1.Whole"
        )]
        [InlineData(
            "tsc0",
            0,
            "circle 60,50 30;line 20,20 120,20;circle 110,40 20;do GCTANGENT 60,80 40,20;do GCTANGENT 110,60 80,20;do SCALE #0 - 20,20 1.4",
            "CIRCLE (76.0000,62.0000) r42.0000 | LINE (20.0000,20.0000) (120.0000,20.0000) | CIRCLE (110.0000,40.0000) r20.0000;G Tangent e0.Whole e1.Whole;G Tangent e2.Whole e1.Whole"
        )]
        [InlineData(
            "tro1",
            0,
            "circle 60,50 30;line 20,20 120,20;circle 110,40 20;do GCTANGENT 60,80 40,20;do GCTANGENT 110,60 80,20;do ROTATE #1 - 20,20 40",
            "CIRCLE (77.5287,29.1101) r30.0000 | LINE (20.0000,20.0000) (96.6044,84.2788) | CIRCLE (95.5180,57.2590) r20.0000;G Tangent e0.Whole e1.Whole;G Tangent e2.Whole e1.Whole"
        )]
        [InlineData(
            "tsc1",
            0,
            "circle 60,50 30;line 20,20 120,20;circle 110,40 20;do GCTANGENT 60,80 40,20;do GCTANGENT 110,60 80,20;do SCALE #1 - 20,20 1.4",
            "CIRCLE (60.0000,50.0000) r30.0000 | LINE (20.0000,20.0000) (160.0000,20.0000) | CIRCLE (110.0000,40.0000) r20.0000;G Tangent e0.Whole e1.Whole;G Tangent e2.Whole e1.Whole"
        )]
        [InlineData(
            "tro01",
            0,
            "circle 60,50 30;line 20,20 120,20;circle 110,40 20;do GCTANGENT 60,80 40,20;do GCTANGENT 110,60 80,20;do ROTATE #0,1 - 20,20 40",
            "CIRCLE (31.3581,68.6928) r30.0000 | LINE (20.0000,20.0000) (96.6044,84.2788) | CIRCLE (95.5180,57.2590) r20.0000;G Tangent e0.Whole e1.Whole;G Tangent e2.Whole e1.Whole"
        )]
        [InlineData(
            "tsc01",
            0,
            "circle 60,50 30;line 20,20 120,20;circle 110,40 20;do GCTANGENT 60,80 40,20;do GCTANGENT 110,60 80,20;do SCALE #0,1 - 20,20 1.4",
            "CIRCLE (76.0000,62.0000) r42.0000 | LINE (20.0000,20.0000) (160.0000,20.0000) | CIRCLE (110.0000,40.0000) r20.0000;G Tangent e0.Whole e1.Whole;G Tangent e2.Whole e1.Whole"
        )]
        [InlineData(
            "tro2",
            0,
            "circle 60,50 30;line 20,20 120,20;circle 110,40 20;do GCTANGENT 60,80 40,20;do GCTANGENT 110,60 80,20;do ROTATE #2 - 20,20 40",
            "CIRCLE (60.0000,103.1718) r30.0000 | LINE (20.0000,73.1718) (120.0000,73.1718) | CIRCLE (76.0882,93.1718) r20.0000;G Tangent e0.Whole e1.Whole;G Tangent e2.Whole e1.Whole"
        )]
        [InlineData(
            "tsc2",
            0,
            "circle 60,50 30;line 20,20 120,20;circle 110,40 20;do GCTANGENT 60,80 40,20;do GCTANGENT 110,60 80,20;do SCALE #2 - 20,20 1.4",
            "CIRCLE (60.0000,50.0000) r30.0000 | LINE (20.0000,20.0000) (120.0000,20.0000) | CIRCLE (146.0000,48.0000) r28.0000;G Tangent e0.Whole e1.Whole;G Tangent e2.Whole e1.Whole"
        )]
        public void A_closing_segment_and_a_tangent_set_go_where_AutoCAD_takes_them(
            string tag,
            int removed,
            string script,
            string expected
        ) => ConstraintValuesC55AcadTests.Check(tag, removed, script, expected);

        /// <summary>
        /// COPY, MIRROR and ROTATE with Copy of a line with DCHORIZONTAL or DCVERTICAL: AutoCAD 2021 gives the copy the
        /// dimensional constraint only where it measures the same along that axis: a level line 80 long copied by ROTATE 90 has
        /// none, rotated 180 it has one.
        /// </summary>
        [Theory]
        [InlineData(
            "hmk",
            0,
            "line 20,20 100,20;do DCHORIZONTAL 20,20 100,20 60,0 -;do MIRROR #0 - 0,0 100,30 No",
            "LINE (20.0000,20.0000) (100.0000,20.0000) | LINE (27.7064,-5.6881) (94.4954,38.3486);D Horizontal e0.Start e0.End"
        )]
        [InlineData(
            "hmy",
            1,
            "line 20,20 100,20;do DCHORIZONTAL 20,20 100,20 60,0 -;do MIRROR #0 - 0,0 100,30 Yes",
            "LINE (27.7064,-5.6881) (94.4954,38.3486)"
        )]
        [InlineData(
            "hm45",
            0,
            "line 20,20 100,20;do DCHORIZONTAL 20,20 100,20 60,0 -;do MIRROR #0 - 0,0 100,100 No",
            "LINE (20.0000,20.0000) (100.0000,20.0000) | LINE (20.0000,20.0000) (20.0000,100.0000);D Horizontal e0.Start e0.End"
        )]
        [InlineData(
            "hmv",
            0,
            "line 20,20 100,20;do DCHORIZONTAL 20,20 100,20 60,0 -;do MIRROR #0 - 200,0 200,100 No",
            "LINE (20.0000,20.0000) (100.0000,20.0000) | LINE (380.0000,20.0000) (300.0000,20.0000);D Horizontal e0.Start e0.End;D Horizontal e1.Start e1.End"
        )]
        [InlineData(
            "hr40",
            0,
            "line 20,20 100,20;do DCHORIZONTAL 20,20 100,20 60,0 -;do ROTATE #0 - 0,0 40",
            "LINE (2.4651,28.1766) (82.4651,79.5996);D Horizontal e0.Start e0.End"
        )]
        [InlineData(
            "hrc40",
            0,
            "line 20,20 100,20;do DCHORIZONTAL 20,20 100,20 60,0 -;do ROTATE #0 - 0,0 Copy 40",
            "LINE (20.0000,20.0000) (100.0000,20.0000) | LINE (2.4651,28.1766) (63.7487,79.5996);D Horizontal e0.Start e0.End"
        )]
        [InlineData(
            "hrc90",
            0,
            "line 20,20 100,20;do DCHORIZONTAL 20,20 100,20 60,0 -;do ROTATE #0 - 0,0 Copy 90",
            "LINE (20.0000,20.0000) (100.0000,20.0000) | LINE (-20.0000,20.0000) (-20.0000,100.0000);D Horizontal e0.Start e0.End"
        )]
        [InlineData(
            "hrc180",
            0,
            "line 20,20 100,20;do DCHORIZONTAL 20,20 100,20 60,0 -;do ROTATE #0 - 0,0 Copy 180",
            "LINE (20.0000,20.0000) (100.0000,20.0000) | LINE (-20.0000,-20.0000) (-100.0000,-20.0000);D Horizontal e0.Start e0.End;D Horizontal e1.Start e1.End"
        )]
        [InlineData(
            "hco",
            0,
            "line 20,20 100,20;do DCHORIZONTAL 20,20 100,20 60,0 -;do COPY #0 - 0,0 30,100 -",
            "LINE (20.0000,20.0000) (100.0000,20.0000) | LINE (50.0000,120.0000) (130.0000,120.0000);D Horizontal e0.Start e0.End;D Horizontal e1.Start e1.End"
        )]
        [InlineData(
            "umk",
            0,
            "line 20,20 20,80;do DCVERTICAL 20,20 20,80 0,50 -;do MIRROR #0 - 0,0 100,30 No",
            "LINE (20.0000,20.0000) (20.0000,80.0000) | LINE (27.7064,-5.6881) (60.7339,-55.7798);D Vertical e0.Start e0.End"
        )]
        [InlineData(
            "umy",
            1,
            "line 20,20 20,80;do DCVERTICAL 20,20 20,80 0,50 -;do MIRROR #0 - 0,0 100,30 Yes",
            "LINE (27.7064,-5.6881) (60.7339,-55.7798)"
        )]
        [InlineData(
            "um45",
            0,
            "line 20,20 20,80;do DCVERTICAL 20,20 20,80 0,50 -;do MIRROR #0 - 0,0 100,100 No",
            "LINE (20.0000,20.0000) (20.0000,80.0000) | LINE (20.0000,20.0000) (80.0000,20.0000);D Vertical e0.Start e0.End"
        )]
        [InlineData(
            "umv",
            0,
            "line 20,20 20,80;do DCVERTICAL 20,20 20,80 0,50 -;do MIRROR #0 - 200,0 200,100 No",
            "LINE (20.0000,20.0000) (20.0000,80.0000) | LINE (380.0000,20.0000) (380.0000,80.0000);D Vertical e0.Start e0.End;D Vertical e1.Start e1.End"
        )]
        [InlineData(
            "ur40",
            0,
            "line 20,20 20,80;do DCVERTICAL 20,20 20,80 0,50 -;do ROTATE #0 - 0,0 40",
            "LINE (2.4651,28.1766) (-36.1021,88.1766);D Vertical e0.Start e0.End"
        )]
        [InlineData(
            "urc40",
            0,
            "line 20,20 20,80;do DCVERTICAL 20,20 20,80 0,50 -;do ROTATE #0 - 0,0 Copy 40",
            "LINE (20.0000,20.0000) (20.0000,80.0000) | LINE (2.4651,28.1766) (-36.1021,74.1393);D Vertical e0.Start e0.End"
        )]
        [InlineData(
            "urc90",
            0,
            "line 20,20 20,80;do DCVERTICAL 20,20 20,80 0,50 -;do ROTATE #0 - 0,0 Copy 90",
            "LINE (20.0000,20.0000) (20.0000,80.0000) | LINE (-20.0000,20.0000) (-80.0000,20.0000);D Vertical e0.Start e0.End"
        )]
        [InlineData(
            "urc180",
            0,
            "line 20,20 20,80;do DCVERTICAL 20,20 20,80 0,50 -;do ROTATE #0 - 0,0 Copy 180",
            "LINE (20.0000,20.0000) (20.0000,80.0000) | LINE (-20.0000,-20.0000) (-20.0000,-80.0000);D Vertical e0.Start e0.End;D Vertical e1.Start e1.End"
        )]
        [InlineData(
            "uco",
            0,
            "line 20,20 20,80;do DCVERTICAL 20,20 20,80 0,50 -;do COPY #0 - 0,0 30,100 -",
            "LINE (20.0000,20.0000) (20.0000,80.0000) | LINE (50.0000,120.0000) (50.0000,180.0000);D Vertical e0.Start e0.End;D Vertical e1.Start e1.End"
        )]
        [InlineData(
            "smk",
            0,
            "line 20,20 100,60;do DCHORIZONTAL 20,20 100,60 60,0 -;do MIRROR #0 - 0,0 100,30 No",
            "LINE (20.0000,20.0000) (100.0000,60.0000) | LINE (27.7064,-5.6881) (116.5138,4.9541);D Horizontal e0.Start e0.End"
        )]
        [InlineData(
            "smy",
            1,
            "line 20,20 100,60;do DCHORIZONTAL 20,20 100,60 60,0 -;do MIRROR #0 - 0,0 100,30 Yes",
            "LINE (27.7064,-5.6881) (116.5138,4.9541)"
        )]
        [InlineData(
            "sm45",
            0,
            "line 20,20 100,60;do DCHORIZONTAL 20,20 100,60 60,0 -;do MIRROR #0 - 0,0 100,100 No",
            "LINE (20.0000,20.0000) (100.0000,60.0000) | LINE (20.0000,20.0000) (60.0000,100.0000);D Horizontal e0.Start e0.End"
        )]
        [InlineData(
            "smv",
            0,
            "line 20,20 100,60;do DCHORIZONTAL 20,20 100,60 60,0 -;do MIRROR #0 - 200,0 200,100 No",
            "LINE (20.0000,20.0000) (100.0000,60.0000) | LINE (380.0000,20.0000) (300.0000,60.0000);D Horizontal e0.Start e0.End;D Horizontal e1.Start e1.End"
        )]
        [InlineData(
            "sr40",
            0,
            "line 20,20 100,60;do DCHORIZONTAL 20,20 100,60 60,0 -;do ROTATE #0 - 0,0 40",
            "LINE (2.4651,28.1766) (82.4651,110.2414);D Horizontal e0.Start e0.End"
        )]
        [InlineData(
            "src40",
            0,
            "line 20,20 100,60;do DCHORIZONTAL 20,20 100,60 60,0 -;do ROTATE #0 - 0,0 Copy 40",
            "LINE (20.0000,20.0000) (100.0000,60.0000) | LINE (2.4651,28.1766) (38.0372,110.2414);D Horizontal e0.Start e0.End"
        )]
        [InlineData(
            "src90",
            0,
            "line 20,20 100,60;do DCHORIZONTAL 20,20 100,60 60,0 -;do ROTATE #0 - 0,0 Copy 90",
            "LINE (20.0000,20.0000) (100.0000,60.0000) | LINE (-20.0000,20.0000) (-60.0000,100.0000);D Horizontal e0.Start e0.End"
        )]
        [InlineData(
            "src180",
            0,
            "line 20,20 100,60;do DCHORIZONTAL 20,20 100,60 60,0 -;do ROTATE #0 - 0,0 Copy 180",
            "LINE (20.0000,20.0000) (100.0000,60.0000) | LINE (-20.0000,-20.0000) (-100.0000,-60.0000);D Horizontal e0.Start e0.End;D Horizontal e1.Start e1.End"
        )]
        [InlineData(
            "sco",
            0,
            "line 20,20 100,60;do DCHORIZONTAL 20,20 100,60 60,0 -;do COPY #0 - 0,0 30,100 -",
            "LINE (20.0000,20.0000) (100.0000,60.0000) | LINE (50.0000,120.0000) (130.0000,160.0000);D Horizontal e0.Start e0.End;D Horizontal e1.Start e1.End"
        )]
        [InlineData(
            "tmk",
            0,
            "line 20,20 100,60;do DCVERTICAL 20,20 100,60 120,40 -;do MIRROR #0 - 0,0 100,30 No",
            "LINE (20.0000,20.0000) (100.0000,60.0000) | LINE (27.7064,-5.6881) (116.5138,4.9541);D Vertical e0.Start e0.End"
        )]
        [InlineData(
            "tmy",
            1,
            "line 20,20 100,60;do DCVERTICAL 20,20 100,60 120,40 -;do MIRROR #0 - 0,0 100,30 Yes",
            "LINE (27.7064,-5.6881) (116.5138,4.9541)"
        )]
        [InlineData(
            "tm45",
            0,
            "line 20,20 100,60;do DCVERTICAL 20,20 100,60 120,40 -;do MIRROR #0 - 0,0 100,100 No",
            "LINE (20.0000,20.0000) (100.0000,60.0000) | LINE (20.0000,20.0000) (60.0000,100.0000);D Vertical e0.Start e0.End"
        )]
        [InlineData(
            "tmv",
            0,
            "line 20,20 100,60;do DCVERTICAL 20,20 100,60 120,40 -;do MIRROR #0 - 200,0 200,100 No",
            "LINE (20.0000,20.0000) (100.0000,60.0000) | LINE (380.0000,20.0000) (300.0000,60.0000);D Vertical e0.Start e0.End;D Vertical e1.Start e1.End"
        )]
        [InlineData(
            "tr40",
            0,
            "line 20,20 100,60;do DCVERTICAL 20,20 100,60 120,40 -;do ROTATE #0 - 0,0 40",
            "LINE (2.4651,28.1766) (38.0372,68.1766);D Vertical e0.Start e0.End"
        )]
        [InlineData(
            "trc40",
            0,
            "line 20,20 100,60;do DCVERTICAL 20,20 100,60 120,40 -;do ROTATE #0 - 0,0 Copy 40",
            "LINE (20.0000,20.0000) (100.0000,60.0000) | LINE (2.4651,28.1766) (38.0372,110.2414);D Vertical e0.Start e0.End"
        )]
        [InlineData(
            "trc90",
            0,
            "line 20,20 100,60;do DCVERTICAL 20,20 100,60 120,40 -;do ROTATE #0 - 0,0 Copy 90",
            "LINE (20.0000,20.0000) (100.0000,60.0000) | LINE (-20.0000,20.0000) (-60.0000,100.0000);D Vertical e0.Start e0.End"
        )]
        [InlineData(
            "trc180",
            0,
            "line 20,20 100,60;do DCVERTICAL 20,20 100,60 120,40 -;do ROTATE #0 - 0,0 Copy 180",
            "LINE (20.0000,20.0000) (100.0000,60.0000) | LINE (-20.0000,-20.0000) (-100.0000,-60.0000);D Vertical e0.Start e0.End;D Vertical e1.Start e1.End"
        )]
        [InlineData(
            "tco",
            0,
            "line 20,20 100,60;do DCVERTICAL 20,20 100,60 120,40 -;do COPY #0 - 0,0 30,100 -",
            "LINE (20.0000,20.0000) (100.0000,60.0000) | LINE (50.0000,120.0000) (130.0000,160.0000);D Vertical e0.Start e0.End;D Vertical e1.Start e1.End"
        )]
        [InlineData(
            "bmk",
            0,
            "line 20,20 100,60;do DCHORIZONTAL 20,20 100,60 60,0 -;do DCVERTICAL 20,20 100,60 120,40 -;do MIRROR #0 - 0,0 100,30 No",
            "LINE (20.0000,20.0000) (100.0000,60.0000) | LINE (27.7064,-5.6881) (116.5138,4.9541);D Horizontal e0.Start e0.End;D Vertical e0.Start e0.End"
        )]
        [InlineData(
            "jmk",
            0,
            "line 20,20 60,20;line 100,60 140,60;do DCHORIZONTAL 20,20 100,60 60,0 -;do MIRROR #0,1 - 0,0 100,30 No",
            "LINE (20.0000,20.0000) (60.0000,20.0000) | LINE (100.0000,60.0000) (140.0000,60.0000) | LINE (27.7064,-5.6881) (61.1009,16.3303) | LINE (116.5138,4.9541) (149.9083,26.9725);D Horizontal e0.Start e1.Start"
        )]
        [InlineData(
            "brc40",
            0,
            "line 20,20 100,60;do DCHORIZONTAL 20,20 100,60 60,0 -;do DCVERTICAL 20,20 100,60 120,40 -;do ROTATE #0 - 0,0 Copy 40",
            "LINE (20.0000,20.0000) (100.0000,60.0000) | LINE (2.4651,28.1766) (38.0372,110.2414);D Horizontal e0.Start e0.End;D Vertical e0.Start e0.End"
        )]
        [InlineData(
            "jrc40",
            0,
            "line 20,20 60,20;line 100,60 140,60;do DCHORIZONTAL 20,20 100,60 60,0 -;do ROTATE #0,1 - 0,0 Copy 40",
            "LINE (20.0000,20.0000) (60.0000,20.0000) | LINE (100.0000,60.0000) (140.0000,60.0000) | LINE (2.4651,28.1766) (33.1069,53.8881) | LINE (38.0372,110.2414) (68.6790,135.9529);D Horizontal e0.Start e1.Start"
        )]
        [InlineData(
            "bco",
            0,
            "line 20,20 100,60;do DCHORIZONTAL 20,20 100,60 60,0 -;do DCVERTICAL 20,20 100,60 120,40 -;do COPY #0 - 0,0 30,100 -",
            "LINE (20.0000,20.0000) (100.0000,60.0000) | LINE (50.0000,120.0000) (130.0000,160.0000);D Horizontal e0.Start e0.End;D Horizontal e1.Start e1.End;D Vertical e0.Start e0.End;D Vertical e1.Start e1.End"
        )]
        [InlineData(
            "jco",
            0,
            "line 20,20 60,20;line 100,60 140,60;do DCHORIZONTAL 20,20 100,60 60,0 -;do COPY #0,1 - 0,0 30,100 -",
            "LINE (20.0000,20.0000) (60.0000,20.0000) | LINE (100.0000,60.0000) (140.0000,60.0000) | LINE (50.0000,120.0000) (90.0000,120.0000) | LINE (130.0000,160.0000) (170.0000,160.0000);D Horizontal e0.Start e1.Start;D Horizontal e2.Start e3.Start"
        )]
        [InlineData(
            "br40",
            0,
            "line 20,20 100,60;do DCHORIZONTAL 20,20 100,60 60,0 -;do DCVERTICAL 20,20 100,60 120,40 -;do ROTATE #0 - 0,0 40",
            "LINE (2.4651,28.1766) (82.4651,68.1766);D Horizontal e0.Start e0.End;D Vertical e0.Start e0.End"
        )]
        [InlineData(
            "bmy",
            2,
            "line 20,20 100,60;do DCHORIZONTAL 20,20 100,60 60,0 -;do DCVERTICAL 20,20 100,60 120,40 -;do MIRROR #0 - 0,0 100,30 Yes",
            "LINE (27.7064,-5.6881) (116.5138,4.9541)"
        )]
        [InlineData(
            "jmy",
            1,
            "line 20,20 60,20;line 100,60 140,60;do DCHORIZONTAL 20,20 100,60 60,0 -;do MIRROR #0,1 - 0,0 100,30 Yes",
            "LINE (27.7064,-5.6881) (61.1009,16.3303) | LINE (116.5138,4.9541) (149.9083,26.9725)"
        )]
        public void A_level_or_upright_dimension_is_copied_only_where_the_copy_still_measures_it(
            string tag,
            int removed,
            string script,
            string expected
        ) => ConstraintValuesC55AcadTests.Check(tag, removed, script, expected);

        /// <summary>
        /// Where the end of a line that moves is its start, what is joined there goes bodily with the joint: of two lines from
        /// (0, 0) to (60, 25) and to (-20, 70), the first made level about (60, 25) takes the second to (-25, 95). In a closed
        /// figure whose line is turned about its start only that line is turned before the solve.
        /// </summary>
        [Theory]
        [InlineData(
            "r1",
            0,
            "line 0,0 80,10;line 80,10 70,70;line 70,70 -10,50;line -10,50 0,0;do GCCOINCIDENT 72,9 79,16;do GCCOINCIDENT 71,64 62,68;do GCCOINCIDENT -2,52 -9,45;do GCCOINCIDENT -1,5 8,1;do GCHORIZONTAL 24,3",
            "LINE (0.0000,0.0000) (80.6226,0.0000) | LINE (80.6226,0.0000) (70.0000,70.0000) | LINE (70.0000,70.0000) (-10.0000,50.0000) | LINE (-10.0000,50.0000) (0.0000,0.0000);G Coincident e0.End e1.Start;G Coincident e1.End e2.Start;G Coincident e2.End e3.Start;G Coincident e3.End e0.Start;G Horizontal e0.Whole"
        )]
        [InlineData(
            "r2",
            0,
            "line 0,0 80,10;line 80,10 70,70;line 70,70 -10,50;line -10,50 0,0;do GCCOINCIDENT 72,9 79,16;do GCCOINCIDENT 71,64 62,68;do GCCOINCIDENT -2,52 -9,45;do GCCOINCIDENT -1,5 8,1;do GCVERTICAL 77,28",
            "LINE (0.0000,0.0000) (80.0000,10.0000) | LINE (80.0000,10.0000) (80.0000,70.8276) | LINE (80.0000,70.8276) (-10.0000,50.0000) | LINE (-10.0000,50.0000) (0.0000,0.0000);G Coincident e0.End e1.Start;G Coincident e1.End e2.Start;G Coincident e2.End e3.Start;G Coincident e3.End e0.Start;G Vertical e1.Whole"
        )]
        [InlineData(
            "r4",
            0,
            "line 0,0 80,10;line 80,10 70,70;line 70,70 -10,50;line -10,50 0,0;do GCCOINCIDENT 72,9 79,16;do GCCOINCIDENT 71,64 62,68;do GCCOINCIDENT -2,52 -9,45;do GCCOINCIDENT -1,5 8,1;do GCHORIZONTAL 24,3;do GCVERTICAL 77,28",
            "LINE (0.0000,0.0000) (80.6226,0.0000) | LINE (80.6226,0.0000) (80.6226,70.8014) | LINE (80.6226,70.8014) (-10.0000,50.0000) | LINE (-10.0000,50.0000) (0.0000,0.0000);G Coincident e0.End e1.Start;G Coincident e1.End e2.Start;G Coincident e2.End e3.Start;G Coincident e3.End e0.Start;G Horizontal e0.Whole;G Vertical e1.Whole"
        )]
        [InlineData(
            "s1",
            0,
            "line 0,0 60,25;line 0,0 -20,70;line 0,0 -50,-35;do GCCOINCIDENT 6,2.5 -2,7;do GCCOINCIDENT -2,7 -5,-3.5;do GCHORIZONTAL 42,17.5",
            "LINE (-5.0000,25.0000) (60.0000,25.0000) | LINE (-5.0000,25.0000) (-25.0000,95.0000) | LINE (-5.0000,25.0000) (-55.0000,-10.0000);G Coincident e0.Start e1.Start;G Coincident e1.Start e2.Start;G Horizontal e0.Whole"
        )]
        [InlineData(
            "s2",
            0,
            "line 0,0 60,25;line 0,0 -20,70;line 0,0 -50,-35;do GCCOINCIDENT 6,2.5 -2,7;do GCCOINCIDENT -2,7 -5,-3.5;do GCVERTICAL -14,49",
            "LINE (-20.0000,-2.8011) (40.0000,22.1989) | LINE (-20.0000,-2.8011) (-20.0000,70.0000) | LINE (-20.0000,-2.8011) (-70.0000,-37.8011);G Coincident e0.Start e1.Start;G Coincident e1.Start e2.Start;G Vertical e1.Whole"
        )]
        [InlineData(
            "y4",
            0,
            "line 0,0 80,10;line 80,10 70,70;line 70,70 -10,50;line -10,50 0,0;do GCCOINCIDENT 72,9 79,16;do GCCOINCIDENT 71,64 62,68;do GCCOINCIDENT -2,52 -9,45;do GCCOINCIDENT -1,5 8,1;do GCHORIZONTAL 56,7",
            "LINE (-0.6226,10.0000) (80.0000,10.0000) | LINE (80.0000,10.0000) (69.3774,80.0000) | LINE (69.3774,80.0000) (-10.6226,60.0000) | LINE (-10.6226,60.0000) (-0.6226,10.0000);G Coincident e0.End e1.Start;G Coincident e1.End e2.Start;G Coincident e2.End e3.Start;G Coincident e3.End e0.Start;G Horizontal e0.Whole"
        )]
        [InlineData(
            "y11",
            0,
            "line 0,0 60,20;line 60,20 110,0;line 110,0 150,50;do GCCOINCIDENT 54,18 65,18;do GCCOINCIDENT 105,2 114,5;do GCHORIZONTAL 138,35",
            "LINE (-24.0312,50.0000) (35.9688,70.0000) | LINE (35.9688,70.0000) (85.9688,50.0000) | LINE (85.9688,50.0000) (150.0000,50.0000);G Coincident e0.End e1.Start;G Coincident e1.End e2.Start;G Horizontal e2.Whole"
        )]
        [InlineData(
            "y13",
            0,
            "line 0,0 60,25;line 0,0 -20,70;do GCCOINCIDENT 6,2.5 -2,7;do GCHORIZONTAL 42,17.5",
            "LINE (-5.0000,25.0000) (60.0000,25.0000) | LINE (-5.0000,25.0000) (-25.0000,95.0000);G Coincident e0.Start e1.Start;G Horizontal e0.Whole"
        )]
        [InlineData(
            "y14",
            0,
            "line 0,0 60,25;line -20,70 0,0;do GCCOINCIDENT 6,2.5 -2,7;do GCHORIZONTAL 42,17.5",
            "LINE (-5.0000,25.0000) (60.0000,25.0000) | LINE (-25.0000,95.0000) (-5.0000,25.0000);G Coincident e0.Start e1.End;G Horizontal e0.Whole"
        )]
        public void A_start_that_moves_takes_the_joined_bodily_and_a_closed_figure_is_not_turned(
            string tag,
            int removed,
            string script,
            string expected
        ) => ConstraintValuesC55AcadTests.Check(tag, removed, script, expected);
    }
}

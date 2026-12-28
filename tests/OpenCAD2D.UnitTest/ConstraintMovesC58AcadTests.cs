using System.Globalization;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// What AutoCAD 2021 did (accoreconsole, 2026-12-29) where an edit or a new constraint moved tied objects otherwise than
    /// ours did. Each case is its script and what AutoCAD's saved file reads as, checked with U and REDO as
    /// <see cref="ConstraintValuesC55AcadTests"/>.
    /// </summary>
    public sealed class ConstraintMovesC58AcadTests
    {
        /// <summary>
        /// A line of 80 with a dimension, scaled 1.5 about its start (20, 20), runs from (60, 20) to (140, 20).
        /// </summary>
        [Theory]
        [InlineData(
            "sb1",
            0,
            "line 20,20 100,20;do DCALIGNED Object 44,20 60,0 -;do SCALE #0 - 20,20 1.5",
            "LINE (60.0000,20.0000) (140.0000,20.0000);D Aligned e0.Start e0.End"
        )]
        [InlineData(
            "sb5",
            0,
            "line 20,20 100,20;do DCALIGNED Object 44,20 60,0 -;do SCALE #0 - 20,20 0.5",
            "LINE (-20.0000,20.0000) (60.0000,20.0000);D Aligned e0.Start e0.End"
        )]
        [InlineData(
            "sb6",
            0,
            "line 100,20 20,80;do DCALIGNED Object 76,38 90,90 -;do SCALE #0 - 100,20 1.5",
            "LINE (60.0000,50.0000) (-20.0000,110.0000);D Aligned e0.Start e0.End"
        )]
        [InlineData(
            "sb8",
            0,
            "line 0,0 80,0;line 80,0 80,50;do GCCOINCIDENT 72,0 80,5;do GCHORIZONTAL 24,0;do GCVERTICAL 80,15;do DCALIGNED Object 24,0 40,-20 -;do SCALE #0 - 0,0 1.5",
            "LINE (40.0000,0.0000) (120.0000,0.0000) | LINE (120.0000,0.0000) (120.0000,50.0000);D Aligned e0.Start e0.End;G Coincident e0.End e1.Start;G Horizontal e0.Whole;G Vertical e1.Whole"
        )]
        [InlineData(
            "sb11",
            0,
            "line 0,0 80,0;line 80,0 80,50;do GCCOINCIDENT 72,0 80,5;do DCALIGNED Object 24,0 40,-20 -;do SCALE #0 - 0,0 1.5",
            "LINE (40.0000,0.0000) (120.0000,0.0000) | LINE (120.0000,0.0000) (120.0000,50.0000);D Aligned e0.Start e0.End;G Coincident e0.End e1.Start"
        )]
        [InlineData(
            "rv3a1sc",
            0,
            "line 0,0 80,0;line 80,0 80,50;line 80,50 30,80;do GCCOINCIDENT 72,0 80,5;do GCCOINCIDENT 80,45 75,53;do GCHORIZONTAL 24,0;do GCVERTICAL 80,15;do DCALIGNED Object 65,59 60,100 -;do SCALE #2 - 80,50 1.5",
            "LINE (-25.0000,15.0000) (55.0000,15.0000) | LINE (55.0000,15.0000) (55.0000,65.0000) | LINE (55.0000,65.0000) (5.0000,95.0000);D Aligned e2.Start e2.End;G Coincident e0.End e1.Start;G Coincident e1.End e2.Start;G Horizontal e0.Whole;G Vertical e1.Whole"
        )]
        [InlineData(
            "rv3a2sc",
            0,
            "line 0,0 80,0;line 80,0 80,50;line 80,50 30,80;do GCCOINCIDENT 72,0 80,5;do GCCOINCIDENT 80,45 75,53;do GCHORIZONTAL 24,0;do GCVERTICAL 80,15;do DCHORIZONTAL Object 24,0 40,-20 -;do DCVERTICAL Object 80,15 100,30 -;do SCALE #0 - 0,0 1.5",
            "LINE (40.0000,0.0000) (120.0000,0.0000) | LINE (120.0000,0.0000) (120.0000,50.0000) | LINE (120.0000,50.0000) (70.0000,80.0000);D Horizontal e0.Start e0.End;D Vertical e1.Start e1.End;G Coincident e0.End e1.Start;G Coincident e1.End e2.Start;G Horizontal e0.Whole;G Vertical e1.Whole"
        )]
        [InlineData(
            "rv3b0sc",
            0,
            "line 0,0 90,0;line 90,0 90,60;line 90,60 0,60;line 0,60 0,0;do GCCOINCIDENT 81,0 90,6;do GCCOINCIDENT 90,54 81,60;do GCCOINCIDENT 9,60 0,54;do GCCOINCIDENT 0,6 9,0;do GCHORIZONTAL 27,0;do GCPARALLEL 27,0 63,60;do GCPERPENDICULAR 27,0 90,18;do GCPARALLEL 90,18 0,42;do DCALIGNED Object 27,0 40,-20 -;do SCALE #0 - 0,0 1.5",
            "LINE (45.0000,0.0000) (135.0000,0.0000) | LINE (135.0000,0.0000) (135.0000,60.0000) | LINE (135.0000,60.0000) (45.0000,60.0000) | LINE (45.0000,60.0000) (45.0000,0.0000);D Aligned e0.Start e0.End;G Coincident e0.End e1.Start;G Coincident e1.End e2.Start;G Coincident e2.End e3.Start;G Coincident e3.End e0.Start;G Horizontal e0.Whole;G Parallel e0.Whole e2.Whole;G Parallel e1.Whole e3.Whole;G Perpendicular e0.Whole e1.Whole"
        )]
        public void A_line_of_a_held_length_scaled_about_its_start_keeps_the_end_the_SCALE_put(
            string tag,
            int removed,
            string script,
            string expected
        ) => ConstraintValuesC55AcadTests.Check(tag, removed, script, expected);

        /// <summary>
        /// The radius stays: of the line (100, 50) (180, 80) made level the circle of 20 above it ends at (171.98, 70).
        /// </summary>
        [Theory]
        [InlineData(
            "se1",
            0,
            "line 0,0 80,30;circle 60,45 20;do GCTANGENT 30,11 60,25;do GCVERTICAL 30,11",
            "LINE (0.0000,0.0000) (0.0000,85.4400) | CIRCLE (-20.0000,71.9803) r20.0000;G Tangent e0.Whole e1.Whole;G Vertical e0.Whole"
        )]
        [InlineData(
            "nk8",
            0,
            "line 100,50 180,80;circle 160,95 20;do GCTANGENT 129.6,61.1 160,75;do GCHORIZONTAL 129.6,61.1",
            "LINE (100.0000,50.0000) (185.4400,50.0000) | CIRCLE (171.9803,70.0000) r20.0000;G Horizontal e0.Whole;G Tangent e0.Whole e1.Whole"
        )]
        [InlineData(
            "nk9",
            0,
            "line 100,50 180,80;circle 160,95 20;do GCTANGENT 129.6,61.1 160,75;do GCVERTICAL 129.6,61.1",
            "LINE (100.0000,50.0000) (100.0000,135.4400) | CIRCLE (80.0000,121.9803) r20.0000;G Tangent e0.Whole e1.Whole;G Vertical e0.Whole"
        )]
        [InlineData(
            "rv2c1",
            0,
            "line 0,0 80,30;circle 60,45 20;do GCTANGENT 30,11 60,25;do GCHORIZONTAL 30,11",
            "LINE (0.0000,0.0000) (85.4400,0.0000) | CIRCLE (71.9803,20.0000) r20.0000;G Horizontal e0.Whole;G Tangent e0.Whole e1.Whole"
        )]
        public void A_circle_tangent_to_a_line_made_level_or_upright_turns_with_it(
            string tag,
            int removed,
            string script,
            string expected
        ) => ConstraintValuesC55AcadTests.Check(tag, removed, script, expected);

        /// <summary>
        /// Each object before the fixed one moves the way it ran, the fixed one gives only the joined end; a level neighbour
        /// and what hangs on it goes where its joint goes.
        /// </summary>
        [Theory]
        [InlineData(
            "sd1",
            0,
            "line 0,0 60,20;line 60,20 110,0;line 110,0 150,50;do GCCOINCIDENT 54,18 65,18;do GCCOINCIDENT 105,2 114,5;do GCFIX 150,50;do GCHORIZONTAL 18,6",
            "LINE (0.0000,0.0000) (63.2456,0.0000) | LINE (63.2456,0.0000) (113.2456,-20.0000) | LINE (113.2456,-20.0000) (150.0000,50.0000);G Coincident e0.End e1.Start;G Coincident e1.End e2.Start;G Fix e2.End;G Horizontal e0.Whole"
        )]
        [InlineData(
            "nk1",
            0,
            "line 100,50 160,70;line 160,70 210,50;line 210,50 250,100;do GCCOINCIDENT 154,68 165,68;do GCCOINCIDENT 205,52 214,55;do GCFIX 250,100;do GCHORIZONTAL 118,56",
            "LINE (100.0000,50.0000) (163.2456,50.0000) | LINE (163.2456,50.0000) (213.2456,30.0000) | LINE (213.2456,30.0000) (250.0000,100.0000);G Coincident e0.End e1.Start;G Coincident e1.End e2.Start;G Fix e2.End;G Horizontal e0.Whole"
        )]
        [InlineData(
            "nk3",
            0,
            "line 100,50 160,70;line 160,70 210,50;line 210,50 250,100;line 250,100 300,90;do GCCOINCIDENT 154,68 165,68;do GCCOINCIDENT 205,52 214,55;do GCCOINCIDENT 246,95 255,99;do GCFIX 300,90;do GCHORIZONTAL 118,56",
            "LINE (100.0000,50.0000) (163.2456,50.0000) | LINE (163.2456,50.0000) (213.2456,30.0000) | LINE (213.2456,30.0000) (253.2456,80.0000) | LINE (253.2456,80.0000) (300.0000,90.0000);G Coincident e0.End e1.Start;G Coincident e1.End e2.Start;G Coincident e2.End e3.Start;G Fix e3.End;G Horizontal e0.Whole"
        )]
        [InlineData(
            "nk4",
            0,
            "line 100,50 160,70;line 160,70 210,50;line 210,50 250,100;line 250,100 300,90;do GCCOINCIDENT 154,68 165,68;do GCCOINCIDENT 205,52 214,55;do GCCOINCIDENT 246,95 255,99;do GCHORIZONTAL 222,65;do GCHORIZONTAL 118,56",
            "LINE (100.0000,50.0000) (163.2456,50.0000) | LINE (163.2456,50.0000) (204.3552,15.2149) | LINE (204.3552,15.2149) (268.3864,15.2149) | LINE (268.3864,15.2149) (291.8125,-30.0754);G Coincident e0.End e1.Start;G Coincident e1.End e2.Start;G Coincident e2.End e3.Start;G Horizontal e0.Whole;G Horizontal e2.Whole"
        )]
        [InlineData(
            "rv2t5",
            0,
            "line 0,0 60,20;line 60,20 110,0;line 110,0 150,50;line 150,50 200,40;do GCCOINCIDENT 54,18 65,18;do GCCOINCIDENT 105,2 114,5;do GCCOINCIDENT 146,45 155,49;do GCFIX 200,40;do GCHORIZONTAL 18,6",
            "LINE (0.0000,0.0000) (63.2456,0.0000) | LINE (63.2456,0.0000) (113.2456,-20.0000) | LINE (113.2456,-20.0000) (153.2456,30.0000) | LINE (153.2456,30.0000) (200.0000,40.0000);G Coincident e0.End e1.Start;G Coincident e1.End e2.Start;G Coincident e2.End e3.Start;G Fix e3.End;G Horizontal e0.Whole"
        )]
        [InlineData(
            "rv2t9",
            0,
            "line 0,0 60,20;line 60,20 110,0;line 110,0 150,50;line 150,50 200,40;do GCCOINCIDENT 54,18 65,18;do GCCOINCIDENT 105,2 114,5;do GCCOINCIDENT 146,45 155,49;do GCHORIZONTAL 122,15;do GCHORIZONTAL 18,6",
            "LINE (0.0000,0.0000) (63.2456,0.0000) | LINE (63.2456,0.0000) (104.3552,-34.7851) | LINE (104.3552,-34.7851) (168.3864,-34.7851) | LINE (168.3864,-34.7851) (191.8125,-80.0754);G Coincident e0.End e1.Start;G Coincident e1.End e2.Start;G Coincident e2.End e3.Start;G Horizontal e0.Whole;G Horizontal e2.Whole"
        )]
        public void What_is_joined_up_to_a_fixed_object_goes_with_a_line_that_is_turned(
            string tag,
            int removed,
            string script,
            string expected
        ) => ConstraintValuesC55AcadTests.Check(tag, removed, script, expected);

        /// <summary>
        /// GCEQUAL and GCPERPENDICULAR: the line named second gives way.
        /// </summary>
        [Theory]
        [InlineData(
            "sc7",
            0,
            "line 100,20 20,20;line 150,70 100,20;do GCCOINCIDENT 90,20 110,30;do GCEQUAL 40,20 130,50;do STRETCH C 90,10 110,30 - 0,0 10,15",
            "LINE (110.0000,35.0000) (20.0000,20.0000) | LINE (178.0681,95.7597) (110.0000,35.0000);G Coincident e0.Start e1.End;G EqualLength e0.Whole e1.Whole"
        )]
        [InlineData(
            "ms1",
            0,
            "line 20,20 100,20;line 100,20 150,70;do GCCOINCIDENT 90,20 110,30;do GCEQUAL 40,20 130,50;do STRETCH C 90,10 110,30 - 0,0 10,15",
            "LINE (20.0000,20.0000) (110.0000,35.0000) | LINE (110.0000,35.0000) (178.0681,95.7597);G Coincident e0.End e1.Start;G EqualLength e0.Whole e1.Whole"
        )]
        [InlineData(
            "ms4",
            0,
            "line 100,20 150,70;line 20,20 100,20;do GCCOINCIDENT 110,30 90,20;do GCEQUAL 130,50 40,20;do STRETCH C 90,10 110,30 - 0,0 10,15",
            "LINE (110.0000,35.0000) (150.0000,70.0000) | LINE (57.7441,25.2883) (110.0000,35.0000);G Coincident e0.Start e1.End;G EqualLength e0.Whole e1.Whole"
        )]
        [InlineData(
            "ms5",
            0,
            "line 20,20 100,40;line 100,40 85,100;do GCPERPENDICULAR 40,25 96,56;do GCCOINCIDENT 90,37.5 97,52;do STRETCH C 90,30 110,50 - 0,0 10,15",
            "LINE (20.0000,20.0000) (110.0000,55.0000) | LINE (110.0000,55.0000) (91.3419,102.9779);G Coincident e0.End e1.Start;G Perpendicular e0.Whole e1.Whole"
        )]
        [InlineData(
            "ms6",
            0,
            "line 20,20 100,40;line 100,40 85,100;do GCPERPENDICULAR 96,56 40,25;do GCCOINCIDENT 90,37.5 97,52;do STRETCH C 90,30 110,50 - 0,0 10,15",
            "LINE (25.5861,8.1034) (110.0000,55.0000) | LINE (110.0000,55.0000) (85.0000,100.0000);G Coincident e0.End e1.Start;G Perpendicular e1.Whole e0.Whole"
        )]
        [InlineData(
            "ms7",
            0,
            "line 100,40 85,100;line 20,20 100,40;do GCPERPENDICULAR 40,25 96,56;do GCCOINCIDENT 97,52 90,37.5;do STRETCH C 90,30 110,50 - 0,0 10,15",
            "LINE (110.0000,55.0000) (91.3419,102.9779) | LINE (20.0000,20.0000) (110.0000,55.0000);G Coincident e0.Start e1.End;G Perpendicular e1.Whole e0.Whole"
        )]
        [InlineData(
            "ms8",
            0,
            "line 20,20 100,20;line 100,20 150,70;do GCCOINCIDENT 90,20 110,30;do GCEQUAL 40,20 130,50;do STRETCH C 90,10 110,30 - 0,0 -20,-5",
            "LINE (20.0000,20.0000) (80.0000,15.0000) | LINE (80.0000,15.0000) (126.9206,52.7287);G Coincident e0.End e1.Start;G EqualLength e0.Whole e1.Whole"
        )]
        [InlineData(
            "p2estk",
            0,
            "line 20,20 100,20;line 100,20 150,70;do GCCOINCIDENT 90,20 110,30;do GCEQUAL 40,20 130,50;do STRETCH C 90,10 110,30 - 0,0 10,15",
            "LINE (20.0000,20.0000) (110.0000,35.0000) | LINE (110.0000,35.0000) (178.0681,95.7597);G Coincident e0.End e1.Start;G EqualLength e0.Whole e1.Whole"
        )]
        [InlineData(
            "p2pstk",
            0,
            "line 20,20 100,40;line 100,40 85,100;do GCPERPENDICULAR 40,25 96,56;do GCCOINCIDENT 90,37.5 97,52;do STRETCH C 90,30 110,50 - 0,0 10,15",
            "LINE (20.0000,20.0000) (110.0000,55.0000) | LINE (110.0000,55.0000) (91.3419,102.9779);G Coincident e0.End e1.Start;G Perpendicular e0.Whole e1.Whole"
        )]
        public void A_STRETCH_of_two_tied_lines_keeps_the_other_end_of_the_one_named_first(
            string tag,
            int removed,
            string script,
            string expected
        ) => ConstraintValuesC55AcadTests.Check(tag, removed, script, expected);

        /// <summary>
        /// A trapezoid and a triangle made level or upright are answered, as AutoCAD 2021 answers them.
        /// </summary>
        [Theory]
        [InlineData(
            "rr10",
            0,
            "plc 0,0 80,0 80,50 0,50;do GCHORIZONTAL 80,15",
            "LWPOLYLINE (0.0000,0.0000) (80.0000,0.0000) (130.0000,0.0000) (0.0000,50.0000);G Horizontal e0.s1.Whole"
        )]
        [InlineData(
            "rr11",
            0,
            "plc 0,0 80,0 80,50 0,50;do GCVERTICAL 24,0",
            "LWPOLYLINE (0.0000,0.0000) (0.0000,80.0000) (80.0000,50.0000) (0.0000,50.0000);G Vertical e0.s0.Whole"
        )]
        [InlineData(
            "rr12",
            0,
            "line 0,0 80,0;line 80,0 40,60;line 40,60 0,0;do GCCOINCIDENT 72,0 76,6;do GCCOINCIDENT 44,54 36,54;do GCCOINCIDENT 4,6 8,0;do GCVERTICAL 24,0",
            "LINE (0.0000,0.0000) (0.0000,80.0000) | LINE (0.0000,80.0000) (40.0000,60.0000) | LINE (40.0000,60.0000) (0.0000,0.0000);G Coincident e0.End e1.Start;G Coincident e1.End e2.Start;G Coincident e2.End e0.Start;G Vertical e0.Whole"
        )]
        [InlineData(
            "rr13",
            0,
            "line 0,0 80,0;line 80,0 40,60;line 40,60 0,0;do GCCOINCIDENT 72,0 76,6;do GCCOINCIDENT 44,54 36,54;do GCCOINCIDENT 4,6 8,0;do GCHORIZONTAL 68,18",
            "LINE (0.0000,0.0000) (80.0000,0.0000) | LINE (80.0000,0.0000) (7.8890,0.0000) | LINE (7.8890,0.0000) (0.0000,0.0000);G Coincident e0.End e1.Start;G Coincident e1.End e2.Start;G Coincident e2.End e0.Start;G Horizontal e1.Whole"
        )]
        [InlineData(
            "rr16",
            0,
            "line 0,0 80,0;line 80,0 100,50;line 100,50 20,50;line 20,50 0,0;do GCCOINCIDENT 72,0 82,5;do GCCOINCIDENT 98,45 92,50;do GCCOINCIDENT 28,50 18,45;do GCCOINCIDENT 2,5 8,0;do GCHORIZONTAL 86,15",
            "LINE (0.0000,0.0000) (80.0000,0.0000) | LINE (80.0000,0.0000) (133.8516,0.0000) | LINE (133.8516,0.0000) (20.0000,50.0000) | LINE (20.0000,50.0000) (0.0000,0.0000);G Coincident e0.End e1.Start;G Coincident e1.End e2.Start;G Coincident e2.End e3.Start;G Coincident e3.End e0.Start;G Horizontal e1.Whole"
        )]
        public void A_corner_that_was_no_right_angle_may_go_straight_or_turn_over(
            string tag,
            int removed,
            string script,
            string expected
        ) => ConstraintValuesC55AcadTests.Check(tag, removed, script, expected);

        /// <summary>
        /// A rectangle of lines whose upright side is made level, or level side upright, has no answer that keeps its corners:
        /// AutoCAD 2021 brings lines of it to points, and ours refuses with its words and leaves the drawing as it was.
        /// </summary>
        [Theory]
        [InlineData(
            "line 0,0 80,0;line 80,0 80,50;line 80,50 0,50;line 0,50 0,0;do GCCOINCIDENT 72,0 80,5;do GCCOINCIDENT 80,45 72,50;do GCCOINCIDENT 8,50 0,45;do GCCOINCIDENT 0,5 8,0;do GCHORIZONTAL 80,15"
        )]
        [InlineData(
            "line 0,0 80,0;line 80,0 80,50;line 80,50 0,50;line 0,50 0,0;do GCCOINCIDENT 72,0 80,5;do GCCOINCIDENT 80,45 72,50;do GCCOINCIDENT 8,50 0,45;do GCCOINCIDENT 0,5 8,0;do GCHORIZONTAL 0,35"
        )]
        [InlineData(
            "line 0,0 80,0;line 80,0 80,50;line 80,50 0,50;line 0,50 0,0;do GCCOINCIDENT 72,0 80,5;do GCCOINCIDENT 80,45 72,50;do GCCOINCIDENT 8,50 0,45;do GCCOINCIDENT 0,5 8,0;do GCVERTICAL 24,0"
        )]
        [InlineData(
            "line 0,0 80,0;line 80,0 80,50;line 80,50 0,50;line 0,50 0,0;do GCCOINCIDENT 72,0 80,5;do GCCOINCIDENT 80,45 72,50;do GCCOINCIDENT 8,50 0,45;do GCCOINCIDENT 0,5 8,0;do GCVERTICAL 56,50"
        )]
        [InlineData(
            "line 0,0 80,0;line 80,0 80,50;line 80,50 0,50;line 0,50 0,0;do GCCOINCIDENT 72,0 80,5;do GCCOINCIDENT 80,45 72,50;do GCCOINCIDENT 8,50 0,45;do GCCOINCIDENT 0,5 8,0;do GCHORIZONTAL 24,0;do GCHORIZONTAL 80,15"
        )]
        [InlineData(
            "line 0,0 80,0;line 80,0 80,50;line 80,50 0,50;line 0,50 0,0;do GCCOINCIDENT 72,0 80,5;do GCCOINCIDENT 80,45 72,50;do GCCOINCIDENT 8,50 0,45;do GCCOINCIDENT 0,5 8,0;do GCHORIZONTAL 24,0;do GCVERTICAL 0,35;do GCHORIZONTAL 80,15"
        )]
        [InlineData(
            "line 0,0 0,50;line 0,50 80,50;line 80,50 80,0;line 80,0 0,0;do GCCOINCIDENT 0,45 8,50;do GCCOINCIDENT 72,50 80,45;do GCCOINCIDENT 80,5 72,0;do GCCOINCIDENT 8,0 0,5;do GCHORIZONTAL 0,15"
        )]
        [InlineData(
            "line 0,0 0,50;line 0,50 80,50;line 80,50 80,0;line 80,0 0,0;do GCCOINCIDENT 0,45 8,50;do GCCOINCIDENT 72,50 80,45;do GCCOINCIDENT 80,5 72,0;do GCCOINCIDENT 8,0 0,5;do GCVERTICAL 24,50"
        )]
        public void A_rectangle_of_lines_is_not_taken_out_of_its_order(string script) =>
            ConstraintValuesC55AcadTests.Refused(script);

        /// <summary>
        /// A closed figure that is no rectangle, a trapezoid with two right angles, a pentagon, a figure in an L or a U and a
        /// right triangle, is answered: AutoCAD 2021 answers each, keeping every line.
        /// </summary>
        [Theory]
        [InlineData(
            "line 0,0 100,0;line 100,0 60,50;line 60,50 0,50;line 0,50 0,0;do GCCOINCIDENT 90,0 96,5;do GCCOINCIDENT 64,45 54,50;do GCCOINCIDENT 6,50 0,45;do GCCOINCIDENT 0,5 10,0;do GCHORIZONTAL 0,31.5"
        )]
        [InlineData(
            "line 0,0 80,0;line 80,0 80,40;line 80,40 40,70;line 40,70 0,40;line 0,40 0,0;do GCCOINCIDENT 72,0 80,4;do GCCOINCIDENT 80,36 76,43;do GCCOINCIDENT 44,67 36,67;do GCCOINCIDENT 4,43 0,36;do GCCOINCIDENT 0,4 8,0;do GCVERTICAL 29.6,0"
        )]
        [InlineData(
            "line 0,0 80,0;line 80,0 80,30;line 80,30 40,30;line 40,30 40,60;line 40,60 0,60;line 0,60 0,0;do GCCOINCIDENT 72,0 80,3;do GCCOINCIDENT 80,27 76,30;do GCCOINCIDENT 44,30 40,33;do GCCOINCIDENT 40,57 36,60;do GCCOINCIDENT 4,60 0,54;do GCCOINCIDENT 0,6 8,0;do GCHORIZONTAL 40,41.1"
        )]
        [InlineData(
            "line 0,0 80,0;line 80,0 80,30;line 80,30 40,30;line 40,30 40,60;line 40,60 0,60;line 0,60 0,0;do GCCOINCIDENT 72,0 80,3;do GCCOINCIDENT 80,27 76,30;do GCCOINCIDENT 44,30 40,33;do GCCOINCIDENT 40,57 36,60;do GCCOINCIDENT 4,60 0,54;do GCCOINCIDENT 0,6 8,0;do GCHORIZONTAL 0,37.8"
        )]
        [InlineData(
            "line 0,0 80,0;line 80,0 80,30;line 80,30 40,30;line 40,30 40,60;line 40,60 0,60;line 0,60 0,0;do GCCOINCIDENT 72,0 80,3;do GCCOINCIDENT 80,27 76,30;do GCCOINCIDENT 44,30 40,33;do GCCOINCIDENT 40,57 36,60;do GCCOINCIDENT 4,60 0,54;do GCCOINCIDENT 0,6 8,0;do GCVERTICAL 29.6,0"
        )]
        [InlineData(
            "line 0,0 80,0;line 80,0 0,60;line 0,60 0,0;do GCCOINCIDENT 72,0 72,6;do GCCOINCIDENT 8,54 0,54;do GCCOINCIDENT 0,6 8,0;do GCPARALLEL 29.6,0 0,37.8"
        )]
        [InlineData(
            "line 0,0 80,0;line 80,0 80,50;line 80,50 40,50;line 40,50 0,30;line 0,30 0,0;do GCCOINCIDENT 72,0 80,5;do GCCOINCIDENT 80,45 76,50;do GCCOINCIDENT 44,50 36,48;do GCCOINCIDENT 4,32 0,27;do GCCOINCIDENT 0,3 8,0;do GCHORIZONTAL 80,18.5"
        )]
        [InlineData(
            "line 0,0 80,0;line 80,0 80,50;line 80,50 40,50;line 40,50 0,30;line 0,30 0,0;do GCCOINCIDENT 72,0 80,5;do GCCOINCIDENT 80,45 76,50;do GCCOINCIDENT 44,50 36,48;do GCCOINCIDENT 4,32 0,27;do GCCOINCIDENT 0,3 8,0;do GCVERTICAL 65.2,50"
        )]
        [InlineData(
            "line 0,0 90,0;line 90,0 90,60;line 90,60 60,60;line 60,60 60,20;line 60,20 30,20;line 30,20 30,60;line 30,60 0,60;line 0,60 0,0;do GCCOINCIDENT 81,0 90,6;do GCCOINCIDENT 90,54 87,60;do GCCOINCIDENT 63,60 60,56;do GCCOINCIDENT 60,24 57,20;do GCCOINCIDENT 33,20 30,24;do GCCOINCIDENT 30,56 27,60;do GCCOINCIDENT 3,60 0,54;do GCCOINCIDENT 0,6 9,0;do GCHORIZONTAL 60,45.2"
        )]
        [InlineData(
            "line 0,0 90,0;line 90,0 90,60;line 90,60 60,60;line 60,60 60,20;line 60,20 30,20;line 30,20 30,60;line 30,60 0,60;line 0,60 0,0;do GCCOINCIDENT 81,0 90,6;do GCCOINCIDENT 90,54 87,60;do GCCOINCIDENT 63,60 60,56;do GCCOINCIDENT 60,24 57,20;do GCCOINCIDENT 33,20 30,24;do GCCOINCIDENT 30,56 27,60;do GCCOINCIDENT 3,60 0,54;do GCCOINCIDENT 0,6 9,0;do GCVERTICAL 48.9,20"
        )]
        public void A_closed_figure_that_is_no_rectangle_is_answered(string script)
        {
            string[] steps = script.Split(';');
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            session.PickAperture = 1.0;

            foreach (string step in steps)
            {
                string[] words = step.Split(' ');

                if (words[0] == "line")
                {
                    document.Database.ModelSpace.AppendEntity(new DxfLine(At(words[1]), At(words[2])));
                    continue;
                }

                foreach (string word in words.Skip(1))
                {
                    if (word.Contains(","))
                    {
                        GeoPoint3 point = At(word);
                        session.Feed(P(point.X, point.Y));
                    }
                    else
                    {
                        session.Feed(word);
                    }
                }
            }

            Assert.DoesNotContain(session.History, line => line.ToString().Contains("cannot be satisfied"));
            Assert.Contains(CadConstraints.Open(document, document.ModelSpace).Set.Geometric, g =>
                g.Kind != CadGeoKind.Coincident
            );
        }

        private static GeoPoint3 At(string text)
        {
            string[] xy = text.Split(',');
            return new GeoPoint3(
                double.Parse(xy[0], CultureInfo.InvariantCulture),
                double.Parse(xy[1], CultureInfo.InvariantCulture),
                0
            );
        }
    }
}

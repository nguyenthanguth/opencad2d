using System;
using GeometryHelper.Dxf;
using OpenCAD2D.Runtime;
using Point3d = OpenCAD2D.Geometry.Point3d;

namespace OpenCAD2D.DatabaseServices
{
    public partial class AlignedDimension
    {
        /// <summary>Makes an aligned dimension with all its points at the origin, in no drawing, of the current style.</summary>
        public AlignedDimension()
            : base(new DxfAlignedDimension())
        {
            Style(Current);
            AsMade();
        }

        /// <summary>Makes an aligned dimension, in no drawing.</summary>
        /// <param name="line1Point">Where the first extension line starts, in world coordinates.</param>
        /// <param name="line2Point">Where the second extension line starts.</param>
        /// <param name="dimensionLinePoint">A point of the dimension line.</param>
        /// <param name="dimensionText">The words; empty or <c>&lt;&gt;</c> for the measurement.</param>
        /// <param name="dimensionStyle">The dimension style; the null id for the current one and the drawing's variables.</param>
        public AlignedDimension(
            Point3d line1Point,
            Point3d line2Point,
            Point3d dimensionLinePoint,
            string dimensionText,
            ObjectId dimensionStyle
        )
            : base(new DxfAlignedDimension())
        {
            Style(dimensionStyle);
            XLine1Point = line1Point;
            XLine2Point = line2Point;
            DimLinePoint = dimensionLinePoint;
            DimensionText = dimensionText;
            AsMade();
        }
    }

    public partial class RotatedDimension
    {
        /// <summary>Makes a rotated dimension with all its points at the origin, in no drawing, of the current style.</summary>
        public RotatedDimension()
            : base(new DxfRotatedDimension())
        {
            Style(Current);
            AsMade();
        }

        /// <summary>Makes a rotated dimension, in no drawing.</summary>
        /// <param name="rotation">The direction measured, in radians: 0 measures along X.</param>
        /// <param name="line1Point">Where the first extension line starts, in world coordinates.</param>
        /// <param name="line2Point">Where the second extension line starts.</param>
        /// <param name="dimensionLinePoint">A point of the dimension line.</param>
        /// <param name="dimensionText">The words; empty or <c>&lt;&gt;</c> for the measurement.</param>
        /// <param name="dimensionStyle">The dimension style; the null id for the current one and the drawing's variables.</param>
        public RotatedDimension(
            double rotation,
            Point3d line1Point,
            Point3d line2Point,
            Point3d dimensionLinePoint,
            string dimensionText,
            ObjectId dimensionStyle
        )
            : base(new DxfRotatedDimension())
        {
            Style(dimensionStyle);
            Rotation = Turn(rotation);
            XLine1Point = line1Point;
            XLine2Point = line2Point;
            DimLinePoint = dimensionLinePoint;
            DimensionText = dimensionText;
            AsMade();
        }
    }

    public partial class ArcDimension
    {
        /// <summary>Makes the dimension of an arc's length, in no drawing.</summary>
        /// <param name="centerPoint">The centre of the arc, in world coordinates.</param>
        /// <param name="xLine1Point">The start of the arc.</param>
        /// <param name="xLine2Point">The end of the arc.</param>
        /// <param name="arcPoint">A point of the dimension arc.</param>
        /// <param name="dimensionText">The words; empty or <c>&lt;&gt;</c> for the measurement.</param>
        /// <param name="dimensionStyle">The dimension style; the null id for the current one and the drawing's variables.</param>
        public ArcDimension(
            Point3d centerPoint,
            Point3d xLine1Point,
            Point3d xLine2Point,
            Point3d arcPoint,
            string dimensionText,
            ObjectId dimensionStyle
        )
            : base(
                Wrapping.Made(() =>
                    new DxfArcDimension(
                        Wrapping.To(centerPoint),
                        Wrapping.To(xLine1Point),
                        Wrapping.To(xLine2Point),
                        Wrapping.To(arcPoint),
                        dimensionText ?? string.Empty,
                        null
                    )
                )
            )
        {
            Style(dimensionStyle);
            Leader1Point = xLine1Point;
            Leader2Point = xLine2Point;
            AsMade();
        }
    }

    public partial class RadialDimension
    {
        /// <summary>Makes a radius dimension of no size, in no drawing, of the current style.</summary>
        public RadialDimension()
            : base(new DxfRadialDimension())
        {
            Style(Current);
            AsMade();
        }

        /// <summary>Makes a radius dimension, in no drawing.</summary>
        /// <param name="center">The centre, in world coordinates.</param>
        /// <param name="chordPoint">The point of the circle measured.</param>
        /// <param name="leaderLength">How far the leader runs past that point.</param>
        /// <param name="dimensionText">The words; empty or <c>&lt;&gt;</c> for the measurement.</param>
        /// <param name="dimensionStyle">The dimension style; the null id for the current one and the drawing's variables.</param>
        public RadialDimension(
            Point3d center,
            Point3d chordPoint,
            double leaderLength,
            string dimensionText,
            ObjectId dimensionStyle
        )
            : base(new DxfRadialDimension())
        {
            Style(dimensionStyle);
            Center = center;
            ChordPoint = chordPoint;
            LeaderLength = leaderLength;
            DimensionText = dimensionText;
            AsMade();
        }
    }

    public partial class RadialDimensionLarge
    {
        /// <summary>
        /// Gets or sets the angle of the jog in radians, which is the dimension's DIMJOGANG. An angle that is not above 0
        /// and at most a quarter turn is passed over, as AutoCAD 2021 passes it over.
        /// </summary>
        public double JogAngle
        {
            get => Dimjogang;
            set
            {
                if (value > 0.0 && value <= (Math.PI / 2.0) + GeometryHelper.Tolerance.Default.EqualVector)
                {
                    Dimjogang = value;
                }
                else
                {
                    RequireWrite();
                }
            }
        }

        /// <summary>Makes a jogged radius of no size, in no drawing, of the current style.</summary>
        public RadialDimensionLarge()
            : base(new DxfRadialDimensionLarge { JogAngle = 0.0 })
        {
            Style(Current);
            AsMade();
        }

        /// <summary>Makes a jogged radius, in no drawing.</summary>
        /// <param name="center">The centre of the arc, in world coordinates.</param>
        /// <param name="chordPoint">The point of the arc measured.</param>
        /// <param name="overrideCenter">Where the line starts in place of the centre.</param>
        /// <param name="jogPoint">The middle of the jog.</param>
        /// <param name="jogAngle">The angle of the jog, in radians.</param>
        /// <param name="dimensionText">The words; empty or <c>&lt;&gt;</c> for the measurement.</param>
        /// <param name="dimensionStyle">The dimension style; the null id for the current one and the drawing's variables.</param>
        public RadialDimensionLarge(
            Point3d center,
            Point3d chordPoint,
            Point3d overrideCenter,
            Point3d jogPoint,
            double jogAngle,
            string dimensionText,
            ObjectId dimensionStyle
        )
            : base(new DxfRadialDimensionLarge { JogAngle = 0.0 })
        {
            // AutoCAD 2021 writes 0 in the record's own angle (group 40): the jog is drawn at DIMJOGANG.
            Style(dimensionStyle);
            Center = center;
            ChordPoint = chordPoint;
            OverrideCenter = overrideCenter;
            JogPoint = jogPoint;
            JogAngle = jogAngle;
            DimensionText = dimensionText;
            AsMade();
        }
    }

    public partial class DiametricDimension
    {
        /// <summary>Makes a diameter dimension of no size, in no drawing, of the current style.</summary>
        public DiametricDimension()
            : base(new DxfDiametricDimension())
        {
            Style(Current);
            AsMade();
        }

        /// <summary>Makes a diameter dimension, in no drawing.</summary>
        /// <param name="chordPoint">One end of the diameter, in world coordinates.</param>
        /// <param name="farChordPoint">The other end.</param>
        /// <param name="leaderLength">How far the leader runs past the chord point.</param>
        /// <param name="dimensionText">The words; empty or <c>&lt;&gt;</c> for the measurement.</param>
        /// <param name="dimensionStyle">The dimension style; the null id for the current one and the drawing's variables.</param>
        public DiametricDimension(
            Point3d chordPoint,
            Point3d farChordPoint,
            double leaderLength,
            string dimensionText,
            ObjectId dimensionStyle
        )
            : base(new DxfDiametricDimension())
        {
            Style(dimensionStyle);
            ChordPoint = chordPoint;
            FarChordPoint = farChordPoint;
            LeaderLength = leaderLength;
            DimensionText = dimensionText;
            AsMade();
        }
    }

    public partial class LineAngularDimension2
    {
        /// <summary>Makes an angle dimension with all its points at the origin, in no drawing, of the current style.</summary>
        public LineAngularDimension2()
            : base(new DxfLineAngularDimension2())
        {
            Style(Current);
            AsMade();
        }

        /// <summary>Makes the dimension of the angle between two lines, in no drawing.</summary>
        /// <param name="line1Start">The start of the first line, in world coordinates.</param>
        /// <param name="line1End">The end of the first line.</param>
        /// <param name="line2Start">The start of the second line.</param>
        /// <param name="line2End">The end of the second line.</param>
        /// <param name="arcPoint">A point of the dimension arc, in the angle measured.</param>
        /// <param name="dimensionText">The words; empty or <c>&lt;&gt;</c> for the measurement.</param>
        /// <param name="dimensionStyle">The dimension style; the null id for the current one and the drawing's variables.</param>
        public LineAngularDimension2(
            Point3d line1Start,
            Point3d line1End,
            Point3d line2Start,
            Point3d line2End,
            Point3d arcPoint,
            string dimensionText,
            ObjectId dimensionStyle
        )
            : base(new DxfLineAngularDimension2())
        {
            Style(dimensionStyle);
            XLine1Start = line1Start;
            XLine1End = line1End;
            XLine2Start = line2Start;
            XLine2End = line2End;
            ArcPoint = arcPoint;
            DimensionText = dimensionText;
            AsMade();
        }
    }

    public partial class Point3AngularDimension
    {
        /// <summary>Makes an angle dimension with all its points at the origin, in no drawing, of the current style.</summary>
        public Point3AngularDimension()
            : base(new DxfPoint3AngularDimension())
        {
            Style(Current);
            AsMade();
        }

        /// <summary>Makes the dimension of an angle of a vertex and two points, in no drawing.</summary>
        /// <param name="centerPoint">The vertex, in world coordinates.</param>
        /// <param name="line1Point">A point of the first side.</param>
        /// <param name="line2Point">A point of the second side.</param>
        /// <param name="arcPoint">A point of the dimension arc, in the angle measured.</param>
        /// <param name="dimensionText">The words; empty or <c>&lt;&gt;</c> for the measurement.</param>
        /// <param name="dimensionStyle">The dimension style; the null id for the current one and the drawing's variables.</param>
        public Point3AngularDimension(
            Point3d centerPoint,
            Point3d line1Point,
            Point3d line2Point,
            Point3d arcPoint,
            string dimensionText,
            ObjectId dimensionStyle
        )
            : base(new DxfPoint3AngularDimension())
        {
            Style(dimensionStyle);
            CenterPoint = centerPoint;
            XLine1Point = line1Point;
            XLine2Point = line2Point;
            ArcPoint = arcPoint;
            DimensionText = dimensionText;
            AsMade();
        }
    }

    public partial class OrdinateDimension
    {
        /// <summary>Makes an ordinate dimension at the origin, in no drawing, of the current style.</summary>
        public OrdinateDimension()
            : base(new DxfOrdinateDimension())
        {
            Style(Current);
            AsMade();
        }

        /// <summary>Makes an ordinate dimension, in no drawing.</summary>
        /// <param name="useXAxis">True to show the x of the point, false for the y.</param>
        /// <param name="definingPoint">The point measured, in world coordinates.</param>
        /// <param name="leaderEndPoint">Where the leader ends.</param>
        /// <param name="dimText">The words; empty or <c>&lt;&gt;</c> for the measurement.</param>
        /// <param name="dimStyle">The dimension style; the null id for the current one and the drawing's variables.</param>
        public OrdinateDimension(
            bool useXAxis,
            Point3d definingPoint,
            Point3d leaderEndPoint,
            string dimText,
            ObjectId dimStyle
        )
            : base(new DxfOrdinateDimension())
        {
            Style(dimStyle);
            UsingXAxis = useXAxis;
            DefiningPoint = definingPoint;
            LeaderEndPoint = leaderEndPoint;
            DimensionText = dimText;
            AsMade();
        }
    }
}

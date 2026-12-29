using System;
using OpenCAD2D.Colors;
using OpenCAD2D.Runtime;
using Exception = OpenCAD2D.Runtime.Exception;

namespace OpenCAD2D.DatabaseServices
{
    /// <summary>
    /// What a variable of a drawing keeps of what it is given, as measured in AutoCAD 2021: most whole numbers are cut to
    /// 16 bits or to a byte before they are checked, so that CSHADOW takes 257 and keeps 1.
    /// </summary>
    internal static class Stored
    {
        internal static int Short(int value) => unchecked((short)value);

        internal static int Byte(int value, int most, ErrorStatus refusal)
        {
            int low = unchecked((byte)value);
            return low <= most ? low : throw new Exception(refusal);
        }

        internal static int Range(int value, int least, int most, ErrorStatus refusal) =>
            value >= least && value <= most ? value : throw new Exception(refusal);

        // PDMODE: a mark 0 to 4, and a circle (32), a square (64) or both around it.
        internal static int PointMode(int value) =>
            value >= 0 && value <= 100 && value % 32 <= 4 ? value : throw new Exception(ErrorStatus.InvalidInput);

        internal static int SurfaceType(int value) =>
            value is 5 or 6 or 8 ? value : throw new Exception(ErrorStatus.InvalidInput);

        internal static int NotNought(int value) => value != 0 ? value : throw new Exception(ErrorStatus.InvalidInput);

        internal static double NotNought(double value) =>
            value != 0.0 ? value : throw new Exception(ErrorStatus.MustBeNonZero);

        internal static double Positive(double value, ErrorStatus refusal) =>
            value > 0.0 ? value : throw new Exception(refusal);

        internal static double NotNegative(double value, ErrorStatus refusal) =>
            value >= 0.0 ? value : throw new Exception(refusal);

        internal static double Between(double value, double least, double most, ErrorStatus refusal) =>
            value >= least && value <= most ? value : throw new Exception(refusal);

        // TEXTSIZE takes a negative height for its length.
        internal static double Height(double value) =>
            value != 0.0 ? Math.Abs(value) : throw new Exception(ErrorStatus.InvalidInput);

        internal static Color Colour(Color value, ErrorStatus refusal) =>
            (value ?? throw new NullReferenceException()).EntityColor.IsNone ? throw new Exception(refusal) : value;

        internal static LineWeight Weight(LineWeight value, ErrorStatus refusal) =>
            Enum.IsDefined(value) && value != LineWeight.ByDIPs ? value : throw new Exception(refusal);

        internal static T Clamped<T>(T value, T most)
            where T : struct, Enum => Convert.ToInt32(value) > Convert.ToInt32(most) ? most : value;

        internal static T Known<T>(T value)
            where T : struct, Enum => Enum.IsDefined(value) ? value : throw new Exception(ErrorStatus.InvalidInput);
    }
}

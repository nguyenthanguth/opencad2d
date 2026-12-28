using System;
using GeometryHelper.Dxf;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Lisp;

namespace OpenCAD2D.Runtime
{
    /// <summary>
    /// Lengths and angles to and from words, as AutoCAD's <c>Converter</c>: in the units and to the places of the working
    /// drawing (LUNITS, LUPREC, AUNITS, AUPREC, DIMZIN, ANGBASE, ANGDIR, UNITMODE) or as given. 15.5 in architectural units
    /// is 1'-3 1/2". An angle is counted from ANGBASE and brought into one turn; a raw one is written and read as it is.
    /// </summary>
    public sealed class Converter
    {
        // What a tool is told while no drawing is open.
        private static readonly Lazy<DxfDatabase> Blank = new Lazy<DxfDatabase>(() => new DxfDatabase("AC1032"));

        private Converter() { }

        private static DxfDatabase Current => HostApplicationServices.WorkingDatabase?.Drawing ?? Blank.Value;

        /// <summary>Writes a length in the drawing's units and places.</summary>
        /// <param name="value">The length.</param>
        /// <returns>The words.</returns>
        public static string DistanceToString(double value) => DistanceToString(value, DistanceUnitFormat.Current, -1);

        /// <summary>Writes a length.</summary>
        /// <param name="value">The length.</param>
        /// <param name="units">The units; <see cref="DistanceUnitFormat.Current"/> the drawing's.</param>
        /// <param name="precision">The places; -1 the drawing's, another number below nought none.</param>
        /// <returns>The words.</returns>
        public static string DistanceToString(double value, DistanceUnitFormat units, int precision)
        {
            DxfDatabase drawing = Current;
            return LispUnits.Rtos(
                value,
                Mode(units, drawing),
                Places(precision, drawing.Luprec),
                drawing.Dimzin,
                drawing.Unitmode != 0
            );
        }

        /// <summary>Reads a length in the drawing's units.</summary>
        /// <param name="value">The words.</param>
        /// <returns>The length; words that are none are eInvalidInput.</returns>
        public static double StringToDistance(string value) => StringToDistance(value, DistanceUnitFormat.Current);

        /// <summary>Reads a length.</summary>
        /// <param name="value">The words.</param>
        /// <param name="units">The units; <see cref="DistanceUnitFormat.Current"/> the drawing's.</param>
        /// <returns>The length; words that are none are eInvalidInput.</returns>
        public static double StringToDistance(string value, DistanceUnitFormat units)
        {
            int mode = Mode(units, Current);
            return (value == null ? null : LispUnits.Distof(value, mode)) ?? throw Refused();
        }

        /// <summary>Writes an angle in radians, counted from ANGBASE, in the drawing's units and places.</summary>
        /// <param name="value">The angle.</param>
        /// <returns>The words.</returns>
        public static string AngleToString(double value) => AngleToString(value, AngularUnitFormat.Current, -1);

        /// <summary>Writes an angle in radians, counted from ANGBASE.</summary>
        /// <param name="value">The angle.</param>
        /// <param name="units">The units; <see cref="AngularUnitFormat.Current"/> the drawing's.</param>
        /// <param name="precision">The places; -1 the drawing's.</param>
        /// <returns>The words.</returns>
        public static string AngleToString(double value, AngularUnitFormat units, int precision)
        {
            DxfDatabase drawing = Current;
            return LispUnits.Angtos(
                value,
                Mode(units, drawing),
                Places(precision, drawing.Auprec),
                drawing.Dimzin,
                drawing.Angbase,
                drawing.Angdir,
                drawing.Unitmode != 0
            );
        }

        /// <summary>Writes an angle in radians as it is, in the drawing's units and places.</summary>
        /// <param name="value">The angle.</param>
        /// <returns>The words.</returns>
        public static string RawAngleToString(double value) => RawAngleToString(value, AngularUnitFormat.Current, -1);

        /// <summary>Writes an angle in radians as it is: -1 is "-57" degrees, not "303".</summary>
        /// <param name="value">The angle.</param>
        /// <param name="units">The units; <see cref="AngularUnitFormat.Current"/> the drawing's.</param>
        /// <param name="precision">The places; -1 the drawing's.</param>
        /// <returns>The words.</returns>
        public static string RawAngleToString(double value, AngularUnitFormat units, int precision)
        {
            DxfDatabase drawing = Current;
            return LispUnits.RawAngtos(
                value,
                Mode(units, drawing),
                Places(precision, drawing.Auprec),
                drawing.Dimzin,
                drawing.Unitmode != 0
            );
        }

        /// <summary>Reads an angle in the drawing's units, counted from ANGBASE, as radians from nought up to a turn.</summary>
        /// <param name="value">The words.</param>
        /// <returns>The angle; words that are none are eInvalidInput.</returns>
        public static double StringToAngle(string value) => StringToAngle(value, AngularUnitFormat.Current);

        /// <summary>Reads an angle counted from ANGBASE, as radians from nought up to a turn.</summary>
        /// <param name="value">The words.</param>
        /// <param name="units">The units; <see cref="AngularUnitFormat.Current"/> the drawing's.</param>
        /// <returns>The angle; words that are none are eInvalidInput.</returns>
        public static double StringToAngle(string value, AngularUnitFormat units) =>
            LispUnits.Turn(StringToRawAngle(value, units));

        /// <summary>Reads an angle in the drawing's units as radians, not brought into one turn.</summary>
        /// <param name="value">The words.</param>
        /// <returns>The angle; words that are none are eInvalidInput.</returns>
        public static double StringToRawAngle(string value) => StringToRawAngle(value, AngularUnitFormat.Current);

        /// <summary>
        /// Reads an angle as radians, ANGBASE and ANGDIR taken, not brought into one turn: "-90" is -1.5708.
        /// </summary>
        /// <param name="value">The words.</param>
        /// <param name="units">The units; <see cref="AngularUnitFormat.Current"/> the drawing's.</param>
        /// <returns>The angle; words that are none are eInvalidInput.</returns>
        public static double StringToRawAngle(string value, AngularUnitFormat units)
        {
            DxfDatabase drawing = Current;
            double radians = Read(value ?? string.Empty, Mode(units, drawing));
            return CadUnits.ToDirection(radians, drawing.Angbase, drawing.Angdir);
        }

        // As angtof reads it, but for what AutoCAD 2021's Converter does otherwise: "<45" is 45 in the units asked and
        // "<<45" 45 degrees; one or two signs may stand before the rest ("- -1" is 1); a number, with or without g, is
        // multiplied by the radians of one degree or grad (1.5 is one step above 1.5*pi/180); and minutes and seconds
        // stand without degrees (18" is 18 seconds).
        private static double Read(string value, int mode)
        {
            string text = value.Trim();

            if (text.StartsWith("<<", StringComparison.Ordinal))
            {
                (text, mode) = (text.Substring(2), 0);
            }
            else if (text.StartsWith('<'))
            {
                text = text.Substring(1);
            }

            text = text.Trim();
            bool negative = false;

            for (int sign = 0; sign < 2 && Signed(text); sign++)
            {
                negative ^= text[0] == '-';
                text = text.Substring(1).TrimStart();
            }

            double radians = Signed(text) ? throw Refused() : Unsigned(text, mode);
            return negative ? -radians : radians;
        }

        private static bool Signed(string text) => text.StartsWith('-') || text.StartsWith('+');

        private static double Unsigned(string text, int mode)
        {
            bool grads = text.EndsWith("g", StringComparison.OrdinalIgnoreCase);

            if (mode != 3 || grads)
            {
                if (CadUnits.TryReal(grads ? text.Substring(0, text.Length - 1) : text, out double number))
                {
                    return number * (grads || mode == 2 ? Math.PI / 200.0 : Math.PI / 180.0);
                }
            }

            if (CadUnits.TryAngle(text, mode, out double radians))
            {
                return radians;
            }

            if ((text.EndsWith('\'') || text.EndsWith('"')) && CadUnits.TryAngle("0d" + text, 0, out radians))
            {
                return radians;
            }

            throw Refused();
        }

        private static int Mode(DistanceUnitFormat units, DxfDatabase drawing)
        {
            if (units == DistanceUnitFormat.Current)
            {
                return drawing.Lunits >= 1 && drawing.Lunits <= 5 ? drawing.Lunits : 2;
            }

            return Enum.IsDefined(units) ? (int)units : throw Refused();
        }

        private static int Mode(AngularUnitFormat units, DxfDatabase drawing)
        {
            if (units == AngularUnitFormat.Current)
            {
                return drawing.Aunits >= 0 && drawing.Aunits <= 4 ? drawing.Aunits : 0;
            }

            return Enum.IsDefined(units) ? (int)units : throw Refused();
        }

        private static int Places(int precision, int drawing)
        {
            if (precision == -1)
            {
                return Math.Max(0, drawing);
            }

            // AutoCAD 2021 takes every other number below nought as no places.
            return Math.Max(0, precision);
        }

        private static Exception Refused() => new Exception(ErrorStatus.InvalidInput);
    }
}

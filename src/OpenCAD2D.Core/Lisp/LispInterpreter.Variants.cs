using System.Collections.Generic;
using System.Globalization;

namespace OpenCAD2D.Lisp
{
    /// <summary>
    /// The variants and safearrays of ActiveX, what <c>(vl-load-com)</c> brings besides the objects: <c>vlax-make-variant</c>,
    /// <c>vlax-variant-*</c>, <c>vlax-make-safearray</c>, <c>vlax-safearray-*</c>, <c>vlax-3d-point</c>, <c>vlax-tmatrix</c>, the
    /// old names <c>variant-value</c> and <c>safearray-value</c>, and the <c>vlax-vb*</c> constants. Measured in AutoCAD 2021's
    /// accoreconsole (probes a2, a3, a4), which has them although it has no objects.
    /// </summary>
    public sealed partial class LispInterpreter
    {
        /// <summary>The most elements <c>vlax-make-safearray</c> makes, so that a bound typed by mistake cannot fill the memory.</summary>
        private const long MaxSafeArrayItems = 1 << 24;

        partial void RegisterVariants() => OnLoadCom(DefineVariants);

        private void DefineVariants()
        {
            LispBuiltin makeVariant = Define("VLAX-MAKE-VARIANT", 0, 2, MakeVariant);
            LispBuiltin variantValue = Define("VLAX-VARIANT-VALUE", 1, 1, a => VariantValue(Variant(a[0])));
            LispBuiltin variantType = Define("VLAX-VARIANT-TYPE", 1, 1, a => Variant(a[0]).Type);
            Define("VLAX-VARIANT-CHANGE-TYPE", 2, 2, VariantChangeType);
            LispBuiltin makeSafeArray = Define("VLAX-MAKE-SAFEARRAY", 2, -1, MakeSafeArray);
            Define("VLAX-SAFEARRAY-FILL", 2, 2, SafeArrayFill);
            LispBuiltin safeArrayList = Define("VLAX-SAFEARRAY->LIST", 1, 1, a => SafeArrayToList(SafeArray(a[0])));
            LispBuiltin getElement = Define("VLAX-SAFEARRAY-GET-ELEMENT", 2, -1, SafeArrayGetElement);
            LispBuiltin putElement = Define("VLAX-SAFEARRAY-PUT-ELEMENT", 3, -1, SafeArrayPutElement);
            LispBuiltin getDim = Define("VLAX-SAFEARRAY-GET-DIM", 1, 1, a => SafeArray(a[0]).Rank);
            LispBuiltin getLowerBound = Define("VLAX-SAFEARRAY-GET-L-BOUND", 2, 2, a => BoundOf(a, upper: false));
            LispBuiltin getUpperBound = Define("VLAX-SAFEARRAY-GET-U-BOUND", 2, 2, a => BoundOf(a, upper: true));
            LispBuiltin safeArrayType = Define("VLAX-SAFEARRAY-TYPE", 1, 1, a => SafeArray(a[0]).ElementType);
            Define("VLAX-3D-POINT", 1, 3, Point3D);
            Define("VLAX-TMATRIX", 1, 1, TransformMatrix);

            // The old names do what the vlax- ones do, but each is a SUBR of its own, as AutoCAD 2021 has them (a2, probe s1 of
            // the SUBR print names): it prints in lower case, (eq variant-type vlax-variant-type) is nil, and so is (eq variant-value
            // safearray-value). Also the older names of the rest, which AutoCAD 2021 has after the load (probe g12): variant,
            // variant-type, safearray and safearray-get-dim, -get-l-bound, -get-u-bound, -get-element, -put-element and -type.
            // variant and safearray are the symbols the types print as, which stay lower case.
            DefineOldName("VARIANT-VALUE", variantValue);
            DefineOldName("SAFEARRAY-VALUE", safeArrayList);
            DefineOldName("VARIANT", makeVariant);
            DefineOldName("VARIANT-TYPE", variantType);
            DefineOldName("SAFEARRAY", makeSafeArray);
            DefineOldName("SAFEARRAY-GET-DIM", getDim);
            DefineOldName("SAFEARRAY-GET-L-BOUND", getLowerBound);
            DefineOldName("SAFEARRAY-GET-U-BOUND", getUpperBound);
            DefineOldName("SAFEARRAY-GET-ELEMENT", getElement);
            DefineOldName("SAFEARRAY-PUT-ELEMENT", putElement);
            DefineOldName("SAFEARRAY-TYPE", safeArrayType);

            // Ordinary symbols: a routine may set one (a4: (setq vlax-vbDouble 99) changes it).
            Intern("VLAX-VBEMPTY").Value = 0;
            Intern("VLAX-VBNULL").Value = 1;
            Intern("VLAX-VBINTEGER").Value = 2;
            Intern("VLAX-VBLONG").Value = 3;
            Intern("VLAX-VBSINGLE").Value = 4;
            Intern("VLAX-VBDOUBLE").Value = 5;
            Intern("VLAX-VBSTRING").Value = 8;
            Intern("VLAX-VBOBJECT").Value = 9;
            Intern("VLAX-VBBOOLEAN").Value = 11;
            Intern("VLAX-VBVARIANT").Value = 12;
            Intern("VLAX-VBARRAY").Value = 8192;
        }

        /// <summary>
        /// Defines an old name of a function: a built-in of its own that does what the function does and prints in lower case
        /// (<c>#&lt;SUBR @... variant-type&gt;</c>), so <c>(eq variant-type vlax-variant-type)</c> is nil as in AutoCAD 2021.
        /// </summary>
        /// <param name="name">The name, in upper case.</param>
        /// <param name="function">The function the name stands for.</param>
        private void DefineOldName(string name, LispBuiltin function) =>
            Intern(name).Value = new LispBuiltin(
                name.ToLowerInvariant(),
                function.Min,
                function.Max,
                function.Implementation
            );

        #region Arguments and values

        private static LispVariant Variant(object value) => value as LispVariant ?? throw TypeError("variantp", value);

        private static LispSafeArray SafeArray(object value) =>
            value as LispSafeArray ?? throw TypeError("safearrayp", value);

        private static LispException NoCoercion(object value) =>
            new LispException("lisp value has no coercion to VARIANT with this type:  " + Print(value, true));

        private static LispException InvalidIndex() =>
            new LispException("ActiveX Server returned an error: Invalid index");

        /// <summary>The symbol <c>:vlax-true</c> or <c>:vlax-false</c>: what a Boolean reads as.</summary>
        private object VlaxBoolean(bool value) => Intern(value ? ":VLAX-TRUE" : ":VLAX-FALSE");

        private bool IsTrueSymbol(object value) =>
            ReferenceEquals(value, _true) || ReferenceEquals(value, Intern(":VLAX-TRUE"));

        private bool IsFalseSymbol(object value) => ReferenceEquals(value, Intern(":VLAX-FALSE"));

        /// <summary>A value of the interpreter as the scalar a variant keeps: an int, a double, a string, a bool.</summary>
        private bool TryScalar(object value, out object scalar)
        {
            scalar = value;

            switch (value)
            {
                case null:
                case int _:
                case double _:
                case string _:
                    return true;
            }

            if (IsTrueSymbol(value))
            {
                scalar = true;
                return true;
            }

            if (IsFalseSymbol(value))
            {
                scalar = false;
                return true;
            }

            return false;
        }

        /// <summary>The variant a value makes with no type given (a2, a3): an integer 3, a real 5, a string 8, nil 0, true and false 11.</summary>
        private LispVariant VariantOfValue(object value)
        {
            switch (value)
            {
                case null:
                    return LispVariantConversion.Scalar(0, null);
                case int i:
                    return LispVariantConversion.Scalar(3, i);
                case double d:
                    return LispVariantConversion.Scalar(5, d);
                case string s:
                    return LispVariantConversion.Scalar(8, s);
                case LispVariant variant:
                    return variant.Copy();
                case LispSafeArray array:
                    return LispVariant.OfArray(array);
                case LispVlaObject _:
                    return LispVariantConversion.Scalar(9, value);
            }

            if (IsTrueSymbol(value))
            {
                return LispVariantConversion.Scalar(11, true);
            }

            if (IsFalseSymbol(value))
            {
                return LispVariantConversion.Scalar(11, false);
            }

            throw NoCoercion(value);
        }

        /// <summary>What a variant holds as a value of the interpreter: a Boolean as <c>:vlax-true</c> or <c>:vlax-false</c>.</summary>
        private object VariantValue(LispVariant variant)
        {
            switch (variant.Type)
            {
                case 2:
                case 3:
                case 4:
                case 5:
                case 8:
                case 9:
                    return variant.Value;
                case 11:
                    return VlaxBoolean((bool)variant.Value);
                default:
                    return variant.Type >= 8192 ? variant.Value : null;
            }
        }

        /// <summary>An element of a safearray as a value of the interpreter.</summary>
        private object ItemValue(object item) => item is bool flag ? VlaxBoolean(flag) : item;

        #endregion

        #region Variants

        private object MakeVariant(object[] a)
        {
            object value = a.Length > 0 ? a[0] : null;

            if (a.Length < 2)
            {
                return VariantOfValue(value);
            }

            int type = Int(a[1]);
            LispVariant source = VariantOfValue(value);
            return LispVariantConversion.TryChangeType(source, type, out LispVariant converted)
                ? converted
                : throw NoCoercion(value);
        }

        private object VariantChangeType(object[] a)
        {
            LispVariant variant = Variant(a[0]);
            int target = Int(a[1]);
            return LispVariantConversion.TryChangeType(variant, target, out LispVariant converted) ? converted : null;
        }

        #endregion

        #region Safearrays

        private object MakeSafeArray(object[] a)
        {
            int type = Int(a[0]);
            int rank = a.Length - 1;
            var lower = new int[rank];
            var upper = new int[rank];
            long count = 1;

            for (int i = 0; i < rank; i++)
            {
                if (!(a[i + 1] is LispCons pair))
                {
                    throw new LispException("Array specification (bounds) is not a dotted pair.");
                }

                lower[i] = Int(pair.Car);
                upper[i] = Int(pair.Cdr);

                if (upper[i] < lower[i])
                {
                    throw new LispException("Upper bound in SAFEARRAYBOUND occurred to be less than lower.");
                }

                count *= (long)upper[i] - lower[i] + 1;

                if (count > MaxSafeArrayItems)
                {
                    throw new LispException("ActiveX Server returned an error: Out of memory");
                }
            }

            return new LispSafeArray(type, lower, upper);
        }

        /// <summary>The value an item takes for the element type of its array (a3: 1.6 into integers is 2, 1 into strings is "1").</summary>
        private object ItemFor(int elementType, object value)
        {
            switch (elementType)
            {
                case 12:
                    return VariantOfValue(value);
                case 9:
                    return value is LispVlaObject ? value : throw NoCoercion(value);
                case 2:
                case 3:
                case 4:
                case 5:
                case 8:
                case 11:
                    break;
                default:
                    throw NoCoercion(value);
            }

            if (value is LispVariant variant)
            {
                return LispVariantConversion.TryChangeType(variant, elementType, out LispVariant converted)
                    ? converted.Value
                    : throw NoCoercion(value);
            }

            if (
                !TryScalar(value, out object scalar)
                || !LispVariantConversion.TryConvert(scalar, elementType, out object item)
            )
            {
                throw NoCoercion(value);
            }

            return item;
        }

        private object SafeArrayFill(object[] a)
        {
            LispSafeArray array = SafeArray(a[0]);
            var flat = new List<object>();

            if (!Flatten(array, 0, a[1], flat) || flat.Count != array.Items.Length)
            {
                throw new LispException(
                    "vlax-safearray-fill failed.  Invalid initialization list. "
                        + Print(array, true)
                        + " "
                        + Print(a[1], true)
                );
            }

            var converted = new object[flat.Count];

            for (int i = 0; i < converted.Length; i++)
            {
                converted[i] = ItemFor(array.ElementType, flat[i]);
            }

            converted.CopyTo(array.Items, 0);
            return array;
        }

        /// <summary>Walks a nested list that has to fit the dimensions of an array exactly, one level a dimension.</summary>
        private static bool Flatten(LispSafeArray array, int dimension, object list, List<object> flat)
        {
            if (list != null && !(list is LispCons))
            {
                return false;
            }

            List<object> items = ItemsOf(list);
            int size = array.Upper[dimension] - array.Lower[dimension] + 1;

            if (items.Count != size)
            {
                return false;
            }

            if (dimension == array.Rank - 1)
            {
                flat.AddRange(items);
                return true;
            }

            for (int i = 0; i < items.Count; i++)
            {
                if (!Flatten(array, dimension + 1, items[i], flat))
                {
                    return false;
                }
            }

            return true;
        }

        private object SafeArrayToList(LispSafeArray array)
        {
            if (array.Items.Length == 0)
            {
                throw InvalidIndex();
            }

            return array.ToList(ItemValue);
        }

        /// <summary>The place of an element in <see cref="LispSafeArray.Items"/>, from one index per dimension.</summary>
        private static int OffsetOf(LispSafeArray array, object[] a, string wrongCountError, int first, int count)
        {
            if (count != array.Rank)
            {
                throw new LispException(wrongCountError);
            }

            long offset = 0;

            for (int d = 0; d < count; d++)
            {
                int index = Int(a[first + d]);

                if (index < array.Lower[d] || index > array.Upper[d])
                {
                    throw InvalidIndex();
                }

                offset = offset * ((long)array.Upper[d] - array.Lower[d] + 1) + (index - array.Lower[d]);
            }

            return (int)offset;
        }

        private object SafeArrayGetElement(object[] a)
        {
            LispSafeArray array = SafeArray(a[0]);
            int count = a.Length - 1;
            string error =
                "safearray-get-element failed. Wrong count of indexes: " + count.ToString(CultureInfo.InvariantCulture);
            return ItemValue(array.Items[OffsetOf(array, a, error, 1, count)]);
        }

        private object SafeArrayPutElement(object[] a)
        {
            LispSafeArray array = SafeArray(a[0]);
            int offset = OffsetOf(array, a, "Illegal count of array indices. ", 1, a.Length - 2);
            object value = a[a.Length - 1];
            array.Items[offset] = ItemFor(array.ElementType, value);
            return value;
        }

        private static object BoundOf(object[] a, bool upper)
        {
            LispSafeArray array = SafeArray(a[0]);
            int dimension = Int(a[1]);

            if (dimension < 1 || dimension > array.Rank)
            {
                throw InvalidIndex();
            }

            return upper ? array.Upper[dimension - 1] : array.Lower[dimension - 1];
        }

        #endregion

        #region Points and matrices

        private object Point3D(object[] a)
        {
            var values = new double[3];

            if (a.Length == 1)
            {
                if (!(a[0] is LispCons))
                {
                    throw new LispException("bad 3D point: " + Print(a[0], true));
                }

                List<object> items = ItemsOf(a[0]);

                if (items.Count < 2 || items.Count > 3)
                {
                    throw new LispException("bad 3D point list: " + Print(a[0], true));
                }

                for (int i = 0; i < items.Count; i++)
                {
                    values[i] = ToDouble(Number(items[i]));
                }
            }
            else
            {
                for (int i = 0; i < a.Length; i++)
                {
                    values[i] = ToDouble(Number(a[i]));
                }
            }

            return LispVariant.Point(values[0], values[1], values[2]);
        }

        private object TransformMatrix(object[] a)
        {
            List<object> rows = ListArgument(a[0]);

            if (rows.Count != 4)
            {
                throw BadMatrix(a[0]);
            }

            var matrix = new LispSafeArray(5, new[] { 0, 0 }, new[] { 3, 3 });

            for (int r = 0; r < 4; r++)
            {
                List<object> cells = ListArgument(rows[r]);

                if (cells.Count != 4)
                {
                    throw BadMatrix(a[0]);
                }

                for (int c = 0; c < 4; c++)
                {
                    matrix.Items[r * 4 + c] = ToDouble(Number(cells[c]));
                }
            }

            return LispVariant.OfArray(matrix);
        }

        private static LispException BadMatrix(object list) =>
            new LispException("bad transform matrix list: " + Print(list, true));

        #endregion
    }
}

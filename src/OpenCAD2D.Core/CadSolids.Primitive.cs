using System;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    // The primitive a 3DSOLID was made as and is still, for Properties, setpropertyvalue and dumpallproperties.
    internal static partial class CadSolids
    {
        /// <summary>One size of a primitive: AutoCAD 2021's name of it and the label of its row.</summary>
        internal sealed class Size
        {
            internal Size(
                string name,
                string label,
                Func<DxfSolidPrimitive, double> get,
                Action<DxfSolidPrimitive, double> set
            )
            {
                Name = name;
                Label = label;
                Get = get;
                Set = set;
            }

            internal string Name { get; }

            internal string Label { get; }

            /// <summary>The size; NaN where the kind has it not.</summary>
            internal Func<DxfSolidPrimitive, double> Get { get; }

            internal Action<DxfSolidPrimitive, double> Set { get; }
        }

        /// <summary>The sizes of a primitive, in the order of the rows.</summary>
        internal static readonly Size[] Sizes =
        {
            new Size(
                CadTexts.Get("cmd.solids.length"),
                CadTexts.Get("cmd.solids.length"),
                p => p.Length,
                (p, v) => p.Length = v
            ),
            new Size(
                CadTexts.Get("cmd.solids.width"),
                CadTexts.Get("cmd.solids.width"),
                p => p.Width,
                (p, v) => p.Width = v
            ),
            new Size(
                CadTexts.Get("cmd.solids.radius"),
                CadTexts.Get("cmd.solids.radius"),
                p => p.Radius,
                (p, v) => p.Radius = v
            ),
            new Size(
                "BaseRadius",
                CadTexts.Get("cmd.solids.base-radius"),
                p => p.BaseRadius,
                (p, v) => p.BaseRadius = v
            ),
            new Size("TopRadius", CadTexts.Get("cmd.solids.top-radius"), p => p.TopRadius, (p, v) => p.TopRadius = v),
            new Size(
                CadTexts.Get("cmd.solids.height"),
                CadTexts.Get("cmd.solids.height"),
                p => p.Height,
                (p, v) => p.Height = v
            ),
            new Size(
                "TorusRadius",
                CadTexts.Get("cmd.solids.torus-radius"),
                p => p.TorusRadius,
                (p, v) => p.TorusRadius = v
            ),
            new Size(
                "TubeRadius",
                CadTexts.Get("cmd.solids.tube-radius"),
                p => p.TubeRadius,
                (p, v) => p.TubeRadius = v
            ),
        };

        /// <summary>The primitive of a 3DSOLID; null for any other body, or one whose history cannot be read.</summary>
        internal static DxfSolidPrimitive PrimitiveOf(DxfUnknownEntity body)
        {
            try
            {
                return body.GetSolidPrimitive();
            }
            catch (Exception)
            {
                return null;
            }
        }

        /// <summary>Changes the primitive of a solid, which makes its body again where it stands.</summary>
        internal static void ChangePrimitive(DxfUnknownEntity body, Action<DxfSolidPrimitive> change)
        {
            DxfSolidPrimitive primitive = body.GetSolidPrimitive()
                ?? throw new InvalidOperationException("The solid is no primitive."); // not translated: for programmers (D9)
            change(primitive);
            body.SetSolidPrimitive(primitive);
        }

        /// <summary>
        /// How a row of a primitive is set: the change for the label and text, null where the kind has no such row; with what
        /// AutoCAD says where it refuses the number.
        /// </summary>
        internal static Action<DxfSolidPrimitive> RowChange(
            DxfSolidPrimitive primitive,
            string label,
            string text,
            bool number,
            double v,
            out string error
        )
        {
            error = null;
            Action<DxfSolidPrimitive> change = null;

            if (label == "Show History" || label == "Record History")
            {
                bool yes = string.Equals(text, CadPropertyRow.YesText, StringComparison.OrdinalIgnoreCase);
                error =
                    yes || string.Equals(text, CadPropertyRow.NoText, StringComparison.OrdinalIgnoreCase)
                        ? null
                        : CadTexts.Format("error.solids.is-yes-or-no", label);
                return label == "Show History" ? p => p.ShowHistory = yes : p => p.RecordHistory = yes;
            }

            if (label == "Position X" || label == "Position Y" || label == "Position Z")
            {
                char axis = label[label.Length - 1];
                change = p =>
                {
                    GeoPoint3 at = p.SolidPosition;
                    p.SolidPosition = new GeoPoint3(
                        axis == 'X' ? v : at.X,
                        axis == 'Y' ? v : at.Y,
                        axis == 'Z' ? v : at.Z
                    );
                };
            }
            else if (label == "Sides" && primitive.Sides > 0)
            {
                error =
                    number && v == Math.Floor(v) && v >= 3 && v <= 64
                        ? null
                        : CadTexts.Get("error.solids.value-must-be-between-3-and");
                return p => p.Sides = (int)v;
            }
            else
            {
                Size size = Array.Find(Sizes, s => s.Label == label);

                if (size == null || double.IsNaN(size.Get(primitive)))
                {
                    return null;
                }

                change = p => size.Set(p, v);
            }

            if (!number)
            {
                error = CadTexts.Format("error.solids.is-a-number", label);
                return change;
            }

            // The primitive read here is a copy of the history: setting it asks the library whether AutoCAD takes the number.
            try
            {
                change(primitive);
            }
            catch (ArgumentOutOfRangeException)
            {
                error =
                    label == "Height"
                        ? CadTexts.Get("error.solids.value-must-be-nonzero")
                        : CadTexts.Get("error.solids.value-must-be-positive-and-nonzero");
            }

            return change;
        }
    }
}

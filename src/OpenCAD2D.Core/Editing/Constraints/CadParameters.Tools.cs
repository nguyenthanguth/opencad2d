using System;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    // The parameters of any space, for a tool of OpenCAD2D.Mgd: the palette and -PARAMETERS work on the space shown.
    public static partial class CadParameters
    {
        /// <summary>The space whose network lists a variable, and the parameter it holds; null where no space does.</summary>
        internal static (CadSpace Space, CadConstraints.Work Work, CadParameter Parameter) Find(
            CadDocument document,
            string handle
        )
        {
            foreach (CadSpace space in document.Spaces)
            {
                if (CadConstraintStore.NetworkOf(space.Block) == null)
                {
                    continue;
                }

                CadConstraints.Work work = CadConstraints.Open(document, space);
                CadParameter found = work.Set.Parameters.Find(p =>
                    string.Equals(p.Source, handle, StringComparison.OrdinalIgnoreCase)
                );

                if (found != null)
                {
                    return (space, work, found);
                }
            }

            return (null, null, null);
        }

        /// <summary>
        /// The variable a record of the drawing holds: the parameter, and whether its value is written as a whole number (90)
        /// rather than a real one (40). Null for any other object.
        /// </summary>
        internal static (CadParameter Parameter, bool Whole)? VariableOf(DxfDBObject found) =>
            CadConstraintStore.VariableOf(found);

        /// <summary>
        /// What an expression would come to as the parameter's, the drawing left as it is: null and the reason where it cannot
        /// be worked out. The set of <paramref name="work"/> takes the expression.
        /// </summary>
        internal static double? Try(CadConstraints.Work work, CadParameter parameter, string expression, out string why)
        {
            parameter.Expression = expression;
            return CadConstraints.Evaluate(work.Set, out why) ? parameter.Value : (double?)null;
        }

        /// <summary>Whether a value an expression came to is kept as a whole number.</summary>
        internal static bool IsWhole(double value, string expression) => CadConstraintStore.IsWhole(value, expression);

        /// <summary>Gives a variable a new expression, as <see cref="Edit"/> does in the space shown.</summary>
        internal static CadEditResult EditOf(CadDocument document, string handle, string expression)
        {
            (_, CadConstraints.Work work, CadParameter parameter) = Find(document, handle);

            if (parameter == null || work.Set.Refusal != null)
            {
                return CadEditResult.Refuse(
                    work?.Set.Refusal ?? CadTexts.Get("error.parameters.there-is-no-such-parameter")
                );
            }

            string old = parameter.Expression;
            double oldValue = parameter.Value;
            return Try(work, parameter, expression, out string why) == null
                ? CadEditResult.Refuse(why)
                : Finish(document, work, parameter, old, oldValue);
        }

        /// <summary>Renames a variable, as <see cref="Rename"/> does in the space shown.</summary>
        internal static CadEditResult RenameOf(CadDocument document, string handle, string newName)
        {
            (_, CadConstraints.Work work, CadParameter parameter) = Find(document, handle);

            return parameter == null || work.Set.Refusal != null
                ? CadEditResult.Refuse(work?.Set.Refusal ?? CadTexts.Get("error.parameters.there-is-no-such-parameter"))
                : Renaming(document, work, parameter, newName);
        }
    }
}

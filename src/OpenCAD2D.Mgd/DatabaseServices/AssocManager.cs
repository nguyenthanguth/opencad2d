using System;

namespace OpenCAD2D.DatabaseServices
{
    /// <summary>
    /// What hears an evaluation of associative objects, as AutoCAD's <c>AssocEvaluationCallback</c>. Nothing is evaluated
    /// later here, so none is ever called: a tool passes null.
    /// </summary>
    public abstract class AssocEvaluationCallback
    {
        private protected AssocEvaluationCallback() { }
    }

    /// <summary>
    /// The evaluation of associative objects, as AutoCAD's <c>AssocManager</c>. An array and a parameter are worked out
    /// as they are written here; a geometric constraint a tool adds waits for the evaluation.
    /// </summary>
    public static class AssocManager
    {
        /// <summary>
        /// Evaluates the drawing's associative objects: the geometric constraints a tool added since the last evaluation move
        /// their objects, as in AutoCAD 2021. The rest is worked out as it is written: an array of 3 columns has its items as
        /// soon as <see cref="AssocArray.CreateArray"/> returns, where AutoCAD 2021 makes them here.
        /// </summary>
        /// <param name="database">The drawing.</param>
        /// <param name="callback">Never called.</param>
        /// <param name="callbackOrder">Ignored.</param>
        /// <returns>True, as AutoCAD 2021 gives.</returns>
        public static bool EvaluateTopLevelNetwork(
            Database database,
            AssocEvaluationCallback callback,
            int callbackOrder
        )
        {
            ArgumentNullException.ThrowIfNull(database);
            database.EvaluateConstraints();
            return true;
        }
    }
}

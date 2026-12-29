using System;
using OpenCAD2D.Runtime;
using Exception = OpenCAD2D.Runtime.Exception;

namespace OpenCAD2D.DatabaseServices
{
    /// <summary>
    /// A parameter of the constraints, as AutoCAD's <c>AssocVariable</c>: a name, an expression and the value it comes to.
    /// d1 given the expression 40 moves the line it measures to 40 long at once, where AutoCAD 2021 does so when the network
    /// is evaluated.
    /// </summary>
    public class AssocVariable : DBObject
    {
        // What AutoCAD 2021 says, and the numbers it throws for a name the expression does not know and for a ring.
        private const string Syntax = "Wrong syntax of expression";
        private const string Ring = "Cyclical expression cannot be evaluated.";
        private const ErrorStatus UnknownName = (ErrorStatus)20078;
        private const ErrorStatus Cyclical = (ErrorStatus)20080;

        internal AssocVariable(Database database, ulong handle)
            : base(database, handle) { }

        /// <summary>Gets the name, as d1 or width.</summary>
        public string Name => Read().Parameter.Name;

        /// <summary>Gets the expression, as typed.</summary>
        public string Expression => Read().Parameter.Expression;

        /// <summary>Gets what works the expression out: AutoCAD's own name of it.</summary>
        public string EvaluatorId
        {
            get
            {
                Read();
                return "AcDbCalc:1.0";
            }
        }

        /// <summary>
        /// Gets the value the drawing holds: one number, under group 90 where it is kept as a whole one and 40 where not.
        /// </summary>
        public ResultBuffer Value
        {
            get
            {
                (CadParameter parameter, bool whole) = Read();
                return new ResultBuffer(Typed(parameter.Value, whole));
            }
        }

        /// <summary>
        /// Gives a new expression: the value it comes to is worked out and the objects held by it move, at once.
        /// </summary>
        /// <param name="newExpression">The expression: a number, or one naming other parameters.</param>
        /// <param name="evaluatorId">Ignored.</param>
        /// <param name="checkForCyclicalDependencies">Ignored: a ring is refused always.</param>
        /// <param name="updateDependenciesOnReferencedSymbols">Ignored: they are kept always.</param>
        /// <param name="errorMessage">Why not, where refused; empty otherwise.</param>
        /// <param name="silentMode">Ignored.</param>
        /// <exception cref="Runtime.Exception">
        /// eInvalidInput for an expression that cannot be read or a value the constraints cannot be met at; 20078 for a name
        /// the drawing has not; 20080 for parameters that name one another in a ring.
        /// </exception>
        public void SetExpression(
            string newExpression,
            string evaluatorId,
            bool checkForCyclicalDependencies,
            bool updateDependenciesOnReferencedSymbols,
            ref string errorMessage,
            bool silentMode
        )
        {
            ArgumentNullException.ThrowIfNull(newExpression);
            RequireWrite();
            Judge(null, newExpression, ref errorMessage);
            CadEditResult done = Home.ParameterEdit(document =>
                CadParameters.EditOf(document, Dxf.Handle, newExpression)
            );

            if (!done.Succeeded)
            {
                errorMessage = done.Message;
                throw new Exception(ErrorStatus.InvalidInput, done.Message);
            }
        }

        /// <summary>Renames the parameter, in the expressions that name it and the words of its dimension too.</summary>
        /// <param name="newName">The name: letters, digits and underscores, not beginning with a digit.</param>
        /// <param name="updateReferencingExpressions">Ignored: they are updated always.</param>
        /// <exception cref="Runtime.Exception">
        /// eInvalidInput for a name a parameter cannot have; eDuplicateRecordName for another's name, which AutoCAD 2021
        /// takes: parameters are told by their names here.
        /// </exception>
        public void SetName(string newName, bool updateReferencingExpressions)
        {
            ArgumentNullException.ThrowIfNull(newName);
            RequireWrite();
            string name = Name;

            if (newName == name)
            {
                return;
            }

            (_, CadConstraints.Work work, _) = Home.Parameter(Dxf.Handle);
            CadParameter other = work?.Set.Parameter(newName);

            if (other != null && !string.Equals(other.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                throw new Exception(ErrorStatus.DuplicateRecordName);
            }

            CadEditResult done = Home.ParameterEdit(document => CadParameters.RenameOf(document, Dxf.Handle, newName));

            if (!done.Succeeded)
            {
                throw new Exception(ErrorStatus.InvalidInput, done.Message);
            }
        }

        /// <summary>Says whether an expression could be this parameter's, the drawing left as it is.</summary>
        /// <param name="nameToValidate">The name it would have.</param>
        /// <param name="expressionToValidate">The expression.</param>
        /// <param name="errorMessage">Why not, where refused; empty otherwise.</param>
        /// <exception cref="Runtime.Exception">eHandleExists for another parameter's name; else as <see cref="SetExpression"/>.</exception>
        public void ValidateNameAndExpression(
            string nameToValidate,
            string expressionToValidate,
            ref string errorMessage
        )
        {
            ArgumentNullException.ThrowIfNull(nameToValidate);
            ArgumentNullException.ThrowIfNull(expressionToValidate);
            Judge(nameToValidate, expressionToValidate, ref errorMessage);
        }

        /// <summary>Works the expression out as it stands.</summary>
        /// <param name="evaluatedExpressionValue">What it comes to.</param>
        /// <returns>Why it cannot be worked out; empty where it can.</returns>
        public string EvaluateExpression(ref ResultBuffer evaluatedExpressionValue)
        {
            (_, CadConstraints.Work work, CadParameter parameter) = Home.Parameter(Dxf.Handle);

            if (parameter == null)
            {
                throw new Exception(ErrorStatus.InvalidInput);
            }

            double? value = CadParameters.Try(work, parameter, parameter.Expression, out string why);
            evaluatedExpressionValue = value is { } number
                ? new ResultBuffer(Typed(number, CadParameters.IsWhole(number, parameter.Expression)))
                : null;
            return why ?? string.Empty;
        }

        private static TypedValue Typed(double value, bool whole) =>
            whole ? new TypedValue(90, (int)Math.Round(value)) : new TypedValue(40, value);

        // Refuses an expression as AutoCAD 2021 does.
        private void Judge(string name, string expression, ref string errorMessage)
        {
            (_, CadConstraints.Work work, CadParameter parameter) = Home.Parameter(Dxf.Handle);

            if (parameter == null)
            {
                throw new Exception(ErrorStatus.InvalidInput);
            }

            if (name != null && !CadConstraintExpression.IsName(name))
            {
                errorMessage = "Not a name a parameter can have.";
                throw new Exception(ErrorStatus.InvalidInput, errorMessage);
            }

            if (
                name != null
                && !string.Equals(name, parameter.Name, StringComparison.OrdinalIgnoreCase)
                && work.Set.Parameter(name) != null
            )
            {
                errorMessage = "There is a parameter " + name + " already.";
                throw new Exception(ErrorStatus.HandleExists, errorMessage);
            }

            foreach (string used in CadConstraintExpression.NamesIn(expression))
            {
                if (work.Set.Parameter(used) == null)
                {
                    errorMessage = "There is no parameter " + used + ".";
                    throw new Exception(UnknownName, errorMessage);
                }
            }

            // Nothing typed is no expression, though the value would stay.
            if (string.IsNullOrWhiteSpace(expression))
            {
                errorMessage = Syntax;
                throw new Exception(ErrorStatus.InvalidInput, errorMessage);
            }

            if (CadParameters.Try(work, parameter, expression, out string why) == null)
            {
                bool ring = why.Contains("in a ring", StringComparison.Ordinal);
                errorMessage = ring ? Ring : Syntax;
                throw new Exception(ring ? Cyclical : ErrorStatus.InvalidInput, errorMessage);
            }

            errorMessage = string.Empty;
        }

        private (CadParameter Parameter, bool Whole) Read() =>
            CadParameters.VariableOf(Dxf)
            ?? throw new Exception(ErrorStatus.InvalidInput, "The variable holds no number.");
    }
}

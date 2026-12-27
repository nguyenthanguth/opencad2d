using System;
using System.Collections.Generic;

namespace OpenCAD2D.Remote
{
    /// <summary>A drawing checked against a drawing standard, in the app.</summary>
    public sealed partial class CadRemoteDocument
    {
        /// <summary>
        /// Asks of the drawing's CAD standards, its .dws files, as STANDARDS and CHECKSTANDARDS do, and answers with the report
        /// afterwards as JSON: the files, the problems with their numbers, recommended replacements and differences, and
        /// <c>fixed</c>, how many were fixed. The action is <c>report</c>; <c>associate</c>, the files of
        /// <paramref name="files"/> in place of those the drawing has; <c>fix</c>, the problem of a number with the replacement
        /// named, or the recommended one; <c>fix_all</c>, every recommended fix; <c>ignore</c> or <c>unignore</c>, a problem by its
        /// number of the report that lists the ignored ones.
        /// </summary>
        /// <param name="action">The action.</param>
        /// <param name="files">The .dws files of <c>associate</c>; null for none.</param>
        /// <param name="problem">The problem's number, from 1; 0 where the action takes none.</param>
        /// <param name="replacement">The replacement's name of <c>fix</c>; null for the recommended one.</param>
        /// <returns>The report as JSON.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the action is null.</exception>
        /// <exception cref="CadRemoteException">Thrown when the drawing is closed, or the action is refused.</exception>
        public string DwsStandards(
            string action,
            IEnumerable<string> files = null,
            int problem = 0,
            string replacement = null
        )
        {
            if (action == null)
            {
                throw new ArgumentNullException(nameof(action));
            }

            var paths = new JsonArray();

            foreach (string file in files ?? Array.Empty<string>())
            {
                paths.Add(file);
            }

            JsonObject answer = Ask(RemoteOps.CadStandards, request =>
                request
                    .Set("action", action)
                    .Set("files", paths)
                    .Set("number", (long)problem)
                    .Set("replacement", replacement)
            );
            JsonObject report = answer.GetObject("report")
                ?? throw new CadRemoteException("The app sent an incomplete CAD standards answer.");
            return RemoteJson.Write(report);
        }

        /// <summary>
        /// Checks the drawing against a drawing standard and scores it, as the app does: a score for each rule the standard runs, a
        /// total and the violations with their places. The standard is the text of a file of the schema
        /// <c>docs/schemas/opencad2d-standard-v1.schema.json</c>.
        /// </summary>
        /// <param name="standard">The JSON text of the standard.</param>
        /// <param name="modelScale">The paper length in millimetres of one unit of model space where model space is checked on its own (0.01 for 1:100 in millimetres); 0 for none.</param>
        /// <param name="tolerance">The tolerance of the comparisons in millimetres on paper; 0.001 is the library's.</param>
        /// <returns>The scores and the violations.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the standard is null.</exception>
        /// <exception cref="CadRemoteException">Thrown when the drawing is closed, or the standard is not one the app reads.</exception>
        public CadRemoteStandardResult CheckStandard(string standard, double modelScale, double tolerance)
        {
            if (standard == null)
            {
                throw new ArgumentNullException(nameof(standard));
            }

            Finite(nameof(modelScale), modelScale);
            Finite(nameof(tolerance), tolerance);

            JsonObject answer = Ask(RemoteOps.CheckStandard, request =>
                request.Set("standard", standard).Set("modelScale", modelScale).Set("tolerance", tolerance)
            );
            var rules = new List<CadRemoteRuleScore>();

            foreach (object each in answer.GetArray("rules"))
            {
                if (!(each is JsonObject rule))
                {
                    throw new CadRemoteException("The app sent an incomplete standard rule answer.");
                }

                rules.Add(
                    new CadRemoteRuleScore(
                        rule.GetString("rule"),
                        rule.GetDouble("score"),
                        rule.GetInt("subjects"),
                        rule.GetInt("offenders"),
                        rule.GetDouble("weight")
                    )
                );
            }

            var violations = new List<CadRemoteViolation>();

            foreach (object each in answer.GetArray("violations"))
            {
                if (!(each is JsonObject violation))
                {
                    throw new CadRemoteException("The app sent an incomplete standard violation answer.");
                }

                object rawBox = violation.Get("box");
                double[] box = null;

                if (rawBox != null)
                {
                    if (!(rawBox is JsonArray boxArray) || boxArray.Count != 4)
                    {
                        throw new CadRemoteException("The app sent a malformed violation box.");
                    }

                    box = NumbersOf(boxArray);
                }

                violations.Add(
                    new CadRemoteViolation(
                        violation.GetString("rule"),
                        violation.GetString("handle"),
                        violation.GetString("other"),
                        violation.GetString("space"),
                        violation.GetString("through"),
                        box,
                        violation.GetString("measured"),
                        violation.GetString("allowed"),
                        violation.GetDouble("value", double.NaN),
                        violation.GetDouble("limit", double.NaN)
                    )
                );
            }

            return new CadRemoteStandardResult(answer.GetString("name"), answer.GetDouble("total"), rules, violations);
        }
    }
}

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    // In the Block Editor the block's own parameters, constraint and user, are changed by the library, which keeps their
    // records and the block's geometry together.
    public static partial class CadParameters
    {
        // The block open in the Block Editor where the working space is its own; null elsewhere.
        private static DxfBlockTableRecord EditorBlock(CadDocument document)
        {
            CadBlockEditor editor = document?.BlockEditor;

            return
                editor == null
                || editor.IsCurrentDrawing
                || !ReferenceEquals(editor.Space, document.WorkingSpace)
                || CadDynamicBlockMaker.TooOld(document.Database) != null
                ? null
                : editor.Space.Block;
        }

        // The user parameters of the block open that the reader of the constraints passes over: texts, and all of a block
        // with no constraint.
        private static void AddTexts(CadDocument document, List<CadParameterRow> rows)
        {
            DxfBlockTableRecord block = EditorBlock(document);

            foreach (DxfBlockUserParameter user in block?.UserParameters ?? new DxfBlockUserParameter[0])
            {
                if (rows.Exists(r => string.Equals(r.Name, user.Name, StringComparison.OrdinalIgnoreCase)))
                {
                    continue;
                }

                string text = user.Value as string;
                rows.Add(
                    new CadParameterRow(
                        user.Name,
                        text ?? user.Expression,
                        text == null ? Convert.ToDouble(user.Value, CultureInfo.InvariantCulture) : 0.0,
                        true,
                        user.Type == DxfUserParameterType.Angle
                    )
                    {
                        Text = text,
                    }
                );
            }
        }

        private static DxfBlockConstraintParameter ConstraintOf(DxfBlockTableRecord block, string name) =>
            block.ConstraintParameters.FirstOrDefault(p =>
                string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)
            );

        private static DxfBlockUserParameter UserOf(DxfBlockTableRecord block, string name) =>
            block.UserParameters.FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));

        // Changes a parameter of the block open, one undo step; null where the name is none of the block's.
        private static CadEditResult OfBlock(
            CadDocument document,
            string name,
            Action<DxfBlockTableRecord, DxfBlockConstraintParameter> constraint,
            Action<DxfBlockTableRecord, DxfBlockUserParameter> user
        )
        {
            DxfBlockTableRecord open = EditorBlock(document);

            if (open == null || name == null || (ConstraintOf(open, name) == null && UserOf(open, name) == null))
            {
                return null;
            }

            return BlockEdit(document, name, block =>
            {
                if (ConstraintOf(block, name) is DxfBlockConstraintParameter measured)
                {
                    constraint(block, measured);
                }
                else
                {
                    user(block, UserOf(block, name));
                }
            });
        }

        private static CadEditResult BlockEdit(CadDocument document, string name, Action<DxfBlockTableRecord> change)
        {
            string blockName = document.BlockEditor.Name;
            var planned = new List<CadEditRecord>
            {
                new CadEditRecord(CadEditRecordKind.TableChanged, null, "Parameter " + name, null, null), // not translated: the name of an edit, read by programs
            };

            // The library leaves the DIMENSION of a constraint DIMCONSTRAINT made as it was drawn.
            planned.AddRange(CadConstraints.DimensionRecords(CadConstraints.Open(document, document.WorkingSpace)));

            return document.ApplyEdit("PARAMETERS", planned, s =>
            {
                try
                {
                    change(s.Database.BlockTable[blockName]);
                }
                catch (Exception exception)
                    when (exception is ArgumentException
                        || exception is InvalidOperationException
                        || exception is NotSupportedException
                    )
                {
                    throw new InvalidOperationException(CadBlockAuthoring.Readable(exception), exception);
                }

                CadConstraints.RedrawDimensions(document, document.WorkingSpace.Block);
            });
        }

        // Sets a user parameter's expression. A block with no constraint parameter gives the library no base point to keep,
        // and it refuses a length it could move either end of: the geometry is then moved here first, and the library asked
        // again. Only then, for what the library takes by itself keeps its way and its speed.
        private static void SetUser(
            CadDocument document,
            DxfBlockTableRecord block,
            DxfBlockUserParameter user,
            string expression
        )
        {
            try
            {
                block.SetUserParameter(user, user.Name, user.Description, expression);
            }
            catch (NotSupportedException) when (!block.ConstraintParameters.Any())
            {
                MoveToValue(document, block, user.Name, expression);
                block.SetUserParameter(user, user.Name, user.Description, expression);
            }
        }

        // Moves the geometry of a block to the new value of a user parameter. Each length keeps its first point and each
        // angle its first line, as AutoCAD 2021 kept them.
        private static void MoveToValue(CadDocument document, DxfBlockTableRecord block, string name, string expression)
        {
            DxfBlockConstraints constraints = DxfBlockConstraints.Of(block);
            CadConstraintSet set = CadConstraints.Open(document, document.WorkingSpace).Set;
            CadParameter parameter = set.Parameter(name);

            if (constraints == null || parameter == null || string.IsNullOrWhiteSpace(expression))
            {
                return;
            }

            parameter.Expression = expression;

            // What cannot be worked out, or a length of nought or less, is the library's to refuse, in its words.
            if (
                !CadConstraints.Evaluate(set, out _)
                || set.Dimensional.Exists(d =>
                    d.Kind != CadDimKind.Angular
                    && !d.IsReference
                    && !(set.Parameter(d.Name)?.Value > Tolerance.Default.EqualPoint)
                )
            )
            {
                return;
            }

            var given = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase)
            {
                [parameter.Name] = parameter.Value,
            };
            Dictionary<string, DxfEntity> own = block.ToDictionary(e => e.Handle, StringComparer.OrdinalIgnoreCase);
            DxfBlockConstraints.Solution solution = constraints.Solve(
                given,
                constraints.FirstPoints(),
                new[] { parameter.Name },
                constraints
            );

            if (solution != null)
            {
                solution.Write(own, null);
                solution.Write(own, own);
                constraints.Restate(own, given);
            }
        }
    }
}

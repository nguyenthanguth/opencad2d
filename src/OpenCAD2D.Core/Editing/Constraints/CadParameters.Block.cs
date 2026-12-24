using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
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

            return document.ApplyEdit(
                "PARAMETERS",
                new[] { new CadEditRecord(CadEditRecordKind.TableChanged, null, "Parameter " + name, null, null) },
                s =>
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
                }
            );
        }
    }
}

using System;
using System.Collections.Generic;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    /// <summary>
    /// BURST, the Express Tools command, as AutoCAD 2021's own does it (its source reads it): "Select objects:" for block
    /// references of the space worked in, each exploded as EXPLODE explodes it (associative arrays into their item source
    /// objects) but with its attributes kept as the TEXT (an attribute of several lines an MTEXT) of the value each shows,
    /// placed and looking as the attribute did, an invisible one too; a constant attribute of the block's definition becomes
    /// a TEXT of its value, a variable one's definition is left out (its value is the attribute's). What comes out on layer 0
    /// goes to the layer of the reference; what is ByBlock takes the reference's colour and linetype. A block of 3 lines and
    /// the attribute MARK of value B-12 comes out as 3 lines and the text B-12, on the layer of the reference. An external
    /// reference, a MINSERT, a non-uniformly scaled reference under EXPLMODE=0, a block that may not be exploded and the part
    /// of a model that owns it are passed over as EXPLODE passes them over, with the same counts and wording.
    /// </summary>
    internal static partial class CadCommands
    {
        private static IEnumerable<CadPrompt> Burst(CadCommandContext c)
        {
            foreach (
                CadPrompt prompt in c.SelectObjectsOf(CadTexts.Get("cmd.common.select-objects"), e =>
                    e is DxfBlockReference
                )
            )
            {
                yield return prompt;
            }

            var parts = new List<KeyValuePair<string, IReadOnlyList<DxfEntity>>>();
            var texts = new HashSet<DxfEntity>();
            int minserted = 0;
            int xrefs = 0;
            int nonUniform = 0;
            int couldNotExplode = 0;
            int refused = 0;

            foreach (string handle in c.Selected)
            {
                var insert = c.Document.FindEntity(handle) as DxfBlockReference;

                if (insert == null)
                {
                    continue;
                }

                if (insert is DxfMInsertBlock)
                {
                    minserted++;
                    continue;
                }

                if (insert.BlockTableRecord != null && insert.BlockTableRecord.IsFromExternalReference)
                {
                    xrefs++;
                    continue;
                }

                if (c.Document.Owners.GetEditRule(insert) != CadEditRule.Free)
                {
                    refused++;
                    continue;
                }

                if (BlockedByExplodeMode(c, insert))
                {
                    nonUniform++;
                    continue;
                }

                if (insert.BlockTableRecord != null && !insert.BlockTableRecord.Explodable)
                {
                    couldNotExplode++;
                    continue;
                }

                IReadOnlyList<DxfEntity> pieces = BurstPieces(c, insert, texts);

                if (pieces == null)
                {
                    refused++;
                    continue;
                }

                parts.Add(new KeyValuePair<string, IReadOnlyList<DxfEntity>>(handle, pieces));
            }

            WriteExplodeRefusals(c, minserted, xrefs, nonUniform, couldNotExplode, refused);

            if (parts.Count == 0)
            {
                yield break;
            }

            ApplyExplodedParts(
                c,
                parts,
                new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase),
                0,
                added: texts
            );
        }

        /// <summary>
        /// What a block reference bursts into: the texts of its attributes, then the pieces its block (or associative array)
        /// explodes into, a constant attribute definition made a text and a variable one left out, the look of the reference
        /// given to what is on layer 0 or ByBlock; null where the block cannot be exploded.
        /// </summary>
        private static IReadOnlyList<DxfEntity> BurstPieces(
            CadCommandContext c,
            DxfBlockReference insert,
            HashSet<DxfEntity> texts
        )
        {
            if (
                insert.BlockTableRecord != null
                && (insert.BlockTableRecord.IsFromExternalReference || !insert.BlockTableRecord.Explodable)
            )
            {
                return null;
            }

            if (LosesByExploding(c, insert))
            {
                return null;
            }

            IReadOnlyList<DxfEntity> exploded;

            if (CadArrays.Find(c.Database, insert) != null)
            {
                exploded = ExplodedArray(c, insert);

                if (exploded == null)
                {
                    return null;
                }
            }
            else
            {
                try
                {
                    exploded = insert.Explode();
                    CadTableEditor.ScaleStyledWords(insert, exploded);
                    exploded = CadConstructionGeometry.Exploded(insert, exploded);
                }
                catch (NotSupportedException)
                {
                    return null;
                }
                catch (InvalidOperationException)
                {
                    return null;
                }
                catch (ArgumentException)
                {
                    return null;
                }
            }

            var made = new List<DxfEntity>();

            foreach (DxfAttributeReference attribute in insert.AttributeCollection)
            {
                made.Add(TextOfAttribute(attribute));
            }

            texts.UnionWith(made);

            foreach (DxfEntity piece in exploded)
            {
                if (piece is DxfAttributeDefinition definition)
                {
                    if (definition.Constant)
                    {
                        DxfEntity constant = TextOfAttribute(definition);
                        texts.Add(constant);
                        made.Add(constant);
                    }

                    continue;
                }

                made.Add(piece);
            }

            CadLeaderNotes.PointToNone(made);

            foreach (DxfEntity piece in made)
            {
                if (string.Equals(piece.Layer, "0", StringComparison.Ordinal))
                {
                    piece.Layer = insert.Layer;
                }

                if (piece.Color.IsByBlock)
                {
                    piece.Color = insert.Color;
                }

                if (string.Equals(piece.Linetype, "ByBlock", StringComparison.OrdinalIgnoreCase))
                {
                    piece.Linetype = insert.Linetype;
                }
            }

            return made;
        }

        /// <summary>
        /// The TEXT an attribute becomes, with its words, place, height, turn, width factor, slant, style, justification, mirroring,
        /// normal, thickness and look; an attribute of several lines the MTEXT it holds, kept as it is.
        /// </summary>
        private static DxfEntity TextOfAttribute(DxfDBText attribute)
        {
            DxfMText lines = null;

            if (attribute is DxfAttributeReference reference && reference.IsMTextAttribute)
            {
                lines = reference.MTextAttribute;
            }
            else if (attribute is DxfAttributeDefinition definition && definition.IsMTextAttributeDefinition)
            {
                lines = definition.MTextAttributeDefinition;
            }

            if (lines != null)
            {
                var block = (DxfMText)lines.Clone();
                block.SetPropertiesFrom(attribute);
                return block;
            }

            var text = new DxfDBText();
            text.SetPropertiesFrom(attribute);
            // AutoCAD 2021 Express/burst.lsp ATT-TEXT entmakes TEXT from groups 8, 6, 38, 39, 62, 67, 210, 10, 40, 1,
            // 50, 41, 51, 7, 71, 72, 73, 11, 74 only (no 440 transparency or 370 lineweight), so both default to ByLayer.
            text.Transparency = DxfTransparency.ByLayer;
            text.LineWeight = DxfLineWeight.ByLayer;
            CopyLettering(attribute, text);
            return text;
        }

        /// <summary>
        /// Gives a text, an attribute or its definition the words of another and how they are written: where, how high and
        /// wide, turned, slanted, mirrored, in which style and how they are justified.
        /// </summary>
        private static void CopyLettering(DxfDBText from, DxfDBText to)
        {
            to.Normal = from.Normal;
            to.Thickness = from.Thickness;
            to.TextString = from.TextString;
            to.Position = from.Position;
            to.Height = from.Height;
            to.Rotation = from.Rotation;
            to.WidthFactor = from.WidthFactor;
            to.Oblique = from.Oblique;
            to.IsMirroredInX = from.IsMirroredInX;
            to.IsMirroredInY = from.IsMirroredInY;

            if (!string.IsNullOrEmpty(from.TextStyleName))
            {
                to.TextStyleName = from.TextStyleName;
            }

            if (!from.IsDefaultAlignment)
            {
                to.HorizontalMode = from.HorizontalMode;
                to.VerticalMode = from.VerticalMode;
                to.AlignmentPoint = from.AlignmentPoint;
            }
        }
    }
}

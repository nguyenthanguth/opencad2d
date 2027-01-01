using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// The block commands, in AutoCAD's words: BLOCK and -BLOCK, INSERT and -INSERT, WBLOCK and -WBLOCK, ATTDEF and -ATTDEF,
    /// EATTEDIT, ATTEDIT and -ATTEDIT, and BASE. A dialog of the window is asked through a request the command and the window
    /// share (<see cref="CadBlockDefinitionRequest"/> and the others); with no window the typed form runs. Each run is one
    /// undo step; WBLOCK's file, once written, is not taken back, as AutoCAD's.
    /// </summary>
    internal static partial class CadCommands
    {
        private static readonly string[] InsertKeywords = { "Basepoint", "Scale", "X", "Y", "Z", "Rotate" };

        private static readonly string[] InsertUniformKeywords = { "Basepoint", "Scale", "Rotate" };

        private static readonly string[] InsertKeywordsWithExplode =
        {
            "Basepoint",
            "Scale",
            "X",
            "Y",
            "Z",
            "Rotate",
            "Explode",
            "REpeat",
        };

        private static readonly string[] InsertUniformKeywordsWithExplode =
        {
            "Basepoint",
            "Scale",
            "Rotate",
            "Explode",
            "REpeat",
        };

        private static readonly KeyValuePair<string, DxfAttachmentPoint>[] Justifications =
        {
            new KeyValuePair<string, DxfAttachmentPoint>("Left", DxfAttachmentPoint.BaseLeft),
            new KeyValuePair<string, DxfAttachmentPoint>("Center", DxfAttachmentPoint.BaseCenter),
            new KeyValuePair<string, DxfAttachmentPoint>("Right", DxfAttachmentPoint.BaseRight),
            new KeyValuePair<string, DxfAttachmentPoint>("Middle", DxfAttachmentPoint.BaseMid),
            new KeyValuePair<string, DxfAttachmentPoint>("TL", DxfAttachmentPoint.TopLeft),
            new KeyValuePair<string, DxfAttachmentPoint>("TC", DxfAttachmentPoint.TopCenter),
            new KeyValuePair<string, DxfAttachmentPoint>("TR", DxfAttachmentPoint.TopRight),
            new KeyValuePair<string, DxfAttachmentPoint>("ML", DxfAttachmentPoint.MiddleLeft),
            new KeyValuePair<string, DxfAttachmentPoint>("MC", DxfAttachmentPoint.MiddleCenter),
            new KeyValuePair<string, DxfAttachmentPoint>("MR", DxfAttachmentPoint.MiddleRight),
            new KeyValuePair<string, DxfAttachmentPoint>("BL", DxfAttachmentPoint.BottomLeft),
            new KeyValuePair<string, DxfAttachmentPoint>("BC", DxfAttachmentPoint.BottomCenter),
            new KeyValuePair<string, DxfAttachmentPoint>("BR", DxfAttachmentPoint.BottomRight),
        };

        internal static void AddBlocksTo(CadCommandRegistry registry)
        {
            registry.Add(new CadCommand("BLOCK", Block, true));
            registry.Add(new CadCommand("-BLOCK", BlockTyped));
            registry.Add(new CadCommand("INSERT", Insert));
            registry.Add(new CadCommand("BLOCKSPALETTE", c => BlocksPalette(c, "BLOCKSPALETTE")));
            registry.Add(new CadCommand("BLOCKSPALETTECLOSE", c => BlocksPalette(c, "BLOCKSPALETTECLOSE")));
            registry.Add(new CadCommand("-INSERT", InsertTyped));
            registry.Add(new CadCommand("WBLOCK", WriteBlock, true));
            registry.Add(new CadCommand("-WBLOCK", WriteBlockTyped));
            registry.Add(new CadCommand("ATTDEF", AttributeDefinition));
            registry.Add(new CadCommand("-ATTDEF", AttributeDefinitionTyped));
            registry.Add(new CadCommand("EATTEDIT", c => AttributeEdit(c, CadTexts.Get("cmd.blocks.select-a-block"))));
            registry.Add(new CadCommand("ATTEDIT", AttributeValuesEdit));
            registry.Add(new CadCommand("-ATTEDIT", AttributeEditTyped));
            registry.Add(new CadCommand("ATTSYNC", AttributeSync));
            registry.Add(new CadCommand("BATTMAN", AttributeManager, true));
            registry.Add(new CadCommand("BASE", Base));
            registry.Add(new CadCommand("RESETBLOCK", ResetBlock, true));
        }

        /// <summary>
        /// RESETBLOCK: "Select objects:", then every dynamic block reference among them put back to its block's own values, as
        /// AutoCAD's (<see cref="CadDynamicBlocks.ResetBlock"/>), one undo step; "2 blocks reset." counts every block reference
        /// selected, a plain one too, and nothing is said where none was, as AutoCAD 2021 said (probe GhDyn1).
        /// </summary>
        private static IEnumerable<CadPrompt> ResetBlock(CadCommandContext c)
        {
            foreach (CadPrompt prompt in c.SelectObjectsWithEcho(false))
            {
                yield return prompt;
            }

            CadEditResult result = CadDynamicBlocks.ResetBlock(c.Document, c.Selected);

            if (!result.Succeeded)
            {
                c.Write(result.Message);
                yield break;
            }

            int reset = c.Selected.Count(h => c.Document.FindEntity(h) is DxfBlockReference);

            if (reset > 0)
            {
                c.Write(
                    CadTexts.Plural("cmd.blocks.blocks-reset", reset, reset.ToString(CultureInfo.InvariantCulture))
                );
            }
        }

        /// <summary>The justifications of a text by AutoCAD's keyword, Left to BR, as -ATTDEF's Justify offers them; Align and Fit are not among them.</summary>
        internal static IReadOnlyList<KeyValuePair<string, DxfAttachmentPoint>> TextJustifications => Justifications;

        /// <summary>
        /// BLOCK (B): the window's Block Definition dialog, shown again after each Pick point or Select objects asked on the
        /// command line; OK makes the block. With no window, -BLOCK's prompts.
        /// </summary>
        private static IEnumerable<CadPrompt> Block(CadCommandContext c)
        {
            var request = new CadBlockDefinitionRequest(c.Document) { Objects = c.Unlocked(c.PreSelected) };
            c.ClearsSelection = c.PreSelected.Count > 0;

            while (true)
            {
                request.Action = CadDialogAction.Cancel;

                if (!c.Session.Request("BLOCK", c.Document, request))
                {
                    foreach (CadPrompt prompt in BlockTyped(c))
                    {
                        yield return prompt;
                    }

                    yield break;
                }

                if (request.Action == CadDialogAction.PickPoint)
                {
                    yield return CadPrompt.ForPoint(CadTexts.Get("cmd.blocks.specify-insertion-base-point"));

                    if (c.Input.IsPoint)
                    {
                        request.BasePoint = InputPoint3(c);
                    }
                }
                else if (request.Action == CadDialogAction.SelectObjects)
                {
                    yield return CadPrompt.ForSelection();
                    request.Objects = c.Unlocked(c.Input.Handles);
                }
                else if (request.Action == CadDialogAction.Ok)
                {
                    break;
                }
                else
                {
                    yield break;
                }
            }

            if (request.SpecifyBasePointOnScreen)
            {
                yield return CadPrompt
                    .ForPoint(CadTexts.Get("cmd.blocks.specify-insertion-base-point"))
                    .RefusingEmpty();

                if (!c.Input.IsPoint)
                {
                    yield break;
                }

                request.BasePoint = InputPoint3(c);
            }

            if (request.SpecifyObjectsOnScreen)
            {
                yield return CadPrompt.ForSelection();
                request.Objects = c.Unlocked(c.Input.Handles);
            }

            MakeBlock(c, request);
        }

        /// <summary>-BLOCK (-B): "Enter block name or [?]:", the question of redefining, the base point and the objects, which are erased, as AutoCAD's -BLOCK erases them.</summary>
        private static IEnumerable<CadPrompt> BlockTyped(CadCommandContext c)
        {
            var request = new CadBlockDefinitionRequest(c.Document) { ObjectAction = CadBlockObjectAction.Delete };

            while (true)
            {
                yield return CadPrompt
                    .ForKeywordOrText(CadTexts.Get("cmd.blocks.enter-block-name-or"), new[] { "?" }, null)
                    .KeepingSpacesWhenTyped();

                if (c.Input.Is("?"))
                {
                    // The list ends the command, as AutoCAD 2021's -BLOCK ends with it.
                    foreach (CadPrompt prompt in AskBlockList(c, true))
                    {
                        yield return prompt;
                    }

                    yield break;
                }

                if (c.Input.IsNone)
                {
                    c.Write(CadTexts.Get("cmd.common.invalid-block-name"));
                    continue;
                }

                if (c.Input.Kind != CadInputKind.Text)
                {
                    yield break;
                }

                string name = c.Input.Text.Trim();

                if (!IsBlockName(name))
                {
                    c.Write(CadTexts.Get("cmd.common.invalid-block-name"));
                    continue;
                }

                if (OpenInBlockEditor(c, name))
                {
                    c.Write(OpenInBlockEditorRefusal(name));
                    yield break;
                }

                request.Name = name;
                break;
            }

            if (c.Database.BlockTable.Has(request.Name))
            {
                if (!ExpertAtLeast(c, 2))
                {
                    yield return RedefineBlockPrompt(request.Name);

                    if (!c.Input.Is("Yes"))
                    {
                        yield break;
                    }
                }

                request.Redefine = true;
            }

            // Annotative and mOde are asked where the base point is, and the base point again after each, as AutoCAD 2021 asks.
            while (true)
            {
                yield return CadPrompt
                    .ForPoint(
                        CadTexts.Get("cmd.blocks.specify-insertion-base-point"),
                        null,
                        new[] { "Annotative", "mOde" }
                    )
                    .RefusingEmpty();

                if (c.Input.Is("Annotative"))
                {
                    yield return CadPrompt
                        .ForKeyword(CadTexts.Get("cmd.blocks.create-annotative-block"), new[] { "Yes", "No" }, "Y")
                        .Refusing(CadTexts.Get("cmd.common.yes-or-no"));
                    request.Annotative = c.Input.Is("Yes");
                    request.ScaleUniformly = request.Annotative;

                    // Asked after No as well, as AutoCAD 2021 asks it.
                    yield return CadPrompt
                        .ForKeyword(
                            CadTexts.Get("cmd.blocks.orient-relative-to-sheet-in-paper"),
                            new[] { "Yes", "No" },
                            "N"
                        )
                        .Refusing(CadTexts.Get("cmd.common.yes-or-no"));
                    request.OrientToLayout = c.Input.Is("Yes");
                    continue;
                }

                if (c.Input.Is("mOde"))
                {
                    foreach (
                        CadPrompt prompt in AskObjectConversionMode(c, request.ObjectAction, mode =>
                            request.ObjectAction = mode
                        )
                    )
                    {
                        yield return prompt;
                    }

                    continue;
                }

                break;
            }

            if (!c.Input.IsPoint)
            {
                yield break;
            }

            request.BasePoint = InputPoint3(c);

            foreach (CadPrompt prompt in c.SelectObjects())
            {
                yield return prompt;
            }

            // The block holds its objects in the order they were selected, as AutoCAD's -BLOCK makes it (a window gives the newest first).
            request.Objects = c.SelectedInOrder();
            MakeBlock(c, request);
        }

        /// <summary>The names of the blocks of the drawing, as "?" lists them: those AutoCAD names itself and the layouts' left out.</summary>
        private static void WriteBlockList(CadCommandContext c)
        {
            List<string> names = NamedBlocks(c.Database).Select(b => b.Name).ToList();
            c.Write(CadTexts.Get("cmd.blocks.defined-blocks"));
            names.ForEach(c.Write);
            c.Write(CadTexts.Format("cmd.blocks.user-blocks", names.Count.ToString(CultureInfo.InvariantCulture)));
        }

        /// <summary>
        /// The "?" of -BLOCK and -INSERT as AutoCAD 2021 lists it: "Enter block(s) to list &lt;*&gt;:" (names or patterns, parted by
        /// commas), "Defined blocks.", then a line for each block that matches, in the order of the names (letters of either case
        /// the same), and a table of counts of what matched. -BLOCK lists the user's blocks, quoted and indented two spaces, the
        /// external references (<c>"grid"   Xref: resolved</c>, unloaded or not found), and the blocks the loaded ones bring
        /// (<c>"grid|TAG"   Xdep: "grid"</c>), the names padded to the same column, with the table of user blocks, external
        /// references, dependent blocks and unnamed blocks. -INSERT lists the user's blocks alone, as the blocks it can insert,
        /// with the table of user blocks and unnamed blocks.
        /// </summary>
        private static IEnumerable<CadPrompt> AskBlockList(CadCommandContext c, bool whole)
        {
            yield return CadPrompt.ForString(CadTexts.Get("cmd.blocks.enter-block-s-to-list"), "*");
            string[] patterns = (c.Input.Kind == CadInputKind.Text ? c.Input.Text : "*").Split(
                new[] { ',' },
                StringSplitOptions.RemoveEmptyEntries
            );

            if (patterns.Length == 0)
            {
                patterns = new[] { "*" };
            }

            bool Wanted(string name) =>
                patterns.Any(p =>
                    Lisp.LispInterpreter.WildcardMatch(name.ToUpperInvariant(), p.Trim().ToUpperInvariant())
                );

            // A line of the list and what it ends with: nothing for a user's block, the status of a reference, the reference of
            // a block it brought.
            var lines = new List<KeyValuePair<string, string>>();
            var dependents = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int user = 0;
            int unnamed = 0;

            foreach (DxfBlockTableRecord block in c.Database.BlockTable)
            {
                if (block.IsLayout || block.IsFromExternalReference || !Wanted(block.Name))
                {
                    continue;
                }

                int bar = block.Name.IndexOf('|');

                if (block.IsAnonymous || block.Name.StartsWith("*", StringComparison.Ordinal))
                {
                    unnamed += block.IsAnonymous ? 1 : 0;
                }
                else if (bar > 0)
                {
                    // A record of the drawing that an external reference brought, as a file of another program may hold.
                    if (whole && dependents.Add(block.Name))
                    {
                        lines.Add(
                            new KeyValuePair<string, string>(
                                block.Name,
                                CadTexts.Format("cmd.blocks.xdep", block.Name.Substring(0, bar))
                            )
                        );
                    }
                }
                else
                {
                    user++;
                    lines.Add(new KeyValuePair<string, string>(block.Name, null));
                }
            }

            int external = 0;

            if (whole)
            {
                CadXrefBlocks xrefs = CadXrefBlocks.Of(c.Document);

                foreach (KeyValuePair<string, string> reference in xrefs.References.Where(r => Wanted(r.Key)))
                {
                    external++;
                    lines.Add(
                        new KeyValuePair<string, string>(
                            reference.Key,
                            CadTexts.Format("cmd.blocks.xref", reference.Value)
                        )
                    );
                }

                foreach (CadDependentBlock dependent in xrefs.Dependents.Where(d => Wanted(d.Name)))
                {
                    if (dependents.Add(dependent.Name))
                    {
                        lines.Add(
                            new KeyValuePair<string, string>(
                                dependent.Name,
                                CadTexts.Format("cmd.blocks.xdep", dependent.Reference)
                            )
                        );
                    }
                }
            }

            lines.Sort(
                (a, b) =>
                    string.CompareOrdinal(a.Key.ToUpperInvariant(), b.Key.ToUpperInvariant()) != 0
                        ? string.CompareOrdinal(a.Key.ToUpperInvariant(), b.Key.ToUpperInvariant())
                        : string.CompareOrdinal(a.Key, b.Key)
            );
            c.Write(CadTexts.Get("cmd.blocks.defined-blocks"));

            foreach (KeyValuePair<string, string> line in lines)
            {
                string quoted = "\"" + line.Key + "\"";
                c.Write(
                    line.Value == null
                        ? "  " + quoted
                        : "  " + quoted + new string(' ', Math.Max(3, 34 - quoted.Length)) + line.Value
                );
            }

            string Count(int value, int width) => value.ToString(CultureInfo.InvariantCulture).PadLeft(width);

            if (whole)
            {
                c.Write(CadTexts.Get("cmd.blocks.user-external-dependent-unnamed"));
                c.Write(CadTexts.Get("cmd.blocks.blocks-references-blocks-blocks"));
                c.Write(Count(user, 5) + Count(external, 10) + Count(dependents.Count, 12) + Count(unnamed, 12));
            }
            else
            {
                c.Write(CadTexts.Get("cmd.blocks.user-unnamed"));
                c.Write(CadTexts.Get("cmd.blocks.blocks-blocks"));
                c.Write(Count(user, 5) + Count(unnamed, 9));
            }
        }

        /// <summary>The blocks a user names, in ordinal order of their names: no layout, no anonymous block, no external reference.</summary>
        internal static List<DxfBlockTableRecord> NamedBlocks(DxfDatabase database)
        {
            var blocks = new List<DxfBlockTableRecord>();

            foreach (DxfBlockTableRecord block in database.BlockTable)
            {
                if (
                    !block.IsLayout
                    && !block.IsAnonymous
                    && !block.IsFromExternalReference
                    && !block.Name.StartsWith("*", StringComparison.Ordinal)
                )
                {
                    blocks.Add(block);
                }
            }

            // Ordinal order of the names in upper case, then of the names; each name is read from its record once.
            return blocks
                .Select(b => (b.Name, Upper: b.Name.ToUpperInvariant(), Block: b))
                .OrderBy(b => b.Upper, StringComparer.Ordinal)
                .ThenBy(b => b.Name, StringComparer.Ordinal)
                .Select(b => b.Block)
                .ToList();
        }

        /// <summary>
        /// Writes AutoCAD 2021's <c>Invalid block name.</c> and returns true when <paramref name="name"/> contains a double
        /// quote (for example typed <c>-INSERT "My Block" 5,5</c> or <c>MINSERT (strcat "A" "B")</c>), avoiding a doubled-quote
        /// <c>Block "..." not found.</c> line across <c>-INSERT</c>, <c>MINSERT</c> and <c>LEADER</c>'s Block option.
        /// </summary>
        private static bool RejectQuotedBlockName(CadCommandContext c, string name)
        {
            if (name.IndexOf('"') < 0)
            {
                return false;
            }

            c.Write(CadTexts.Get("cmd.common.invalid-block-name"));
            return true;
        }

        /// <summary>Whether AutoCAD takes a name for a block: 1 to 255 letters, none of &lt;&gt;/\":;?*|,=` and not starting with a space.</summary>
        internal static bool IsBlockName(string name) =>
            !string.IsNullOrEmpty(name)
            && name.Length <= 255
            && name.Trim().Length == name.Length
            && name.IndexOfAny(BlockNameBadChars) < 0;

        private static readonly char[] BlockNameBadChars = "<>/\\\":;?*|,=`".ToCharArray();

        /// <summary>
        /// How a block made in a UCS stands in the world, as AutoCAD defines it in the UCS axes: the transformation that takes
        /// the block's coordinates to the world, a turn about the base point by the axes of the UCS. A line drawn along the X axis
        /// of a UCS turned a quarter, from the base point on, is stored along the block's X axis, and the INSERT that places it
        /// carries this transformation, so the objects stand where they were drawn. A UCS 100 mm from the world's origin whose
        /// axes are the world's needs none.
        /// </summary>
        /// <param name="ucs">The UCS the block is made in.</param>
        /// <param name="basePoint">The base point, in world coordinates; the point the block turns about.</param>
        /// <param name="tolerance">The tolerance the axes are compared to the world's with.</param>
        /// <returns>The transformation; null where the axes of the UCS are the world's.</returns>
        internal static GeoTransform3 UcsPlacing(CadUcs ucs, GeoPoint3 basePoint, Tolerance tolerance)
        {
            if (
                (ucs.XAxis - GeoVector3.XAxis).Length <= tolerance.EqualVector
                && (ucs.YAxis - GeoVector3.YAxis).Length <= tolerance.EqualVector
            )
            {
                return null;
            }

            var axes = new GeoCoordinateSystem3(GeoPoint3.Origin, ucs.XAxis, ucs.YAxis);
            return GeoTransform3.Translation(basePoint.ToVector())
                * GeoTransform3.FromCoordinateSystem(axes)
                * GeoTransform3.Translation(GeoPoint3.Origin - basePoint);
        }

        /// <summary>A move to ask with whether an object can be moved at all, whichever way it is to be.</summary>
        private static readonly GeoTransform3 AnyMove = GeoTransform3.Translation(GeoVector3.XAxis);

        /// <summary>
        /// How a block of the objects stands in the world, as AutoCAD stores it: the transformation that takes the block's
        /// coordinates to the world, the base point at the block's (0, 0, 0) and the axes of the UCS (<see cref="UcsPlacing"/>) as
        /// the block's. A block made at the base point 105,50 of a line from (105, 50) to (115, 50) holds the line from (0, 0) to
        /// (10, 0), and an INSERT at (105, 50) puts it back. Null where nothing is moved (a base point at the world's origin in
        /// axes that are the world's), and null, said where the UCS is turned, where an object cannot be moved
        /// (<see cref="CadBodies.Goes"/>: an extruded, revolved, lofted or swept surface, a mesh, a proxy): a block holding one is
        /// made with the objects as they stand and the base point as the block's own, rather than refused. A 3DSOLID, a BODY, a
        /// REGION and a plane surface are moved into the block's coordinates with the rest.
        /// </summary>
        private static GeoTransform3 PlacingFor(
            CadCommandContext c,
            IEnumerable<DxfEntity> objects,
            GeoPoint3 basePoint
        )
        {
            Tolerance tolerance = c.Session.Tolerance;
            GeoTransform3 turned = UcsPlacing(c.Session.Ucs, basePoint, tolerance);
            bool moved = (basePoint - GeoPoint3.Origin).Length > tolerance.EqualPoint;

            if (turned == null && !moved)
            {
                return null;
            }

            DxfUnknownEntity fixedOne = objects
                .OfType<DxfUnknownEntity>()
                .FirstOrDefault(e => !CadBodies.Goes(e, AnyMove));

            if (fixedOne == null)
            {
                GeoTransform3 move = GeoTransform3.Translation(basePoint.ToVector());
                return turned == null ? move : turned * move;
            }

            if (turned != null)
            {
                c.Write(
                    fixedOne.DxfName == "MLINE" || fixedOne.DxfName == "EXTRUDEDSURFACE"
                        ? CadTexts.Format("cmd.blocks.an-cannot-be-turned", fixedOne.DxfName)
                        : CadTexts.Format("cmd.blocks.a-cannot-be-turned", fixedOne.DxfName)
                );
            }

            return null;
        }

        /// <summary>
        /// Gives the copy of a dimension, or of a table that is to be turned, that a block is made of a picture block of its own.
        /// It is drawn with the original's anonymous picture (<c>*D</c>, <c>*T</c>), which a move or a turn of the original, or of
        /// the copy, would carry along or leave behind: as COPY gives a dimension one, its picture is copied. So is a table's
        /// where the original stays (<paramref name="stays"/>, Retain): the library turns and scales the picture of a table
        /// only where no other names it, and a table of 190.5 by 22 that stayed, scaled by 2, was drawn at its old size. A
        /// table's copy that is only moved, its original erased, keeps the picture as it is; one the block turns
        /// back is drawn anew with the document's fonts at hand, its rows as they are (<see cref="CadTableEditor.RedrawKeepingRows"/>),
        /// in a picture of its own that the turn then carries. A dimension the library gave a picture of its own, one not in
        /// <paramref name="drawn"/> as it gives the dimension of a constraint, keeps it: a second one would be left unused.
        /// </summary>
        private static void GiveOwnPicture(
            CadDocument document,
            DxfEntity copy,
            bool turns,
            bool stays,
            ICollection<string> drawn
        )
        {
            if (
                copy is DxfDimension dimension
                && dimension.DimBlock != null
                && dimension.DimBlock.IsAnonymous
                && drawn.Contains(dimension.DimBlock.Name)
            )
            {
                CopyPicture(document.Database, dimension, dimension.DimBlock);
            }
            else if (
                (turns || stays)
                && copy is DxfTable table
                && table.BlockTableRecord != null
                && table.BlockTableRecord.IsAnonymous
            )
            {
                if (turns)
                {
                    CadTableEditor.RedrawKeepingRows(table, document);
                }
                else
                {
                    CadTableEditor.GiveOwnPicture(table, document);
                }
            }
        }

        /// <summary>Whether a transformation turns or mirrors the XY plane, and is not only a move or positive scale.</summary>
        internal static bool Turns(GeoTransform3 transformation, Tolerance tolerance)
        {
            if (transformation == null)
            {
                return false;
            }

            GeoPoint3 origin = transformation.Transform(GeoPoint3.Origin);
            GeoVector3 x = transformation.Transform(new GeoPoint3(1, 0, 0)) - origin;
            GeoVector3 y = transformation.Transform(new GeoPoint3(0, 1, 0)) - origin;
            double tol = tolerance.EqualVector;
            return Math.Abs(x.Y) > tol * x.Length
                || Math.Abs(x.Z) > tol * x.Length
                || x.X < 0.0
                || Math.Abs(y.X) > tol * y.Length
                || Math.Abs(y.Z) > tol * y.Length
                || y.Y < 0.0;
        }

        /// <summary>
        /// Moves the copy of an object into the block's axes. An OLE frame is kept upright, as MOVE and ROTATE keep it (its centre
        /// where the transformation puts it), where the library refuses to turn one. A non-ordinate plan dimension turned into a
        /// block's axes carries the UCS turn in its horizontal direction (group 51), as AutoCAD 2021 writes it, so its kept
        /// text rotation (group 53) agrees with the turned <c>*D</c> picture at <c>53 - 51</c>.
        /// </summary>
        private static void TurnCopy(DxfEntity copy, GeoTransform3 transformation)
        {
            if (copy is DxfOle2Frame frame)
            {
                CadOleFrames.Transform(frame, transformation);
            }
            else
            {
                copy.TransformBy(transformation);

                // The points its association keeps move with it, as GeometryHelper's Insert moves them.
                CadBodies.MoveTie(copy, transformation);

                if (
                    copy is DxfDimension dimension
                    && !(dimension is DxfOrdinateDimension)
                    && dimension.HasFlatNormal
                    && Turns(transformation, Tolerance.Default)
                )
                {
                    GeoPoint3 origin = transformation.Transform(GeoPoint3.Origin);
                    GeoVector3 x = transformation.Transform(new GeoPoint3(1, 0, 0)) - origin;
                    double turnAngle = Math.Atan2(x.Y, x.X);
                    double horizontal = IsFiniteNumber(dimension.HorizontalRotation)
                        ? dimension.HorizontalRotation
                        : 0.0;
                    dimension.HorizontalRotation = WholeTurnRadians(horizontal - turnAngle);
                }
            }
        }

        /// <summary>The words said of a block the Block Editor has open when -BLOCK or BLOCK would redefine it.</summary>
        private static string OpenInBlockEditorRefusal(string name) =>
            CadTexts.Format("error.blocks.is-open-in-the-block-editor", name);

        /// <summary>The name of the block the Block Editor has open; null where none is open or where it holds the current drawing.</summary>
        private static string EditedBlockName(CadCommandContext c) => EditedBlockName(c.Document);

        private static string EditedBlockName(CadDocument document)
        {
            CadBlockEditor editor = document.BlockEditor;
            return editor != null && !editor.IsCurrentDrawing ? editor.Name : null;
        }

        /// <summary>
        /// Gets whether the Block Editor has the block of the name open: the block cannot be made anew from objects while its
        /// definition is the space being edited (the objects to copy are then in the very block they would replace).
        /// </summary>
        private static bool OpenInBlockEditor(CadCommandContext c, string name)
        {
            CadBlockEditor editor = c.Document.BlockEditor;
            return editor != null
                && !editor.IsCurrentDrawing
                && string.Equals(editor.Name, name, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Makes the block a request describes, one edit: a new block, or the block of the name defined again where
        /// <see cref="CadBlockDefinitionRequest.Redefine"/> says so, holding copies of the objects moved by minus the base point
        /// and in the axes of the current UCS (<see cref="PlacingFor"/>), its own origin (0, 0, 0), as AutoCAD stores it; the
        /// objects kept, erased, or erased and an INSERT of the block put at the base point, turned by the UCS, where they were.
        /// A block of an object the library cannot move keeps the objects as they stand and the base point as its origin.
        /// False where the block was refused (a bad or taken name, a block that would place itself) or the edit failed, said why.
        /// </summary>
        internal static bool MakeBlock(CadCommandContext c, CadBlockDefinitionRequest request)
        {
            string name = (request.Name ?? string.Empty).Trim();

            if (!IsBlockName(name))
            {
                c.Write(CadTexts.Get("cmd.common.invalid-block-name"));
                return false;
            }

            if (OpenInBlockEditor(c, name))
            {
                c.Write(OpenInBlockEditorRefusal(name));
                return false;
            }

            bool exists = c.Database.BlockTable.Has(name);
            string existingName = exists ? c.Database.BlockTable[name].Name : name;

            if (
                exists
                && (
                    !request.Redefine
                    || c.Database.BlockTable[name].IsLayout
                    || c.Database.BlockTable[name].IsFromExternalReference
                )
            )
            {
                c.Write(CadTexts.Format("cmd.blocks.block-already-exists", name));
                return false;
            }

            var handles = new List<string>();
            var own = new List<string> { name };

            if (exists)
            {
                // An INSERT of a dynamic block places a *U block of its own, and the block itself once that is defined again.
                own.AddRange(c.Database.BlockTable[name].GetAnonymousBlocks().Select(b => b.Name));
            }

            foreach (string handle in request.Objects ?? Array.Empty<string>())
            {
                DxfEntity entity = c.Document.FindEntity(handle);

                if (entity == null)
                {
                    continue;
                }

                if (
                    entity is DxfBlockReference reference
                    && own.Exists(n =>
                        Places(c.Database, reference.Name, n, new HashSet<string>(StringComparer.OrdinalIgnoreCase))
                    )
                )
                {
                    c.Write(CadTexts.Line("cmd.blocks.block-references-itself", name));
                    return false;
                }

                handles.Add(handle);
            }

            if (handles.Count == 0)
            {
                c.Write(CadTexts.Get("cmd.blocks.no-objects-selected"));
            }

            LeaveLoneConstraintDimensions(c, handles);

            var planned = new List<CadEditRecord>
            {
                new CadEditRecord(
                    CadEditRecordKind.TableChanged,
                    null,
                    exists ? "Redefine block" : "New block", // not translated: the name of an edit, read by programs
                    null,
                    name
                )
                {
                    AddsBlock = !exists,
                    RedefinesBlock = exists,

                    // Only the references to a block redefined are drawn again; those of a dynamic block name a *U block of their own.
                    RedrawsUsersOfBlock = exists && !c.Database.BlockTable[name].IsDynamicBlock,
                },
            };

            if (request.ObjectAction != CadBlockObjectAction.Retain)
            {
                planned.AddRange(handles.Select(h => new CadEditRecord(CadEditRecordKind.Erased, h)));
            }

            CadSpace space = c.Space;
            GeoPoint3 basePoint = request.BasePoint;
            GeoTransform3 placing = request.PlacingDecided
                ? request.Placing
                : PlacingFor(c, handles.Select(h => c.Document.FindEntity(h)), basePoint);

            // The block's own origin is nought where its objects are moved to it, else the base point they were not moved from.
            GeoPoint3 origin = placing != null ? GeoPoint3.Origin : basePoint;

            ErasedSet snapshot = request.ObjectAction != CadBlockObjectAction.Retain ? CaptureErased(c, handles) : null;
            bool cloned = handles.Count > 0 && c.Session.HearsDeepClone;

            if (cloned)
            {
                c.Session.RaiseDeepCloneBegins(handles);
            }

            CadEditResult result = c.Apply(planned, s =>
            {
                DxfBlockTableRecord record;

                if (exists)
                {
                    record = s.Database.BlockTable[name];
                    CadDynamicBlockMaker.MakePlain(record);

                    foreach (DxfEntity old in record.ToList())
                    {
                        CadArrays.ReleaseOf(s.Database, old);
                        old.Erase();
                    }

                    // The constraints of the old objects go with them; left behind, they would take those of the new along.
                    DxfBlockConstraints.Release(record);

                    // Those of its DWG that are not read are of the old definition too.
                    s.Database.DropUnreadOf(record);
                    record.Origin = origin;
                }
                else
                {
                    record = new DxfBlockTableRecord { Name = name, Origin = origin };
                    s.Database.BlockTable.Add(record);
                }

                // A drawing older than R2000 holds no description, one older than R2007 no unit, explodability or scaling, as
                // AutoCAD writes none there: what it cannot hold is left out, the block made all the same.
                Keep(
                    () => record.Comments = request.Description ?? string.Empty,
                    record.Comments != (request.Description ?? string.Empty)
                );
                Keep(() => record.Units = request.Units, record.Units != request.Units);
                Keep(() => record.Explodable = request.AllowExploding, record.Explodable != request.AllowExploding);
                bool uniform = request.ScaleUniformly || request.Annotative;
                Keep(
                    () => record.BlockScaling = uniform ? DxfBlockScaling.Uniform : DxfBlockScaling.Any,
                    record.BlockScaling != (uniform ? DxfBlockScaling.Uniform : DxfBlockScaling.Any)
                );
                KeepAnnotative(record, request.Annotative);

                bool orient = request.Annotative && request.OrientToLayout;
                Keep(() => SetPaperOrientation(record, orient), HasBlockOrientXData(record) != orient);
                List<DxfEntity> entities = handles.Select(h => s.Document.FindEntity(h)).ToList();

                if (entities.Count > 0)
                {
                    IReadOnlyList<DxfEntity> copies;
                    IReadOnlyList<DxfEntity> brought;

                    // The block is defined from the base point, in the axes of the UCS: its objects moved and turned back.
                    GeoTransform3 into = placing?.Inverse(c.Session.Tolerance);

                    // The pictures there are before the copies are made: a copy drawn by one of these shares it.
                    var drawn = new HashSet<string>(
                        s.Database.BlockTable.Select(b => b.Name),
                        StringComparer.OrdinalIgnoreCase
                    );

                    using (CadDefinitionWords.Measuring(s.Document, s.Database, entities))
                    {
                        copies = s.Database.CloneWithConstraints(entities, record, into, out brought);
                    }

                    bool turns = Turns(into, c.Session.Tolerance);

                    foreach (DxfEntity copy in copies.Concat(brought))
                    {
                        GiveOwnPicture(
                            s.Document,
                            copy,
                            turns,
                            request.ObjectAction == CadBlockObjectAction.Retain,
                            drawn
                        );

                        if (into != null)
                        {
                            TurnCopy(copy, into);
                        }
                    }

                    CadDimAssociation.TieVertexCopies(entities, copies);
                    CadLeaderNotes.LetGoOfCopiedAlone(entities, copies);

                    CadArrays.ReassociateCopies(s.Database, record, entities, copies);
                }

                if (request.ObjectAction == CadBlockObjectAction.Retain)
                {
                    return;
                }

                foreach (DxfEntity entity in entities)
                {
                    if (!s.IsHandled(entity.Handle))
                    {
                        entity.Erase();
                    }
                }

                if (request.ObjectAction == CadBlockObjectAction.ConvertToBlock)
                {
                    var insert = new DxfBlockReference(basePoint, record);

                    if (placing != null)
                    {
                        insert.BlockTransform = placing;
                    }

                    s.Append(space, Current(c, insert));
                    AddAttributes(s.Document, insert, record, null);
                }
            });

            if (cloned)
            {
                c.Session.RaiseDeepCloneEnds(handles, null, result.Succeeded);
            }

            if (result.Succeeded)
            {
                CommitErased(c, snapshot);
            }

            if (result.Succeeded)
            {
                if (exists)
                {
                    c.Write(CadTexts.Format("cmd.blocks.block-redefined", existingName));
                }
                else
                {
                    GeometryHelperLog.Info(
                        "CadCommands: the block "
                            + name
                            + " was made of "
                            + handles.Count.ToString(CultureInfo.InvariantCulture)
                            + " objects."
                    );
                }
            }

            return result.Succeeded;
        }

        /// <summary>
        /// Takes out of the objects a block is made of each constraint dimension whose geometry is not among them: no copy of it
        /// goes into the block, and AutoCAD 2021 leaves it in the drawing with its constraint.
        /// </summary>
        private static void LeaveLoneConstraintDimensions(CadCommandContext c, List<string> handles)
        {
            if (!CadConstraints.HoldsAny(c.Database))
            {
                return;
            }

            c.Database.File.ConstraintDimensions(
                c.Space.Block,
                handles.Select(h => c.Document.FindEntity(h).Item).ToList(),
                out _,
                out HashSet<DxfItem> left
            );

            if (left != null && left.Count > 0)
            {
                handles.RemoveAll(h => left.Contains(c.Document.FindEntity(h).Item));
            }
        }

        /// <summary>Sets a value of a block where it differs, leaving it out where the drawing's version holds none of it.</summary>
        private static void Keep(Action set, bool differs)
        {
            if (!differs)
            {
                return;
            }

            try
            {
                set();
            }
            catch (InvalidOperationException exception)
            {
                GeometryHelperLog.Debug("CadCommands: a value of a block was left out: " + exception.Message);
            }
        }

        /// <summary>Whether a block places another, itself or through the blocks it inserts, at any depth.</summary>
        internal static bool Places(DxfDatabase database, string block, string target, HashSet<string> seen)
        {
            if (string.Equals(block, target, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            if (!seen.Add(block) || !database.BlockTable.Has(block))
            {
                return false;
            }

            foreach (DxfEntity entity in database.BlockTable[block])
            {
                if (entity is DxfBlockReference inner && Places(database, inner.Name, target, seen))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Whether the block definition carries the paper-space orientation extended data (<c>AcadAnnoPO</c>).</summary>
        private static bool HasBlockOrientXData(DxfBlockTableRecord record)
        {
            IReadOnlyList<DxfTypedValue> xdata = record.XData;

            if (xdata == null)
            {
                return false;
            }

            for (int i = 0; i < xdata.Count; i++)
            {
                if (
                    xdata[i].TypeCode == 1001
                    && string.Equals(xdata[i].Value, "AcadAnnoPO", StringComparison.OrdinalIgnoreCase)
                )
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// The transformation that places the attribute of a definition of the block of an INSERT, for
        /// <c>DxfAttributeReference.SetAttributeFromBlock</c>. A reference that mirrors, one or three of its scales
        /// negative, mirrors the words of its attributes, as AutoCAD 2021's INSERT and ATTSYNC do, where the library alone
        /// keeps them readable, as AutoCAD's <c>SetAttributeFromBlock</c> does: mirrored first across the plane the words
        /// lie in, which leaves them where they are, the placing is a turn and no mirror, so no words are turned over, and
        /// flat ones come out seen from below (normal 0, 0, -1).
        /// </summary>
        private static GeoTransform3 AttributePlacing(DxfBlockReference insert, DxfAttributeDefinition definition)
        {
            GeoVector3 scales = insert.ScaleFactors;
            return scales.X * scales.Y * scales.Z < 0.0
                ? insert.BlockTransform * GeoTransform3.Mirror(new GeoPlane3(definition.Position, definition.Normal))
                : insert.BlockTransform;
        }

        /// <summary>
        /// Gives an INSERT just placed its attributes: an ATTRIB for each definition of its block that is not constant, in
        /// the order of the block, filled from the definition as AutoCAD fills one, with the value given or the default; one of a
        /// definition on layer 0 takes the INSERT's layer, as AutoCAD's does.
        /// </summary>
        private static void AddAttributes(
            CadDocument document,
            DxfBlockReference insert,
            DxfBlockTableRecord record,
            IReadOnlyList<string> values
        )
        {
            int i = 0;
            bool ended = insert.Item.File.RecordCount(insert.Item) > 1;

            foreach (DxfAttributeDefinition definition in Definitions(record))
            {
                var attribute = new DxfAttributeReference();
                attribute.SetAttributeFromBlock(definition, AttributePlacing(insert, definition));

                if (values != null && i < values.Count && values[i] != null)
                {
                    if (attribute.IsMTextAttribute)
                    {
                        DxfMText mtext = attribute.MTextAttribute;
                        mtext.Contents = values[i];
                        attribute.MTextAttribute = mtext;
                    }
                    else
                    {
                        attribute.TextString = values[i];
                    }
                }

                if (string.Equals(definition.Layer, "0", StringComparison.Ordinal))
                {
                    attribute.Layer = insert.Layer;
                }

                insert.AttributeCollection.AppendAttribute(attribute);

                // The default taken as it is keeps the definition's field, as AutoCAD's INSERT does.
                if (attribute.TextString == definition.TextString)
                {
                    CadFields.Copy(definition, attribute);
                }

                // The attribute starts where its value stands, not where the definition's tag does.
                RealignMade(document, attribute);
                i++;
            }

            if (i > 0 && !ended)
            {
                GiveSequenceEndTheCurrentLook(insert);
            }
        }

        /// <summary>
        /// Gives the SEQEND that ends the attributes of an INSERT the linetype and colour the drawing draws new objects in (CELTYPE and
        /// CECOLOR), not the INSERT's or its attributes', as AutoCAD 2021 does (console, l2p2 pf: under a current linetype GHDASH and
        /// colour 1 the SEQEND of an INSERT given Continuous and of an attribute taken from its definition was <c>(62 . 1) (6 .
        /// "GHDASH")</c>); nothing where the linetype or the colour is ByLayer. The INSERT is in the drawing and its SEQEND made.
        /// </summary>
        internal static void GiveSequenceEndTheCurrentLook(DxfBlockReference insert)
        {
            DxfItem item = insert.Item;
            DxfFile file = item.File;
            DxfDatabase database = file.Database;
            int last = file.RecordCount(item) - 1;

            if (database == null || last < 1 || file.RecordType(item, last) != "SEQEND")
            {
                return;
            }

            if (!(DxfEntity.Of(file.FollowerOf(item, last)) is DxfEntity end))
            {
                return;
            }

            string linetype = database.Celtype;

            if (
                !string.IsNullOrEmpty(linetype)
                && !string.Equals(linetype, "ByLayer", StringComparison.OrdinalIgnoreCase)
                && (
                    string.Equals(linetype, "ByBlock", StringComparison.OrdinalIgnoreCase)
                    || CadLinetypes.CanBeGiven(database, linetype)
                )
            )
            {
                end.Linetype = linetype;
            }

            DxfColor colour = database.CurrentColor;

            if (!colour.IsByLayer)
            {
                end.Color = colour;
            }
        }

        /// <summary>The definitions of a block that give an INSERT an ATTRIB, those not constant, in the order of the block.</summary>
        internal static List<DxfAttributeDefinition> Definitions(DxfBlockTableRecord record) =>
            record.OfType<DxfAttributeDefinition>().Where(d => !d.Constant).ToList();

        /// <summary>BLOCKSPALETTE and BLOCKSPALETTECLOSE: the window's Blocks palette shown, or closed; with no window they say so.</summary>
        private static IEnumerable<CadPrompt> BlocksPalette(CadCommandContext c, string request)
        {
            if (!c.Session.Request(request, c.Document))
            {
                c.Write(
                    request == "BLOCKSPALETTE"
                        ? CadTexts.Get("cmd.blocks.no-palette-to-show")
                        : CadTexts.Get("cmd.blocks.no-palette-to-close")
                );
            }

            yield break;
        }

        /// <summary>
        /// INSERT (I): the window's Blocks palette; the block chosen is placed with its insertion options, each asked on the
        /// command line where it is to be specified on screen, again and again with Repeat Placement. The presenter's palette
        /// stays open beside the drawing: INSERT shows it and ends, and each block clicked in it starts an INSERT that the palette
        /// answers. With no window,
        /// -INSERT's prompts. With FILEDIA 0 the palette's Browse… asks "Enter name of drawing file:" on the command line, a
        /// name with no extension given .dxf, and shows the palette again with that drawing's blocks.
        /// </summary>
        private static IEnumerable<CadPrompt> Insert(CadCommandContext c)
        {
            var request = new CadInsertRequest(c.Document) { FileDialogs = c.Session.FileDialogs };

            while (true)
            {
                request.Action = CadDialogAction.Cancel;

                if (!c.Session.Request("INSERT", c.Document, request))
                {
                    foreach (CadPrompt prompt in InsertTyped(c))
                    {
                        yield return prompt;
                    }

                    yield break;
                }

                if (request.Action != CadDialogAction.Browse)
                {
                    break;
                }

                yield return CadPrompt.ForString(CadTexts.Get("cmd.blocks.enter-name-of-drawing-file"));
                string typed = c.Input.Kind == CadInputKind.Text ? c.Input.Text.Trim().Trim('"') : string.Empty;

                if (typed.Length == 0)
                {
                    continue;
                }

                string file = DrawingFileWithDefault(typed);

                if (TryFullPath(file, out string full) && FileThere(c, full))
                {
                    request.FileName = full;
                    request.Source = null;
                }
                else
                {
                    c.Write(CadTexts.Line("cmd.blocks.cannot-be-found", file));
                }
            }

            if (request.Action != CadDialogAction.Ok)
            {
                yield break;
            }

            string name = null;

            foreach (
                CadPrompt prompt in request.Source != null && string.IsNullOrEmpty(request.FileName)
                    ? BringInDrawing(c, request.Source, request.Name, n => name = n)
                    : BringIn(c, request.FileName, request.Name, n => name = n)
            )
            {
                yield return prompt;
            }

            if (name == null)
            {
                yield break;
            }

            do
            {
                var placing = new Placing
                {
                    Point = request.Point,
                    Scale = request.Scale,
                    Rotation = request.Rotation,
                };

                foreach (
                    CadPrompt prompt in Place(
                        c,
                        name,
                        placing,
                        request.SpecifyPointOnScreen,
                        request.SpecifyScaleOnScreen,
                        request.SpecifyRotationOnScreen,
                        request.Explode
                    )
                )
                {
                    yield return prompt;
                }

                if (!placing.Placed)
                {
                    yield break;
                }
            } while (request.Repeat && request.SpecifyPointOnScreen);
        }

        /// <summary>
        /// Whether input at the block-name prompt of <c>-INSERT</c> or <c>MINSERT</c> asks for the block list:
        /// either the <c>?</c> keyword or a typed line beginning with <c>?</c> (such as <c>? *</c>), matching AutoCAD 2021.
        /// </summary>
        private static bool IsInsertBlockListRequest(CadInput input) =>
            input.Is("?")
            || (input.Kind == CadInputKind.Text && input.Text.TrimStart().StartsWith("?", StringComparison.Ordinal));

        /// <summary>
        /// -INSERT (-I): "Enter block name or [?] &lt;last&gt;:", a block of the drawing or a DWG or DXF file (a path, or name=path to
        /// give the block a name of its own), a * before it to explode it; then the insertion point, scale and rotation asked.
        /// </summary>
        private static IEnumerable<CadPrompt> InsertTyped(CadCommandContext c)
        {
            string last = c.Session.LastBlock;
            yield return CadPrompt
                .ForKeywordOrText(CadTexts.Get("cmd.blocks.enter-block-name-or"), new[] { "?" }, last)
                .KeepingSpacesWhenTyped();

            if (IsInsertBlockListRequest(c.Input))
            {
                // The list ends the command, as AutoCAD 2021's -INSERT ends with it.
                foreach (CadPrompt prompt in AskBlockList(c, false))
                {
                    yield return prompt;
                }

                yield break;
            }

            string typed = c.Input.Kind == CadInputKind.Text ? c.Input.Text.Trim() : last;

            if (string.IsNullOrEmpty(typed))
            {
                c.Write(CadTexts.Get("cmd.common.invalid-block-name"));
                yield break;
            }

            bool explode = typed.StartsWith("*", StringComparison.Ordinal);
            typed = explode ? typed.Substring(1) : typed;
            string file = null;
            string block = typed;
            int equals = typed.IndexOf('=');

            if (explode && equals > 0)
            {
                c.Write(CadTexts.Get("cmd.blocks.error-you-may-not-explode-blocks"));
                c.Write(CadTexts.Get("cmd.blocks.block-name-file-name-syntax"));
                yield break;
            }

            if (equals > 0)
            {
                block = typed.Substring(0, equals);
                file = typed.Substring(equals + 1);

                if (CadCommandSession.IsQuotedToken(file))
                {
                    file = file.Substring(1, file.Length - 2);
                }

                if (file.Length == 0)
                {
                    file = block;
                }
            }
            else if (
                !c.Database.BlockTable.Has(typed)
                && (CadDrawingFile.IsDrawingName(typed) || typed.IndexOfAny(new[] { '\\', '/' }) >= 0)
            )
            {
                file = DrawingFileWithDefault(typed);

                if (!TryFileStem(file, out block))
                {
                    c.Write(CadTexts.Format("cmd.blocks.invalid-file-name", typed));
                    yield break;
                }

                // Matching AutoCAD 2021: without "=", a file path whose block stem already exists in the
                // drawing uses the local block directly without asking to redefine it.
                if (c.Database.BlockTable.Has(block))
                {
                    file = null;
                    typed = c.Database.BlockTable[block].Name;
                }
            }
            else if (!c.Database.BlockTable.Has(typed) && FindDrawingFile(c, DrawingFileWithDefault(typed)) != null)
            {
                // A name that is no block of the drawing is the file of that name along the search path, as AutoCAD 2021 takes it.
                file = typed;
            }

            if (file != null)
            {
                file = DrawingFileWithDefault(file);
                file = FindDrawingFile(c, file) ?? file;
            }

            string name = typed;

            if (file != null)
            {
                name = null;

                foreach (CadPrompt prompt in BringInFile(c, file, block, false, n => name = n, true))
                {
                    yield return prompt;
                }
            }

            if (name == null)
            {
                yield break;
            }

            // A block an external reference brings (grid|TAG) is listed by -BLOCK ? and is not inserted, as AutoCAD 2021 says.
            if (name.IndexOf('|') > 0 && IsDependentBlock(c, name))
            {
                c.Write(CadTexts.Get("cmd.blocks.cannot-insert-dependent-block"));
                yield break;
            }

            if (RejectQuotedBlockName(c, name))
            {
                yield break;
            }

            if (!c.Database.BlockTable.Has(name))
            {
                if (file == null)
                {
                    WriteFileNotFound(c, DrawingFileWithDefault(name));
                }
                else
                {
                    c.Write(CadTexts.Format("cmd.common.block-not-found", name));
                }

                yield break;
            }

            if (c.Database.BlockTable[name].IsLayout)
            {
                if (name.StartsWith("*", StringComparison.Ordinal))
                {
                    c.Write(CadTexts.Format("cmd.blocks.dwg-invalid-file-name", name));
                    c.Write("*Invalid*");
                }
                else
                {
                    c.Write(CadTexts.Format("cmd.common.block-not-found", name));
                }

                yield break;
            }

            string lost =
                explode && c.Database.BlockTable[name].Explodable
                    ? LostByExploding(new DxfBlockReference(new GeoPoint3(0.0, 0.0, 0.0), c.Database.BlockTable[name]))
                    : null;

            if (lost != null)
            {
                c.Write(lost + ".");
            }

            if (explode && (lost != null || !c.Database.BlockTable[name].Explodable))
            {
                yield return CadPrompt
                    .ForKeyword(
                        CadTexts.Get("cmd.blocks.block-cannot-be-exploded-insert-as"),
                        new[] { "Yes", "No" },
                        "N"
                    )
                    .Refusing(CadTexts.Get("cmd.common.yes-or-no"));

                if (!c.Input.Is("Yes"))
                {
                    yield break;
                }

                explode = false;
            }

            var placing = new Placing
            {
                Scale = new GeoVector3(1.0, 1.0, 1.0),
                Options = true,
                Explode = explode,
                StarExplode = explode,
                // *file leaves no definition named after the file, as AutoCAD 2021's INSERT leaves none.
                DropDefinition = explode && file != null,
            };

            // REpeat places the block again and again, its units said once, until Enter is given at the insertion point.
            do
            {
                placing.Placed = false;

                foreach (CadPrompt prompt in Place(c, name, placing, true, true, true, placing.Explode))
                {
                    yield return prompt;
                }

                placing.Again = true;
            } while (placing.Repeat && placing.Placed);
        }

        /// <summary>Whether a name is that of a block an external reference brought: a record of the drawing flagged so, or one of the loaded references' drawings.</summary>
        private static bool IsDependentBlock(CadCommandContext c, string name) =>
            (c.Database.BlockTable.Has(name) && c.Database.BlockTable[name].IsDependent)
            || CadXrefBlocks
                .Of(c.Document)
                .Dependents.Any(d => string.Equals(d.Name, name, StringComparison.OrdinalIgnoreCase));

        /// <summary>Where and how an INSERT is placed, asked or given, and whether it was.</summary>
        private sealed class Placing
        {
            public GeoPoint3 Point { get; set; }

            public GeoVector3 Scale { get; set; }

            public double Rotation { get; set; }

            public bool Placed { get; set; }

            /// <summary>Whether it is the INSERT of WMFIN, which names its units "Unitless" and offers Explode and REpeat among the options of the insertion point.</summary>
            public bool Wmf { get; set; }

            /// <summary>Whether the options of the insertion point list Explode and REpeat, as -INSERT's do (WMFIN's list them through <see cref="Wmf"/>).</summary>
            public bool Options { get; set; }

            /// <summary>Whether the block was named with a leading '*' in -INSERT, omitting Units and insertion-point options and asking a positive XYZ scale.</summary>
            public bool StarExplode { get; set; }

            /// <summary>Whether the block was brought from a file to be exploded, and goes again once its pieces are placed.</summary>
            public bool DropDefinition { get; set; }

            /// <summary>Whether the block is placed again by REpeat, its units already said.</summary>
            public bool Again { get; set; }

            /// <summary>Whether the block is to be exploded, as WMFIN's Explode option sets it.</summary>
            public bool Explode { get; set; }

            /// <summary>Whether the insertion is asked again once made, as WMFIN's REpeat option sets it.</summary>
            public bool Repeat { get; set; }

            /// <summary>Whether the block is placed as an array of rows and columns, as MINSERT places it: asked after the rotation, made a MINSERT.</summary>
            public bool Array { get; set; }

            /// <summary>The rows of the array, 0 until asked.</summary>
            public short Rows { get; set; }

            /// <summary>The columns of the array.</summary>
            public short Columns { get; set; }

            /// <summary>The distance between the rows.</summary>
            public double RowSpacing { get; set; }

            /// <summary>The distance between the columns.</summary>
            public double ColumnSpacing { get; set; }
        }

        /// <summary>
        /// The block a request names, brought into the drawing where it comes from another drawing's file: a block of that
        /// drawing copied in with what it places, as AutoCAD's DesignCenter brings one; or the whole file made one block of its
        /// name. Where the drawing has a block of the name, the window is asked whether to redefine it, the command line where
        /// no window answers. The name handed on is null, said why, where it cannot be.
        /// </summary>
        private static IEnumerable<CadPrompt> BringIn(
            CadCommandContext c,
            string file,
            string name,
            Action<string> brought
        )
        {
            if (!string.IsNullOrEmpty(file))
            {
                return BringInFile(c, file, string.IsNullOrEmpty(name) ? null : name, true, brought);
            }

            if (string.IsNullOrEmpty(name) || !c.Database.BlockTable.Has(name))
            {
                c.Write(CadTexts.Format("cmd.common.block-not-found", name));
                brought(null);
            }
            else
            {
                brought(c.Database.BlockTable[name].Name);
            }

            return Array.Empty<CadPrompt>();
        }

        /// <summary>
        /// A block of a drawing open in memory (DesignCenter's Insert Block of a drawing not saved yet) brought into the drawing as
        /// <see cref="CadDesignCenter.Add"/> copies it, inside INSERT's own undo step; a block the drawing has by the name is kept
        /// as it is and placed. The name handed on is null, said why, where the block cannot be brought.
        /// </summary>
        private static IEnumerable<CadPrompt> BringInDrawing(
            CadCommandContext c,
            CadDesignCenterDrawing source,
            string name,
            Action<string> brought
        )
        {
            brought(null);

            if (string.IsNullOrEmpty(name) || !source.Database.BlockTable.Has(name))
            {
                c.Write(CadTexts.Format("cmd.common.block-not-found", name));
                return Array.Empty<CadPrompt>();
            }

            c.Session.OpenUndoStep();
            CadDesignCenterResult result = CadDesignCenter.Add(
                c.Document,
                source,
                CadDesignCenterKind.Blocks,
                new[] { name }
            );

            foreach (string failed in result.Failed)
            {
                c.Write(failed);
            }

            if (c.Database.BlockTable.Has(name))
            {
                brought(c.Database.BlockTable[name].Name);
            }

            return Array.Empty<CadPrompt>();
        }

        /// <summary>
        /// A block of another drawing's file, or the whole file as one block of the file's name, brought into the drawing. Where
        /// the drawing has a block of the name, "Block "GB" already exists. Redefine it? [Yes/No] &lt;N&gt;:" is asked, as AutoCAD's
        /// -INSERT asks it, the window first where <paramref name="window"/> says so (the request REDEFINE, the name its
        /// payload, Yes its answer): Yes gives the drawing's block the other's entities, base point and unit, as one edit; No
        /// from the window places the drawing's own, while No (or Enter) at the command line ends the command without placing
        /// anything, matching AutoCAD 2021.
        /// </summary>
        private static IEnumerable<CadPrompt> BringInFile(
            CadCommandContext c,
            string file,
            string block,
            bool window,
            Action<string> brought,
            bool wholeFile = false
        )
        {
            brought(null);
            string whole = block;

            if (whole == null && !TryFileStem(file, out whole))
            {
                c.Write(CadTexts.Format("cmd.blocks.invalid-file-name", file));
                yield break;
            }

            bool redefine = false;

            if (c.Database.BlockTable.Has(whole))
            {
                DxfBlockTableRecord own = c.Database.BlockTable[whole];

                if (own.IsLayout)
                {
                    c.Write(CadTexts.Format("cmd.common.block-not-found", whole));
                    yield break;
                }

                if (ExpertAtLeast(c, 2))
                {
                    redefine = true;
                }
                else
                {
                    CadUiRequestEventArgs asked = window ? c.Session.Ask("REDEFINE", c.Document, own.Name) : null;

                    if (asked != null && asked.Handled)
                    {
                        redefine = string.Equals(asked.Answer, "Yes", StringComparison.OrdinalIgnoreCase);
                    }
                    else
                    {
                        yield return RedefineBlockPrompt(own.Name);
                        redefine = c.Input.Is("Yes");
                    }

                    if (!redefine)
                    {
                        if (asked != null && asked.Handled)
                        {
                            brought(c.Database.BlockTable[whole].Name);
                        }

                        yield break;
                    }
                }

                if (own.IsFromExternalReference || own.IsDependent)
                {
                    c.Write(CadTexts.Get("cmd.blocks.error-cannot-redefine-xrefs-or-their"));
                    yield break;
                }
            }
            else if (!IsBlockName(whole))
            {
                c.Write(CadTexts.Get("cmd.common.invalid-block-name"));
                yield break;
            }

            DxfDatabase other = OpenOther(c, file);

            if (other == null)
            {
                yield break;
            }

            bool ofFile =
                wholeFile
                || block == null
                || !other.BlockTable.Has(block)
                || other.BlockTable[block].IsLayout
                || other.BlockTable[block].IsFromExternalReference
                || other.BlockTable[block].IsAnonymous;

            if (ofFile && other.BlockTable.Has(whole))
            {
                c.Write(CadTexts.Format("cmd.blocks.block-references-itself-2", whole));
                c.Write("*Invalid*");
                yield break;
            }

            List<string> duplicateBlocks = ofFile ? DuplicateNamedBlocks(other, c.Database) : new List<string>();

            CadSpace space = c.Space;
            IReadOnlyList<string> leftOut = Array.Empty<string>();
            c.Session.RaiseInsertBegins(whole, file);
            c.Session.RaiseDeepCloneBegins(null);
            c.Session.RaiseInsertOther();
            // Esc stops it until the drawing is being written, and the edit is taken back.
            using CadProgressMeter meter = c.LongWork(CadTexts.Get("cmd.blocks.inserting-objects"));
            CadEditResult result = c.Apply(
                new[]
                {
                    new CadEditRecord(
                        CadEditRecordKind.TableChanged,
                        null,
                        redefine ? "Redefine block" : "Insert block", // not translated: the name of an edit, read by programs
                        null,
                        whole
                    )
                    {
                        RedefinesBlock = redefine,
                    },
                },
                s =>
                {
                    // The definitions of a file's model space go into a block.
                    using IDisposable lent = CadDefinitionWords.Measuring(
                        s.Document,
                        s.Database,
                        ofFile ? other.ModelSpace : Enumerable.Empty<DxfEntity>()
                    );

                    if (redefine)
                    {
                        DxfBlockTableRecord from = ofFile ? null : other.BlockTable[block];
                        Redefine(s.Database.BlockTable[whole], other, from, InsertShare);
                        leftOut = (from ?? other.ModelSpace).Any() ? s.Database.CopyWarnings : Array.Empty<string>();
                        s.Database.DropUnreadOf(s.Database.BlockTable[whole]);
                    }
                    else if (ofFile)
                    {
                        s.Database.Insert(whole, other, true, meter.Part(0.0, InsertShare), meter.Token);
                        leftOut = s.Database.CopyWarnings;
                    }
                    else
                    {
                        // An INSERT of the block made in the other drawing and copied over brings the block with what it places, as
                        // AutoCAD's deep clone does; the copy itself is taken out again, the block staying.
                        var carrier = new DxfBlockReference(GeoPoint3.Origin, other.BlockTable[block]);
                        other.ModelSpace.AppendEntity(carrier);
                        IReadOnlyList<DxfEntity> copies = other.WblockCloneObjects(
                            new[] { carrier },
                            space.Block,
                            meter.Part(0.0, InsertShare),
                            meter.Token
                        );
                        leftOut = s.Database.CopyWarnings;

                        foreach (DxfEntity copy in copies)
                        {
                            copy.Erase();
                        }
                    }

                    SyncRasterVariablesUnit(s.Database);
                }
            );

            c.Session.RaiseDeepCloneEnds(null, null, result.Succeeded);
            c.Session.RaiseInsertEnds(whole, file, result.Succeeded);

            if (!result.Succeeded)
            {
                meter.Token.ThrowIfCancellationRequested();
            }

            if (result.Succeeded)
            {
                foreach (string duplicate in duplicateBlocks)
                {
                    c.Write(CadTexts.Line("cmd.blocks.duplicate-definition-of-block-ignored", duplicate));
                }

                if (redefine && c.Database.BlockTable.Has(whole))
                {
                    c.Write(CadTexts.Format("cmd.blocks.block-redefined", c.Database.BlockTable[whole].Name));
                }

                SayLeftOut(c, leftOut);
            }

            brought(result.Succeeded && c.Database.BlockTable.Has(whole) ? c.Database.BlockTable[whole].Name : null);
        }

        /// <summary>
        /// Named non-layout, non-anonymous, non-xref blocks in <paramref name="source"/> whose names already exist
        /// in <paramref name="target"/>, in <paramref name="source"/>'s block table order.
        /// </summary>
        private static List<string> DuplicateNamedBlocks(DxfDatabase source, DxfDatabase target)
        {
            var duplicates = new List<string>();

            foreach (DxfBlockTableRecord candidate in source.BlockTable)
            {
                string candidateName = candidate.Name;

                if (
                    !candidate.IsLayout
                    && !candidate.IsAnonymous
                    && !candidateName.StartsWith("*", StringComparison.Ordinal)
                    && !candidate.IsFromExternalReference
                    && !candidate.IsDependent
                    && target.BlockTable.Has(candidateName)
                )
                {
                    duplicates.Add(candidateName);
                }
            }

            return duplicates;
        }

        /// <summary>
        /// The full path of a drawing file a command names, found as AutoCAD 2021 searches for one (measured in accoreconsole):
        /// the path as given (a full path, or one from the current folder); a bare name then in the folder of the drawing and in
        /// each of the support folders, a path with a folder then from the folder of the drawing; null where it is in none. A
        /// path with a folder is never searched for by its file's name alone: <c>D:\no\such\door.dwg</c> is not found where a
        /// <c>door.dwg</c> is in the folder of the drawing. <c>-INSERT detail1</c> of a drawing in <c>D:\Plans</c> finds
        /// <c>D:\Plans\detail1.dwg</c>.
        /// </summary>
        private static string FindDrawingFile(CadCommandContext c, string file)
        {
            if (TryFullPath(file, out string given) && FileThere(c, given))
            {
                return given;
            }

            if (file.IndexOfAny(new[] { '\\', '/', ':' }) < 0)
            {
                return c.Document.Xrefs.Locate(file, c.Document.DrawingFolder);
            }

            string folder = c.Document.DrawingFolder;

            if (folder == null || Path.IsPathRooted(file))
            {
                return null;
            }

            try
            {
                return TryFullPath(Path.Combine(folder, file), out string beside) && FileThere(c, beside)
                    ? beside
                    : null;
            }
            catch (ArgumentException)
            {
                return null;
            }
        }

        /// <summary>Reads another drawing's file, null, said why, where it cannot be read.</summary>
        private static DxfDatabase OpenOther(CadCommandContext c, string file)
        {
            try
            {
                DxfDatabase other = CadDrawingFile.Open(file);
                SayUnread(c, other, file);
                return other;
            }
            catch (Exception exception)
                when (exception is IOException
                    || exception is UnauthorizedAccessException
                    || exception is ArgumentException
                    || exception is NotSupportedException
                    || exception is FormatException
                    || exception is InvalidDataException
                )
            {
                c.Write(CadTexts.Format("cmd.common.cannot-read", file, exception.Message));
                return null;
            }
        }

        /// <summary>Says what reading another drawing's file left out of it (<see cref="DxfDatabase.Unread"/>).</summary>
        private static void SayUnread(CadCommandContext c, DxfDatabase other, string file)
        {
            foreach (string line in CadReadLoss.Sentences(other, CadSettingsFile.FileNameOf(file)))
            {
                c.Write(line);
            }
        }

        /// <summary>
        /// Says what a copy from another drawing left behind (<see cref="DxfDatabase.CopyWarnings"/>): a solid the drawing's
        /// version cannot hold, an entity of a DWG that was not read.
        /// </summary>
        internal static void SayLeftOut(CadCommandContext c, IEnumerable<string> leftOut)
        {
            foreach (string said in leftOut)
            {
                c.Write(said);
            }
        }

        /// <summary>
        /// Says which entities of a DWG the library does not read were left behind by a copy to another drawing: those of the
        /// block given, of the blocks the copied entities place and of the blocks placed in these. Says nothing where there
        /// are none.
        /// </summary>
        private static void SayNotCopied(
            CadCommandContext c,
            DxfDatabase source,
            IEnumerable<DxfEntity> copied,
            DxfBlockTableRecord from = null
        )
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var blocks = new List<DxfBlockTableRecord>();
            var waiting = new Stack<DxfEntity>(copied);

            void Take(DxfBlockTableRecord block)
            {
                // By its name: a drawing without handles has none to tell blocks apart by.
                if (block != null && seen.Add(block.Name))
                {
                    blocks.Add(block);

                    foreach (DxfEntity entity in block)
                    {
                        waiting.Push(entity);
                    }
                }
            }

            Take(from);

            while (waiting.Count > 0)
            {
                Take((waiting.Pop() as DxfBlockReference)?.BlockTableRecord);
            }

            if (source.UnreadEntitiesNotCopied(blocks) is string said)
            {
                c.Write(said);
            }
        }

        // How far the meters of INSERT of a drawing and of WBLOCK get as the objects are copied: the rest of INSERT makes the
        // edit's follow-ups, the rest of WBLOCK writes the file.
        private const double InsertShare = 0.9;
        private const double WriteShare = 0.5;

        /// <summary>
        /// Defines a block of the drawing again from another drawing's block, or from its model space where none is given: the
        /// old entities erased, the other's copied in with what they bring, its base point (the other's $INSBASE for a whole
        /// drawing) and unit taken. A block the copies bring that the drawing has already stays the drawing's own.
        /// </summary>
        internal static void Redefine(
            DxfBlockTableRecord record,
            DxfDatabase other,
            DxfBlockTableRecord from,
            double share = 0.0
        )
        {
            CadDynamicBlockMaker.MakePlain(record);

            foreach (DxfEntity old in record.ToList())
            {
                CadArrays.ReleaseOf(record.Item.File.Database, old);
                old.Erase();
            }

            DxfBlockConstraints.Release(record);

            List<DxfEntity> source = from == null ? other.ModelSpace.ToList() : from.ToList();
            DxfUnits units = from == null ? other.Insunits : from.Units;
            record.Origin = from == null ? other.Insbase : from.Origin;
            Keep(() => record.Units = units, record.Units != units);

            if (source.Count > 0)
            {
                CadBodies.CloneLeavingOut(other, source, record, null, false, share, out _);
            }
        }

        /// <summary>
        /// Copies the block record properties that older drawing versions may omit (<c>Comments</c>, <c>Units</c>,
        /// <c>Explodable</c>, <c>BlockScaling</c>) from one block record to another, leaving out any property the
        /// target drawing version cannot hold.
        /// </summary>
        internal static void CopyBlockProperties(DxfBlockTableRecord from, DxfBlockTableRecord to)
        {
            string comments = from.Comments ?? string.Empty;
            Keep(() => to.Comments = comments, (to.Comments ?? string.Empty) != comments);
            Keep(() => to.Units = from.Units, to.Units != from.Units);
            Keep(() => to.Explodable = from.Explodable, to.Explodable != from.Explodable);
            Keep(() => to.BlockScaling = from.BlockScaling, to.BlockScaling != from.BlockScaling);
        }

        /// <summary>Makes a block annotative, or not; a drawing older than R2007 holds no annotative blocks and is left as it is.</summary>
        internal static void KeepAnnotative(DxfBlockTableRecord record, bool annotative)
        {
            if (annotative)
            {
                Keep(() => record.Annotative = DxfAnnotativeStates.True, record.Annotative != DxfAnnotativeStates.True);
                return;
            }

            // GeometryHelper throws NotSupportedException on setting Annotative = False on a block; AutoCAD 2021 clears
            // it by setting the second 1070 of AcadAnnotative's AnnotativeData to 0 (and removing AcadAnnoPO).
            Keep(
                () =>
                    record.XData = new[]
                    {
                        new DxfTypedValue(1001, "AcadAnnotative"),
                        new DxfTypedValue(1000, "AnnotativeData"),
                        new DxfTypedValue(1002, "{"),
                        new DxfTypedValue(1070, "1"),
                        new DxfTypedValue(1070, "0"),
                        new DxfTypedValue(1002, "}"),
                    },
                record.Annotative == DxfAnnotativeStates.True
            );
        }

        /// <summary>
        /// Places one INSERT: the point, scale and rotation asked where they are to be specified on screen, as AutoCAD's INSERT
        /// asks them, then the values of its attributes (ATTREQ 1; with ATTREQ 0 their defaults), then the INSERT made, exploded
        /// where asked.
        /// </summary>
        private static IEnumerable<CadPrompt> Place(
            CadCommandContext c,
            string name,
            Placing placing,
            bool askPoint,
            bool askScale,
            bool askRotation,
            bool explode
        )
        {
            // A block that places the block being edited would make it place itself; the library refuses that, and the words are
            // those of BLOCK.
            if (Places(c.Database, name, c.Space.Block.Name, new HashSet<string>(StringComparer.OrdinalIgnoreCase)))
            {
                c.Write(CadTexts.Format("cmd.blocks.block-references-itself", name));
                yield break;
            }

            DxfBlockTableRecord record = c.Database.BlockTable[name];
            bool uniform = record.BlockScaling == DxfBlockScaling.Uniform || explode;
            GeoVector3 shift = new GeoVector3(0.0, 0.0, 0.0);
            bool scaleGiven = false;
            bool rotationGiven = false;
            double unitFactor = UnitFactor(c.Session, c.Database, record);
            GeoPoint3 origin = record.Origin;
            var items = new Lazy<IReadOnlyList<DisplayItem2>>(() => CadBlockDrag.ItemsOf(c.Document, name));

            // The block dragged with the cursor as each of the point, scale and rotation is asked, as AutoCAD drags it.
            CadBlockDrag DragOf(CadBlockDragMode mode) =>
                !c.Session.DragsObjects
                    ? null
                    : new CadBlockDrag(
                        name,
                        items,
                        mode,
                        new GeoPoint2(placing.Point.X, placing.Point.Y),
                        placing.Scale,
                        c.Session.Ucs.AngleToWorld(placing.Rotation),
                        shift,
                        origin,
                        unitFactor,
                        c.Session
                    );

            // The conversion stands in a field of ten, as AutoCAD 2021 writes it ("Units: Millimeters   Conversion:    1.0000");
            // WMFIN calls the units of its block of inches "Unitless". A block placed again by REpeat says it once, and
            // -INSERT *<block> omits the line (applying unit conversion silently).
            if (!placing.Again && !placing.StarExplode)
            {
                c.Write(
                    CadTexts.Format(
                        "cmd.blocks.units-conversion",
                        placing.Wmf ? "Unitless" : UnitName(record.Units),
                        Length(unitFactor).PadLeft(10)
                    )
                );
            }

            double nought = c.Session.Tolerance.EqualPoint;

            if (
                !askScale
                && (
                    !IsNonZeroScale(placing.Scale.X)
                    || !IsNonZeroScale(placing.Scale.Y)
                    || !IsNonZeroScale(placing.Scale.Z)
                )
            )
            {
                c.Write(CadTexts.Get("cmd.common.value-nonzero"));
                yield break;
            }

            // A scale that was given, not asked (as by a palette), is X on all three axes for a record placed that scales only
            // uniformly, before the drag shows it; an exploded INSERT keeps its three, as AutoCAD 2021's -INSERT asks X and Y (pd2).
            if (!askScale && record.BlockScaling == DxfBlockScaling.Uniform)
            {
                placing.Scale = new GeoVector3(placing.Scale.X, placing.Scale.X, placing.Scale.X);
            }

            // Insertion cycling: the place reached with Ctrl, kept from one drag of the insertion point to the next.
            int cycle = 0;
            GeoVector3 given = shift;
            var cyclingPoints = new Lazy<List<GeoPoint3>>(() => CadInsertionCycling.PointsOf(record));

            CadBlockDrag PointDrag()
            {
                CadBlockDrag drag = DragOf(CadBlockDragMode.Point);
                drag?.SetCycle(new[] { given }.Concat(cyclingPoints.Value.Select(p => origin - p)).ToList(), cycle);
                return drag;
            }

            if (askPoint && placing.StarExplode)
            {
                yield return CadPrompt
                    .ForPoint(CadTexts.Get("cmd.blocks.specify-insertion-point-for-block"))
                    .Dragging(DragOf(CadBlockDragMode.Point));

                if (!c.Input.IsPoint)
                {
                    yield break;
                }

                placing.Point = InputPoint3(c);
            }
            else if (askPoint)
            {
                while (true)
                {
                    string[] insertKeywords = uniform
                        ? (placing.Wmf || placing.Options ? InsertUniformKeywordsWithExplode : InsertUniformKeywords)
                        : (placing.Wmf || placing.Options ? InsertKeywordsWithExplode : InsertKeywords);
                    CadBlockDrag dragged = PointDrag();
                    yield return CadPrompt
                        .ForPoint(CadTexts.Get("cmd.common.specify-insertion-point"), null, insertKeywords)
                        .Dragging(dragged);

                    if (dragged != null)
                    {
                        cycle = dragged.CycleIndex;
                        shift = dragged.Shift;
                    }

                    if (c.Input.IsPoint)
                    {
                        placing.Point = InputPoint3(c);
                        break;
                    }

                    if ((placing.Wmf || placing.Options) && (c.Input.Is("Explode") || c.Input.Is("REpeat")))
                    {
                        bool exploding = c.Input.Is("Explode");
                        bool yes = true;

                        // -INSERT's REpeat is asked nothing: the block is placed again until Enter. WMFIN asks Yes or No.
                        if (exploding || placing.Wmf)
                        {
                            yield return CadPrompt.ForKeyword(
                                exploding
                                    ? CadTexts.Get("cmd.blocks.explode-block")
                                    : CadTexts.Get("cmd.blocks.repeat-insertion-of-block"),
                                new[] { "Yes", "No" },
                                "Yes"
                            );
                            yes = !c.Input.Is("No");
                        }

                        if (exploding)
                        {
                            explode = yes;
                            placing.Explode = yes;

                            // AutoCAD 2021's -INSERT asks the scale of a block it explodes as it asks any block's (pd2: X and Y).
                            if (placing.Options)
                            {
                                uniform = record.BlockScaling == DxfBlockScaling.Uniform;
                            }
                        }
                        else
                        {
                            placing.Repeat = yes;
                        }

                        continue;
                    }

                    if (c.Input.Is("Basepoint"))
                    {
                        yield return CadPrompt.ForPoint(CadTexts.Get("cmd.common.specify-base-point"));

                        if (c.Input.IsPoint)
                        {
                            // The point of the block that comes to the insertion point, in place of its origin.
                            shift = record.Origin - InputPoint3(c);
                            given = shift;
                            cycle = 0;
                        }

                        continue;
                    }

                    if (c.Input.Is("Rotate"))
                    {
                        yield return CadPrompt
                            .ForAngle(CadTexts.Get("cmd.common.specify-rotation-angle"), null, null, Number(0.0))
                            .Turning();

                        if (c.Input.Kind == CadInputKind.Number)
                        {
                            placing.Rotation = c.Input.Number;
                            rotationGiven = true;
                        }

                        continue;
                    }

                    if (c.Input.Is("Scale") || (!uniform && (c.Input.Is("X") || c.Input.Is("Y") || c.Input.Is("Z"))))
                    {
                        string axis = c.Input.Is("Scale") ? null : c.Input.Text;
                        double? preset = null;

                        foreach (
                            CadPrompt prompt in AskNonZeroScale(
                                c,
                                axis == null
                                    ? CadTexts.Get("cmd.blocks.specify-scale-factor-for-xyz-axes")
                                    : CadTexts.Format("cmd.blocks.specify-scale-factor", axis),
                                Number(1.0),
                                null,
                                null,
                                v => preset = v
                            )
                        )
                        {
                            yield return prompt;
                        }

                        if (preset.HasValue)
                        {
                            double f = preset.Value;
                            GeoVector3 now = placing.Scale;
                            placing.Scale =
                                axis == null ? new GeoVector3(f, f, f)
                                : axis == "X" ? new GeoVector3(f, now.Y, now.Z)
                                : axis == "Y" ? new GeoVector3(now.X, f, now.Z)
                                : new GeoVector3(now.X, now.Y, f);
                            scaleGiven = true;
                        }

                        continue;
                    }

                    yield break;
                }
            }

            if (askScale && !scaleGiven)
            {
                if (uniform)
                {
                    double? factor = null;

                    foreach (
                        CadPrompt prompt in AskNonZeroScale(
                            c,
                            CadTexts.Get("cmd.blocks.specify-scale-factor-for-xyz-axes"),
                            placing.StarExplode ? null : Length(1.0),
                            1.0,
                            DragOf(CadBlockDragMode.Scale),
                            v => factor = v,
                            placing.StarExplode ? CadTexts.Get("cmd.common.requires-numeric-value") : null,
                            placing.StarExplode
                        )
                    )
                    {
                        yield return prompt;
                    }

                    if (!factor.HasValue)
                    {
                        yield break;
                    }

                    placing.Scale = new GeoVector3(factor.Value, factor.Value, factor.Value);
                }
                else
                {
                    GeoPoint2 at = new GeoPoint2(placing.Point.X, placing.Point.Y);
                    double? x = null;
                    double? y = null;
                    double? z = null;
                    bool fromCorner = false;

                    while (true)
                    {
                        // No rubber band: a number typed is a scale, not a distance along it; a point picked is the opposite corner all the same.
                        yield return CadPrompt
                            .ForPoint(
                                CadTexts.Get("cmd.blocks.enter-x-scale-factor-specify-opposite"),
                                null,
                                new[] { "Corner", "XYZ" },
                                "1",
                                true
                            )
                            .Dragging(DragOf(CadBlockDragMode.Corner));

                        if (c.Input.Is("Corner"))
                        {
                            yield return CadPrompt
                                .ForPoint(CadTexts.Get("cmd.common.specify-opposite-corner"), at)
                                .Dragging(DragOf(CadBlockDragMode.Corner));

                            if (!c.Input.IsPoint)
                            {
                                yield break;
                            }
                        }
                        else if (c.Input.Is("XYZ"))
                        {
                            foreach (
                                CadPrompt prompt in AskNonZeroScale(
                                    c,
                                    CadTexts.Get("cmd.blocks.specify-x-scale-factor"),
                                    Length(1.0),
                                    1.0,
                                    null,
                                    v => x = v
                                )
                            )
                            {
                                yield return prompt;
                            }

                            if (!x.HasValue)
                            {
                                yield break;
                            }

                            foreach (
                                CadPrompt prompt in AskNonZeroScale(
                                    c,
                                    CadTexts.Get("cmd.blocks.specify-y-scale-factor"),
                                    CadTexts.Get("cmd.blocks.use-x-scale-factor"),
                                    x.Value,
                                    null,
                                    v => y = v
                                )
                            )
                            {
                                yield return prompt;
                            }

                            if (!y.HasValue)
                            {
                                yield break;
                            }

                            foreach (
                                CadPrompt prompt in AskNonZeroScale(
                                    c,
                                    CadTexts.Get("cmd.blocks.specify-z-scale-factor"),
                                    CadTexts.Get("cmd.blocks.use-x-scale-factor"),
                                    x.Value,
                                    null,
                                    v => z = v
                                )
                            )
                            {
                                yield return prompt;
                            }

                            if (!z.HasValue)
                            {
                                yield break;
                            }

                            break;
                        }

                        if (c.Input.IsPoint)
                        {
                            // The opposite corner of a unit square: its sides the scales along the UCS's X and Y.
                            GeoVector2 corner = c.Session.Ucs.ToUcs(c.Input.Point - at);
                            x = corner.X;
                            y = corner.Y;
                            fromCorner = true;
                            break;
                        }

                        if (c.Input.Kind == CadInputKind.Text)
                        {
                            if (
                                !double.TryParse(
                                    c.Input.Text,
                                    NumberStyles.Float,
                                    CultureInfo.InvariantCulture,
                                    out double typed
                                )
                            )
                            {
                                c.Write(CadTexts.Get("cmd.blocks.x2d-corner-point-or-option-keyword"));
                                continue;
                            }

                            if (!IsNonZeroScale(typed))
                            {
                                c.Write(CadTexts.Get("cmd.common.value-nonzero"));
                                continue;
                            }

                            x = typed;
                            break;
                        }

                        break;
                    }

                    x = x ?? 1.0;

                    if (y == null)
                    {
                        foreach (
                            CadPrompt prompt in AskNonZeroScale(
                                c,
                                CadTexts.Get("cmd.blocks.enter-y-scale-factor"),
                                CadTexts.Get("cmd.blocks.use-x-scale-factor"),
                                x.Value,
                                null,
                                v => y = v,
                                CadTexts.Get("cmd.common.requires-numeric-value")
                            )
                        )
                        {
                            yield return prompt;
                        }

                        if (!y.HasValue)
                        {
                            yield break;
                        }
                    }

                    // A corner on a UCS axis gives a side of nought to the tolerance, not exactly (a turned UCS leaves 1E-16).
                    double zScale = z ?? Math.Abs(x.Value);

                    if (
                        (fromCorner && (Math.Abs(x.Value) <= nought || Math.Abs(y.Value) <= nought))
                        || !IsNonZeroScale(x.Value)
                        || !IsNonZeroScale(y.Value)
                        || !IsNonZeroScale(zScale)
                    )
                    {
                        c.Write(CadTexts.Get("cmd.common.value-nonzero"));
                        yield break;
                    }

                    placing.Scale = new GeoVector3(x.Value, y.Value, zScale);
                }
            }

            if (askRotation && !rotationGiven)
            {
                yield return CadPrompt
                    .ForAngle(
                        CadTexts.Get("cmd.common.specify-rotation-angle"),
                        new GeoPoint2(placing.Point.X, placing.Point.Y),
                        null,
                        Number(0.0)
                    )
                    .Turning()
                    .Dragging(DragOf(CadBlockDragMode.Rotation));

                if (c.Input.Kind == CadInputKind.Number)
                {
                    placing.Rotation = c.Input.Number;
                }
            }

            // MINSERT asks the rows, columns and their distances once the block's place, scale and turn are known.
            if (placing.Array)
            {
                foreach (CadPrompt prompt in ArrayCells(c, placing))
                {
                    yield return prompt;
                }

                if (placing.Rows == 0)
                {
                    yield break;
                }
            }

            var values = new List<string>();

            // ATTREQ 0 gives each attribute its default without asking, as AutoCAD's.
            if (!explode && c.Remembered("attreq", 1.0) < 0.5)
            {
                values.AddRange(Definitions(record).Select(DefaultOf));
            }
            else if (
                !explode
                && !c.Session.IsScriptRunning
                && c.Remembered("attdia", 0.0) >= 0.5
                && AttributeValuesAsked(c, record, values)
            )
            {
                // ATTDIA 1: the Edit Attributes dialog gave the values.
            }
            else if (!explode)
            {
                foreach (CadPrompt prompt in AttributeValues(c, record, values))
                {
                    yield return prompt;
                }
            }

            double angle = c.Session.Ucs.AngleToWorld(placing.Rotation);
            GeoPoint3 point = placing.Point;
            GeoVector3 scale = placing.Scale;

            if (
                !IsNonZeroScale(scale.X * unitFactor)
                || !IsNonZeroScale(scale.Y * unitFactor)
                || !IsNonZeroScale(scale.Z * unitFactor)
            )
            {
                c.Write(CadTexts.Get("cmd.blocks.scale-factor-is-out-of-range"));
                yield break;
            }

            // The base point picked comes to the insertion point: the INSERT moved by where the block's origin then lands, the
            // shift scaled as the block is, its units made the drawing's too.
            if (shift.X != 0.0 || shift.Y != 0.0 || shift.Z != 0.0)
            {
                GeoTransform3 turn = GeoTransform3.RotationAxis(GeoPoint3.Origin, Up, angle);
                GeoVector3 scaled = new GeoVector3(
                    shift.X * scale.X * unitFactor,
                    shift.Y * scale.Y * unitFactor,
                    shift.Z * scale.Z * unitFactor
                );
                point = point + turn.Transform(scaled);
            }

            CadSpace space = c.Space;
            var untied = new List<string>();
            CadEditResult result = c.Apply(null, s =>
            {
                DxfBlockTableRecord block = s.Database.BlockTable[name];
                DxfBlockReference insert = placing.Array
                    ? new DxfMInsertBlock(
                        point,
                        block,
                        placing.Columns,
                        placing.Rows,
                        placing.ColumnSpacing,
                        placing.RowSpacing
                    )
                    : new DxfBlockReference(point, block);
                s.Append(space, Current(c, insert));
                double factor = UnitFactor(c.Session, s.Database, block);
                insert.ScaleFactors = new GeoVector3(scale.X * factor, scale.Y * factor, scale.Z * factor);
                insert.Rotation = angle;

                if (!explode)
                {
                    FillInsert(s, space, insert, block, values);
                    return;
                }

                if (!block.Explodable)
                {
                    throw new InvalidOperationException(
                        CadTexts.Format("cmd.blocks.the-block-may-not-be-exploded", name)
                    );
                }

                // What the scales given would lose: the block is left inserted, not exploded.
                string left = LostByExploding(insert);

                if (left != null)
                {
                    c.Write(CadTexts.Format("cmd.blocks.the-block-reference-is-left-as", left));
                    FillInsert(s, space, insert, block, values);
                    return;
                }

                var explodedDimensions = new List<DxfDimension>();

                IReadOnlyList<DxfEntity> pieces = CadDefinitionWords.Explode(c.Document, insert);
                CadLeaderNotes.PointToNone(pieces);
                List<KeyValuePair<DxfLeader, DxfEntity>> noted = CadLeaderNotes.PairExploded(insert, pieces);
                CadTableEditor.ScaleStyledWords(insert, pieces);
                pieces = CadConstructionGeometry.Exploded(insert, pieces);
                List<KeyValuePair<DxfEntity, DxfEntity>> tied = CadConstraints.PairExploded(insert, pieces);
                CadConstraints.Exploding held = CadConstraints.ReadExploded(s.Database, insert, ref pieces);

                foreach (DxfEntity piece in pieces)
                {
                    s.Append(space, piece);
                    CollectExplodedDimension(insert, piece, explodedDimensions);
                }

                CadEntityCopy.KeepNestedClips(insert, pieces);
                CadLeaderNotes.TieExploded(noted);
                insert.Erase();
                if (held != null)
                {
                    CadConstraints.WriteExploded(s, space, new[] { held });
                }

                if (placing.DropDefinition && block.GetBlockReferences(true).Count == 0)
                {
                    block.Erase();
                }

                RedrawExplodedDimensions(s.Database, explodedDimensions);

                if (tied != null)
                {
                    untied.AddRange(CadDimAssociation.TieExploded(s, tied));
                }
            });

            placing.Placed = result.Succeeded;

            if (result.Succeeded)
            {
                foreach (string notice in untied)
                {
                    c.Write(notice);
                }
            }

            if (result.Succeeded)
            {
                c.Session.LastBlock = placing.StarExplode ? "*" + name : name;
            }
        }

        /// <summary>Whether a scale factor is finite and not zero; scale factors are dimensionless so small positive factors such as 0.0005 are accepted.</summary>
        private static bool IsNonZeroScale(double value) =>
            !double.IsNaN(value) && !double.IsInfinity(value) && value != 0.0;

        /// <summary>Asks a finite nonzero (or strictly positive when <paramref name="positiveOnly"/>) scale factor, repeating on refusal; returns <paramref name="defaultValue"/> on Enter when provided.</summary>
        private static IEnumerable<CadPrompt> AskNonZeroScale(
            CadCommandContext c,
            string message,
            string defaultText,
            double? defaultValue,
            CadBlockDrag drag,
            Action<double> got,
            string refusal = null,
            bool positiveOnly = false
        )
        {
            while (true)
            {
                CadPrompt prompt = CadPrompt.ForDistance(message, null, null, defaultText);

                if (refusal != null)
                {
                    prompt = prompt.Refusing(refusal);
                }

                if (drag != null)
                {
                    prompt = prompt.Dragging(drag);
                }

                yield return prompt;

                if (c.Input.IsNone)
                {
                    if (defaultValue.HasValue)
                    {
                        got(defaultValue.Value);
                    }

                    yield break;
                }

                if (c.Input.Kind != CadInputKind.Number)
                {
                    yield break;
                }

                if (positiveOnly && (!IsNonZeroScale(c.Input.Number) || c.Input.Number <= 0.0))
                {
                    c.Write(CadTexts.Get("cmd.common.value-positive-nonzero"));
                    continue;
                }

                if (!IsNonZeroScale(c.Input.Number))
                {
                    c.Write(CadTexts.Get("cmd.common.value-nonzero"));
                    continue;
                }

                got(c.Input.Number);
                yield break;
            }
        }

        /// <summary>
        /// Gives an INSERT just placed its attributes (<see cref="AddAttributes"/>), and, for an annotative block, the annotation
        /// scale it is made at, as AutoCAD 2021's -INSERT makes it: its factors multiplied by that scale's (50 for 1 at 1:50), a
        /// context of the scale, and one for each attribute.
        /// </summary>
        internal static void FillInsert(
            CadEditScope s,
            CadSpace space,
            DxfBlockReference insert,
            DxfBlockTableRecord block,
            IReadOnlyList<string> values
        )
        {
            AddAttributes(s.Document, insert, block, values);
            DxfAnnotationScale current =
                block.Annotative == DxfAnnotativeStates.True ? CurrentScale(s.Database, space.IsModel) : null;

            if (current != null)
            {
                foreach (DxfAttributeReference attribute in insert.AttributeCollection)
                {
                    attribute.AddFirstAttributeContext(current);
                }

                insert.AddContext(current);
            }
        }

        /// <summary>
        /// Asks the value of each attribute an INSERT of a block gets, as AutoCAD asks with ATTREQ 1 and ATTDIA 0: "Enter
        /// attribute values", then the prompt of each definition that is not preset with its default, in the order of the block;
        /// then "Verify attribute values" and each of those that are to be verified again.
        /// </summary>
        private static IEnumerable<CadPrompt> AttributeValues(
            CadCommandContext c,
            DxfBlockTableRecord record,
            List<string> values
        )
        {
            List<DxfAttributeDefinition> definitions = Definitions(record);

            foreach (DxfAttributeDefinition definition in definitions)
            {
                values.Add(DefaultOf(definition));
            }

            if (definitions.All(d => d.Preset))
            {
                yield break;
            }

            c.Write(CadTexts.Get("cmd.blocks.enter-attribute-values"));

            for (int i = 0; i < definitions.Count; i++)
            {
                if (definitions[i].Preset)
                {
                    continue;
                }

                if (definitions[i].IsMTextAttributeDefinition)
                {
                    int idx = i;

                    foreach (
                        CadPrompt prompt in AskMultilineAttributeValue(c, PromptOf(definitions[i]), values[i], v =>
                            values[idx] = v
                        )
                    )
                    {
                        yield return prompt;
                    }
                }
                else
                {
                    yield return CadPrompt
                        .ForString(PromptOf(definitions[i]), definitions[i].TextString)
                        .AllowingSpaces();

                    if (c.Input.Kind == CadInputKind.Text)
                    {
                        values[i] = c.Input.Text;
                    }
                }
            }

            if (!definitions.Any(d => d.Verifiable && !d.Preset))
            {
                yield break;
            }

            c.Write(CadTexts.Get("cmd.blocks.verify-attribute-values"));

            for (int i = 0; i < definitions.Count; i++)
            {
                if (definitions[i].Preset || !definitions[i].Verifiable)
                {
                    continue;
                }

                if (definitions[i].IsMTextAttributeDefinition)
                {
                    int idx = i;

                    foreach (
                        CadPrompt prompt in AskMultilineAttributeValue(c, PromptOf(definitions[i]), values[i], v =>
                            values[idx] = v
                        )
                    )
                    {
                        yield return prompt;
                    }
                }
                else
                {
                    yield return CadPrompt.ForString(PromptOf(definitions[i]), values[i]).AllowingSpaces();

                    if (c.Input.Kind == CadInputKind.Text)
                    {
                        values[i] = c.Input.Text;
                    }
                }
            }
        }

        /// <summary>
        /// Asks a multiline attribute's lines on the command line, as AutoCAD 2021 asks them during -INSERT:
        /// prints "<paramref name="prompt"/> - default value:" with each current line indented four spaces when non-empty,
        /// then asks "<paramref name="prompt"/> &lt;accept default&gt;:" (or "<paramref name="prompt"/>:" when empty) and
        /// loops "Next line or &lt;done&gt;:" until an empty line, joining typed lines with <c>\P</c>.
        /// </summary>
        private static IEnumerable<CadPrompt> AskMultilineAttributeValue(
            CadCommandContext c,
            string prompt,
            string current,
            Action<string> set
        )
        {
            bool hasDefault = !string.IsNullOrEmpty(current);

            if (hasDefault)
            {
                c.Write(CadTexts.Format("cmd.blocks.default-value", prompt));

                foreach (string line in current.Split(new[] { "\\P" }, StringSplitOptions.None))
                {
                    c.Write("    " + line);
                }

                c.Write(string.Empty);
                yield return CadPrompt.ForString(prompt, "accept default").AllowingSpaces();
            }
            else
            {
                yield return CadPrompt.ForString(prompt).AllowingSpaces();
            }

            if (c.Input.Kind != CadInputKind.Text || c.Input.Text.Length == 0)
            {
                yield break;
            }

            var lines = new List<string> { c.Input.Text };

            while (true)
            {
                yield return CadPrompt.ForString(CadTexts.Get("cmd.blocks.next-line-or"), "done").AllowingSpaces();

                if (c.Input.Kind != CadInputKind.Text || c.Input.Text.Length == 0)
                {
                    break;
                }

                lines.Add(c.Input.Text);
            }

            set(string.Join("\\P", lines));
        }

        /// <summary>
        /// Asks the window's Edit Attributes dialog the values of the attributes an INSERT of a block gets, as AutoCAD asks with
        /// ATTDIA 1: a row for each definition not constant, in the order of the block, its default offered; OK takes the
        /// values, Cancel the defaults. False where the block has no such definition or no window answers, so that the command
        /// line asks.
        /// </summary>
        private static bool AttributeValuesAsked(CadCommandContext c, DxfBlockTableRecord record, List<string> values)
        {
            List<DxfAttributeDefinition> definitions = Definitions(record);

            if (definitions.Count == 0)
            {
                return false;
            }

            var request = new CadAttributeValuesRequest(
                c.Document,
                record.Name,
                definitions.Select(d => new CadAttributeValueRow(d.Tag, PromptOf(d), DefaultOf(d))).ToList()
            );

            if (!c.Session.Request("ATTDIA", c.Document, request))
            {
                return false;
            }

            bool ok = request.Action == CadDialogAction.Ok;
            values.AddRange(
                definitions.Select(
                    (d, i) =>
                        ok
                            ? d.IsMTextAttributeDefinition
                                ? ContentsOfLines(request.Rows[i].Value)
                                : (request.Rows[i].Value ?? string.Empty).Replace("\r", string.Empty).Replace("\n", " ")
                            : DefaultOf(d)
                )
            );
            return true;
        }

        /// <summary>
        /// The default an INSERT gives an attribute: the contents of a multiline definition's MTEXT, its lines apart by
        /// <c>\P</c>, as AutoCAD 2021 offers them, else the definition's text.
        /// </summary>
        internal static string DefaultOf(DxfAttributeDefinition definition) =>
            definition.IsMTextAttributeDefinition
                ? definition.MTextAttributeDefinition?.Contents ?? string.Empty
                : definition.TextString;

        /// <summary>
        /// The value an attribute shows: the contents of a multiline attribute's MTEXT, its lines apart by <c>\P</c> as INSERT
        /// offers them (<see cref="DefaultOf"/>), else its text. The text of a multiline attribute is its lines joined by spaces,
        /// which has lost where they broke. An attribute that holds a field shows its text, as it did.
        /// </summary>
        internal static string AttributeValueOf(DxfAttributeReference attribute) =>
            attribute.IsMTextAttribute && !CadFields.Has(attribute)
                ? attribute.MTextAttribute?.Contents ?? attribute.TextString ?? string.Empty
                : attribute.TextString ?? string.Empty;

        /// <summary>The contents of a multiline attribute's MTEXT for words typed in a box: each line break is a <c>\P</c>.</summary>
        private static string ContentsOfLines(string typed) =>
            (typed ?? string.Empty).Replace("\r\n", "\\P").Replace("\n", "\\P").Replace("\r", "\\P");

        private static string PromptOf(DxfAttributeDefinition definition) =>
            string.IsNullOrEmpty(definition.Prompt) ? definition.Tag : definition.Prompt;

        /// <summary>The default source content units from INSUNITSDEFSOURCE (default 1 = Inches).</summary>
        internal static DxfUnits DefaultSourceUnits(CadCommandSession session) =>
            session == null ? DxfUnits.Inches : (DxfUnits)(int)Kept(session, InsunitsDefSourceKey, 1.0);

        /// <summary>The default target drawing units from INSUNITSDEFTARGET (default 1 = Inches).</summary>
        internal static DxfUnits DefaultTargetUnits(CadCommandSession session) =>
            session == null ? DxfUnits.Inches : (DxfUnits)(int)Kept(session, InsunitsDefTargetKey, 1.0);

        /// <summary>The factor that takes a block's units to the drawing's, using INSUNITSDEFSOURCE/INSUNITSDEFTARGET when either is Unitless (0).</summary>
        internal static double UnitFactor(
            CadCommandSession session,
            DxfDatabase database,
            DxfBlockTableRecord record
        ) => UnitFactor(record.Units, database.Insunits, DefaultSourceUnits(session), DefaultTargetUnits(session));

        /// <summary>The factor that takes a block's units to the drawing's, as AutoCAD's INSERT scales by it: 1 where either gives none.</summary>
        internal static double UnitFactor(DxfDatabase database, DxfBlockTableRecord record) =>
            UnitFactor(record.Units, database.Insunits);

        /// <summary>The factor that takes <paramref name="fromUnits"/> to <paramref name="toUnits"/>, substituting <paramref name="defaultSource"/> or <paramref name="defaultTarget"/> when either is <see cref="DxfUnits.Undefined"/>.</summary>
        internal static double UnitFactor(
            DxfUnits fromUnits,
            DxfUnits toUnits,
            DxfUnits defaultSource,
            DxfUnits defaultTarget
        )
        {
            DxfUnits effectiveFrom = fromUnits == DxfUnits.Undefined ? defaultSource : fromUnits;
            DxfUnits effectiveTo = toUnits == DxfUnits.Undefined ? defaultTarget : toUnits;
            return UnitFactor(effectiveFrom, effectiveTo);
        }

        /// <summary>The factor that takes <paramref name="fromUnits"/> to <paramref name="toUnits"/>; 1 where either is unspecified.</summary>
        internal static double UnitFactor(DxfUnits fromUnits, DxfUnits toUnits)
        {
            double from = UnitMillimetres(fromUnits);
            double to = UnitMillimetres(toUnits);
            return from > 0.0 && to > 0.0 ? from / to : 1.0;
        }

        private static CadPrompt RedefineBlockPrompt(string name) =>
            CadPrompt
                .ForKeyword(
                    CadTexts.Format("cmd.blocks.block-already-exists-redefine-it", name),
                    new[] { "Yes", "No" },
                    "N"
                )
                .Refusing(CadTexts.Get("cmd.common.yes-or-no"));

        private static string ObjectActionKeyword(CadBlockObjectAction action) =>
            action == CadBlockObjectAction.ConvertToBlock ? "Convert to block" // not translated: a keyword
            : action == CadBlockObjectAction.Retain ? "Retain"
            : "Delete";

        private static IEnumerable<CadPrompt> AskObjectConversionMode(
            CadCommandContext c,
            CadBlockObjectAction current,
            Action<CadBlockObjectAction> set
        )
        {
            yield return CadPrompt.ForKeyword(
                CadTexts.Get("cmd.blocks.choose-mode-for-selected-object-conversion"),
                new[] { "Convert to block", "Retain", "Delete" },
                ObjectActionKeyword(current)
            );

            if (!c.Input.IsNone)
            {
                set(
                    c.Input.Is("Convert to block") ? CadBlockObjectAction.ConvertToBlock
                    : c.Input.Is("Retain") ? CadBlockObjectAction.Retain
                    : CadBlockObjectAction.Delete
                );
            }
        }

        internal static double UnitMillimetres(DxfUnits units) => CadUnitScale.Millimetres(units);

        /// <summary>
        /// Says a name that is no block of the drawing and no file is not found, as AutoCAD 2021's -INSERT says it: the file
        /// name, then the folders searched (the drawing's own, marked as the current directory, then the support folders), then
        /// "*Invalid*".
        /// </summary>
        private static void WriteFileNotFound(CadCommandContext c, string file)
        {
            c.Write(CadTexts.Format("cmd.blocks.cant-find-file-in-search-path", file));
            string own = c.Document.DrawingFolder;

            if (!string.IsNullOrEmpty(own))
            {
                c.Write(CadTexts.Join("  ", CadTexts.Format("cmd.blocks.current-directory", WithSeparator(own))));
            }

            foreach (string folder in c.Document.SupportFolders)
            {
                if (!string.IsNullOrWhiteSpace(folder))
                {
                    c.Write("  " + WithSeparator(folder));
                }
            }

            c.Write("*Invalid*");
        }

        private static string WithSeparator(string folder) =>
            folder.EndsWith("\\", StringComparison.Ordinal) || folder.EndsWith("/", StringComparison.Ordinal)
                ? folder
                : folder + Path.DirectorySeparatorChar;

        private static string DrawingFileWithDefault(string path) =>
            CadDrawingFile.IsDrawingName(path) ? path : path + ".dwg";

        private static bool TryResolveWriteBlockPath(CadCommandContext c, string path, out string full)
        {
            try
            {
                string withDefault = DrawingFileWithDefault(path);
                string combined =
                    !Path.IsPathRooted(withDefault) && !string.IsNullOrEmpty(c.Document.DrawingFolder)
                        ? Path.Combine(c.Document.DrawingFolder, withDefault)
                        : withDefault;
                full = Path.GetFullPath(combined);
                return !string.IsNullOrEmpty(full);
            }
            catch (Exception exception)
                when (exception is ArgumentException
                    || exception is NotSupportedException
                    || exception is PathTooLongException
                )
            {
                full = null;
                return false;
            }
        }

        private static bool TryGetWritableBlock(CadCommandContext c, string blockName, out DxfBlockTableRecord record)
        {
            record = null;

            if (
                string.IsNullOrEmpty(blockName)
                || !c.Database.BlockTable.Has(blockName)
                || c.Database.BlockTable[blockName].IsLayout
            )
            {
                c.Write(CadTexts.Format("cmd.common.block-not-found", blockName));
                return false;
            }

            DxfBlockTableRecord found = c.Database.BlockTable[blockName];

            if (found.IsFromExternalReference)
            {
                c.Write(CadTexts.Get("cmd.blocks.cannot-wblock-externally-referenced-block"));
                return false;
            }

            record = found;
            return true;
        }

        private static bool TryFileStem(string path, out string stem)
        {
            try
            {
                stem = Path.GetFileNameWithoutExtension(path);
                return !string.IsNullOrEmpty(stem);
            }
            catch (Exception exception)
                when (exception is ArgumentException
                    || exception is NotSupportedException
                    || exception is PathTooLongException
                )
            {
                stem = null;
                return false;
            }
        }

        private static bool TryFullPath(string path, out string full)
        {
            try
            {
                full = Path.GetFullPath(path);
                return !string.IsNullOrEmpty(full);
            }
            catch (Exception exception)
                when (exception is ArgumentException
                    || exception is NotSupportedException
                    || exception is PathTooLongException
                )
            {
                full = null;
                return false;
            }
        }

        /// <summary>A unit as AutoCAD's dialogs name it: Millimeters, Inches; Unitless for none.</summary>
        internal static string UnitName(DxfUnits units) => units == DxfUnits.Undefined ? "Unitless" : units.ToString();

        /// <summary>
        /// WBLOCK (W): the window's Write Block dialog, shown again after each Pick point or Select objects; OK writes the
        /// new drawing. With no window, -WBLOCK's prompts. With FILEDIA 0 the dialog's Browse… asks "Enter name of output
        /// file:" on the command line, a name with no extension given .dwg, and shows the dialog again with it.
        /// </summary>
        private static IEnumerable<CadPrompt> WriteBlock(CadCommandContext c)
        {
            var request = new CadWriteBlockRequest(c.Document)
            {
                Objects = c.Unlocked(c.PreSelected),
                FileDialogs = c.Session.FileDialogs,
            };
            c.ClearsSelection = c.PreSelected.Count > 0;

            while (true)
            {
                request.Action = CadDialogAction.Cancel;

                if (!c.Session.Request("WBLOCK", c.Document, request))
                {
                    foreach (CadPrompt prompt in WriteBlockTyped(c))
                    {
                        yield return prompt;
                    }

                    yield break;
                }

                if (request.Action == CadDialogAction.PickPoint)
                {
                    yield return CadPrompt.ForPoint(CadTexts.Get("cmd.blocks.specify-insertion-base-point"));

                    if (c.Input.IsPoint)
                    {
                        request.BasePoint = InputPoint3(c);
                    }
                }
                else if (request.Action == CadDialogAction.SelectObjects)
                {
                    yield return CadPrompt.ForSelection();
                    request.Objects = c.Unlocked(c.Input.Handles);
                }
                else if (request.Action == CadDialogAction.Browse)
                {
                    yield return CadPrompt.ForString(CadTexts.Get("cmd.blocks.enter-name-of-output-file"));
                    string typed = c.Input.Kind == CadInputKind.Text ? c.Input.Text.Trim().Trim('"') : string.Empty;

                    if (typed.Length > 0)
                    {
                        request.FileName = DrawingFileWithDefault(typed);
                    }
                }
                else if (request.Action == CadDialogAction.Ok)
                {
                    break;
                }
                else
                {
                    yield break;
                }
            }

            WriteBlockFile(c, request);
        }

        /// <summary>
        /// -WBLOCK (-W): "Enter name of output file:", then "Enter name of existing block or [= (block=output file)/* (whole
        /// drawing)] &lt;define new drawing&gt;:"; a new drawing asks its base point and objects, which are erased, as AutoCAD's
        /// -WBLOCK erases them.
        /// </summary>
        private static IEnumerable<CadPrompt> WriteBlockTyped(CadCommandContext c)
        {
            yield return CadPrompt.ForString(CadTexts.Get("cmd.blocks.enter-name-of-output-file"));

            string typed = c.Input.Kind == CadInputKind.Text ? c.Input.Text.Trim().Trim('"') : string.Empty;

            if (typed.Length == 0)
            {
                yield break;
            }

            if (!TryResolveWriteBlockPath(c, typed, out string full))
            {
                c.Write(CadTexts.Format("cmd.blocks.invalid-file-name", typed));
                yield break;
            }

            if (Unanswered(c, full))
            {
                yield break;
            }

            if (File.Exists(CadSettingsFile.LongIfNeeded(full)) && !ExpertAtLeast(c, 2))
            {
                yield return CadPrompt
                    .ForKeyword(
                        CadTexts.Format("cmd.blocks.already-exists-do-you-want-to", full),
                        new[] { "Yes", "No" },
                        "N"
                    )
                    .Refusing(CadTexts.Get("cmd.common.yes-or-no"));

                if (!c.Input.Is("Yes"))
                {
                    yield break;
                }
            }

            var request = new CadWriteBlockRequest(c.Document) { FileName = full };

            foreach (CadPrompt prompt in WriteBlockSource(c, request))
            {
                yield return prompt;
            }
        }

        /// <summary>
        /// What -WBLOCK asks after its file, and EXPORT's Block asks after the file it chose: the block, the whole drawing or
        /// new objects (their base point and the objects), then the file written.
        /// </summary>
        internal static IEnumerable<CadPrompt> WriteBlockSource(CadCommandContext c, CadWriteBlockRequest request)
        {
            while (true)
            {
                yield return CadPrompt.ForString(
                    CadTexts.Prompt(
                        "cmd.blocks.enter-name-of-existing-block-or",
                        "[= (block=output file)/* (whole drawing)]",
                        null
                    ),
                    "define new drawing"
                );
                string answer = c.Input.Kind == CadInputKind.Text ? c.Input.Text.Trim() : string.Empty;

                if (answer == "*")
                {
                    request.Source = CadWriteBlockSource.EntireDrawing;
                    break;
                }

                if (answer.Length > 0)
                {
                    string blockName;

                    if (answer == "=")
                    {
                        if (!TryFileStem(request.FileName, out string stem))
                        {
                            c.Write(CadTexts.Line("cmd.blocks.invalid-file-name", request.FileName));
                            yield break;
                        }

                        blockName = stem;
                    }
                    else
                    {
                        blockName = answer;
                    }

                    if (!TryGetWritableBlock(c, blockName, out _))
                    {
                        continue;
                    }

                    request.Source = CadWriteBlockSource.Block;
                    request.BlockName = blockName;
                    break;
                }

                request.ObjectAction = CadBlockObjectAction.Delete;

                while (true)
                {
                    yield return CadPrompt.ForPoint(
                        CadTexts.Get("cmd.blocks.specify-insertion-base-point"),
                        null,
                        new[] { "mOde" }
                    );

                    if (c.Input.Is("mOde"))
                    {
                        foreach (
                            CadPrompt prompt in AskObjectConversionMode(c, request.ObjectAction, mode =>
                                request.ObjectAction = mode
                            )
                        )
                        {
                            yield return prompt;
                        }

                        continue;
                    }

                    break;
                }

                if (!c.Input.IsPoint)
                {
                    yield break;
                }

                request.BasePoint = InputPoint3(c);

                foreach (CadPrompt prompt in c.SelectObjects())
                {
                    yield return prompt;
                }

                request.Objects = c.Selected;
                break;
            }

            WriteBlockFile(c, request);
        }

        /// <summary>Erases every group of the copy of a drawing written whole, as AutoCAD 2021's WBLOCK * writes none, named or not.</summary>
        private static void LeaveOutGroups(DxfDatabase target)
        {
            foreach (
                DxfGroup group in target.GroupDictionary?.Select(e => e.Value).OfType<DxfGroup>().ToList()
                    ?? new List<DxfGroup>()
            )
            {
                group.Erase();
            }
        }

        /// <summary>
        /// Works out the fields of a drawing WBLOCK is about to write as a save of it under its own name, so that Filename names the
        /// file written, as AutoCAD 2021's does; a drawing with no field is left as it is.
        /// </summary>
        private static void UpdateFieldsOfWritten(DxfDatabase target, string path)
        {
            if (!CadFields.HasFieldList(target))
            {
                return;
            }

            CadDocument written = CadDocument.From(target, path, true);
            written.UpdateFields(CadFieldContexts.Save, VariableLookup(written));
        }

        /// <summary>
        /// Writes the new drawing a request describes: for objects or a block, from the presenter's metric template with the
        /// base point or block origin at the origin; for the entire drawing, a copy of the drawing preserving its header
        /// variables and Paper Space layouts with unreferenced symbols purged; then, for objects, what becomes of them, as one
        /// edit of this drawing. The file is written first and stays, as AutoCAD's: a DWG of AutoCAD 2018 by default (or where
        /// its name ends in .dwg), what the DWG writer does not write yet said on the command line, else a DXF.
        /// </summary>
        internal static void WriteBlockFile(CadCommandContext c, CadWriteBlockRequest request)
        {
            string path = (request.FileName ?? string.Empty).Trim();

            if (path.Length == 0)
            {
                c.Write(CadTexts.Get("cmd.blocks.no-file-name-given"));
                return;
            }

            List<DxfEntity> entities = null;
            GeoVector3 shift = new GeoVector3(0.0, 0.0, 0.0);
            GeoTransform3 placing = null;
            string leftOut;
            IReadOnlyList<string> notWritten = Array.Empty<string>();
            DxfDatabase target = null;
            DxfUnits units = request.Units;
            GeoPoint3 basePoint = GeoPoint3.Origin;

            switch (request.Source)
            {
                case CadWriteBlockSource.Block:
                    if (!TryGetWritableBlock(c, request.BlockName, out DxfBlockTableRecord record))
                    {
                        return;
                    }

                    target = CadTemplate.CreateMetric();
                    entities = record.ToList();
                    shift = GeoPoint3.Origin - record.Origin;
                    basePoint = record.Origin;
                    units = record.Units == DxfUnits.Undefined ? units : record.Units;
                    break;
                case CadWriteBlockSource.EntireDrawing:
                    break;
                default:
                    target = CadTemplate.CreateMetric();
                    entities = (request.Objects ?? Array.Empty<string>())
                        .Select(h => c.Document.FindEntity(h))
                        .Where(e => e != null)
                        .ToList();
                    shift = GeoPoint3.Origin - request.BasePoint;
                    basePoint = request.BasePoint;
                    placing = PlacingFor(c, entities, request.BasePoint);

                    if (entities.Count == 0)
                    {
                        c.Write(CadTexts.Get("cmd.blocks.no-objects-selected"));
                        return;
                    }

                    break;
            }

            // A tool's ObjectOverrule may keep an object out of the file.
            if (CadObjectOverrules.Current is { } overrules && request.Source != CadWriteBlockSource.EntireDrawing)
            {
                entities.RemoveAll(e => !overrules.Wblocks(c.Document, e));
            }

            // An object the library cannot move (an extruded surface, a mesh, an MLINE without its style) stays where it
            // stands: the file keeps every object as it is, and the base point as its own INSBASE instead of moving the objects
            // to the origin, so that inserted at that base point it shows them where they were.
            if (
                request.Source != CadWriteBlockSource.EntireDrawing
                && entities.OfType<DxfUnknownEntity>().Any(e => !CadBodies.Goes(e, AnyMove))
            )
            {
                shift = new GeoVector3(0.0, 0.0, 0.0);
                target.Insbase = basePoint;
            }

            string blockName = request.Source == CadWriteBlockSource.Block ? request.BlockName : null;
            IReadOnlyList<string> wblockHandles =
                request.Source == CadWriteBlockSource.Objects ? request.Objects : null;

            // AutoCAD 2021 raises, in this order, wblockNotice, beginDeepClone, then the begin of the block, objects or whole drawing; the
            // deep clone ends with the copies and the wblock with the file, whatever the way out, so that nothing is left begun.
            List<string> wblockSources = c.Session.HearsDeepClone ? entities?.Select(e => e.Handle).ToList() : null;
            bool fileWritten = false;
            bool cloned = false;
            // What a save repairs, so that the file written has it too.
            CadConstraints.RepairArms(c.Document);
            c.Session.RaiseWblockNotice();
            c.Session.RaiseDeepCloneBegins(wblockSources, true);
            c.Session.RaiseWblockBegins(request.Source, path, blockName, wblockHandles, basePoint);
            // Esc stops it until the file is written: no file is made, and the drawing is not touched.
            CadProgressMeter meter = c.LongWork(CadTexts.Get("cmd.blocks.writing-objects"));

            try
            {
                try
                {
                    int writtenCount;

                    if (request.Source == CadWriteBlockSource.EntireDrawing)
                    {
                        target = CadDrawingFile.StateOf(c.Database);
                        meter.ThrowIfCancelled();
                        PurgeAllUnusedSymbols(target);
                        LeaveOutGroups(target);
                        Keep(() => target.Insunits = units, target.Insunits != units);
                        writtenCount = target.ModelSpace.Count;
                    }
                    else
                    {
                        target.Insunits = units;
                        TakeDrawingRecords(target, c.Database, StylesNamed.Of(entities));

                        if (entities.Count > 0)
                        {
                            IReadOnlyList<DxfEntity> copies;
                            IReadOnlyList<DxfEntity> brought;

                            // In the axes of the UCS, as a block made of them is, the base point at the origin.
                            GeoTransform3 move =
                                placing != null ? placing.Inverse(c.Session.Tolerance)
                                : shift.X != 0.0 || shift.Y != 0.0 || shift.Z != 0.0 ? GeoTransform3.Translation(shift)
                                : null;

                            // The definitions of a block written go into model space.
                            using (CadDefinitionWords.Measuring(c.Document, target, entities))
                            {
                                copies = CadBodies.CloneLeavingOut(
                                    c.Database,
                                    entities,
                                    target.ModelSpace,
                                    move,
                                    true,
                                    WriteShare,
                                    out brought
                                );
                                notWritten = target.CopyWarnings;
                            }

                            meter.ThrowIfCancelled();

                            if (move != null)
                            {
                                foreach (DxfEntity copy in copies.Concat(brought))
                                {
                                    meter.ThrowIfCancelled();
                                    TurnCopy(copy, move);
                                }

                                CadArrays.FollowCopies(target, copies);
                            }

                            CadDimAssociation.TieVertexCopies(entities, copies);
                        }

                        TakeDrawingStyles(target, c.Database);
                        NameAsBound(target);
                        writtenCount = entities.Count;
                    }

                    c.Session.RaiseDeepCloneEnds(wblockSources, null, true);
                    cloned = true;
                    c.Document.ThrowIfDryRun();

                    if (!TryResolveWriteBlockPath(c, path, out string full))
                    {
                        c.Write(CadTexts.Format("cmd.blocks.invalid-file-name", path));
                        return;
                    }

                    if (Unanswered(c, full))
                    {
                        return;
                    }

                    string folder = Path.GetDirectoryName(full);

                    if (!string.IsNullOrEmpty(folder))
                    {
                        Directory.CreateDirectory(folder);
                    }

                    var told = new List<string>();
                    // AutoCAD 2021 writes a DWG in the version of Options' "Save as", whatever the drawing was saved as, and a
                    // DXF in that version only where the type there is a DXF's.
                    bool dwg = CadDrawingFile.IsDwgName(full);
                    string version = dwg ? c.Document.OptionsSaveVersion() : c.Document.OptionsDxfBlockVersion();

                    if (dwg && (version == "AC1032" || !CadDrawingFile.IsDwgVersion(version)))
                    {
                        version = null;
                    }

                    UpdateFieldsOfWritten(target, full);
                    meter.ThrowIfCancelled();
                    leftOut = CadDrawingFile.Save(target, full, version, told, null);
                    GeometryHelperLog.Info(
                        "CadCommands: WBLOCK wrote "
                            + writtenCount.ToString(CultureInfo.InvariantCulture)
                            + " objects to "
                            + full
                            + "."
                    );
                    fileWritten = true;

                    foreach (string sentence in told)
                    {
                        c.Write(sentence);
                    }

                    SayLeftOut(c, notWritten);

                    // A file of the whole drawing keeps them as the drawing does; one of a block or of objects takes copies.
                    if (request.Source != CadWriteBlockSource.EntireDrawing)
                    {
                        SayNotCopied(
                            c,
                            c.Database,
                            entities,
                            blockName == null ? null : c.Database.BlockTable[blockName]
                        );
                    }
                }
                catch (Exception exception)
                    when (exception is IOException
                        || exception is UnauthorizedAccessException
                        || exception is ArgumentException
                        || exception is NotSupportedException
                        || exception is InvalidOperationException
                    )
                {
                    GeometryHelperLog.Warn("CadCommands: WBLOCK did not write " + path + ".", exception);
                    c.Write(CadTexts.Format("cmd.blocks.cannot-write", path, exception.Message));
                    return;
                }
            }
            finally
            {
                meter.Dispose();

                if (!cloned)
                {
                    c.Session.RaiseDeepCloneEnds(wblockSources, null, false);
                }

                c.Session.RaiseWblockEnds(request.Source, path, blockName, wblockHandles, basePoint, fileWritten);
            }

            if (leftOut.Length > 0)
            {
                c.Write(CadTexts.Format("cmd.blocks.left-out-of-the-dwg", leftOut));
            }

            if (request.Source != CadWriteBlockSource.Objects || request.ObjectAction == CadBlockObjectAction.Retain)
            {
                return;
            }

            // Convert to block makes a block of the file's name of the objects in this drawing too, and places it where they were.
            if (request.ObjectAction == CadBlockObjectAction.ConvertToBlock)
            {
                if (!TryFileStem(DrawingFileWithDefault(path), out string name))
                {
                    c.Write(CadTexts.Format("cmd.blocks.invalid-file-name", path));
                    return;
                }

                MakeBlock(
                    c,
                    new CadBlockDefinitionRequest(c.Document)
                    {
                        Name = name,
                        BasePoint = request.BasePoint,
                        Objects = request.Objects,
                        ObjectAction = CadBlockObjectAction.ConvertToBlock,
                        Units = units,
                        Redefine = c.Database.BlockTable.Has(name),
                        PlacingDecided = true,
                        Placing = placing,
                    }
                );
                return;
            }

            // What the file does not hold stays in the drawing, said, a reference of a block that holds such an object too:
            // what the DWG was written without, and what the copies for the file were made without.
            string notHeld = string.Join(
                ", ",
                notWritten
                    .Where(said => said.StartsWith("Left out of the copy", StringComparison.Ordinal))
                    .Select(said => said.Substring(said.LastIndexOf(": ", StringComparison.Ordinal) + 2))
                    .Concat(new[] { leftOut })
                    .Where(kinds => kinds.Length > 0)
            );
            List<DxfEntity> kept = entities.Where(e => Holds(e, notHeld, new HashSet<string>())).ToList();
            List<string> written = entities.Except(kept).Select(e => e.Handle).ToList();

            if (kept.Count > 0)
            {
                c.Write(
                    kept.Count == 1
                        ? CadTexts.Get("cmd.blocks.1-object-is-kept-in-the")
                        : CadTexts.Format(
                            "cmd.blocks.objects-are-kept-in-the-drawing",
                            kept.Count.ToString(CultureInfo.InvariantCulture)
                        )
                );
            }

            if (written.Count == 0)
            {
                return;
            }

            ErasedSet snapshot = CaptureErased(c, written);

            if (EraseAll(c, written))
            {
                CommitErased(c, snapshot);
            }
        }

        /// <summary>
        /// Whether an object is of a kind a DWG was written without (<c>3DSOLID 1, EXTRUDEDSURFACE 2</c>, as
        /// <see cref="CadDrawingFile.Save(DxfDatabase, string, string, IList{string}, IProgress{double})"/> names them), or
        /// places a block that holds one, at any depth.
        /// </summary>
        private static bool Holds(DxfEntity entity, string leftOut, HashSet<string> seen)
        {
            if (leftOut.Length == 0)
            {
                return false;
            }

            if (entity is DxfUnknownEntity unknown)
            {
                return (", " + leftOut).Contains(", " + unknown.DxfName + " ");
            }

            DxfBlockTableRecord block = (entity as DxfBlockReference)?.BlockTableRecord;
            return block != null && seen.Add(block.Name) && block.Any(inner => Holds(inner, leftOut, seen));
        }

        /// <summary>
        /// ATTDEF (ATT): the window's Attribute Definition dialog, shown again after the height or rotation is picked; OK asks
        /// the start point where it is to be specified on screen and makes the definition. With no window, -ATTDEF's prompts.
        /// </summary>
        private static IEnumerable<CadPrompt> AttributeDefinition(CadCommandContext c)
        {
            string style = TextStyle(c);
            var request = new CadAttributeDefinitionRequest(c.Document, style, AttributeHeight(c, style));

            while (true)
            {
                request.Action = CadDialogAction.Cancel;

                if (!c.Session.Request("ATTDEF", c.Document, request))
                {
                    foreach (CadPrompt prompt in AttributeDefinitionTyped(c))
                    {
                        yield return prompt;
                    }

                    yield break;
                }

                GeoPoint2? from = request.SpecifyOnScreen
                    ? (GeoPoint2?)null
                    : new GeoPoint2(request.Point.X, request.Point.Y);

                if (request.Action == CadDialogAction.PickHeight)
                {
                    yield return CadPrompt.ForDistance(
                        CadTexts.Get("cmd.blocks.specify-text-height"),
                        from,
                        null,
                        Length(c, request.Height)
                    );

                    if (c.Input.Kind == CadInputKind.Number && c.Input.Number > 0.0)
                    {
                        request.Height = c.Input.Number;
                    }
                }
                else if (request.Action == CadDialogAction.PickRotation)
                {
                    yield return CadPrompt.ForAngle(
                        CadTexts.Get("cmd.blocks.specify-rotation-angle-of-text"),
                        from,
                        null,
                        Counted(c, request.Rotation)
                    );

                    if (c.Input.Kind == CadInputKind.Number)
                    {
                        request.Rotation = c.Input.Number;
                    }
                }
                else if (request.Action == CadDialogAction.Ok)
                {
                    break;
                }
                else
                {
                    yield break;
                }
            }

            if (request.SpecifyOnScreen)
            {
                yield return CadPrompt.ForPoint(CadTexts.Get("cmd.common.specify-start-point"));

                if (!c.Input.IsPoint)
                {
                    yield break;
                }

                request.Point = InputPoint3(c);
            }

            MakeAttributeDefinition(c, request);
        }

        /// <summary>
        /// Checks whether <paramref name="database"/>'s DXF version accepts embedded multiline attributes in GeometryHelper,
        /// returning the core's own refusal message if not so OpenCAD2D never duplicates or drifts from it.
        /// </summary>
        private static string MultilineAttributeLimitation(DxfDatabase database)
        {
            if (database.File.Supports(1015))
            {
                return null;
            }

            try
            {
                // A new drawing is made only from AC1015 on, so probe the core's refusal on a minimal R12 file.
                DxfDatabase scratch = DxfDatabase.Parse(
                    "0\nSECTION\n2\nHEADER\n9\n$ACADVER\n1\nAC1009\n0\nENDSEC\n0\nSECTION\n2\nENTITIES\n0\nENDSEC\n0\nEOF\n"
                );
                var probe = new DxfAttributeDefinition { Tag = "T" };
                scratch.ModelSpace.AppendEntity(probe);
                probe.IsMTextAttributeDefinition = true;
                return null;
            }
            catch (InvalidOperationException ex)
            {
                return ex.Message;
            }
        }

        /// <summary>The height a new attribute definition offers: that of a style of fixed height, else the one TEXT used last, else TEXTSIZE.</summary>
        private static double AttributeHeight(CadCommandContext c, string style)
        {
            DxfTextStyleTableRecord record = StyleRecord(c, style);
            return record != null && record.TextSize > 0.0 ? record.TextSize : TextSize(c);
        }

        /// <summary>
        /// -ATTDEF (-ATT): "Current attribute modes:" and the seven modes on a line, toggled until Enter (they carry to the next
        /// -ATTDEF, as AutoCAD keeps them), the tag, prompt and default, then "Current text style:" with the justification, the
        /// start point with Justify and Style, the height and the rotation, as AutoCAD 2021 asks them. The Annotative mode is shown
        /// and toggled as AutoCAD does, and stored as the presenter stores annotative text.
        /// </summary>
        private static IEnumerable<CadPrompt> AttributeDefinitionTyped(CadCommandContext c)
        {
            string style = TextStyle(c);
            var request = new CadAttributeDefinitionRequest(c.Document, style, AttributeHeight(c, style))
            {
                SpecifyOnScreen = false,
            };
            bool allowMulti = c.Remembered("attmulti", 1.0) != 0.0;
            string[] modes = allowMulti
                ? new[] { "Invisible", "Constant", "Verify", "Preset", "Lock position", "Annotative", "Multiple lines" } // not translated: a keyword
                : new[] { "Invisible", "Constant", "Verify", "Preset", "Lock position", "Annotative" }; // not translated: a keyword

            // The modes of the last -ATTDEF, each a bit; Lock position on until it is toggled, as AutoCAD's AFLAGS starts.
            // Annotative and Multiple line always start N on each -ATTDEF call, as AutoCAD 2021 does.
            int kept = (int)c.Remembered("attdef.modes", 16.0);
            request.Invisible = (kept & 1) != 0;
            request.Constant = (kept & 2) != 0;
            request.Verify = (kept & 4) != 0;
            request.Preset = (kept & 8) != 0;
            request.LockPosition = (kept & 16) != 0;
            request.Annotative = false;
            request.MultipleLines = false;

            while (true)
            {
                c.Write(CadTexts.Get("cmd.blocks.current-attribute-modes"));
                c.Write(
                    allowMulti
                        ? CadTexts.Format(
                            "cmd.blocks.attribute-modes-multiple",
                            YesNo(request.Invisible),
                            YesNo(request.Constant),
                            YesNo(request.Verify),
                            YesNo(request.Preset),
                            YesNo(request.LockPosition),
                            YesNo(request.Annotative),
                            YesNo(request.MultipleLines)
                        )
                        : CadTexts.Format(
                            "cmd.blocks.attribute-modes",
                            YesNo(request.Invisible),
                            YesNo(request.Constant),
                            YesNo(request.Verify),
                            YesNo(request.Preset),
                            YesNo(request.LockPosition),
                            YesNo(request.Annotative),
                            YesNo(request.MultipleLines)
                        )
                );
                yield return CadPrompt.ForKeyword(CadTexts.Get("cmd.blocks.enter-an-option-to-change"), modes, "done");

                if (c.Input.Is("Invisible"))
                {
                    request.Invisible = !request.Invisible;
                }
                else if (c.Input.Is("Constant"))
                {
                    request.Constant = !request.Constant;
                }
                else if (c.Input.Is("Verify"))
                {
                    request.Verify = !request.Verify;
                }
                else if (c.Input.Is("Preset"))
                {
                    request.Preset = !request.Preset;
                }
                else if (c.Input.Is("Lock position"))
                {
                    request.LockPosition = !request.LockPosition;
                }
                else if (c.Input.Is("Annotative"))
                {
                    request.Annotative = !request.Annotative;
                }
                else if (allowMulti && c.Input.Is("Multiple lines"))
                {
                    string limitation = request.MultipleLines ? null : MultilineAttributeLimitation(c.Database);

                    if (limitation != null)
                    {
                        c.Write(limitation);
                    }
                    else
                    {
                        request.MultipleLines = !request.MultipleLines;
                    }
                }
                else
                {
                    break;
                }
            }

            c.Remember(
                "attdef.modes",
                (request.Invisible ? 1 : 0)
                    | (request.Constant ? 2 : 0)
                    | (request.Verify ? 4 : 0)
                    | (request.Preset ? 8 : 0)
                    | (request.LockPosition ? 16 : 0)
            );

            while (true)
            {
                yield return CadPrompt
                    .ForString(CadTexts.Get("cmd.blocks.enter-attribute-tag-name"))
                    .Refusing(CadTexts.Get("error.blocks.tag-cannot-be-null"))
                    .RefusingEmpty();

                if (c.Input.Kind != CadInputKind.Text)
                {
                    yield break;
                }

                if (IsTag(c.Input.Text.Trim()))
                {
                    request.Tag = c.Input.Text.Trim();
                    break;
                }

                c.Write(InvalidTag);
            }

            if (!request.Constant)
            {
                yield return CadPrompt.ForString(CadTexts.Get("cmd.blocks.enter-attribute-prompt")).AllowingSpaces();
                request.Prompt = c.Input.Kind == CadInputKind.Text ? c.Input.Text : string.Empty;
            }

            yield return CadPrompt
                .ForString(
                    request.Constant
                        ? CadTexts.Get("cmd.blocks.enter-attribute-value")
                        : CadTexts.Get("cmd.blocks.enter-default-attribute-value")
                )
                .AllowingSpaces();
            request.Default = c.Input.Kind == CadInputKind.Text ? c.Input.Text : string.Empty;

            if (request.MultipleLines)
            {
                if (request.Default.Length > 0)
                {
                    var lines = new List<string> { request.Default };

                    while (true)
                    {
                        yield return CadPrompt
                            .ForString(CadTexts.Get("cmd.blocks.next-line-or"), "done")
                            .AllowingSpaces();

                        if (c.Input.Kind != CadInputKind.Text || c.Input.Text.Length == 0)
                        {
                            break;
                        }

                        lines.Add(c.Input.Text);
                    }

                    request.Default = string.Join("\\P", lines);
                }

                yield return CadPrompt.ForPoint(CadTexts.Get("cmd.blocks.specify-location-of-multiline-attribute"));

                if (!c.Input.IsPoint)
                {
                    yield break;
                }

                GeoPoint2 firstCorner = c.Input.Point;
                double elevation = PointElevation(c);
                var box = new MTextBox(request.TextStyle, request.Height, "At least", 1.0); // not translated: a value written into the drawing

                foreach (CadPrompt prompt in AskMTextBox(c, firstCorner, allowColumns: false, box))
                {
                    yield return prompt;
                }

                if (!box.Accepted)
                {
                    yield break;
                }

                request.TextStyle = box.Style;
                request.Height = box.Height;
                request.Rotation = box.Rotation;
                request.Point = P3(box.Location, elevation);
                request.Justification = box.Attachment;
                request.BoxWidth = box.BoxWidth;
                request.LineSpacingStyle =
                    box.Spacing == "Exactly" ? DxfLineSpacingStyle.Exactly : DxfLineSpacingStyle.AtLeast;
                request.LineSpacingFactor = box.Factor;
                request.MultilineBox = true;
                MakeAttributeDefinition(c, request);
                yield break;
            }

            // The justification chosen is kept for the next -ATTDEF, and shown as typed ("MC"), as AutoCAD 2021 does.
            int justify = (int)c.Remembered("attdef.justify", 0.0);
            bool goOn = false;
            DxfAttributeDefinition last = null;

            while (true)
            {
                DxfTextStyleTableRecord styleRecord = StyleRecord(c, request.TextStyle);
                c.Write(
                    CadTexts.Format(
                        "cmd.blocks.current-text-style",
                        request.TextStyle ?? "Standard",
                        Length(c, DisplayedTextHeight(c, styleRecord, request.Height)),
                        DTextJustifications[justify]
                    )
                );
                CadPrompt StartPoint() =>
                    CadPrompt.ForPoint(
                        TextPointPrompts[justify] ?? CadTexts.Get("cmd.blocks.specify-first-endpoint-of-text-baseline"),
                        null,
                        new[] { "Justify", "Style" }
                    );

                yield return StartPoint();

                // With no attribute definition before to go on from, Enter is refused and the point asked again, alone.
                while (c.Input.IsNone && (last = LastAttributeDefinition(c)) == null)
                {
                    c.Write(CadTexts.Get("cmd.common.point-or-option"));
                    yield return StartPoint();
                }

                if (c.Input.IsPoint)
                {
                    request.Point = InputPoint3(c);
                    break;
                }

                if (c.Input.Is("Justify"))
                {
                    yield return CadPrompt.ForKeyword(CadTexts.Get("cmd.common.enter-an-option"), DTextJustifications);
                    int picked = Array.IndexOf(DTextJustifications, c.Input.Text);

                    if (picked < 0)
                    {
                        continue;
                    }

                    justify = picked;
                    c.Remember("attdef.justify", justify);

                    // Enter at the point of a justification is no start point to go on from: AutoCAD 2021 refuses it and asks again.
                    do
                    {
                        yield return CadPrompt.ForPoint(
                            TextPointPrompts[justify]
                                ?? CadTexts.Get("cmd.blocks.specify-first-endpoint-of-text-baseline")
                        );

                        if (c.Input.IsNone)
                        {
                            c.Write(CadTexts.Get("cmd.common.invalid-point"));
                        }
                    } while (c.Input.IsNone);

                    if (!c.Input.IsPoint)
                    {
                        yield break;
                    }

                    request.Point = InputPoint3(c);
                    break;
                }

                if (c.Input.IsNone)
                {
                    // Enter goes on below the attribute definition made last, as AutoCAD's.
                    goOn = true;
                    break;
                }

                if (c.Input.Is("Style"))
                {
                    string current = request.TextStyle ?? "Standard";
                    yield return CadPrompt.ForKeywordOrText(
                        CadTexts.Get("cmd.blocks.enter-style-name-or"),
                        new[] { "?" },
                        current
                    );

                    if (c.Input.Is("?"))
                    {
                        foreach (CadPrompt prompt in ListTextStyles(c, current))
                        {
                            yield return prompt;
                        }
                    }
                    else
                    {
                        string name = c.Input.Kind == CadInputKind.Text ? c.Input.Text.Trim() : current;

                        if (c.Database.TextStyleTable.Has(name))
                        {
                            request.TextStyle = c.Database.TextStyleTable[name].Name;
                            request.Height = AttributeHeight(c, request.TextStyle);
                            // Made current, as AutoCAD 2021's -ATTDEF does (TEXTSTYLE).
                            SetTextStyleTyped(c, request.TextStyle);
                        }
                        else
                        {
                            c.Write(CadTexts.Line("cmd.common.text-style-not-found", name));
                        }
                    }

                    continue;
                }

                yield break;
            }

            if (goOn)
            {
                ContinueBelowLast(c, request, last);
                MakeAttributeDefinition(c, request);
                yield break;
            }

            request.Justification = TextPoints[justify];
            GeoPoint2 at = new GeoPoint2(request.Point.X, request.Point.Y);
            bool twoPoints =
                request.Justification == DxfAttachmentPoint.BaseAlign
                || request.Justification == DxfAttachmentPoint.BaseFit;

            // Align and Fit are held by the two ends of the baseline, which give the rotation too.
            if (twoPoints)
            {
                yield return CadPrompt.ForPoint(
                    CadTexts.Get("cmd.blocks.specify-second-endpoint-of-text-baseline"),
                    at
                );

                if (!c.Input.IsPoint || (c.Input.Point - at).Length <= c.Session.Tolerance.EqualPoint)
                {
                    yield break;
                }

                request.Second = P3(c.Input.Point, request.Point.Z);
            }

            DxfTextStyleTableRecord activeStyle = StyleRecord(c, request.TextStyle);
            bool hasFixedHeight = activeStyle != null && activeStyle.TextSize > 0.0;

            if (hasFixedHeight)
            {
                request.Height = activeStyle.TextSize;
            }
            else if (request.Justification != DxfAttachmentPoint.BaseAlign)
            {
                yield return CadPrompt
                    .ForDistance(TextHeightPrompt(activeStyle), at, null, Length(c, request.Height))
                    .PositiveOnly();

                if (c.Input.Kind == CadInputKind.Number)
                {
                    request.Height = c.Input.Number;
                }
            }

            if (!twoPoints)
            {
                yield return CadPrompt.ForAngle(
                    CadTexts.Get("cmd.blocks.specify-rotation-angle-of-text"),
                    at,
                    null,
                    Counted(c, 0.0)
                );

                if (c.Input.Kind == CadInputKind.Number)
                {
                    request.Rotation = c.Input.Number;
                }
            }

            MakeAttributeDefinition(c, request);
        }

        private static string YesNo(bool value) => value ? "Y" : "N";

        /// <summary>The attribute definition made last that still stands in the current space, which Enter at -ATTDEF's start point goes on below; null where there is none (an undo takes the last one out, and the one before it is that).</summary>
        private static DxfAttributeDefinition LastAttributeDefinition(CadCommandContext c) =>
            c.Space.Block.OfType<DxfAttributeDefinition>().LastOrDefault();

        /// <summary>
        /// Gives the request the place of the attribute definition below <paramref name="last"/>, as AutoCAD 2021 places it when
        /// Enter answers the start point (measured in accoreconsole): five thirds of the height down along the rotation, of the
        /// justification, height and rotation of <paramref name="last"/>, the start point it was given moved with it. A
        /// definition of several lines goes on from the point its box is held by, justified as the box is (top left at (10, 10),
        /// 2.5 high, gives one top left at (10, 5.8333), whose baseline starts at (10, 3.3333)), turned as the box is.
        /// </summary>
        private static void ContinueBelowLast(
            CadCommandContext c,
            CadAttributeDefinitionRequest request,
            DxfAttributeDefinition last
        )
        {
            DxfMText box = last.IsMTextAttributeDefinition ? last.MTextAttributeDefinition : null;
            request.Justification = box != null ? box.Attachment : last.Justify;
            bool twoPoints =
                request.Justification == DxfAttachmentPoint.BaseAlign
                || request.Justification == DxfAttachmentPoint.BaseFit;
            GeoPoint3 start =
                box != null ? box.Location
                : last.IsDefaultAlignment || twoPoints ? last.Position
                : last.AlignmentPoint;
            double angle =
                twoPoints ? Math.Atan2(last.AlignmentPoint.Y - last.Position.Y, last.AlignmentPoint.X - last.Position.X)
                : box != null ? box.Rotation
                : last.Rotation;
            var down = new GeoVector3(Math.Sin(angle), -Math.Cos(angle), 0.0) * (last.Height * 5.0 / 3.0);
            request.Point = start + down;

            if (twoPoints)
            {
                request.Second = last.AlignmentPoint + down;
            }

            // The height the definition was made at: the one asked, over the annotation scale of a text style that has one.
            DxfAnnotationScale scale = IsAnnotativeStyle(StyleRecord(c, request.TextStyle))
                ? CurrentScale(c.Database, c.Space.IsModel)
                : null;
            request.Height = scale == null ? last.Height : last.Height * scale.Scale;
            request.Rotation = c.Session.Ucs.AngleToUcs(angle);
        }

        /// <summary>The attachment an MTEXT takes for a justification of a text: one on the baseline is held by the top or middle of its box, as a box has no baseline, and Align and Fit by its top left.</summary>
        private static DxfAttachmentPoint MTextAttachment(DxfAttachmentPoint justification)
        {
            switch (justification)
            {
                case DxfAttachmentPoint.BaseLeft:
                    return DxfAttachmentPoint.TopLeft;
                case DxfAttachmentPoint.BaseCenter:
                    return DxfAttachmentPoint.TopCenter;
                case DxfAttachmentPoint.BaseRight:
                    return DxfAttachmentPoint.TopRight;
                case DxfAttachmentPoint.BaseMid:
                    return DxfAttachmentPoint.MiddleCenter;
                default:
                    // The nine attachments of an MTEXT stand; Align, Fit and the rest of a text's, which it has not, go top left.
                    return (int)justification >= 1 && (int)justification <= 9
                        ? justification
                        : DxfAttachmentPoint.TopLeft;
            }
        }

        private static readonly string InvalidTag = CadTexts.Get("cmd.blocks.invalid-tag-a-tag-is-one");

        /// <summary>Whether a tag is one AutoCAD takes: one word, with no space or line break.</summary>
        internal static bool IsTag(string tag) =>
            !string.IsNullOrEmpty(tag) && tag.IndexOfAny(new[] { ' ', '\t', '\r', '\n' }) < 0;

        /// <summary>Makes the attribute definition a request describes, one edit: its tag in capitals, as AutoCAD writes one.</summary>
        internal static void MakeAttributeDefinition(CadCommandContext c, CadAttributeDefinitionRequest request)
        {
            string tag = (request.Tag ?? string.Empty).Trim().ToUpperInvariant();

            if (!IsTag(tag))
            {
                c.Write(InvalidTag);
                return;
            }

            if (!(request.Height > 0.0))
            {
                c.Write(CadTexts.Get("cmd.common.value-positive-nonzero"));
                return;
            }

            // The dialog's Multiple lines makes the same MTEXT -ATTDEF's does, its lines kept and its box not wrapped.
            bool box = request.MultilineBox || request.MultipleLines;
            string limitation = box && !request.MultilineBox ? MultilineAttributeLimitation(c.Database) : null;

            if (limitation != null)
            {
                c.Write(limitation);
                return;
            }

            // AutoCAD 2021 has no annotative text held by two points: with the Annotative mode on it makes an attribute
            // definition asked to be Fit or Aligned a Left one, level at the first point.
            if (
                request.Annotative
                && (
                    request.Justification == DxfAttachmentPoint.BaseAlign
                    || request.Justification == DxfAttachmentPoint.BaseFit
                )
            )
            {
                request.Justification = DxfAttachmentPoint.BaseLeft;
                request.Second = null;
                request.Rotation = 0.0;
            }

            // A text held by two points (Align, Fit) is turned as the baseline between them runs; any other by the angle given.
            double angle = request.Second.HasValue
                ? Math.Atan2(request.Second.Value.Y - request.Point.Y, request.Second.Value.X - request.Point.X)
                : c.Session.Ucs.AngleToWorld(request.Rotation);

            // AutoCAD 2021 (accoreconsole, ATTDEF_A4A/A4C): a fixed-height style always uses the style's fixed height for
            // both the entity and TEXTSIZE. An annotative text style prompts paper height and scales to model height
            // (height / scale.Scale), while the _A mode flag on a non-annotative style makes the ATTDEF annotative without
            // scaling the typed height.
            DxfTextStyleTableRecord chosenStyle =
                request.TextStyle != null && c.Database.TextStyleTable.Has(request.TextStyle)
                    ? c.Database.TextStyleTable[request.TextStyle]
                    : null;
            double effectiveHeight =
                chosenStyle != null && chosenStyle.TextSize > 0.0 ? chosenStyle.TextSize : request.Height;

            bool styleAnnotative = IsAnnotativeStyle(chosenStyle);
            bool makeAnnotative = request.Annotative || styleAnnotative;
            DxfAnnotationScale scale = styleAnnotative ? CurrentScale(c.Database, c.Space.IsModel) : null;
            double drawn = scale == null ? effectiveHeight : effectiveHeight / scale.Scale;
            CadSpace space = c.Space;
            string value = box
                ? (request.Default ?? string.Empty).Replace("\r\n", "\\P").Replace("\n", "\\P").Replace("\r", "\\P")
                : (request.Default ?? string.Empty).Replace("\r", string.Empty).Replace("\n", " ");
            string prompt = (request.Prompt ?? string.Empty).Replace("\r", string.Empty).Replace("\n", " ");
            c.Apply(null, s =>
            {
                DxfTextStyleTableRecord style =
                    request.TextStyle != null && s.Database.TextStyleTable.Has(request.TextStyle)
                        ? s.Database.TextStyleTable[request.TextStyle]
                        : null;
                var definition = new DxfAttributeDefinition(
                    request.Point,
                    box ? string.Empty : value,
                    tag,
                    prompt,
                    style
                );
                s.Append(space, Current(c, definition));
                definition.Invisible = request.Invisible;
                definition.Constant = request.Constant;
                definition.Verifiable = request.Verify;
                definition.Preset = request.Preset;
                definition.LockPositionInBlock = request.LockPosition;

                if (box)
                {
                    var mtext = new DxfMText
                    {
                        Location = request.Point,
                        TextHeight = drawn,
                        Width = request.BoxWidth,
                        Attachment = MTextAttachment(request.Justification),
                        Contents = value,
                    };

                    if (angle != 0.0)
                    {
                        mtext.Rotation = angle;
                    }

                    if (style != null)
                    {
                        mtext.TextStyleName = style.Name;
                    }

                    if (request.LineSpacingStyle != DxfLineSpacingStyle.AtLeast)
                    {
                        mtext.LineSpacingStyle = request.LineSpacingStyle;
                    }

                    if (Math.Abs(request.LineSpacingFactor - 1.0) > 1E-9)
                    {
                        mtext.LineSpacingFactor = request.LineSpacingFactor;
                    }

                    definition.MTextAttributeDefinition = mtext;
                }
                else
                {
                    definition.Height = drawn;
                    definition.Rotation = angle;

                    if (request.Justification != DxfAttachmentPoint.BaseLeft)
                    {
                        definition.Justify = request.Justification;
                        definition.AlignmentPoint = request.Second ?? request.Point;
                    }

                    SetValue(definition, value, FieldContext(c.Session, CadFieldContexts.Demand));
                    RealignMade(s.Document, definition);
                }

                if (makeAnnotative)
                {
                    MakeAnnotative(s.Database, definition);
                }
            });
            SetTextSizeTyped(c, effectiveHeight);

            // AutoCAD 2021: -ATTDEF multiline Style keeps TEXTSTYLE unchanged while updating the chosen variable-height
            // style's last height (group 42 / PriorSize) to the height used.
            if (request.MultilineBox && request.TextStyle != null && c.Database.TextStyleTable.Has(request.TextStyle))
            {
                DxfTextStyleTableRecord chosen = c.Database.TextStyleTable[request.TextStyle];

                if (chosen.TextSize <= 0.0 && Math.Abs(chosen.PriorSize - effectiveHeight) > 1E-9)
                {
                    string chosenName = chosen.Name;
                    c.Apply(null, s => s.Database.TextStyleTable[chosenName].PriorSize = effectiveHeight);
                }
            }
        }

        /// <summary>
        /// EATTEDIT: a block with attributes picked, then the window's Enhanced Attribute Editor over its attributes,
        /// what is typed shown on the canvas at once (<see cref="CadAttributeEditRequest.Preview"/>), Apply keeping it with the
        /// editor open, OK keeping it and ending, Cancel taking back what was not applied, Select block taking it back and taking
        /// another; the values asked in turn with no window. One undo step for the whole command.
        /// </summary>
        private static IEnumerable<CadPrompt> AttributeEdit(CadCommandContext c, string ask)
        {
            CadAttributeEditRequest request = null;

            foreach (CadPrompt prompt in PickAttributed(c, ask, r => request = r))
            {
                yield return prompt;
            }

            while (request != null)
            {
                List<CadAttributeRow> before = request.Rows.Select(r => r.Clone()).ToList();
                request.Action = CadDialogAction.Cancel;

                // The rows as the drawing shows them, written as they are typed, and the savepoint Cancel reads the drawing back
                // to: as the editor opened, or as Apply last left it, inside the command's one undo step.
                List<CadAttributeRow> shown = before.Select(r => r.Clone()).ToList();
                bool unapplied = false;
                c.OpenUndoStep();
                CadGroupMark mark = c.Document.MarkGroup();
                CadAttributeEditRequest editing = request;
                editing.Previewing = () => unapplied |= Show(c, editing, shown, true);
                editing.Applying = () =>
                {
                    Show(c, editing, shown, false);
                    mark = c.Document.MarkGroup();
                    unapplied = false;
                };
                editing.Unapplied = () => unapplied;

                bool asked = c.Session.Request("EATTEDIT", c.Document, request);
                editing.Previewing = null;
                editing.Applying = null;
                editing.Unapplied = null;

                if (!asked)
                {
                    for (int i = 0; i < request.Rows.Count; i++)
                    {
                        CadAttributeRow row = request.Rows[i];
                        yield return CadPrompt
                            .ForString(CadTexts.Format("cmd.blocks.enter-new-value-for-attribute", row.Tag), row.Value)
                            .AllowingSpaces();

                        if (c.Input.Kind == CadInputKind.Text)
                        {
                            row.Value = c.Input.Text;
                        }
                    }

                    WriteAttributes(c, request, before);
                    yield break;
                }

                if (request.Action == CadDialogAction.Ok || request.Action == CadDialogAction.Apply)
                {
                    Show(c, request, shown, false);

                    if (request.Action == CadDialogAction.Ok)
                    {
                        yield break;
                    }

                    request = Rows(c.Document, request.Insert);
                    continue;
                }

                // Cancel and Select block take back what was shown as typed and not applied.
                if (unapplied)
                {
                    c.Document.BackTo(mark);
                }

                if (request.Action == CadDialogAction.SelectBlock)
                {
                    CadAttributeEditRequest other = null;

                    foreach (CadPrompt prompt in PickAttributed(c, ask, r => other = r))
                    {
                        yield return prompt;
                    }

                    request = other ?? Rows(c.Document, request.Insert);
                }
                else
                {
                    yield break;
                }
            }
        }

        /// <summary>
        /// ATTEDIT, as AutoCAD 2021's: "Select block reference:", then the window's Edit Attributes dialog with the value of
        /// each attribute of the block picked, OK writing them as one undo step; the values asked in turn with no window.
        /// </summary>
        private static IEnumerable<CadPrompt> AttributeValuesEdit(CadCommandContext c)
        {
            CadAttributeEditRequest request = null;

            foreach (
                CadPrompt prompt in PickAttributed(c, CadTexts.Get("cmd.blocks.select-block-reference"), r =>
                    request = r
                )
            )
            {
                yield return prompt;
            }

            if (request == null)
            {
                yield break;
            }

            List<CadAttributeRow> before = request.Rows.Select(r => r.Clone()).ToList();
            var values = new CadAttributeValuesRequest(
                c.Document,
                request.Block,
                request.Rows.Select(r => new CadAttributeValueRow(r.Tag, r.Prompt, r.Value)).ToList()
            );

            if (c.Session.Request("ATTEDIT", c.Document, values))
            {
                if (values.Action != CadDialogAction.Ok)
                {
                    yield break;
                }

                for (int i = 0; i < request.Rows.Count; i++)
                {
                    request.Rows[i].Value = values.Rows[i].Value;
                }
            }
            else
            {
                foreach (CadAttributeRow row in request.Rows)
                {
                    yield return CadPrompt
                        .ForString(CadTexts.Format("cmd.blocks.enter-new-value-for-attribute", row.Tag), row.Value)
                        .AllowingSpaces();

                    if (c.Input.Kind == CadInputKind.Text)
                    {
                        row.Value = c.Input.Text;
                    }
                }
            }

            WriteAttributes(c, request, before);
        }

        /// <summary>Asks for a block with attributes until one is picked, Enter or Esc, as EATTEDIT asks: one of none says so.</summary>
        private static IEnumerable<CadPrompt> PickAttributed(
            CadCommandContext c,
            string ask,
            Action<CadAttributeEditRequest> picked
        )
        {
            while (true)
            {
                yield return CadPrompt.ForEntity(ask);

                if (c.Input.Kind != CadInputKind.Selection)
                {
                    yield break;
                }

                DxfEntity entity = c.Document.FindEntity(c.Input.Handles[0]);

                if (!(entity is DxfBlockReference insert))
                {
                    c.Write(CadTexts.Get("cmd.blocks.that-object-is-not-a-block"));
                    continue;
                }

                if (insert.AttributeCollection.Count == 0)
                {
                    c.Write(CadTexts.Get("cmd.blocks.that-block-has-no-editable-attributes"));
                    continue;
                }

                if (CadLayerEditor.IsLocked(c.Database, insert.Layer))
                {
                    c.Write(CadTexts.Get("cmd.blocks.the-block-is-on-a-locked"));
                    continue;
                }

                Func<string, bool> held = c.Document.RefEditLockTest();

                if (held != null && held(insert.Handle))
                {
                    c.Write(CadTexts.Get("cmd.blocks.the-object-is-not-in-the"));
                    continue;
                }

                picked(Rows(c.Document, insert.Handle));
                yield break;
            }
        }

        /// <summary>A request of the Enhanced Attribute Editor over an INSERT's attributes as the drawing has them.</summary>
        internal static CadAttributeEditRequest Rows(CadDocument document, string handle)
        {
            var insert = (DxfBlockReference)document.FindEntity(handle);
            DxfBlockTableRecord record = insert.BlockTableRecord;
            var rows = new List<CadAttributeRow>();

            foreach (DxfAttributeReference attribute in insert.AttributeCollection)
            {
                DxfAttributeDefinition definition = record
                    ?.OfType<DxfAttributeDefinition>()
                    .FirstOrDefault(d => string.Equals(d.Tag, attribute.Tag, StringComparison.OrdinalIgnoreCase));
                rows.Add(
                    new CadAttributeRow
                    {
                        Handle = attribute.Handle,
                        Tag = attribute.Tag,
                        Prompt = definition?.Prompt ?? string.Empty,
                        Value = AttributeValueOf(attribute),
                        TextStyle = attribute.TextStyleName,
                        Justification = attribute.Justify,
                        Height = attribute.Height,
                        Rotation = attribute.Rotation,
                        Backwards = attribute.IsMirroredInX,
                        UpsideDown = attribute.IsMirroredInY,
                        WidthFactor = attribute.WidthFactor,
                        Oblique = attribute.Oblique,
                        Layer = attribute.Layer,
                        Linetype = attribute.Linetype,
                        ColorIndex =
                            attribute.Color.IsByLayer ? 256
                            : attribute.Color.IsByBlock ? 0
                            : attribute.Color.ColorIndex,
                        LineWeight = (int)attribute.LineWeight,
                    }
                );
            }

            return new CadAttributeEditRequest(document, insert.Handle, insert.Name, rows);
        }

        /// <summary>
        /// Writes the rows of the editor that differ from what the drawing shows (<paramref name="shown"/>), which then shows
        /// them; whether any was written. Quiet, as while a value is typed, a height not above nought is passed over unsaid.
        /// </summary>
        private static bool Show(
            CadCommandContext c,
            CadAttributeEditRequest request,
            List<CadAttributeRow> shown,
            bool quiet
        )
        {
            if (WriteAttributes(c, request, shown, quiet) == 0)
            {
                return false;
            }

            shown.Clear();
            shown.AddRange(request.Rows.Select(r => r.Clone()));
            return true;
        }

        /// <summary>Writes what the rows changed into the INSERT's attributes, one edit; nothing where nothing changed.</summary>
        private static void WriteAttributes(
            CadCommandContext c,
            CadAttributeEditRequest request,
            List<CadAttributeRow> before
        ) => WriteAttributes(c, request, before, false);

        /// <summary>Writes what the rows changed into the INSERT's attributes, one edit; how many rows it wrote, none where nothing changed or the edit was refused.</summary>
        private static int WriteAttributes(
            CadCommandContext c,
            CadAttributeEditRequest request,
            List<CadAttributeRow> before,
            bool quiet
        )
        {
            var changed = new List<KeyValuePair<CadAttributeRow, CadAttributeRow>>();

            for (int i = 0; i < request.Rows.Count && i < before.Count; i++)
            {
                if (!Same(request.Rows[i], before[i]))
                {
                    changed.Add(new KeyValuePair<CadAttributeRow, CadAttributeRow>(before[i], request.Rows[i]));
                }
            }

            if (changed.Count == 0)
            {
                return 0;
            }

            if (changed.Any(p => !(p.Value.Height > 0.0) || !(p.Value.WidthFactor > 0.0)))
            {
                if (!quiet)
                {
                    c.Write(
                        changed.Any(p => !(p.Value.Height > 0.0))
                            ? CadTexts.Get("cmd.blocks.text-height-must-be-set-to")
                            : CadTexts.Get("cmd.common.value-positive-nonzero")
                    );
                }

                return 0;
            }

            // A style typed that the drawing has not would fail the edit, and with it the command's step: while a value is
            // typed it is passed over, and said only on Apply or OK.
            if (
                quiet
                && changed.Any(p =>
                    p.Value.TextStyle != p.Key.TextStyle
                    && p.Value.TextStyle != null
                    && !c.Database.TextStyleTable.Has(p.Value.TextStyle)
                )
            )
            {
                return 0;
            }

            string handle = request.Insert;
            CadEditResult result = c.Apply(
                new[]
                {
                    new CadEditRecord(
                        CadEditRecordKind.PropertyChanged,
                        handle,
                        "Attributes",
                        null,
                        string.Join(",", changed.Select(p => p.Value.Tag))
                    ),
                },
                s =>
                {
                    var insert = (DxfBlockReference)s.Document.FindEntity(handle);

                    foreach (KeyValuePair<CadAttributeRow, CadAttributeRow> pair in changed)
                    {
                        DxfAttributeReference attribute = insert.AttributeCollection.First(a =>
                            string.Equals(a.Handle, pair.Value.Handle, StringComparison.OrdinalIgnoreCase)
                        );
                        string before = StartKey(attribute);
                        Write(
                            attribute,
                            pair.Key,
                            pair.Value,
                            s.Database,
                            FieldContext(c.Session, CadFieldContexts.Demand)
                        );
                        RealignIfDriven(s.Document, attribute, before);
                    }
                }
            );

            return result.Succeeded ? changed.Count : 0;
        }

        private static bool Same(CadAttributeRow a, CadAttributeRow b) =>
            a.Value == b.Value
            && a.TextStyle == b.TextStyle
            && a.Justification == b.Justification
            && a.Height.Equals(b.Height)
            && a.Rotation.Equals(b.Rotation)
            && a.Backwards == b.Backwards
            && a.UpsideDown == b.UpsideDown
            && a.WidthFactor.Equals(b.WidthFactor)
            && a.Oblique.Equals(b.Oblique)
            && a.Layer == b.Layer
            && a.Linetype == b.Linetype
            && a.ColorIndex == b.ColorIndex
            && a.LineWeight == b.LineWeight;

        /// <summary>
        /// Gives an attribute, or an attribute definition, the words typed: a field in them, as the Insert Field button of the
        /// attribute dialogs puts it (<c>%&lt;\AcVar Date \f "dd/MM/yyyy"&gt;%</c>), becomes a field of the text, and the words of a
        /// text that held a field, with none now, take it away. Plain words are written as they are, in one line; those of a
        /// multiline attribute with no field keep their lines, each break a <c>\P</c> of its MTEXT.
        /// </summary>
        private static void SetValue(DxfDBText attribute, string value, CadFieldContext context)
        {
            string words = (value ?? string.Empty).Replace("\r", string.Empty).Replace("\n", " ");

            if (context != null && (words.IndexOf("%<", StringComparison.Ordinal) >= 0 || CadFields.Has(attribute)))
            {
                CadFields.Set(attribute, words, context);
            }
            else if (attribute is DxfAttributeReference several && several.IsMTextAttribute)
            {
                DxfMText mtext = several.MTextAttribute;
                mtext.Contents = ContentsOfLines(value);
                several.MTextAttribute = mtext;
            }
            else
            {
                attribute.TextString = words;
            }
        }

        /// <summary>Sets on an attribute, or an attribute definition, each value of a row that differs from what it was.</summary>
        private static void Write(
            DxfDBText attribute,
            CadAttributeRow old,
            CadAttributeRow row,
            DxfDatabase database,
            CadFieldContext context = null
        )
        {
            if (row.Value != old.Value)
            {
                SetValue(attribute, row.Value, context);
            }

            if (row.TextStyle != old.TextStyle && row.TextStyle != null)
            {
                attribute.TextStyleName = database.TextStyleTable.Has(row.TextStyle)
                    ? database.TextStyleTable[row.TextStyle].Name
                    : throw new ArgumentException("Cannot find text style \"" + row.TextStyle + "\".");
            }

            if (row.Justification != old.Justification)
            {
                // The text keeps the point it stands at: the new justification hangs it there.
                GeoPoint3 at =
                    old.Justification == DxfAttachmentPoint.BaseLeft ? attribute.Position : attribute.AlignmentPoint;
                attribute.Justify = row.Justification;

                if (row.Justification == DxfAttachmentPoint.BaseLeft)
                {
                    attribute.Position = at;
                }
                else
                {
                    attribute.AlignmentPoint = at;
                }
            }

            if (!row.Height.Equals(old.Height))
            {
                attribute.Height = row.Height;
            }

            if (!row.Rotation.Equals(old.Rotation))
            {
                attribute.Rotation = row.Rotation;
            }

            if (row.Backwards != old.Backwards)
            {
                attribute.IsMirroredInX = row.Backwards;
            }

            if (row.UpsideDown != old.UpsideDown)
            {
                attribute.IsMirroredInY = row.UpsideDown;
            }

            if (!row.WidthFactor.Equals(old.WidthFactor))
            {
                attribute.WidthFactor = row.WidthFactor;
            }

            if (!row.Oblique.Equals(old.Oblique))
            {
                attribute.Oblique = row.Oblique;
            }

            if (row.Layer != old.Layer && !string.IsNullOrEmpty(row.Layer))
            {
                attribute.Layer = row.Layer;
            }

            if (row.Linetype != old.Linetype && !string.IsNullOrEmpty(row.Linetype))
            {
                attribute.Linetype = row.Linetype;
            }

            if (row.ColorIndex != old.ColorIndex)
            {
                attribute.Color =
                    row.ColorIndex == 256 ? DxfColor.ByLayer
                    : row.ColorIndex == 0 ? DxfColor.ByBlock
                    : DxfColor.FromColorIndex(DxfColorMethod.ByAci, (short)row.ColorIndex);
            }

            if (row.LineWeight != old.LineWeight)
            {
                attribute.LineWeight = (DxfLineWeight)row.LineWeight;
            }
        }

        /// <summary>
        /// -ATTEDIT (-ATE): attributes edited one at a time, as AutoCAD's: the block, tag and value specifications (* and ?
        /// wildcards), the attributes that match them of the INSERTs selected (of one clicked, the attribute clicked alone; of one
        /// a window took, those inside it, or those a crossing box touches; of one taken otherwise, all), and for each, marked with a cross on the canvas, "Enter an option
        /// [Value/Position/Height/Angle/Style/Layer/Color/Next] &lt;N&gt;:" until Next; each change one edit of the command's step.
        /// </summary>
        private static IEnumerable<CadPrompt> AttributeEditTyped(CadCommandContext c)
        {
            yield return CadPrompt.ForKeyword(
                CadTexts.Get("cmd.blocks.edit-attributes-one-at-a-time"),
                new[] { "Yes", "No" },
                "Y"
            );

            if (c.Input.Is("No"))
            {
                foreach (CadPrompt prompt in AttributeEditGlobal(c))
                {
                    yield return prompt;
                }

                yield break;
            }

            if (!c.Input.Is("Yes"))
            {
                yield break;
            }

            yield return CadPrompt.ForString(CadTexts.Get("cmd.blocks.enter-block-name-specification"), "*");
            Regex blocks = Wildcard(c.Input.Kind == CadInputKind.Text ? c.Input.Text : "*");
            yield return CadPrompt.ForString(CadTexts.Get("cmd.blocks.enter-attribute-tag-specification"), "*");
            Regex tags = Wildcard(c.Input.Kind == CadInputKind.Text ? c.Input.Text : "*");
            yield return CadPrompt
                .ForString(CadTexts.Get("cmd.blocks.enter-attribute-value-specification"), "*")
                .AllowingSpaces();
            Regex values = Wildcard(c.Input.Kind == CadInputKind.Text ? c.Input.Text : "*");
            yield return CadPrompt.ForSelection(CadTexts.Get("cmd.blocks.select-attributes"));
            List<KeyValuePair<string, string>> found = MatchingAttributes(
                c,
                c.Unlocked(c.Input.Handles),
                blocks,
                tags,
                values,
                true
            );

            if (found.Count == 0)
            {
                c.Write(CadTexts.Get("cmd.blocks.0-attributes-selected-invalid"));
                yield break;
            }

            c.Write(
                CadTexts.Format("cmd.blocks.attributes-selected", found.Count.ToString(CultureInfo.InvariantCulture))
            );
            string[] options = { "Value", "Position", "Height", "Angle", "Style", "Layer", "Color", "Next" };

            foreach (KeyValuePair<string, string> pair in found)
            {
                while (true)
                {
                    // The attribute edited marked with a cross where it stands, as AutoCAD marks it.
                    yield return CadPrompt
                        .ForKeyword(CadTexts.Get("cmd.common.enter-an-option"), options, "N")
                        .Marking(HeldAt(c, pair.Key, pair.Value));

                    if (c.Input.IsNone || c.Input.Is("Next"))
                    {
                        break;
                    }

                    CadAttributeRow row = Rows(c.Document, pair.Key)
                        .Rows.First(r => string.Equals(r.Handle, pair.Value, StringComparison.OrdinalIgnoreCase));
                    CadAttributeRow old = row.Clone();
                    string option = c.Input.Text;

                    if (option == "Value")
                    {
                        yield return CadPrompt.ForKeyword(
                            CadTexts.Get("cmd.blocks.enter-type-of-value-modification"),
                            new[] { "Change", "Replace" },
                            "R"
                        );

                        if (c.Input.Is("Change"))
                        {
                            yield return CadPrompt
                                .ForString(CadTexts.Get("cmd.blocks.enter-string-to-change"))
                                .AllowingSpaces();
                            string from = c.Input.Kind == CadInputKind.Text ? c.Input.Text : string.Empty;
                            yield return CadPrompt
                                .ForString(CadTexts.Get("cmd.blocks.enter-new-string"))
                                .AllowingSpaces();
                            string to = c.Input.Kind == CadInputKind.Text ? c.Input.Text : string.Empty;
                            int at = from.Length == 0 ? -1 : row.Value.IndexOf(from, StringComparison.Ordinal);

                            if (at < 0)
                            {
                                c.Write(CadTexts.Get("cmd.blocks.string-not-found"));
                                continue;
                            }

                            row.Value = row.Value.Substring(0, at) + to + row.Value.Substring(at + from.Length);
                        }
                        else if (c.Input.Is("Replace"))
                        {
                            yield return CadPrompt
                                .ForString(CadTexts.Get("cmd.blocks.enter-new-attribute-value"))
                                .AllowingSpaces();
                            row.Value = c.Input.Kind == CadInputKind.Text ? c.Input.Text : string.Empty;
                        }
                    }
                    else if (option == "Position")
                    {
                        yield return CadPrompt.ForPoint(
                            CadTexts.Get("cmd.blocks.specify-new-text-insertion-point"),
                            null,
                            null,
                            "no change"
                        );

                        if (c.Input.IsPoint)
                        {
                            GeoPoint2 to = c.Input.Point;
                            string insert = pair.Key;
                            string attribute = pair.Value;
                            c.Apply(
                                new[]
                                {
                                    new CadEditRecord(
                                        CadEditRecordKind.PropertyChanged,
                                        insert,
                                        "Attribute position", // not translated: the name of an edit, read by programs
                                        null,
                                        Values(to.X, to.Y)
                                    ),
                                },
                                s =>
                                {
                                    DxfAttributeReference a = (
                                        (DxfBlockReference)s.Document.FindEntity(insert)
                                    ).AttributeCollection.First(x =>
                                        string.Equals(x.Handle, attribute, StringComparison.OrdinalIgnoreCase)
                                    );
                                    GeoPoint3 now =
                                        a.Justify == DxfAttachmentPoint.BaseLeft ? a.Position : a.AlignmentPoint;
                                    a.TransformBy(
                                        GeoTransform3.Translation(new GeoVector3(to.X - now.X, to.Y - now.Y, 0.0))
                                    );
                                }
                            );
                        }

                        continue;
                    }
                    else if (option == "Height")
                    {
                        yield return CadPrompt
                            .ForDistance(
                                CadTexts.Get("cmd.blocks.specify-new-height"),
                                HeldAt(c, pair.Key, pair.Value),
                                null,
                                Length(c, row.Height)
                            )
                            .PositiveOnly();

                        if (c.Input.Kind == CadInputKind.Number)
                        {
                            row.Height = c.Input.Number;
                        }
                    }
                    else if (option == "Angle")
                    {
                        yield return CadPrompt.ForAngle(
                            CadTexts.Get("cmd.blocks.specify-new-rotation-angle"),
                            HeldAt(c, pair.Key, pair.Value),
                            null,
                            Counted(c, c.Session.Ucs.AngleToUcs(row.Rotation))
                        );

                        if (c.Input.Kind == CadInputKind.Number)
                        {
                            row.Rotation = c.Session.Ucs.AngleToWorld(c.Input.Number);
                        }
                    }
                    else if (option == "Style")
                    {
                        yield return CadPrompt.ForString(
                            CadTexts.Get("cmd.blocks.enter-new-text-style"),
                            row.TextStyle
                        );

                        if (c.Input.Kind == CadInputKind.Text)
                        {
                            row.TextStyle = c.Input.Text.Trim();
                        }
                    }
                    else if (option == "Layer")
                    {
                        yield return CadPrompt.ForString(CadTexts.Get("cmd.blocks.enter-new-layer-name"), row.Layer);

                        if (c.Input.Kind == CadInputKind.Text)
                        {
                            string layer = c.Input.Text.Trim();

                            if (!c.Database.LayerTable.Has(layer))
                            {
                                c.Write(CadTexts.Line("cmd.common.layer-not-found", layer));
                                continue;
                            }

                            row.Layer = c.Database.LayerTable[layer].Name;
                        }
                    }
                    else if (option == "Color")
                    {
                        DxfColor current = AttributeOf(c, pair.Key, pair.Value).Color;
                        var chosen = new Ref<DxfColor>();

                        foreach (
                            CadPrompt prompt in AskColor(
                                c,
                                CadTexts.Get("cmd.blocks.enter-new-color"),
                                ColorOffered(current),
                                allowByLayerByBlock: true,
                                spaceBeforeColon: false,
                                chosen
                            )
                        )
                        {
                            yield return prompt;
                        }

                        if (chosen.Value != null && !chosen.Value.Equals(current))
                        {
                            string insert = pair.Key;
                            string attribute = pair.Value;
                            DxfColor nextColor = chosen.Value;
                            c.Apply(
                                new[]
                                {
                                    new CadEditRecord(
                                        CadEditRecordKind.PropertyChanged,
                                        insert,
                                        "Attribute color", // not translated: the name of an edit, read by programs
                                        CadPropertyEditor.ColorName(current),
                                        CadPropertyEditor.ColorName(nextColor)
                                    ),
                                },
                                s =>
                                {
                                    DxfAttributeReference a = (
                                        (DxfBlockReference)s.Document.FindEntity(insert)
                                    ).AttributeCollection.First(x =>
                                        string.Equals(x.Handle, attribute, StringComparison.OrdinalIgnoreCase)
                                    );
                                    a.Color = nextColor;
                                }
                            );
                        }

                        continue;
                    }

                    if (!Same(row, old))
                    {
                        WriteAttributes(
                            c,
                            new CadAttributeEditRequest(c.Document, pair.Key, null, new[] { row }),
                            new List<CadAttributeRow> { old }
                        );
                    }
                }
            }
        }

        /// <summary>The attribute reference of an INSERT by handle.</summary>
        private static DxfAttributeReference AttributeOf(CadCommandContext c, string insert, string attribute) =>
            ((DxfBlockReference)c.Document.FindEntity(insert)).AttributeCollection.First(x =>
                string.Equals(x.Handle, attribute, StringComparison.OrdinalIgnoreCase)
            );

        /// <summary>The point an attribute of an INSERT is held by: its start on the baseline where it is aligned left there, else its alignment point.</summary>
        private static GeoPoint2 HeldAt(CadCommandContext c, string insert, string attribute)
        {
            DxfAttributeReference a = AttributeOf(c, insert, attribute);
            GeoPoint3 at = a.Justify == DxfAttachmentPoint.BaseLeft ? a.Position : a.AlignmentPoint;
            return new GeoPoint2(at.X, at.Y);
        }

        /// <summary>
        /// The handles of the attributes of an INSERT that clicks picked, as AutoCAD's -ATTEDIT takes the attribute under the
        /// pick box: each shown attribute is the text of the INSERT drawn nearest the point it is held by, and each click takes
        /// the one of those it falls nearest within the pick aperture, the first of the INSERT where two are as near; a click on
        /// the block's own lines takes none.
        /// </summary>
        private static HashSet<string> ClickedAttributes(
            CadCommandContext c,
            DxfBlockReference insert,
            IReadOnlyList<GeoPoint2> clicks
        )
        {
            var clicked = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            List<KeyValuePair<string, DisplayText2>> shown = Shown(c, insert);

            foreach (GeoPoint2 click in clicks)
            {
                string picked = null;
                double nearest = double.PositiveInfinity;

                foreach (KeyValuePair<string, DisplayText2> pair in shown)
                {
                    double d = pair.Value.DistanceTo(click.X, click.Y);

                    if (d <= c.Session.PickAperture && d < nearest)
                    {
                        nearest = d;
                        picked = pair.Key;
                    }
                }

                if (picked != null)
                {
                    clicked.Add(picked);
                }
            }

            return clicked;
        }

        /// <summary>
        /// The handles of the attributes of an INSERT that windows took, as AutoCAD's -ATTEDIT takes those a window encloses or
        /// a crossing box touches and not the INSERT's others: each shown attribute judged by its text as drawn.
        /// </summary>
        private static HashSet<string> WindowedAttributes(
            CadCommandContext c,
            DxfBlockReference insert,
            IReadOnlyList<Tuple<DisplayBox, bool>> windows
        )
        {
            var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (KeyValuePair<string, DisplayText2> pair in Shown(c, insert))
            {
                if (windows.Any(w => w.Item2 ? pair.Value.Touches(w.Item1) : pair.Value.IsInside(w.Item1)))
                {
                    taken.Add(pair.Key);
                }
            }

            return taken;
        }

        /// <summary>Each shown attribute of an INSERT with its text as drawn: the text of the INSERT drawn nearest the point the attribute is held by.</summary>
        private static List<KeyValuePair<string, DisplayText2>> Shown(CadCommandContext c, DxfBlockReference insert)
        {
            var shown = new List<KeyValuePair<string, DisplayText2>>();
            CadSpace space = c.Document.FindSpace(insert.Handle);

            if (space == null)
            {
                return shown;
            }

            List<DisplayText2> texts = c
                .Document.GetDisplay(space)
                .Items.OfType<DisplayText2>()
                .Where(t => string.Equals(t.Handle, insert.Handle, StringComparison.OrdinalIgnoreCase))
                .ToList();
            var used = new bool[texts.Count];

            int mode = c.Database.Attmode;

            if (mode == 0)
            {
                return shown;
            }

            foreach (DxfAttributeReference attribute in insert.AttributeCollection)
            {
                if (attribute.IsErased || (mode != 2 && attribute.Invisible))
                {
                    continue;
                }

                GeoPoint3 at =
                    attribute.Justify == DxfAttachmentPoint.BaseLeft ? attribute.Position : attribute.AlignmentPoint;
                int best = -1;
                double nearest = double.PositiveInfinity;

                for (int i = 0; i < texts.Count; i++)
                {
                    double d = Math.Sqrt(
                        ((texts[i].X - at.X) * (texts[i].X - at.X)) + ((texts[i].Y - at.Y) * (texts[i].Y - at.Y))
                    );

                    if (!used[i] && d < nearest)
                    {
                        nearest = d;
                        best = i;
                    }
                }

                if (best >= 0)
                {
                    used[best] = true;
                    shown.Add(new KeyValuePair<string, DisplayText2>(attribute.Handle, texts[best]));
                }
            }

            return shown;
        }

        /// <summary>A pattern of AutoCAD's wildcards, matched whole, letters of either case alike; commas separate several.</summary>
        private static Regex Wildcard(string pattern)
        {
            if (string.IsNullOrWhiteSpace(pattern))
            {
                return CadWildcard.ToRegex("*", true, true);
            }

            string normalized = string.Join(",", pattern.Split(',').Select(p => p.Trim()).Where(p => p.Length > 0));
            return CadWildcard.ToRegex(normalized.Length == 0 ? "*" : normalized, true, true);
        }

        /// <summary>
        /// ATTSYNC: "Enter an option [?/Name/Select] &lt;Select&gt;:", a block picked or named, "ATTSYNC block GB? [Yes/No]
        /// &lt;Yes&gt;:", then every INSERT of it brought in line with its attribute definitions, as AutoCAD's: one attribute for
        /// each definition not constant, in the block's order, its value kept where the INSERT had the tag; those of tags the
        /// block no longer defines removed; each placed and styled from its definition as the INSERT places it. "?" lists the
        /// blocks with attributes under "Attributed blocks:", or says the drawing has none. A name typed may be a wildcard, as
        /// the usage of AutoCAD's own function is, "a block name or wildcard": every attributed block it matches is synced; one
        /// that matches none is answered "Block table contains no attributed block named PLAIN." and asked again. An INSERT
        /// of a dynamic block picked names the dynamic block, not the anonymous *U block it places; a dynamic block synced
        /// brings in line the INSERTs of its *U blocks too, against the dynamic block's definitions, each keeping its dynamic
        /// properties. What is picked that is no block is refused, "The selected entity is not a block.", and a block that has
        /// no attribute definitions, "The selected block has no attributes.", another asked for each time, as the string table
        /// of AutoCAD 2021's Battman.arx has the words. One undo step.
        /// </summary>
        private static IEnumerable<CadPrompt> AttributeSync(CadCommandContext c)
        {
            List<string> names = null;

            while (names == null)
            {
                yield return CadPrompt.ForKeyword(
                    CadTexts.Get("cmd.common.enter-an-option"),
                    new[] { "?", "Name", "Select" },
                    "Select"
                );

                if (c.Input.Is("?"))
                {
                    WriteAttributedBlocks(c);
                }
                else if (c.Input.Is("Name"))
                {
                    while (true)
                    {
                        yield return CadPrompt
                            .ForKeywordOrText(
                                CadTexts.Get("cmd.blocks.enter-name-of-block-to-sync"),
                                new[] { "?" },
                                null
                            )
                            .KeepingSpacesWhenTyped();

                        if (c.Input.Is("?"))
                        {
                            WriteAttributedBlocks(c);
                            continue;
                        }

                        if (c.Input.Kind != CadInputKind.Text || c.Input.Text.Trim().Length == 0)
                        {
                            yield break;
                        }

                        string typed = c.Input.Text.Trim();
                        Regex pattern = Wildcard(typed);
                        List<string> matched = AttributedBlocks(c.Database)
                            .Where(n => CadWildcard.IsMatch(pattern, n))
                            .ToList();

                        if (matched.Count == 0)
                        {
                            c.Write(CadTexts.Line("cmd.blocks.block-table-contains-no-attributed-block", typed));
                            continue;
                        }

                        names = matched;
                        break;
                    }
                }
                else if (c.Input.Is("Select"))
                {
                    while (true)
                    {
                        yield return CadPrompt.ForEntity(CadTexts.Get("cmd.blocks.select-a-block"));

                        if (c.Input.Kind != CadInputKind.Selection)
                        {
                            yield break;
                        }

                        // An INSERT of a dynamic block stands for that block, not for the anonymous *U block it places, as
                        // AutoCAD's DynamicBlockTableRecord names it.
                        DxfBlockTableRecord block = c.Document.FindEntity(c.Input.Handles[0])
                            is DxfBlockReference picked
                            ? picked.DynamicBlockTableRecord
                            : null;

                        if (block != null)
                        {
                            // A block with no attribute definitions is refused and another asked for, before the question of
                            // syncing.
                            if (!block.OfType<DxfAttributeDefinition>().Any())
                            {
                                c.Write(CadTexts.Get("cmd.blocks.the-selected-block-has-no-attributes"));
                                continue;
                            }

                            names = new List<string> { block.Name };
                            break;
                        }

                        c.Write(CadTexts.Get("cmd.blocks.the-selected-entity-is-not-a"));
                    }

                    yield return CadPrompt.ForKeyword(
                        CadTexts.Format("cmd.blocks.attsync-block", names[0]),
                        new[] { "Yes", "No" },
                        "Yes"
                    );

                    if (c.Input.Is("No"))
                    {
                        yield break;
                    }
                }
                else
                {
                    yield break;
                }
            }

            SyncAttributes(c, names, null);
        }

        /// <summary>The names of the blocks with attribute definitions, as ATTSYNC's "?" lists them.</summary>
        private static void WriteAttributedBlocks(CadCommandContext c)
        {
            List<string> names = AttributedBlocks(c.Database);

            if (names.Count == 0)
            {
                c.Write(CadTexts.Get("cmd.blocks.this-drawing-contains-no-attributed-blocks"));
                return;
            }

            c.Write(CadTexts.Get("cmd.blocks.attributed-blocks"));
            names.ForEach(c.Write);
        }

        /// <summary>
        /// Brings every INSERT of a block in line with its attribute definitions, one edit: those of the layouts named as
        /// changed, those nested in other blocks with those blocks; in the order of the block table and of each block.
        /// </summary>
        internal static void SyncAttributes(CadCommandContext c, string name) =>
            SyncAttributes(c, new List<string> { name }, null);

        /// <summary>
        /// As <see cref="SyncAttributes(CadCommandContext, string)"/>, for definitions whose tags were just changed:
        /// <paramref name="formerTags"/> holds, in the order of the block's definitions that are not constant, the tag each had
        /// before, and an attribute of that tag is the one that definition places, as BATTMAN keeps the value of an attribute
        /// whose tag it renamed.
        /// </summary>
        internal static void SyncAttributes(CadCommandContext c, string name, List<string> formerTags) =>
            SyncAttributes(c, new List<string> { name }, formerTags);

        /// <summary>
        /// Brings every INSERT of each block named in line with its attribute definitions, as one edit, as
        /// <see cref="SyncAttributes(CadCommandContext, string)"/> does for one; <paramref name="formerTags"/>, where it is not
        /// null, is for the one block named, as the second overload says.
        /// </summary>
        private static void SyncAttributes(CadCommandContext c, List<string> names, List<string> formerTags)
        {
            var planned = new List<CadEditRecord>();
            int count = 0;

            foreach (string name in names)
            {
                foreach (KeyValuePair<DxfBlockTableRecord, DxfBlockReference> pair in InsertsOf(c.Database, name))
                {
                    count++;

                    if (pair.Key.IsLayout && c.Document.FindEntity(pair.Value.Handle) != null)
                    {
                        planned.Add(
                            new CadEditRecord(
                                CadEditRecordKind.PropertyChanged,
                                pair.Value.Handle,
                                "Attributes",
                                null,
                                name
                            )
                        );
                    }
                    else if (
                        !planned.Exists(r =>
                            r.Kind == CadEditRecordKind.TableChanged
                            && string.Equals(r.NewValue, pair.Key.Name, StringComparison.OrdinalIgnoreCase)
                        )
                    )
                    {
                        planned.Add(
                            new CadEditRecord(
                                CadEditRecordKind.TableChanged,
                                null,
                                "Attributes synchronized", // not translated: the name of an edit, read by programs
                                null,
                                pair.Key.Name
                            )
                        );
                    }
                }
            }

            CadEditResult result = c.Apply(planned, s =>
            {
                foreach (string name in names)
                {
                    List<DxfAttributeDefinition> definitions = Definitions(s.Database.BlockTable[name]);

                    foreach (KeyValuePair<DxfBlockTableRecord, DxfBlockReference> pair in InsertsOf(s.Database, name))
                    {
                        Sync(pair.Value, definitions, formerTags);

                        foreach (DxfAttributeReference attribute in pair.Value.AttributeCollection)
                        {
                            if (!attribute.IsErased)
                            {
                                RealignMade(s.Document, attribute);
                            }
                        }

                        if (pair.Value.AnonymousBlockTableRecord != null)
                        {
                            FollowActions(pair.Value);
                        }
                    }
                }
            });

            if (result.Succeeded)
            {
                c.Write(CadTexts.Get("cmd.blocks.attsync-complete"));
                GeometryHelperLog.Info(
                    "CadCommands: ATTSYNC brought "
                        + count.ToString(CultureInfo.InvariantCulture)
                        + " INSERTs of "
                        + string.Join(", ", names)
                        + " in line with the block."
                );
            }
        }

        /// <summary>
        /// Takes the attributes of an INSERT of an anonymous *U block, just placed from the dynamic block's definitions, where
        /// the INSERT's dynamic properties put their definitions, so that it keeps its values: TAG locked at (95, 20) in a
        /// stretch of a Width set to 150 from the block's 100 stands 50 further along x. A block the library does not work out
        /// leaves them where the definitions put them.
        /// </summary>
        private static void FollowActions(DxfBlockReference insert)
        {
            List<KeyValuePair<DxfAttributeReference, GeoTransform3>> follow;

            try
            {
                follow = DxfDynamicBlockRepresentation.FollowedFromOwn(insert);
            }
            catch (NotSupportedException e)
            {
                GeometryHelperLog.Debug(
                    "CadCommands: ATTSYNC left the attributes of the INSERT "
                        + insert.Handle
                        + " where the definitions of "
                        + insert.DynamicBlockTableRecord.Name
                        + " put them: "
                        + e.Message
                );
                return;
            }

            foreach (KeyValuePair<DxfAttributeReference, GeoTransform3> attribute in follow)
            {
                attribute.Key.TransformBy(attribute.Value);
            }
        }

        /// <summary>
        /// The INSERTs of a block with the block or layout each stands in, in the order of the block table and of each block;
        /// external references left out. Those of a dynamic block include the INSERTs of the anonymous *U blocks that stand
        /// for it, as AutoCAD's <c>DynamicBlockTableRecord</c> names it for them.
        /// </summary>
        private static List<KeyValuePair<DxfBlockTableRecord, DxfBlockReference>> InsertsOf(
            DxfDatabase database,
            string name
        )
        {
            var inserts = new List<KeyValuePair<DxfBlockTableRecord, DxfBlockReference>>();

            foreach (DxfBlockTableRecord owner in database.BlockTable)
            {
                if (owner.IsFromExternalReference)
                {
                    continue;
                }

                foreach (DxfEntity entity in owner)
                {
                    if (
                        entity is DxfBlockReference insert
                        && !insert.IsErased
                        && (
                            string.Equals(insert.Name, name, StringComparison.OrdinalIgnoreCase)
                            || (
                                (insert.Name ?? string.Empty).StartsWith("*", StringComparison.Ordinal)
                                && insert.AnonymousBlockTableRecord != null
                                && string.Equals(
                                    insert.DynamicBlockTableRecord.Name,
                                    name,
                                    StringComparison.OrdinalIgnoreCase
                                )
                            )
                        )
                    )
                    {
                        inserts.Add(new KeyValuePair<DxfBlockTableRecord, DxfBlockReference>(owner, insert));
                    }
                }
            }

            return inserts;
        }

        /// <summary>
        /// Gives an attribute set again from its definition the value it had: the lines of a multiline one
        /// (<paramref name="contents"/>, where the attribute was multiline) as the MTEXT's contents, else its text. Written only
        /// where it differs.
        /// </summary>
        private static void KeepValue(DxfAttributeReference attribute, string text, string contents)
        {
            if (attribute.IsMTextAttribute)
            {
                DxfMText mtext = attribute.MTextAttribute;
                string words = contents ?? text;

                if (!string.Equals(mtext.Contents, words, StringComparison.Ordinal))
                {
                    mtext.Contents = words;
                    attribute.MTextAttribute = mtext;
                }
            }
            else if (attribute.TextString != text)
            {
                attribute.TextString = text;
            }
        }

        /// <summary>
        /// Brings the attributes of one INSERT in line with the definitions of its block, in their order: an attribute of a
        /// tag the INSERT has (the first of it not yet taken) is placed and styled again from its definition, its value kept,
        /// where it stands in order; one out of order, or of a tag it has not, is made anew after the others, a definition on
        /// layer 0 giving it the INSERT's layer, as INSERT gives it, and one made anew for an attribute out of order keeps that
        /// attribute's extended data and extension dictionary; one of a tag no longer defined is erased.
        /// <paramref name="formerTags"/>, where it is not null, holds the tag each definition had before it was renamed, in
        /// the order of <paramref name="definitions"/>, and an attribute of that tag is the one the definition places.
        /// </summary>
        private static void Sync(
            DxfBlockReference insert,
            List<DxfAttributeDefinition> definitions,
            List<string> formerTags
        )
        {
            List<DxfAttributeReference> old = insert.AttributeCollection.ToList();
            var taken = new bool[old.Count];
            int last = -1;
            bool appending = false;

            for (int d = 0; d < definitions.Count; d++)
            {
                DxfAttributeDefinition definition = definitions[d];
                string tag = formerTags != null && d < formerTags.Count ? formerTags[d] : definition.Tag;
                int at = -1;

                for (int i = 0; i < old.Count; i++)
                {
                    if (!taken[i] && string.Equals(old[i].Tag, tag, StringComparison.OrdinalIgnoreCase))
                    {
                        at = i;
                        break;
                    }
                }

                string value = at >= 0 ? old[at].TextString : null;

                // The lines of a multiline attribute are read before the attribute is set from its definition, which gives it the
                // definition's; the text alone has lost where they broke.
                string contents = at >= 0 && old[at].IsMTextAttribute ? AttributeValueOf(old[at]) : null;

                if (at >= 0)
                {
                    taken[at] = true;
                }

                DxfAttributeReference attribute;
                bool made = false;

                if (at >= 0 && !appending && at > last)
                {
                    attribute = old[at];
                    last = at;
                    attribute.SetAttributeFromBlock(definition, AttributePlacing(insert, definition));
                }
                else
                {
                    appending = true;
                    attribute = new DxfAttributeReference();
                    made = true;
                    attribute.SetAttributeFromBlock(definition, AttributePlacing(insert, definition));
                }

                if (value != null)
                {
                    KeepValue(attribute, value, contents);
                }

                if (string.Equals(definition.Layer, "0", StringComparison.Ordinal) && attribute.Layer != insert.Layer)
                {
                    attribute.Layer = insert.Layer;
                }

                if (made)
                {
                    insert.AttributeCollection.AppendAttribute(attribute);

                    // The attribute made anew in the place of one out of order keeps its extended data and extension
                    // dictionary, as one synced in place keeps them through SetAttributeFromBlock (AutoCAD 2021 kept both,
                    // the dictionary's handle too). The data is carried as read, unchecked: a file can hold data AutoCAD
                    // opens that a caller could not set, such as a 1002 brace never closed.
                    if (at >= 0)
                    {
                        attribute.WriteXData(old[at].XData, false);
                        old[at].MoveExtensionDictionaryTo(attribute);
                        old[at].Erase();
                    }
                }
            }

            for (int i = 0; i < old.Count; i++)
            {
                if (!taken[i])
                {
                    old[i].Erase();
                }
            }
        }

        /// <summary>BASE: "Enter base point &lt;0.0000,0.0000,0.0000&gt;:", the point an INSERT of the drawing as a file puts at its insertion point ($INSBASE).</summary>
        private static IEnumerable<CadPrompt> Base(CadCommandContext c)
        {
            GeoPoint3 now = c.Database.Insbase;
            GeoPoint3 shown = c.Session.Ucs.ToUcs(now);
            yield return CadPrompt.ForPoint(
                CadTexts.Get("cmd.blocks.enter-base-point"),
                null,
                null,
                Length(c, shown.X) + "," + Length(c, shown.Y) + "," + Length(c, shown.Z)
            );

            if (!c.Input.IsPoint)
            {
                yield break;
            }

            GeoPoint3 to = InputPoint3(c);
            c.Apply(
                new[]
                {
                    new CadEditRecord(
                        CadEditRecordKind.SettingChanged,
                        null,
                        "$INSBASE",
                        Values(now.X, now.Y, now.Z),
                        Values(to.X, to.Y, to.Z)
                    ),
                },
                s => s.Database.Insbase = to
            );
        }
    }
}

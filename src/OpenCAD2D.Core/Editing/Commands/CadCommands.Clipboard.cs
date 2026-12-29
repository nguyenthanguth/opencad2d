using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// The clipboard commands as AutoCAD's: COPYCLIP (Ctrl+C), CUTCLIP (Ctrl+X) and COPYBASE (Ctrl+Shift+C) put the objects
    /// selected on the session's clipboard (<see cref="CadCommandSession.Clipboard"/>), PASTECLIP (Ctrl+V) pastes them at an
    /// insertion point, PASTEBLOCK (Ctrl+Shift+V) as one block, PASTEORIG where they were, and PASTESPEC asks the window how.
    /// </summary>
    /// <remarks>
    /// The objects go as a small DXF of their own (<see cref="CadClipboardData"/>): copied with the layers, linetypes, text
    /// and dimension styles and blocks they need, as AutoCAD's WBLOCK copies them, its base point (<c>$INSBASE</c>) the
    /// lower left corner of their extents, or the point COPYBASE was given. Pasted, they bring those along where the drawing
    /// has none of the name, and take the drawing's own where it has one, as AutoCAD keeps the target's definitions: a line
    /// on a layer Steel of colour 1 pasted into a drawing whose Steel is of colour 5 is drawn in 5. Text another app copied
    /// is pasted as an MTEXT. Objects copied in AutoCAD are read from the temporary drawing it names (<see cref="CadAutoCadClipboard"/>)
    /// and pasted the same way, their base point the one AutoCAD gives. Each paste and each cut is one undo step; a copy changes nothing.
    /// </remarks>
    internal static partial class CadCommands
    {
        private static readonly ConditionalWeakTable<CadDocument, string> Sources =
            new ConditionalWeakTable<CadDocument, string>();

        /// <summary>What tells a document open from any other on the clipboard: made once for it while it is open.</summary>
        internal static string SourceOf(CadDocument document) =>
            Sources.GetValue(document, d => Guid.NewGuid().ToString("N"));

        /// <summary>
        /// Whether a clipboard source id came from <paramref name="document"/>, so that PASTEORIG refuses it and the
        /// ribbon, canvas and Paste menus grey Paste to Original Coordinates.
        /// </summary>
        internal static bool CameFromSource(string source, CadDocument document) =>
            !string.IsNullOrEmpty(source)
            && document != null
            && string.Equals(source, SourceOf(document), StringComparison.Ordinal);

        /// <summary>
        /// Whether the clipboard holds drawing objects copied from <paramref name="document"/>, so that PASTEORIG refuses
        /// them and the ribbon, canvas and Paste menus grey Paste to Original Coordinates.
        /// </summary>
        internal static bool CameFrom(CadClipboardData data, CadDocument document) =>
            data != null && data.HasObjects && CameFromSource(data.Source, document);

        /// <summary>
        /// Whether <paramref name="clipboard"/> holds drawing objects copied from <paramref name="document"/>, using the
        /// header-only probe on built-in clipboards so menus never read the DXF body, plain text or a bitmap picture.
        /// </summary>
        internal static bool CameFrom(ICadClipboard clipboard, CadDocument document)
        {
            if (clipboard == null || document == null)
            {
                return false;
            }

            try
            {
                return clipboard is ICadClipboardSourceProbe probe
                    ? CameFromSource(probe.GetObjectsSource(), document)
                    : CameFrom(clipboard.GetData(), document);
            }
            catch (Exception e) when (e is ExternalException || e is InvalidOperationException)
            {
                return false;
            }
        }

        // How far the meter of COPYCLIP gets as the objects are copied: the rest writes them for the Clipboard.
        private const double CopyShare = 0.7;

        /// <summary>
        /// The objects of a drawing copied as the clipboard holds them: a DXF of the drawing's version with copies of them and
        /// what they need, its base point the point given or the lower left corner of their extents, at the height given, and the
        /// words of the TEXTs and MTEXTs among them as plain text, one a line.
        /// </summary>
        internal static CadClipboardData CopyToClipboard(
            CadDocument document,
            IReadOnlyList<string> handles,
            GeoPoint3? basePoint,
            double baseElevation = 0.0
        )
        {
            var entities = new List<DxfEntity>();
            var words = new List<string>();
            GeoAabb3 box = GeoAabb3.Empty;

            foreach (string handle in handles)
            {
                CadProgressMeter.Current?.ThrowIfCancelled();
                DxfEntity entity = document.FindEntity(handle);

                if (entity == null || (entity is DxfViewport viewport && viewport.Number == 1))
                {
                    continue;
                }

                entities.Add(entity);

                try
                {
                    box = box.Union(CadSolids.ExtentsOf(entity));
                }
                catch (Exception)
                {
                    // An object with no extents brings no corner.
                }

                if (entity is DxfMText mtext)
                {
                    words.Add(mtext.Text);
                }
                else if (entity is DxfDBText text && !(entity is DxfAttributeDefinition))
                {
                    words.Add(text.TextString);
                }
            }

            if (entities.Count == 0)
            {
                return null;
            }

            // No new drawing is made in R12: the Clipboard's of one is of the current version, as a new drawing is.
            // Nor is one of a drawing older than R2007 whose objects hold annotation scales, which it could not take (C68).
            var fragment =
                IsR12(document.Database) || HoldsScalesAnOlderCopyLoses(document.Database, entities)
                    ? new DxfDatabase("AC1032")
                    : new DxfDatabase(document.Database.Version);
            Keep(() => fragment.Insunits = document.Database.Insunits, fragment.Insunits != document.Database.Insunits);
            DxfBlockTableRecord into = fragment.ModelSpace;

            // The viewports of a layout go with what is copied beside them into a layout of the fragment, as model space holds none.
            if (entities.Exists(e => e is DxfViewport))
            {
                DxfLayout sheet = fragment.Layouts.FirstOrDefault(l => l.LayoutName == "Layout1");

                if (sheet != null)
                {
                    sheet.Initialize();
                    into = sheet.BlockTableRecord;
                }
            }

            // The copy is most of the work of a copy of many objects; the text of the Clipboard's drawing is written after it.
            CadDimAssociation.TieVertexCopies(
                entities,
                CadBodies.Clone(document.Database, entities, into, null, false, CopyShare, out _)
            );
            CadProgressMeter.Current?.ThrowIfCancelled();
            // COPYCLIP's base point is on the construction plane, which a paste takes to that of its own.
            fragment.Insbase = basePoint
                ?? (box.IsEmpty ? GeoPoint3.Origin : new GeoPoint3(box.Min.X, box.Min.Y, baseElevation));
            // The UCS copied in, where it is turned: a paste turns the objects from it to its own, as AutoCAD's WBLOCK and INSERT do.
            CadUcs ucs = document.Ucs.Working;

            if (!ucs.XAxis.IsEqualTo(GeoVector3.XAxis, Tolerance.Default))
            {
                fragment.Ucs = new GeoCoordinateSystem3(GeoPoint3.Origin, ucs.XAxis, ucs.YAxis);
            }

            string plain = words.Count == 0 ? null : string.Join("\r\n", words);
            return new CadClipboardData(
                fragment.ToText(),
                plain,
                SourceOf(document),
                document.Title,
                document.WorkingSpace.Name,
                entities.Count
            )
            {
                LeftOut = fragment.CopyWarnings,
            };
        }

        private static IEnumerable<CadPrompt> CopyClip(CadCommandContext c) => Copying(c, false, false);

        private static IEnumerable<CadPrompt> CutClip(CadCommandContext c) => Copying(c, true, false);

        private static IEnumerable<CadPrompt> CopyBase(CadCommandContext c) => Copying(c, false, true);

        // Whether a drawing older than R2007 holds, among the objects or in the blocks they insert, one with annotation scales.
        private static bool HoldsScalesAnOlderCopyLoses(DxfDatabase database, IEnumerable<DxfEntity> entities)
        {
            if (string.CompareOrdinal(database.Version, "AC1021") >= 0)
            {
                return false;
            }

            var left = new Stack<DxfEntity>(entities);
            var seen = new HashSet<DxfBlockTableRecord>();

            while (left.Count > 0)
            {
                DxfEntity entity = left.Pop();

                if (DisplayBuilder.ScaleContextsOf(entity)?.Count > 0)
                {
                    return true;
                }

                if (
                    entity is DxfBlockReference insert
                    && insert.BlockTableRecord is DxfBlockTableRecord block
                    && seen.Add(block)
                )
                {
                    foreach (DxfEntity inside in block)
                    {
                        left.Push(inside);
                    }
                }
            }

            return false;
        }

        /// <summary>
        /// COPYHIST: puts the lines of the command history on the Clipboard as text, the oldest first, as AutoCAD's does. The
        /// history keeps 400 lines unless the settings say otherwise.
        /// </summary>
        private static IEnumerable<CadPrompt> CopyHistory(CadCommandContext c)
        {
            try
            {
                c.Session.Clipboard.SetData(new CadClipboardData(null, string.Join("\r\n", c.Session.History)));
            }
            catch (Exception exception) when (!(exception is OutOfMemoryException))
            {
                GeometryHelperLog.Warn("CadCommands: COPYHIST could not put the history on the Clipboard.", exception);
                c.Write("The history could not be copied to the Clipboard: " + exception.Message);
            }

            yield break;
        }

        /// <summary>COPYCLIP, CUTCLIP and COPYBASE: the base point first for COPYBASE, then the objects, as AutoCAD asks them.</summary>
        private static IEnumerable<CadPrompt> Copying(CadCommandContext c, bool cut, bool askBase)
        {
            GeoPoint3? basePoint = null;

            if (askBase)
            {
                yield return CadPrompt.ForPoint("Specify base point");

                if (!c.Input.IsPoint)
                {
                    yield break;
                }

                basePoint = InputPoint3(c);
            }

            foreach (CadPrompt prompt in c.SelectObjects())
            {
                yield return prompt;
            }

            if (c.Selected.Count == 0)
            {
                yield break;
            }

            CadClipboardData data;

            // The objects are written to the Clipboard as a drawing of their own: a wblock of the selection, which deep clones it.
            IReadOnlyList<string> copied = c.Selected;
            GeoPoint3 corner = basePoint ?? GeoPoint3.Origin;
            c.Session.RaiseWblockNotice();
            c.Session.RaiseDeepCloneBegins(copied, true);
            c.Session.RaiseWblockBegins(CadWriteBlockSource.Objects, null, null, copied, corner);
            // Esc stops it while the copy is made: nothing is put on the Clipboard and nothing is cut.
            using CadProgressMeter meter = c.LongWork("Copying objects");

            try
            {
                // The base point is on the construction plane (the UCS's, ELEVATION above it), which a paste takes to that of its own.
                data = CopyToClipboard(c.Document, copied, basePoint, DrawingElevation(c));
                meter.ThrowIfCancelled();

                if (data != null)
                {
                    c.Session.Clipboard.SetData(data);
                    SayNotCopied(c, c.Database, copied.Select(c.Document.FindEntity).Where(e => e != null));
                    SayLeftOut(c, data.LeftOut);
                }
            }
            catch (OperationCanceledException)
            {
                c.Session.RaiseDeepCloneEnds(copied, null, false);
                c.Session.RaiseWblockEnds(CadWriteBlockSource.Objects, null, null, copied, corner, false);
                throw;
            }
            catch (Exception exception) when (!(exception is OutOfMemoryException))
            {
                GeometryHelperLog.Warn(
                    "CadCommands: " + c.Command.Name + " could not put the objects on the Clipboard.",
                    exception
                );
                c.Write("The objects could not be copied to the Clipboard: " + exception.Message);
                c.Session.RaiseDeepCloneEnds(copied, null, false);
                c.Session.RaiseWblockEnds(CadWriteBlockSource.Objects, null, null, copied, corner, false);
                yield break;
            }

            c.Session.RaiseDeepCloneEnds(copied, null, data != null);
            c.Session.RaiseWblockEnds(CadWriteBlockSource.Objects, null, null, copied, corner, data != null);

            if (cut && data != null)
            {
                // What no paste can put at another point stays in the drawing, said: cut, it would be lost.
                IReadOnlyList<string> gone = CadBodies.Going(c, c.Selected, AnyMove, "cut");

                // Stopped by Esc while erasing: the copy made stays on the Clipboard, nothing is cut, and the command ends
                // cancelled.
                if (gone.Count > 0 && !EraseAll(c, gone))
                {
                    meter.Token.ThrowIfCancellationRequested();
                }
            }
        }

        private static IEnumerable<CadPrompt> PasteClip(CadCommandContext c) => Pasting(c, PasteMode.Clip);

        private static IEnumerable<CadPrompt> PasteBlock(CadCommandContext c) => Pasting(c, PasteMode.Block);

        private static IEnumerable<CadPrompt> PasteOrig(CadCommandContext c) => Pasting(c, PasteMode.Original);

        /// <summary>
        /// PASTESPEC: the window's Paste Special dialog, then the paste it chose, as PASTECLIP, PASTEBLOCK or PASTEORIG, or the
        /// Clipboard's text as an MTEXT (TEXT), or its picture as an OLE object (PICTURE); nothing where it was cancelled.
        /// </summary>
        private static IEnumerable<CadPrompt> PasteSpecial(CadCommandContext c)
        {
            CadUiRequestEventArgs asked = c.Session.Ask("PASTESPEC");

            if (!asked.Handled)
            {
                c.Write(
                    "PASTESPEC is shown by the window: PASTECLIP, PASTEBLOCK and PASTEORIG paste from the command line."
                );
                yield break;
            }

            IEnumerable<CadPrompt> paste;

            switch (asked.Answer)
            {
                case "PASTECLIP":
                    paste = Pasting(c, PasteMode.Clip);
                    break;
                case "PASTEBLOCK":
                    paste = Pasting(c, PasteMode.Block);
                    break;
                case "PASTEORIG":
                    paste = Pasting(c, PasteMode.Original);
                    break;
                case "TEXT":
                    CadClipboardData data = ReadClipboard(c);

                    if (data?.Text == null)
                    {
                        c.Write("The Clipboard holds no text.");
                        yield break;
                    }

                    paste = PasteText(c, data.Text);
                    break;
                case "PICTURE":
                    CadClipboardData held = ReadClipboard(c);

                    if (held?.Picture == null)
                    {
                        c.Write("The Clipboard holds no picture.");
                        yield break;
                    }

                    CadOleFrames.TryInsert(c, held.Picture);
                    yield break;
                default:
                    yield break;
            }

            foreach (CadPrompt prompt in paste)
            {
                yield return prompt;
            }
        }

        private enum PasteMode
        {
            Clip,
            Block,
            Original,
        }

        /// <summary>Reads the session clipboard safely, logging and returning null when another process locks it.</summary>
        private static CadClipboardData ReadClipboard(CadCommandContext c)
        {
            try
            {
                return c.Session.Clipboard.GetData();
            }
            catch (Exception exception) when (!(exception is OutOfMemoryException))
            {
                GeometryHelperLog.Warn("CadCommands: " + c.Command.Name + " could not read the Clipboard.", exception);
                return null;
            }
        }

        private static IEnumerable<CadPrompt> Pasting(CadCommandContext c, PasteMode mode)
        {
            CadClipboardData data = ReadClipboard(c);

            if (data == null)
            {
                c.Write("The Clipboard holds nothing to paste.");
                yield break;
            }

            // Objects copied in AutoCAD come as a record naming its temporary drawing: read, they are pasted like any other objects.
            // Where the drawing is gone or unreadable, PASTECLIP says so and pastes what else the clipboard holds (its words, else
            // its picture), as it did before; PASTEBLOCK and PASTEORIG only say so.
            if (!data.HasObjects && data.AutoCad != null)
            {
                CadClipboardData objects = CadAutoCadClipboard.ReadObjects(data.AutoCad, out string problem);

                if (objects == null)
                {
                    c.Write(problem);

                    if (mode != PasteMode.Clip || (data.Text == null && data.Picture == null))
                    {
                        yield break;
                    }

                    data = new CadClipboardData(null, data.Text, picture: data.Picture);
                }
                else
                {
                    data = objects;
                }
            }

            if (!data.HasObjects)
            {
                // As AutoCAD pastes it: words as multiline text before a picture, which is an OLE object where it comes alone.
                bool words = data.Text != null;

                if (mode != PasteMode.Clip)
                {
                    c.Write(
                        words
                            ? "The Clipboard holds text, not drawing objects: PASTECLIP pastes it as multiline text."
                            : "The Clipboard holds a picture, not drawing objects: PASTECLIP pastes it as an OLE object."
                    );
                    yield break;
                }

                if (!words)
                {
                    CadOleFrames.TryInsert(c, data.Picture);
                    yield break;
                }

                foreach (CadPrompt prompt in PasteText(c, data.Text))
                {
                    yield return prompt;
                }

                yield break;
            }

            DxfDatabase fragment;

            try
            {
                fragment = DxfDatabase.ParseState(data.Drawing);
            }
            catch (Exception exception) when (!(exception is OutOfMemoryException))
            {
                GeometryHelperLog.Warn("CadCommands: the objects on the Clipboard could not be read.", exception);
                c.Write("The objects on the Clipboard could not be read: " + exception.Message);
                yield break;
            }

            // Into another drawing only: pasted back where it came from, an object stays on the records of its reference.
            if (!CameFrom(data, c.Document))
            {
                NameAsBound(fragment);
            }

            GeoPoint3 basePoint = fragment.Insbase;
            double unitScale = mode == PasteMode.Original ? 1.0 : UnitFactor(fragment.Insunits, c.Database.Insunits);
            bool scaled = Math.Abs(unitScale - 1.0) > 1E-9;
            GeoPoint2 at = new GeoPoint2(basePoint.X * unitScale, basePoint.Y * unitScale);
            double elevation = DrawingElevation(c);

            // From the UCS the objects were copied in to the one they are pasted in. What AutoCAD copied holds them to its UCS
            // already, as WBLOCK writes them, with the world's in its header.
            double turn =
                mode == PasteMode.Original
                    ? 0.0
                    : c.Session.Ucs.Angle - Math.Atan2(fragment.Ucsxdir.Y, fragment.Ucsxdir.X);
            bool turned = Math.Abs(Math.Sin(turn / 2.0)) > 1E-9;
            double cos = turned ? Math.Cos(turn) : 1.0;
            double sin = turned ? Math.Sin(turn) : 0.0;

            if (mode == PasteMode.Original)
            {
                if (CameFrom(data, c.Document))
                {
                    c.Write("PASTEORIG pastes objects copied from another drawing: these were copied from this one.");
                    yield break;
                }
            }
            else
            {
                // The objects follow the cursor by their base point, as they are put at the point picked.
                yield return CadPrompt
                    .ForPoint("Specify insertion point")
                    .Previewing(
                        CadPreview.Bringing(
                            c,
                            fragment,
                            input => new Affine2(
                                unitScale * cos,
                                unitScale * sin,
                                -unitScale * sin,
                                unitScale * cos,
                                input.Point.X - (basePoint.X * cos - basePoint.Y * sin) * unitScale,
                                input.Point.Y - (basePoint.X * sin + basePoint.Y * cos) * unitScale
                            ),
                            Held(fragment)
                        )
                    );

                if (!c.Input.IsPoint)
                {
                    yield break;
                }

                at = c.Input.Point;
                elevation = PointElevation(c);
            }

            List<DxfEntity> held = Held(fragment);

            if (mode == PasteMode.Block && held.Exists(e => e is DxfViewport))
            {
                c.Write("Viewports cannot be pasted as a block: PASTECLIP pastes them in a layout.");
                yield break;
            }

            // A drawing has no viewport in model space: the viewports of the copy are left out there, the rest pasted.
            if (mode != PasteMode.Block && c.Space.Layout == null && held.Exists(e => e is DxfViewport))
            {
                held.RemoveAll(e => e is DxfViewport);
                c.Write("Viewports cannot be pasted in model space: PASTECLIP pastes them in a layout.");

                if (held.Count == 0)
                {
                    yield break;
                }
            }

            // A paste brings the Clipboard's drawing in as an insert, which deep clones its objects.
            c.Session.RaiseInsertBegins(null, null);
            c.Session.RaiseDeepCloneBegins(null);
            c.Session.RaiseInsertOther();

            if (mode == PasteMode.Block)
            {
                PlaceAsBlock(c, data.Drawing, fragment, at, elevation, unitScale, turned ? turn : 0.0);
                yield break;
            }

            // The base point goes to the insertion point, its height too: ELEVATION above the UCS where the point has none of its
            // own, as PASTEBLOCK and INSERT put a block. The objects stay at their heights above the base point.
            var move =
                mode == PasteMode.Original
                    ? new GeoVector3(0.0, 0.0, 0.0)
                    : new GeoVector3(
                        at.X - basePoint.X * unitScale,
                        at.Y - basePoint.Y * unitScale,
                        elevation - basePoint.Z * unitScale
                    );
            bool told = c.Session.HearsDeepClone;
            var made = told ? new List<string>() : null;
            IReadOnlyList<string> notPasted = Array.Empty<string>();
            var left = new List<DxfEntity>();
            CadEditResult pastedObjects = c.Apply(null, s =>
            {
                // The write may run more than once: what it made is that of the last run.
                made?.Clear();

                // A layout never shown has no viewport 1 for its sheet yet; AutoCAD gives it one before the first viewport it gets
                // (the file of a layout without one made AUDIT say "Invalid linetype eNullObjectId changed to ByLayer").
                if (held.Exists(e => e is DxfViewport) && c.Space.Layout != null)
                {
                    int before = c.Space.Layout.GetViewports().Count;
                    DxfViewport sheet = c.Space.Layout.Initialize();

                    if (c.Space.Layout.GetViewports().Count > before)
                    {
                        s.Added(c.Space, sheet);
                    }
                }

                bool moved = Math.Abs(move.X) > 1E-12 || Math.Abs(move.Y) > 1E-12 || Math.Abs(move.Z) > 1E-12;
                GeoTransform3 transform = null;

                if (scaled && moved)
                {
                    transform = GeoTransform3.Translation(move) * GeoTransform3.Scaling(GeoPoint3.Origin, unitScale);
                }
                else if (scaled)
                {
                    transform = GeoTransform3.Scaling(GeoPoint3.Origin, unitScale);
                }
                else if (moved)
                {
                    transform = GeoTransform3.Translation(move);
                }

                // A viewport cannot be turned itself: it is moved and scaled with the rest, then turned as ROTATE turns one.
                GeoTransform3 unturned = transform;
                GeoTransform3 about = null;
                var viewports = new List<DxfViewport>();

                if (turned)
                {
                    // About the insertion point, where the base point has been put.
                    about = GeoTransform3.RotationAxis(P3(at, elevation), GeoVector3.ZAxis, turn);
                    transform = transform == null ? about : about * transform;
                }

                IReadOnlyList<DxfEntity> copies;
                IReadOnlyList<DxfEntity> brought;

                // Into the block editor they go into a block. A solid the drawing's version cannot be given is left out and
                // said, the rest pasted.
                using (CadDefinitionWords.Measuring(c.Document, c.Database, held))
                {
                    copies = CadBodies.CloneLeavingOut(fragment, held, c.Space.Block, transform, false, out brought);
                    notPasted = s.Database.CopyWarnings;
                }

                left.Clear();

                foreach (DxfEntity copy in copies.Concat(brought))
                {
                    // An MTEXT copied into a drawing of R12 is written as TEXTs and is in no space itself.
                    if (string.IsNullOrEmpty(copy.Handle) || copy.IsErased)
                    {
                        continue;
                    }

                    GeoTransform3 applied = transform;

                    if (about != null && copy is DxfViewport viewport)
                    {
                        applied = unturned;
                        viewports.Add(viewport);
                    }

                    if (applied != null && !CadBodies.Goes(copy, applied))
                    {
                        left.Add(copy);
                        copy.Erase();
                        continue;
                    }

                    if (applied != null)
                    {
                        copy.TransformBy(applied);
                        CadBodies.MoveTie(copy, applied);
                    }

                    s.Added(c.Space, copy);
                    made?.Add(copy.Handle);
                }

                // The ties to 3D polylines are by their vertices, which the copy does not carry over.
                CadDimAssociation.TieVertexCopies(held, copies);

                // Last, as a clipped one is fitted to its boundary where that has been turned to.
                foreach (DxfViewport viewport in viewports)
                {
                    if (viewport.NonRectClipEntity == null)
                    {
                        CadViewportClips.TurnPlain(s, viewport, about, "Rotate");
                    }
                    else
                    {
                        CadViewportClips.Refit(viewport, about, "Rotate");
                    }
                }

                if (transform != null)
                {
                    CadArrays.FollowCopies(c.Document, copies);
                }
            });
            c.Session.RaiseDeepCloneEnds(null, pastedObjects.Succeeded ? made : null, pastedObjects.Succeeded);
            c.Session.RaiseInsertEnds(null, null, pastedObjects.Succeeded);

            if (pastedObjects.Succeeded)
            {
                SayLeftOut(c, notPasted);
                CadBodies.Say(c, left, "pasted", true);
            }
        }

        /// <summary>A block of the objects of a clipboard's drawing, named after them, put into the drawing with its base point at a point and turned about it, as PASTEBLOCK puts one.</summary>
        private static void PlaceAsBlock(
            CadCommandContext c,
            string drawing,
            DxfDatabase fragment,
            GeoPoint2 at,
            double elevation,
            double unitScale,
            double turn
        )
        {
            string pasted = null;
            IReadOnlyList<string> leftOut = Array.Empty<string>();
            CadEditResult placed = c.Apply(null, s =>
            {
                string name = FreeBlockName(s.Database, drawing);
                pasted = name;
                DxfBlockTableRecord block;

                using (CadDefinitionWords.Measuring(c.Document, s.Database, fragment.ModelSpace))
                {
                    block = s.Database.Insert(name, fragment, true);
                    leftOut = s.Database.CopyWarnings;
                }

                CadDimAssociation.TieVertexCopies(new List<DxfEntity>(fragment.ModelSpace), new List<DxfEntity>(block));
                var insert = new DxfBlockReference(P3(at, elevation), block);
                Current(c, insert);

                if (Math.Abs(unitScale - 1.0) > 1E-9)
                {
                    insert.ScaleFactors = new GeoVector3(unitScale, unitScale, unitScale);
                }

                if (turn != 0.0)
                {
                    insert.Rotation = turn;
                }

                s.Append(c.Space, insert);
            });
            c.Session.RaiseDeepCloneEnds(null, null, placed.Succeeded);
            c.Session.RaiseInsertEnds(pasted, null, placed.Succeeded);

            if (placed.Succeeded)
            {
                SayLeftOut(c, leftOut);
            }
        }

        /// <summary>
        /// Paste as Block of a drag's menu: the objects selected, those on locked layers too as COPYCLIP takes them, copied
        /// with the point pressed as their base and put as a block at the point the button was let go at; the Clipboard is
        /// left alone.
        /// </summary>
        internal static IEnumerable<CadPrompt> DragAsBlock(CadCommandContext c, GeoPoint2 from, GeoPoint2 to)
        {
            foreach (CadPrompt prompt in c.SelectObjectsIncludingLocked())
            {
                yield return prompt;
            }

            double elevation = DrawingElevation(c);
            CadClipboardData data = CopyToClipboard(c.Document, c.Selected, P3(from, elevation));

            if (data == null)
            {
                yield break;
            }

            DxfDatabase fragment = DxfDatabase.ParseState(data.Drawing);

            if (Held(fragment).Exists(e => e is DxfViewport))
            {
                c.Write("Viewports cannot be pasted as a block: PASTECLIP pastes them in a layout.");
                yield break;
            }

            c.Session.RaiseInsertBegins(null, null);
            c.Session.RaiseDeepCloneBegins(null);
            c.Session.RaiseInsertOther();
            PlaceAsBlock(c, data.Drawing, fragment, to, elevation, 1.0, 0.0);
        }

        /// <summary>
        /// The objects a clipboard's drawing holds to paste: those of its model space, or, where that holds none, those of its
        /// layout (a copy that held viewports), without the viewport that shows the layout itself.
        /// </summary>
        private static List<DxfEntity> Held(DxfDatabase fragment)
        {
            var held = new List<DxfEntity>(fragment.ModelSpace);
            DxfBlockTableRecord sheet = fragment
                .Layouts.FirstOrDefault(l => l.LayoutName == "Layout1")
                ?.BlockTableRecord;

            if (held.Count == 0 && sheet != null)
            {
                foreach (DxfEntity entity in sheet)
                {
                    if (!entity.IsErased && !(entity is DxfViewport viewport && viewport.Number == 1))
                    {
                        held.Add(entity);
                    }
                }
            }

            return held;
        }

        /// <summary>Text of another app pasted as an MTEXT at the point given, in the current text style and height, its lines its paragraphs.</summary>
        private static IEnumerable<CadPrompt> PasteText(CadCommandContext c, string text)
        {
            string style = TextStyle(c);
            DxfTextStyleTableRecord record = StyleRecord(c, style);
            double height = record != null && record.TextSize > 0.0 ? record.TextSize : TextSize(c);
            string words = MTextOfPlain(text);

            DxfEntity Made(GeoPoint2 at, double z)
            {
                if (words.Length == 0)
                {
                    return null;
                }

                var mtext = new DxfMText
                {
                    Location = P3(at, z),
                    TextHeight = height,
                    Width = 0.0,
                    Attachment = DxfAttachmentPoint.TopLeft,
                    Contents = words,
                };

                if (style != null)
                {
                    mtext.TextStyleName = style;
                }

                return Current(c, mtext);
            }

            yield return CadPrompt
                .ForPoint("Specify insertion point")
                .Previewing(CadPreview.MakingOne(c, input => Made(input.Point, PointElevation(c, input))));

            if (!c.Input.IsPoint)
            {
                yield break;
            }

            DxfEntity made = Made(c.Input.Point, PointElevation(c));

            if (made == null)
            {
                c.Write("The Clipboard's text is empty.");
                yield break;
            }

            c.Apply(null, s => s.Append(c.Space, made));
        }

        /// <summary>Plain text as an MTEXT's words: its backslashes and braces escaped, each line a paragraph (<c>\P</c>), the blank lines at the end left out.</summary>
        internal static string MTextOfPlain(string text)
        {
            string[] lines = (text ?? string.Empty).Replace("\r\n", "\n").Replace('\r', '\n').TrimEnd('\n').Split('\n');
            var builder = new StringBuilder();

            for (int i = 0; i < lines.Length; i++)
            {
                if (i > 0)
                {
                    builder.Append("\\P");
                }

                builder.Append(CadMTextContent.Escape(lines[i].Replace('\t', ' ')));
            }

            return builder.ToString();
        }

        /// <summary>The name of a block PASTEBLOCK makes, as AutoCAD names one: A$C and eight hexadecimal digits, the first of a number from the objects that the drawing has no block of.</summary>
        private static string FreeBlockName(DxfDatabase database, string drawing)
        {
            // FNV-1a of the objects' DXF: the same objects give the same name, so that a test reads it, and the next number where it is taken.
            uint hash = 2166136261;

            foreach (char c in drawing)
            {
                hash = (hash ^ c) * 16777619;
            }

            while (true)
            {
                string name = "A$C" + hash.ToString("X8", CultureInfo.InvariantCulture);

                if (!database.BlockTable.Has(name))
                {
                    return name;
                }

                hash++;
            }
        }
    }
}

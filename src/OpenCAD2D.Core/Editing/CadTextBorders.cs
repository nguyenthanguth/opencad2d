using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    /// <summary>
    /// The border polylines of framed MTEXTs. Before R2018 AutoCAD writes the frame of an MTEXT into the file as a polyline the
    /// text's extended data name, drops it as it reads the file and writes it anew as it saves: it is part of the text and no
    /// object of its own. So such a polyline is not drawn, picked or counted, the text draws its frame itself, and the first
    /// edit of the text takes the polyline out of the drawing.
    /// </summary>
    internal static class CadTextBorders
    {
        // By drawing: the undo of an edit reads another one, which is read anew.
        private static readonly ConditionalWeakTable<DxfDatabase, Borders> Kept =
            new ConditionalWeakTable<DxfDatabase, Borders>();

        private static readonly ConditionalWeakTable<DxfDatabase, Borders>.CreateValueCallback Read = Borders.Of;

        /// <summary>Whether an entity is the border polyline of a framed MTEXT.</summary>
        internal static bool IsBorder(DxfEntity entity) =>
            entity is DxfPolyline
            && entity.IsResident
            && entity.Item.File.Database is DxfDatabase database
            && entity.Handle != null
            && HandlesOf(database).Contains(entity.Handle);

        /// <summary>The handles of the border polylines of a drawing.</summary>
        internal static HashSet<string> HandlesOf(DxfDatabase database) => Kept.GetValue(database, Read).Polylines;

        /// <summary>
        /// Takes the border polyline of each framed MTEXT an edit changes out with it, and each border polyline the edit
        /// takes out by itself, recorded in the edit's own step: the polyline is erased and every text that names it names it
        /// no more. A text copied, or one the edit leaves alone, is as it was.
        /// </summary>
        internal static void Follow(CadDocument document, IReadOnlyList<CadEditRecord> planned, CadEditScope scope)
        {
            DxfDatabase database = document.Database;
            Borders borders = Kept.GetValue(database, Read);

            // A text brought back (OOPS) names a polyline an edit took with it, though no text of the drawing did meanwhile.
            if (borders.ByText.Count == 0 && !scope.Records.Any(r => r.Unerases))
            {
                return;
            }

            var gone = new List<string>();

            foreach (CadEditRecord record in planned.Concat(scope.Records))
            {
                if (record.Handle == null)
                {
                    continue;
                }

                if (record.Unerases)
                {
                    // Found by the scope: the index of handles may be made again without the erased text.
                    if (scope.AddedEntityOf(record) is DxfMText back && back.BorderHandle() is string kept)
                    {
                        back.ForgetBorder();
                        gone.Add(database.EntityByHandle(kept)?.Handle ?? kept);
                    }
                }
                else if (record.Kind != CadEditRecordKind.Added || record.ReplacesObject)
                {
                    // A text given its naming by the edit itself, or after it was added, is read from the text.
                    if (!borders.ByText.TryGetValue(record.Handle, out string named))
                    {
                        named = (document.FindEntity(record.Handle) as DxfMText)?.BorderHandle();
                        named = named == null ? null : database.EntityByHandle(named)?.Handle ?? named;
                    }

                    if (named != null)
                    {
                        gone.Add(named);
                    }
                }
            }

            // What an edit erased with no record of its own (a layer deleted with its objects) is found by looking.
            borders.CollectErased(database, gone);

            if (gone.Count == 0)
            {
                return;
            }

            // Once for all of them: it reads the whole drawing.
            var polylines = new HashSet<string>(gone, StringComparer.OrdinalIgnoreCase);
            borders.Forget(database, polylines);

            // Recorded after the loop: the records walked above are the scope's.
            foreach (string handle in gone.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if (database.EntityByHandle(handle) is DxfPolyline border && !border.IsErased)
                {
                    // One in a block definition is drawn by no reference, so nothing is to be drawn again for it.
                    if (document.FindSpace(border.Handle) != null)
                    {
                        scope.Record(new CadEditRecord(CadEditRecordKind.Erased, border.Handle));
                    }

                    border.Erase();
                }
            }
        }

        /// <summary>
        /// Takes out the border polyline of a text that a drawing held apart from the document is about to erase (a drawing
        /// written back by REFCLOSE), and the naming of it from every text of that drawing.
        /// </summary>
        internal static void EraseWith(DxfDatabase database, DxfEntity text)
        {
            if (
                text is DxfMText words
                && words.BorderHandle() is string named
                && database.EntityByHandle(named) is DxfPolyline border
                && !border.IsErased
            )
            {
                Borders
                    .Of(database)
                    .Forget(database, new HashSet<string>(StringComparer.OrdinalIgnoreCase) { border.Handle });
                border.Erase();
            }
        }

        /// <summary>
        /// Learns the texts an edit brought: those it added and those of the blocks that came. A block redefined has the
        /// drawing read again when next asked; a block that was there and is as it was is not read again.
        /// </summary>
        internal static void Note(CadDocument document, IReadOnlyList<CadEditRecord> records, CadEditScope scope)
        {
            DxfDatabase database = document.Database;

            if (!Kept.TryGetValue(database, out Borders borders))
            {
                return;
            }

            if (records.Any(record => record.RedefinesBlock))
            {
                Kept.Remove(database);
                return;
            }

            foreach (CadEditRecord record in records)
            {
                if (
                    record.Kind == CadEditRecordKind.Added
                    && scope.AddedEntityOf(record) is DxfMText text
                    && !text.IsErased
                )
                {
                    borders.Add(database, text.Handle, text.BorderHandle());
                }
            }

            borders.ReadNewBlocks(database);
        }

        private sealed class Borders
        {
            // The polyline each text names, by the text's handle; a polyline the drawing has not stays as the text names it.
            internal readonly Dictionary<string, string> ByText = new Dictionary<string, string>(
                StringComparer.OrdinalIgnoreCase
            );

            // Looked up only.
            internal readonly HashSet<string> Polylines = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            // The entities as read, to see which of them an edit erased without looking each up by its handle.
            private readonly Dictionary<string, DxfEntity> _entities = new Dictionary<string, DxfEntity>(
                StringComparer.OrdinalIgnoreCase
            );

            // The blocks read: an INSERT that brings one says so by nothing else.
            private readonly HashSet<DxfFileBlock> _blocks = new HashSet<DxfFileBlock>();

            // How many the drawing had and had freed: the same two numbers, the same blocks.
            private int _count;
            private int _freed;

            internal static Borders Of(DxfDatabase database)
            {
                var borders = new Borders { _count = database.File.Blocks.Count, _freed = database.File.BlocksFreed };
                borders._blocks.UnionWith(database.File.Blocks.Values);

                Dictionary<string, string> read = database.File.TextBorders() ?? new Dictionary<string, string>();

                foreach (KeyValuePair<string, string> named in read)
                {
                    borders.Add(database, named.Key, named.Value);
                }

                return borders;
            }

            /// <summary>Reads the texts of the blocks that came since the drawing was read.</summary>
            internal void ReadNewBlocks(DxfDatabase database)
            {
                DxfFile file = database.File;

                if (_count == file.Blocks.Count && _freed == file.BlocksFreed)
                {
                    return;
                }

                _count = file.Blocks.Count;
                _freed = file.BlocksFreed;

                foreach (DxfFileBlock block in file.Blocks.Values)
                {
                    if (!_blocks.Add(block))
                    {
                        continue;
                    }

                    foreach (DxfItem item in block.Items.Snapshot())
                    {
                        if (item.Type == "MTEXT" && DxfEntity.Of(item) is DxfMText text)
                        {
                            Add(database, text.Handle, text.BorderHandle());
                        }
                    }
                }
            }

            internal void Add(DxfDatabase database, string text, string polyline)
            {
                if (polyline == null || !(database.EntityByHandle(text) is DxfMText words))
                {
                    return;
                }

                DxfEntity named = database.EntityByHandle(polyline);

                if (named is DxfPolyline && !named.IsErased)
                {
                    ByText[words.Handle] = named.Handle;
                    Polylines.Add(named.Handle);
                    _entities[named.Handle] = named;
                }
                else if (named == null || named.IsErased)
                {
                    // Forgotten at the text's first edit.
                    ByText[words.Handle] = polyline;
                }
                else
                {
                    // An object of another kind stays as it is.
                    return;
                }

                _entities[words.Handle] = words;
            }

            /// <summary>Adds to <paramref name="gone"/> the polylines erased, and those whose text is.</summary>
            internal void CollectErased(DxfDatabase database, List<string> gone)
            {
                foreach (KeyValuePair<string, string> named in ByText)
                {
                    if (IsErased(database, named.Key))
                    {
                        gone.Add(named.Value);
                    }
                }

                gone.AddRange(Polylines.Where(handle => IsErased(database, handle)));
            }

            /// <summary>Takes the naming of each polyline from every text that names it, and forgets the polylines.</summary>
            internal void Forget(DxfDatabase database, HashSet<string> polylines)
            {
                // Read from the drawing as it is now: a text may have been given this naming since the drawing was read.
                Dictionary<string, string> read = database.File.TextBorders() ?? new Dictionary<string, string>();

                foreach (KeyValuePair<string, string> named in read)
                {
                    if (
                        database.EntityByHandle(named.Value) is var line
                        && polylines.Contains(line?.Handle ?? named.Value)
                        && database.EntityByHandle(named.Key) is DxfMText words
                        && !words.IsErased
                    )
                    {
                        words.ForgetBorder();
                    }
                }

                foreach (
                    string text in ByText
                        .Where(named => polylines.Contains(named.Value))
                        .Select(named => named.Key)
                        .ToList()
                )
                {
                    ByText.Remove(text);
                }

                Polylines.ExceptWith(polylines);
            }

            private bool IsErased(DxfDatabase database, string handle)
            {
                if (_entities.TryGetValue(handle, out DxfEntity entity) && !entity.IsErased && entity.IsResident)
                {
                    return false;
                }

                // Put in another space under its handle (CHSPACE), it is another object to hold.
                DxfEntity now = database.EntityByHandle(handle);

                if (now == null || now.IsErased)
                {
                    return _entities.ContainsKey(handle);
                }

                _entities[handle] = now;
                return false;
            }
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    public static partial class CadLayerEditor
    {
        /// <summary>
        /// Merges layers into another, as AutoCAD's LAYMRG does: every object on the layers merged, in model space, in the
        /// layouts, in every block (those of the blocks' definitions too) and the attributes of the block references, is put on
        /// the target layer, and the layers merged are deleted. A drawing with a line on layer WALL and another on layer DOOR,
        /// DOOR merged into WALL, has both lines on WALL afterwards and no layer DOOR. One undo step.
        /// </summary>
        /// <param name="document">The document.</param>
        /// <param name="names">The names of the layers to merge.</param>
        /// <param name="target">The name of the layer they go into.</param>
        /// <returns>
        /// What came of it; refused, nothing changed, where a layer is not in the drawing, is locked, is the target itself, is
        /// layer 0, the current layer or a layer of an external reference, or no layer is given. Failed, the drawing taken back,
        /// where a layer cannot be deleted after its objects are moved. A layer a viewport of a layout freezes is thawed there in
        /// the same step, which one undo takes back.
        /// </returns>
        /// <exception cref="ArgumentNullException">Thrown when the document, the names or the target is null.</exception>
        public static CadEditResult Merge(CadDocument document, IReadOnlyCollection<string> names, string target)
        {
            if (document == null)
            {
                throw new ArgumentNullException(nameof(document));
            }

            if (names == null)
            {
                throw new ArgumentNullException(nameof(names));
            }

            if (target == null)
            {
                throw new ArgumentNullException(nameof(target));
            }

            DxfLayerTableRecord into = Find(document, target, out CadEditResult refused);

            if (into == null)
            {
                return refused;
            }

            if (into.IsDependent)
            {
                return Refuse(CadTexts.Get("cmd.common.invalid-layer-name"));
            }

            List<DxfLayerTableRecord> sources = Sources(document, names, true, out refused);

            if (sources == null)
            {
                return refused;
            }

            if (sources.Exists(s => string.Equals(s.Name, into.Name, StringComparison.OrdinalIgnoreCase)))
            {
                return Refuse(CadTexts.Format("error.layer-editor.cannot-merge-a-layer-with-itself", into.Name));
            }

            string targetName = into.Name;
            List<DxfEntity> moved = EntitiesOn(document.Database, sources);
            List<CadEditRecord> planned = Planned(document, moved, CadEditRecordKind.PropertyChanged, targetName);

            // Where every object on the layers is moved by a record of its own (none inside a block definition, none with no
            // handle), the layers are left with none and nothing else is drawn again; else the drawing is. The Block Editor
            // open counts as a block definition: its space is indexed, so that the objects of its block seem to have records.
            bool recorded = planned.Count == moved.Count && document.BlockEditor == null;

            foreach (DxfLayerTableRecord source in sources)
            {
                planned.Add(
                    new CadEditRecord(CadEditRecordKind.TableChanged, null, "Merge layer", source.Name, targetName) // not translated: the name of an edit, read by programs
                    {
                        ForgetsNames = recorded,
                    }
                );
            }

            string[] merged = sources.Select(s => s.Name).ToArray();
            planned.AddRange(CadViewportLayerEditor.ThawRecords(document, merged, out List<string> frozenIn));
            return document.ApplyEdit("LAYMRG", planned, s =>
            {
                foreach (DxfEntity entity in moved)
                {
                    if (entity.Handle == null || !s.IsHandled(entity.Handle))
                    {
                        entity.Layer = targetName;
                    }
                }

                CadViewportLayerEditor.ThawIn(s, frozenIn, merged);

                foreach (string name in merged)
                {
                    s.Database.MoveUnreadToLayer(name, targetName);
                    EraseLayer(s.Database, name);
                }
            });
        }

        /// <summary>
        /// Deletes layers with everything on them, as AutoCAD's LAYDEL does: every object on the layers, in model space, in the
        /// layouts and in every block (the blocks' definitions too), and the attributes of the block references, is erased,
        /// then the layers. A drawing with 12 lines on layer TMP and a block whose definition holds 4 more has none of the 16
        /// after TMP is deleted. One undo step.
        /// </summary>
        /// <param name="document">The document.</param>
        /// <param name="names">The names of the layers to delete.</param>
        /// <returns>
        /// What came of it; refused, nothing changed, where a layer is not in the drawing, is locked, is layer 0, the current
        /// layer or a layer of an external reference, or no layer is given. Failed, the drawing taken back, where a layer cannot
        /// be deleted after its objects are erased. A layer a viewport of a layout freezes is thawed there in the same step, which
        /// one undo takes back.
        /// </returns>
        /// <exception cref="ArgumentNullException">Thrown when the document or the names are null.</exception>
        public static CadEditResult DeleteWithObjects(CadDocument document, IReadOnlyCollection<string> names)
        {
            if (document == null)
            {
                throw new ArgumentNullException(nameof(document));
            }

            if (names == null)
            {
                throw new ArgumentNullException(nameof(names));
            }

            List<DxfLayerTableRecord> sources = Sources(document, names, false, out CadEditResult refused);

            if (sources == null)
            {
                return refused;
            }

            List<DxfEntity> erased = EntitiesOn(document.Database, sources);
            List<CadEditRecord> planned = Planned(document, erased, CadEditRecordKind.Erased, null);

            // Where every object on the layers is erased by a record of its own (see Merge), the layers are left with none.
            bool recorded = planned.Count == erased.Count && document.BlockEditor == null;

            foreach (DxfLayerTableRecord source in sources)
            {
                planned.Add(
                    new CadEditRecord(CadEditRecordKind.TableChanged, null, "Delete layer", source.Name, null) // not translated: the name of an edit, read by programs
                    {
                        ForgetsNames = recorded,
                    }
                );
            }

            string[] deleted = sources.Select(s => s.Name).ToArray();
            planned.AddRange(CadViewportLayerEditor.ThawRecords(document, deleted, out List<string> frozenIn));
            return document.ApplyEdit("LAYDEL", planned, s =>
            {
                foreach (DxfEntity entity in erased)
                {
                    // An entity may have gone with the one it belongs to (the attributes of a reference erased).
                    if (!entity.IsErased && (entity.Handle == null || !s.IsHandled(entity.Handle)))
                    {
                        entity.Erase();
                    }
                }

                CadViewportLayerEditor.ThawIn(s, frozenIn, deleted);

                foreach (string name in deleted)
                {
                    s.Database.DropUnreadOnLayer(name);
                    EraseLayer(s.Database, name);
                }
            });
        }

        /// <summary>
        /// The layers named, in the order given with a name given twice once, each checked as LAYMRG and LAYDEL check it; null,
        /// <paramref name="refused"/> set, where one is not to be taken, or none is given.
        /// </summary>
        private static List<DxfLayerTableRecord> Sources(
            CadDocument document,
            IReadOnlyCollection<string> names,
            bool merging,
            out CadEditResult refused
        )
        {
            var sources = new List<DxfLayerTableRecord>();

            foreach (string name in names)
            {
                DxfLayerTableRecord layer = Find(document, name, out refused);

                if (layer == null)
                {
                    return null;
                }

                if (sources.Exists(s => string.Equals(s.Name, layer.Name, StringComparison.OrdinalIgnoreCase)))
                {
                    continue;
                }

                string layerName = layer.Name;

                if (layer.IsDependent)
                {
                    refused = Refuse(
                        merging
                            ? CadTexts.Format("error.layer-editor.cannot-be-merged-part-of-xref", layerName)
                            : CadTexts.Format("error.layer-editor.layer-cannot-be-deleted-it-is-2", layerName)
                    );
                    return null;
                }

                if (layer.IsLocked)
                {
                    refused = Refuse(
                        merging
                            ? CadTexts.Format("error.layer-merge.layer-is-locked-and-cannot-be-merged", layerName)
                            : CadTexts.Format("error.layer-merge.layer-is-locked-and-cannot-be-deleted", layerName)
                    );
                    return null;
                }

                if (string.Equals(layerName, document.Database.Clayer, StringComparison.OrdinalIgnoreCase))
                {
                    refused = Refuse(
                        merging
                            ? CadTexts.Format("error.layer-editor.cannot-be-merged-current", layerName)
                            : CadTexts.Format("error.layer-editor.layer-cannot-be-deleted-it-is", layerName)
                    );
                    return null;
                }

                if (layerName == "0")
                {
                    refused = Refuse(
                        merging
                            ? CadTexts.Get("error.layer-editor.layer-0-cannot-be-merged")
                            : CadTexts.Get("error.layer-editor.layer-0-cannot-be-deleted")
                    );
                    return null;
                }

                sources.Add(layer);
            }

            refused = sources.Count == 0 ? Refuse(CadTexts.Get("error.layer-editor.no-layer-is-selected")) : null;
            return sources.Count == 0 ? null : sources;
        }

        /// <summary>
        /// The objects on layers of the drawing, in the order of the blocks and of each block: those of model space, the
        /// layouts, every block, and the attributes of each block reference, the blocks of external references left out.
        /// </summary>
        private static List<DxfEntity> EntitiesOn(
            DxfDatabase database,
            IEnumerable<DxfLayerTableRecord> layers,
            bool inBlocks = true,
            ISet<string> referencingBlocks = null
        )
        {
            var wanted = new HashSet<string>(layers.Select(l => l.Name), StringComparer.OrdinalIgnoreCase);
            var found = new List<DxfEntity>();

            foreach (DxfBlockTableRecord block in database.BlockTable)
            {
                if (block.IsFromExternalReference || (!inBlocks && !block.IsLayout))
                {
                    continue;
                }

                foreach (DxfEntity entity in block)
                {
                    if (entity.IsErased)
                    {
                        continue;
                    }

                    if (wanted.Contains(entity.Layer))
                    {
                        found.Add(entity);

                        if (!block.IsLayout)
                        {
                            referencingBlocks?.Add(block.Name);
                        }
                    }

                    if (entity is DxfBlockReference reference)
                    {
                        foreach (DxfAttributeReference attribute in reference.AttributeCollection)
                        {
                            if (wanted.Contains(attribute.Layer))
                            {
                                found.Add(attribute);

                                if (!block.IsLayout)
                                {
                                    referencingBlocks?.Add(block.Name);
                                }
                            }
                        }
                    }
                }
            }

            return found;
        }

        /// <summary>The records of the objects an edit changes, those of the spaces only, which the canvas draws again from.</summary>
        private static List<CadEditRecord> Planned(
            CadDocument document,
            IEnumerable<DxfEntity> entities,
            CadEditRecordKind kind,
            string layer
        )
        {
            var planned = new List<CadEditRecord>();

            foreach (DxfEntity entity in entities)
            {
                if (entity.Handle != null && document.FindEntity(entity.Handle) != null)
                {
                    planned.Add(
                        kind == CadEditRecordKind.Erased
                            ? new CadEditRecord(kind, entity.Handle)
                            : new CadEditRecord(kind, entity.Handle, "Layer", entity.Layer, layer)
                    );
                }
            }

            return planned;
        }

        /// <summary>
        /// Counts non-layout, non-xref block definitions that contain at least one non-erased entity (or attribute on a block
        /// reference) on any of <paramref name="layerNames"/>, reusing <see cref="EntitiesOn"/> to match AutoCAD 2021's LAYDEL
        /// and LAYMRG warning.
        /// </summary>
        internal static int CountReferencingBlocks(DxfDatabase database, IEnumerable<string> layerNames)
        {
            var records = layerNames.Where(database.LayerTable.Has).Select(n => database.LayerTable[n]);
            var blocks = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            EntitiesOn(database, records, true, blocks);
            return blocks.Count;
        }

        /// <summary>
        /// Erases a layer record for LAYMRG/LAYDEL: delegates to <see cref="DxfLayerTableRecord.Erase"/> for ordinary layers,
        /// and removes Defpoints once its objects and references (including pre-R2000 viewport freeze-by-name) are cleared
        /// (AutoCAD 2021's LAYDEL/LAYMRG delete Defpoints, whereas DxfLayerTableRecord.Erase keeps Defpoints for -PURGE).
        /// </summary>
        private static void EraseLayer(DxfDatabase database, string name)
        {
            DxfLayerTableRecord layer = database.LayerTable[name];

            if (!string.Equals(layer.Name, "Defpoints", StringComparison.OrdinalIgnoreCase))
            {
                layer.EraseEmptied();
                return;
            }

            if (layer.Item.File.LayersDrawnOn().Contains(layer.Name))
            {
                throw new InvalidOperationException(
                    CadTexts.Format("cmd.layer-editor.the-layer-has-entities-on-it", layer.Name)
                );
            }

            if (layer.Item.File.PointedAtByRecords(layer.Handle) || IsFrozenByNamePreR2000(database, layer))
            {
                throw new InvalidOperationException(
                    CadTexts.Format("cmd.layer-editor.the-layer-is-pointed-at-by", layer.Name)
                );
            }

            layer.Item.File.RemoveTableRecord(layer.Item, "LAYER");
        }

        private static bool IsFrozenByNamePreR2000(DxfDatabase database, DxfLayerTableRecord layer)
        {
            if (layer.Item.File.Supports(1015))
            {
                return false;
            }

            foreach (DxfBlockTableRecord block in database.BlockTable)
            {
                foreach (DxfEntity entity in block)
                {
                    if (entity is DxfViewport viewport && viewport.IsLayerFrozenInViewport(layer))
                    {
                        return true;
                    }
                }
            }

            return false;
        }
    }
}

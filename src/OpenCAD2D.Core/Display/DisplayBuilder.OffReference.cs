using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    // A layer that is off hides what lies on it, not all of a block reference that stands on it, as AutoCAD 2021 draws it: an
    // INSERT on HOST off shows what its block holds on a layer C and hides what it holds on layer 0, which takes HOST. A
    // frozen layer hides all of it. A dimension and a table are the same, by their blocks, their definition points on
    // Defpoints apart, which go with them. A reference on a layer off is gone into only where it may show something, so that
    // one holding layer 0 alone costs what it did.
    internal sealed partial class DisplayBuilder
    {
        // The layers the entities of a block are on, those of the blocks in it too, layer 0 left out; null beside a drawing
        // referenced, whose layers its block does not tell.
        private readonly Dictionary<DxfBlockTableRecord, string[]> _blockLayers =
            new Dictionary<DxfBlockTableRecord, string[]>();

        private bool IsDrawnLayer(string layer) => _drawHiddenLayers || IsLayerVisible(layer);

        // Whether a layer may have been frozen when a list was made and is not now: a list that keeps no looks cannot say.
        private bool Thawed(CadLayerLooks older, string layer) =>
            (older == null || !older.TryGet(layer, out CadLayerLooks.Look was) || was.Frozen)
            && LayerNamed(layer)?.Frozen == false;

        // Whether a reference on a layer off may show something as the layers are.
        private bool ShowsThroughOff(DxfEntity entity) => ShowsThroughOff(entity, IsDrawnLayer);

        // As it was with the layers of the older list a walk patches.
        private bool ShowedThroughOff(DxfEntity entity)
        {
            CadLayerLooks looks = _walk.Splice.Older.Looks;
            return ShowsThroughOff(entity, name => !looks.TryGet(name, out CadLayerLooks.Look was) || was.Visible);
        }

        private bool ShowsThroughOff(DxfEntity entity, Func<string, bool> drawn)
        {
            if (!TryBlockOf(entity, out DxfBlockTableRecord block))
            {
                return false;
            }

            if (entity is DxfBlockReference reference && AttributeLayers(reference).Any(l => drawn(Prefixed(l))))
            {
                return true;
            }

            if (block == null)
            {
                return false;
            }

            string[] layers = LayersIn(block);

            if (layers == null)
            {
                return true;
            }

            foreach (string layer in layers)
            {
                if (!(entity is DxfDimension && IsDefpoints(layer)) && drawn(Prefixed(layer)))
                {
                    return true;
                }
            }

            return false;
        }

        // The block of what may hold entities of other layers than its own: an INSERT, a dimension, a table, and a multileader
        // with a block for its content.
        private bool TryBlockOf(DxfEntity entity, out DxfBlockTableRecord block)
        {
            block = null;

            try
            {
                if (entity is DxfBlockReference reference)
                {
                    block = reference.BlockTableRecord;
                    return true;
                }

                if (entity is DxfDimension dimension)
                {
                    block = dimension.DimBlock;
                    return true;
                }

                if (entity is DxfTable table)
                {
                    block = table.BlockTableRecord;
                    return true;
                }

                if (entity is DxfMLeader leader && leader.ContentType == DxfContentType.BlockContent)
                {
                    block = leader.BlockContent;
                    return true;
                }
            }
            catch (Exception exception) when (!IsBuildCancellation(exception))
            {
                // A record that cannot be read shows nothing.
            }

            return false;
        }

        private static IEnumerable<string> AttributeLayers(DxfBlockReference reference)
        {
            if (!reference.HasFollowers)
            {
                yield break;
            }

            foreach (DxfAttributeReference attribute in reference.AttributeCollection)
            {
                string layer = attribute.Layer;

                if (layer != null && layer != "0")
                {
                    yield return layer;
                }
            }
        }

        private string[] LayersIn(DxfBlockTableRecord block)
        {
            if (_blockLayers.TryGetValue(block, out string[] found))
            {
                return found;
            }

            // A block that holds itself through others finds nothing the second time round.
            _blockLayers[block] = Array.Empty<string>();
            var layers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            found = block.IsFromExternalReference || !TryAddLayers(block, layers) ? null : layers.ToArray();

            // In the order of the names: the list numbers the layers as they are first read.
            if (found != null)
            {
                Array.Sort(found, StringComparer.Ordinal);
            }

            _blockLayers[block] = found;
            return found;
        }

        // False where the block holds a drawing referenced somewhere in it.
        private bool TryAddLayers(DxfBlockTableRecord block, HashSet<string> layers)
        {
            foreach (DxfEntity entity in (IEnumerable<DxfEntity>)ContentOf(block)?.Entities ?? block)
            {
                try
                {
                    string layer = entity.Layer;

                    if (layer != null && layer != "0")
                    {
                        layers.Add(layer);
                    }

                    if (!TryBlockOf(entity, out DxfBlockTableRecord inner))
                    {
                        continue;
                    }

                    if (entity is DxfBlockReference reference)
                    {
                        layers.UnionWith(AttributeLayers(reference));
                    }

                    if (inner != null)
                    {
                        string[] held = LayersIn(inner);

                        if (held == null)
                        {
                            return false;
                        }

                        layers.UnionWith(entity is DxfDimension ? held.Where(l => !IsDefpoints(l)) : held);
                    }
                }
                catch (Exception exception) when (!IsBuildCancellation(exception))
                {
                    // An entity that cannot be read draws nothing, on no layer.
                }
            }

            return true;
        }

        // A reference on a layer off that is not gone into reads the layers that would make it show, so that switching one of
        // them on draws it.
        private void NoteHiddenLayers(DxfEntity entity)
        {
            if (!TryBlockOf(entity, out DxfBlockTableRecord block))
            {
                return;
            }

            if (entity is DxfBlockReference reference)
            {
                foreach (string layer in AttributeLayers(reference))
                {
                    NoteLayerName(Prefixed(layer));
                }
            }

            if (block == null)
            {
                return;
            }

            foreach (string layer in LayersIn(block) ?? Array.Empty<string>())
            {
                NoteLayerName(Prefixed(layer));
            }

            if (_building != null)
            {
                RecordBlockAnonymousReads(block, own: false);
            }
        }
    }
}

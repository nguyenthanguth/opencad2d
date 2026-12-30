using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using GeometryHelper.Dxf;
using OpenCAD2D.Runtime;
using Exception = OpenCAD2D.Runtime.Exception;

namespace OpenCAD2D.DatabaseServices
{
    /// <content>External references, annotation scales and draw order.</content>
    public partial class Database
    {
        // The drawings read for references, one a file read: read again after Reload, the old one let go with it.
        private readonly ConditionalWeakTable<CadXrefContent, Database> _references =
            new ConditionalWeakTable<CadXrefContent, Database>();

        /// <summary>Gets the manager of the contexts, the annotation scales among them.</summary>
        public ObjectContextManager ObjectContextManager => new ObjectContextManager(this);

        /// <summary>Gets or sets the current annotation scale (CANNOSCALE).</summary>
        public AnnotationScale Cannoscale
        {
            get =>
                (AnnotationScale)
                    ObjectContextManager
                        .GetContextCollection(ObjectContextManager.ScalesName)
                        .GetContext(Drawing.Cannoscale);
            set
            {
                // AutoCAD 2021 throws the runtime's own for a scale that is not given.
                string name = (value ?? throw new NullReferenceException()).Name;
                RefuseIfOver();
                Setting(() => Refusals.Run(() => Drawing.Cannoscale = name));
            }
        }

        // The entities of a block's space given another order, a step that U takes back.
        internal void Reordered(DxfBlockTableRecord block, Action write)
        {
            CadSpace space = _document?.AllSpaces.Find(s => ReferenceEquals(s.Block, block));
            // A block of no space is named, so that its INSERTs are drawn again.
            var record = new CadEditRecord(CadEditRecordKind.TableChanged, null, "Draw order", null, block.Name)
            {
                Space = space?.Name,
                ReordersSpace = space != null,
                RedrawsUsersOfBlock = space == null,
            };
            Write(record, () => Refusals.Run(write));
        }

        /// <summary>
        /// Attaches a drawing as an external reference: a block of the name whose entities are the drawing's, read at once. A
        /// name an external reference has already gives that one.
        /// </summary>
        /// <param name="fileName">The file.</param>
        /// <param name="blockName">The name of the block.</param>
        /// <returns>The block.</returns>
        public ObjectId AttachXref(string fileName, string blockName) => Attach(fileName, blockName, false);

        /// <summary>Attaches a drawing as <see cref="AttachXref"/> does, overlaid: a drawing that references this one does not see it.</summary>
        /// <param name="fileName">The file.</param>
        /// <param name="blockName">The name of the block.</param>
        /// <returns>The block.</returns>
        public ObjectId OverlayXref(string fileName, string blockName) => Attach(fileName, blockName, true);

        private static readonly char[] NoBlockName = "<>/\\\":;?*,=`|".ToCharArray();

        private ObjectId Attach(string fileName, string blockName, bool overlay)
        {
            RefuseIfOver();

            // As AutoCAD 2021, a name no block can have or one a plain block has is eFileAccessErr too. A server that does
            // not answer is waited for a short while only, and not asked again at once.
            if (
                string.IsNullOrEmpty(fileName)
                || string.IsNullOrEmpty(blockName)
                || blockName.IndexOfAny(NoBlockName) >= 0
                || !CadShareProbe.Shared.Answers(Located(fileName), CadShareProbe.CommandWait)
                || !File.Exists(Located(fileName))
                // A file that is no drawing is refused here too.
                || Scratch.Xrefs.Read(Path.GetFullPath(Located(fileName))).Database == null
            )
            {
                throw new Exception(ErrorStatus.FileAccessErr);
            }

            if (Drawing.BlockTable.Has(blockName))
            {
                DxfBlockTableRecord taken = Drawing.BlockTable[blockName];
                return taken.IsFromExternalReference ? IdOf(taken) : throw new Exception(ErrorStatus.FileAccessErr);
            }

            // As REFPATHTYPE of AutoCAD 2021: from a saved drawing's folder.
            string written =
                InDocument && Path.IsPathRooted(fileName) && _document.DrawingFolder != null
                    ? CadXrefManager.PathFor(fileName, CadPathType.Relative, _document.DrawingFolder)
                    : fileName;
            DxfBlockTableRecord made = null;
            Bulk(() =>
            {
                made = overlay ? Drawing.OverlayXref(written, blockName) : Drawing.AttachXref(written, blockName);
                BringLayers(made);
            });
            return IdOf(made);
        }

        // The layers and linetypes a reference's drawing has come into this one under its name, as CHILD|XL.
        private void BringLayers(DxfBlockTableRecord block)
        {
            if (Content(block) is CadXrefContent content)
            {
                CadXrefLayers.Bring(
                    Drawing,
                    block.Name,
                    content.Database,
                    true,
                    Scratch.Xrefs,
                    Path.GetDirectoryName(content.FullPath)
                );
            }
        }

        private string Located(string fileName) =>
            Path.IsPathRooted(fileName) || Scratch.DrawingFolder == null
                ? fileName
                : Path.Combine(Scratch.DrawingFolder, fileName);

        /// <summary>Takes external references out of memory: their blocks hold nothing until reloaded.</summary>
        /// <param name="xrefIds">Their blocks.</param>
        public void UnloadXrefs(ObjectIdCollection xrefIds)
        {
            List<DxfBlockTableRecord> blocks = References(xrefIds);

            foreach (DxfBlockTableRecord block in blocks)
            {
                SetUnloaded(block, true);
            }
        }

        /// <summary>Reads external references again from their files.</summary>
        /// <param name="xrefIds">Their blocks.</param>
        public void ReloadXrefs(ObjectIdCollection xrefIds)
        {
            List<DxfBlockTableRecord> blocks = References(xrefIds);

            foreach (DxfBlockTableRecord block in blocks)
            {
                SetUnloaded(block, false);
            }
        }

        /// <summary>Reads the external references that are not unloaded.</summary>
        /// <param name="useThreadEngine">Ignored: they are read on the thread of the call.</param>
        /// <param name="doNewOnly">Ignored: a file read already is not read again.</param>
        public void ResolveXrefs(bool useThreadEngine, bool doNewOnly)
        {
            RefuseIfOver();

            if (Drawing.BlockTable.Any(b => b.IsFromExternalReference && !b.IsLayout))
            {
                Bulk(() => CadXrefLayers.BringStyles(Scratch));
            }
        }

        internal void SetUnloaded(DxfBlockTableRecord block, bool unloaded)
        {
            RefuseIfOver();
            CadXrefManager xrefs = Scratch.Xrefs;
            string name = block.Name;

            if (!unloaded)
            {
                xrefs.Forget(xrefs.Locate(block.PathName));
            }

            OnOwner(() =>
            {
                CadDocument.CadOpenLevel together = _document?.OpenForEdit("Database");

                try
                {
                    Edit?.Table(new CadEditRecord(CadEditRecordKind.TableChanged, null, "Unload xref", null, name));
                    Edit?.Table(
                        new CadEditRecord(
                            CadEditRecordKind.SettingChanged,
                            null,
                            CadDocument.XrefUnloadProperty,
                            unloaded ? "0" : "1",
                            unloaded ? "1" : "0"
                        )
                        {
                            Replay = (document, forward) => document.Xrefs.SetUnloaded(name, forward == unloaded),
                        }
                    );
                    xrefs.SetUnloaded(name, unloaded);

                    if (unloaded)
                    {
                        CadXrefLayers.Unresolve(Drawing, name, true, Enumerable.Empty<string>());
                    }
                    else
                    {
                        CadXrefLayers.SetBlockUnloaded(Drawing, name, false, true);
                        BringLayers(block);
                    }

                    together?.Commit();
                    together = null;
                }
                finally
                {
                    together?.Abort();
                }
            });
        }

        /// <summary>Takes an external reference out of the drawing: its inserts, what it brought and its block. A block that is none is left.</summary>
        /// <param name="xrefId">Its block.</param>
        public void DetachXref(ObjectId xrefId)
        {
            RefuseIfOver();
            DxfBlockTableRecord block = Named<DxfBlockTableRecord>(xrefId);

            if (!block.IsFromExternalReference)
            {
                return;
            }

            string name = block.Name;
            Bulk(() =>
            {
                foreach (DxfBlockReference reference in block.GetBlockReferences(true).ToList())
                {
                    Edit?.Erasing(reference);
                }

                List<string> nested = NestedNames(block);
                Drawing.DetachXref(block);
                Scratch.Xrefs.SetUnloaded(name, false);

                // As AutoCAD 2021, what the reference brought nested goes with it, unless it is placed here or another
                // reference brings it too.
                var kept = new HashSet<string>(
                    Drawing
                        .BlockTable.Where(b => b.IsFromExternalReference && !b.IsLayout)
                        .Where(b => !nested.Contains(b.Name, StringComparer.OrdinalIgnoreCase))
                        .SelectMany(NestedNames),
                    StringComparer.OrdinalIgnoreCase
                );

                foreach (string one in nested.Where(n => !kept.Contains(n) && Drawing.BlockTable.Has(n)))
                {
                    DxfBlockTableRecord brought = Drawing.BlockTable[one];

                    if (brought.IsFromExternalReference && brought.GetBlockReferences(true).Count == 0)
                    {
                        Drawing.DetachXref(brought);
                    }
                }
            });
        }

        // The references the drawing of a reference names, not overlaid; none where it is not loaded.
        private List<string> NestedNames(DxfBlockTableRecord block) =>
            Content(block)
                ?.Database.BlockTable.Where(b => b.IsFromExternalReference && !b.IsFromOverlayReference)
                .Select(b => b.Name)
                .ToList()
            ?? new List<string>();

        /// <summary>Makes external references blocks of the drawing, with those their drawings reference.</summary>
        /// <param name="xrefIds">Their blocks.</param>
        /// <param name="insertBind">True for names as they are (XB); false for names under the reference's (A$0$XB).</param>
        public void BindXrefs(ObjectIdCollection xrefIds, bool insertBind)
        {
            List<DxfBlockTableRecord> blocks = References(xrefIds);
            Bulk(() =>
            {
                // Each with the folder of the drawing that names it, null for this one.
                var waiting = new Queue<(DxfBlockTableRecord Block, string Folder)>(
                    blocks.Select(b => (b, (string)null))
                );

                while (waiting.Count > 0)
                {
                    (DxfBlockTableRecord block, string folder) = waiting.Dequeue();

                    // As AutoCAD 2021, an unloaded reference stays one.
                    if (
                        !Drawing.BlockTable.Has(block.Name)
                        || !block.IsFromExternalReference
                        || Scratch.Xrefs.IsUnloaded(block.Name)
                    )
                    {
                        continue;
                    }

                    CadXrefContent content = Scratch.Xrefs.ContentOf(block, folder ?? Scratch.DrawingFolder, out _);

                    if (content == null)
                    {
                        // As AutoCAD 2021, one whose file is gone and that nothing places is left as it is.
                        if (block.GetBlockReferences(true).Count == 0)
                        {
                            continue;
                        }

                        throw new Exception(ErrorStatus.FileAccessErr, block.PathName);
                    }

                    // What the reference references is bound with it.
                    List<string> nested = content
                        .Database.BlockTable.Where(b => b.IsFromExternalReference && !b.IsFromOverlayReference)
                        .Select(b => b.Name)
                        .ToList();
                    Drawing.BindXref(block, content.Database, insertBind);

                    foreach (string name in nested.Where(Drawing.BlockTable.Has))
                    {
                        waiting.Enqueue((Drawing.BlockTable[name], Path.GetDirectoryName(content.FullPath)));
                    }
                }
            });
        }

        // The blocks of external references given; AutoCAD 2021's refusals.
        private List<DxfBlockTableRecord> References(ObjectIdCollection xrefIds)
        {
            ArgumentNullException.ThrowIfNull(xrefIds);
            RefuseIfOver();

            if (xrefIds.Count == 0)
            {
                throw new Exception(ErrorStatus.InvalidInput);
            }

            var blocks = new List<DxfBlockTableRecord>(xrefIds.Count);

            foreach (ObjectId id in xrefIds)
            {
                blocks.Add(
                    !id.IsNull
                    && ReferenceEquals(id.Database, this)
                    && Find(id.Number) is DxfBlockTableRecord { IsFromExternalReference: true } block
                        ? block
                        : throw new Exception(ErrorStatus.WrongObjectType)
                );
            }

            return blocks;
        }

        // What the file of a reference holds; null where it is unloaded or not found.
        internal CadXrefContent Content(DxfBlockTableRecord block) =>
            Scratch.Xrefs.ContentOf(block, Scratch.DrawingFolder, out _);

        internal XrefStatus StatusOf(DxfBlockTableRecord block)
        {
            if (!block.IsFromExternalReference)
            {
                return XrefStatus.NotAnXref;
            }

            if (Scratch.Xrefs.IsUnloaded(block.Name))
            {
                return XrefStatus.Unloaded;
            }

            if (Content(block) != null)
            {
                return XrefStatus.Resolved;
            }

            return block.GetBlockReferences(true).Count == 0 ? XrefStatus.Unreferenced : XrefStatus.FileNotFound;
        }

        internal Database ReferenceOf(DxfBlockTableRecord block)
        {
            CadXrefContent content = block.IsFromExternalReference ? Content(block) : null;
            return content == null
                ? null
                : _references.GetValue(content, c => new Database(c.Database)
                {
                    _filename = c.FullPath,
                    ReferencedBy = this,
                });
        }

        // The database of a drawing this one references, however deep; null where it references none such.
        internal Database ReferenceOf(DxfDatabase referenced) => ReferenceOf(referenced, new HashSet<DxfDatabase>());

        private Database ReferenceOf(DxfDatabase referenced, HashSet<DxfDatabase> seen)
        {
            foreach (DxfBlockTableRecord block in Drawing.BlockTable)
            {
                if (ReferenceOf(block) is not Database reference || !seen.Add(reference.Drawing))
                {
                    continue;
                }

                if (ReferenceEquals(reference.Drawing, referenced))
                {
                    return reference;
                }

                if (reference.ReferenceOf(referenced, seen) is Database nested)
                {
                    return nested;
                }
            }

            return null;
        }

        // The drawing whose external reference this one is; null for any other.
        internal Database ReferencedBy { get; private set; }

        /// <summary>Gets the tree of the external references: the drawing itself first.</summary>
        /// <param name="includeGhosts">Ignored: there are none.</param>
        /// <returns>The graph.</returns>
        public XrefGraph GetHostDwgXrefGraph(bool includeGhosts)
        {
            var graph = new XrefGraph();
            var host = new XrefGraphNode(graph)
            {
                Name = InDocument ? Path.GetFileNameWithoutExtension(Filename) : string.Empty,
                Status = XrefStatus.Resolved,
                IsNested = true,
                Source = this,
            };
            graph.Add(host);

            foreach (DxfBlockTableRecord block in Drawing.BlockTable)
            {
                if (!block.IsFromExternalReference || block.IsLayout)
                {
                    continue;
                }

                bool placed = block.GetBlockReferences(true).Count > 0;
                XrefGraphNode node = graph.Named(block.Name)
                    ?? graph.Add(new XrefGraphNode(graph) { Name = block.Name });
                node.BlockTableRecordId = IdOf(block);
                node.Status = StatusOf(block);
                node.Notification = XrefNotificationStatus.ResolvedMatch;
                node.IsNested = !placed;

                if (placed)
                {
                    graph.Edge(host, node);
                }

                Nested(graph, node, Content(block)?.Database, new HashSet<string>(StringComparer.OrdinalIgnoreCase));
            }

            return graph;
        }

        private static void Nested(XrefGraph graph, XrefGraphNode parent, DxfDatabase drawing, HashSet<string> seen)
        {
            if (drawing == null || !seen.Add(parent.Name))
            {
                return;
            }

            foreach (DxfBlockTableRecord block in drawing.BlockTable)
            {
                if (!block.IsFromExternalReference || block.IsLayout || block.IsFromOverlayReference)
                {
                    continue;
                }

                XrefGraphNode node = graph.Named(block.Name)
                    ?? graph.Add(
                        new XrefGraphNode(graph)
                        {
                            Name = block.Name,
                            Status = XrefStatus.Resolved,
                            Notification = XrefNotificationStatus.ResolvedMatch,
                            IsNested = true,
                        }
                    );
                graph.Edge(parent, node);
            }
        }
    }
}

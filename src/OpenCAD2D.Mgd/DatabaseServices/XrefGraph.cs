using System;
using System.Collections.Generic;
using OpenCAD2D.Runtime;

namespace OpenCAD2D.DatabaseServices
{
    /// <summary>A graph of nodes, as AutoCAD's <c>Graph</c>, to be read.</summary>
    public class Graph : DisposableWrapper
    {
        private protected readonly List<GraphNode> Nodes = new List<GraphNode>();

        private protected Graph() { }

        /// <summary>Gets how many nodes there are.</summary>
        public int NumNodes => Nodes.Count;

        /// <summary>Gets whether there is no node.</summary>
        public bool IsEmpty => Nodes.Count == 0;

        /// <summary>Gets the first node; null with none.</summary>
        public GraphNode RootNode => Nodes.Count > 0 ? Nodes[0] : null;

        /// <summary>Gets a node by its place.</summary>
        /// <param name="index">The place, from 0.</param>
        /// <returns>The node.</returns>
        public GraphNode Node(int index) => Nodes[index];

        internal void Edge(GraphNode from, GraphNode to)
        {
            if (!from.Outgoing.Contains(to))
            {
                from.Outgoing.Add(to);
                to.Incoming.Add(from);
            }
        }
    }

    /// <summary>A node of a graph, as AutoCAD's <c>GraphNode</c>, to be read.</summary>
    public class GraphNode : DisposableWrapper
    {
        private protected GraphNode(Graph owner) => Owner = owner;

        internal List<GraphNode> Outgoing { get; } = new List<GraphNode>();

        internal List<GraphNode> Incoming { get; } = new List<GraphNode>();

        /// <summary>Gets the graph the node is of.</summary>
        public Graph Owner { get; }

        /// <summary>Gets how many nodes it points to.</summary>
        public int NumOut => Outgoing.Count;

        /// <summary>Gets how many nodes point to it.</summary>
        public int NumIn => Incoming.Count;

        /// <summary>Gets a node it points to.</summary>
        /// <param name="index">The place, from 0.</param>
        /// <returns>The node.</returns>
        public GraphNode Out(int index) => Outgoing[index];

        /// <summary>Gets a node that points to it.</summary>
        /// <param name="index">The place, from 0.</param>
        /// <returns>The node.</returns>
        public GraphNode In(int index) => Incoming[index];
    }

    /// <summary>The external references of a drawing and what references what, as AutoCAD's <c>XrefGraph</c>.</summary>
    public class XrefGraph : Graph
    {
        internal XrefGraph() { }

        /// <summary>Gets the node of the drawing itself.</summary>
        public XrefGraphNode HostDrawing => GetXrefNode(0);

        /// <summary>Gets a node by its place.</summary>
        /// <param name="idx">The place, from 0.</param>
        /// <returns>The node.</returns>
        public XrefGraphNode GetXrefNode(int idx) => (XrefGraphNode)Nodes[idx];

        /// <summary>Gets the node of a reference by its name.</summary>
        /// <param name="name">The name.</param>
        /// <returns>The node; null where there is none.</returns>
        public XrefGraphNode GetXrefNode(string name) => Named(name);

        /// <summary>Gets the node of a reference by its block.</summary>
        /// <param name="btrId">The block.</param>
        /// <returns>The node; null where there is none.</returns>
        public XrefGraphNode GetXrefNode(ObjectId btrId) =>
            (XrefGraphNode)Nodes.Find(n => ((XrefGraphNode)n).BlockTableRecordId == btrId && !btrId.IsNull);

        /// <summary>Gets the node of a drawing.</summary>
        /// <param name="db">The drawing itself, or that of a reference.</param>
        /// <returns>The node; null where there is none.</returns>
        public XrefGraphNode GetXrefNode(Database db) =>
            (XrefGraphNode)Nodes.Find(n => db != null && ReferenceEquals(((XrefGraphNode)n).Database, db));

        internal XrefGraphNode Named(string name) =>
            (XrefGraphNode)
                Nodes.Find(n => string.Equals(((XrefGraphNode)n).Name, name, StringComparison.OrdinalIgnoreCase));

        internal XrefGraphNode Add(XrefGraphNode node)
        {
            Nodes.Add(node);
            return node;
        }
    }

    /// <summary>A drawing of an <see cref="XrefGraph"/>, as AutoCAD's <c>XrefGraphNode</c>.</summary>
    public class XrefGraphNode : GraphNode
    {
        internal XrefGraphNode(XrefGraph owner)
            : base(owner) { }

        internal Database Source { get; set; }

        internal XrefStatus Status { get; set; }

        internal XrefNotificationStatus Notification { get; set; }

        /// <summary>Gets the name of the reference; that of the drawing for the drawing itself.</summary>
        public string Name { get; internal set; }

        /// <summary>Gets the block of the reference; null for the drawing itself and for one nested in another.</summary>
        public ObjectId BlockTableRecordId { get; internal set; }

        /// <summary>Gets the drawing of the node; null for a reference not loaded.</summary>
        public Database Database
        {
            get
            {
                if (Source != null || BlockTableRecordId.IsNull)
                {
                    return Source;
                }

                using (var open = BlockTableRecordId.Database.TransactionManager.StartOpenCloseTransaction())
                {
                    var block = (BlockTableRecord)open.GetObject(BlockTableRecordId, OpenMode.ForRead);
                    return block.GetXrefDatabase(false);
                }
            }
        }

        /// <summary>Gets whether no insert of the drawing places the reference.</summary>
        public bool IsNested { get; internal set; }

        /// <summary>Gets whether the reference is loaded.</summary>
        public XrefStatus XrefStatus => Status;

        /// <summary>Gets how the reference was resolved.</summary>
        public XrefNotificationStatus XrefNotificationStatus => Notification;
    }
}

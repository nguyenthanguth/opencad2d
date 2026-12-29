using System;

namespace OpenCAD2D.DatabaseServices
{
    /// <summary>What an event of a layout is told, as AutoCAD's <c>LayoutEventArgs</c>.</summary>
    public sealed class LayoutEventArgs : EventArgs
    {
        internal LayoutEventArgs(ObjectId id, string name)
        {
            Id = id;
            Name = name;
        }

        /// <summary>Gets the layout; the block of the layout where another space is shown.</summary>
        public ObjectId Id { get; }

        /// <summary>Gets its name.</summary>
        public string Name { get; }
    }

    /// <summary>What the renaming of a layout is told.</summary>
    public sealed class LayoutRenamedEventArgs : EventArgs
    {
        internal LayoutRenamedEventArgs(ObjectId id, string name, string newName)
        {
            Id = id;
            Name = name;
            NewName = newName;
        }

        /// <summary>Gets the layout.</summary>
        public ObjectId Id { get; }

        /// <summary>Gets its name.</summary>
        public string Name { get; }

        /// <summary>Gets the new name.</summary>
        public string NewName { get; }
    }

    /// <summary>What the copying of a layout is told.</summary>
    public sealed class LayoutCopiedEventArgs : EventArgs
    {
        internal LayoutCopiedEventArgs(ObjectId id, string name, ObjectId newId, string newName)
        {
            Id = id;
            Name = name;
            NewId = newId;
            NewName = newName;
        }

        /// <summary>Gets the layout copied.</summary>
        public ObjectId Id { get; }

        /// <summary>Gets its name.</summary>
        public string Name { get; }

        /// <summary>Gets the copy.</summary>
        public ObjectId NewId { get; }

        /// <summary>Gets the new name.</summary>
        public string NewName { get; }
    }

    /// <summary>What an event of a layer state is told, as AutoCAD's <c>LayerStateEventArgs</c>.</summary>
    public sealed class LayerStateEventArgs : EventArgs
    {
        internal LayerStateEventArgs(ObjectId id, string name)
        {
            Id = id;
            Name = name;
        }

        /// <summary>Gets the record that holds the state.</summary>
        public ObjectId Id { get; }

        /// <summary>Gets its name.</summary>
        public string Name { get; }
    }

    /// <summary>What the renaming of a layer state is told.</summary>
    public sealed class LayerStateRenameEventArgs : EventArgs
    {
        internal LayerStateRenameEventArgs(string name, string newName)
        {
            Name = name;
            NewName = newName;
        }

        /// <summary>Gets its name.</summary>
        public string Name { get; }

        /// <summary>Gets the new name.</summary>
        public string NewName { get; }
    }

    /// <summary>What the deleting of a layer state is told.</summary>
    public sealed class LayerStateDeletedEventArgs : EventArgs
    {
        internal LayerStateDeletedEventArgs(string name)
        {
            Name = name;
        }

        /// <summary>Gets its name.</summary>
        public string Name { get; }
    }

    /// <summary>What the change of a layout's plot style table is told.</summary>
    public sealed class PlotStyleTableChangedEventArgs : EventArgs
    {
        internal PlotStyleTableChangedEventArgs(ObjectId id, string newName)
        {
            Id = id;
            NewName = newName;
        }

        /// <summary>Gets the layout.</summary>
        public ObjectId Id { get; }

        /// <summary>Gets the table.</summary>
        public string NewName { get; }
    }

    /// <summary>Handles an event of a layout.</summary>
    /// <param name="sender">The manager.</param>
    /// <param name="e">What happened.</param>
    public delegate void LayoutEventHandler(object sender, LayoutEventArgs e);

    /// <summary>Handles the renaming of a layout.</summary>
    /// <param name="sender">The manager.</param>
    /// <param name="e">What happened.</param>
    public delegate void LayoutRenamedEventHandler(object sender, LayoutRenamedEventArgs e);

    /// <summary>Handles the copying of a layout.</summary>
    /// <param name="sender">The manager.</param>
    /// <param name="e">What happened.</param>
    public delegate void LayoutCopiedEventHandler(object sender, LayoutCopiedEventArgs e);

    /// <summary>Handles the change of a plot style table.</summary>
    /// <param name="sender">The manager.</param>
    /// <param name="e">What happened.</param>
    public delegate void PlotStyleTableChangedEventHandler(object sender, PlotStyleTableChangedEventArgs e);

    /// <summary>Handles an event of a layer state.</summary>
    /// <param name="sender">The manager.</param>
    /// <param name="e">What happened.</param>
    public delegate void LayerStateEventHandler(object sender, LayerStateEventArgs e);

    /// <summary>Handles the renaming of a layer state.</summary>
    /// <param name="sender">The manager.</param>
    /// <param name="e">What happened.</param>
    public delegate void LayerStateRenameEventHandler(object sender, LayerStateRenameEventArgs e);

    /// <summary>Handles the deleting of a layer state.</summary>
    /// <param name="sender">The manager.</param>
    /// <param name="e">What happened.</param>
    public delegate void LayerStateDeletedEventHandler(object sender, LayerStateDeletedEventArgs e);
}

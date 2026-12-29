using System;
using System.Collections.Generic;
using System.Linq;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Geometry;

namespace OpenCAD2D.EditorInput
{
    /// <summary>What a question for objects is about to ask.</summary>
    public sealed class PromptSelectionOptionsEventArgs : EventArgs
    {
        private readonly Point3d[] _points;

        internal PromptSelectionOptionsEventArgs(
            PromptSelectionOptions options,
            SelectionFilter filter,
            Point3d[] points
        )
        {
            Options = options;
            Filter = filter;
            _points = points;
        }

        /// <summary>Gets the question.</summary>
        public PromptSelectionOptions Options { get; }

        /// <summary>Gets the filter; one of no groups where none was given.</summary>
        public SelectionFilter Filter { get; }

        /// <summary>Gets the points of a window, a fence or a polygon; none for the others.</summary>
        /// <returns>The points.</returns>
        public Point3d[] GetPoints() => _points.ToArray();
    }

    /// <summary>How a question for objects was answered.</summary>
    public sealed class PromptSelectionResultEventArgs : EventArgs
    {
        internal PromptSelectionResultEventArgs(PromptSelectionResult result) => Result = result;

        /// <summary>Gets the answer.</summary>
        public PromptSelectionResult Result { get; }
    }

    /// <summary>A handler of what a question for objects is about to ask.</summary>
    /// <param name="sender">The editor.</param>
    /// <param name="e">The question.</param>
    public delegate void PromptSelectionOptionsEventHandler(object sender, PromptSelectionOptionsEventArgs e);

    /// <summary>A handler of the answer of a question for objects.</summary>
    /// <param name="sender">The editor.</param>
    /// <param name="e">The answer.</param>
    public delegate void PromptSelectionResultEventHandler(object sender, PromptSelectionResultEventArgs e);

    /// <summary>Objects about to be added to a selection; the handler can take some out or put others in.</summary>
    public sealed class SelectionAddedEventArgs : EventArgs, IDisposable
    {
        private readonly List<SelectedObject> _added;

        internal SelectionAddedEventArgs(List<SelectedObject> added, SelectedObject[] selection, SelectionFlags flags)
        {
            _added = added;
            Selection = new SelectionSet.Objects(selection);
            Flags = flags;
        }

        /// <summary>Gets what the question allows.</summary>
        public SelectionFlags Flags { get; }

        /// <summary>Gets the objects about to be added.</summary>
        public SelectionSet AddedObjects => new SelectionSet.Objects(_added.ToArray());

        /// <summary>Gets the objects selected before.</summary>
        public SelectionSet Selection { get; }

        /// <summary>Puts another object among those added.</summary>
        /// <param name="value">The object.</param>
        public void Add(SelectedObject value) => _added.Add(value ?? throw new ArgumentNullException(nameof(value)));

        /// <summary>Takes one of the added objects out.</summary>
        /// <param name="index">Its place in <see cref="AddedObjects"/>.</param>
        public void Remove(int index) => _added.RemoveAt(index);

        /// <summary>Does nothing: there is nothing to let go of.</summary>
        public void Dispose() { }
    }

    /// <summary>Objects about to be taken out of a selection; the handler can keep some.</summary>
    public sealed class SelectionRemovedEventArgs : EventArgs, IDisposable
    {
        private readonly List<SelectedObject> _removed;

        internal SelectionRemovedEventArgs(
            List<SelectedObject> removed,
            SelectedObject[] selection,
            SelectionFlags flags
        )
        {
            _removed = removed;
            Selection = new SelectionSet.Objects(selection);
            Flags = flags;
        }

        /// <summary>Gets what the question allows.</summary>
        public SelectionFlags Flags { get; }

        /// <summary>Gets the objects about to be taken out.</summary>
        public SelectionSet RemovedObjects => new SelectionSet.Objects(_removed.ToArray());

        /// <summary>Gets the objects selected before.</summary>
        public SelectionSet Selection { get; }

        /// <summary>Keeps one of the objects in the selection.</summary>
        /// <param name="index">Its place in <see cref="RemovedObjects"/>.</param>
        public void Remove(int index) => _removed.RemoveAt(index);

        /// <summary>Does nothing: there is nothing to let go of.</summary>
        public void Dispose() { }
    }

    /// <summary>The selection a question for objects is about to give; the handler can change it.</summary>
    public sealed class PromptForSelectionEndingEventArgs : EventArgs, IDisposable
    {
        private readonly List<SelectedObject> _selected;

        internal PromptForSelectionEndingEventArgs(List<SelectedObject> selected, SelectionFlags flags)
        {
            _selected = selected;
            Flags = flags;
        }

        /// <summary>Gets what the question allows.</summary>
        public SelectionFlags Flags { get; }

        /// <summary>Gets the objects selected.</summary>
        public SelectionSet Selection => new SelectionSet.Objects(_selected.ToArray());

        /// <summary>Puts another object among them.</summary>
        /// <param name="value">The object.</param>
        public void Add(SelectedObject value) => _selected.Add(value ?? throw new ArgumentNullException(nameof(value)));

        /// <summary>Takes one out.</summary>
        /// <param name="index">Its place in <see cref="Selection"/>.</param>
        public void Remove(int index) => _selected.RemoveAt(index);

        /// <summary>Does nothing: there is nothing to let go of.</summary>
        public void Dispose() { }
    }

    /// <summary>A handler of objects about to be added to a selection.</summary>
    /// <param name="sender">The editor.</param>
    /// <param name="e">The objects.</param>
    public delegate void SelectionAddedEventHandler(object sender, SelectionAddedEventArgs e);

    /// <summary>A handler of objects about to be taken out of a selection.</summary>
    /// <param name="sender">The editor.</param>
    /// <param name="e">The objects.</param>
    public delegate void SelectionRemovedEventHandler(object sender, SelectionRemovedEventArgs e);

    /// <summary>A handler of the selection a question is about to give.</summary>
    /// <param name="sender">The editor.</param>
    /// <param name="e">The selection.</param>
    public delegate void PromptForSelectionEndingEventHandler(object sender, PromptForSelectionEndingEventArgs e);

    /// <summary>What a question for one object is about to ask.</summary>
    public sealed class PromptEntityOptionsEventArgs : EventArgs
    {
        internal PromptEntityOptionsEventArgs(PromptEntityOptions options) => Options = options;

        /// <summary>Gets the question.</summary>
        public PromptEntityOptions Options { get; }
    }

    /// <summary>How a question for one object was answered.</summary>
    public sealed class PromptEntityResultEventArgs : EventArgs
    {
        internal PromptEntityResultEventArgs(PromptEntityResult result) => Result = result;

        /// <summary>Gets the answer.</summary>
        public PromptEntityResult Result { get; }
    }

    /// <summary>The object a question for one object is about to give; the handler can give another, or none.</summary>
    public sealed class PromptForEntityEndingEventArgs : EventArgs, IDisposable
    {
        internal PromptForEntityEndingEventArgs(PromptEntityResult result) => Result = result;

        /// <summary>Gets the answer.</summary>
        public PromptEntityResult Result { get; private set; }

        /// <summary>Takes the object out of the answer, which is then an error.</summary>
        public void RemoveSelectedObject() =>
            Result = new PromptEntityResult(PromptStatus.Error, null, ObjectId.Null, default);

        /// <summary>Gives another object in the answer.</summary>
        /// <param name="newValue">The object.</param>
        public void ReplaceSelectedObject(SelectedObject newValue) =>
            Result = new PromptEntityResult(
                PromptStatus.OK,
                null,
                (newValue ?? throw new ArgumentNullException(nameof(newValue))).ObjectId,
                Result.PickedPoint
            );

        /// <summary>Does nothing: there is nothing to let go of.</summary>
        public void Dispose() { }
    }

    /// <summary>What a question for an object inside a block is about to ask.</summary>
    public sealed class PromptNestedEntityOptionsEventArgs : EventArgs
    {
        internal PromptNestedEntityOptionsEventArgs(PromptNestedEntityOptions options) => Options = options;

        /// <summary>Gets the question.</summary>
        public PromptNestedEntityOptions Options { get; }
    }

    /// <summary>How a question for an object inside a block was answered.</summary>
    public sealed class PromptNestedEntityResultEventArgs : EventArgs
    {
        internal PromptNestedEntityResultEventArgs(PromptNestedEntityResult result) => Result = result;

        /// <summary>Gets the answer.</summary>
        public PromptNestedEntityResult Result { get; }
    }

    /// <summary>A handler of what a question for one object is about to ask.</summary>
    /// <param name="sender">The editor.</param>
    /// <param name="e">The question.</param>
    public delegate void PromptEntityOptionsEventHandler(object sender, PromptEntityOptionsEventArgs e);

    /// <summary>A handler of the answer of a question for one object.</summary>
    /// <param name="sender">The editor.</param>
    /// <param name="e">The answer.</param>
    public delegate void PromptEntityResultEventHandler(object sender, PromptEntityResultEventArgs e);

    /// <summary>A handler of the object a question is about to give.</summary>
    /// <param name="sender">The editor.</param>
    /// <param name="e">The answer.</param>
    public delegate void PromptForEntityEndingEventHandler(object sender, PromptForEntityEndingEventArgs e);

    /// <summary>A handler of what a question for an object inside a block is about to ask.</summary>
    /// <param name="sender">The editor.</param>
    /// <param name="e">The question.</param>
    public delegate void PromptNestedEntityOptionsEventHandler(object sender, PromptNestedEntityOptionsEventArgs e);

    /// <summary>A handler of the answer of a question for an object inside a block.</summary>
    /// <param name="sender">The editor.</param>
    /// <param name="e">The answer.</param>
    public delegate void PromptNestedEntityResultEventHandler(object sender, PromptNestedEntityResultEventArgs e);
}

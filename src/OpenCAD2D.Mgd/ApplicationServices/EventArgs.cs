using System;

namespace OpenCAD2D.ApplicationServices
{
    /// <summary>A command that starts or ends.</summary>
    public sealed class CommandEventArgs : EventArgs
    {
        /// <summary>Makes the data of no command, as AutoCAD's constructor.</summary>
        public CommandEventArgs()
            : this(string.Empty) { }

        internal CommandEventArgs(string name) => GlobalCommandName = name;

        /// <summary>Gets the command's name, in capitals: LINE.</summary>
        public string GlobalCommandName { get; }
    }

    /// <summary>A handler of a command's start or end.</summary>
    /// <param name="sender">The drawing.</param>
    /// <param name="e">The command.</param>
    public delegate void CommandEventHandler(object sender, CommandEventArgs e);

    /// <summary>A name typed that is no command.</summary>
    public sealed class UnknownCommandEventArgs : EventArgs
    {
        internal UnknownCommandEventArgs(string name) => GlobalCommandName = name;

        /// <summary>Gets the name typed, in capitals: FOOBAR.</summary>
        public string GlobalCommandName { get; }
    }

    /// <summary>A handler of a name that is no command.</summary>
    /// <param name="sender">The drawing.</param>
    /// <param name="e">The name.</param>
    public delegate void UnknownCommandEventHandler(object sender, UnknownCommandEventArgs e);

    /// <summary>A line of AutoLISP about to be evaluated.</summary>
    public sealed class LispWillStartEventArgs : EventArgs
    {
        internal LispWillStartEventArgs(string line) => FirstLine = line;

        /// <summary>Gets the first line of the expression, as typed: <c>(car 5)</c>.</summary>
        public string FirstLine { get; }
    }

    /// <summary>A handler of a line of AutoLISP about to be evaluated.</summary>
    /// <param name="sender">The drawing.</param>
    /// <param name="e">The line.</param>
    public delegate void LispWillStartEventHandler(object sender, LispWillStartEventArgs e);

    /// <summary>A system variable about to change.</summary>
    public sealed class SystemVariableChangingEventArgs : EventArgs
    {
        internal SystemVariableChangingEventArgs(string name) => Name = name;

        /// <summary>Gets the variable's name, in capitals.</summary>
        public string Name { get; }
    }

    /// <summary>A handler of a system variable about to change.</summary>
    /// <param name="sender">Null, as AutoCAD's.</param>
    /// <param name="e">The variable.</param>
    public delegate void SystemVariableChangingEventHandler(object sender, SystemVariableChangingEventArgs e);

    /// <summary>A system variable that was set.</summary>
    public sealed class SystemVariableChangedEventArgs : EventArgs
    {
        internal SystemVariableChangedEventArgs(string name) => Name = name;

        /// <summary>Gets the variable's name, in capitals.</summary>
        public string Name { get; }

        /// <summary>Gets true, as AutoCAD 2021 gives even where the value set is the one it had.</summary>
        public bool Changed => true;
    }

    /// <summary>A handler of a system variable that was set.</summary>
    /// <param name="sender">Null, as AutoCAD's.</param>
    /// <param name="e">The variable.</param>
    public delegate void SystemVariableChangedEventHandler(object sender, SystemVariableChangedEventArgs e);

    /// <summary>A drawing that is created, shown or about to be closed.</summary>
    public sealed class DocumentCollectionEventArgs : EventArgs
    {
        internal DocumentCollectionEventArgs(Document document) => Document = document;

        /// <summary>Gets the drawing.</summary>
        public Document Document { get; }
    }

    /// <summary>A handler of what happens to a drawing among those open.</summary>
    /// <param name="sender">The drawings.</param>
    /// <param name="e">The drawing.</param>
    public delegate void DocumentCollectionEventHandler(object sender, DocumentCollectionEventArgs e);

    /// <summary>A drawing that was closed.</summary>
    public sealed class DocumentDestroyedEventArgs : EventArgs
    {
        internal DocumentDestroyedEventArgs(string fileName) => FileName = fileName;

        /// <summary>Gets the file it was, or its name.</summary>
        public string FileName { get; }
    }

    /// <summary>A handler of a drawing that was closed.</summary>
    /// <param name="sender">The drawings.</param>
    /// <param name="e">Its file.</param>
    public delegate void DocumentDestroyedEventHandler(object sender, DocumentDestroyedEventArgs e);

    /// <summary>A change of <see cref="DocumentCollection.DocumentActivationEnabled"/>.</summary>
    public sealed class DocumentActivationChangedEventArgs : EventArgs
    {
        internal DocumentActivationChangedEventArgs(bool value) => NewValue = value;

        /// <summary>Gets whether another drawing may be shown now.</summary>
        public bool NewValue { get; }
    }

    /// <summary>A handler of a change of whether another drawing may be shown.</summary>
    /// <param name="sender">The drawings.</param>
    /// <param name="e">The new value.</param>
    public delegate void DocumentActivationChangedEventHandler(object sender, DocumentActivationChangedEventArgs e);

    /// <summary>The user is about to close a drawing; a handler may refuse.</summary>
    public sealed class DocumentBeginCloseEventArgs : EventArgs
    {
        /// <summary>Makes the data of a close nobody has refused yet, as AutoCAD's constructor.</summary>
        public DocumentBeginCloseEventArgs() { }

        internal bool IsVetoed { get; private set; }

        /// <summary>Keeps the drawing open.</summary>
        public void Veto() => IsVetoed = true;
    }

    /// <summary>A handler of the close of a drawing.</summary>
    /// <param name="sender">The drawing.</param>
    /// <param name="e">What refuses the close.</param>
    public delegate void DocumentBeginCloseEventHandler(object sender, DocumentBeginCloseEventArgs e);

    /// <summary>The app is about to close; a handler may refuse.</summary>
    public sealed class BeginQuitEventArgs : EventArgs
    {
        private readonly CadQuitEventArgs _inner;

        internal BeginQuitEventArgs(CadQuitEventArgs inner) => _inner = inner;

        /// <summary>Gets or sets whether the app stays open; once refused it stays refused.</summary>
        public bool IsVetoed
        {
            get => _inner.IsVetoed;
            set
            {
                if (value)
                {
                    _inner.Veto();
                }
            }
        }
    }

    /// <summary>A handler of the app about to close.</summary>
    /// <param name="sender">The app.</param>
    /// <param name="e">What refuses it.</param>
    public delegate void BeginQuitEventHandler(object sender, BeginQuitEventArgs e);

    /// <summary>What <see cref="DocumentCollection.ExecuteInApplicationContext"/> runs.</summary>
    /// <param name="userData">What was given with it.</param>
    public delegate void ExecuteInApplicationContextCallback(object userData);

    /// <summary>Where a drawing was double-clicked, <see cref="Core.Application.BeginDoubleClick"/>.</summary>
    public sealed class BeginDoubleClickEventArgs : EventArgs
    {
        internal BeginDoubleClickEventArgs(Geometry.Point3d location) => Location = location;

        /// <summary>Gets the point.</summary>
        public Geometry.Point3d Location { get; }
    }

    /// <summary>Told of a double click in a drawing.</summary>
    /// <param name="sender">Null.</param>
    /// <param name="e">Where it was.</param>
    public delegate void BeginDoubleClickEventHandler(object sender, BeginDoubleClickEventArgs e);
}

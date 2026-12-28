namespace OpenCAD2D.Runtime
{
    /// <summary>A call refused, with the reason a tool reads in <see cref="ErrorStatus"/>.</summary>
    public class Exception : System.Exception
    {
        /// <summary>Makes the exception of a reason, its message the reason's name.</summary>
        /// <param name="es">The reason.</param>
        public Exception(ErrorStatus es)
            : this(es, es.ToString()) { }

        /// <summary>Makes the exception of a reason with a message of its own.</summary>
        /// <param name="es">The reason.</param>
        /// <param name="message">The message.</param>
        public Exception(ErrorStatus es, string message)
            : base(message) => ErrorStatus = es;

        /// <summary>Gets why the call was refused.</summary>
        public ErrorStatus ErrorStatus { get; }
    }
}

namespace OpenCAD2D.Runtime
{
    /// <summary>A call refused, with the reason a tool reads in <see cref="ErrorStatus"/>.</summary>
    public class Exception : System.Exception
    {
        /// <summary>Makes an exception of eInvalidInput with .NET's own message.</summary>
        public Exception() => ErrorStatus = ErrorStatus.InvalidInput;

        /// <summary>Makes the exception of a reason, its message the reason's name: <c>eInvalidInput</c>.</summary>
        /// <param name="es">The reason.</param>
        public Exception(ErrorStatus es)
            : this(es, ErrorWords.Of(es)) { }

        /// <summary>Makes the exception of a reason with a message of its own.</summary>
        /// <param name="es">The reason.</param>
        /// <param name="message">The message.</param>
        public Exception(ErrorStatus es, string message)
            : base(message) => ErrorStatus = es;

        /// <summary>Makes the exception of a reason with a message and what caused it.</summary>
        /// <param name="es">The reason.</param>
        /// <param name="message">The message.</param>
        /// <param name="innerException">The cause.</param>
        public Exception(ErrorStatus es, string message, System.Exception innerException)
            : base(message, innerException) => ErrorStatus = es;

        /// <summary>Gets or sets why the call was refused; a new reason does not change the message.</summary>
        public ErrorStatus ErrorStatus { get; set; }
    }
}

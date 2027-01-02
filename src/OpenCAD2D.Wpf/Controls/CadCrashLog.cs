using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using GeometryHelper;
using GeometryHelper.Enums;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// The crash log of the apps: what an exception nobody caught leaves in <c>%AppData%\OpenCAD2D\crash.log</c>,
    /// and the handlers that write it. An exception of the window's thread is written, shown in a message box and marked
    /// handled, so the app and its drawings stay; an exception of another thread, or one nobody observed in a task, is written
    /// and left to run its course. Out of memory and the faults of native code (an access violation) are written too but
    /// end the app, as the process cannot go on after them; a stack overflow ends it before any handler runs and is not
    /// written at all.
    /// </summary>
    internal static class CadCrashLog
    {
        /// <summary>The size past which the log is moved to <c>crash.old.log</c> and begun again, so that the two files hold at most twice this.</summary>
        internal const long MaxBytes = 256 * 1024;

        private static readonly object Gate = new object();

        /// <summary>
        /// Gets or sets the file the log is kept in: %AppData%\OpenCAD2D\crash.log until set. A test that runs the host sets a file of
        /// its own, so that none of them writes the user's.
        /// </summary>
        internal static string DefaultPath { get; set; } =
            Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "OpenCAD2D",
                "crash.log"
            );

        /// <summary>
        /// Says whether the process cannot be trusted to go on after the exception: out of memory or a fault of native code,
        /// either on the outer exception or anywhere inside its <see cref="Exception.InnerException"/> chain and
        /// <see cref="AggregateException.InnerExceptions"/>.
        /// </summary>
        internal static bool IsFatal(Exception exception) =>
            Contains(exception, ex =>
                ex is OutOfMemoryException || ex is AccessViolationException || ex is SEHException
            );

        private static bool IsNativeFault(Exception exception) =>
            Contains(exception, ex => ex is AccessViolationException || ex is SEHException);

        private static bool Contains(Exception root, Func<Exception, bool> match)
        {
            if (root == null)
            {
                return false;
            }

            var pending = new Stack<Exception>();
            var seen = new HashSet<Exception>();
            pending.Push(root);

            while (pending.Count > 0)
            {
                Exception current = pending.Pop();

                if (current == null || !seen.Add(current))
                {
                    continue;
                }

                if (match(current))
                {
                    return true;
                }

                if (current is AggregateException aggregate && aggregate.InnerExceptions != null)
                {
                    foreach (Exception inner in aggregate.InnerExceptions)
                    {
                        if (inner != null)
                        {
                            pending.Push(inner);
                        }
                    }
                }

                if (current.InnerException != null)
                {
                    pending.Push(current.InnerException);
                }
            }

            return false;
        }

        /// <summary>Writes one entry: the exception with its inner ones, where it was caught, the app's version and the time.</summary>
        internal static string Format(Exception exception, string source, string lastCommand, DateTime time)
        {
            var text = new StringBuilder();
            text.AppendLine(
                "==== " + time.ToString("yyyy-MM-dd HH:mm:ss.fff zzz", CultureInfo.InvariantCulture) + " ===="
            );
            Assembly entry = Assembly.GetEntryAssembly() ?? typeof(CadCrashLog).Assembly;
            text.AppendLine(
                // not translated: written into the crash log
                "App: "
                    + entry.GetName().Name
                    + " "
                    + entry.GetName().Version
                    + ", "
                    + RuntimeInformation.FrameworkDescription
            );
            // not translated: written into the crash log
            text.AppendLine("OS: " + RuntimeInformation.OSDescription);
            // not translated: written into the crash log
            text.AppendLine("Caught by: " + source);
            // not translated: written into the crash log
            text.AppendLine("Last command: " + (string.IsNullOrEmpty(lastCommand) ? "(none)" : lastCommand));
            // not translated: written into the crash log
            text.AppendLine("Fatal: " + (IsFatal(exception) ? "yes" : "no"));
            // not translated: written into the crash log
            text.AppendLine(exception == null ? "(no exception)" : exception.ToString());
            text.AppendLine();
            return text.ToString();
        }

        /// <summary>
        /// Appends the entry to the file, first moving a file past <see cref="MaxBytes"/> to <c>crash.old.log</c> beside it. It
        /// never throws: a log that cannot be written must not hide the crash it was written for.
        /// </summary>
        /// <returns>The path written; null where it could not be.</returns>
        internal static string Write(string path, Exception exception, string source, string lastCommand)
        {
            try
            {
                string entry = Format(exception, source, lastCommand, DateTime.Now);

                lock (Gate)
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
                    var info = new FileInfo(path);

                    if (info.Exists && info.Length > MaxBytes)
                    {
                        string old = Path.Combine(
                            info.DirectoryName,
                            Path.GetFileNameWithoutExtension(path) + ".old" + info.Extension
                        );
                        File.Copy(path, old, true);
                        File.Delete(path);
                    }

                    File.AppendAllText(path, entry, new UTF8Encoding(false));
                }

                return path;
            }
            catch (Exception ex)
                when (ex is IOException
                    || ex is UnauthorizedAccessException
                    || ex is ArgumentException
                    || ex is NotSupportedException
                    || ex is SecurityException
                )
            {
                GeometryHelperLog.Warn("CadCrashLog: the crash log could not be written.", ex);
                return null;
            }
        }

        /// <summary>
        /// Writes the exception to the file and to <see cref="GeometryHelperLog"/>; the message box and the Handled mark of a
        /// dispatcher exception are the caller's.
        /// </summary>
        /// <returns>The path written; null where it could not be.</returns>
        internal static string Record(string path, Exception exception, string source, Func<string> lastCommand)
        {
            string last = null;

            try
            {
                last = lastCommand?.Invoke();
            }
            catch (Exception)
            {
                // The command is only for the log; a session in the middle of a crash may not say it.
            }

            GeometryHelperLog.Warn("CadCrashLog: unhandled exception caught by " + source + ".", exception);
            return Write(path, exception, source, last);
        }

        /// <summary>
        /// The writer the app gives <see cref="GeometryHelperLog.Writer"/>: every message goes to the trace as the default writer
        /// does, and an <see cref="GeometryHelperLogLevel.Err"/> that comes with an exception, which is what the engine says of a
        /// field, a table or a document it could not work out and went on without, is written to the crash log as well, marked
        /// not fatal, so that a developer finds it there.
        /// </summary>
        /// <param name="path">The log file; null for <see cref="DefaultPath"/>.</param>
        /// <param name="lastCommand">Says the command run last, for the log; null for none.</param>
        /// <returns>The writer.</returns>
        internal static Action<GeometryHelperLogLevel, string, Exception> LogWriter(
            string path,
            Func<string> lastCommand
        ) =>
            (level, message, exception) =>
            {
                Trace.WriteLine(GeometryHelperLog.Format(level, message, exception), GeometryHelperLog.TraceCategory);

                if (level == GeometryHelperLogLevel.Err && exception != null)
                {
                    string last = null;

                    try
                    {
                        last = lastCommand?.Invoke();
                    }
                    catch (Exception)
                    {
                        // The command is only for the log.
                    }

                    // not translated: written into the crash log
                    Write(path ?? DefaultPath, exception, "GeometryHelperLog.Err: " + message, last);
                }
            };

        /// <summary>What the message box says of an exception of the window's thread.</summary>
        /// <param name="exception">The exception.</param>
        /// <param name="path">The crash log the entry was written to; null where it could not be written.</param>
        /// <param name="copies">How many autosave copies were written before the app ends; 0 for none.</param>
        internal static string Message(Exception exception, string path, int copies = 0)
        {
            string where =
                path == null
                    ? CadTexts.Get("ui.crash-log.the-details-could-not-be-written")
                    : CadTexts.Format("ui.crash-log.details-were-written-to", path);
            return IsFatal(exception)
                ? copies > 0
                    ? CadTexts.Format("ui.crash-log.a-fatal-error-saved", exception.Message, where, copies)
                    : CadTexts.Format("ui.crash-log.a-fatal-error-not-saved", exception.Message, where)
                : CadTexts.Format(
                    "ui.crash-log.an-error-occurred-the-drawing-is",
                    exception.Message.TrimEnd('.'),
                    where
                );
        }

        /// <summary>The fatal exception the window's handler wrote last, so that the domain handler does not write it again.</summary>
        private static Exception _lastFatal;

        /// <summary>
        /// Set while the message box of an exception of the window's thread is up. The box runs a message loop of its own, in
        /// which a timer or a render pass can raise the same fault again; that one is written but gets no box of its own.
        /// </summary>
        [ThreadStatic]
        private static bool _showing;

        /// <summary>
        /// What the window's thread does with an exception nobody caught: writes it, shows the box (one at a time: a fault that
        /// comes back while a box is up is written only), and says whether the app goes on. An out of memory error first tries
        /// <paramref name="autosave"/>, so that the changes of the drawings are kept in their copies beside them; a native fault
        /// does not, as the memory it would read may be broken.
        /// </summary>
        /// <param name="path">The log file.</param>
        /// <param name="appName">The name in the title of the message box.</param>
        /// <param name="exception">The exception.</param>
        /// <param name="lastCommand">Says the command run last, for the log; null for none.</param>
        /// <param name="autosave">Writes the autosave copies and gives them; null for none.</param>
        /// <param name="show">Shows the message box: its text, then its title.</param>
        /// <returns>Whether the exception is handled and the app goes on: false after a fatal one.</returns>
        internal static bool OnDispatcherException(
            string path,
            string appName,
            Exception exception,
            Func<string> lastCommand,
            Func<IReadOnlyList<string>> autosave,
            Action<string, string> show
        )
        {
            string written = Record(path, exception, "Application.DispatcherUnhandledException", lastCommand);
            bool fatal = IsFatal(exception);

            if (fatal)
            {
                _lastFatal = exception;
            }

            if (_showing)
            {
                return !fatal;
            }

            _showing = true;

            try
            {
                int copies = 0;

                if (fatal && !IsNativeFault(exception) && autosave != null)
                {
                    try
                    {
                        copies = autosave()?.Count ?? 0;
                    }
                    catch (Exception ex)
                    {
                        GeometryHelperLog.Warn("CadCrashLog: the autosave before the end could not be written.", ex);
                    }
                }

                try
                {
                    show(CadUiLanguage.Show(Message(exception, written, copies)), appName);
                }
                catch (Exception ex)
                {
                    GeometryHelperLog.Warn("CadCrashLog: the message box could not be shown.", ex);
                }
            }
            finally
            {
                _showing = false;
            }

            return !fatal;
        }

        /// <summary>
        /// What any other thread does with an exception nobody caught: writes it, unless the window's handler has written this
        /// very exception already (a fatal one goes on to end the app and arrives here too).
        /// </summary>
        /// <param name="path">The log file.</param>
        /// <param name="exceptionObject">What was thrown.</param>
        /// <param name="isTerminating">Whether the runtime ends the app after it.</param>
        /// <param name="lastCommand">Says the command run last, for the log; null for none.</param>
        internal static void OnDomainException(
            string path,
            object exceptionObject,
            bool isTerminating,
            Func<string> lastCommand
        )
        {
            if (exceptionObject != null && ReferenceEquals(exceptionObject, _lastFatal))
            {
                return;
            }

            Record(
                path,
                exceptionObject as Exception
                    ?? new InvalidOperationException(Convert.ToString(exceptionObject, CultureInfo.InvariantCulture)),
                // not translated: written into the crash log
                "AppDomain.UnhandledException (terminating: " + isTerminating + ")",
                lastCommand
            );
        }

        /// <summary>
        /// Puts the handlers in: the window's thread (written, shown one box at a time, handled), any other thread (written) and
        /// a task whose exception nobody observed (written and observed).
        /// </summary>
        /// <param name="application">The application whose dispatcher is watched.</param>
        /// <param name="appName">The name in the title of the message box.</param>
        /// <param name="lastCommand">Says the command run last, for the log; null for none.</param>
        /// <param name="path">The log file; null for <see cref="DefaultPath"/>.</param>
        /// <param name="autosave">
        /// Writes the autosave copies of the drawings with changes and gives them; tried before the app ends on an out of
        /// memory error. Null for none.
        /// </param>
        internal static void Install(
            Application application,
            string appName,
            Func<string> lastCommand,
            string path = null,
            Func<IReadOnlyList<string>> autosave = null
        )
        {
            path = path ?? DefaultPath;

            application.DispatcherUnhandledException += (s, e) =>
                e.Handled = OnDispatcherException(path, appName, e.Exception, lastCommand, autosave, (text, title) =>
                    MessageBox.Show(text, title, MessageBoxButton.OK, MessageBoxImage.Error)
                );

            AppDomain.CurrentDomain.UnhandledException += (s, e) =>
                OnDomainException(path, e.ExceptionObject, e.IsTerminating, lastCommand);

            TaskScheduler.UnobservedTaskException += (s, e) =>
            {
                Record(path, e.Exception, "TaskScheduler.UnobservedTaskException", lastCommand);
                e.SetObserved();
            };
        }
    }
}

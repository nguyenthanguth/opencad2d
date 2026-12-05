using System;
using System.IO;
using System.Text;

namespace OpenCAD2D.Remote
{
    /// <summary>
    /// The frames of the channel: a message is its JSON in UTF-8 behind its length as four bytes, least significant first.
    /// </summary>
    internal static class RemoteFrames
    {
        /// <summary>The longest message either side takes, 512 MiB: a drawing's worth of entities, and no more.</summary>
        public const int MaxLength = 512 * 1024 * 1024;

        /// <summary>The buffer a body starts in, 1 MiB; it doubles as the bytes arrive, up to the declared length.</summary>
        private const int FirstChunk = 1024 * 1024;

        private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);

        /// <summary>Writes a message and flushes it.</summary>
        /// <exception cref="IOException">Thrown when the stream is closed or the message holds text that is not valid UTF-8.</exception>
        public static void Write(Stream stream, JsonObject message)
        {
            byte[] body;

            try
            {
                body = Utf8.GetBytes(RemoteJson.Write(message));
            }
            catch (EncoderFallbackException ex)
            {
                throw new IOException("A message holds text that is not valid UTF-8: " + ex.Message, ex);
            }

            if (body.Length > MaxLength)
            {
                throw new CadRemoteException(
                    "The message is " + body.Length + " bytes long, over the " + MaxLength + " the channel takes."
                );
            }

            byte[] head =
            {
                (byte)body.Length,
                (byte)(body.Length >> 8),
                (byte)(body.Length >> 16),
                (byte)(body.Length >> 24),
            };
            stream.Write(head, 0, 4);
            stream.Write(body, 0, body.Length);
            stream.Flush();
        }

        /// <summary>Reads a message; null where the other side closed the stream before the next one began.</summary>
        /// <exception cref="IOException">Thrown when the stream ends inside a message or it is longer than the channel takes.</exception>
        public static JsonObject Read(Stream stream)
        {
            byte[] head = new byte[4];

            if (!ReadAll(stream, head, true))
            {
                return null;
            }

            int length = head[0] | (head[1] << 8) | (head[2] << 16) | (head[3] << 24);

            if (length < 0 || length > MaxLength)
            {
                throw new IOException("A message of " + (uint)length + " bytes is over what the channel takes.");
            }

            byte[] body = ReadBody(stream, length);

            try
            {
                return RemoteJson.Parse(Utf8.GetString(body)) as JsonObject
                    ?? throw new IOException("A message is not a JSON object.");
            }
            catch (DecoderFallbackException ex)
            {
                throw new IOException("A message is not valid UTF-8: " + ex.Message, ex);
            }
            catch (FormatException ex)
            {
                throw new IOException("A message is not JSON: " + ex.Message, ex);
            }
        }

        /// <summary>
        /// Reads the body of a message of the declared length into a buffer that grows with the bytes that arrive, so that a
        /// header declaring 400 MiB followed by nothing holds a megabyte, not 400 MiB.
        /// </summary>
        private static byte[] ReadBody(Stream stream, int length)
        {
            byte[] body = new byte[Math.Min(length, FirstChunk)];
            int read = 0;

            while (true)
            {
                while (read < body.Length)
                {
                    int n = stream.Read(body, read, body.Length - read);

                    if (n <= 0)
                    {
                        throw new IOException("The channel closed inside a message.");
                    }

                    read += n;
                }

                if (read == length)
                {
                    return body;
                }

                Array.Resize(ref body, (int)Math.Min((long)length, (long)body.Length * 2));
            }
        }

        private static bool ReadAll(Stream stream, byte[] buffer, bool endAllowedAtStart)
        {
            int read = 0;

            while (read < buffer.Length)
            {
                int n = stream.Read(buffer, read, buffer.Length - read);

                if (n <= 0)
                {
                    if (read == 0 && endAllowedAtStart)
                    {
                        return false;
                    }

                    throw new IOException("The channel closed inside a message.");
                }

                read += n;
            }

            return true;
        }
    }
}

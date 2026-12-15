using System.Text;

namespace Lab06.Shared.Protocol;

// Splits a byte stream into newline-terminated UTF-8 frames. Not thread-safe: one reader per stream.
public sealed class FrameReader(Stream stream, int maxFrameBytes = FrameReader.DefaultMaxFrameBytes)
{
    public const int DefaultMaxFrameBytes = 1024 * 1024;

    private byte[] _buffer = new byte[16 * 1024];
    private int _start;
    private int _end;

    // Returns null when the remote side closed the connection.
    public async Task<string?> ReadFrameAsync(CancellationToken cancellationToken)
    {
        while (true)
        {
            var newlineIndex = Array.IndexOf(_buffer, (byte)'\n', _start, _end - _start);
            if (newlineIndex >= 0)
            {
                var line = Encoding.UTF8.GetString(_buffer, _start, newlineIndex - _start).TrimEnd('\r');
                _start = newlineIndex + 1;
                if (line.Length == 0)
                {
                    continue;
                }

                return line;
            }

            if (_end - _start > maxFrameBytes)
            {
                throw new InvalidDataException($"Frame exceeds {maxFrameBytes} bytes.");
            }

            Compact();
            var bytesRead = await stream.ReadAsync(_buffer.AsMemory(_end), cancellationToken);
            if (bytesRead == 0)
            {
                return null;
            }

            _end += bytesRead;
        }
    }

    private void Compact()
    {
        if (_start > 0)
        {
            Buffer.BlockCopy(_buffer, _start, _buffer, 0, _end - _start);
            _end -= _start;
            _start = 0;
        }

        if (_end == _buffer.Length)
        {
            Array.Resize(ref _buffer, _buffer.Length * 2);
        }
    }
}

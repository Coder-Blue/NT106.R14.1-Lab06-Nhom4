using System.Text;

namespace Lab06.Shared.Protocol;

// Serializes writes so frames from different threads never interleave on the same stream.
public sealed class FrameWriter(Stream stream) : IDisposable
{
    private readonly SemaphoreSlim _writeLock = new(1, 1);

    public Task WriteAsync<TPayload>(string type, TPayload payload, CancellationToken cancellationToken) =>
        WriteLineAsync(WireCodec.Encode(type, payload), cancellationToken);

    public async Task WriteLineAsync(string line, CancellationToken cancellationToken)
    {
        var bytes = Encoding.UTF8.GetBytes(line + "\n");
        await _writeLock.WaitAsync(cancellationToken);
        try
        {
            await stream.WriteAsync(bytes, cancellationToken);
            await stream.FlushAsync(cancellationToken);
        }
        finally
        {
            _writeLock.Release();
        }
    }

    public void Dispose() => _writeLock.Dispose();
}

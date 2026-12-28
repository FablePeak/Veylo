using System.Buffers;
using System.Security.Cryptography;

namespace Veylo.Vault;

/// <summary>
/// Collects a file of unknown length in pieces. A buffer that doubles holds up to three times the file while it grows.
/// What was written holds secrets: disposing clears it.
/// </summary>
internal sealed class SegmentedBuffer : IBufferWriter<byte>, IDisposable
{
    private const int SegmentSize = 128 * 1024;

    private readonly List<ArraySegment<byte>> _full = [];
    private byte[] _current = [];
    private int _used;

    public void Advance(int count) => _used += count;

    public Memory<byte> GetMemory(int sizeHint = 0)
    {
        if (_current.Length - _used < Math.Max(sizeHint, 1))
        {
            if (_used > 0) _full.Add(new ArraySegment<byte>(_current, 0, _used));
            _current = new byte[Math.Max(SegmentSize, sizeHint)];
            _used = 0;
        }

        return _current.AsMemory(_used);
    }

    public Span<byte> GetSpan(int sizeHint = 0) => GetMemory(sizeHint).Span;

    public byte[] ToArray()
    {
        var result = new byte[_full.Sum(segment => segment.Count) + _used];
        var at = 0;
        foreach (var segment in _full)
        {
            segment.CopyTo(result, at);
            at += segment.Count;
        }

        _current.AsSpan(0, _used).CopyTo(result.AsSpan(at));
        return result;
    }

    public void Dispose()
    {
        foreach (var segment in _full) CryptographicOperations.ZeroMemory(segment);
        CryptographicOperations.ZeroMemory(_current);
        _full.Clear();
        (_current, _used) = ([], 0);
    }
}

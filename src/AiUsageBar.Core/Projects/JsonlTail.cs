using System.Buffers;

namespace AiUsageBar.Core.Projects;

/// <summary>記住一個 jsonl 讀到哪裡，只交出新增的完整行；檔案被換掉就從頭重讀。</summary>
public sealed class JsonlTail
{
    const int HeadSize = 256;
    const int ChunkSize = 1 << 20;

    byte[] _head = [];
    long _offset, _length;
    DateTime _modified;

    public long BytesRead { get; private set; }

    /// <param name="onReset">檔案被換掉：先前從這個檔得到的結果要作廢。</param>
    public void Read(FileInfo file, Action onReset, Action<ReadOnlyMemory<byte>> onLine)
    {
        if (file.Length == _length && file.LastWriteTimeUtc == _modified) return;
        using var stream = new FileStream(file.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1);

        if (_offset > 0 && (stream.Length < _offset || !HeadMatches(stream)))
        {
            (_offset, _head) = (0, []);
            onReset();
        }
        stream.Position = _offset;

        var buffer = ArrayPool<byte>.Shared.Rent(ChunkSize);
        try
        {
            var kept = 0; // 緩衝區開頭尚未遇到換行的 bytes
            for (int n; (n = stream.Read(buffer, kept, buffer.Length - kept)) > 0;)
            {
                BytesRead += n;
                var filled = kept + n;
                if (_head.Length < HeadSize && _offset == 0) _head = buffer[..Math.Min(HeadSize, filled)];
                var start = 0;
                for (int i; (i = buffer.AsSpan(start, filled - start).IndexOf((byte)'\n')) >= 0; start += i + 1)
                    onLine(buffer.AsMemory(start, i));
                _offset += start;
                kept = filled - start;
                buffer.AsSpan(start, kept).CopyTo(buffer);
                if (kept < buffer.Length) continue;
                var larger = ArrayPool<byte>.Shared.Rent(buffer.Length * 2);
                buffer.AsSpan(0, kept).CopyTo(larger);
                ArrayPool<byte>.Shared.Return(buffer);
                buffer = larger;
            }
        }
        finally { ArrayPool<byte>.Shared.Return(buffer); }
        if (_offset < _head.Length) _head = _head[..(int)_offset]; // 只比對已確認的完整行
        (_length, _modified) = (file.Length, file.LastWriteTimeUtc);
    }

    bool HeadMatches(FileStream stream)
    {
        var now = new byte[_head.Length];
        stream.ReadExactly(now);
        BytesRead += now.Length;
        return now.AsSpan().SequenceEqual(_head);
    }
}

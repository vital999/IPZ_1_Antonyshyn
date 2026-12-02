using System.Buffers.Binary;
using System.Text.Json;

namespace Library.Shared.Protocol;

/// <summary>
/// Пакет протоколу поверх TCP: 4 байти довжини (big-endian) + тіло JSON у UTF-8.
/// Довжина потрібна, бо TCP передає потік байтів і не зберігає межі повідомлень.
/// </summary>
public static class Frame
{
    /// <summary>Найбільший дозволений розмір тіла пакета (1 МіБ).</summary>
    public const int MaxSize = 1 << 20;

    public static async Task WriteAsync(Stream stream, object message, CancellationToken ct = default)
    {
        byte[] body = JsonSerializer.SerializeToUtf8Bytes(message, message.GetType(), Json.Options);
        if (body.Length > MaxSize)
        {
            throw new InvalidDataException($"Пакет завеликий: {body.Length} байт");
        }

        byte[] header = new byte[4];
        BinaryPrimitives.WriteInt32BigEndian(header, body.Length);
        await stream.WriteAsync(header, ct).ConfigureAwait(false);
        await stream.WriteAsync(body, ct).ConfigureAwait(false);
        await stream.FlushAsync(ct).ConfigureAwait(false);
    }

    /// <summary>Читає один пакет; повертає null, якщо співрозмовник закрив з'єднання між пакетами.</summary>
    public static async Task<T?> ReadAsync<T>(Stream stream, CancellationToken ct = default)
        where T : class
    {
        byte[] header = new byte[4];
        if (!await ReadExactAsync(stream, header, ct).ConfigureAwait(false))
        {
            return null;
        }

        int length = BinaryPrimitives.ReadInt32BigEndian(header);
        if (length <= 0 || length > MaxSize)
        {
            throw new InvalidDataException($"Некоректна довжина пакета: {length}");
        }

        byte[] body = new byte[length];
        if (!await ReadExactAsync(stream, body, ct).ConfigureAwait(false))
        {
            throw new EndOfStreamException("Пакет обірвано");
        }

        return JsonSerializer.Deserialize<T>(body, Json.Options);
    }

    private static async Task<bool> ReadExactAsync(Stream stream, byte[] buffer, CancellationToken ct)
    {
        int read = 0;
        while (read < buffer.Length)
        {
            int n = await stream.ReadAsync(buffer.AsMemory(read), ct).ConfigureAwait(false);
            if (n == 0)
            {
                if (read == 0)
                {
                    return false;
                }

                throw new EndOfStreamException("Пакет обірвано");
            }

            read += n;
        }

        return true;
    }
}

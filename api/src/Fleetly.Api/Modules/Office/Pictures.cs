using System.Buffers.Binary;
using Fleetly.Api.Platform;

namespace Fleetly.Api.Modules.Office;

/// <summary>What a browser sends is only trusted after a look at its first bytes and its size.</summary>
internal static class Pictures
{
    private const int MaxSignatureBytes = 200 * 1024;
    public const int MaxPhotoBytes = 3 * 1024 * 1024;
    public const int MaxPortraitBytes = 1024 * 1024;

    private static ReadOnlySpan<byte> PngStart => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    public static byte[] ReadSignature(string? base64)
    {
        var bytes = new byte[(base64?.Length ?? 0) * 3 / 4 + 3];
        if (base64 is null || !Convert.TryFromBase64String(base64, bytes, out var length) || length is < 57 or > MaxSignatureBytes)
        {
            throw Refused("SIGNATURE_MISSING", "The signature is missing.");
        }

        bytes = bytes[..length];
        // Width and height are read from the header before anything decodes the image: a tiny file can hide a huge picture.
        if (!bytes.AsSpan().StartsWith(PngStart) || !"IHDR"u8.SequenceEqual(bytes.AsSpan(12, 4))
            || BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(16)) is 0 or > 2000
            || BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(20)) is 0 or > 1000
            || !IsReadable(bytes))
        {
            throw Refused("SIGNATURE_UNREADABLE", "The signature cannot be read.");
        }

        return bytes;
    }

    public static async Task<(byte[] Bytes, string ContentType)> ReadPhotoAsync(IFormFile file, int maximum, CancellationToken ct)
    {
        if (file.Length < 100 || file.Length > maximum)
        {
            throw ApiException.Invalid("PHOTO_TOO_BIG", "This photo is too heavy.", new Dictionary<string, object?> { ["maximumMegabytes"] = maximum / (1024 * 1024) });
        }

        var bytes = new byte[file.Length];
        await using (var stream = file.OpenReadStream())
        {
            await stream.ReadExactlyAsync(bytes, ct);
        }

        // The type announced by the browser is ignored.
        var contentType = bytes.AsSpan().StartsWith(PngStart) ? "image/png"
            : bytes.AsSpan().StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8, 0xFF]) ? "image/jpeg"
            : bytes.AsSpan(0, 4).SequenceEqual("RIFF"u8) && bytes.AsSpan(8, 4).SequenceEqual("WEBP"u8) ? "image/webp"
            : throw Refused("PHOTO_UNREADABLE", "Only JPEG, PNG and WebP photos are accepted.");
        return (bytes, contentType);
    }

    private static bool IsReadable(byte[] bytes)
    {
        try
        {
            _ = QuestPDF.Infrastructure.Image.FromBinaryData(bytes);
            return true;
        }
        catch (QuestPDF.Drawing.Exceptions.DocumentComposeException)
        {
            return false;
        }
    }

    private static ApiException Refused(string code, string message) => ApiException.Invalid(code, message);
}

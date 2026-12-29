namespace ibcraft.API.Endpoints;

public static class AvatarFile
{
    public const int MaxBytes = 5 * 1024 * 1024;

    public static bool TryGetExtension(ReadOnlySpan<byte> header, string contentType, out string extension)
    {
        extension = contentType.ToLowerInvariant() switch
        {
            "image/jpeg" when header.StartsWith((ReadOnlySpan<byte>)[0xff, 0xd8, 0xff]) => ".jpg",
            "image/png" when header.StartsWith((ReadOnlySpan<byte>)[137, 80, 78, 71, 13, 10, 26, 10]) => ".png",
            "image/gif" when header.StartsWith("GIF87a"u8) || header.StartsWith("GIF89a"u8) => ".gif",
            "image/webp" when header.Length >= 12 && header.StartsWith("RIFF"u8) &&
                header[8..12].SequenceEqual("WEBP"u8) => ".webp",
            _ => ""
        };
        return extension.Length != 0;
    }
}

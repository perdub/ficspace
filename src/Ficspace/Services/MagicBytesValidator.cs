using Ficspace.Data.Entities;

namespace Ficspace.Services;

public sealed record DetectedMediaInfo(MediaKind Kind, string ContentType, string Extension);

public static class MagicBytesValidator
{
    public static DetectedMediaInfo? Detect(ReadOnlySpan<byte> header)
    {
        if (header.Length < 4)
            return null;

        // PNG: 89 50 4E 47 0D 0A 1A 0A
        if (header.Length >= 8
            && header[0] == 0x89 && header[1] == 0x50 && header[2] == 0x4E && header[3] == 0x47
            && header[4] == 0x0D && header[5] == 0x0A && header[6] == 0x1A && header[7] == 0x0A)
            return new DetectedMediaInfo(MediaKind.Image, "image/png", ".png");

        // JPEG: FF D8 FF
        if (header[0] == 0xFF && header[1] == 0xD8 && header[2] == 0xFF)
            return new DetectedMediaInfo(MediaKind.Image, "image/jpeg", ".jpg");

        // GIF: GIF87a / GIF89a
        if (header.Length >= 6
            && header[0] == 'G' && header[1] == 'I' && header[2] == 'F' && header[3] == '8'
            && (header[4] == '7' || header[4] == '9') && header[5] == 'a')
            return new DetectedMediaInfo(MediaKind.Image, "image/gif", ".gif");

        // WEBP: RIFF....WEBP
        if (header.Length >= 12
            && header[0] == 'R' && header[1] == 'I' && header[2] == 'F' && header[3] == 'F'
            && header[8] == 'W' && header[9] == 'E' && header[10] == 'B' && header[11] == 'P')
            return new DetectedMediaInfo(MediaKind.Image, "image/webp", ".webp");

        // WAV: RIFF....WAVE
        if (header.Length >= 12
            && header[0] == 'R' && header[1] == 'I' && header[2] == 'F' && header[3] == 'F'
            && header[8] == 'W' && header[9] == 'A' && header[10] == 'V' && header[11] == 'E')
            return new DetectedMediaInfo(MediaKind.Audio, "audio/wav", ".wav");

        // OGG: OggS
        if (header[0] == 'O' && header[1] == 'g' && header[2] == 'g' && header[3] == 'S')
            return new DetectedMediaInfo(MediaKind.Audio, "audio/ogg", ".ogg");

        // MP3: ID3 tag or MPEG frame sync (FF FB / FF F3 / FF F2)
        if ((header[0] == 'I' && header[1] == 'D' && header[2] == '3')
            || (header[0] == 0xFF && (header[1] & 0xE0) == 0xE0))
            return new DetectedMediaInfo(MediaKind.Audio, "audio/mpeg", ".mp3");

        // M4A / MP4 audio: ....ftypM4A or ....ftypisom/mp42
        if (header.Length >= 12
            && header[4] == 'f' && header[5] == 't' && header[6] == 'y' && header[7] == 'p'
            && ((header[8] == 'M' && header[9] == '4' && header[10] == 'A')
                || (header[8] == 'M' && header[9] == '4' && header[10] == 'B')))
            return new DetectedMediaInfo(MediaKind.Audio, "audio/mp4", ".m4a");

        return null;
    }
}

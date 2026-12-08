using System.Buffers.Binary;

namespace PhoneBox.Agent;

internal static class ScrcpyVideo
{
    internal const int MaxPacket = 8 << 20;
    internal const uint H264 = 0x68323634;
    private const string Server = $"CLASSPATH={ScrcpyAudio.RemotePath} app_process / com.genymobile.scrcpy.Server {ScrcpyAudio.Version}";
    internal const string ListCamerasCommand = Server + " list_camera_sizes=true cleanup=false";

    internal static string Command(int scid, PhoneWebcamConfig preset)
    {
        var facing = preset.Facing == "front" ? "front" : "back";
        var size = preset.Width == 640 ? "640x480" : "1280x720";
        var fps = preset.Width == 640 ? "15" : "30";
        return FormattableString.Invariant($"{Server} scid={scid:x8}")
            + $" video=true video_source=camera video_codec=h264 audio=false control=false tunnel_forward=true cleanup=false power_on=false camera_facing={facing} camera_size={size} camera_fps={fps}";
    }

    internal static bool SupportsPreset(string listing, PhoneWebcamConfig preset)
    {
        var facing = preset.Facing == "front" ? "front" : "back";
        var size = preset.Width == 640 ? "640x480" : "1280x720";
        var fps = preset.Width == 640 ? "15" : "30";
        var selected = false;
        foreach (var line in listing.Split('\n').Select(text => text.Trim()))
        {
            if (line.StartsWith("--camera-id=", StringComparison.Ordinal))
            {
                if (selected) return false; // camera_facing chooses the first match
                selected = line.Contains("(" + facing + ",", StringComparison.Ordinal);
                var fpsStart = line.IndexOf("fps=", StringComparison.Ordinal);
                if (selected && fpsStart >= 0
                    && !line[(fpsStart + 4)..].Split(", zoom-range=", StringSplitOptions.None)[0]
                        .Split([' ', ',', '{', '}', '(', ')']).Contains(fps))
                    return false;
            }
            if (!selected) continue;
            if (line.StartsWith("High speed capture", StringComparison.Ordinal)) return false;
            if (line == "- " + size) return true;
        }
        return false;
    }

    internal static async Task<uint> ReadCodec(Stream stream, CancellationToken ct)
    {
        var meta = new byte[68]; // the connection helper already consumed the forward dummy byte
        await stream.ReadExactlyAsync(meta, ct);
        return BinaryPrimitives.ReadUInt32BigEndian(meta.AsSpan(64));
    }

    internal readonly record struct Packet(int Width, int Height, long Pts, bool Config, bool KeyFrame, int Length)
    {
        public bool Session => Width != 0;
    }

    internal static Packet ParseHeader(ReadOnlySpan<byte> header)
    {
        var flags = BinaryPrimitives.ReadUInt64BigEndian(header);
        var tail = BinaryPrimitives.ReadUInt32BigEndian(header[8..]);
        if ((flags & (1UL << 63)) != 0)
        {
            var width = (uint)flags;
            if (width is < 2 or > 1920 || tail is < 2 or > 1920 || ((width | tail) & 1) != 0)
                throw new InvalidDataException("Invalid webcam dimensions.");
            return new((int)width, (int)tail, 0, false, false, 0);
        }
        if (tail is 0 or > MaxPacket) throw new InvalidDataException("Invalid webcam packet length.");
        return new(0, 0, (long)(flags & ((1UL << 61) - 1)), (flags & (1UL << 62)) != 0,
            (flags & (1UL << 61)) != 0, (int)tail);
    }
}

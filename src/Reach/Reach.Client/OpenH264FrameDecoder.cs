using H264Sharp;
using Novolis.Video;

namespace Novolis.Reach.Client;

/// <summary>Decodes H.264 access units with the bundled OpenH264 decoder.</summary>
public sealed class OpenH264FrameDecoder : IReachFrameDecoder
{
    private readonly H264Decoder _decoder = CreateDecoder();
    private readonly int _width;
    private readonly int _height;
    private readonly Queue<RawVideoFrame> _ready = new();
    private RgbImage _image;
    private int _disposed;

    private static H264Decoder CreateDecoder()
    {
        var directory = Path.GetDirectoryName(typeof(OpenH264FrameDecoder).Assembly.Location);
        if (string.IsNullOrEmpty(directory))
            return new H264Decoder();

        var fileName = OperatingSystem.IsWindows()
            ? "openh264-2.4.1-win64.dll"
            : "libopenh264-2.4.1-linux64.7.so";
        var path = Path.Combine(directory, fileName);
        return File.Exists(path) ? new H264Decoder(path) : new H264Decoder();
    }

    /// <summary>Creates a decoder for a fixed frame size.</summary>
    public OpenH264FrameDecoder(int width, int height)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        _width = width;
        _height = height;
        if (_decoder.Initialize() != 0)
            throw new InvalidOperationException("OpenH264 failed to initialize.");

        _image = new RgbImage(ImageFormat.Bgra, width, height);
    }

    /// <inheritdoc />
    public void Submit(EncodedVideoFrame frame)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        ArgumentNullException.ThrowIfNull(frame);
        var accessUnit = ToAnnexB(frame.AccessUnit);
        var produced = _decoder.Decode(
            accessUnit,
            0,
            accessUnit.Length,
            noDelay: true,
            out var state,
            ref _image);
        if (!produced)
        {
            if (state is DecodingState.dsErrorFree or DecodingState.dsFramePending)
                return;

            throw new InvalidOperationException(
                $"OpenH264 could not decode the access unit ({state}).");
        }

        _ready.Enqueue(CopyFrame(_image, frame.Timestamp));
    }

    private RawVideoFrame CopyFrame(RgbImage decoded, long timestamp)
    {
        var width = decoded.Width > 0 ? decoded.Width : _width;
        var height = decoded.Height > 0 ? decoded.Height : _height;
        var stride = decoded.Stride > 0 ? decoded.Stride : width * 4;
        var copy = new byte[checked(stride * height)];
        if (decoded.NativeBytes != IntPtr.Zero)
            System.Runtime.InteropServices.Marshal.Copy(decoded.NativeBytes, copy, 0, copy.Length);
        else if (decoded.ManagedBytes is { Length: > 0 } managed)
            managed.AsSpan(0, Math.Min(managed.Length, copy.Length)).CopyTo(copy);

        // OpenH264's Bgra image is stored as RGBA. The Avalonia surface reads BGRA.
        for (var index = 0; index + 3 < copy.Length; index += 4)
            (copy[index], copy[index + 2]) = (copy[index + 2], copy[index]);

        return new RawVideoFrame(
            width,
            height,
            stride,
            VideoPixelFormat.Bgra32,
            copy,
            timestamp);
    }

    /// <inheritdoc />
    public bool TryTake(out RawVideoFrame? frame)
    {
        if (_ready.Count == 0)
        {
            frame = null;
            return false;
        }

        frame = _ready.Dequeue();
        return true;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
            return;

        _image.Dispose();
        _decoder.Dispose();
    }

    internal static byte[] ToAnnexB(byte[] accessUnit)
    {
        ArgumentNullException.ThrowIfNull(accessUnit);
        if (accessUnit.Length == 0 || HasStartCode(accessUnit))
            return accessUnit;

        return TryConvertLengthPrefixed(accessUnit, out var annexB)
            ? annexB
            : accessUnit;
    }

    private static bool HasStartCode(ReadOnlySpan<byte> accessUnit)
    {
        if (accessUnit.Length >= 4
            && accessUnit[0] == 0
            && accessUnit[1] == 0
            && accessUnit[2] == 0
            && accessUnit[3] == 1)
            return true;

        return accessUnit.Length >= 3
            && accessUnit[0] == 0
            && accessUnit[1] == 0
            && accessUnit[2] == 1;
    }

    private static bool TryConvertLengthPrefixed(ReadOnlySpan<byte> accessUnit, out byte[] annexB)
    {
        if (!TryReadLengthPrefixed(accessUnit, out var nalUnits))
        {
            annexB = [];
            return false;
        }

        annexB = WriteAnnexB(nalUnits);
        return true;
    }

    private static bool TryReadLengthPrefixed(ReadOnlySpan<byte> accessUnit, out List<byte[]> nalUnits)
    {
        nalUnits = [];
        var offset = 0;
        while (offset + 4 <= accessUnit.Length)
        {
            var length = ReadBigEndianLength(accessUnit, offset);
            offset += 4;
            if (length <= 0 || offset + length > accessUnit.Length)
                return false;

            nalUnits.Add(accessUnit.Slice(offset, length).ToArray());
            offset += length;
        }

        return offset == accessUnit.Length && nalUnits.Count > 0;
    }

    private static int ReadBigEndianLength(ReadOnlySpan<byte> accessUnit, int offset) =>
        (accessUnit[offset] << 24)
        | (accessUnit[offset + 1] << 16)
        | (accessUnit[offset + 2] << 8)
        | accessUnit[offset + 3];

    private static byte[] WriteAnnexB(List<byte[]> nalUnits)
    {
        var size = 0;
        foreach (var unit in nalUnits)
            size += unit.Length + 4;

        var annexB = new byte[size];
        var written = 0;
        foreach (var unit in nalUnits)
        {
            annexB[written] = 0;
            annexB[written + 1] = 0;
            annexB[written + 2] = 0;
            annexB[written + 3] = 1;
            unit.CopyTo(annexB, written + 4);
            written += unit.Length + 4;
        }

        return annexB;
    }
}

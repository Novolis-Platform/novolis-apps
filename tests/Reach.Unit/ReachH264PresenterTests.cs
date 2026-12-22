using System.Diagnostics;
using Novolis.Reach.Client;
using Novolis.Reach.Protocol;
using Novolis.Video;

namespace Reach.Unit;

public sealed class ReachH264PresenterTests
{
    [Test]
    public async Task PresentDecodesAnH264AccessUnit()
    {
        var decoded = new TaskCompletionSource<RawVideoFrame>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        using var presenter = new H264ReachVideoPresenter(
            static (_, _) => new ImmediateDecoder());
        presenter.FrameDecoded += frame => decoded.TrySetResult(frame);

        presenter.Present(Frame(codec: "H264", key: true));

        var picture = await decoded.Task.WaitAsync(TimeSpan.FromSeconds(2));
        await Assert.That(picture.Width).IsEqualTo(2);
        await Assert.That(picture.Format).IsEqualTo(VideoPixelFormat.Bgra32);
    }

    [Test]
    public async Task PresentIgnoresOtherCodecs()
    {
        var decoder = new ImmediateDecoder();
        using var presenter = new H264ReachVideoPresenter((_, _) => decoder);

        presenter.Present(Frame(codec: "VP8", key: true));
        await Task.Delay(100);

        await Assert.That(decoder.Submitted).IsEqualTo(0);
    }

    [Test]
    public async Task DecoderFailureRequestsAKeyFrame()
    {
        var requested = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        using var presenter = new H264ReachVideoPresenter(
            static (_, _) => new FailingDecoder());
        presenter.KeyFrameRequested += () => requested.TrySetResult();

        presenter.Present(Frame(codec: "H264", key: false));

        await requested.Task.WaitAsync(TimeSpan.FromSeconds(2));
    }

    [Test]
    public async Task LengthPrefixedAccessUnitsBecomeAnnexB()
    {
        var annexB = OpenH264FrameDecoder.ToAnnexB([0, 0, 0, 1, 0x65]);
        await Assert.That(annexB).IsEquivalentTo(new byte[] { 0, 0, 0, 1, 0x65 });
    }

    [Test]
    public async Task OpenH264DecodesAGeneratedKeyframe()
    {
        var sample = await EncodeColorFrameAsync();
        Skip.Unless(sample is not null, "ffmpeg is not available.");
        using var presenter = new H264ReachVideoPresenter(
            static (width, height) => new OpenH264FrameDecoder(width, height));
        var decoded = new TaskCompletionSource<RawVideoFrame>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        presenter.FrameDecoded += frame => decoded.TrySetResult(frame);

        presenter.Present(new ReachVideoFrame(
            1,
            16,
            16,
            0,
            "H264",
            true,
            sample!));
        presenter.Present(new ReachVideoFrame(
            2,
            16,
            16,
            1,
            "H264",
            false,
            sample!));

        var picture = await decoded.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await Assert.That(picture.Width).IsEqualTo(16);
        await Assert.That(picture.Height).IsEqualTo(16);
        await Assert.That((int)picture.Pixels[2]).IsGreaterThan(200);
        await Assert.That((int)picture.Pixels[0]).IsLessThan(40);
        await Assert.That((int)picture.Pixels[3]).IsEqualTo(255);
    }

    private static ReachVideoFrame Frame(string codec, bool key) =>
        new(1, 2, 2, 0, codec, key, [0, 0, 0, 1]);

    private static async Task<byte[]?> EncodeColorFrameAsync()
    {
        var path = Path.Combine(Path.GetTempPath(), $"reach-h264-{Guid.NewGuid():N}.h264");
        try
        {
            using var process = Process.Start(new ProcessStartInfo
            {
                FileName = "ffmpeg",
                Arguments =
                    $"-hide_banner -loglevel error -y -f lavfi -i color=c=red:s=16x16:r=10:d=0.1 " +
                    $"-c:v libx264 -pix_fmt yuv420p -bf 0 -g 1 -tune zerolatency -f h264 \"{path}\"",
                UseShellExecute = false,
                CreateNoWindow = true,
            });
            if (process is null || !process.WaitForExit(5000) || process.ExitCode != 0 || !File.Exists(path))
                return null;

            var bytes = await File.ReadAllBytesAsync(path);
            return bytes.Length == 0 ? null : bytes;
        }
        catch (Exception exception) when (exception is System.ComponentModel.Win32Exception or IOException)
        {
            return null;
        }
        finally
        {
            if (File.Exists(path))
                File.Delete(path);
        }
    }

    private sealed class ImmediateDecoder : IReachFrameDecoder
    {
        private RawVideoFrame? _pending;

        public int Submitted { get; private set; }

        public void Submit(EncodedVideoFrame frame)
        {
            Submitted++;
            _pending = new RawVideoFrame(
                2,
                2,
                8,
                VideoPixelFormat.Bgra32,
                new byte[16],
                frame.Timestamp);
        }

        public bool TryTake(out RawVideoFrame? frame)
        {
            frame = _pending;
            _pending = null;
            return frame is not null;
        }

        public void Dispose()
        {
        }
    }

    private sealed class FailingDecoder : IReachFrameDecoder
    {
        public void Submit(EncodedVideoFrame frame) =>
            throw new InvalidOperationException("decoder rejected the access unit.");

        public bool TryTake(out RawVideoFrame? frame)
        {
            frame = null;
            return false;
        }

        public void Dispose()
        {
        }
    }
}

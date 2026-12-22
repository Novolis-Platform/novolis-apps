using Novolis.Video;

namespace Novolis.Reach.Client;

/// <summary>Submits encoded access units and yields decoded frames as they become ready.</summary>
public interface IReachFrameDecoder : IDisposable
{
    /// <summary>Submits one access unit. The matching picture may arrive on a later take.</summary>
    void Submit(EncodedVideoFrame frame);

    /// <summary>Takes the next decoded picture when the decoder has one.</summary>
    bool TryTake(out RawVideoFrame? frame);
}

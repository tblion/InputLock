using LockScreen.Core;

namespace LockScreen.Core.Tests.Fakes;

/// <summary>Fake caméra : disponibilité paramétrable, capture fixe.</summary>
public sealed class FakeCamera : ICamera
{
    public bool Available { get; set; } = true;
    public int CaptureCount { get; private set; }
    public byte[] Payload { get; set; } = [1, 2, 3];

    public Task<bool> IsAvailableAsync(CancellationToken ct) => Task.FromResult(Available);

    public Task<byte[]?> CaptureJpegAsync(CancellationToken ct)
    {
        CaptureCount++;
        return Task.FromResult<byte[]?>(Available ? Payload : null);
    }
}
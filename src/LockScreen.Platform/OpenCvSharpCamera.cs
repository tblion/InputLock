using LockScreen.Core;
using OpenCvSharp;

namespace LockScreen.Platform;

/// <summary>
/// Caméra via OpenCvSharp (portage du prototype phase 1 : frames de chauffe, échec propre).
/// L'index -1 (réglage par défaut) résout vers la caméra 0.
/// </summary>
public sealed class OpenCvSharpCamera : ICamera
{
    private const int WarmupFramesCheck = 3;
    private const int WarmupFramesCapture = 5; // la première frame est souvent sombre

    private readonly int _deviceIndex;

    public OpenCvSharpCamera(int cameraIndex) => _deviceIndex = cameraIndex < 0 ? 0 : cameraIndex;

    public Task<bool> IsAvailableAsync(CancellationToken ct) => Task.Run(() =>
    {
        try
        {
            using VideoCapture capture = new(_deviceIndex);
            using Mat frame = new();
            for (var i = 0; i < WarmupFramesCheck; i++)
            {
                ct.ThrowIfCancellationRequested();
                if (!capture.Read(frame))
                {
                    return false;
                }
            }

            return true;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return false;
        }
    }, ct);

    public Task<byte[]?> CaptureJpegAsync(CancellationToken ct) => Task.Run(() =>
    {
        try
        {
            using VideoCapture capture = new(_deviceIndex);
            using Mat frame = new();
            for (var i = 0; i < WarmupFramesCapture; i++)
            {
                ct.ThrowIfCancellationRequested();
                if (!capture.Read(frame))
                {
                    return null;
                }
            }

            // Cv2.ImWrite n'accepte qu'un chemin fichier (overloads sondés) : fichier temporaire .jpg
            string temp = Path.Combine(Path.GetTempPath(), $"lockscreen-{Guid.NewGuid():N}.jpg");
            try
            {
                return Cv2.ImWrite(temp, frame) ? File.ReadAllBytes(temp) : null;
            }
            finally
            {
                File.Delete(temp);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return null;
        }
    }, ct);
}
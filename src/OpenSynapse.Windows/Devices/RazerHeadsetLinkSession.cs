using OpenSynapse.Windows.Protocols;

namespace OpenSynapse.Windows.Devices;

/// <summary>
/// Keeps one headset control channel open for the audio switch poll. Opening a
/// HID handle for every sample costs a kernel object and widens the window where
/// another application can take the collection, so the watch loop reuses this
/// session until the device disappears or a read fails.
/// </summary>
public sealed class RazerHeadsetLinkSession : IAsyncDisposable
{
    // The connected headset answers in milliseconds; the receiver stops answering
    // entirely while the headset is off. The shorter timeout keeps off samples fast
    // without mistaking a live link for a timeout.
    private static readonly TimeSpan LinkResponseTimeout = TimeSpan.FromMilliseconds(500);

    private readonly Func<CancellationToken, Task<bool?>> _read;
    private readonly IAsyncDisposable? _owner;

    private RazerHeadsetLinkSession(
        Func<CancellationToken, Task<bool?>> read,
        IAsyncDisposable? owner)
    {
        _read = read;
        _owner = owner;
    }

    public Task<bool?> ReadAsync(CancellationToken cancellationToken = default) =>
        _read(cancellationToken);

    /// <summary>
    /// Opens a session for the connection, or returns null when the transport has
    /// no disposable endpoint and the caller should keep the per-read path.
    /// </summary>
    public static RazerHeadsetLinkSession? Create(
        RazerHeadsetAudioConnection connection,
        Action<string>? diagnostic = null)
    {
        if (!RazerHeadsetLinkState.IsSupported(connection))
        {
            return null;
        }

        diagnostic ??= static _ => { };
        switch (connection.Transport)
        {
            case RazerHeadsetAudioTransport.Protocol25Feature65
                when RazerCarolAudioProtocol.IsSupported(connection.ProductId):
                // RazerHeadsetAudioService is not disposable; keep the per-read
                // path so the service lifetime stays with the caller.
                return null;
            case RazerHeadsetAudioTransport.NxpSerial:
                var nxp = new RazerNxpHeadsetService(connection.DevicePath, diagnostic);
                return new(ct => nxp.TryReadLinkStatusAsync(ct), nxp);
            case RazerHeadsetAudioTransport.AvneraFeature65:
                var avnera = new RazerAvneraHeadsetService(
                    connection.DevicePath, diagnostic, connection.FeatureReportByteLength,
                    connection.ProductId);
                return new(ct => avnera.TryReadLinkStatusAsync(ct), avnera);
            case RazerHeadsetAudioTransport.Valkyrie64:
            case RazerHeadsetAudioTransport.Billie64:
                var valkyrie = new RazerValkyrieHeadsetService(
                    connection.ProductId, connection.DevicePath, diagnostic,
                    LinkResponseTimeout);
                return new(ct => valkyrie.TryReadWirelessConnectionAsync(ct), valkyrie);
            default:
                var mxic = new RazerMxicHeadsetService(
                    connection.ProductId, connection.DevicePath, diagnostic);
                return new(ct => mxic.TryReadWirelessConnectionAsync(ct), mxic);
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_owner is not null)
        {
            await _owner.DisposeAsync().ConfigureAwait(false);
        }
    }
}

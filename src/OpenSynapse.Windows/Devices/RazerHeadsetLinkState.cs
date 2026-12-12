using OpenSynapse.Windows.Protocols;

namespace OpenSynapse.Windows.Devices;

/// <summary>
/// Reads the 2.4 GHz radio-link state for a headset identity whose USB receiver
/// stays enumerated while the headset is powered off. <c>true</c> means the
/// headset is connected, <c>false</c> means the radio link is down and
/// <c>null</c> means no interface answered.
///
/// This is the single transport dispatch shared by the device watch loop and the
/// standalone audio probe; the identity decides whether the query is meaningful
/// through <see cref="RazerHeadsetAudioConnection.SupportsWirelessPowerSignal"/>.
/// </summary>
public static class RazerHeadsetLinkState
{
    // The connected headset answers in milliseconds; the receiver stops answering
    // entirely while the headset is off. The shorter timeout keeps off samples fast
    // without mistaking a live link for a timeout.
    private static readonly TimeSpan LinkResponseTimeout = TimeSpan.FromMilliseconds(500);

    public static bool IsSupported(RazerHeadsetAudioConnection connection) =>
        connection.HasControlInterface && connection.SupportsWirelessPowerSignal;

    public static Task<bool?> TryReadAsync(
        RazerHeadsetAudioConnection connection,
        Action<string>? diagnostic = null,
        CancellationToken cancellationToken = default)
    {
        if (!IsSupported(connection))
        {
            return Task.FromResult<bool?>(null);
        }

        return Task.Run(() => ReadCoreAsync(connection, diagnostic, cancellationToken), cancellationToken);
    }

    private static async Task<bool?> ReadCoreAsync(
        RazerHeadsetAudioConnection connection,
        Action<string>? diagnostic,
        CancellationToken cancellationToken)
    {
        // Settings the services use must never be null.
        diagnostic ??= static _ => { };
        try
        {
            switch (connection.Transport)
            {
                case RazerHeadsetAudioTransport.Protocol25Feature65
                    when RazerCarolAudioProtocol.IsSupported(connection.ProductId):
                    return await OpenCarolService(connection, diagnostic)
                        .TryReadCarolLinkStatusAsync(cancellationToken).ConfigureAwait(false);
                case RazerHeadsetAudioTransport.NxpSerial:
                    await using (var nxp = new RazerNxpHeadsetService(connection.DevicePath, diagnostic))
                    {
                        return await nxp.TryReadLinkStatusAsync(cancellationToken).ConfigureAwait(false);
                    }
                case RazerHeadsetAudioTransport.AvneraFeature65:
                    await using (var avnera = new RazerAvneraHeadsetService(
                        connection.DevicePath, diagnostic, connection.FeatureReportByteLength,
                        connection.ProductId))
                    {
                        return await avnera.TryReadLinkStatusAsync(cancellationToken)
                            .ConfigureAwait(false);
                    }
                case RazerHeadsetAudioTransport.Valkyrie64:
                case RazerHeadsetAudioTransport.Billie64:
                    await using (var valkyrie = new RazerValkyrieHeadsetService(
                        connection.ProductId, connection.DevicePath, diagnostic,
                        LinkResponseTimeout))
                    {
                        return await valkyrie.TryReadWirelessConnectionAsync(cancellationToken)
                            .ConfigureAwait(false);
                    }
                default:
                    await using (var mxic = new RazerMxicHeadsetService(
                        connection.ProductId, connection.DevicePath, diagnostic))
                    {
                        return await mxic.TryReadWirelessConnectionAsync(cancellationToken)
                            .ConfigureAwait(false);
                    }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException or
            UnauthorizedAccessException or TimeoutException or System.ComponentModel.Win32Exception)
        {
            diagnostic($"link state read failed: {exception.Message}");
            return null;
        }
    }

    private static RazerHeadsetAudioService OpenCarolService(
        RazerHeadsetAudioConnection connection,
        Action<string> diagnostic) =>
        new(new RazerFeatureTransport(), connection.DevicePath, TimeSpan.FromMilliseconds(20),
            diagnostic, connection.Transport, connection.ProductId);
}

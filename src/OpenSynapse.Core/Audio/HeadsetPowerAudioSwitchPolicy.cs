namespace OpenSynapse.Core.Audio;

public enum HeadsetPowerAudioSwitchAction
{
    None,
    SwitchToHeadset,
    SwitchToSpeaker,
}

/// <summary>
/// Confirms a wireless headset's power transition from the radio-link sample.
///
/// The sample is tri-state: <c>true</c> means the headset answered as connected,
/// <c>false</c> means the radio link is down, and <c>null</c> means the receiver
/// did not answer. Some 2.4 GHz receivers stop answering the link query entirely
/// while the headset is off, so a sustained <c>null</c> must confirm "off" as
/// well. Two consecutive off samples keep a busy HID channel or a transient
/// timeout from switching audio away from a working headset, while a single
/// connected sample switches immediately.
/// </summary>
public sealed class HeadsetPowerAudioSwitchPolicy
{
    /// <summary>Consecutive off samples required before the headset counts as off.</summary>
    public const int OffConfirmations = 2;

    private int _offStreak;
    private bool? _confirmedPower;

    /// <summary>The last confirmed power state, or null before the first transition.</summary>
    public bool? ConfirmedPower => _confirmedPower;

    public HeadsetPowerAudioSwitchAction Observe(bool? linkState)
    {
        if (linkState == true)
        {
            _offStreak = 0;
            if (_confirmedPower == true)
            {
                return HeadsetPowerAudioSwitchAction.None;
            }

            _confirmedPower = true;
            return HeadsetPowerAudioSwitchAction.SwitchToHeadset;
        }

        // false and null both mean "not connected": the receiver either reports a
        // down link or stops answering once the headset is powered off.
        _offStreak++;
        if (_offStreak < OffConfirmations || _confirmedPower == false)
        {
            return HeadsetPowerAudioSwitchAction.None;
        }

        _confirmedPower = false;
        return HeadsetPowerAudioSwitchAction.SwitchToSpeaker;
    }

    public void Reset()
    {
        _offStreak = 0;
        _confirmedPower = null;
    }
}

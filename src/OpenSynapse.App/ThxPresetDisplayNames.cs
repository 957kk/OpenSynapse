using OpenSynapse.Core.Audio;

namespace OpenSynapse.App;

internal static class ThxPresetDisplayNames
{
    public static string Get(ThxAudioPreset preset)
    {
        // A separate vendor/user label takes precedence over our names for native IDs.
        if (!string.IsNullOrWhiteSpace(preset.Name) &&
            !string.Equals(preset.Name, preset.Id, StringComparison.OrdinalIgnoreCase))
            return preset.Name;

        var key = preset.Id switch
        {
            "game" => "ThxPresetGame",
            "movie" => "ThxPresetMovie",
            "music" => "ThxPresetMusic",
            "voice" => "ThxPresetVoice",
            "custom" or "Custom" => "ThxPresetCustom",
            "default" => "ThxPresetDefault",
            "flat" => "ThxPresetFlat",
            "podcast" => "ThxPresetPodcast",
            "Acoustic" => "ThxPresetAcoustic",
            "Cinema Mode" => "ThxPresetCinemaMode",
            "Classical" => "ThxPresetClassical",
            "EDM" => "ThxPresetEdm",
            "Flat / Live" => "ThxPresetFlatLive",
            "Game Grand" => "ThxPresetGameGrand",
            "Game Hyperlocator Mode" => "ThxPresetGameHyperlocator",
            "Game Mode" => "ThxPresetGameMode",
            "Hip Hop" => "ThxPresetHipHop",
            "Jazz" => "ThxPresetJazz",
            "Music Mode" => "ThxPresetMusicMode",
            "Pop" => "ThxPresetPop",
            "R&B" => "ThxPresetRhythmBlues",
            "Rock" => "ThxPresetRock",
            "Voice Mode" => "ThxPresetVoiceMode",
            _ => null,
        };
        if (key is not null) return AppStrings.Text(key);

        // Game preset ids carry no display name in the installed THX metadata, so
        // the readable name is composed from the id and finished with the format.
        if (!ThxPresetNameComposer.TryCompose(preset.Id, out var name, out var format))
            return preset.DisplayName;

        return format switch
        {
            ThxPresetFormat.Immersive => AppStrings.FormatText("ThxPresetImmersiveFormat", name),
            ThxPresetFormat.Competitive => AppStrings.FormatText("ThxPresetCompetitiveFormat", name),
            ThxPresetFormat.Esports => AppStrings.FormatText("ThxPresetEsportsFormat", name),
            _ => name,
        };
    }
}

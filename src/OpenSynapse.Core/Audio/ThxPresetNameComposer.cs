namespace OpenSynapse.Core.Audio;

public enum ThxPresetFormat
{
    None,
    Immersive,
    Competitive,
    Esports,
}

/// <summary>
/// Turns the THX native preset id into a readable game name. The installed
/// preset files only carry <c>presetName</c> (for example
/// <c>Cyberpunk2077_imm</c>), so the name is composed from the id: a curated
/// table for titles the splitter cannot recover, then a CamelCase/digit
/// splitter for everything else. Short or custom ids are left to the caller.
/// </summary>
public static class ThxPresetNameComposer
{
    private static readonly Dictionary<string, string> GameNames = new(StringComparer.Ordinal)
    {
        ["AnomalyPresident"] = "Anomaly President",
        ["ArmoredCoreVI_FOR"] = "Armored Core VI: Fires of Rubicon",
        ["AssassinsCreedShadows"] = "Assassin's Creed Shadows",
        ["AssassinsCreedValhalla"] = "Assassin's Creed Valhalla",
        ["AvatarFrontiersofPandora"] = "Avatar: Frontiers of Pandora",
        ["BaldurGate3"] = "Baldur's Gate 3",
        ["BigWalk"] = "Big Walk",
        ["CallofDuty"] = "Call of Duty",
        ["CallofDuty_ModernWarfare4"] = "Call of Duty: Modern Warfare 4",
        ["CallofDutyBlackOpsColdWar"] = "Call of Duty: Black Ops Cold War",
        ["CallofDutyWarzone"] = "Call of Duty: Warzone",
        ["COD_BlackOps6"] = "Call of Duty: Black Ops 6",
        ["CSGO"] = "CS:GO",
        ["CSGO2"] = "Counter-Strike 2",
        ["DarwinsParadox"] = "Darwin's Paradox",
        ["DeadasDisco"] = "Dead as Disco",
        ["DeadbyDaylight"] = "Dead by Daylight",
        ["DeathStrandingDirectorsCut"] = "Death Stranding: Director's Cut",
        ["DeepRockGalacticRogueCore"] = "Deep Rock Galactic: Rogue Core",
        ["DragonQuestIandII_Remake"] = "Dragon Quest I & II HD-2D Remake",
        ["EndOfAbyss"] = "End of Abyss",
        ["EscapefromTarkov"] = "Escape from Tarkov",
        ["F12024"] = "F1 2024",
        ["F12025"] = "F1 2025",
        ["GearsofWarReloaded"] = "Gears of War: Reloaded",
        ["GodofWar"] = "God of War",
        ["GuildWars2"] = "Guild Wars 2",
        ["HalfLifeAlyx"] = "Half-Life: Alyx",
        ["Hellblade2"] = "Senua's Saga: Hellblade II",
        ["HellDivers2"] = "Helldivers 2",
        ["HellLetLooseVietnam"] = "Hell Let Loose: Vietnam",
        ["HITMAN3_WOA"] = "HITMAN World of Assassination",
        ["HitmanIII"] = "HITMAN 3",
        ["inZOI"] = "inZOI",
        ["iRacing"] = "iRacing",
        ["IronNestHeavyTurretSimulator"] = "Iron Nest: Heavy Turret Simulator",
        ["LeagueofLegends"] = "League of Legends",
        ["LegacyofKain_DefianceRemastered"] = "Legacy of Kain: Defiance Remastered",
        ["LikeaDragonPirateYakuzainHawaii"] = "Like a Dragon: Pirate Yakuza in Hawaii",
        ["MARVELTokonFightingSouls"] = "MARVEL Tōkon: Fighting Souls",
        ["MarvelSpiderman2"] = "Marvel's Spider-Man 2",
        ["MindsEye"] = "MindsEye",
        ["MortalShell2"] = "Mortal Shell 2",
        ["MousePIforHire"] = "Mouse: P.I. for Hire",
        ["NoMoreRoomInHell2"] = "No More Room in Hell 2",
        ["PathofExile"] = "Path of Exile",
        ["PathofExile2"] = "Path of Exile 2",
        ["RainbowSiegeSix"] = "Rainbow Six Siege",
        ["rFactor2"] = "rFactor 2",
        ["SidMeierCivilization7"] = "Sid Meier's Civilization VII",
        ["Slaythespire2"] = "Slay the Spire 2",
        ["STALKER2CostOfHope"] = "S.T.A.L.K.E.R. 2: Cost of Hope",
        ["Stalker2_HOC"] = "S.T.A.L.K.E.R. 2: Heart of Chornobyl",
        ["STARWARSZeroCompany"] = "STAR WARS Zero Company",
        ["StarwarsOutlaws"] = "Star Wars Outlaws",
        ["Swordofthesea"] = "Sword of the Sea",
        ["TalesoftheShire"] = "Tales of the Shire",
        ["TheComa2BCatacomb"] = "The Coma 2B: Catacomb",
        ["TheLastofUsPartII"] = "The Last of Us Part II",
        ["TomClancysDivision2"] = "Tom Clancy's The Division 2",
        ["UmamasumePrettyDerby"] = "Uma Musume Pretty Derby",
        ["Warhammer40KDarktide"] = "Warhammer 40,000: Darktide",
        ["Warhammer40KRogueTrader"] = "Warhammer 40,000: Rogue Trader",
        ["Warhammer40KSpaceMarine2"] = "Warhammer 40,000: Space Marine 2",
        ["WorldofTanksAsia"] = "World of Tanks Asia",
        ["WorldofWarcraft"] = "World of Warcraft",
        ["WorldofWarcraft_Midnight"] = "World of Warcraft: Midnight",
        ["WorldofWarcraftClassic"] = "World of Warcraft Classic",
        ["WorldofWarships"] = "World of Warships",
        ["XDefiant"] = "XDefiant",
        ["Yakuza0DirectorsCut"] = "Yakuza 0 Director's Cut",
        ["YakuzaLikeaDragon"] = "Yakuza: Like a Dragon",
        // Titles whose official form uses a colon, a lowercase particle or a
        // spelling the splitter cannot recover from the id alone.
        ["ArknightsEndfield"] = "Arknights: Endfield",
        ["BlackMythWukong"] = "Black Myth: Wukong",
        ["BladesOfFire"] = "Blades of Fire",
        ["ClairObscurExpedition33"] = "Clair Obscur: Expedition 33",
        ["CronosTheNewDawn"] = "Cronos: The New Dawn",
        ["DemonSlayerChronicles2"] = "Demon Slayer: The Hinokami Chronicles 2",
        ["DoomTheDarkAges"] = "DOOM: The Dark Ages",
        ["DuneAwakening"] = "Dune: Awakening",
        ["DynastyWarriorsOrigins"] = "Dynasty Warriors: Origins",
        ["EchoesOfAincrad"] = "Echoes of Aincrad",
        ["EchoesOfTheEnd"] = "Echoes of the End",
        ["EscapeFromDuckov"] = "Escape from Duckov",
        ["FatalFrameII_CrimsonButterflyRemake"] = "Fatal Frame II: Crimson Butterfly Remake",
        ["HollowKnightSilksong"] = "Hollow Knight: Silksong",
        ["HuntShowdown"] = "Hunt: Showdown",
        ["KingdomComeDeliverance2"] = "Kingdom Come: Deliverance II",
        ["MechWarrior5Mercenaries"] = "MechWarrior 5: Mercenaries",
        ["MetalGearSolidSnakeEater"] = "Metal Gear Solid Δ: Snake Eater",
        ["MinatheHollower"] = "Mina the Hollower",
        ["MonsterHunter3_TwistedReflection"] = "Monster Hunter 3: Twisted Reflection",
        ["MotoGP21"] = "MotoGP 21",
        ["NarakaBladepoint"] = "Naraka: Bladepoint",
        ["OuterWorlds"] = "The Outer Worlds",
        ["Phasmaphobia"] = "Phasmophobia",
        ["ReadyOrNot"] = "Ready or Not",
        ["SnowRunner"] = "SnowRunner",
        ["SniperEliteResistance"] = "Sniper Elite: Resistance",
        ["StarshipTroopers_UltimateBugWar"] = "Starship Troopers: Ultimate Bug War",
        ["StellaBlade"] = "Stellar Blade",
        ["TheElderScrollsIVOblivionRemastered"] = "The Elder Scrolls IV: Oblivion Remastered",
        ["TheFirstBerserkerKhazan"] = "The First Berserker: Khazan",
        ["TheOuterWorld2"] = "The Outer Worlds 2",
        ["TotalWarWarhammer3"] = "Total War: Warhammer III",
        ["WuchangFallenFeathers"] = "Wuchang: Fallen Feathers",
    };

    /// <summary>
    /// True when the id looks like an official game preset and a readable name
    /// was composed. Custom or short ids stay with the caller so a user label is
    /// never rewritten.
    /// </summary>
    public static bool TryCompose(string id, out string name, out ThxPresetFormat format)
    {        name = id;
        format = ThxPresetFormat.None;
        var (stem, suffix) = Split(id);
        if (suffix == ThxPresetFormat.None)
        {
            return false;
        }

        if (GameNames.TryGetValue(stem, out var curated))
        {
            name = curated;
            format = suffix;
            return true;
        }

        if (stem.Length < 3)
        {
            return false;
        }

        var humanized = Humanize(stem);
        if (humanized.Length == 0)
        {
            return false;
        }

        name = humanized;
        format = suffix;
        return true;
    }

    /// <summary>
    /// Case-insensitive fuzzy match: the query only has to appear as a
    /// continuous substring of the readable name, the name without spaces or
    /// punctuation, the raw id, or a Chinese run in the label. A space or an
    /// empty query shows every preset.
    /// </summary>
    public static bool Matches(string id, string displayName, string query)
    {
        var trimmed = query?.Trim() ?? string.Empty;
        if (trimmed.Length == 0)
        {
            return true;
        }

        if (displayName.Contains(trimmed, StringComparison.OrdinalIgnoreCase) ||
            id.Contains(trimmed, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        var compactQuery = Compact(trimmed);
        if (compactQuery.Length == 0)
        {
            return true;
        }

        var baseName = TryCompose(id, out var composed, out _) ? composed : id;
        return Compact(displayName).Contains(compactQuery, StringComparison.Ordinal) ||
            Compact(baseName).Contains(compactQuery, StringComparison.Ordinal) ||
            Compact(id).Contains(compactQuery, StringComparison.Ordinal);
    }

    private static string Compact(string value)
    {
        var builder = new System.Text.StringBuilder(value.Length);
        foreach (var character in value)
        {
            if (char.IsLetterOrDigit(character))
            {
                builder.Append(char.ToLowerInvariant(character));
            }
        }
        return builder.ToString();
    }

    private static (string Stem, ThxPresetFormat Format) Split(string id)
    {
        if (id.EndsWith("_cmm", StringComparison.Ordinal))
        {
            return (id[..^4], ThxPresetFormat.Competitive);
        }
        if (id.EndsWith("_imm", StringComparison.Ordinal))
        {
            return (id[..^4], ThxPresetFormat.Immersive);
        }
        if (id.EndsWith("_esp", StringComparison.Ordinal))
        {
            return (id[..^4], ThxPresetFormat.Esports);
        }
        return (id, ThxPresetFormat.None);
    }

    private static string Humanize(string stem)
    {
        var builder = new System.Text.StringBuilder(stem.Length + 8);
        for (var index = 0; index < stem.Length; index++)
        {
            var current = stem[index];
            if (current == '_')
            {
                if (builder.Length > 0 && builder[^1] != ' ')
                {
                    builder.Append(' ');
                }
                continue;
            }

            if (index > 0 && stem[index - 1] != '_')
            {
                var previous = stem[index - 1];
                var boundary =
                    char.IsUpper(current) && char.IsLower(previous) ||
                    char.IsUpper(current) && char.IsUpper(previous) &&
                        index + 1 < stem.Length && char.IsLower(stem[index + 1]) ||
                    char.IsDigit(current) && char.IsLetter(previous) ||
                    char.IsLetter(current) && char.IsDigit(previous);
                if (boundary)
                {
                    builder.Append(' ');
                }
            }

            builder.Append(current);
        }

        return builder.ToString();
    }
}

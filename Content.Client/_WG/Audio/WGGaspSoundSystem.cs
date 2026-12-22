using System;
using Content.Shared._WG.CCVar;
using Robust.Shared.Audio.Components;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Random;

namespace Content.Client._WG.Audio;

/// <summary>Swaps or silences the realistic gasps on this client, as its player's audio options ask.</summary>
public sealed partial class WGGaspSoundSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IRobustRandom _random = default!;

    /// <summary>Where the realistic gasps are; each file name says whose it is.</summary>
    public const string RealisticFolder = "/Audio/_WG/Wolfmed/Gasp/";

    private const string FemalePrefix = RealisticFolder + "gasp_female";

    private static readonly string[] ClassicMale =
    [
        "/Audio/Effects/Gasp/gasp_male1.ogg",
        "/Audio/Effects/Gasp/gasp_male2.ogg",
    ];

    private static readonly string[] ClassicFemale =
    [
        "/Audio/Effects/Gasp/gasp_female1.ogg",
        "/Audio/Effects/Gasp/gasp_female2.ogg",
        "/Audio/Effects/Gasp/gasp_female3.ogg",
    ];

    private WGGaspSound _sound;

    public override void Initialize()
    {
        base.Initialize();
        Subs.CVar(_cfg, GaspCVars.Sound, value => _sound = (WGGaspSound) value, true);
    }

    /// <summary>Points a gasp that is about to start at the sound the player chose. False if it should stay silent.</summary>
    public bool Choose(AudioComponent audio)
    {
        var file = audio.FileName;
        if (_sound == WGGaspSound.Realistic || !file.StartsWith(RealisticFolder, StringComparison.Ordinal))
            return true;

        if (_sound == WGGaspSound.None)
            return false;

        var female = file.StartsWith(FemalePrefix, StringComparison.Ordinal);
#pragma warning disable RA0002 // The engine offers no way to change what a networked sound plays.
        audio.FileName = _random.Pick(female ? ClassicFemale : ClassicMale);
#pragma warning restore RA0002
        return true;
    }
}

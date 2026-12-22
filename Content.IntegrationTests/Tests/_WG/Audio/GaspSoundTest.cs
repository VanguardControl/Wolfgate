#nullable enable
using Content.Client._WG.Audio;
using Content.Shared._WG.CCVar;
using Robust.Shared.Audio.Components;
using Robust.Shared.ContentPack;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._WG.Audio;

/// <summary>The gasp option swaps a realistic gasp for a classic one of the same sex, silences it, and touches no other sound.</summary>
[TestFixture]
[TestOf(typeof(WGGaspSoundSystem))]
public sealed class GaspSoundTest
{
    [Test]
    public async Task GaspsFollowTheOption()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;

        await client.WaitAssertion(() =>
        {
            var gasps = client.System<WGGaspSoundSystem>();
            var files = client.ResolveDependency<IResourceManager>();
            const string other = "/Audio/Effects/sizzle.ogg";

            (bool Heard, string File) Hear(string file)
            {
#pragma warning disable RA0002 // A sound that is never played, to see what the option makes of it.
                var audio = new AudioComponent { FileName = file };
#pragma warning restore RA0002
                return (gasps.Choose(audio), audio.FileName);
            }

            try
            {
                foreach (var sex in new[] { "male", "female" })
                {
                    var realistic = $"{WGGaspSoundSystem.RealisticFolder}gasp_{sex}1.ogg";
                    client.CfgMan.SetCVar(GaspCVars.Sound, (int) WGGaspSound.Realistic);
                    Assert.That(Hear(realistic), Is.EqualTo((true, realistic)));

                    client.CfgMan.SetCVar(GaspCVars.Sound, (int) WGGaspSound.None);
                    Assert.That(Hear(realistic).Heard, Is.False, "A silenced gasp was heard.");
                    Assert.That(Hear(other), Is.EqualTo((true, other)));

                    client.CfgMan.SetCVar(GaspCVars.Sound, (int) WGGaspSound.Classic);
                    var (heard, file) = Hear(realistic);
                    Assert.That(heard, Is.True);
                    Assert.That(file, Does.StartWith($"/Audio/Effects/Gasp/gasp_{sex}"));
                    Assert.That(files.ContentFileExists(new ResPath(file)), Is.True, $"{file} doesn't exist.");
                    Assert.That(Hear(other), Is.EqualTo((true, other)));
                }
            }
            finally
            {
                client.CfgMan.SetCVar(GaspCVars.Sound, GaspCVars.Sound.DefaultValue);
            }
        });

        await pair.CleanReturnAsync();
    }
}

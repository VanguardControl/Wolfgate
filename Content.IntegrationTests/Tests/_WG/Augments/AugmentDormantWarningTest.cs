using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using Content.Client._WG.Augments.UI;
using Content.Client._WG.Traits.UI;
using Content.Shared._WG.Augments;
using Content.Shared.Preferences;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Localization;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Augments;

/// <summary>
/// The character creator warns whoever picks augments and a trait that leaves them dormant, whichever came second. It refuses
/// neither.
/// </summary>
[TestFixture]
[TestOf(typeof(WGAugmentRules))]
public sealed class AugmentDormantWarningTest
{
    private const string Cause = "WGStillMind";
    private const string Arms = "PrybarProsthetics";
    private const string Jack = "WGNeuralJack";

    [Test]
    public async Task WhoeverPicksBothIsWarned()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        var proto = client.ResolveDependency<IPrototypeManager>();

        await client.WaitAssertion(() =>
        {
            var nobody = HumanoidCharacterProfile.DefaultWithSpecies("Human");
            var plain = nobody.WithAugments(new Dictionary<WGAugmentPlace, WGAugmentChoice> { [WGAugmentSlot.LeftArm] = new("WGAugmentCyberLeftArm", null) });
            var leg = nobody.WithAugments(new Dictionary<WGAugmentPlace, WGAugmentChoice> { [WGAugmentSlot.LeftLeg] = new("WGAugmentSpeedLeftLeg", null) });
            var implant = nobody.WithAugmentImplants(new HashSet<WGAugmentPick> { "WGAugmentDermalArmor" });
            var arms = nobody.WithTraitPreference(Arms, proto);
            var jack = nobody.WithTraitPreference(Jack, proto);
            Assert.Multiple(() =>
            {
                foreach (var (what, profile, warned) in new[]
                         {
                             ("nothing", nobody, false), ("a plain prosthetic arm", plain, false), ("a leg that was paid for", leg, true),
                             ("an implant", implant, true), ("a trait's arms", arms, true), ("a neural jack", jack, true),
                         })
                {
                    Assert.That(Bill(profile), Is.False, $"{what}: the bill warns somebody without the trait.");
                    var both = profile.WithTraitPreference(Cause, proto);
                    Assert.That(both.TraitPreferences, Does.Contain(new ProtoId<Content.Shared.Traits.TraitPrototype>(Cause)), $"{what}: the trait is refused.");
                    Assert.That(Bill(both), Is.EqualTo(warned), $"{what}: the bill.");
                    Assert.That(Notes(both, Cause).Contains(Loc.GetString("wg-augments-dormant-picked")), Is.EqualTo(warned), $"{what}: under the trait.");
                }

                var line = Loc.GetString("wg-augments-dormant-trait", ("trait", Loc.GetString(proto.Index<Content.Shared.Traits.TraitPrototype>(Cause).Name)));
                foreach (var (id, profile) in new[] { (Arms, arms), (Jack, jack) })
                {
                    Assert.That(Notes(profile, id), Does.Not.Contain(line));
                    Assert.That(Notes(profile.WithTraitPreference(Cause, proto), id), Does.Contain(line), $"{id} doesn't say it goes dormant.");
                }
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>An augment picked after the trait shows under it as soon as the player looks at their traits again.</summary>
    [Test]
    public async Task TheTraitsTabCatchesUp()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        var proto = client.ResolveDependency<IPrototypeManager>();
        var ui = client.ResolveDependency<IUserInterfaceManager>();

        await client.WaitAssertion(() =>
        {
            var profile = HumanoidCharacterProfile.DefaultWithSpecies("Human").WithTraitPreference(Cause, proto);
            // ReSharper disable once AccessToModifiedClosure
            var tab = new TraitsTab { ProfileSource = () => profile };
            ui.StateRoot.AddChild(tab);
            tab.SetProfile(profile);
            var line = Loc.GetString("wg-augments-dormant-picked");
            Assert.That(Entry(tab, Cause).NotesText, Does.Not.Contain(line));

            tab.Visible = false;
            profile = profile.WithAugments(new Dictionary<WGAugmentPlace, WGAugmentChoice> { [WGAugmentSlot.LeftLeg] = new("WGAugmentSpeedLeftLeg", null) });
            tab.Visible = true;
            Assert.That(Entry(tab, Cause).NotesText, Does.Contain(line));
            tab.Orphan();
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>In a window too narrow for three columns the warning and the one about money wrap, and push nothing aside.</summary>
    [Test]
    public async Task TheWarningDoesNotSqueezeTheParts()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        var proto = client.ResolveDependency<IPrototypeManager>();

        await client.WaitAssertion(() =>
        {
            var rich = HumanoidCharacterProfile.DefaultWithSpecies("Human")
                .WithAugments(new Dictionary<WGAugmentPlace, WGAugmentChoice> { [WGAugmentSlot.LeftLeg] = new("WGAugmentSpeedLeftLeg", null) })
                .WithBankBalance(10_000_000);
            var quiet = PartsWidth(rich, 0);
            Assert.Multiple(() =>
            {
                Assert.That(quiet, Is.GreaterThan(300), "The parts have no room even without a warning.");
                Assert.That(PartsWidth(rich.WithTraitPreference(Cause, proto), 1), Is.EqualTo(quiet).Within(1), "The warning squeezes the parts.");
                Assert.That(PartsWidth(rich.WithBankBalance(0), 1), Is.EqualTo(quiet).Within(1), "The line about money squeezes the parts.");
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>How wide the parts' column is in a narrow window, with so many warnings in the bill.</summary>
    private static float PartsWidth(HumanoidCharacterProfile profile, int warnings)
    {
        var editor = new WGAugmentEditor();
        editor.SetProfile(profile);
        typeof(WGAugmentEditor).GetMethod("Lay", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(editor, [false]);
        var size = new Vector2(860, 700);
        editor.Measure(size);
        editor.Arrange(UIBox2.FromDimensions(Vector2.Zero, size));

        var confirm = Descend(editor).OfType<Button>().Single(button => button.Text == Loc.GetString("wg-augments-confirm"));
        Assert.That(confirm.Parent!.Children.OfType<RichTextLabel>().Count(line => line.Visible), Is.EqualTo(warnings), "Lines of warning in the bill.");
        return Descend(editor).OfType<WGAugmentRowButton>().First().Width;
    }

    /// <summary>What the Traits tab writes under a trait, which can always be ticked and unticked.</summary>
    private static string Notes(HumanoidCharacterProfile profile, string trait)
    {
        var tab = new TraitsTab { ProfileSource = () => profile };
        tab.SetProfile(profile);
        var entry = Entry(tab, trait);
        Assert.That(entry.FindControl<CheckBox>("TraitCheckbox").Disabled, Is.False, $"{trait} is refused.");
        return entry.NotesText;
    }

    private static TraitEntry Entry(TraitsTab tab, string trait)
    {
        return Descend(tab).OfType<TraitEntry>().Single(entry => entry.Trait.ID == trait);
    }

    /// <summary>Whether the Augments tab warns beside what confirming costs.</summary>
    private static bool Bill(HumanoidCharacterProfile profile)
    {
        var editor = new WGAugmentEditor();
        editor.SetProfile(profile);
        var line = Loc.GetString("wg-augments-dormant-bill", ("trait", Loc.GetString("wg-trait-still-mind-name")));
        return Descend(editor).OfType<RichTextLabel>().Any(label => label.Visible && label.GetMessage()?.Contains(line) == true);
    }

    private static IEnumerable<Control> Descend(Control control)
    {
        return control.Children.SelectMany(child => new[] { child }.Concat(Descend(child)));
    }
}

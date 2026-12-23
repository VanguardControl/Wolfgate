#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Server._WG.PlayerAsk;
using Content.Server._WG.RaceSynth.HelmLink;
using Content.Server.Power.EntitySystems;
using Content.Shared._WG.RaceSynth.HelmLink;
using Content.Shared._WG.RaceSynth.Software;
using Content.Shared._WG.ShipAccess;
using Content.Shared.Access;
using Content.Shared.Access.Components;
using Content.Shared.ActionBlocker;
using Content.Shared.Buckle;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Doors.Components;
using Content.Shared.FixedPoint;
using Content.Shared.Movement.Components;
using Content.Shared.Silicons.StationAi;
using Content.Shared.StationAi;
using Content.Shared.Stunnable;
using Robust.Shared.GameObjects;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.RaceSynth;

/// <summary>A Synth plugged into a helm: only with leave, only what its card opens, and off again however it ends.</summary>
[TestFixture]
[TestOf(typeof(WGHelmLinkSystem))]
public sealed class HelmLinkTest : SynthGameTest
{
    private static readonly ProtoId<DamageTypePrototype> Blunt = "Blunt";
    private static readonly ProtoId<AccessLevelPrototype> Captain = "Captain";

    private EntityUid _helm;
    private EntityUid _owner;
    private ICommonSession _player = default!;

    private WGHelmLinkSystem Links => SEntMan.System<WGHelmLinkSystem>();
    private Entity<WGSynthMemoryComponent> Memory => (Synth, SEntMan.GetComponent<WGSynthMemoryComponent>(Synth));
    private Entity<WGHelmLinkComponent> Link => (Synth, SEntMan.GetComponent<WGHelmLinkComponent>(Synth));
    private bool Linked => SEntMan.HasComponent<WGHelmLinkComponent>(Synth);
    private EntityUid Ship => Map.Grid.Owner;

    /// <summary>A Synth in a chair at the helm of someone else's ship, both with players.</summary>
    private async Task StartAtHelm()
    {
        await Arrive();
        var players = await Server.AddDummySessions(2);
        await Server.WaitAssertion(() =>
        {
            _player = players[0];
            _owner = Beside("MobHuman", -1f);
            Server.PlayerMan.SetAttachedEntity(players[0], Synth);
            Server.PlayerMan.SetAttachedEntity(players[1], _owner);
            SEntMan.EnsureComponent<WGShipAccessComponent>(Ship).OwnerUsers.Add(players[1].UserId);

            _helm = Beside("ComputerShuttle");
            SEntMan.System<PowerReceiverSystem>().SetNeedsPower(_helm, false);
            var chair = Here("Chair");
            Assert.That(SEntMan.System<SharedBuckleSystem>().TryBuckle(Synth, Synth, chair), Is.True, "Precondition: the Synth sits down.");
        });
        await RunSeconds(1);
    }

    private async Task StartLinked()
    {
        await StartAtHelm();
        await Server.WaitAssertion(() =>
        {
            Assert.That(Links.TryStartPlug(Memory, _helm), Is.False, "it plugged in without leave.");
            Assert.That(SEntMan.System<WGPlayerAskSystem>().TryAccept((_owner, null), "WGHelmLeaveAsk"), Is.True, "the owner wasn't asked.");
            Assert.That(Links.TryStartPlug(Memory, _helm), Is.True);
        });
        await RunSeconds(9);
        await Server.WaitAssertion(() => Assert.That(Linked, Is.True, "it didn't plug in."));
    }

    private void AssertBack()
    {
        Assert.That(Linked, Is.False, "it is still the ship.");
        Assert.That(SEntMan.HasComponent<StationAiOverlayComponent>(Synth), Is.False);
        Assert.That(SEntMan.HasComponent<RelayInputMoverComponent>(Synth), Is.False);
        Assert.That(SEntMan.GetComponent<EyeComponent>(Synth).Target, Is.Null);
        Assert.That(SEntMan.HasComponent<WGLinkedHelmComponent>(_helm), Is.False);
        Assert.That(SEntMan.HasComponent<StationAiVisionComponent>(_helm), Is.False, "the helm still sees.");
    }

    /// <summary>The mind stays in the body, which can do nothing. Pulling the cable always works, and stuns.</summary>
    [Test]
    public async Task PulledCableTest()
    {
        await StartLinked();
        EntityUid eye = default;
        await Server.WaitAssertion(() =>
        {
            eye = Link.Comp.Eye;
            Assert.That(_player.AttachedEntity, Is.EqualTo(Synth), "the mind left the body.");
            Assert.That(SEntMan.GetComponent<EyeComponent>(Synth).Target, Is.EqualTo(eye));
            Assert.That(SEntMan.System<ActionBlockerSystem>().CanAttack(Synth), Is.False);
            Assert.That(SEntMan.System<ActionBlockerSystem>().CanInteract(Synth, _helm), Is.False, "it can work the helm itself.");

            Links.Pull(Link, _owner);
            AssertBack();
            Assert.That(SEntMan.HasComponent<StunnedComponent>(Synth), Is.True);
            Assert.That(Links.HasLeave(Synth, Ship), Is.False, "the owner pulled the cable and their leave stands.");
        });
        await RunSeconds(1);
        await Server.WaitAssertion(() => Assert.That(SEntMan.EntityExists(eye), Is.False));
    }

    /// <summary>It bolts a door its own card opens, and no other. One the owner sealed stays shut.</summary>
    [Test]
    public async Task DoorsReadTheCardTest()
    {
        await StartLinked();
        await Server.WaitAssertion(() =>
        {
            EntityUid Door(float y)
            {
                var door = SEntMan.SpawnAttachedTo("Airlock", Map.GridCoords.Offset(new Vector2(0.5f, 0.5f + y)));
                SEntMan.System<PowerReceiverSystem>().SetNeedsPower(door, false);
                return door;
            }

            var open = Door(2f);
            Assert.That(Links.TryBolt(Link, open, true), Is.True);
            Assert.That(SEntMan.GetComponent<DoorBoltComponent>(open).BoltsDown, Is.True);

            var closed = Door(-2f);
            SEntMan.EnsureComponent<AccessReaderComponent>(closed).AccessLists.Add(new HashSet<ProtoId<AccessLevelPrototype>> { Captain });
            Assert.That(Links.TryBolt(Link, closed, true), Is.False, "it worked a door its card doesn't open.");

            SEntMan.EnsureComponent<WGDoorAccessRuleComponent>(open).Rule = WGDoorAccessRule.Sealed;
            Assert.That(Links.TryBolt(Link, open, false), Is.False, "it opened a door the owner sealed.");
        });
    }

    /// <summary>A hit on the helm throws it out, and it waits ten seconds.</summary>
    [Test]
    public async Task HelmHitTest()
    {
        await StartLinked();
        await Server.WaitAssertion(() =>
        {
            var hit = new DamageSpecifier(Server.ResolveDependency<IPrototypeManager>().Index(Blunt), FixedPoint2.New(20));
            SEntMan.System<DamageableSystem>().TryChangeDamage(_helm, hit, true);
            AssertBack();
            Assert.That(Links.TryStartPlug(Memory, _helm), Is.False, "it went straight back in.");
        });
        await RunSeconds(11);
        await Server.WaitAssertion(() => Assert.That(Links.TryStartPlug(Memory, _helm), Is.True));
    }

    /// <summary>It comes off when the ship is locked against it, when it is unbuckled, and when the helm is gone.</summary>
    [Test]
    public async Task OtherWaysOutTest([Values("locked", "unbuckled", "gone", "left")] string way)
    {
        await StartLinked();
        await Server.WaitPost(() =>
        {
            switch (way)
            {
                case "locked":
                    SEntMan.GetComponent<WGShipAccessComponent>(Ship).Locked = true;
                    break;
                case "unbuckled":
                    SEntMan.System<SharedBuckleSystem>().TryUnbuckle(Synth, _owner);
                    break;
                case "gone":
                    SEntMan.DeleteEntity(_helm);
                    break;
                case "left":
                    Server.PlayerMan.SetAttachedEntity(_player, null);
                    break;
            }
        });
        await RunSeconds(1.5f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Linked, Is.False);
            Assert.That(SEntMan.HasComponent<StationAiOverlayComponent>(Synth), Is.False);
            Assert.That(SEntMan.EntityQuery<MetaDataComponent>().Any(meta => meta.EntityPrototype?.ID == "WGHelmEye"), Is.False);
        });
    }
}

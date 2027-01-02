#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Client._WG.Cathedral.Sight;
using Content.Client.Gameplay;
using Content.Client.UserInterface.Systems.Actions.Widgets;
using Content.IntegrationTests.Tests._WG.Planets;
using Content.Server._WG.Cathedral.Dissenters;
using Content.Server._WG.Cathedral.Laws;
using Content.Server._WG.Cathedral.Nave;
using Content.Server._WG.Cathedral.News;
using Content.Server.Chat.Systems;
using Content.Server.GameTicking;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.Laws;
using Content.Shared._WG.Cathedral.Nave;
using Content.Shared._WG.Cathedral.People;
using Content.Shared._WG.Lattice;
using Content.Shared.Actions;
using Content.Shared.Buckle;
using Content.Shared.Interaction;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Robust.Client.State;
using Robust.Client.UserInterface;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._WG.Cathedral;

/// <summary>The pews of the great church: who sits in them, how they fill and empty, and the seat that is kept for you.</summary>
[TestFixture]
[TestOf(typeof(WGCathedralPewSystem))]
public sealed class CathedralPewTest
{
    [Test]
    public async Task TheyFill()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var pews = entMan.System<WGCathedralPewSystem>();
        var (_, ground) = await CathedralWorldTest.Build(pair, 3);
        var layer = entMan.GetComponent<WGCathedralLayerComponent>(ground);
        var viewer = await PlanetFixture.AttachViewer(pair, ground, layer.Centre + new Vector2(0.5f, -20.5f));
        await PlanetFixture.RunWorldSeconds(pair, 2.5f);

        Entity<WGCathedralNaveComponent> nave = default;
        var body = EntityUid.Invalid;
        var coat = EntityUid.Invalid;
        var began = 0;
        await server.WaitAssertion(() =>
        {
            Assert.That(pews.TryGet(out var found), Is.True, "It has no nave.");
            nave = found!.Value;
            Assert.That(nave.Comp.Seats, Has.Count.EqualTo(WGCathedralNave.Seats));
            Assert.That(nave.Comp.Kept, Has.Count.EqualTo(WGCathedralNave.Seats / 5));
            // A player who answered the song before there was a nave has a seat as well.
            began = nave.Comp.Count;
            Assert.That(nave.Comp.Seats.Count(seat => entMan.GetComponent<WGCathedralPewComponent>(seat).Sitter is { Kind: WGPewKind.Old }), Is.EqualTo(WGCathedralNave.AtFirst));
            Assert.That(layer.Filled, Is.EqualTo(began / (float) WGCathedralNave.Seats).Within(0.001f));
            Assert.That(nave.Comp.Seats.Count(seat => entMan.GetComponent<WGCathedralPewComponent>(seat).Left), Is.EqualTo(WGCathedralNave.Seats / 2));
            foreach (var seat in nave.Comp.Seats)
            {
                var pew = entMan.GetComponent<WGCathedralPewComponent>(seat);
                Assert.That(pew.Shown != null, Is.EqualTo(pew.Sitter != null), "A seat doesn't show who has it.");
                Assert.That(pew.Sitter?.Name, pew.Sitter == null ? Is.Null : Is.Not.Empty);
                // Whoever has a seat is always the same, and faces as it does.
                var folk = entMan.GetComponent<WGFolkComponent>(seat);
                Assert.That((folk.As, folk.Number, folk.Away), Is.EqualTo((WGFolkAs.Seat, nave.Comp.Seats.IndexOf(seat), false)));
                if (pew.Shown is not { } shown || !entMan.TryGetComponent<WGFolkComponent>(shown, out var sitter))
                    continue;

                Assert.That((sitter.As, sitter.Number), Is.EqualTo((WGFolkAs.Drawn, folk.Number)));
                Assert.That(entMan.GetComponent<TransformComponent>(shown).LocalRotation, Is.EqualTo(entMan.GetComponent<TransformComponent>(seat).LocalRotation));
            }

            // Somebody in the nave has a part, and one seat is kept for them.
            Assert.That(entMan.HasComponent<WGNaveVisitorComponent>(viewer), Is.True, "Nobody in the pews knows who is there.");
            Assert.That(nave.Comp.Kept.Count(uid => entMan.GetComponent<WGKeptSeatComponent>(uid).For == viewer), Is.EqualTo(1));

            // Somebody dead is taken in whole, and lifted out again with everything they had.
            body = entMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(ground, layer.Centre + new Vector2(0.5f, -24.5f)));
            entMan.System<MobStateSystem>().ChangeMobState(body, MobState.Dead);
            Assert.That(pews.TakeIn(nave, null, body), Is.True);
            Assert.That(nave.Comp.Count, Is.EqualTo(began + 1));
            Assert.That(entMan.System<SharedContainerSystem>().IsEntityInContainer(body), Is.True);
            coat = nave.Comp.Seats.First(seat => entMan.GetComponent<WGCathedralPewComponent>(seat).Body.ContainedEntity == body);
        });

        await pair.RunTicksSync(5);
        await server.WaitAssertion(() =>
        {
            pews.Clear(nave, (coat, entMan.GetComponent<WGCathedralPewComponent>(coat)));
            Assert.That(entMan.EntityExists(body), Is.True);
            Assert.That(entMan.System<SharedContainerSystem>().IsEntityInContainer(body), Is.False);
            Assert.That(nave.Comp!.Count, Is.EqualTo(began));

            // The church fills, and more of those who keep it are about. In a full one somebody gives up their seat.
            var few = pews.Garrison;
            for (var i = 0; i < WGCathedralNave.Seats; i++)
                Assert.That(pews.Seat(nave, WGPewKind.Taken, $"Prisoner {i}"), Is.Not.Null, $"There is no room for the {i}th.");
            Assert.That(nave.Comp.Count, Is.EqualTo(WGCathedralNave.Seats));
            Assert.That(layer.Filled, Is.EqualTo(1f));
            Assert.That(pews.Garrison, Is.GreaterThan(few));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The round's summary is silent about a church that never rose, until a player sits in it.</summary>
    [Test]
    public async Task WhatTheSummarySays()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        await CathedralTestGround.NewRound(pair);
        var server = pair.Server;
        var entMan = server.EntMan;
        var pews = entMan.System<WGCathedralPewSystem>();
        await CathedralWorldTest.Build(pair, 3);
        await server.WaitAssertion(() =>
        {
            Assert.That(pews.TryGet(out var found), Is.True, "It has no nave.");
            var nave = found!.Value;
            Assert.That(Summary(), Does.Not.Contain(Line()));
            Assert.That(pews.Seat(nave, WGPewKind.Convert, "Ada [Lovelace]", new NetUserId(Guid.NewGuid())), Is.Not.Null);
            Assert.That(FormattedMessage.RemoveMarkupPermissive(Summary()), Does.Contain(Line()).And.Contain("Ada [Lovelace]"));

            string Line() => Loc.GetString("wg-cathedral-pews-round-end", ("count", nave.Comp.Count), ("seats", nave.Comp.Seats.Count));
        });

        await pair.CleanReturnAsync();
        return;

        string Summary()
        {
            var summary = new RoundEndTextAppendEvent();
            entMan.EventBus.RaiseEvent(EventSource.Local, summary);
            return summary.Text;
        }
    }

    /// <summary>A prisoner who gave in is shaken awake, gets up by the name on their plate and goes along.</summary>
    [Test]
    public async Task ShakenAwake()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var watch = await CathedralNewsTest.Build(pair, 3);
        var ent = pair.Server.EntMan;
        var pews = ent.System<WGCathedralPewSystem>();
        var dissenters = ent.System<WGDissenterSystem>();
        var viewer = await PlanetFixture.AttachViewer(pair, watch.Ground, watch.Centre + new Vector2(0.5f, -20.5f));

        Entity<WGCathedralPewComponent> seat = default;
        var before = 0;
        await pair.Server.WaitAssertion(() =>
        {
            Assert.That(pews.TryGet(out var nave), Is.True, "It has no nave.");
            before = nave!.Value.Comp.Count;
            seat = pews.Seat(nave.Value, WGPewKind.Taken, "Somebody Taken")!.Value;
            Assert.That(nave.Value.Comp.Count, Is.EqualTo(before + 1));
            watch.Transform.SetCoordinates(viewer, ent.GetComponent<TransformComponent>(seat).Coordinates);
            ent.System<SharedInteractionSystem>().InteractHand(viewer, seat.Comp.Shown!.Value);
        });

        Assert.That(await watch.Until(() => seat.Comp!.Sitter == null, 14), Is.True, "They never wake.");
        await pair.Server.WaitAssertion(() =>
        {
            Assert.That(pews.TryGet(out var nave), Is.True);
            Assert.That(nave!.Value.Comp.Count, Is.EqualTo(before));
        });
        EntityUid? Woken() => ent.AllEntities<WGDissenterComponent>().Select(one => (EntityUid?) one.Owner)
            .FirstOrDefault(uid => ent.GetComponent<MetaDataComponent>(uid!.Value).EntityName == "Somebody Taken");
        Assert.That(await watch.Until(() => Woken() is { } who && dissenters.Leader(who) == viewer, 10), Is.True, "Nobody comes along.");

        await pair.CleanReturnAsync();
    }

    /// <summary>Whoever sits down in their place isn't wondered about, and is asked. Whoever comes in on their turn has said the right thing.</summary>
    [Test]
    public async Task APlaceKept()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var timing = server.ResolveDependency<IGameTiming>();
        var pews = entMan.System<WGCathedralPewSystem>();
        var (_, ground) = await CathedralWorldTest.Build(pair, 4);
        var layer = entMan.GetComponent<WGCathedralLayerComponent>(ground);
        // Without a round the client isn't in the game, and there is no bar for the button.
        await pair.Client.WaitPost(() => pair.Client.ResolveDependency<IStateManager>().RequestStateChange<GameplayState>());
        var viewer = await PlanetFixture.AttachViewer(pair, ground, layer.Centre + new Vector2(0.5f, -20.5f));
        await PlanetFixture.RunWorldSeconds(pair, 2.5f);

        await server.WaitAssertion(() =>
        {
            Assert.That(pews.TryGet(out var nave), Is.True);
            var seat = nave!.Value.Comp.Kept.OrderBy(uid => (entMan.System<SharedTransformSystem>().GetWorldPosition(uid)
                - entMan.System<SharedTransformSystem>().GetWorldPosition(viewer)).Length()).First();
            entMan.System<SharedTransformSystem>().SetCoordinates(viewer, entMan.GetComponent<TransformComponent>(seat).Coordinates);
            Assert.That(entMan.System<SharedBuckleSystem>().TryBuckle(viewer, viewer, seat), Is.True, "Nobody can sit there.");
            Assert.That(pews.Sits(viewer), Is.True);
            Assert.That(entMan.GetComponent<WGKeptSeatComponent>(seat).For, Is.EqualTo(viewer));
        });

        await PlanetFixture.RunWorldSeconds(pair, 17f);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGChoirOfferComponent>(viewer), Is.True, "The song never asks.");
            entMan.System<SharedBuckleSystem>().Unbuckle(viewer, null);
            Assert.That(pews.Sits(viewer), Is.False);
        });

        // They hum out of turn, and nothing comes of it; then on it.
        var part = WGSongPart.Tenor;
        var wait = 0f;
        await server.WaitAssertion(() =>
        {
            part = entMan.GetComponent<WGCathedralPlaceComponent>(viewer).Part!.Value;
            Assert.That(entMan.GetComponent<WGNaveVisitorComponent>(viewer).Part, Is.EqualTo(part));
            while (WGCathedralBreath.Turn(timing.CurTime + System.TimeSpan.FromSeconds(wait)) != part
                   || WGCathedralBreath.Turn(timing.CurTime + System.TimeSpan.FromSeconds(wait + 3f)) != part)
                wait += 0.5f;

            if (WGCathedralBreath.Turn(timing.CurTime) == part)
                return;

            entMan.System<ChatSystem>().TryEmoteWithChat(viewer, "WGHum", ignoreActionBlocker: true);
            Assert.That(entMan.GetComponent<WGNaveVisitorComponent>(viewer).Hummed, Is.Not.EqualTo(WGCathedralBreath.Count(timing.CurTime)));
            Assert.That(Button().Comp.Cooldown!.Value.End, Is.EqualTo(WGCathedralBreath.NextTurn(part, timing.CurTime).From), "Their button doesn't count down to their turn.");
        });

        await PlanetFixture.RunWorldSeconds(pair, wait + 1f);
        await pair.Client.WaitAssertion(() => Assert.That(Glows(), Is.True, "Nothing points the button out on their turn."));
        await server.WaitAssertion(() =>
        {
            Assert.That(WGCathedralBreath.Turn(timing.CurTime), Is.EqualTo(part));
            Assert.That(entMan.System<WGCathedralHintSystem>().Knows(viewer, WGCathedralHint.Part), Is.True, "Nobody lets them know.");
            var (uid, action) = Button();
            entMan.System<SharedActionsSystem>().PerformAction(viewer, null, uid, action, action.BaseEvent, timing.CurTime, false);
            Assert.That(entMan.GetComponent<WGNaveVisitorComponent>(viewer).Hummed, Is.EqualTo(WGCathedralBreath.Count(timing.CurTime)), "They come in, and nobody hears.");
        });

        await PlanetFixture.RunWorldSeconds(pair, 1.5f);
        await pair.Client.WaitAssertion(() => Assert.That(Glows(), Is.False, "It wants them to do it twice."));
        await server.WaitAssertion(() =>
        {
            Assert.That(Button().Comp.Cooldown!.Value.End, Is.GreaterThan(timing.CurTime + System.TimeSpan.FromSeconds(2)), "It is ready for a turn that they have had.");
            entMan.System<SharedTransformSystem>().SetCoordinates(viewer, new EntityCoordinates(ground, layer.Centre + new Vector2(0.5f, -60f)));
        });
        await PlanetFixture.RunWorldSeconds(pair, 1.5f);
        await server.WaitAssertion(() => Assert.That(Buttons(), Is.Empty, "They take it out of the church with them."));
        await pair.CleanReturnAsync();
        return;

        IEnumerable<(EntityUid Id, BaseActionComponent Comp)> Buttons() => entMan.System<SharedActionsSystem>().GetActions(viewer).Where(one => one.Comp.BaseEvent is WGCathedralHumActionEvent);

        (EntityUid Id, BaseActionComponent Comp) Button() => Buttons().Single();

        bool Glows()
        {
            var bar = pair.Client.ResolveDependency<IUserInterfaceManager>().ActiveScreen!.GetWidget<ActionsBar>()!;
            return bar.ActionsContainer.GetButtons().Any(button => button.Children.Any(child => child is WGButtonGlow)
                && pair.Client.EntMan.GetComponent<InstantActionComponent>(button.ActionId!.Value).Event is WGCathedralHumActionEvent);
        }
    }
}

#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Client._WG.Cathedral.People;
using Content.Client.Gameplay;
using Content.Client.Verbs;
using Content.IntegrationTests.Tests._WG.Planets;
using Content.Server._WG.Cathedral.People;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.People;
using Content.Shared._WG.Cathedral.Sight;
using Content.Shared.Examine;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.IdentityManagement;
using Content.Shared.Inventory;
using Robust.Client.GameObjects;
using Robust.Client.State;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Cathedral;

/// <summary>The people of the Shard are drawn from the game's own bodies and clothes, and those beside each other aren't alike.</summary>
[TestFixture]
[TestOf(typeof(WGFolkSystem))]
public sealed class CathedralFolkTest
{
    private static readonly ProtoId<WGFolkSetPrototype> Shard = "WGFolkShard";

    /// <summary>Everybody can be made in all of their clothes, whole, and without a picture that isn't there.</summary>
    [Test]
    public async Task EverybodyIsMade()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        var proto = client.ProtoMan;
        await client.WaitAssertion(() =>
        {
            var folk = client.System<WGFolkSystem>();
            var sprites = client.System<SpriteSystem>();
            var set = proto.Index(Shard);
            Assert.Multiple(() =>
            {
                for (var i = 0; i < set.Folk.Count; i++)
                {
                    foreach (var dress in Enum.GetValues<WGFolkDress>())
                    {
                        var who = $"{set.Folk[i]}, {dress}";
                        if (folk.Draw(Shard, i, dress) is not { } made)
                        {
                            Assert.Fail($"{who} can't be made.");
                            continue;
                        }

                        var sprite = client.EntMan.GetComponent<SpriteComponent>(made);
                        var seen = sprite.AllLayers.Where(layer => layer.Visible && layer.RsiState.IsValid).ToList();
                        Assert.That(seen, Has.Count.GreaterThan(5), $"{who} is hardly there.");
                        Assert.That(seen.All(layer => layer.ActualRsi?.TryGetState(layer.RsiState, out _) == true), Is.True, $"{who} has a picture that doesn't exist.");
                        Assert.That(seen.Any(layer => layer.ActualRsi!.Path.ToString().Contains("/Clothing/robe_")), Is.EqualTo(dress == WGFolkDress.Robe), who);
                        Assert.That(seen.Count(layer => layer.RsiState.Name == "thin-equipped-HELMET"),
                            Is.EqualTo(dress == WGFolkDress.Robe && !proto.Index(set.Folk[i]).Bare ? 1 : 0), $"There is no face in the hood of {who}.");
                        // One wide marking would make all of them wide.
                        var bounds = sprites.GetLocalBounds((made, sprite));
                        Assert.That(bounds.Width, Is.LessThanOrEqualTo(1.01f), $"{who} is too wide.");
                        Assert.That(bounds.Height, Is.LessThanOrEqualTo(1.01f), $"{who} is too tall.");
                    }
                }
            });
        });

        // Nobody looks at the Shard, so none of them is kept.
        await pair.RunTicksSync(5);
        await client.WaitAssertion(() =>
        {
            Assert.That(client.EntMan.EntityQuery<MetaDataComponent>(true).Count(meta => meta.EntityPrototype?.ID == "clientsideclone"), Is.Zero);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Whoever is drawn as they are sung is in the right-click menu by their own name, and a click on the picture is one on them. A picture of somebody
    /// who isn't there has a name as well, and can't be clicked.
    /// </summary>
    [Test]
    public async Task APictureIsWhoItShows()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var (server, client) = (pair.Server, pair.Client);
        var (_, ground) = await CathedralWorldTest.Build(pair, 3);
        // Without a round the client isn't in the game, and there is no menu.
        await client.WaitPost(() => client.ResolveDependency<IStateManager>().RequestStateChange<GameplayState>());
        var centre = server.EntMan.GetComponent<WGCathedralLayerComponent>(ground).Centre;
        var viewer = await PlanetFixture.AttachViewer(pair, ground, centre + new Vector2(0.5f, -20.5f));
        await PlanetFixture.RunWorldSeconds(pair, 2.5f);
        await server.WaitPost(() => server.EntMan.EventBus.RaiseLocalEvent(viewer, new WGCathedralShutEyesActionEvent { Performer = viewer }));
        await PlanetFixture.RunWorldSeconds(pair, 3f);

        await client.WaitAssertion(() =>
        {
            var em = client.EntMan;
            var transform = client.System<SharedTransformSystem>();
            var pictures = client.System<WGStandInSystem>();
            string Name(EntityUid uid) => em.GetComponent<MetaDataComponent>(uid).EntityName;
            var all = em.AllEntities<WGStandInComponent>().ToArray();
            Assert.That(all.Select(one => Name(one)), Is.Not.Empty.And.None.EqualTo("clientsideclone").And.None.Empty);

            var at = transform.GetMapCoordinates(pair.ToClientUid(viewer));
            var (picture, stand) = all.Where(one => one.Comp.Of != null && em.GetComponent<SpriteComponent>(one).Visible)
                .MinBy(one => (transform.GetWorldPosition(one) - at.Position).LengthSquared());
            Assert.That(stand, Is.Not.Null, "None of them is anybody.");
            var who = stand!.Of!.Value;
            Assert.That(Name(picture), Is.EqualTo(Identity.Name(who, em)));
            Assert.That(pictures.Clicked(new[] { picture }), Is.EqualTo(new[] { who }));

            // A client without a window has no view, and only what is in view is listed.
            em.GetComponent<ExaminerComponent>(pair.ToClientUid(viewer)).SkipChecks = true;
            var there = new MapCoordinates(transform.GetWorldPosition(picture), at.MapId);
            Assert.That(client.System<VerbSystem>().TryGetEntityMenuEntities(there, out var menu), Is.True, "Nothing is in the menu.");
            Assert.That(menu, Does.Contain(who).And.Not.Contain(picture));
            Assert.That(menu!.Distinct().Count(), Is.EqualTo(menu!.Count), "Somebody is in it twice.");

            // The seats that are taken in the song, and by nobody else.
            var nobody = all.First(one => one.Comp.Of == null);
            Assert.That(pictures.Clicked(new[] { nobody.Owner, who }), Is.EqualTo(new[] { who }), "A picture of nobody is in the way.");
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Whoever walks the roads is one of them as well, with the voice their seed says and in their own robe.</summary>
    [Test]
    public async Task WalkersAreFolk()
    {
        await using var pair = await PoolManager.GetServerClient();
        var map = await pair.CreateTestMap();
        var server = pair.Server;
        var proto = server.ProtoMan;
        await server.WaitAssertion(() =>
        {
            var table = server.System<WGTimetableSystem>();
            var ground = new Entity<WGTimetableComponent>(map.MapUid, server.EntMan.AddComponent<WGTimetableComponent>(map.MapUid));
            var set = proto.Index(Shard);
            Assert.Multiple(() =>
            {
                for (var seed = 0; seed < 12; seed++)
                {
                    int? number = seed < 8 ? null : seed * 4;
                    var body = table.MakePilgrim(ground, seed, map.GridCoords, number: number);
                    var who = server.EntMan.GetComponent<WGFolkComponent>(body);
                    var folk = proto.Index(set.Folk[who.Number]);
                    var looks = server.EntMan.GetComponent<HumanoidAppearanceComponent>(body);
                    Assert.That(who.As, Is.EqualTo(WGFolkAs.Body));
                    Assert.That(looks.Species, Is.EqualTo(proto.Index(folk.Profile).Profile.Species), folk.ID);
                    if (number is { } asked)
                        Assert.That(who.Number, Is.EqualTo(asked));
                    else
                        Assert.That(looks.Sex, Is.EqualTo(WGTimetableSystem.SexOf(seed)), folk.ID);

                    Assert.That(server.System<InventorySystem>().TryGetSlotEntity(body, "outerClothing", out var robe), folk.ID);
                    Assert.That(server.EntMan.GetComponent<MetaDataComponent>(robe!.Value).EntityPrototype?.ID,
                        Is.EqualTo(proto.Index(folk.Robe).Equipment["outerClothing"].Id), folk.ID);
                    server.EntMan.DeleteEntity(body);
                }

                // On the roads some of them have a hat, a bag or a staff as well, which they haven't got in a pew.
                for (var i = 0; i < set.Folk.Count; i++)
                {
                    var folk = proto.Index(set.Folk[i]);
                    var robe = proto.Index(folk.Robe);
                    var road = folk.Road is { } also ? proto.Index(also) : null;
                    var (walks, sits) = (Has(table.MakePilgrim(ground, i, map.GridCoords, number: i, walks: true)), Has(table.MakePilgrim(ground, i, map.GridCoords, number: i)));
                    Assert.That(sits, Is.EquivalentTo(robe.Equipment.Values.Select(item => item.Id)), folk.ID);
                    Assert.That(walks, Is.EquivalentTo(robe.Equipment.Where(item => road?.Equipment.ContainsKey(item.Key) != true).Select(item => item.Value.Id)
                        .Concat(road?.Equipment.Values.Concat(road.Inhand).Select(item => item.Id) ?? [])), folk.ID);
                }
            });
            server.EntMan.RemoveComponent<WGTimetableComponent>(map.MapUid);

            // What somebody has on and in their hands. They are gone after it.
            List<string> Has(EntityUid body)
            {
                var has = server.System<InventorySystem>().GetHandOrInventoryEntities(body).Select(item => server.EntMan.GetComponent<MetaDataComponent>(item).EntityPrototype!.ID).ToList();
                server.EntMan.DeleteEntity(body);
                return has;
            }
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Whoever sits beside, before or behind somebody in the nave, or stands about them in the close, isn't like them.</summary>
    [Test]
    public async Task NoTwoTogetherAreAlike()
    {
        await using var pair = await PoolManager.GetServerClient();
        var proto = pair.Server.ProtoMan;
        await pair.Server.WaitAssertion(() =>
        {
            var set = proto.Index(Shard);
            var folk = set.Folk.Select(id => proto.Index(id)).ToList();
            ProtoId<SpeciesPrototype> Kind(int i) => proto.Index(folk[WGFolk.Of(i, folk.Count)].Profile).Profile.Species;
            Assert.That(folk, Has.Count.GreaterThanOrEqualTo(48));
            Assert.That(folk.Select(who => who.ID).Distinct().Count(), Is.EqualTo(folk.Count));
            Assert.Multiple(() =>
            {
                for (var i = 0; i < folk.Count; i++)
                {
                    foreach (var apart in new[] { 1, 7, 10 })
                    {
                        var other = folk[WGFolk.Of(i + apart, folk.Count)];
                        Assert.That(folk[i].Robe != other.Robe || Kind(i) != Kind(i + apart), Is.True, $"{folk[i].ID} and {other.ID} are {apart} places apart and look alike.");
                    }
                }
            });
        });
        await pair.CleanReturnAsync();
    }
}

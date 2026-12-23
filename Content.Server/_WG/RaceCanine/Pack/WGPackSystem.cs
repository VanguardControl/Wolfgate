using System.Linq;
using Content.Server._WG.DownedFriend;
using Content.Server._WG.PlayerAsk;
using Content.Shared.Humanoid;
using Content.Shared.IdentityManagement;
using Content.Shared.Popups;
using Content.Shared.Verbs;
using Robust.Shared.Utility;

namespace Content.Server._WG.RaceCanine.Pack;

/// <summary>The people a Canine keeps: asked for with a verb, let go or left with another, and kept for as long as both bodies last.</summary>
public sealed partial class WGPackSystem : EntitySystem
{
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private WGCanineMouthSystem _mouth = default!;
    [Dependency] private WGDownedFriendSystem _downed = default!;
    [Dependency] private WGPlayerAskSystem _ask = default!;

    private static readonly SpriteSpecifier VerbIcon =
        new SpriteSpecifier.Texture(new ResPath("/Textures/_WG/FontAwesome/Solid/paw.svg.192dpi.png"));

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGPackComponent, GetVerbsEvent<InnateVerb>>(OnPackVerbs);
        SubscribeLocalEvent<WGPackComponent, WGAskAcceptedEvent>(OnAccepted);
        SubscribeLocalEvent<WGPackComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<WGPackmateComponent, GetVerbsEvent<InnateVerb>>(OnMateVerbs);
    }

    /// <summary>Whether someone is in a body's pack.</summary>
    public bool IsMember(Entity<WGPackComponent?> pack, EntityUid uid)
    {
        return Resolve(pack, ref pack.Comp, false) && pack.Comp.Members.ContainsKey(uid);
    }

    /// <summary>Everyone a body keeps as its pack, and those whose pack it is in.</summary>
    public HashSet<EntityUid> Friends(EntityUid uid)
    {
        var friends = new HashSet<EntityUid>();
        if (TryComp<WGPackComponent>(uid, out var pack))
            friends.UnionWith(pack.Members.Keys);

        if (TryComp<WGPackmateComponent>(uid, out var mate))
            friends.UnionWith(mate.Packs.Keys);

        return friends;
    }

    /// <summary>
    /// The pack is kept with verbs on oneself. One on another body would tell who is behind a mask, so all of them get
    /// the same question.
    /// </summary>
    private void OnPackVerbs(Entity<WGPackComponent> ent, ref GetVerbsEvent<InnateVerb> args)
    {
        var target = args.Target;
        if (target == args.User)
        {
            Prune(ent);
            args.Verbs.Add(new InnateVerb
            {
                Act = () => ShowPack(ent),
                Text = Loc.GetString("wg-canine-pack-verb-show"),
                Icon = VerbIcon,
            });

            foreach (var (member, name) in ent.Comp.Members)
            {
                args.Verbs.Add(new InnateVerb
                {
                    Act = () => LetGo(ent, member),
                    Text = Loc.GetString("wg-canine-pack-verb-drop", ("name", name)),
                    Icon = VerbIcon,
                });
            }

            return;
        }

        if (!args.CanInteract || !args.CanAccess || !HasComp<HumanoidAppearanceComponent>(target))
            return;

        args.Verbs.Add(new InnateVerb
        {
            Act = () => TryAsk(ent, target),
            Text = Loc.GetString("wg-canine-pack-verb-ask"),
            Message = Loc.GetString("wg-canine-pack-verb-ask-message"),
            Icon = VerbIcon,
        });
    }

    /// <summary>Someone can always leave, hurt or bound as they may be.</summary>
    private void OnMateVerbs(Entity<WGPackmateComponent> ent, ref GetVerbsEvent<InnateVerb> args)
    {
        if (args.Target != args.User)
            return;

        foreach (var (pack, name) in ent.Comp.Packs)
        {
            args.Verbs.Add(new InnateVerb
            {
                Act = () => Leave(ent, pack),
                Text = Loc.GetString("wg-canine-pack-verb-leave", ("name", name)),
                Icon = VerbIcon,
            });
        }
    }

    /// <summary>Asks someone into the pack.</summary>
    public bool TryAsk(Entity<WGPackComponent> ent, EntityUid target)
    {
        if (!_mouth.CanAct(ent))
            return false;

        Prune(ent);
        var who = Identity.Entity(target, EntityManager);
        if (ent.Comp.Members.ContainsKey(target))
        {
            // Behind a mask it looks like any other question that gets no answer.
            var known = Identity.Name(target, EntityManager) == Name(target);
            _popup.PopupEntity(Loc.GetString(known ? "wg-canine-pack-already" : "wg-canine-pack-ask-self", ("target", who)), ent, ent);
            return false;
        }

        if (ent.Comp.Members.Count >= ent.Comp.MaxMembers)
        {
            _popup.PopupEntity(Loc.GetString("wg-canine-pack-full", ("max", ent.Comp.MaxMembers)), ent, ent);
            return false;
        }

        if (!_ask.TryAsk(ent, target, ent.Comp.Alert, ent.Comp.AskTime))
        {
            _popup.PopupEntity(Loc.GetString("wg-canine-pack-asked", ("target", who)), ent, ent);
            return false;
        }

        _popup.PopupEntity(Loc.GetString("wg-canine-pack-ask-self", ("target", who)), ent, ent);
        _popup.PopupEntity(Loc.GetString("wg-canine-pack-ask-target", ("user", Identity.Entity(ent, EntityManager))), ent, target, PopupType.Medium);
        return true;
    }

    private void OnAccepted(Entity<WGPackComponent> ent, ref WGAskAcceptedEvent args)
    {
        if (args.Alert != ent.Comp.Alert || ent.Comp.Members.ContainsKey(args.Asked))
            return;

        Prune(ent);
        if (ent.Comp.Members.Count >= ent.Comp.MaxMembers)
        {
            _popup.PopupEntity(Loc.GetString("wg-canine-pack-too-late"), args.Asked, args.Asked);
            return;
        }

        ent.Comp.Members[args.Asked] = Identity.Name(args.Asked, EntityManager);
        EnsureComp<WGPackmateComponent>(args.Asked).Packs[ent] = Identity.Name(ent, EntityManager);
        _downed.SetFriends(ent.Owner, ent.Comp.Members.Keys);
        _popup.PopupEntity(Loc.GetString("wg-canine-pack-joined-self", ("target", Identity.Entity(args.Asked, EntityManager))), ent, ent, PopupType.Medium);
        _popup.PopupEntity(Loc.GetString("wg-canine-pack-joined-target", ("user", Identity.Entity(ent, EntityManager))), args.Asked, args.Asked, PopupType.Medium);
    }

    private void ShowPack(Entity<WGPackComponent> ent)
    {
        Prune(ent);
        var names = string.Join(", ", ent.Comp.Members.Values);
        _popup.PopupEntity(names.Length == 0
            ? Loc.GetString("wg-canine-pack-none")
            : Loc.GetString("wg-canine-pack-list", ("names", names)), ent, ent);
    }

    private void LetGo(Entity<WGPackComponent> ent, EntityUid member)
    {
        if (!ent.Comp.Members.TryGetValue(member, out var name))
            return;

        var known = CompOrNull<WGPackmateComponent>(member)?.Packs.GetValueOrDefault(ent.Owner);
        Remove(ent, member);
        _popup.PopupEntity(Loc.GetString("wg-canine-pack-dropped-self", ("name", name)), ent, ent);
        if (known != null)
            _popup.PopupEntity(Loc.GetString("wg-canine-pack-dropped-target", ("name", known)), member, member);
    }

    private void Leave(Entity<WGPackmateComponent> ent, EntityUid pack)
    {
        if (!ent.Comp.Packs.TryGetValue(pack, out var known))
            return;

        if (TryComp<WGPackComponent>(pack, out var comp) && comp.Members.TryGetValue(ent, out var name))
        {
            Remove((pack, comp), ent);
            _popup.PopupEntity(Loc.GetString("wg-canine-pack-left-pack", ("name", name)), pack, pack);
        }
        else
            Forget(pack, ent);

        _popup.PopupEntity(Loc.GetString("wg-canine-pack-left-self", ("name", known)), ent, ent);
    }

    /// <summary>Takes someone out of the pack.</summary>
    public void Remove(Entity<WGPackComponent> ent, EntityUid member)
    {
        ent.Comp.Members.Remove(member);
        Forget(ent, member);
        _downed.SetFriends(ent.Owner, ent.Comp.Members.Keys);
    }

    private void Forget(EntityUid pack, EntityUid member)
    {
        if (!TryComp<WGPackmateComponent>(member, out var mate))
            return;

        mate.Packs.Remove(pack);
        if (mate.Packs.Count == 0)
            RemComp<WGPackmateComponent>(member);
    }

    /// <summary>Makes room for those whose bodies are gone.</summary>
    private void Prune(Entity<WGPackComponent> ent)
    {
        var gone = ent.Comp.Members.Keys.Where(member => TerminatingOrDeleted(member)).ToArray();
        if (gone.Length == 0)
            return;

        foreach (var member in gone)
        {
            ent.Comp.Members.Remove(member);
        }

        _downed.SetFriends(ent.Owner, ent.Comp.Members.Keys);
    }

    private void OnShutdown(Entity<WGPackComponent> ent, ref ComponentShutdown args)
    {
        foreach (var member in ent.Comp.Members.Keys)
        {
            Forget(ent, member);
        }
    }
}

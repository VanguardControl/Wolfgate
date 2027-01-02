using Content.Server._Impstation.Thaven;
using Content.Server.Administration.Managers;
using Content.Server.EUI;
using Content.Shared._Impstation.Thaven.Components;
using Content.Shared.Administration;
using Content.Shared.Verbs;
using Robust.Shared.Player;
using Robust.Shared.Utility;

namespace Content.Server._WG.RaceThaven.Moods;

/// <summary>Lets staff open the Mood editor from a Thaven's right-click menu.</summary>
public sealed partial class WGMoodEditorSystem : EntitySystem
{
    [Dependency] private EuiManager _eui = default!;
    [Dependency] private IAdminManager _admins = default!;
    [Dependency] private ThavenMoodsSystem _moods = default!;

    private static readonly SpriteSpecifier Icon = new SpriteSpecifier.Rsi(new ResPath("/Textures/Interface/Actions/actions_borg.rsi"), "state-laws");

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<ThavenMoodsBoundComponent, GetVerbsEvent<Verb>>(OnGetVerbs);
    }

    private void OnGetVerbs(Entity<ThavenMoodsBoundComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        if (!TryComp<ActorComponent>(args.User, out var actor) || !_admins.HasAdminFlag(actor.PlayerSession, AdminFlags.Moderator))
            return;

        var session = actor.PlayerSession;
        args.Verbs.Add(new Verb
        {
            Text = Loc.GetString("thaven-moods-ui-verb"),
            Category = VerbCategory.Admin,
            Icon = Icon,
            Act = () => OpenEditor(ent, session),
        });
    }

    /// <summary>Opens the editor for someone on staff. The window checks again whether they may.</summary>
    public ThavenMoodsEui OpenEditor(Entity<ThavenMoodsBoundComponent> ent, ICommonSession session)
    {
        var ui = new ThavenMoodsEui(_moods, EntityManager, _admins);
        _eui.OpenEui(ui, session);
        ui.UpdateMoods(ent.Comp, ent.Owner);
        return ui;
    }
}

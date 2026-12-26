using Content.Shared._WG.Srom;
using Content.Shared.Humanoid;
using Content.Shared.Popups;
using Content.Shared.Verbs;

namespace Content.Server._WG.Srom;

public sealed partial class WGSromSystem
{
    private static int Pack(Color color) => color.RByte << 16 | color.GByte << 8 | color.BByte;

    private static Color Tint(int rgb) => new((byte) (rgb >> 16), (byte) (rgb >> 8), (byte) rgb);

    private bool Sharing(Pool pool) =>
        Enabled && !pool.Interrupted && _pools.Contains(pool) && pool.Host.Avatar != null &&
        pool.Guest is { Avatar: not null } guest && Valid(pool.Host) && Valid(guest) &&
        IsSpecies(pool.Host.Body, "Skrell") && Together(pool.Host.Body, guest.Body);

    private bool CanOffer(Pool pool, EntityUid avatar) =>
        !pool.Offered && pool.Guest is { } guest && guest.Avatar == avatar && Sharing(pool) &&
        (IsSpecies(guest.Body, "Skrell") || IsSpecies(guest.Body, "WGMoyo"));

    /// <summary>Snapshot the sleeping guest once. An offering is deliberately outside the saved garden.</summary>
    private void OfferMemory(Pool pool, EntityUid avatar)
    {
        if (!CanOffer(pool, avatar) || pool.Host.Avatar is not { } host || pool.Guest is not { } guest)
            return;
        var appearance = Comp<HumanoidAppearanceComponent>(guest.Body);
        var point = _xform.ToCoordinates(pool.Grid, _xform.GetMapCoordinates(avatar)).Position;
        var x = Math.Clamp((int) MathF.Floor(point.X), -12, 12);
        var y = Math.Clamp((int) MathF.Floor(point.Y) + 1, -9, 9);
        var pearl = IsSpecies(guest.Body, "WGMoyo");
        var gift = pearl ? new Memory(x, y, WGSromBrush.Pearl) :
            new Memory(x, y, WGSromBrush.Bloom, Pack(appearance.SkinColor), Pack(appearance.EyeColor));
        pool.Offered = true;
        pool.Gift = gift;
        pool.Offering = SpawnMemory(pool, gift);
        var message = Loc.GetString(pearl ? "wg-srom-pearl" : "wg-srom-bloom");
        _popup.PopupEntity(message, avatar, avatar, PopupType.Large);
        _popup.PopupEntity(message, host, host, PopupType.Large);
    }

    private void GiftVerbs(Entity<WGSromKeepsakeComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        if (FindAvatar(args.User) is { } pool && pool.Host.Avatar == args.User && pool.Offering == ent.Owner)
            DecisionVerbs(pool, ent.Owner, args);
    }

    /// <summary>Keep the same choice available on the host if the offering overlaps another sprite.</summary>
    private void DecisionVerbs(Pool pool, EntityUid gift, GetVerbsEvent<Verb> args)
    {
        if (pool.PlaceAction == null)
            args.Verbs.Add(new Verb { Text = Loc.GetString("wg-srom-keep"), Act = () => Decide(pool, gift, true) });
        args.Verbs.Add(new Verb { Text = Loc.GetString("wg-srom-release"), Act = () => Decide(pool, gift, false) });
    }

    private void Decide(Pool pool, EntityUid gift, bool keep)
    {
        if (pool.Offering != gift || !Sharing(pool) || pool.Host.Avatar is not { } host)
            return;
        if (!keep)
        {
            ClearOffering(pool);
            return;
        }
        if (pool.Plants.Count >= Limit)
        {
            _popup.PopupEntity(Loc.GetString("wg-srom-full"), host, host);
            return;
        }
        if (pool.PlaceAction == null)
        {
            pool.PlaceAction = _actions.AddAction(host, "WGActionSromKeep");
            _popup.PopupEntity(Loc.GetString("wg-srom-place"), host, host);
        }
    }

    private void ClearOffering(Pool pool)
    {
        if (pool.PlaceAction is { } action)
            _actions.RemoveAction(action);
        if (pool.Offering is { } offering)
            QueueDel(offering);
        pool.Offering = null;
        pool.Gift = null;
        pool.PlaceAction = null;
    }

    /// <summary>Only the host's placement commits a gift, and only on free water.</summary>
    private bool PlaceMemory(Pool pool, EntityUid host, Vector2i point)
    {
        if (pool.PlaceAction == null || pool.Gift is not { } gift || !Sharing(pool))
            return false;
        if (pool.Plants.ContainsKey(point))
        {
            _popup.PopupEntity(Loc.GetString("wg-srom-occupied"), host, host);
            return false;
        }
        Plant(pool, gift with { X = point.X, Y = point.Y });
        ClearOffering(pool);
        return true;
    }

    private EntityUid SpawnMemory(Pool pool, Memory memory)
    {
        var id = memory.Kind switch
        {
            WGSromBrush.Lotus => "WGSromLotus",
            WGSromBrush.Willow => "WGSromWillow",
            WGSromBrush.Lantern => "WGSromLantern",
            WGSromBrush.Pearl => "WGSromPearl",
            WGSromBrush.Bloom => "WGSromBloom",
            _ => throw new ArgumentOutOfRangeException(nameof(memory)),
        };
        var entity = SpawnAttachedTo(id, At(pool, memory.X, memory.Y));
        if (memory.Petals is { } petals && memory.Heart is { } heart)
        {
            _appearance.SetData(entity, WGSromVisual.Petals, Tint(petals));
            _appearance.SetData(entity, WGSromVisual.Heart, Tint(heart));
        }
        return entity;
    }

    /// <summary>Only the local ripples fall still. The garden remains unchanged on disk.</summary>
    private void StillWater(Pool pool)
    {
        if (pool.Host.Avatar is not { } host)
            return;
        var here = _xform.GetMapCoordinates(host);
        foreach (var (entity, record) in pool.Plants.Values)
        {
            if (record.Kind != WGSromBrush.Pearl || TerminatingOrDeleted(entity))
                continue;
            var close = here.InRange(_xform.GetMapCoordinates(entity), 2f);
            if (!_appearance.TryGetData<bool>(entity, WGSromVisual.Still, out var still) || still != close)
                _appearance.SetData(entity, WGSromVisual.Still, close);
        }
    }
}

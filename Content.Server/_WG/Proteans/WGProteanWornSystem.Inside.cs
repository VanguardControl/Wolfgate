using Content.Server.Chat.Managers;
using Content.Server.Chat.Systems;
using Content.Shared._Starlight.CollectiveMind;
using Content.Shared._WG.Proteans;
using Content.Shared.Chat;
using Content.Shared.Database;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Server._WG.Proteans;

/// <summary>
/// The private line between a worn Protean and its host, open for as long as it is worn. Both type it as a collective
/// mind message (<c>+</c>); while the Protean drives, whatever the host's player says or whispers inside goes down it too,
/// as they have no other voice. Nobody else hears it, ghosts and admins included; the admin log keeps it as chat.
/// </summary>
public sealed partial class WGProteanWornSystem
{
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private CollectiveMindUpdateSystem _minds = default!;
    [Dependency] private IChatManager _chatManager = default!;
    [Dependency] private IPrototypeManager _proto = default!;

    /// <summary>Gives both ends the line, over any collective mind they have, and tells them how to use it.</summary>
    private void OpenInsideLine(Entity<WGProteanWornComponent> protean, WGProteanHostComponent hosted, ProtoId<CollectiveMindPrototype> channel)
    {
        var host = protean.Comp.Host;
        OpenLineEnd(protean, protean.Comp.Line, channel);
        OpenLineEnd(host, hosted.Line, channel);
        Hint(_seats.Seat(protean), "wg-protean-inside-hint-worn-protean");
        Hint(_seats.Seat(host), "wg-protean-inside-hint-worn-host");
    }

    private void OpenLineEnd(EntityUid body, WGProteanLine line, ProtoId<CollectiveMindPrototype> channel)
    {
        line.AddedMind = !TryComp(body, out CollectiveMindComponent? mind);
        line.OldMind = mind?.DefaultChannel;
        line.Channel = channel;
        _minds.AddCollectiveMind(body, channel, true);
        ShowPetLine(body);
    }

    /// <summary>Closes one end, giving back the collective mind the body had before unless another has taken it since.</summary>
    private void CloseInsideLine(EntityUid body, WGProteanLine line)
    {
        if (line.Channel is not { } channel)
            return;

        line.Channel = null;
        if (TerminatingOrDeleted(body))
            return;

        ShowPetLine(body);
        if (!TryComp(body, out CollectiveMindComponent? mind))
            return;

        _minds.RemoveCollectiveMind((body, mind), channel);
        if (line.AddedMind && mind.Channels.Count == 0)
        {
            RemComp<CollectiveMindComponent>(body);
            return;
        }

        if (mind.DefaultChannel != null)
            return;

        mind.DefaultChannel = line.OldMind;
        Dirty(body, mind);
    }

    /// <summary>A pet its Protean's player is focused on has the line while that Protean has it.</summary>
    public void ShowPetLine(EntityUid protean)
    {
        if (!TryComp(protean, out WGProteanPetsComponent? pets) || pets.Pet is not { } pet || TerminatingOrDeleted(pet))
            return;

        var line = CompOrNull<WGProteanWornComponent>(protean)?.Line ?? CompOrNull<WGProteanHostComponent>(protean)?.Line;
        if (line?.Channel is { } channel && _seats.FocusedPet(protean) == pet)
            _minds.AddCollectiveMind(pet, channel, true);
        else
            RemComp<CollectiveMindComponent>(pet);
    }

    /// <summary>Tells the host waiting inside and the Protean driving them how to use the line.</summary>
    private void TellInsideLine(Entity<WGProteanControlledComponent> ent)
    {
        if (ent.Comp.Passenger is not { } passenger)
            return;

        Hint(passenger, "wg-protean-inside-hint-host");
        Hint(ent, "wg-protean-inside-hint-protean");
    }

    private void Hint(EntityUid body, LocId line)
    {
        if (_players.TryGetSessionByEntity(body, out var session))
            _chatManager.DispatchServerMessage(session, Loc.GetString(line), suppressLog: true);
    }

    /// <summary>
    /// Who is speaking down the line from this body, in which host, and the body the other is in, if there is one. A
    /// player in their sludge pet speaks as its Protean.
    /// </summary>
    private (EntityUid Speaker, EntityUid Host, EntityUid? Listener)? InsidePair(EntityUid source)
    {
        if (TryComp(source, out WGProteanPassengerComponent? passenger))
            return HasComp<WGProteanControlledComponent>(passenger.Host) ? (passenger.Host, passenger.Host, passenger.Host) : null;

        var body = TryComp(source, out WGProteanPetComponent? pet) ? pet.Protean : source;
        if (TryComp(body, out WGProteanControlledComponent? driven))
        {
            return source == body
                ? (driven.Protean, body, driven.Passenger ?? _seats.FocusedPet(body))
                : (body, body, body);
        }

        // A dead host that nobody drives has nothing to say.
        if (TryComp(body, out WGProteanHostComponent? hosted))
            return _mobState.IsDead(body) ? null : (body, body, _seats.Seat(hosted.Protean));

        if (TryComp(body, out WGProteanWornComponent? worn))
            return (body, worn.Host, _mobState.IsDead(worn.Host) ? null : _seats.Seat(worn.Host));

        return null;
    }

    /// <summary>
    /// Sends a chat message down the private line if it belongs there: anything a passenger says, or a collective mind
    /// message for the line from either end. Returns true when the message was dealt with, so it goes no further; called
    /// by the chat system after its own rate and length limits.
    /// </summary>
    public bool TrySendInside(EntityUid source, string message, InGameICChatType type)
    {
        if (HasComp<WGProteanPassengerComponent>(source) ? type == InGameICChatType.Emote : type != InGameICChatType.CollectiveMind)
            return false;

        if (InsidePair(source) is not { } pair)
            return false;

        var driven = CompOrNull<WGProteanControlledComponent>(pair.Host);
        var protean = driven?.Protean ?? CompOrNull<WGProteanHostComponent>(pair.Host)?.Protean;
        if (!TryComp(protean, out WGProteanWearableComponent? wearable))
            return false;

        if (type == InGameICChatType.CollectiveMind)
        {
            // Typed in the channel selector it has no prefix.
            if (!message.StartsWith(SharedChatSystem.CollectiveMindPrefix))
                message = $"{SharedChatSystem.CollectiveMindPrefix} {message}";
            if (!_chat.TryProccessCollectiveMindMessage(source, message, out message, out var channel, quiet: true)
                || channel?.ID != wearable.InsideLine.Id)
                return false;
        }

        message = FormattedMessage.RemoveMarkupPermissive(_chat.SanitizeMessageReplaceWords(message.Trim()));
        if (string.IsNullOrWhiteSpace(message))
            return true;

        if (pair.Listener is not { } other || !_players.TryGetSessionByEntity(other, out var listener))
        {
            _popup.PopupEntity(Loc.GetString("wg-protean-inside-nobody"), source, source);
            return true;
        }

        // The voice around the listener is whoever holds them: the Protean, or a Protean host its rider sits in.
        var around = pair.Speaker == protean;
        if (driven == null && IsProteanHost(pair.Host))
            around = !around;

        var wrapped = Loc.GetString(around ? "wg-protean-inside-wrap-protean" : "wg-protean-inside-wrap-host",
            ("name", FormattedMessage.EscapeText(Name(pair.Speaker))),
            ("message", ChatSystem.WgSafeSpeech(message)));
        var colour = _proto.Index(wearable.InsideLine).Color;
        _players.TryGetSessionByEntity(source, out var sender);
        foreach (var session in new[] { sender, listener })
        {
            if (session != null)
                _chatManager.ChatMessageToOne(ChatChannel.CollectiveMind, message, wrapped, source, false, session.Channel, colour, author: sender?.UserId);
        }

        _adminLog.Add(LogType.Chat, LogImpact.Low,
            $"Protean private line from {ToPrettyString(source):user} to {ToPrettyString(other):target} in {ToPrettyString(pair.Host):host}: {message}");
        return true;
    }
}

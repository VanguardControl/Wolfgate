using System.IO;
using System.Text;
using Content.Shared._WG.Feedback;
using Robust.Shared.ContentPack;
using Robust.Shared.Utility;

namespace Content.Client._WG.Feedback;

// The form the player is writing in: when it was opened, which the server is told, and the copy on the player's disk that
// brings it back after a crash, a lost connection or a closed window. The copy goes once the server has the report.
public sealed partial class FeedbackUIController
{
    private static readonly ResPath DraftFolder = new("/Feedback");
    private static readonly TimeSpan DraftInterval = TimeSpan.FromSeconds(2);

    [Dependency] private IResourceManager _resources = default!;

    private Guid _moment;
    private DateTime _opened;
    private Guid _key;

    // One for each server and account, set when the form opens: the channel is gone by the time a lost connection closes it.
    private ResPath? _draftPath;
    // What is on the disk.
    private FeedbackDraft? _draft;
    private TimeSpan _nextDraft;
    // The form as it was sent, until the server answers.
    private FeedbackForm? _sent;

    /// <summary>Takes up the form the player hadn't sent, or begins a new one.</summary>
    private void BeginForm()
    {
        _draftPath = DraftPath();
        _draft = ReadDraft();
        _key = _draft?.Key ?? Guid.NewGuid();

        // Soon after, it is still about the same moment, and the server has that yet.
        var now = _log.Now;
        if (_draft is { } draft && draft.Opened <= now && now - draft.Opened < FeedbackRules.MomentHold)
        {
            _moment = draft.Moment;
            _opened = draft.Opened;
            _feedback?.Open(_moment);
            return;
        }

        BeginMoment();
    }

    private void BeginMoment()
    {
        _moment = Guid.NewGuid();
        _opened = _log.Now;
        _feedback?.Open(_moment);
    }

    /// <summary>The player threw away what they had written: the open form is a new one.</summary>
    private void OnDraftDiscarded()
    {
        ClearForm();
        _key = Guid.NewGuid();
    }

    /// <summary>The server has the report. What the player wrote since it was sent stays, as a report of its own.</summary>
    private void OnStored()
    {
        var form = _window?.Read() ?? _draft?.Form;
        _key = Guid.NewGuid();
        if (form == _sent)
            ClearForm();
        else
            KeepDraft();

        _sent = null;
    }

    private void ClearForm()
    {
        DeleteDraft();
        if (_window == null)
            return;

        _window.Clear();
        _info = GatherInfo();
        BeginMoment();
    }

    /// <summary>Puts the form on the player's disk if it changed, or takes it off when nothing is written in it.</summary>
    private void KeepDraft()
    {
        if (_window == null || _draftPath is not { } path)
            return;

        var form = _window.Read();
        if (!form.HasText)
        {
            if (_draft != null)
                DeleteDraft();
            return;
        }

        var draft = new FeedbackDraft(form, _moment, _opened, _key);
        if (draft == _draft)
            return;

        _draft = draft;
        try
        {
            // Written beside the old one first, so that a crash in between leaves one of them whole.
            var fresh = Fresh(path);
            _resources.UserData.CreateDir(DraftFolder);
            using (var writer = _resources.UserData.OpenWriteText(fresh))
            {
                writer.Write(draft.Encode());
            }

            if (_resources.UserData.Exists(path))
                _resources.UserData.Delete(path);
            _resources.UserData.Rename(fresh, path);
        }
        catch (Exception e)
        {
            WarnDraft("keep", e);
        }
    }

    private FeedbackDraft? ReadDraft()
    {
        if (_draftPath is not { } path)
            return null;

        try
        {
            if (!_resources.UserData.Exists(path))
                path = Fresh(path);
            if (!_resources.UserData.Exists(path))
                return null;

            FeedbackDraft? draft = null;
            using (var stream = _resources.UserData.OpenRead(path))
            {
                if (stream.Length <= FeedbackDraft.MaxBytes)
                {
                    using var reader = new StreamReader(stream);
                    draft = FeedbackDraft.Decode(reader.ReadToEnd());
                }
            }

            if (draft == null)
                _resources.UserData.Delete(path);
            return draft;
        }
        catch (Exception e)
        {
            WarnDraft("read", e);
            return null;
        }
    }

    private void DeleteDraft()
    {
        _draft = null;
        if (_draftPath is not { } path)
            return;

        try
        {
            foreach (var file in new[] { path, Fresh(path) })
            {
                if (_resources.UserData.Exists(file))
                    _resources.UserData.Delete(file);
            }
        }
        catch (Exception e)
        {
            WarnDraft("delete", e);
        }
    }

    /// <summary>Where a draft is written before it takes the place of the last one.</summary>
    private static ResPath Fresh(ResPath path)
    {
        return path.WithExtension("new");
    }

    private void WarnDraft(string what, Exception e)
    {
        // The message can hold the path of the player's folder, and this line goes into their reports.
        _sawmill.Warning($"Could not {what} the draft of a report: {e.GetType().Name}");
    }

    private ResPath? DraftPath()
    {
        if (_net.ServerChannel is not { } channel)
            return null;

        var name = new StringBuilder("draft-");
        foreach (var letter in $"{channel.RemoteEndPoint}-{channel.UserId.UserId}")
        {
            name.Append(char.IsAsciiLetterOrDigit(letter) ? letter : '-');
        }

        return DraftFolder / name.Append(".txt").ToString();
    }
}

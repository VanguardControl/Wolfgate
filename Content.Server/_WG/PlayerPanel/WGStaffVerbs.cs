using System.Globalization;
using Content.Shared.Verbs;

namespace Content.Server._WG.PlayerPanel;

/// <summary>Raised on the server when a verb from one of the staff's categories runs.</summary>
public sealed class WGStaffVerbEvent(EntityUid user, EntityUid target, Verb verb) : EntityEventArgs
{
    public readonly EntityUid User = user;
    public readonly EntityUid Target = target;
    public readonly Verb Verb = verb;
}

/// <summary>Which verbs are staff's, and what they are called.</summary>
public static class WGStaffVerbs
{
    /// <summary>The staff categories, in the order the Tools tab lists them.</summary>
    public static readonly VerbCategory[] Categories =
        { VerbCategory.Admin, VerbCategory.Tricks, VerbCategory.Antag, VerbCategory.Smite, VerbCategory.Debug };

    /// <summary>The staff category a verb belongs to, through any category it is nested in; null for everybody's verbs.</summary>
    public static VerbCategory? CategoryOf(Verb verb)
    {
        for (var category = verb.Category; category != null; category = category.Parent)
        {
            if (Array.IndexOf(Categories, category) >= 0)
                return category;
        }

        return null;
    }

    /// <summary>
    /// A verb's name in Title Case. Smites are written in lower case for the console, and a few have the key of their
    /// name in its place.
    /// </summary>
    public static string NameOf(Verb verb)
    {
        var name = IoCManager.Resolve<ILocalizationManager>().TryGetString(verb.Text, out var found) ? found : verb.Text;
        return name.Length > 0 && !char.IsUpper(name[0]) ? CultureInfo.InvariantCulture.TextInfo.ToTitleCase(name) : name;
    }

    /// <summary>Whether a verb hurts or can't be taken back, so it asks first.</summary>
    public static bool Warns(Verb verb)
    {
        return verb.ConfirmationPopup || CategoryOf(verb) == VerbCategory.Smite;
    }
}

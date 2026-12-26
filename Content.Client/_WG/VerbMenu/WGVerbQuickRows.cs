using System.Text;

namespace Content.Client._WG.VerbMenu;

/// <summary>
/// The quick rows a player changed, as saved in a cvar: <c>WGVerbTargetPerson=e:WGVerbExamine|v:Verb::Pat;...</c>. The part
/// in front is the ID of a wgVerbTarget, then one key for each button, see <see cref="WGVerbMenuSystem.KeyOf"/>.
/// </summary>
public static class WGVerbQuickRows
{
    public static Dictionary<string, List<string>> Read(string saved)
    {
        var rows = new Dictionary<string, List<string>>();
        foreach (var part in saved.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var split = part.IndexOf('=');
            if (split <= 0)
                continue;

            var keys = new List<string>();
            foreach (var key in part.Substring(split + 1).Split('|', StringSplitOptions.RemoveEmptyEntries))
            {
                keys.Add(key);
            }

            if (keys.Count > 0)
                rows[part.Substring(0, split)] = keys;
        }

        return rows;
    }

    public static string Write(Dictionary<string, List<string>> rows)
    {
        var text = new StringBuilder();
        foreach (var (target, keys) in rows)
        {
            if (keys.Count == 0)
                continue;

            if (text.Length > 0)
                text.Append(';');

            text.Append(target).Append('=');
            for (var i = 0; i < keys.Count; i++)
            {
                if (i > 0)
                    text.Append('|');
                text.Append(keys[i]);
            }
        }

        return text.ToString();
    }

    /// <summary>Makes a verb's text safe to stand in a key.</summary>
    public static string Escape(string text)
    {
        return text.Replace("%", "%25").Replace(";", "%3B").Replace("|", "%7C").Replace("=", "%3D").Replace(":", "%3A");
    }

    public static string Unescape(string text)
    {
        return text.Replace("%3A", ":").Replace("%3D", "=").Replace("%7C", "|").Replace("%3B", ";").Replace("%25", "%");
    }
}

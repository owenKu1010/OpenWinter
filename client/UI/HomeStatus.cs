using System.Text.Json;
using OpenWinter.Net;

namespace OpenWinter.Client.UI;

/// <summary>
/// The player's home as the server last told it (<c>home-state</c>: owned, inside, visiting, offered, access, style,
/// styles; OpenWinter.Game.Rules.ForkHomes). The character windows' Home button (modern and classic, the K line's ask
/// of 12-04: a door that stays, as the radial ring's slot is taken by control, a familiar or a shape) reads it:
/// no home → "Claim my home", a home elsewhere → "Go Home", at home or a guest → "Leave Home". The radial menu parses
/// the same notify and can read it from here.
/// </summary>
public readonly record struct HomeStatus(bool Owned, bool Inside, bool Visiting, bool Offered, int Access, string Style, IReadOnlyList<string> Styles)
{
    /// <summary>The state in a <c>home-state</c> notify for <paramref name="controlled"/>, or null for any other notify.</summary>
    public static HomeStatus? Of(NotifyMessage m, uint controlled)
    {
        if (m.Kind != "home-state" || m.Subject != controlled) return null;
        using var doc = JsonDocument.Parse(m.Json);
        var d = doc.RootElement;
        if (d.ValueKind != JsonValueKind.Object) return new HomeStatus(false, false, false, false, 0, "", []);
        bool B(string name) => d.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;
        var styles = new List<string>();
        if (d.TryGetProperty("styles", out var list) && list.ValueKind == JsonValueKind.Array)
            foreach (var one in list.EnumerateArray())
                if (one.ValueKind == JsonValueKind.String && one.GetString() is { Length: > 0 } name) styles.Add(name);
        int access = d.TryGetProperty("access", out var a) && a.TryGetInt32(out int level) ? level : 0;
        string style = d.TryGetProperty("style", out var s) && s.ValueKind == JsonValueKind.String ? s.GetString() ?? "" : "";
        return new HomeStatus(B("owned"), B("inside"), B("visiting"), B("offered"), access, style, styles);
    }

    /// <summary>In a home now, the player's own or as a guest: the button leaves.</summary>
    public bool Away => Inside || Visiting;

    /// <summary>The button's words (localised by the caller's UiLanguage).</summary>
    public string Label => Away ? "Leave Home" : Owned ? "Go Home" : "Claim my home";

    public string Tooltip => Away ? "Back to where you came in."
        : Owned ? "Go to your home." : "Claim a home of your own and go there.";

    /// <summary>What the button asks of the server: leave, or go in (claiming one first when there is none).</summary>
    public void Act(Gameplay.ClientSession session) => session.Request(Away ? "home-leave" : "home-enter");
}

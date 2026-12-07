using System.Text.Json;
using OpenWinter.Client.Gameplay;
using OpenWinter.Net;

namespace OpenWinter.Client.UI;

/// <summary>
/// What this game plays (request 414): the classic rules or the tabletop ones, which version of each replaced system
/// (ForkSystems), the character's own record of each, its templates and its level adjustment. From the server's
/// <c>rules-info</c> notify; <see cref="Current"/> is null until one came, and then the PRC options handbook doesn't
/// tell the two sides apart.
/// </summary>
public sealed record RulesInfo(bool Classic, IReadOnlyList<RulesInfo.Sys> Systems, IReadOnlyList<RulesInfo.Tmpl> Templates, int La, bool PnpLa)
{
    public sealed record Sys(string Code, string Name, string Desc, bool On, bool Locked, bool? Record);
    public sealed record Tmpl(string Label, string Name, int La);
    /// <summary>One of every template (F8-81): Kind 1 inherited, 2 acquired, 3 by events; From, the templates whose blow (Hit) passes
    /// it on; Can, the server's ForkTemplates.CanTake answer for this character (1 yes, -2 has it, -3 conflicts, -4 race, -7 alignment).</summary>
    public sealed record Cat(string Label, string Name, int Kind, int La, IReadOnlyList<string> From, string Hit, int Can, string Category = "", bool Partial = false);

    /// <summary>Every template and how it is gained, while the tabletop templates are played (else empty).</summary>
    public IReadOnlyList<Cat> Catalog { get; init; } = [];
    /// <summary>F8-82: players may take templates from the handbook's list; and this player may switch that (single player or a DM, the module leaving it open).</summary>
    public bool FreePick { get; init; }
    public bool CanSetFree { get; init; }

    /// <summary>The server runs the Curio Bazaar (request 435): the handbook's shop card opens it.</summary>
    public bool Bazaar { get; init; }
    /// <summary>The server runs graft workshops (request 468): the handbook's Graft Workshop card lists the grafters.</summary>
    public bool GraftShops { get; init; }

    /// <summary>The level-adjustment buy-off (K3, system LABUYOFF; Unearthed Arcana): la.buyoff, null while PRC8's page does it.
    /// La, what may be bought off now; Bought, times so far; ClassLevels, the class levels that count (racial hit dice don't);
    /// Needed, the class levels the next one asks; Cost, its experience; Why, "" (may buy now), none, levels or xp.</summary>
    public sealed record Buyoff(int La, int Bought, int ClassLevels, int Needed, int Cost, string Why);
    public Buyoff? LaBuyoff { get; init; }

    /// <summary>The handbook cards the server runs a script of its own for (request 679, fork_handbook.2da): the card sends
    /// handbook-card {card} instead of picking PRC8's option. Empty on a server without it.</summary>
    public IReadOnlyList<int> HandbookCards { get; init; } = [];

    public static RulesInfo? Current { get; private set; }
    public static event Action? Changed;

    public static void Watch(ClientSession session) => session.NotifyReceived += m =>
    {
        if (m.Kind != "rules-info" || m.Subject != session.ControlledId) return;
        Current = Parse(m.Json);
        Changed?.Invoke();
    };

    /// <summary>Whether the new version of a system is played (never under the classic rules).</summary>
    public bool On(string code) => !Classic && Systems.Any(s => s.On && s.Code.Equals(code, StringComparison.OrdinalIgnoreCase));

    public static RulesInfo? Parse(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var d = doc.RootElement;
            static string S(JsonElement e, string n) => e.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
            static bool B(JsonElement e, string n) => e.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.True;
            static int I(JsonElement e, string n) => e.TryGetProperty(n, out var v) && v.TryGetInt32(out int i) ? i : 0;
            var systems = new List<Sys>();
            if (d.TryGetProperty("systems", out var list) && list.ValueKind == JsonValueKind.Array)
                foreach (var s in list.EnumerateArray())
                    systems.Add(new Sys(S(s, "code").ToUpperInvariant(), S(s, "name"), S(s, "desc"), B(s, "on"), B(s, "locked"),
                        s.TryGetProperty("record", out var r) ? r.ValueKind switch { JsonValueKind.True => true, JsonValueKind.False => false, _ => null } : null));
            var templates = new List<Tmpl>();
            if (d.TryGetProperty("templates", out var tl) && tl.ValueKind == JsonValueKind.Array)
                foreach (var t in tl.EnumerateArray())
                    templates.Add(new Tmpl(S(t, "label"), S(t, "name"), I(t, "la")));
            var catalog = new List<Cat>();
            if (d.TryGetProperty("catalog", out var cl) && cl.ValueKind == JsonValueKind.Array)
                foreach (var t in cl.EnumerateArray())
                    catalog.Add(new Cat(S(t, "label"), S(t, "name"), I(t, "kind"), I(t, "la"),
                        t.TryGetProperty("from", out var f) && f.ValueKind == JsonValueKind.Array ? f.EnumerateArray().Select(x => x.GetString() ?? "").ToList() : [],
                        S(t, "hit"), I(t, "can"), S(t, "category"), B(t, "partial")));
            int la = 0; bool pnpLa = false;
            Buyoff? buyoff = null;
            if (d.TryGetProperty("la", out var l) && l.ValueKind == JsonValueKind.Object)
            {
                la = I(l, "total"); pnpLa = B(l, "pnp");
                if (l.TryGetProperty("buyoff", out var b) && b.ValueKind == JsonValueKind.Object)
                    buyoff = new Buyoff(I(b, "la"), I(b, "bought"), I(b, "classLevels"), I(b, "needed"), I(b, "cost"), S(b, "why"));
            }
            var cards = new List<int>();
            if (d.TryGetProperty("handbookCards", out var hc) && hc.ValueKind == JsonValueKind.Array)
                foreach (var c in hc.EnumerateArray()) if (c.TryGetInt32(out int n)) cards.Add(n);
            return new RulesInfo(B(d, "classic"), systems, templates, la, pnpLa) { Bazaar = B(d, "bazaar"), GraftShops = B(d, "graftShops"), Catalog = catalog, FreePick = B(d, "freePick"), CanSetFree = B(d, "canSetFree"), LaBuyoff = buyoff, HandbookCards = cards };
        }
        catch (JsonException) { return null; }
    }
}

using System.Text.Json;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Requests;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Tells a player's client which rules this game really plays (request 414): the "rules-info" notify, to that player only
/// (subject: the character). It is sent when the player is first seen, when the character enters another area, on the
/// "rules-info" request (PrcRites answers the "prc-options" request with it too), and whenever the content changed (checked
/// about once a second). Texts are English keys the client translates (cn.tsv), as the class panel's are.
/// </summary>
public sealed class ForkRulesInfo : IWorldSystem
{
    public const string NotifyKind = "rules-info";
    const float Interval = 1f;
    readonly World _world;
    readonly Dictionary<uint, (string Json, uint Area)> _sent = new();
    float _timer;

    public ForkRulesInfo(World world) { _world = world; }

    public int Order => 104;

    /// <summary>The notify's data: classic, systems, templates, la.</summary>
    public static object Describe(World w, Creature c)
    {
        var systems = ForkSystems.All(w).Select(s => new
        {
            code = s.Code,
            name = s.Name,
            desc = s.Description,
            on = ForkSystems.On(w, s.Code),
            locked = w.SystemsLocked || w.SystemFixedByModule(s.Code),
            record = ForkSystems.Record(c, s.Code),
        }).ToList();
        var templates = ForkTemplates.Of(c).Select(l =>
        {
            int row = ForkTemplates.Row(w, l);
            return new { label = l, name = row >= 0 ? ForkTemplates.Name(w, row) : l, la = ForkTemplates.LA(w, row) };
        }).ToList();
        return new
        {
            classic = !Combat.ForkClassRules.Pnp(w),
            bazaar = Inventory.ForkBazaar.Available(w),
            graftShops = ForkGraftWorkshop.Available(w),
            matmode = ForkMaterials.Mode(w),
            canSetMatmode = ForkMaterials.CanSet(w, c),
            systems,
            templates,
            catalog = ForkTemplates.Catalog(w, c),   // F8-81: the handbook's template list
            freePick = ForkTemplates.FreePick(w), canSetFree = ForkTemplates.On(w) && ForkTemplates.CanSetFree(w, c),   // F8-82: the host switch
            handbookCards = ForkHandbook.Cards(w),
            la = new
            {
                total = ForkTemplates.TotalLA(w, c), pnp = ForkLevelAdjustment.UsesPnp(w, c.Race),
                buyoff = ForkLaBuyoff.Describe(w, c),   // asked with the request la-buyoff
            },
        };
    }

    internal void Send(Creature pc, bool always)
    {
        var data = Describe(_world, pc);
        string json = JsonSerializer.Serialize(data);
        if (!always && _sent.TryGetValue(pc.Id, out var was) && was.Json == json && was.Area == (pc.Area?.Id ?? 0)) return;
        _sent[pc.Id] = (json, pc.Area?.Id ?? 0);
        _world.Output?.Notify(NotifyKind, pc, data, pc);
    }

    public void Step(float dt)
    {
        _timer -= dt;
        if (_timer > 0 || _world.Output == null) return;
        _timer = Interval;
        var live = new HashSet<uint>();
        foreach (var pc in _world.ConnectedPCs.ToList())
        {
            if (pc.IsDestroyed || pc.IsDMAvatar || !pc.HasPlayer) continue;
            live.Add(pc.Id);
            Send(pc, false);
        }
        foreach (var id in _sent.Keys.ToList()) if (!live.Contains(id)) _sent.Remove(id);
    }

    [ClientRequest(NotifyKind)]
    static void Ask(Request r) => r.World.System<ForkRulesInfo>().Send(r.Player, true);

}

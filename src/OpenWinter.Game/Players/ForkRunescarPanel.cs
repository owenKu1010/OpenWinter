using OpenWinter.Game.Objects;
using OpenWinter.Game.Requests;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Spells;

namespace OpenWinter.Game.Players;

/// <summary>
/// What a client needs to draw the runescar window (<see cref="ForkRunescars"/>). Nothing here changes a rule.
/// <para>
/// "runescar-state" is answered with a "runescar-state" notify (docs/NOTIFY.md). "runescar-scribe" {place, spell,
/// casterLevel} scribes; "runescar-use" {place, form, item} sets a scar off through the place's feat, so it takes the
/// action it takes from the radial; "runescar-preset" {op: "save" | "scribe" | "clear"}. Each is answered with
/// "runescar-result" {op, code, place} (code: the number of <see cref="ForkRunescars.Error"/>, 0 done; text: the
/// English sentence) and a fresh state; the release itself, when the queued action runs, answers once more with op
/// "release".
/// </para>
/// </summary>
public sealed class ForkRunescarPanel : IWorldSystem
{
    public const string Group = "runescar", GroupName = "Runescars", OpenAct = "runescar-open";

    readonly World _world;
    bool _added;

    public ForkRunescarPanel(World world) { _world = world; }

    public int Order => 103;

    public void Step(float dt)
    {
        if (_added) return;
        _added = true;
        var status = _world.System<ForkStatus>();
        status.Add(Rows);
        status.OnAction(OpenAct, (pc, _, _) => Open(_world, pc));
    }

    /// <summary>The class panel's one row: a button that opens the runescar window.</summary>
    public static IEnumerable<StatusRow> Rows(World w, Creature pc)
    {
        if (!ForkRunescars.Enabled(w) || !ForkRunescars.CanScribe(w, pc)) return [];
        return [new StatusRow { Id = "runescar/open", Group = Group, GroupName = GroupName, Kind = StatusKind.Action, Icon = "runescar", Title = "Open the runescars", Act = OpenAct }];
    }

    public static void Open(World w, Creature pc)
    {
        w.Output?.Notify("runescar-panel", pc, new { }, pc);
        Send(w, pc);
    }

    static void Send(World w, Creature pc) => w.Output?.Notify("runescar-state", pc, State(w, pc), pc);

    /// <summary>What the place's feat did once its action ran: "runescar-result" with op "release", and a fresh state.</summary>
    public static void Released(World w, Creature pc, ForkRunescars.Error error, int place)
    {
        w.Output?.Notify("runescar-result", pc, new { op = "release", code = (int)error, place, text = ForkRunescars.Text(error) }, pc);
        Send(w, pc);
    }

    /// <summary>The weapons the character carries, for the scars that go onto one.</summary>
    static object[] Weapons(World w, Creature c) => w.Inventory.AllItems(c)
        .Where(i => !i.IsDestroyed && w.Inventory.Rules.IsWeapon(i.BaseItem))
        .Select(i => (object)new
        {
            item = i.Id,
            resref = i.ResRef,
            name = i.Name.Resolve(w.Resources.Talk),
            equipped = c.Equipment.ContainsValue(i),
        }).ToArray();

    static string Name(World w, int spell) => Progression.ProgressionRules.SpellName(w, spell);

    /// <summary>What the "runescar-state" notify carries.</summary>
    public static object State(World w, Creature c)
    {
        bool enabled = ForkRunescars.Enabled(w) && ForkRunescars.CanScribe(w, c);
        int level = ForkRunescars.Level(c);
        int wisdom = CreatureRules.AbilityScore(w, c, NwRules.AbilityWis);
        return new
        {
            enabled,
            level,
            gold = c.Gold,
            xpSpare = Math.Max(0, c.Experience - ItemCrafting.XpFloor(w, c)),
            weapons = enabled ? Weapons(w, c) : [],
            places = enabled ? Enumerable.Range(1, ForkRunescars.Places).Select(place =>
            {
                var scar = ForkRunescars.Scar(c, place);
                var preset = ForkRunescars.Preset(c, place);
                return new
                {
                    place,
                    name = ForkRunescars.Place[place - 1].Name,
                    feat = ForkRunescars.Place[place - 1].Feat,
                    spell = scar?.Spell ?? -1,
                    spellName = scar is { } s ? Name(w, s.Spell) : "",
                    casterLevel = scar?.CasterLevel ?? 0,
                    forms = scar is { } f ? ForkRunescars.Forms(w, f.Spell).Select(x => new { spell = x, name = Name(w, x) }).ToArray() : [],
                    weapon = scar is { } n && ForkRunescars.NeedsWeapon(n.Spell),
                    presetSpell = preset?.Spell ?? -1,
                    presetName = preset is { } p ? Name(w, p.Spell) : "",
                    presetCasterLevel = preset?.CasterLevel ?? 0,
                };
            }).ToArray() : [],
            tiers = enabled ? Enumerable.Range(1, ForkRunescars.Tiers).Select(tier => new
            {
                tier,
                perDay = ForkRunescars.UsesPerDay(level, tier),
                left = ForkRunescars.UsesLeft(c, tier),
                wisdomOk = wisdom >= 10 + tier,
                minCasterLevel = ForkRunescars.MinCasterLevel(tier),
                maxCasterLevel = level,
                spells = ForkRunescars.ListOf(w, tier).Select(x => new { spell = x, name = Name(w, x) }).ToArray(),
            }).ToArray() : [],
        };
    }

    static void Answer(Request r, string op, ForkRunescars.Error error, int place)
    {
        r.World.Output?.Notify("runescar-result", r.Player,
            new { op, code = (int)error, place, text = ForkRunescars.Text(error) }, r.Player);
        Send(r.World, r.Player);
    }

    [ClientRequest("runescar-state")]
    static void OnState(Request r) => Send(r.World, r.Player);

    [ClientRequest("runescar-scribe")]
    static void OnScribe(Request r)
    {
        int place = r.Int("place");
        Answer(r, "scribe", ForkRunescars.Scribe(r.World, r.Player, place, r.Int("spell"), r.Int("casterLevel")), place);
    }

    [ClientRequest("runescar-use")]
    static void OnUse(Request r) => Use(r.World, r.Player, r.Int("place"), r.Int("form"), r.Obj<Item>("item")?.Id ?? 0,
        (error, place) => Answer(r, "use", error, place));

    /// <summary>Queues the place's feat with the form and item picked; the scar goes off when that action does.</summary>
    public static void Use(World w, Creature c, int place, int form, uint item, Action<ForkRunescars.Error, int>? answer = null)
    {
        var picked = item == 0 ? null : w.Get<Item>(item);
        var error = ForkRunescars.CheckUse(w, c, place, form, picked, out _, out _);
        if (error == ForkRunescars.Error.None && c.IsDead) error = ForkRunescars.Error.NotScribe;
        if (error == ForkRunescars.Error.None)
        {
            var (_, feat, spell) = ForkRunescars.Place[place - 1];
            Set(c, ForkRunescars.PickLocal + place, form > 0 ? form + 1 : 0);
            Set(c, ForkRunescars.PickItemLocal + place, picked != null ? unchecked((int)picked.Id) : 0);
            c.Actions.Add(new CastSpellAction { Spell = spell, FeatId = feat, Target = c.Id });
        }
        answer?.Invoke(error, place);
    }

    static void Set(Creature c, string name, int value)
    {
        if (value != 0) c.Locals.Ints[name] = value; else c.Locals.Ints.Remove(name);
    }

    [ClientRequest("runescar-preset")]
    static void OnPreset(Request r)
    {
        string op = r.Str("op");
        if (!ForkRunescars.Enabled(r.World) || !ForkRunescars.CanScribe(r.World, r.Player))
        {
            Answer(r, "preset-" + op, ForkRunescars.Error.NotScribe, 0);
            return;
        }
        if (op == "save") ForkRunescars.SavePreset(r.Player);
        else if (op == "clear") ForkRunescars.ClearPreset(r.Player);
        else if (op == "scribe")
        {
            var (error, place, _) = ForkRunescars.ScribePreset(r.World, r.Player);
            Answer(r, "preset-scribe", error, place);
            return;
        }
        else return;
        Answer(r, "preset-" + op, ForkRunescars.Error.None, 0);
    }
}

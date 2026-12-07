using System.Text.Json;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Requests;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Players;

/// <summary>
/// What a client needs to draw the pact window of the engine's pact magic (<see cref="ForkBinding"/>, A14). Nothing here changes a
/// rule: every press goes through the same checks. The protocol is written out in 專案資料/a14_binder/A14-契約窗協定.md.
/// <para>
/// "binder-state" is answered with a "binder-state" notify: the binder's levels, the pacts held, the vestiges it could call, the
/// augmentation picks, the powers to use. "binder-bind" {vestige, rushed, augments: [Label…]} starts a binding; "binder-cancel",
/// "binder-expel" {vestige}, "binder-augment" {augments}, "binder-sign" {hidden}, "binder-toggle" {label, on}, "binder-act"
/// {label, target}. Each is answered with "binder-result" {op, code} (0 done, else the number of <see cref="ForkBinding.BindError"/>
/// or, for "act", of <see cref="ForkBinding.ActError"/>) and a fresh state.
/// </para>
/// </summary>
public sealed class ForkBinderPanel : IWorldSystem
{
    public const string Group = "binder", GroupName = "Pacts", OpenAct = "binder-open";

    readonly World _world;
    bool _added;

    public ForkBinderPanel(World world) { _world = world; }
    public int Order => 103;

    public void Step(float dt)
    {
        if (_added) return;
        _added = true;
        var status = _world.System<ForkStatus>();
        status.Add(Rows);
        status.OnAction(OpenAct, (pc, _, _) => Open(_world, pc));
    }

    /// <summary>The class panel's row: a button that opens the pact window (only with the native version and a binder).</summary>
    public static IEnumerable<StatusRow> Rows(World w, Creature pc)
    {
        if (!ForkBinding.On(w) || !ForkBinding.IsBinder(w, pc)) return [];
        return [new StatusRow { Id = "binder/open", Group = Group, GroupName = GroupName, Kind = StatusKind.Action, Icon = "binder", Title = "Open the pacts", Act = OpenAct }];
    }

    public static void Open(World w, Creature pc)
    {
        w.Output?.Notify("binder-panel", pc, new { }, pc);
        w.Output?.Notify("binder-state", pc, State(w, pc), pc);
    }

    static string VCell(World w, int row, string column) => ForkBinding.Cell(w.Resources.TwoDA(ForkBinding.VestigeTable), row, column);
    static string ACell(World w, int row, string column) => ForkBinding.Cell(w.Resources.TwoDA(ForkBinding.AbilityTable), row, column);

    /// <summary>What the "binder-state" notify carries.</summary>
    public static object State(World w, Creature c)
    {
        if (!ForkBinding.On(w)) return new { enabled = false };
        int ebl = ForkBinding.BinderLevel(w, c), cls = ForkBinding.BinderClassLevel(w, c);
        long now = w.Clock.TotalMs, hour = Math.Max(1, w.Clock.HourMs);
        var pacts = ForkBinding.Pacts(c).Select(p =>
        {
            var v = ForkBinding.VestigeOf(w, p.Vestige);
            return new
            {
                vestige = p.Vestige, label = v?.Label ?? "", name = v?.Name ?? "", level = v?.Level ?? 0, good = p.Good,
                hoursLeft = Math.Max(0, (p.Until - now) / (double)hour), sign = ForkBinding.SignShows(w, c, p),
                signText = v != null ? VCell(w, v.Row, "Sign") : "", influence = v != null ? VCell(w, v.Row, "Influence") : "",
                dc = v != null ? ForkBinding.AbilityDc(w, c, v.Label) : 0,
            };
        }).ToList();
        var powers = ForkBinding.Powers(w, c).Select(x => new
        {
            row = x.Ability.Row, label = x.Ability.Label, name = x.Ability.Name, vestige = x.Vestige.Label, kind = x.Ability.Kind,
            on = x.Ability.Kind != "TOGGLE" || c.Locals.Ints.GetValueOrDefault(ForkBinding.LocalToggle + x.Ability.Label) != 0,
            desc = ACell(w, x.Ability.Row, "Desc"),
        }).ToList();
        int maxLevel = ForkBinding.MaxVestigeLevel(w, c);
        var vestiges = ForkBinding.AllVestiges(w).Select(v => new
        {
            vestige = v.Row, label = v.Label, name = v.Name, level = v.Level, dc = v.Dc, req = v.Req,
            sign = VCell(w, v.Row, "Sign"), influence = VCell(w, v.Row, "Influence"),
            reachable = v.Level <= maxLevel, why = (int)ForkBinding.MayBind(w, c, v.Row),
            powers = ForkBinding.AbilitiesOf(w, v.Label).Select(a => new { label = a.Label, name = a.Name, kind = a.Kind, minLevel = a.MinLevel }).ToList(),
        }).ToList();
        var pending = ForkBinding.PendingOf(c);
        return new
        {
            enabled = true, ebl, binderLevel = cls, featBinder = ForkBinding.FeatBinder(w, c), checkBonus = ForkBinding.CheckBonus(w, c),
            maxVestiges = ForkBinding.MaxVestiges(w, c), maxLevel, dcBase = ForkBinding.AbilityDc(w, c),
            protection = ForkBinding.ProtectionAt(cls).ToString().Split(',', StringSplitOptions.TrimEntries).Where(s => s != "None").ToArray(),
            canHideSign = cls >= 2, signHidden = c.Locals.Ints.GetValueOrDefault(ForkBinding.LocalSignHidden) != 0,
            expelsLeft = ForkBinding.ExpelsLeft(w, c),
            pending = pending is { } p ? new { vestige = p.Vestige, rushed = p.Rushed, secondsLeft = Math.Max(0, p.Done - w.GameTime) } : null,
            augmentCount = ForkBinding.Augmentations(cls), augmentOpen = ForkBinding.MayChooseAugments(w, c),
            augments = ForkBinding.ChosenAugments(c),
            augmentList = ForkBinding.AllAugments(w).Select(a => new { label = a.Label, name = a.Name }).ToList(),
            pacts, powers, vestiges,
            acts = ForkBinding.Acts(w, c).Select(a => new { label = a.Label, name = a.Name, vestige = a.Vestige, shape = a.Shape, aimed = a.Aimed, cooling = a.Cooling, cooldown = a.Cooldown }).ToList(),
        };
    }

    static void Result(World w, Creature pc, string op, int code)
    {
        w.Output?.Notify("binder-result", pc, new { op, code }, pc);
        w.Output?.Notify("binder-state", pc, State(w, pc), pc);
    }

    static string Augments(Request r)
    {
        if (r.Element("augments") is not { ValueKind: JsonValueKind.Array } a) return "";
        return string.Join(';', a.EnumerateArray().Where(e => e.ValueKind == JsonValueKind.String).Select(e => e.GetString()!.Replace(";", "")).Take(ForkBinding.MaxSlots));
    }

    [ClientRequest("binder-state")]
    static void Ask(Request r) => r.World.Output?.Notify("binder-state", r.Player, State(r.World, r.Player), r.Player);

    /// <summary>Starts calling a vestige: {vestige (fork_vestige row), rushed, augments: [fork_pact_aug Label…] (may repeat)}.</summary>
    [ClientRequest("binder-bind")]
    static void Bind(Request r) => Result(r.World, r.Player, "bind", (int)ForkBinding.Begin(r.World, r.Player, r.Int("vestige", -1), r.Bool("rushed"), Augments(r)));

    [ClientRequest("binder-cancel")]
    static void CancelBinding(Request r) => Result(r.World, r.Player, "cancel", ForkBinding.Cancel(r.World, r.Player) ? 0 : (int)ForkBinding.BindError.NoPending);

    /// <summary>Expel Vestige: {vestige}.</summary>
    [ClientRequest("binder-expel")]
    static void ExpelVestige(Request r) => Result(r.World, r.Player, "expel", (int)ForkBinding.Expel(r.World, r.Player, r.Int("vestige", -1)));

    /// <summary>The pact augmentation picks: {augments: [Label…]}.</summary>
    [ClientRequest("binder-augment")]
    static void Augment(Request r) => Result(r.World, r.Player, "augment", (int)ForkBinding.ChooseAugments(r.World, r.Player, Augments(r)));

    /// <summary>Suppress Sign: {hidden}.</summary>
    [ClientRequest("binder-sign")]
    static void Sign(Request r) => Result(r.World, r.Player, "sign", ForkBinding.SetSignHidden(r.World, r.Player, r.Bool("hidden")) ? 0 : (int)ForkBinding.BindError.NotBinder);

    /// <summary>A TOGGLE power on or off: {label, on}.</summary>
    [ClientRequest("binder-toggle")]
    static void Toggle(Request r) => Result(r.World, r.Player, "toggle", ForkBinding.SetToggle(r.World, r.Player, r.Str("label"), r.Bool("on")) ? 0 : (int)ForkBinding.BindError.NotBound);

    /// <summary>A vestige's power: {label, target} (target: the creature aimed at; else the way to face).</summary>
    [ClientRequest("binder-act")]
    static void UseAct(Request r) => Result(r.World, r.Player, "act", (int)ForkBinding.UseAct(r.World, r.Player, r.Str("label"), r.Obj<GameObject>("target")));
}

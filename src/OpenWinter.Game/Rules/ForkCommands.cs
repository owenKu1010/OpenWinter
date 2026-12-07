using OpenWinter.Game.Capabilities;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 677 F: spells that make a creature act on a sentence (tabletop rules). A suggestion lasts its hours or until the
/// task is done. A lesser geas and a geas/quest last their days; each day the subject doesn't try to obey, the lesser takes -2
/// from every ability (to -8, no score under 1) and the greater deals 3d6 damage and sickens on a failed Fortitude save (PHB
/// p.235; both end a day after it obeys again). The instruction is on the creature for scripts and AI to read
/// (OW_COMMAND, OW_COMMAND_KIND, OW_COMMAND_BY). Saving throws and spell resistance belong to the spell that gives the command.
/// </summary>
public sealed class ForkCommands(World world) : IWorldSystem
{
    public const string TextLocal = "OW_COMMAND", KindLocal = "OW_COMMAND_KIND", ByLocal = "OW_COMMAND_BY";
    /// <summary>Creature int 1: it has not tried to obey today (a script or the DM sets it).</summary>
    public const string DefiedLocal = "OW_COMMAND_DEFIED";
    /// <summary>Creature string: the game clock (ms) of the geas's next daily reckoning.</summary>
    public const string NextLocal = "OW_COMMAND_NEXT";
    public const string Mark = "OW_COMMAND_EFFECT", PenaltyTag = "OW_COMMAND_PENALTY", EndEvent = "OW_ON_COMMAND_END", GiveEvent = "OW_ON_COMMAND";
    public const string Suggestion = "suggestion", LesserGeas = "lessergeas", Geas = "geas";
    /// <summary>A geas with this toll also deals 1d4 Strength damage each day (Baleful Geas, Dragon Magic).</summary>
    public const int StrengthToll = 1;
    public const int MaxText = 200;

    float _wait;
    public Func<string, int> Roll = ForkGraft.Roll;

    static bool IsCommand(Effect e) => e.Strings.Length > 3 && e.Strings[3] == Mark;

    /// <summary>The command the creature acts on (a geas before a suggestion), or null.</summary>
    public static Effect? Of(Creature c) => c.Effects.Where(IsCommand).OrderByDescending(e => e.Strings[1] != Suggestion).FirstOrDefault();

    static float DaySeconds(World w) => 24f * w.Clock.HourMs / 1000f;

    /// <summary>
    /// Lays a command on <paramref name="target"/>: <paramref name="hours"/> game hours for a suggestion (a geas: its days times 24).
    /// A new one replaces an old one of the same kind. False under the classic rules, or with nothing to say.
    /// </summary>
    public static bool Give(World w, Creature? by, Creature target, string text, string kind, int hours, int toll = 0)
    {
        text = text.Trim();
        kind = kind.Trim().ToLowerInvariant();
        if (!ForkRaceGaps.Tabletop(w) || text.Length == 0 || hours <= 0 || target.IsDead || kind is not (Suggestion or LesserGeas or Geas)) return false;
        if (text.Length > MaxText) text = text[..MaxText];
        var ev = Nwnx.NwnxEvent.Begin(w, GiveEvent, target)?.Add("KIND", kind).Add("TEXT", text).Add("BY", by);
        if (ev != null && ev.Before()) return false;
        var k = EffectConstants.Of(w);
        var system = w.System<EffectSystem>();
        system.RemoveWhere(target, e => IsCommand(e) && e.Strings[1] == kind, includeHidden: true);
        // a suggestion can be dispelled, a geas can't (PHB p.235)
        var effect = new Effect { Type = k.Icon, SubType = kind == Suggestion ? k.Magical : k.Supernatural, Creator = by?.Id ?? target.Id, SpellId = -1 };
        effect.Ints[0] = 0;
        effect.Ints[1] = toll;
        effect.Strings[0] = text;
        effect.Strings[1] = kind;
        effect.Strings[3] = Mark;
        system.Apply(effect, k.Temporary, target, hours * w.Clock.HourMs / 1000f);
        if (kind != Suggestion) target.Locals.Strings[NextLocal] = (w.Clock.TotalMs + 24L * w.Clock.HourMs).ToString();
        target.Locals.Ints.Remove(DefiedLocal);
        Sync(w, target);
        if (target.IsPC) w.Output?.SendMessage(target, "You are compelled: " + text);
        ev?.After();
        return true;
    }

    /// <summary>The task is done (or another power lifts it): the command goes. <paramref name="kind"/> empty for all of them.</summary>
    public static bool End(World w, Creature target, string kind = "")
    {
        if (!target.Effects.Any(e => IsCommand(e) && (kind.Length == 0 || e.Strings[1] == kind))) return false;
        w.System<EffectSystem>().RemoveWhere(target, e => IsCommand(e) && (kind.Length == 0 || e.Strings[1] == kind), includeHidden: true);
        Sync(w, target);
        return true;
    }

    public static bool Defy(World w, Creature target)
    {
        if (Of(target) is not { } e) return false;
        target.Locals.Ints[DefiedLocal] = 1;
        w.AiCapabilities.Notify("commands", "command_defied", $"{target.Name} did not obey: \"{e.Strings[0]}\"", target.Area, target, 1);
        return true;
    }

    /// <summary>Puts what the effects say onto the locals, and tells when the last command has gone.</summary>
    static void Sync(World w, Creature c)
    {
        if (Of(c) is { } e)
        {
            c.Locals.Strings[TextLocal] = e.Strings[0];
            c.Locals.Strings[KindLocal] = e.Strings[1];
            c.Locals.Objects[ByLocal] = e.Creator;
        }
        else if (c.Locals.Strings.TryGetValue(TextLocal, out var was))
        {
            uint by = c.Locals.Objects.GetValueOrDefault(ByLocal);
            string kind = c.Locals.Strings.GetValueOrDefault(KindLocal) ?? "";
            c.Locals.Strings.Remove(TextLocal);
            c.Locals.Strings.Remove(KindLocal);
            c.Locals.Strings.Remove(NextLocal);
            c.Locals.Objects.Remove(ByLocal);
            c.Locals.Ints.Remove(DefiedLocal);
            w.System<EffectSystem>().RemoveWhere(c, x => x.Tag == PenaltyTag, includeHidden: true);
            var ev = Nwnx.NwnxEvent.Begin(w, EndEvent, c)?.Add("KIND", kind).Add("TEXT", was).Add("BY", w.Get(by));
            ev?.Before();
            ev?.After();
            w.AiCapabilities.Notify("commands", "command_ended", $"{c.Name} is no longer compelled: \"{was}\"", c.Area, c, 0);
        }
        w.MarkChanged(c);
    }

    internal static void Removed(World w, Effect e, GameObject target)
    {
        if (target is Creature c && IsCommand(e)) w.After(0, () => Sync(w, c));
    }

    public void Step(float dt)
    {
        if ((_wait += dt) < 6f) return;
        _wait = 0;
        foreach (var c in world.AllObjects.OfType<Creature>().Where(c => !c.IsDead && !c.IsDestroyed && c.Locals.Strings.ContainsKey(NextLocal)).ToList())
            if (long.TryParse(c.Locals.Strings[NextLocal], out long next) && world.Clock.TotalMs >= next) Daily(c);
    }

    /// <summary>One day of a geas has passed.</summary>
    public void Daily(Creature c)
    {
        if (c.Effects.FirstOrDefault(e => IsCommand(e) && e.Strings[1] != Suggestion) is not { } geas) { c.Locals.Strings.Remove(NextLocal); return; }
        c.Locals.Strings[NextLocal] = (world.Clock.TotalMs + 24L * world.Clock.HourMs).ToString();
        var k = EffectConstants.Of(world);
        var system = world.System<EffectSystem>();
        bool defied = c.Locals.Ints.Remove(DefiedLocal);
        if (geas.Strings[1] == LesserGeas)
        {
            if (!defied) system.RemoveWhere(c, e => e.Tag == PenaltyTag, includeHidden: true);
            else
                for (int a = 0; a < 6; a++)
                {
                    int had = c.Effects.Count(e => e.Tag == PenaltyTag && e.Ints[0] == a);
                    if (had >= 4 || CreatureRules.AbilityScore(world, c, a) <= 2) continue;
                    var less = new Effect { Type = k["EFFECT_TYPE_ABILITY_DECREASE"], SubType = k.Supernatural, Creator = geas.Creator, Tag = PenaltyTag, SpellId = -1 };
                    less.Ints[0] = a;
                    less.Ints[1] = 2;
                    system.Apply(less, k.Permanent, c, 0);
                }
        }
        else if (defied)
        {
            HitPoints.Damage(world, c, geas.Creator, Roll("3d6"), CombatK.DamageMagical, 0);
            if (!c.IsDead && world.System<CombatSystem>().SavingThrow(c, NwRules.SaveFort, 10 + 6 + 4, NwRules.SaveTypeAll, world.Get(geas.Creator) as Creature) == 0)
                foreach (var e in new[]
                {
                    Penalty("ATTACK_DECREASE", 2, CombatK.AttackBonusMisc), Penalty("DAMAGE_DECREASE", 2, CombatK.DamageBaseWeapon),
                    Penalty("SAVING_THROW_DECREASE", NwRules.SaveAll, 2, NwRules.SaveTypeAll), Penalty("SKILL_DECREASE", NwRules.SkillAll, 2),
                })
                    system.Apply(ForkConditions.MarkEffect(e, ForkConditions.Sickened, 0, 0), k.Temporary, c, DaySeconds(world));
        }
        if (geas.Ints[1] == StrengthToll && !c.IsDead) TakeStrength(c, geas);

        Effect Penalty(string kind, params int[] ints)
        {
            var e = new Effect { Type = k["EFFECT_TYPE_" + kind], SubType = k.Supernatural, Creator = geas.Creator, SpellId = -1 };
            for (int i = 0; i < ints.Length; i++) e.Ints[i] = ints[i];
            return e;
        }
    }

    // Baleful Geas: 1d4 Strength damage a day, ending it at Strength 0; one that takes no Strength damage takes 2d4 damage instead.
    void TakeStrength(Creature c, Effect geas)
    {
        var k = EffectConstants.Of(world);
        int before = CreatureRules.AbilityScore(world, c, NwRules.AbilityStr);
        var drain = new Effect { Type = k["EFFECT_TYPE_ABILITY_DECREASE"], SubType = k.Supernatural, Creator = geas.Creator, SpellId = -1 };
        drain.Ints[0] = NwRules.AbilityStr;
        drain.Ints[1] = Math.Max(1, Roll("1d4"));
        drain.Ints[2] = 1;   // ability damage
        bool all = drain.Ints[1] >= before;
        world.System<EffectSystem>().Apply(drain, k.Permanent, c, 0);
        if (CreatureRules.AbilityScore(world, c, NwRules.AbilityStr) >= before) HitPoints.Damage(world, c, geas.Creator, Roll("2d4"), CombatK.DamageMagical, 0);
        else if (all) End(world, c, geas.Strings[1]);
    }
}

/// <summary>The AI DM's card for commands (request 677 F).</summary>
public sealed class ForkCommandsCard : IAiDmCapability
{
    public string Name => "commands";
    public string Summary => "Suggestion and geas spells: a creature is made to act on a sentence. Open to give, end or enforce such a command on an NPC.";
    public string Guide => "A compelled creature carries out its instruction as best it understands it, but never anything plainly suicidal. " +
        "A geas punishes a day without trying to obey; mark that with defy_command.";
    public IReadOnlyList<Type> Covers => [typeof(ForkCommands)];

    public IEnumerable<string> Scene(World w, AiDmParty party) =>
        party.Area == null ? [] : w.AllObjects.OfType<Creature>()
            .Where(c => c.Area == party.Area && !c.IsDead && c.Locals.Strings.ContainsKey(ForkCommands.TextLocal)).Take(3)
            .Select(c => $"{c.Name} (#{c.Id:x}) is under a {c.Locals.Strings[ForkCommands.KindLocal]}: \"{c.Locals.Strings[ForkCommands.TextLocal]}\"");

    public IReadOnlyList<AiDmToolSpec> Tools =>
    [
        new("command_creature", 2, "Lay a suggestion on a non-player creature: it acts on the instruction until the hours run out or the task is done.",
            [new AiDmParam("who", AiDmType.ObjectId, "The creature."), new AiDmParam("instruction", AiDmType.String, "What it is to do.") { Max = ForkCommands.MaxText },
             new AiDmParam("hours", AiDmType.Integer, "Game hours.") { Min = 1, Max = 72 }],
            Check: (_, a) => a.Creature("who") is not { IsPC: false, IsDead: false } ? "only a living non-player creature can be commanded" : null,
            Execute: (ctx, a) =>
            {
                var who = a.Creature("who")!;
                if (!ForkCommands.Give(ctx.World, null, who, a.Str("instruction"), ForkCommands.Suggestion, a.Int("hours")))
                    return AiDmDone.Refuse("the command did not take");
                return AiDmDone.Ok($"{who.Name} is compelled", "lift the suggestion",
                    () => who.IsDestroyed ? "the creature is gone" : ForkCommands.End(ctx.World, who, ForkCommands.Suggestion) ? null : "the suggestion has already ended", [who.Id]);
            }),
        new("end_command", 2, "A non-player creature has done its task: end its command.",
            [new AiDmParam("who", AiDmType.ObjectId, "The creature.")],
            Check: (_, a) => a.Creature("who") is not { IsPC: false } c || ForkCommands.Of(c) == null ? "that is not a commanded non-player creature" : null,
            Execute: (ctx, a) => ForkCommands.End(ctx.World, a.Creature("who")!) ? AiDmDone.Ok($"{a.Creature("who")!.Name} is free", touches: [a.Creature("who")!.Id]) : AiDmDone.Refuse("it has no command")),
        new("defy_command", 2, "A geas-bound creature did not try to obey today: it pays at the day's end.",
            [new AiDmParam("who", AiDmType.ObjectId, "The creature.")],
            Check: (_, a) => a.Creature("who") is not { } c || ForkCommands.Of(c) == null ? "that creature has no command" : null,
            Execute: (ctx, a) =>
            {
                var who = a.Creature("who")!;
                return ForkCommands.Defy(ctx.World, who)
                    ? AiDmDone.Ok($"{who.Name} marked as disobeying", "unmark it", () => who.Locals.Ints.Remove(ForkCommands.DefiedLocal) ? null : "the day has already passed", [who.Id])
                    : AiDmDone.Refuse("it has no command");
            }),
    ];

    public IReadOnlyList<AiDmEventSpec> Events =>
    [
        new("command_ended", "A creature's suggestion or geas ended."),
        new("command_defied", "A compelled creature did not obey."),
    ];
}

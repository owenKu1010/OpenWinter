using System.Globalization;
using System.Numerics;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// The vestiges' powers a binder uses (fork_vestige_ab rows of Kind ACT): Amon's fire breath, Focalor's lightning, Karsus's
/// touch, Haagenti's confusing touch. Columns: Shape (RAY ranged touch, TOUCH melee touch, TARGET one creature that saves,
/// LINE, CONE, BURST round the binder, HEAL the binder or a creature touched, SELF a status on the binder, SPELL/SPELLAT the
/// spells.2da row named in Spell — "Label" or "Label#row" — as a supernatural ability at the vestige's EBL on itself or at the
/// creature aimed at), Dice ("NdF", the count a <see cref="Formula"/>: "EBLd6", "EBL/2d6", with " max:N" a cap on the count),
/// Damage, Save (Fort Reflex Will; DC 10 + EBL/2 + Charisma), OnSave (Half, Negates, Partial), Feet (a <see cref="Formula"/>),
/// Action (Standard Move Swift FullRound Free), Cooldown (rounds; the book's usual "once every 5 rounds" is 5 — Rapid Recovery
/// makes 5 into 4; DAY, DAY:N), Status and Rounds (on a failed save, or a hit with no save).
/// <para>
/// NEXT (request 675): the binder's next attack, hit or miss, within <see cref="NextSeconds"/> gets what Items says —
/// "attack=CHA;damage=EBL;damage=1d6|Electrical" (attack a <see cref="Formula"/>, only above 0; damage a flat Formula or "NdF",
/// "|Type" an energy, else the weapon's type) — and only against the targets Status names: the condition after OW_NEXT_ATTACK
/// ("ONLY:Good;Evil", "TYPE:Animal;Elemental;Fey;Plant", "TOUCH"). A target that does not fit neither uses nor spends it.
/// </para>
/// </summary>
public static partial class ForkBinding
{
    const string LocalActCool = "OW_BND_AC_", LocalActDay = "OW_BND_AD_";
    /// <summary>How long a NEXT power waits for the attack (two rounds).</summary>
    public const float NextSeconds = 12f;

    public enum ActError { None, Off, NoSuchAct, NotBound, Cooling, NoAction, NoTarget, TooFar, Missed, NoSpell, Pending }

    /// <summary>One power the creature may use now (for the window).</summary>
    public readonly record struct Act(int Row, string Label, string Name, string Vestige, string Shape, bool Aimed, bool Cooling, string Cooldown);

    static string Col(World w, int row, string column) => Cell(w.Resources.TwoDA(AbilityTable), row, column);

    public static List<Act> Acts(World w, Creature c)
    {
        var list = new List<Act>();
        foreach (var (_, v, a) in Powers(w, c))
        {
            if (a.Kind != "ACT") continue;
            string shape = Col(w, a.Row, "Shape").ToUpperInvariant();
            list.Add(new Act(a.Row, a.Label, a.Name, v.Label, shape, shape is "RAY" or "TOUCH" or "TARGET" or "SPELLAT", Cooling(w, c, a.Label, Cooldown(w, c, a.Row, v.Label)), Cooldown(w, c, a.Row, v.Label)));
        }
        return list;
    }

    /// <summary>The cooldown cell, Rapid Recovery (Mech RECOVER, Arg the vestige) turning 5 rounds into 4 (ToM p.14).</summary>
    static string Cooldown(World w, Creature c, int row, string vestige)
    {
        string cell = Col(w, row, "Cooldown");
        if (cell == "5" && FeatSources(w, c, "RECOVER").Any(s => string.Equals(s.Arg, vestige, StringComparison.OrdinalIgnoreCase))) return "4";
        return cell;
    }

    static bool Cooling(World w, Creature c, string label, string cooldown)
    {
        if (cooldown.StartsWith("DAY", StringComparison.OrdinalIgnoreCase))
        {
            int per = cooldown.Length > 4 && int.TryParse(cooldown[4..], out int n) ? n : cooldown.Length > 4 ? Formula(cooldown[4..], w, c, 1) : 1;
            return c.Locals.Ints.GetValueOrDefault(LocalActDay + label) >= Math.Max(1, per);
        }
        return double.TryParse(c.Locals.Strings.GetValueOrDefault(LocalActCool + label), CultureInfo.InvariantCulture, out double until) && w.GameTime < until;
    }

    static void ActsRested(Creature c)
    {
        foreach (var key in c.Locals.Ints.Keys.Where(k => k.StartsWith(LocalActDay, StringComparison.Ordinal)).ToList()) c.Locals.Ints.Remove(key);
    }

    static int ActionOf(string name) => name.ToLowerInvariant() switch
    {
        "move" => TurnEconomy.Move, "swift" => TurnEconomy.Swift, "fullround" or "full" => TurnEconomy.FullRound, "free" => TurnEconomy.Free,
        _ => TurnEconomy.Standard,
    };

    static int DamageTypeOf(string name) => name.Trim().ToLowerInvariant() switch
    {
        "negative" => CombatK.DamageNegative, "positive" => CombatK.DamagePositive, "magical" => CombatK.DamageMagical, "divine" => CombatK.DamageDivine,
        "bludgeoning" => CombatK.DamageBludgeoning, "piercing" => CombatK.DamagePiercing, "slashing" => CombatK.DamageSlashing,
        var n => DamageOf(n) is var d && d != 0 ? d : CombatK.DamageMagical,
    };

    /// <summary>"EBLd6 max:10" → (count, faces, 0); "1d8+EBL" → (1, 8, EBL); (0, 0, 0) when there are no dice.</summary>
    internal static (int Count, int Faces, int Flat) DiceOf(World w, Creature c, string cell)
    {
        cell = cell.Trim();
        if (cell.Length == 0) return (0, 0, 0);
        int cap = int.MaxValue;
        int m = cell.IndexOf(" max:", StringComparison.OrdinalIgnoreCase);
        if (m > 0)
        {
            if (int.TryParse(cell[(m + 5)..].Trim(), out int x)) cap = x;
            cell = cell[..m];
        }
        int d = cell.LastIndexOf('d');
        if (d <= 0) return (0, 0, 0);
        int end = d + 1;
        while (end < cell.Length && char.IsAsciiDigit(cell[end])) end++;
        if (!int.TryParse(cell[(d + 1)..end], out int faces)) return (0, 0, 0);
        int flat = end < cell.Length ? Formula(cell[end..], w, c, 0) : 0;
        int count = Math.Min(cap, Math.Max(1, Formula(cell[..d], w, c, 1)));
        return (count, faces, flat);
    }

    static int SpellRow(World w, string cell)
    {
        if (cell.IndexOf('#') is >= 0 and var h && int.TryParse(cell[(h + 1)..], out int id)) return id;
        return cell.Length == 0 ? -1 : w.Resources.TwoDA("spells").Find("Label", cell);
    }

    /// <summary>Uses the power <paramref name="label"/> (a creature to aim at for RAY, TOUCH, TARGET, SPELLAT and a touched HEAL; the way to face otherwise).</summary>
    public static ActError UseAct(World w, Creature c, string label, GameObject? target)
    {
        if (!On(w)) return ActError.Off;
        if (PendingOf(c) != null) return ActError.Pending;
        var power = Powers(w, c).FirstOrDefault(x => x.Ability.Kind == "ACT" && string.Equals(x.Ability.Label, label, StringComparison.OrdinalIgnoreCase));
        if (power.Ability == null) return Acts(w, c).Count == 0 && Pacts(c).Count == 0 ? ActError.NotBound : ActError.NoSuchAct;
        var (_, v, a) = power;
        int row = a.Row;
        string cooldown = Cooldown(w, c, row, v.Label);
        if (Cooling(w, c, a.Label, cooldown)) return ActError.Cooling;
        string shape = Col(w, row, "Shape").ToUpperInvariant();
        float metres = Math.Max(1.5f, Formula(Col(w, row, "Feet"), w, c, 5)) * 0.3048f;
        var aimed = target as Creature;
        bool needsAim = shape is "RAY" or "TOUCH" or "TARGET" or "SPELLAT";
        if (needsAim)
        {
            if (aimed == null || aimed.IsDestroyed || HitPoints.IsDead(aimed) || aimed.Area != c.Area || (aimed == c && shape != "SPELLAT")) return ActError.NoTarget;
            float reach = shape == "TOUCH" ? Math.Max(metres, 2.0f) : metres;
            if (Vector3.Distance(aimed.Position, c.Position) > reach + 0.3f) return ActError.TooFar;
        }
        int spell = shape is "SPELL" or "SPELLAT" ? SpellRow(w, Col(w, row, "Spell")) : -1;
        if (shape is "SPELL" or "SPELLAT" && spell < 0) return ActError.NoSpell;
        if (!TurnEconomy.Spend(w, c, ActionOf(Col(w, row, "Action")))) return ActError.NoAction;
        if (cooldown.StartsWith("DAY", StringComparison.OrdinalIgnoreCase)) c.Locals.Ints[LocalActDay + a.Label] = c.Locals.Ints.GetValueOrDefault(LocalActDay + a.Label) + 1;
        else if (int.TryParse(cooldown, out int rounds) && rounds > 0) c.Locals.Strings[LocalActCool + a.Label] = (w.GameTime + rounds * 6.0).ToString(CultureInfo.InvariantCulture);
        w.MarkChanged(c);

        int ebl = Math.Max(1, PowerLevel(w, c, v.Label)), dc = AbilityDc(w, c, v.Label);
        var combat = w.System<CombatSystem>();
        var (count, faces, flat) = DiceOf(w, c, Col(w, row, "Dice"));
        string status = Col(w, row, "Status");
        if (shape is "SPELL" or "SPELLAT")
        {
            var on = shape == "SPELLAT" ? (GameObject)aimed! : c;
            ForkCastAs.Cast(w, c, spell, on, new Location(c.Area?.Id ?? 0, on.Position, c.FacingDegrees), ebl, dc: dc);
            return ActError.None;
        }
        if (shape == "NEXT")
        {
            NextAttack(w, c, a.Label, a.Items, status);
            return ActError.None;
        }
        if (shape == "HEAL")
        {
            var who = aimed != null && Vector3.Distance(aimed.Position, c.Position) <= 2.3f ? aimed : c;
            int amount = count > 0 ? combat.Dice.Roll(count, faces) + flat : 0;
            if (amount > 0) HitPoints.Heal(w, who, amount);
            return ActError.None;
        }
        if (shape == "SELF")
        {
            foreach (string s in status.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                Afflict(w, combat, c, c, s, RoundsOf(w, c, combat, Col(w, row, "Rounds")));
            return ActError.None;
        }
        var victims = new List<Creature>();
        bool crit = false;
        if (shape is "RAY" or "TOUCH")
        {
            int hit = combat.TouchAttack(c, aimed!, shape == "RAY", true);
            if (hit == 0) return ActError.Missed;
            crit = hit == 2;
            victims.Add(aimed!);
        }
        else if (shape == "TARGET") victims.Add(aimed!);
        else
        {
            var spot = new Vector2(c.Position.X, c.Position.Y);
            double angle = c.Facing;   // radians, counter-clockwise from east (GameObject.Facing)
            var way = target != null && target != c ? new Vector2(target.Position.X, target.Position.Y) - spot : Vector2.Zero;
            var dir = way.LengthSquared() > 0.01f ? Vector2.Normalize(way) : new Vector2((float)Math.Cos(angle), (float)Math.Sin(angle));
            foreach (var o in c.Area!.Objects.ToArray())
            {
                if (o is not Creature foe || foe == c || HitPoints.IsDead(foe)) continue;
                var rel = new Vector2(foe.Position.X, foe.Position.Y) - spot;
                float along = Vector2.Dot(rel, dir);
                bool inside = shape switch
                {
                    "LINE" => along >= -0.3f && along <= metres + 0.3f && Math.Abs(dir.X * rel.Y - dir.Y * rel.X) <= 0.3048f * 2.5f + 0.3f,
                    "CONE" => rel.Length() <= metres + 0.3f && (rel.LengthSquared() < 0.01f || Math.Acos(Math.Clamp(along / rel.Length(), -1f, 1f)) <= Math.PI / 4),
                    _ => rel.Length() <= metres + 0.3f,
                };
                if (inside) victims.Add(foe);
            }
        }
        string saveName = Col(w, row, "Save").ToLowerInvariant(), onSave = Col(w, row, "OnSave").ToLowerInvariant();
        int save = saveName switch { "fort" or "fortitude" => NwRules.SaveFort, "will" => NwRules.SaveWill, "reflex" => NwRules.SaveReflex, _ => -1 };
        int type = DamageTypeOf(Col(w, row, "Damage"));
        foreach (var foe in victims)
        {
            Show(w, c, foe, type, shape is "LINE" or "RAY");
            int result = save >= 0 ? combat.SavingThrow(foe, save, dc, NwRules.SaveTypeAll, c) : 0;
            if (count > 0 && result != 2 && !(result == 1 && onSave == "negates"))
            {
                int dmg = (combat.Dice.Roll(count, faces) + flat) * (crit ? 2 : 1);
                if (result == 1) dmg /= 2;
                if (dmg > 0) HitPoints.Damage(w, foe, c.Id, new Dictionary<int, int> { [type] = dmg }, 0, combat: true);
            }
            if (result == 0 && status.Length > 0)
                foreach (string s in status.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                    Afflict(w, combat, c, foe, s, RoundsOf(w, c, combat, Col(w, row, "Rounds")));
        }
        return ActError.None;
    }

    /// <summary>What a power looks like on <paramref name="foe"/>: an impact of its energy, and for a line or ray a beam from the binder.</summary>
    static void Show(World w, Creature c, Creature foe, int type, bool beam)
    {
        var k = EffectConstants.Of(w);
        var fx = w.System<EffectSystem>();
        var hit = new Effect { Type = k.VisualEffect, SubType = k.Supernatural, Creator = c.Id };
        hit.Ints[0] = k[type switch
        {
            CombatK.DamageFire => "VFX_IMP_FLAME_M", CombatK.DamageCold => "VFX_IMP_FROST_S", CombatK.DamageAcid => "VFX_IMP_ACID_S",
            CombatK.DamageElectrical => "VFX_IMP_LIGHTNING_S", CombatK.DamageSonic => "VFX_IMP_SONIC", CombatK.DamageNegative => "VFX_IMP_NEGATIVE_ENERGY",
            CombatK.DamagePositive or CombatK.DamageDivine => "VFX_IMP_SUNSTRIKE", _ => "VFX_IMP_MAGBLUE",
        }];
        hit.Floats[0] = 1;
        fx.Apply(hit, k.Instant, foe, 0);
        if (!beam) return;
        var ray = new Effect { Type = k.Beam, SubType = k.Supernatural, Creator = c.Id };
        ray.Ints[0] = k[type switch
        {
            CombatK.DamageFire => "VFX_BEAM_FIRE", CombatK.DamageCold => "VFX_BEAM_COLD", CombatK.DamageElectrical => "VFX_BEAM_LIGHTNING",
            CombatK.DamageNegative => "VFX_BEAM_BLACK", CombatK.DamagePositive or CombatK.DamageDivine => "VFX_BEAM_HOLY", _ => "VFX_BEAM_ODD",
        }];
        ray.Ints[1] = k["BODY_NODE_CHEST"];
        ray.Objects[0] = c.Id;
        fx.Apply(ray, k.Temporary, foe, 1f);
    }

    /// <summary>The tag of a NEXT power's effects: OW_NEXT_ATTACK, its condition, and the power's label (so a second use replaces the first).</summary>
    public static string NextTag(string label, string condition) =>
        ForkNextAttack.Tag + (condition.Length > 0 ? "|" + condition : "") + "|BND:" + label;

    static void NextAttack(World w, Creature c, string label, string items, string condition)
    {
        var k = EffectConstants.Of(w);
        var system = w.System<EffectSystem>();
        string tag = NextTag(label, condition.Trim());
        system.RemoveWhere(c, e => e.Tag.EndsWith("|BND:" + label, StringComparison.Ordinal));
        foreach (string part in items.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            int eq = part.IndexOf('=');
            if (eq <= 0) continue;
            string what = part[..eq].Trim().ToLowerInvariant(), value = part[(eq + 1)..].Trim(), kind = "";
            if (value.IndexOf('|') is > 0 and var bar) { kind = value[(bar + 1)..].Trim(); value = value[..bar].Trim(); }
            if (what == "attack")
            {
                int amount = Formula(value, w, c, 0);
                if (amount <= 0) continue;
                var hit = new Effect { Type = CombatK.EffectAttackIncrease, SubType = k.Supernatural, Creator = c.Id, Tag = tag };
                hit.Ints[0] = amount; hit.Ints[1] = CombatK.AttackBonusMisc;
                system.Apply(hit, k.Temporary, c, NextSeconds);
            }
            else if (what == "damage")
            {
                var (count, faces, flat) = DiceOf(w, c, value);
                int cost = count > 0 ? DamageCost(w, count, faces) : DamageCost(w, 0, Formula(value, w, c, 0));
                if (cost <= 0) continue;
                var dmg = new Effect { Type = CombatK.EffectDamageIncrease, SubType = k.Supernatural, Creator = c.Id, Tag = tag };
                dmg.Ints[0] = cost; dmg.Ints[1] = kind.Length > 0 ? DamageTypeOf(kind) : CombatK.DamageBaseWeapon;
                system.Apply(dmg, k.Temporary, c, NextSeconds);
                if (count > 0 && flat > 0 && DamageCost(w, 0, flat) is > 0 and var extra)
                {
                    var more = new Effect { Type = CombatK.EffectDamageIncrease, SubType = k.Supernatural, Creator = c.Id, Tag = tag };
                    more.Ints[0] = extra; more.Ints[1] = dmg.Ints[1];
                    system.Apply(more, k.Temporary, c, NextSeconds);
                }
            }
        }
        w.MarkChanged(c);
    }

    /// <summary>
    /// The iprp_damagecost row of <paramref name="count"/>d<paramref name="faces"/> (count 0: a flat amount, faces the points; the largest
    /// flat row not above it); 0 for none.
    /// </summary>
    internal static int DamageCost(World w, int count, int faces)
    {
        var t = w.Resources.TwoDA("iprp_damagecost");
        int best = 0, bestDie = 0;
        for (int r = 1; r < t.RowCount; r++)
        {
            int n = t.GetInt(r, "NumDice", -1), die = t.GetInt(r, "Die", 0);
            if (count > 0 && n == count && die == faces) return r;
            if (count == 0 && n == 0 && die <= faces && die > bestDie) (best, bestDie) = (r, die);
        }
        return best;
    }

    static int RoundsOf(World w, Creature c, CombatSystem combat, string cell)
    {
        cell = cell.Trim();
        if (cell.StartsWith("MIN:", StringComparison.OrdinalIgnoreCase)) return Formula(cell[4..], w, c, 1) * 10;
        int d = cell.IndexOf('d');
        if (d > 0 && int.TryParse(cell[..d], out int n) && int.TryParse(cell[(d + 1)..], out int f)) return combat.Dice.Roll(n, f);
        return Formula(cell, w, c, 1);
    }

    /// <summary>The statuses the powers put on: Frightened, Shaken, Fatigued, Stunned, Dazed, Blinded, Deafened, Confused, Paralyzed, Entangled, Prone, Sleep, Charmed, Dominated, Petrified, Invisible, Haste, Slow, Nauseated (as dazed). Rounds -1: permanent.</summary>
    static void Afflict(World w, CombatSystem combat, Creature c, Creature foe, string status, int rounds)
    {
        switch (status.ToLowerInvariant())
        {
            case "frightened": combat.Frighten(c, foe, rounds, true); return;
            case "shaken": combat.Frighten(c, foe, rounds, false); return;
            case "fatigued": ForkFatigue.Tire(w, foe); return;
        }
        string? kind = status.ToLowerInvariant() switch
        {
            "stunned" => "EFFECT_TYPE_STUNNED", "dazed" or "nauseated" => "EFFECT_TYPE_DAZED", "blinded" => "EFFECT_TYPE_BLINDNESS",
            "deafened" => "EFFECT_TYPE_DEAF", "confused" => "EFFECT_TYPE_CONFUSED", "paralyzed" => "EFFECT_TYPE_PARALYZE",
            "entangled" => "EFFECT_TYPE_ENTANGLE", "sleep" => "EFFECT_TYPE_SLEEP", "charmed" => "EFFECT_TYPE_CHARMED",
            "dominated" => "EFFECT_TYPE_DOMINATED", "petrified" => "EFFECT_TYPE_PETRIFY", "invisible" => "EFFECT_TYPE_INVISIBILITY",
            "haste" => "EFFECT_TYPE_HASTE", "slow" => "EFFECT_TYPE_SLOW", "prone" => "KNOCKDOWN",
            _ => null,
        };
        if (kind == null) return;
        var k = EffectConstants.Of(w);
        var e = new Effect { Type = kind == "KNOCKDOWN" ? k.Knockdown : k[kind], SubType = k.Supernatural, Creator = c.Id, Tag = "OW_BND_ACT" };
        if (kind == "EFFECT_TYPE_INVISIBILITY") e.Ints[0] = k["INVISIBILITY_TYPE_NORMAL"];
        w.System<EffectSystem>().Apply(e, rounds < 0 ? k.Permanent : k.Temporary, foe, rounds < 0 ? 0 : Math.Max(1, rounds) * 6f);
    }
}

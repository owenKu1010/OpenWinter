using System.Globalization;
using System.Numerics;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// What a soulmeld lets its shaper do (Magic of Incarnum, chapter 4): spit acid, a ray of cold, a line of lightning, a touch of
/// negative energy, a cone of fire, a gaze that turns to stone. fork_meld_act.2da, a row each:
/// Label (what the window asks for), Name (what it shows, in English: the client translates it), Meld (the Label of fork_meld), When (ALWAYS, LINK:&lt;chakra&gt;, ESSENTIA: only with essentia in it; NOLINK:&lt;chakra&gt;: while not linked there, for the plain form of what a link changes),
/// Shape (SELF with Status Incorporeal: the user turns incorporeal for Flat + Per × essentia rounds; HEAL the user heals Flat + Per × essentia, twice with Status SoulDouble when it could link the soul chakra; RAY a ranged touch attack, TOUCH a melee touch attack, TARGET one creature that saves, LINE, CONE, BURST all round the shaper),
/// Faces, Flat, Per (Flat + Per × essentia dice of that many faces; 0 faces: no damage), Damage (Acid, Cold, Electrical, Fire, Sonic,
/// Negative, Positive, Magical), Save (Reflex, Fort, Will, or **** none; a save halves the damage, and a status needs a failed save),
/// Feet, FeetPer (range, or the length of a line or cone, the radius of a burst: Feet + FeetPer × essentia), Action (Standard, Move,
/// Swift, FullRound, Free), Cooldown (seconds; DAY once a day; LEVEL rounds a day up to the meldshaper level, for SELF Incorporeal; ESSENTIA as many times a day as the essentia in it; **** none), Target (Undead, Living, or **** anyone), Status (on a
/// Spell (SPELL, SPELLAT: the spells.2da Label of the spell cast, as a spell-like ability at the meldshaper level, on itself or at the
/// creature aimed at), Status (on a failed save, or on a hit when there is no save: Frightened, Shaken, Stunned, Dazed, Petrified, Fatigued; Again: the same damage
/// once more a round later; Unmeld: the soulmeld ends when used), Rounds (of the status: a number, a dice like 1d4, -1 for good).
/// The DC is the soulmeld's (10 + the essentia in it + the Constitution or Wisdom modifier, <see cref="SaveDc"/>). In a dead magic
/// zone nothing works. Only under the engine's incarnum (the new system).
/// </summary>
public static partial class ForkIncarnum
{
    public const string ActTable = "fork_meld_act";
    /// <summary>Creature locals: the game time until which an act cools down (string), and whether a once-a-day act was used (int).</summary>
    const string LocalActCool = "OW_INC_ACT_", LocalActDay = "OW_INC_ACTD_";

    public enum ActError { None, Off, NoSuchAct, NotShaped, NoEssentia, DeadMagic, Cooling, NoAction, NoTarget, TooFar, Missed, WrongTarget, NoFocus, NoUses }

    /// <summary>One act the creature may use now: its row, label, the soulmeld it comes from and whether it needs a creature to aim at.</summary>
    public readonly record struct Act(int Row, string Label, string Name, int Meld, string Shape, bool Aimed, bool Cooling);

    static int ActEssentia(World w, Creature c, string meldLabel, out Shaped shaped)
    {
        shaped = new Shaped(-1, -1, Chakra.None, Chakra.None, 0);
        // An incarnum feat's act: Meld is the receptacle's name, F<feat>.
        if (meldLabel.Length > 1 && meldLabel[0] == 'F' && int.TryParse(meldLabel[1..], out int feat))
            return CreatureRules.HasFeat(w, c, feat, ignoreUses: true) ? Held(w, c, meldLabel) : -1;
        foreach (var s in ShapedMelds(c))
            if (MeldOf(w, s.Meld) is { } m && string.Equals(m.Label, meldLabel, StringComparison.OrdinalIgnoreCase)) { shaped = s; return Counted(w, c, s); }
        return -1;
    }

    static bool ActWhen(string when, Shaped s, int essentia) =>
        when.Equals("ALWAYS", StringComparison.OrdinalIgnoreCase) ? true
        : when.Equals("ESSENTIA", StringComparison.OrdinalIgnoreCase) ? essentia > 0
        : when.StartsWith("NOLINK:", StringComparison.OrdinalIgnoreCase) ? Enum.TryParse<Chakra>(when[7..], true, out var n) && (s.Links & n) == 0
        : when.StartsWith("LINK:", StringComparison.OrdinalIgnoreCase) && Enum.TryParse<Chakra>(when[5..], true, out var k) && (s.Links & k) != 0;

    static bool ActCooling(World w, Creature c, string label, string cooldown, int essentia = 0, int level = 0) =>
        cooldown.Equals("DAY", StringComparison.OrdinalIgnoreCase) ? c.Locals.Ints.GetValueOrDefault(LocalActDay + label) != 0
            : cooldown.Equals("LEVEL", StringComparison.OrdinalIgnoreCase) ? c.Locals.Ints.GetValueOrDefault(LocalActDay + label) >= level
            : cooldown.Equals("ESSENTIA", StringComparison.OrdinalIgnoreCase) ? c.Locals.Ints.GetValueOrDefault(LocalActDay + label) >= essentia
            : double.TryParse(c.Locals.Strings.GetValueOrDefault(LocalActCool + label), CultureInfo.InvariantCulture, out double until) && w.GameTime < until;

    /// <summary>The acts of the creature's soulmelds now (for the window).</summary>
    public static List<Act> Acts(World w, Creature c)
    {
        var list = new List<Act>();
        if (!Enabled(w)) return list;
        var t = w.Resources.TwoDA(ActTable);
        for (int r = 0; r < t.RowCount; r++)
        {
            int ess = ActEssentia(w, c, t.Get(r, "Meld"), out var s);
            if (ess < 0 || !ActWhen(t.Get(r, "When"), s, ess)) continue;
            string shape = t.Get(r, "Shape").ToUpperInvariant(), label = t.Get(r, "Label");
            if (shape == "INFUSE")                                  // one for each receptacle: the label carries the choice
            {
                foreach (var name in Receptacles(w, c))
                    list.Add(new Act(r, label + ":" + name, t.Get(r, "Name") + ": " + name, s.Meld, shape, false, ActCooling(w, c, label, t.Get(r, "Cooldown"), ess, ActLevel(w, c, s))));
                continue;
            }
            list.Add(new Act(r, label, t.Get(r, "Name"), s.Meld, shape, shape is "RAY" or "TOUCH" or "TARGET" or "SPELLAT", ActCooling(w, c, label, t.Get(r, "Cooldown"), ess, ActLevel(w, c, s))));
        }
        return list;
    }

    /// <summary>The meldshaper level an act's daily rounds go by (Cooldown LEVEL).</summary>
    static int ActLevel(World w, Creature c, Shaped s) => s.Class >= 0 ? MeldshaperLevel(w, c, s.Class) : 0;

    static int ActionOf(string name) => name.ToLowerInvariant() switch
    {
        "move" => TurnEconomy.Move, "swift" => TurnEconomy.Swift, "fullround" or "full" => TurnEconomy.FullRound, "free" => TurnEconomy.Free,
        _ => TurnEconomy.Standard,
    };

    static int ActDamageOf(string name) => name.ToLowerInvariant() switch
    {
        "negative" => CombatK.DamageNegative, "positive" => CombatK.DamagePositive, "magical" => CombatK.DamageMagical, _ => DamageOf(name),
    };

    static bool ActTargetFits(string kind, Creature foe) => kind.ToLowerInvariant() switch
    {
        "undead" => foe.Race == CombatK.RaceUndead,
        "living" => foe.Race != CombatK.RaceUndead && foe.Race != CombatK.RaceConstruct,
        "animal" => foe.Race == Skills.SkillIds.RaceAnimal,
        _ => true,
    };

    static int Rounds(CombatSystem combat, string cell)
    {
        cell = cell.Trim();
        int d = cell.IndexOf('d');
        if (d > 0 && int.TryParse(cell[..d], out int n) && int.TryParse(cell[(d + 1)..], out int f)) return combat.Dice.Roll(n, f);
        return int.TryParse(cell, out int v) ? v : 1;
    }

    /// <summary>Uses the act <paramref name="label"/> at <paramref name="target"/> (a creature for RAY, TOUCH and TARGET; the way it faces otherwise).</summary>
    public static ActError UseAct(World w, Creature c, string label, GameObject? target)
    {
        if (!Enabled(w)) return ActError.Off;
        var t = w.Resources.TwoDA(ActTable);
        string pick = "";
        if (label.IndexOf(':') is > 0 and var colon) (label, pick) = (label[..colon], label[(colon + 1)..]);
        int row = t.Find("Label", label);
        if (row < 0) return ActError.NoSuchAct;
        int ess = ActEssentia(w, c, t.Get(row, "Meld"), out var s);
        if (ess < 0 || !ActWhen(t.Get(row, "When"), s, ess)) return ActError.NotShaped;
        if (InDeadMagic(w, c)) return ActError.DeadMagic;
        string cooldown = t.Get(row, "Cooldown");
        int level = ActLevel(w, c, s);
        if (ActCooling(w, c, label, cooldown, ess, level)) return ActError.Cooling;
        int faces = t.GetInt(row, "Faces", 0), dice = t.GetInt(row, "Flat", 0) + t.GetInt(row, "Per", 0) * ess;
        string status = t.Get(row, "Status");
        if (faces > 0 && dice <= 0 && (status.Length == 0 || status.Equals("Again", StringComparison.OrdinalIgnoreCase))) return ActError.NoEssentia;
        string shape = t.Get(row, "Shape").ToUpperInvariant();
        if (IsHookShape(shape)) return UseHook(w, c, shape, row, label, ess, pick);
        float feet = t.GetInt(row, "Feet", 5) + t.GetInt(row, "FeetPer", 0) * ess, metres = feet * 0.3048f;
        var combat = w.System<CombatSystem>();
        var aimed = target as Creature;
        if (shape is "RAY" or "TOUCH" or "TARGET" or "SPELLAT")
        {
            if (aimed == null || aimed == c || aimed.IsDestroyed || HitPoints.IsDead(aimed) || aimed.Area != c.Area) return ActError.NoTarget;
            float reach = shape == "TOUCH" ? Math.Max(metres, 2.0f) : metres;
            if (Vector3.Distance(aimed.Position, c.Position) > reach + 0.3f) return ActError.TooFar;
            if (!ActTargetFits(t.Get(row, "Target"), aimed)) return ActError.WrongTarget;
        }
        if (!TurnEconomy.Spend(w, c, ActionOf(t.Get(row, "Action")))) return ActError.NoAction;
        if (cooldown.Equals("DAY", StringComparison.OrdinalIgnoreCase)) c.Locals.Ints[LocalActDay + label] = 1;
        else if (cooldown.Equals("ESSENTIA", StringComparison.OrdinalIgnoreCase)) c.Locals.Ints[LocalActDay + label] = c.Locals.Ints.GetValueOrDefault(LocalActDay + label) + 1;
        else if (int.TryParse(cooldown, out int secs) && secs > 0) c.Locals.Strings[LocalActCool + label] = (w.GameTime + secs).ToString(CultureInfo.InvariantCulture);

        int type = ActDamageOf(t.Get(row, "Damage"));
        int dc = SaveDc(w, c, s.Class, ess);
        string saveName = t.Get(row, "Save").ToLowerInvariant();
        int save = saveName switch { "fort" or "fortitude" => NwRules.SaveFort, "will" => NwRules.SaveWill, "reflex" => NwRules.SaveReflex, _ => -1 };
        if (shape == "SELF" && status.Equals("Incorporeal", StringComparison.OrdinalIgnoreCase))
        {
            // Apparition Ribbon, Shedu Crown, Phase Cloak (request 626 item 7): incorporeal for Flat + Per × essentia rounds; with Cooldown LEVEL
            // the rounds of a day add up to the meldshaper level at most.
            int rounds = Math.Max(1, t.GetInt(row, "Flat", 1) + t.GetInt(row, "Per", 0) * ess);
            if (cooldown.Equals("LEVEL", StringComparison.OrdinalIgnoreCase))
            {
                int used = c.Locals.Ints.GetValueOrDefault(LocalActDay + label);
                rounds = Math.Min(rounds, level - used);
                c.Locals.Ints[LocalActDay + label] = used + rounds;
            }
            Combat.ForkIncorporealTimer.Begin(w, c, rounds * 6.0);
            Done();
            return ActError.None;
        }
        if (shape == "HEAL")
        {
            // Healing Soul: Per hit points for each essentia, twice as many when a soulmeld could be linked to the soul chakra (Status SoulDouble).
            int amount = t.GetInt(row, "Flat", 0) + t.GetInt(row, "Per", 0) * ess;
            if (status.Equals("SoulDouble", StringComparison.OrdinalIgnoreCase) && ClassesOf(w, c).Any(k => (LinkableChakras(w, c, k) & Chakra.Soul) != 0)) amount *= 2;
            if (amount > 0)
            {
                var k = EffectConstants.Of(w);
                var heal = new Effect { Type = k["EFFECT_TYPE_HEAL"], SubType = k.Extraordinary, Creator = c.Id };
                heal.Ints[0] = amount;
                w.System<EffectSystem>().Apply(heal, k.Instant, c, 0);
            }
            Done();
            return ActError.None;
        }
        if (shape is "SPELL" or "SPELLAT")
        {
            int spell = w.Resources.TwoDA("spells").Find("Label", t.Get(row, "Spell"));
            var on = shape == "SPELLAT" ? (GameObject)aimed! : c;
            ForkCastAs.Cast(w, c, spell, on, new Location(c.Area?.Id ?? 0, on.Position, c.Facing), Math.Max(1, MeldshaperLevel(w, c, s.Class)), dc: dc);
            Done();
            return ActError.None;
        }
        var victims = new List<Creature>();
        bool crit = false;
        if (shape is "RAY" or "TOUCH")
        {
            int hit = combat.TouchAttack(c, aimed!, shape == "RAY", true);
            if (hit == 0) { Done(); return ActError.Missed; }
            crit = hit == 2;
            victims.Add(aimed!);
        }
        else if (shape == "TARGET") victims.Add(aimed!);
        else
        {
            var spot = new Vector2(c.Position.X, c.Position.Y);
            double angle = c.Facing * Math.PI / 180;
            var way = target != null && target != c ? new Vector2(target.Position.X, target.Position.Y) - spot : Vector2.Zero;
            var dir = way.LengthSquared() > 0.01f ? Vector2.Normalize(way) : new Vector2((float)Math.Cos(angle), (float)Math.Sin(angle));
            foreach (var o in c.Area!.Objects.ToArray())
            {
                if (o is not Creature foe || foe == c || HitPoints.IsDead(foe) || !ActTargetFits(t.Get(row, "Target"), foe)) continue;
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
        foreach (var foe in victims)
        {
            int result = save >= 0 ? combat.SavingThrow(foe, save, dc - ResistanceToMelds(w, foe), NwRules.SaveTypeAll, c) : 0;
            if (faces > 0 && dice > 0 && result != 2)
            {
                int dmg = combat.Dice.Roll(dice, faces) * (crit ? 2 : 1);
                if (save >= 0 && result == 1) dmg /= 2;
                if (dmg > 0) HitPoints.Damage(w, foe, c.Id, new Dictionary<int, int> { [type] = dmg }, 0, combat: true);
                if (status.Equals("Again", StringComparison.OrdinalIgnoreCase))
                    w.After(6.0, () => { if (!foe.IsDestroyed && !HitPoints.IsDead(foe)) HitPoints.Damage(w, foe, c.Id, new Dictionary<int, int> { [type] = combat.Dice.Roll(dice, faces) }, 0, combat: true); }, persist: false);
            }
            if (result == 0 && status.Length > 0) Afflict(w, combat, c, foe, status, Rounds(combat, t.Get(row, "Rounds")));
        }
        Done();
        return ActError.None;

        void Done()
        {
            if (status.Equals("Unmeld", StringComparison.OrdinalIgnoreCase))
            {
                var melds = ShapedMelds(c);
                int at = melds.FindIndex(x => x.Meld == s.Meld && x.Class == s.Class);
                if (at >= 0) { melds.RemoveAt(at); Store(c, melds); ApplyBonuses(w, c); }
            }
            w.MarkChanged(c);
        }
    }

    static void Afflict(World w, CombatSystem combat, Creature c, Creature foe, string status, int rounds)
    {
        var k = EffectConstants.Of(w);
        float seconds = Math.Max(1, rounds) * 6f;
        string? kind = status.ToLowerInvariant() switch
        {
            "frightened" => null, "shaken" => null, "fatigued" => null, "stunned" => "EFFECT_TYPE_STUNNED", "dazed" => "EFFECT_TYPE_DAZED",
            "petrified" => "EFFECT_TYPE_PETRIFY", _ => "",
        };
        switch (status.ToLowerInvariant())
        {
            case "frightened": combat.Frighten(c, foe, rounds, true); return;
            case "shaken": combat.Frighten(c, foe, rounds, false); return;
            case "fatigued": ForkFatigue.Tire(w, foe); return;
        }
        if (string.IsNullOrEmpty(kind)) return;
        var e = new Effect { Type = k[kind], SubType = k.Supernatural, Creator = c.Id, Tag = "OW_INCARNUM_ACT" };
        w.System<EffectSystem>().Apply(e, rounds < 0 ? k.Permanent : k.Temporary, foe, rounds < 0 ? 0 : seconds);
    }

    static void ActsRested(Creature c)
    {
        foreach (var key in c.Locals.Ints.Keys.Where(x => x.StartsWith(LocalActDay, StringComparison.Ordinal)).ToList()) c.Locals.Ints.Remove(key);
        HooksRested(c);
    }
}

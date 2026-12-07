using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

public static partial class ClassPanels
{
    // The spellthief's feats, options and local variables: the same values as ForkSpellthief (branch zh-classes-spellthief, 遷移/A9.md).
    // Once both are in one tree these can point at ForkSpellthief's own constants.
    public const int FeatStealSpell = 27870, FeatStealEffect = 27871, FeatStealResistance = 27872, FeatStealSla = 27873, FeatStealSr = 27874,
        FeatCastStolen = 27875, FeatAbsorbSpell = 27876, FeatThiefDetect = 27877, FeatThiefSight = 27878, FeatSpellgrace = 27879;
    const string SpellthiefLabel = "Spellthief";
    const int SthSubStolen = 0x30000000, SthSubFuel = 0x08000001, SthSubDrop = 0x08000003, SthSubImmediate = 0x08000004;
    /// <summary>A quickbar slot's sub for "the stolen copy of this spell, whichever it is" (the client's StolenSlots.BySpell).</summary>
    const int SthSubBySpell = 0x38000000;

    /// <summary>The steals: the feat, its mode, the dice it costs.</summary>
    static readonly (int Feat, int Mode, string Label, string Cost)[] Steals =
    [
        (FeatStealSpell, 1, "Steal Spell", "1d6"), (FeatStealEffect, 2, "Steal Spell Effect", "1d6"), (FeatStealResistance, 3, "Steal Energy Resistance", "1d6"),
        (FeatStealSla, 4, "Steal Spell-Like Ability", "1d6"), (FeatStealSr, 5, "Steal Spell Resistance", "3d6"),
    ];

    /// <summary>
    /// The spellthief's panel: what the next sneak attack steals, the spells held (with how long and a button to cast each), the
    /// effect, energy resistance and spell resistance stolen, and whether stolen spells feed the thief's own casting. Both rule
    /// sets play it the same but for arcane failure in light armour.
    /// </summary>
    public static PanelGroup? Spellthief(World w, Creature pc)
    {
        int cls = SpellthiefClass(w), level = cls >= 0 ? CreatureRules.ClassLevel(pc, cls) : 0;
        // A spellthief without the feats yet still gets the section: each ability says it isn't there yet.
        if (!Has(w, pc, FeatStealSpell) && level <= 0) return null;
        var ints = pc.Locals.Ints; var floats = pc.Locals.Floats;
        var rows = new List<PanelRow>();
        PanelRow Missing(string label) => Text(label, MissingAbility, PanelSeverity.Warning);
        if (level == 0) level = pc.Classes.Sum(x => x.Level);   // the feats without the class: as ForkSpellthief.Level counts
        int mode = ints.GetValueOrDefault("OW_STH_MODE");

        foreach (var s in Steals)
        {
            if (!Has(w, pc, s.Feat)) { rows.Add(Missing(s.Label)); continue; }
            bool on = mode == s.Mode;
            string what = "", arg = "";
            if (on && s.Mode is (1 or 2 or 4) && ints.GetValueOrDefault("OW_STH_WANT") is > 0 and var want) { what = "On: the next sneak attack gives up {0}; you want {1}"; arg = SpellName(w, want); }
            else if (on && s.Mode == 3 && Energy(ints.GetValueOrDefault("OW_STH_ENERGY")) is { Length: > 0 } energy) what = $"On ({energy} first): the next sneak attack gives up {{0}}";   // an argument goes as it is, the key is translated
            rows.Add(new(PanelRowKind.Toggle, s.Label)
            {
                // Off: the feat's own choices are asked for; on: a sub that is no choice turns it off without asking.
                On = on, Feat = s.Feat, Sub = on ? 0 : -1, Severity = on ? PanelSeverity.Good : PanelSeverity.Normal,
                Value = !on ? "Off (gives up {0} of sneak attack)" : what.Length > 0 ? what : "On: the next sneak attack gives up {0}",
                Args = arg.Length > 0 ? [s.Cost, arg] : [s.Cost],
            });
        }
        rows.Add(Text("Highest spell level you can steal", "{0}", PanelSeverity.Normal, (level < 4 ? 1 : Math.Min(9, level / 2)).ToString()));

        // The spells held. A spell-like ability counts against no limit; the others' levels together stay within the class level.
        int held = 0;
        var holding = new List<PanelRow>();
        foreach (var h in HeldStolen(w, pc))
        {
            if (!h.Sla) held += h.Level;
            string name = SpellName(w, h.Spell);
            holding.Add(new(PanelRowKind.Action, "Cast {0}")
            {
                Feat = FeatCastStolen, Sub = h.Sub, DragSub = SthSubBySpell + h.Spell, Args = [name],
                Disabled = Has(w, pc, FeatCastStolen) ? "" : "You can't cast stolen spells yet.",
            });
            holding.Add(h.Sla ? Text("Spell-like ability", "caster level {0}", PanelSeverity.Normal, h.CasterLevel.ToString())
                : Text("Stolen spell", "level {0}, caster level {1}", PanelSeverity.Normal, h.Level.ToString(), h.CasterLevel.ToString()));
            holding.Add(new(PanelRowKind.Timer, "Lost in") { Until = h.End });
        }
        rows.Add(new(PanelRowKind.Bar, "Stolen spell levels held") { Current = held, Max = level });
        rows.AddRange(holding);

        if (Has(w, pc, FeatCastStolen))
        {
            bool first = ints.GetValueOrDefault("OW_STH_FUEL") != 0;
            rows.Add(new(PanelRowKind.Toggle, "Spend stolen spells before your own slots")
            {
                On = first, Feat = FeatCastStolen, Sub = SthSubFuel,
                Value = first ? "Stolen spells go first" : "Stolen spells go only when your own slots run out",
            });
            // Level 20: spending stolen energy as an immediate action (ForkSpellthief.OptionImmediate, its own switch).
            if (level >= 20)
            {
                bool quick = ints.GetValueOrDefault("OW_STH_IMMEDIATE") != 0;
                rows.Add(new(PanelRowKind.Toggle, "Spend stolen energy as an immediate action")
                {
                    On = quick, Feat = FeatCastStolen, Sub = SthSubImmediate,
                    Value = quick ? "On" : "Off", Severity = quick ? PanelSeverity.Good : PanelSeverity.Normal,
                });
            }
            if (holding.Count > 0) rows.Add(new(PanelRowKind.Action, "Let all stolen spells go") { Feat = FeatCastStolen, Sub = SthSubDrop });
        }
        else rows.Add(Missing("Cast Stolen Spell"));
        if (Has(w, pc, FeatAbsorbSpell))
        {
            bool on = ints.GetValueOrDefault("OW_STH_NOABSORB") == 0;
            rows.Add(new(PanelRowKind.Toggle, "Absorb Spell")
            {
                On = on, Feat = FeatAbsorbSpell, Value = on ? "On: a spell you save against may be stolen" : "Off", Severity = on ? PanelSeverity.Good : PanelSeverity.Normal,
            });
        }
        else rows.Add(Missing("Absorb Spell"));

        // What else is in hand.
        if (floats.GetValueOrDefault("OW_STH_FX_END") is var fx && fx > w.Time)
        {
            rows.Add(Text("Spell effect stolen", "{0}", PanelSeverity.Good, SpellName(w, ints.GetValueOrDefault("OW_STH_FX_SPELL"))));
            rows.Add(new(PanelRowKind.Timer, "The stolen effect ends in") { Until = fx });
        }
        if (floats.GetValueOrDefault("OW_STH_RES_END") is var res && res > w.Time)
        {
            string type = Energy(ints.GetValueOrDefault("OW_STH_RES_TYPE"));
            rows.Add(Text($"Stolen resistance: {type}", "{0}", PanelSeverity.Good, ints.GetValueOrDefault("OW_STH_RES_AMOUNT").ToString()));
            rows.Add(new(PanelRowKind.Timer, "The stolen resistance ends in") { Until = res });
        }
        if (floats.GetValueOrDefault("OW_STH_SR_END") is var sr && sr > w.Time)
        {
            rows.Add(Text("Spell resistance stolen", "{0}", PanelSeverity.Good, ints.GetValueOrDefault("OW_STH_SR_AMOUNT").ToString()));
            rows.Add(new(PanelRowKind.Timer, "The stolen spell resistance ends in") { Until = sr });
        }

        if (Has(w, pc, FeatThiefDetect)) { if (Uses(w, pc, FeatThiefDetect, "Detect Magic left today") is { } left) rows.Add(left); rows.Add(Action(w, pc, FeatThiefDetect, "Detect Magic")); }
        else rows.Add(Missing("Detect Magic"));
        if (Has(w, pc, FeatThiefSight))
        {
            bool running = floats.GetValueOrDefault("OW_STH_SIGHT_END") > w.Time;
            if (Uses(w, pc, FeatThiefSight, "Arcane Sight left today") is { } left) rows.Add(left);
            // Looking again while it lasts costs no use, so the button stays.
            rows.Add(running ? new(PanelRowKind.Action, "Arcane Sight") { Feat = FeatThiefSight } : Action(w, pc, FeatThiefSight, "Arcane Sight"));
            if (running) rows.Add(new(PanelRowKind.Timer, "Arcane Sight ends in") { Until = floats["OW_STH_SIGHT_END"] });
        }
        else rows.Add(Missing("Arcane Sight"));
        if (Has(w, pc, FeatSpellgrace))
            rows.Add(Text("Spellgrace", "+{0} on saves against spells", PanelSeverity.Normal, (level >= 20 ? 3 : level >= 11 ? 2 : 1).ToString()));
        else rows.Add(Missing("Spellgrace"));
        if (cls >= 0 && CreatureRules.ClassLevel(pc, cls) > 0)
            rows.Add(Text("Light armour", ForkClassRules.Pnp(w) ? "Your spellthief spells don't fail in it" : "Your spellthief spells may fail in it, as any arcane spell"));
        return new("class:spellthief", "Spellthief", rows);
    }

    /// <summary>A stolen spell the thief holds: its id (the cast sub is <see cref="Sub"/>), the spell, its level, caster level, whether it is a spell-like ability, and when it is lost.</summary>
    public readonly record struct StolenSpell(int Id, int Spell, int Level, int CasterLevel, bool Sla, float End)
    {
        /// <summary>The sub of the cast-stolen-spell feat that casts this one.</summary>
        public int Sub => SthSubStolen + Id;
    }

    /// <summary>The stolen spells held now (the ones lost already left out), as ForkSpellthief.Held keeps them; empty without the feat.</summary>
    public static List<StolenSpell> HeldStolen(World w, Creature pc)
    {
        var list = new List<StolenSpell>();
        if (!Has(w, pc, FeatStealSpell) && !Has(w, pc, FeatStealSla)) return list;
        var ints = pc.Locals.Ints; var floats = pc.Locals.Floats;
        int n = ints.GetValueOrDefault("OW_STH_N");
        for (int i = 0; i < n; i++)
        {
            string K(string k) => $"OW_STH_{i}_{k}";
            float end = floats.GetValueOrDefault(K("END"));
            if (end <= w.Time) continue;   // as ForkSpellthief.Held: gone
            list.Add(new(ints.GetValueOrDefault(K("ID")), ints.GetValueOrDefault(K("SPELL")), ints.GetValueOrDefault(K("LEVEL")),
                ints.GetValueOrDefault(K("CL")), ints.GetValueOrDefault(K("KIND")) == 1, end));
        }
        return list;
    }

    static int SpellthiefClass(World w)
    {
        var t = w.Resources.TwoDA("classes");
        for (int i = 0; i < t.RowCount; i++)
            if (string.Equals(t.Get(i, "Label"), SpellthiefLabel, StringComparison.OrdinalIgnoreCase)) return i;
        return -1;
    }

    /// <summary>The name of a DAMAGE_TYPE_* energy flag (an English key), "" for none.</summary>
    static string Energy(int flag) => flag switch { 16 => "Acid", 32 => "Cold", 128 => "Electrical", 256 => "Fire", 2048 => "Sonic", _ => "" };
}

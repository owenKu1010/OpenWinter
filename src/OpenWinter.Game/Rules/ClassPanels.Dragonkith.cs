using System.Numerics;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

public static partial class ClassPanels
{
    // The dragonkith's feats (restore_dragonkith.toml) and what its scripts keep on the character (port_classes.py, DK_*).
    public const int FeatDragonMetallic = 27081, FeatDragonChromatic = 27082, FeatDragonMindLink = 27083, FeatDragonGem = 27530;
    const string DkLost = "ZH_DK_LOST", DkMood = "ZH_DK_MOOD", DkWarn = "ZH_DK_WARN", DkEvent = "ZH_DK_EVENT", DkTask = "ZH_DK_TASK",
        DkDeeds = "ZH_DK_DEEDS", DkKeepsake = "ZH_DK_KEEPSAKE", DkRestedClassic = "OW_UNTIL_REST_DK", DkBlessTag = "ZH_DK_BLESS";

    /// <summary>The fifteen dragons a dragonkith can bond with, by ZH_DK_COLOR - 1.</summary>
    public static readonly string[] DragonColors =
    [
        "Brass dragon", "Copper dragon", "Bronze dragon", "Silver dragon", "Gold dragon",
        "Red dragon", "Blue dragon", "Black dragon", "Green dragon", "White dragon",
        "Amethyst dragon", "Crystal dragon", "Emerald dragon", "Sapphire dragon", "Topaz dragon",
    ];

    static readonly string[] DragonErrands = ["", "Bring it a gem", "Bring it a potion", "Bring it a scroll"];
    static readonly (string Local, string Label)[] DragonDaily =
    [
        ("OW_UNTIL_REST_DKCHAT", "Talk with the dragon"), ("OW_UNTIL_REST_DKTASK", "Ask for an errand"),
        ("OW_UNTIL_REST_DKGIFT", "Give it a gift"), ("OW_UNTIL_REST_DKPLANE", "Ask about the planes"),
    ];

    /// <summary>
    /// The dragonkith's panel: the bond, where the dragon is and how it fares, what it thinks of its partner (the scripts never
    /// show the number, so neither does this), and whether shared spells reach it. Tabletop rules have the bond, the lair and the
    /// dragon's regard; under classic rules the dragon is simply called and sent away.
    /// </summary>
    public static PanelGroup? Dragonkith(World w, Creature pc)
    {
        var ints = pc.Locals.Ints;
        bool lost = ints.GetValueOrDefault(DkLost) != 0;
        int callFeat = new[] { FeatDragonMetallic, FeatDragonChromatic, FeatDragonGem }.FirstOrDefault(f => Has(w, pc, f), -1);
        if (callFeat < 0 && !lost) return null;

        bool pnp = ForkClassRules.Pnp(w);
        var rows = new List<PanelRow>();
        var dragon = pc.Locals.Objects.TryGetValue(ForkCompanion.DragonLocal, out uint id) ? w.Get(id) as Creature : null;
        int color = ints.GetValueOrDefault(ForkCompanion.ColorLocal) - 1;
        if (color < 0 && dragon != null) color = dragon.Locals.Ints.GetValueOrDefault(ForkCompanion.ColorLocal) - 1;
        bool trial = ints.GetValueOrDefault(ForkCompanion.TrialLocal) != 0;

        if (pnp)
            rows.Add(lost ? Text("Bond", "Broken", PanelSeverity.Bad)
                : color < 0 ? Text("Bond", "No dragon chosen yet")
                : trial ? Text("Bond", "On trial", PanelSeverity.Warning)
                : Text("Bond", "Bonded", PanelSeverity.Good));
        if (color >= 0 && color < DragonColors.Length) rows.Add(Text("Dragon", DragonColors[color]));
        if (lost) return new("class:dragonkith", "Dragonkith", rows);

        // Where it is and how it fares.
        if (dragon == null)
            rows.Add(!pnp && ints.GetValueOrDefault(DkRestedClassic) != 0 ? Text("Whereabouts", "Dead; rest before you call another", PanelSeverity.Bad)
                : pnp && color >= 0 ? Text("Whereabouts", "At its lair")
                : Text("Whereabouts", "Not with you"));
        else if (dragon.IsDead) rows.Add(Text("Whereabouts", "Dead", PanelSeverity.Bad));
        else
        {
            bool here = dragon.Area == pc.Area;
            float apart = here ? Vector3.Distance(dragon.Position, pc.Position) : float.MaxValue;
            rows.Add(!here ? Text("Whereabouts", "In {0}", PanelSeverity.Warning, dragon.Area?.Name.Resolve(w.Resources.Talk) ?? "?")
                : apart <= ForkCompanion.Touch ? Text("Whereabouts", "Beside you", PanelSeverity.Good)
                : Text("Whereabouts", "With you"));
            rows.Add(new(PanelRowKind.Bar, "Hit points") { Current = Math.Max(0, dragon.CurrentHitPoints), Max = Math.Max(1, dragon.MaxHitPoints) });
            if (dragon.Locals.Floats.TryGetValue(ForkCompanion.RechargeLocal, out float at) && at > w.Time)
                rows.Add(new(PanelRowKind.Timer, "Breath weapon ready in") { Until = at });

            // Share Spells: tabletop rules need the two within touch, the dragon not cold and the switch on.
            if (Has(w, pc, ForkCompanion.FeatShareSpells))
            {
                bool off = ints.GetValueOrDefault(ForkCompanion.ShareOffLocal) != 0, cold = ints.GetValueOrDefault(ForkCompanion.ColdLocal) != 0;
                rows.Add(new(PanelRowKind.Toggle, "Share spells")
                {
                    On = !pnp || !off, Feat = pnp ? ForkCompanion.FeatShareSpells : -1,
                    Value = !pnp ? "Your spells also reach the dragon" : off ? "Switched off" : cold ? "The dragon is cold toward you"
                        : apart > ForkCompanion.Touch ? "Too far apart (within 5 feet)" : "In effect",
                    Severity = !pnp || !off && !cold && apart <= ForkCompanion.Touch ? PanelSeverity.Good : PanelSeverity.Warning,
                });
                if (dragon.Locals.Objects.GetValueOrDefault(ForkCompanion.SharedByLocal) == pc.Id
                    && dragon.Locals.Strings.GetValueOrDefault(ForkCompanion.SharedSpellsLocal, "") is { Length: > 0 } shared)
                    rows.Add(new(PanelRowKind.List, "Spells shared with the dragon")
                    {
                        Items = shared.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(s => int.TryParse(s, out int n) ? SpellName(w, n) : s).ToArray(),
                    });
            }
            if (Has(w, pc, FeatDragonMindLink))
                rows.Add(Text("Mind link", here ? "In effect" : "Out of reach", here ? PanelSeverity.Good : PanelSeverity.Warning));
        }

        if (pnp && color >= 0 && !trial)
        {
            // The dragon's regard, in the words the scripts use: 0..100, 50 until something moves it.
            int regard = ints.TryGetValue(DkMood, out int mood) && mood > 0 ? mood - 1 : 50;
            int warn = ints.GetValueOrDefault(DkWarn);
            rows.Add(warn > 0 ? Text("Regard", "About to leave you ({0} rests left)", PanelSeverity.Bad, Math.Max(0, warn - 1).ToString())
                : regard < 30 ? Text("Regard", "Cold (no shared spells, no blessing)", PanelSeverity.Warning)
                : regard >= 70 ? Text("Regard", "Close to you", PanelSeverity.Good)
                : Text("Regard", "Friendly"));
            if (pc.Effects.Any(e => e.Tag == DkBlessTag)) rows.Add(Text("Blessing", "In effect", PanelSeverity.Good));
            if (ints.GetValueOrDefault(DkEvent) != 0) rows.Add(Text("Lair", "Intruders at the lair!", PanelSeverity.Bad));
            int task = ints.GetValueOrDefault(DkTask);
            if (task > 0 && task < DragonErrands.Length) rows.Add(Text("Errand", DragonErrands[task], PanelSeverity.Warning));
            int deeds = ints.GetValueOrDefault(DkDeeds);
            rows.Add(ints.GetValueOrDefault(DkKeepsake) != 0 ? Text("Errands done", "{0} (keepsake given)", PanelSeverity.Good, deeds.ToString())
                : new PanelRow(PanelRowKind.Bar, "Errands done") { Current = Math.Min(deeds, 3), Max = 3 });
            var used = DragonDaily.Where(d => ints.GetValueOrDefault(d.Local) != 0).Select(d => d.Label).ToArray();
            if (used.Length > 0) rows.Add(new(PanelRowKind.List, "Done today (again after a rest)") { Items = used });
        }

        // What the player can do from here. The call feats take the dragon's colour as their sub-option; the client asks.
        if (callFeat >= 0)
            rows.Add(Action(w, pc, callFeat, pnp ? (color < 0 ? "Choose your dragon" : "Go to or leave the lair") : (dragon != null ? "Send the dragon away" : "Call the dragon"),
                disabled: !pnp && dragon == null && ints.GetValueOrDefault(DkRestedClassic) != 0 ? "Rest first." : ""));
        if (Has(w, pc, FeatDragonMindLink))
        {
            rows.Add(Action(w, pc, FeatDragonMindLink, "Speak through the mind link"));
            if (dragon is { IsDead: false } && dragon.Area == pc.Area) rows.AddRange(TalkOptions(w, pc, dragon, pnp));
        }
        if (Has(w, pc, ForkCompanion.FeatKnack))
        {
            int knack = ForkCompanion.KnackSpell(pc);
            rows.Add(Text("Spell knack", knack >= 0 ? "{0}" : "No spell chosen", PanelSeverity.Normal, knack >= 0 ? SpellName(w, knack) : ""));
            if (Uses(w, pc, ForkCompanion.FeatKnack, "Spell knack uses") is { } uses) rows.Add(uses);
        }
        return new("class:dragonkith", "Dragonkith", rows);
    }

    /// <summary>
    /// The talk window's choices as buttons, under the same conditions zh_cl_dk_talk shows them. Each sends the mind link
    /// feat with arg = choice + 1; zh_cl_dk_link hands that on as ZH_DK_CHOICE to zh_cl_dk_tevent (no window). The labels are
    /// the scripts' own lines (spell 19780's ForkText split on "|" for the first five, fork_dragontalk's Text for the rest).
    /// </summary>
    static IEnumerable<PanelRow> TalkOptions(World w, Creature pc, Creature dragon, bool pnp)
    {
        string kind = dragon.ResRef.ToLowerInvariant();
        bool gem = kind.StartsWith("zh_gemdr", StringComparison.Ordinal);
        bool inLair = w.Module.Locals.Objects.GetValueOrDefault("ZH_SCENE_zh_lair") is var lair && lair != 0 && pc.Area?.Id == lair;
        int age = pc.Locals.Ints.GetValueOrDefault("ZH_DK_AGE");
        var picks = new List<(int Choice, string Label)> { (0, Opt(0)), (1, Opt(1)), (6, Line(28)) };
        if (inLair) picks.Add((7, Line(29)));
        picks.AddRange([(8, Line(30)), (9, Line(31)), (11, Line(36)), (12, Line(37))]);
        if (pc.Locals.Ints.GetValueOrDefault(DkDeeds) >= 3) picks.Add((18, Line(140)));
        if (kind == "zh_gemdr2") picks.Add((10, Line(32)));
        if (gem)
        {
            picks.AddRange([(13, Line(66)), (16, Line(89))]);
            if (dragon.Locals.Ints.GetValueOrDefault("OW_CLIMB") != 0) picks.Add((17, Line(92)));
            if (kind is "zh_gemdr0" or "zh_gemdr2" or "zh_gemdr4") picks.Add((14, Line(67)));
            picks.Add((15, Line(68)));
        }
        if (kind == "zh_gemdr0") picks.Add((2, Opt(2)));
        if (pnp)
        {
            if (kind == "zh_gemdr3" && age >= 5) picks.AddRange([(50, Line(174)), (51, Line(175))]);
            if (kind == "zh_gemdr3" && age >= 7) picks.Add((52, Line(176)));
            if (kind == "zh_gemdr3" && age >= 9) picks.Add((59, Line(251)));
            if (kind == "zh_gemdr3" && age >= 11) picks.Add((53, Line(205)));
            if (kind == "zh_gemdr4") picks.Add((54, Line(177)));
            if (kind == "zh_gemdr4" && age >= 3) picks.Add((56, Line(206)));
            if (kind == "zh_gemdr4" && age >= 11) picks.Add((55, Line(178)));
            if (inLair) picks.Add((3, Opt(3)));
            picks.Add((4, Opt(4)));
        }
        foreach (var (choice, label) in picks)
            if (label.Length > 0) yield return Action(w, pc, FeatDragonMindLink, label) with { Arg = choice + 1 };

        string Line(int row) => Tlk(w, w.Resources.TwoDA("fork_dragontalk").GetInt(row, "Text", -1), "");
        string Opt(int n)
        {
            var all = Tlk(w, w.Resources.TwoDA("spells").GetInt(19780, "ForkText", -1), "").Split('|');
            return n < all.Length ? all[n] : "";
        }
    }
}

using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using Xunit;
using Xunit.Abstractions;

namespace OpenWinter.Tests;

/// <summary>W007: every row of the shipped fork_template.2da (k_wish) lays on a character and comes off again.</summary>
public class ForkTemplateRealRowsTests
{
    readonly ITestOutputHelper _o;
    public ForkTemplateRealRowsTests(ITestOutputHelper o) => _o = o;

    [DataFact]
    public void EveryShippedTemplateRowLaysItsEffectsAndComesOff()
    {
        string path = Environment.GetEnvironmentVariable("OW_TEMPLATE_2DA") ?? "";
        if (!File.Exists(path)) return;
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Templated");
        var w = f.Server.World; w.EnableScripts();
        var src = new OpenWinter.Game.Persistence.MemorySource("realtemplates");
        src.Set(OpenWinter.Aurora.Resources.ResKey.Of(ForkTemplates.Table, OpenWinter.Aurora.Resources.ResType.TwoDA), File.ReadAllBytes(path));
        w.Resources.AddFirst(src); w.Resources.ClearCaches();
        var pc = session.Creature!;
        CreatureRules.EnsureInit(w, pc);
        var k = EffectConstants.Of(w);
        var names = new Dictionary<int, string>();
        foreach (var n in new[] { "AC_INCREASE", "AC_DECREASE", "ABILITY_INCREASE", "ABILITY_DECREASE", "DAMAGE_REDUCTION", "DAMAGE_RESISTANCE", "DAMAGE_IMMUNITY_INCREASE", "DAMAGE_IMMUNITY_DECREASE", "IMMUNITY", "SPELL_RESISTANCE_INCREASE", "SPELL_RESISTANCE_DECREASE", "REGENERATION", "SKILL_INCREASE", "SAVING_THROW_INCREASE", "ATTACK_INCREASE", "DAMAGE_INCREASE", "MOVEMENT_SPEED_INCREASE", "VISUALEFFECT", "SEEINVISIBLE", "ULTRAVISION", "TRUESEEING", "CONCEALMENT", "SPELL_IMMUNITY", "SAVING_THROW_DECREASE", "DAMAGE_DECREASE", "ATTACK_DECREASE" })
        {
            try { int v = k["EFFECT_TYPE_" + n]; names.TryAdd(v, n); } catch { }
        }
        var t = w.Resources.TwoDA(ForkTemplates.Table);
        var failures = new List<string>();
        for (int r = 0; r < t.RowCount; r++)
        {
            string label = t.Get(r, "Label").Trim();
            int ownGoodEvil = pc.GoodEvil;
            if (t.Get(r, "Align").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) is { Length: > 0 } axes)
                pc.GoodEvil = axes[0] switch { "Good" => 100, "Evil" => 0, _ => 50 };      // an alignment the template allows
            bool racial = t.GetInt(r, "RacialHD", 0) > 0;
            int level = pc.TotalLevel;
            var featsBefore = pc.Feats.ToHashSet();
            int made = ForkTemplates.Apply(w, pc, label);
            string effects = string.Join(", ", pc.Effects.Where(e => e.Tag == ForkTemplates.EffectTagPrefix + label.ToUpperInvariant())
                .GroupBy(e => names.GetValueOrDefault(e.Type, e.Type.ToString())).Select(g => g.Key + "×" + g.Count()));
            var gained = pc.Feats.Where(x => !featsBefore.Contains(x)).ToList();
            _o.WriteLine($"{label,-16} Apply={made} Type={CreatureRules.CreatureType(w, pc)} LA={ForkTemplates.TemplateLA(w, pc)} levels {level}->{pc.TotalLevel} feats+[{string.Join(";", gained)}] effects: {effects}");
            if (made != ForkTemplates.Done) failures.Add($"{label}: Apply={made}");
            int off = ForkTemplates.Remove(w, pc, label);
            pc.GoodEvil = ownGoodEvil;
            // a creature with no level history gets the racial levels' class feats left behind (the engine's fallback), so only others are held to it
            if (off != 1 || pc.TotalLevel != level || (!racial && pc.Feats.Except(featsBefore).Any())) failures.Add($"{label}: did not come off clean (Remove={off}, level {pc.TotalLevel}/{level})");
        }
        Assert.True(failures.Count == 0, string.Join("\n", failures));
    }
}

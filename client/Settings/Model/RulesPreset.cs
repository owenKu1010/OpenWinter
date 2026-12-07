using System.Text.Json;
using OpenWinter.Game;

namespace OpenWinter.Client.Preferences;

/// <summary>
/// The choices of the rules page as one text, to copy or save for another player (group-friend wish, 12-07). What a text
/// doesn't name, or names wrongly, stays as it is, so an older text still reads.
/// </summary>
public static class RulesPreset
{
    public const string Format = "openwinter-ruleset";
    public const int MaxLength = 64 * 1024;

    public static string Write(GameSettings s)
    {
        var g = s.Gameplay;
        var c = s.Convenience;
        return JsonSerializer.Serialize(new Dictionary<string, object>
        {
            ["format"] = Format, ["version"] = 2,
            ["chargen"] = g.PnpCharGenRule, ["turnRules"] = s.Interface.TurnRules, ["looseRecovery"] = s.Interface.LooseManeuverRecovery,
            ["armorBonus"] = g.PnpArmorBonus, ["critNoStack"] = g.PnpCritNoStack, ["itemNoStack"] = g.PnpItemNoStack,
            ["hasteNoDoubleCast"] = g.HasteNoDoubleCast, ["neutralCleric"] = g.NeutralClericsInflict,
            ["pnpOff"] = g.PnpOff, ["pnpOff2"] = g.PnpOff2, ["pnpOff3"] = g.PnpOff3, ["systems"] = g.Systems,
            ["expertise"] = g.PnpExpertise, ["powerAttack"] = g.PnpPowerAttack, ["prcSwitches"] = g.PrcSwitches, ["racialHitDice"] = g.RacialHitDice,
            ["charGenRoll"] = c.CharGenRoll, ["unlimitedCantrips"] = c.UnlimitedCantrips, ["archvAllSpells"] = c.ArchvAllSpells,
            ["fiveESpellPrep"] = c.FiveESpellPrep, ["buffInstant"] = c.BuffInstant, ["epicAttacks"] = c.EpicAttacks,
        }, new JsonSerializerOptions { WriteIndented = true });
    }

    /// <summary>Takes the text's choices into <paramref name="s"/>; false when it is no rules text, and then nothing changes.</summary>
    public static bool Read(string? text, GameSettings s)
    {
        if (string.IsNullOrWhiteSpace(text) || text.Length > MaxLength) return false;
        JsonDocument doc;
        try { doc = JsonDocument.Parse(text); }
        catch (JsonException) { return false; }
        using (doc)
        {
            var r = doc.RootElement;
            if (r.ValueKind != JsonValueKind.Object || !r.TryGetProperty("format", out var format)
                || format.ValueKind != JsonValueKind.String || format.GetString() != Format) return false;
            bool Is(string key, bool now) => r.TryGetProperty(key, out var v) && v.ValueKind is JsonValueKind.True or JsonValueKind.False ? v.GetBoolean() : now;
            int Of(string key, int now, int max) =>
                r.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out int n) && n >= 0 && n <= max ? n : now;
            // a mask may use bit 31 (PlaneTraits), so no n >= 0 test: only bits that name a rule
            int Bits(string key, int now, int first)
            {
                int mask = 0;
                foreach (var rule in Enum.GetValues<PnpRule>())
                    if ((int)rule - first is >= 0 and < 32 and var bit) mask |= 1 << bit;
                return r.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out int n) && (n & ~mask) == 0 ? n : now;
            }
            string? Str(string key) => r.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

            var g = s.Gameplay;
            var c = s.Convenience;
            g.PnpCharGenRule = Of("chargen", g.PnpCharGenRule, 3);
            s.Interface.TurnRules = Of("turnRules", s.Interface.TurnRules, 1);
            s.Interface.LooseManeuverRecovery = Is("looseRecovery", s.Interface.LooseManeuverRecovery);
            g.PnpArmorBonus = Is("armorBonus", g.PnpArmorBonus);
            g.PnpCritNoStack = Is("critNoStack", g.PnpCritNoStack);
            g.PnpItemNoStack = Is("itemNoStack", g.PnpItemNoStack);
            g.HasteNoDoubleCast = Is("hasteNoDoubleCast", g.HasteNoDoubleCast);
            g.NeutralClericsInflict = Is("neutralCleric", g.NeutralClericsInflict);
            g.PnpOff = Bits("pnpOff", g.PnpOff, 0);
            g.PnpOff2 = Bits("pnpOff2", g.PnpOff2, 32);
            g.PnpOff3 = Bits("pnpOff3", g.PnpOff3, 64);
            if (Str("systems") is { } systems)
            {
                var pasted = new GameplaySettings { Systems = systems };
                g.Systems = "";
                foreach (var (code, on) in pasted.SystemChoices()) g.ChooseSystem(code, on);
            }
            g.PnpExpertise = Is("expertise", g.PnpExpertise);
            g.PnpPowerAttack = Is("powerAttack", g.PnpPowerAttack);
            if (Str("prcSwitches") is { } prc)
                g.PrcSwitches = OpenWinter.Game.Rules.PrcSwitchCatalog.Format(OpenWinter.Game.Rules.PrcSwitchCatalog.Parse(prc));
            g.RacialHitDice = Of("racialHitDice", g.RacialHitDice, 2);
            c.CharGenRoll = Is("charGenRoll", c.CharGenRoll);
            c.UnlimitedCantrips = Is("unlimitedCantrips", c.UnlimitedCantrips);
            c.ArchvAllSpells = Is("archvAllSpells", c.ArchvAllSpells);
            c.FiveESpellPrep = Is("fiveESpellPrep", c.FiveESpellPrep);
            c.BuffInstant = Is("buffInstant", c.BuffInstant);
            c.EpicAttacks = Is("epicAttacks", c.EpicAttacks);
            return true;
        }
    }
}

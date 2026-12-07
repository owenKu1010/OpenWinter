using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 382 (a leopard's Hide +8 in tall grass, a crocodile's +8 in water; tabletop rules only): the creature string
/// OW_SKILL_IF = "skill:bonus:condition;skill:bonus:condition". Skill is a skills.2da row or Label (Hide), bonus a number
/// (untyped, added to the skill total, so to every check and the sheet), condition where the creature has to be:
/// grass = on a grass tile (surfacemat Label Grass) or in forest land (<see cref="ForkTerrain"/>), water = swimming or on
/// a water tile, terrain:Name = on that <see cref="Terrain"/>. Also OW_TAKE10 (<see cref="TakesTen"/>). An unknown condition never holds. Several entries add up.
/// </summary>
public static class ForkSkillIf
{
    public const string Local = "OW_SKILL_IF", TakeTenLocal = "OW_TAKE10", FeatTable = "fork_feat_take10";

    /// <summary>
    /// Request 386 (an ape's Climb under threat; tabletop rules only): the creature string OW_TAKE10 lists skills.2da rows
    /// (";" between, a Label works too) it may take 10 on at any time. As the other take-10 abilities do, the check takes 10
    /// instead of rolling when 10 plus the rank already meets the DC, and rolls otherwise.
    /// </summary>
    public static bool TakesTen(World w, Creature c, int skill)
    {
        if (!Combat.ForkClassRules.Pnp(w)) return false;
        var feats = w.Resources.TwoDA(FeatTable);   // request 605: a feat that lets its holder take 10 on a skill (blank Skill: on all)
        for (int r = 0; r < feats.RowCount; r++)
            if (feats.GetInt(r, "Skill", skill) == skill && CreatureRules.HasFeat(w, c, feats.GetInt(r, "Feat", -1), ignoreUses: true)) return true;
        if (ForkSkillMastery.Takes(w, c, skill)) return true;                      // request 605: the skills a Skill Mastery feat's holder picked
        if (c.Locals.Strings.GetValueOrDefault(TakeTenLocal) is not { Length: > 0 } list) return false;
        string? label = null;
        foreach (var part in list.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            if (int.TryParse(part, out int row) ? row == skill : (label ??= w.Resources.TwoDA("skills").Get(skill, "Label")).Equals(part, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    public static int Bonus(World w, Creature c, int skill)
    {
        if (!Combat.ForkClassRules.Pnp(w) || c.Locals.Strings.GetValueOrDefault(Local) is not { Length: > 0 } list) return 0;
        string? label = null;
        int sum = 0;
        foreach (var part in list.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var f = part.Split(':', 3, StringSplitOptions.TrimEntries);
            if (f.Length < 3 || !int.TryParse(f[1], out int amount)) continue;
            bool isSkill = int.TryParse(f[0], out int row) ? row == skill
                : (label ??= w.Resources.TwoDA("skills").Get(skill, "Label")).Equals(f[0], StringComparison.OrdinalIgnoreCase);
            if (isSkill && Holds(w, c, f[2])) sum += amount;
        }
        return sum;
    }

    /// <summary>Whether the creature is where the condition says.</summary>
    public static bool Holds(World w, Creature c, string condition)
    {
        if (c.Area is not { } area) return false;
        string key = condition.Trim();
        switch (key.ToLowerInvariant())
        {
            case "water": return InWater(w, c);
            case "grass":
                return !CreatureRules.IsFlying(c) && (w.Resources.TwoDA("surfacemat").Get(area.Walkmesh.SurfaceAt(c.Position), "Label").Contains("grass", StringComparison.OrdinalIgnoreCase)
                    || ForkTerrain.Of(w, c) == Terrain.Forest);
        }
        return key.StartsWith("terrain:", StringComparison.OrdinalIgnoreCase)
            && Enum.TryParse<Terrain>(key[8..].Trim(), ignoreCase: true, out var want) && ForkTerrain.Of(w, c) == want;
    }

    static bool InWater(World w, Creature c) => CreatureRules.IsSwimming(w, c)
        || !CreatureRules.IsFlying(c) && c.Area is { } a && (w.Resources.TwoDA("surfacemat").Get(a.Walkmesh.SurfaceAt(c.Position), "IsWater") == "1"
            || a.Walkmesh.Swimming.GroundHeight(c.Position.X, c.Position.Y, c.Position.Z) != null && a.Walkmesh.GroundHeight(c.Position.X, c.Position.Y, c.Position.Z) == null);
}

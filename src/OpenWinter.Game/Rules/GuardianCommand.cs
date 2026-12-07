using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Requests;

namespace OpenWinter.Game.Rules;

/// <summary>
/// What the wearer of a shield guardian's amulet tells it to do (MM 3.5; the engine side is <see cref="ForkShieldGuardian"/>, request 431):
/// shield other on and off, a spell of up to 4th level cast into it, and that spell let go at a creature. Guarding is the usual "guard me"
/// order. Tabletop rules.
/// </summary>
public static class GuardianCommand
{
    /// <summary>How near (metres) the guardian has to be for a spell to be cast into it.</summary>
    public const float StoreReach = 10f;
    /// <summary>How far (metres) from the guardian a creature is listed as a target of its kept spell.</summary>
    const float ReleaseReach = 20f;

    /// <summary>The guardian whose amulet the creature wears; null with none.</summary>
    public static Creature? Of(World w, Creature c) =>
        w.Inventory.AllItems(c).Select(i => i.Locals.Ints.TryGetValue(ForkShieldGuardian.GolemLocal, out int id) ? w.Get<Creature>(unchecked((uint)id)) : null)
            .FirstOrDefault(g => g is { IsDestroyed: false } && ForkShieldGuardian.IsGuardian(g) && ForkShieldGuardian.WearerOf(w, g) == c);

    static float Distance(Creature a, Creature b) => System.Numerics.Vector3.Distance(a.Position, b.Position);

    /// <summary>The spells the wearer could cast into the guardian now.</summary>
    public static List<StaffMaking.Candidate> Spells(World w, Creature c) =>
        StaffMaking.Candidates(w, c).Where(s => w.Resources.TwoDA("spells").GetInt(s.Spell, "Innate", 99) <= ForkShieldGuardian.MaxStoredLevel).ToList();

    public static string Shield(World w, Creature c, bool on)
    {
        if (Of(w, c) is not { } golem) return "Wear your shield guardian's amulet.";
        return ForkShieldGuardian.Shield(w, golem, on) == 1 ? "" : "The guardian can't shield you now.";
    }

    /// <summary>Casts one of the wearer's spells into the guardian: the casting is used up. "" or why not.</summary>
    public static string Store(World w, Creature c, int spell)
    {
        if (Of(w, c) is not { } golem) return "Wear your shield guardian's amulet.";
        if (golem.Area != c.Area || Distance(golem, c) > StoreReach) return "The guardian is too far away.";
        if (golem.Locals.Ints.GetValueOrDefault(ForkShieldGuardian.SpellLocal) != 0) return "The guardian holds a spell already.";
        if (Spells(w, c).All(s => s.Spell != spell)) return "A guardian holds a spell of up to 4th level that you can cast.";
        if (!w.System<ItemCreationJobs>().CastDay(c, spell.ToString())) return "That spell isn't at hand.";
        int level = Math.Max(0, w.Resources.TwoDA("spells").GetInt(spell, "Innate", 0));
        int ability = new[] { NwRules.AbilityInt, NwRules.AbilityWis, NwRules.AbilityCha }.Max(a => CreatureRules.AbilityModifier(w, c, a));
        return ForkShieldGuardian.Store(w, golem, spell, ItemEnchanting.MakerCasterLevel(w, c), 10 + level + Math.Max(0, ability)) == 1
            ? "" : "The guardian can't take that spell.";
    }

    public static string Release(World w, Creature c, Creature? target)
    {
        if (Of(w, c) is not { } golem) return "Wear your shield guardian's amulet.";
        return ForkShieldGuardian.Release(w, golem, target) == 1 ? "" : "The guardian holds no spell, or there is no such target.";
    }

    static void Send(Request r)
    {
        var w = r.World;
        var golem = Of(w, r.Player);
        int held = (golem?.Locals.Ints.GetValueOrDefault(ForkShieldGuardian.SpellLocal) ?? 0) - 1;
        string Name(int spell) => ItemCreation.SpellName(w, spell);
        w.Output?.Notify("guardian-open", r.Player, new
        {
            name = golem?.Name.Resolve(w.Resources.Talk) ?? "",
            sharing = golem?.Locals.Ints.GetValueOrDefault(ForkShieldGuardian.ShareLocal) == 1,
            stored = golem != null && held >= 0 ? Name(held) : "",
            spells = golem != null && held < 0 ? Spells(w, r.Player).Select(s => new { spell = s.Spell, name = Name(s.Spell) }).ToArray() : [],
            targets = golem?.Area != null && held >= 0
                ? golem.Area.Objects.OfType<Creature>().Where(o => o != golem && !o.IsDestroyed && !o.IsDead && Distance(golem, o) <= ReleaseReach)
                    .OrderBy(o => Distance(golem, o)).Select(o => new { id = o.Id, name = o.Name.Resolve(w.Resources.Talk) }).ToArray()
                : [],
        }, r.Player);
    }

    static void Answer(Request r, string why)
    {
        if (why.Length > 0) r.World.Output?.SendMessage(r.Player, why);
        Send(r);
    }

    [ClientRequest("guardian-open")]
    static void Open(Request r) => Send(r);

    [ClientRequest("guardian-shield")]
    static void ShieldRequest(Request r) => Answer(r, Shield(r.World, r.Player, r.Bool("on")));

    [ClientRequest("guardian-store")]
    static void StoreRequest(Request r) => Answer(r, Store(r.World, r.Player, r.Int("spell", -1)));

    [ClientRequest("guardian-release")]
    static void ReleaseRequest(Request r) => Answer(r, Release(r.World, r.Player, r.Obj<Creature>("target")));
}

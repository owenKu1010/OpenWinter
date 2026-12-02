using System.Numerics;
using System.Runtime.CompilerServices;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// 接口 176: a familiar's (and the arcane hierophant's animal companion's) bond with its master, PHB 3.5 p.52–53.
/// <list type="bullet">
/// <item>Empathic link: with the master's local <see cref="LinkLocal"/> = 1 (PnP rules), the master learns when the
/// associate drops below half its hit points, is charmed, dominated or frightened, or gets out of range (another area,
/// or more than a mile). Each fires the NWNX event <see cref="LinkEvent"/> on the associate (MASTER, REASON); a line to
/// the master follows unless a subscriber skips it.</item>
/// <item>Speak with master: an associate with the local <see cref="MasterLocal"/> = 1 speaks so only its master
/// understands; everyone else hears <see cref="Noise"/>.</item>
/// <item>Speak with animals of its kind: the local <see cref="KindLocal"/> (a racial type, or 1000 + an appearance)
/// names whom a creature can talk with; <see cref="CanSpeakWith"/> asks it.</item>
/// </list>
/// The classic rules have none of these: nobody sets the locals, and the link and the master's speech stay off.
/// </summary>
public static class ForkFamiliarBond
{
    public const string LinkLocal = "OW_EMPATHIC_LINK", MasterLocal = "OW_SPEAK_MASTER", KindLocal = "OW_SPEAK_KIND",
        LinkEvent = "OW_ON_EMPATHIC_LINK";
    public const string Hurt = "HURT", Charmed = "CHARMED", Dominated = "DOMINATED", Frightened = "FRIGHTENED", Far = "FAR";
    /// <summary>What the others hear of an associate speaking with its master.</summary>
    public const string Noise = "（动物的叫声）";
    /// <summary>One mile, the empathic link's reach.</summary>
    public const float Mile = 1609.344f;
    /// <summary>Above this, <see cref="KindLocal"/> is an appearance (value - 1000); below it, a racial type.</summary>
    public const int AppearanceBase = 1000;
    const double CheckEvery = 1;

    sealed class State { public double Next; public uint Master = GameObject.InvalidId; public HashSet<string> On = new(); }
    static readonly ConditionalWeakTable<Creature, State> States = new();

    /// <summary>
    /// Checks an associate's empathic link once a second, telling its master what newly happened. Charm and
    /// domination can take the associate out of its master's service for a while; the link still knows whose it was.
    /// </summary>
    public static void Step(World w, Creature c)
    {
        if (c.IsDestroyed) return;
        State? st;
        if (c.Master != GameObject.InvalidId) st = States.GetOrCreateValue(c);
        else if (!States.TryGetValue(c, out st)) return;
        if (w.Time < st.Next) return;
        st.Next = w.Time + CheckEvery;
        uint id = c.Master;
        if (id == GameObject.InvalidId && Controlled(c)) id = st.Master;
        st.Master = id;
        if (w.Get(id) is not Creature master || master.Locals.Ints.GetValueOrDefault(LinkLocal) != 1 || !Combat.ForkClassRules.Pnp(w))
        {
            st.On.Clear();
            if (id == GameObject.InvalidId) States.Remove(c);
            return;
        }
        var now = Reasons(w, c, master);
        foreach (var reason in now)
            if (st.On.Add(reason)) Tell(w, c, master, reason);
        st.On.IntersectWith(now);
    }

    static bool Controlled(Creature c) =>
        c.Effects.Any(e => e.Type is Combat.CombatK.EffectCharmed or Combat.CombatK.EffectDominated);

    static HashSet<string> Reasons(World w, Creature c, Creature master)
    {
        var r = new HashSet<string>();
        if (c.IsDead || c.MaxHitPoints > 0 && c.CurrentHitPoints * 2 < c.MaxHitPoints) r.Add(Hurt);
        if (c.Effects.Any(e => e.Type == Combat.CombatK.EffectCharmed)) r.Add(Charmed);
        if (c.Effects.Any(e => e.Type == Combat.CombatK.EffectDominated)) r.Add(Dominated);
        if (c.Effects.Any(e => e.Type == Combat.CombatK.EffectFrightened)) r.Add(Frightened);
        if (c.Area == null || master.Area != c.Area || Vector3.Distance(c.Position, master.Position) > Mile) r.Add(Far);
        return r;
    }

    static void Tell(World w, Creature c, Creature master, string reason)
    {
        if (Nwnx.NwnxEvent.Begin(w, LinkEvent, c)?.Add("MASTER", master).Add("REASON", reason).Fire() == true) return;
        if (!master.IsPC || w.Output is not { } output) return;
        string name = c.Name.Resolve(w.Resources.Talk);
        output.SendMessage(master, reason switch
        {
            Hurt => $"你感到{name}的痛苦：它受了重伤。",
            Charmed => $"你感到{name}的心意变了：它被魅惑了。",
            Dominated => $"你感到{name}被别人的意志压住：它被支配了。",
            Frightened => $"你感到{name}的恐惧。",
            _ => $"你和{name}的情感联结远得感觉不到了。",
        });
    }

    /// <summary>The master who alone understands <paramref name="speaker"/> (PnP rules, local <see cref="MasterLocal"/> = 1), or null.</summary>
    public static Creature? MasterOnly(World w, GameObject speaker) =>
        speaker is Creature { Master: not GameObject.InvalidId } c && c.Locals.Ints.GetValueOrDefault(MasterLocal) == 1
            && Combat.ForkClassRules.Pnp(w) && w.Get(c.Master) is Creature master ? master : null;

    /// <summary>
    /// Whether <paramref name="listener"/> understands an associate speaking with its master: the master itself, or one
    /// who can talk with its kind (<see cref="CanSpeakWith"/>).
    /// </summary>
    public static bool Understands(Creature listener, Creature speaker, Creature master) =>
        listener == master || listener == speaker || CanSpeakWith(listener, speaker);

    /// <summary>
    /// Whether <paramref name="talker"/> can talk with <paramref name="target"/> through its <see cref="KindLocal"/>
    /// (a racial type, or 1000 + an appearance; a speak with animals spell sets the animal racial type), or the
    /// other way round. Associates and their masters always can.
    /// </summary>
    public static bool CanSpeakWith(Creature talker, Creature target)
    {
        if (talker == target || talker.Master == target.Id || target.Master == talker.Id) return true;
        return Fits(talker, target) || Fits(target, talker);
    }

    static bool Fits(Creature who, Creature other)
    {
        if (!who.Locals.Ints.TryGetValue(KindLocal, out int kind) || kind <= 0) return false;
        return kind >= AppearanceBase ? other.AppearanceType == kind - AppearanceBase : other.Race == kind;
    }
}

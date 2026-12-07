using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Requests;

/// <summary>Request 462: the answers to a script's <c>OW_PromptText</c> and <c>OW_PickCreature</c> (see <see cref="ForkPrompt"/>).</summary>
static class PromptRequests
{
    [ClientRequest("prompt-text-answer")]
    static void Text(Request r) => ForkPrompt.Answer(r.World, r.Player, r.Int("id"), pick: false, r.Str("text"), -1, r.Bool("cancel"));

    [ClientRequest("wish-answer")]
    static void Wish(Request r) => ForkChoiceSpells.Answer(r.World, r.Player, r.Int("id"), r.Int("spell", -1), r.Obj<OpenWinter.Game.Objects.GameObject>("target"),
        r.Bool("point") ? new System.Numerics.Vector3(r.Float("x"), r.Float("y"), r.Float("z")) : null, r.Bool("cancel"));

    [ClientRequest("rod-release")]
    static void RodRelease(Request r) => ForkRods.ReleaseFixed(r.World, r.Player, (uint)r.Int("item"));

    [ClientRequest("rod-recall")]
    static void RodRecall(Request r) => ForkRods.RecallSnake(r.World, r.Player);

    [ClientRequest("rod-push")]
    static void RodPush(Request r) => ForkRods.PushFixed(r.World, r.Player, (uint)r.Int("item"));

    [ClientRequest("weapon-pull")]
    static void WeaponPull(Request r) { if (r.World.Get<OpenWinter.Game.Objects.Item>((uint)r.Int("item")) is { } item) OpenWinter.Game.Combat.ForkGolems.Pull(r.World, r.Player, item); }

    [ClientRequest("prompt-choice-answer")]
    static void Choice(Request r) => ForkPrompt.AnswerChoice(r.Player, r.Int("id"), r.Int("index", -1), r.Bool("cancel"));

    [ClientRequest("pick-creature-answer")]
    static void Pick(Request r) => ForkPrompt.Answer(r.World, r.Player, r.Int("id"), pick: true, "", r.Int("index", -1), r.Bool("cancel"));
}

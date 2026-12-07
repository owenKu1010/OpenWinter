using Godot;

namespace OpenWinter.Client;

public partial class Main
{
    /// <summary>
    /// --verify-mounts: the mount panel (W027 / 705) handed what J2's requests will send, from K's fork_mountshop draft
    /// (Q's blueprints aren't in the content yet: the stand shows a horse): the Buy page, then My mounts with one mount
    /// following and its lessons listed (one greyed with its reason). Shots 87_mount_*.
    /// </summary>
    async Task VerifyMounts(string dir)
    {
        if (UI.MountShopWindow.Instance is not { } w) return;
        if (FindNode(GetTree().Root, n => n is UI.Hud) is UI.Hud hud) HidePopups(hud);
        if (Spellbook.Visible) Spellbook.Toggle();
        void Feed(string kind, string json) => w.OnNotify(new OpenWinter.Net.NotifyMessage { Kind = kind, Subject = _session.ControlledId, Json = json });
        w.Open();
        Feed("mount-shop", """
            {"gold":800,"rows":[{"row":0,"name":"轻型马","price":75,"size":"L","trained":"RIDE","resref":"zh_mt_lhorse","young":false,"weeks":0},
                     {"row":1,"name":"重型马","price":200,"size":"L","trained":"RIDE","resref":"zh_mt_hhorse","young":false,"weeks":0},
                     {"row":2,"name":"矮种马","price":30,"size":"M","trained":"RIDE","resref":"zh_mt_pony","young":false,"weeks":0},
                     {"row":3,"name":"轻型战马","price":150,"size":"L","trained":"WAR","resref":"zh_mt_lwhorse","young":false,"weeks":0},
                     {"row":5,"name":"马驹","price":25,"size":"M","trained":"","resref":"zh_mt_foal","young":true,"weeks":52}]}
            """);
        await Wait(1.5);
        await Shot(dir, "87_mount_shop");
        w.Open(1);
        // what J2's engine (zh-api-race 829ff8b1) sends: trick and task rows, hp -1 while stabled, fee in gp, result codes
        Feed("mount-owned", """
            {"stableFee":"5 银币/天","mounts":[{"id":1,"row":3,"name":"轻型战马","hp":22,"max":22,"creature":77,"tricks":[0,1,2],"trickNames":["攻击","跟随","待命"],"task":3,"taskName":"战斗","stabled":false,"following":true,"fee":0,"young":false,"bags":true,"training":null},
                                     {"id":2,"row":5,"name":"马驹","hp":-1,"max":-1,"creature":2130706432,"tricks":[],"task":-1,"stabled":true,"following":false,"fee":3,"young":true,"bags":false,"training":{"kind":"raise","row":-1,"daysLeft":300}}]}
            """);
        Feed("mount-training", """
            {"id":1,"options":[{"kind":"trick","row":5,"name":"保护","dc":20,"weeks":1,"result":1},
                               {"kind":"trick","row":9,"name":"追踪","dc":20,"weeks":1,"result":-9},
                               {"kind":"task","row":3,"name":"战斗","dc":20,"weeks":3,"result":-7}]}
            """);
        await Wait(1.5);
        await Shot(dir, "87_mount_owned");
        Feed("mount-gear", """
            {"id":1,"saddle":2,"bags":-1,"bridle":0,"barding":-1,"gold":800,
             "options":[{"kind":"saddle","row":1,"name":"骑乘鞍","price":10,"canBuy":true,"reason":""},
                        {"kind":"saddle","row":2,"name":"军用鞍","price":20,"canBuy":true,"reason":""},
                        {"kind":"bags","row":4,"name":"鞍囊","price":4,"canBuy":true,"reason":""},
                        {"kind":"bridle","row":0,"name":"马辔与缰绳","price":2,"canBuy":true,"reason":""},
                        {"kind":"barding","row":5,"name":"链甲马铠","price":600,"canBuy":false,"reason":"money"}]}
            """);
        Feed("mount-state", """{"action":"retrieve","id":2,"result":-3,"gold":0,"mounts":[{"id":1,"row":3,"name":"轻型战马","hp":22,"max":22,"creature":77,"tricks":[0,1,2],"trickNames":["攻击","跟随","待命"],"task":3,"taskName":"战斗","stabled":false,"following":true,"fee":0,"young":false,"bags":true,"training":null},{"id":2,"row":5,"name":"马驹","hp":-1,"max":-1,"creature":2130706432,"tricks":[],"task":-1,"stabled":true,"following":false,"fee":3,"young":true,"bags":false,"training":{"kind":"raise","row":-1,"daysLeft":300}}]}""");
        await Wait(1);
        if (FindNode(w, n => n is ScrollContainer sc && sc.GetParent() is VBoxContainer) is ScrollContainer detail) detail.ScrollVertical = 100000;
        await Wait(0.4);
        await Shot(dir, "87_mount_gear");
        w.Visible = false;
    }
}

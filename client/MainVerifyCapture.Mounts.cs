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
            {"rows":[{"row":0,"name":"轻型马","price":75,"size":"L","trained":"RIDE","resref":"zh_mt_lhorse"},
                     {"row":1,"name":"重型马","price":200,"size":"L","trained":"RIDE","resref":"zh_mt_hhorse"},
                     {"row":2,"name":"矮种马","price":30,"size":"M","trained":"RIDE","resref":"zh_mt_pony"},
                     {"row":3,"name":"轻型战马","price":150,"size":"L","trained":"WAR","resref":"zh_mt_lwhorse"},
                     {"row":4,"name":"重型战马","price":400,"size":"L","trained":"WAR","resref":"zh_mt_hwhorse"}]}
            """);
        await Wait(1.5);
        await Shot(dir, "87_mount_shop");
        w.Open(1);
        Feed("mount-owned", """
            {"stableFee":0,"mounts":[{"id":1,"name":"轻型战马","row":3,"hp":22,"max":22,"tricks":["攻击","跟随","待命"],"task":"战斗用骑乘","stabled":false,"following":true,"training":null},
                                     {"id":2,"name":"矮种马","row":2,"hp":11,"max":11,"tricks":[],"task":"骑乘","stabled":true,"following":false,"training":{"kind":"trick","row":4,"daysLeft":5}}]}
            """);
        Feed("mount-train", """
            {"id":1,"lessons":[{"kind":"trick","row":5,"name":"保护","dc":20,"weeks":1,"can":true,"why":""},
                               {"kind":"trick","row":9,"name":"追踪","dc":20,"weeks":1,"can":false,"why":"Needs the scent ability."},
                               {"kind":"task","row":3,"name":"战斗","dc":20,"weeks":3,"can":true,"why":""}]}
            """);
        await Wait(1.5);
        await Shot(dir, "87_mount_owned");
        Feed("mount-gear", """
            {"id":1,"saddle":"军用鞍","bags":"","bridle":"马辔与缰绳","barding":"",
             "options":[{"kind":"saddle","row":1,"name":"骑乘鞍","price":10,"canBuy":true,"reason":""},
                        {"kind":"bags","row":4,"name":"鞍囊","price":4,"canBuy":true,"reason":""},
                        {"kind":"barding","row":5,"name":"链甲衫","price":400,"canBuy":false,"reason":"You need 400 gold."}]}
            """);
        await Wait(1);
        await Shot(dir, "87_mount_gear");
        w.Visible = false;
    }
}

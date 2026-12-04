using OpenWinter.Aurora.Resources;
using OpenWinter.Client.Views;
using OpenWinter.Content;
using OpenWinter.Game.Objects;
using OpenWinter.Net;

namespace OpenWinter.Client.UI.DM;

/// <summary>
/// Rebuilds a creature's look from its blueprint, so the DM sees the body the world would actually spawn.
/// </summary>
/// <remarks>
/// The server builds this look from a live creature (GameServer.BuildSpawn) and sends it as an Appearance. There is no
/// creature here, only a UTC, so the same fields are read the same way CreatureFactory reads them: the "x"-prefixed
/// wide body part fields EE uses for numbers above 255, the character-file quirk where the right foot sits under the
/// armour label, and the equipment list, because a guard without its harness and sword is not the guard being placed.
/// </remarks>
static class DmCreatureLook
{
    /// <summary>Skin, hair, tattoo 1, tattoo 2 — Appearance.Colors order.</summary>
    static readonly string[] ColorFields = { "Color_Skin", "Color_Hair", "Color_Tattoo1", "Color_Tattoo2" };

    /// <summary>A creature's Appearance from its UTC, or null when the blueprint has no appearance at all.</summary>
    public static Appearance? FromUtc(ClientContent content, string resref)
    {
        if (content.Resources.ReadGff(resref, ResType.Utc) is not { } utc) return null;

        var a = new Appearance
        {
            Type = (int)utc.GetInt("Appearance_Type"),
            Gender = (byte)utc.GetInt("Gender"),
            Phenotype = (byte)utc.GetInt("Phenotype"),
            Tail = (int)utc.GetInt("Tail_New", (int)utc.GetInt("Tail")),
            Wings = (int)utc.GetInt("Wings_New", (int)utc.GetInt("Wings")),
        };
        // A blueprint without body part fields is a whole-body model (nw_bandit001): it keeps none, and the model comes
        // from the appearance row alone.
        a.BodyParts = CreatureFactory.BodyPartFields
            .Select(f => (ushort)CreatureFactory.Wide(utc, f))
            .ToArray();
        if (!utc.Has("BodyPart_RFoot") && utc.Has("ArmorPart_RFoot"))
            a.BodyParts[17] = (ushort)CreatureFactory.Wide(utc, "ArmorPart_RFoot");
        a.Colors = ColorFields.Select(f => (byte)utc.GetInt(f)).ToArray();

        foreach (var entry in utc.GetList("Equip_ItemList"))
        {
            string item = entry.GetString("TemplateResRef");
            if (DmBlueprintPreview.VisualOf(content, item) is not { } visual) continue;
            visual.Slot = (int)entry.StructType;
            a.Equipment.Add(visual);
        }
        return a;
    }
}

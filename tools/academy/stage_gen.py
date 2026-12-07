# Writes stage.json: the stage module (OW_Stage.mod) the AI game master copies scenes from.
#   python stage_gen.py            then   academy build <out>/OW_Stage.mod stage.json
# Each template is a painted area, dressing (placeables, in clusters, not rows), entry points and setup points:
# ow_stage_entry_n, ow_stage_gate_n, ow_stage_mid_n, ow_stage_nook_n, ow_stage_heart_n (spec: 規格-V-S7-舞台模組.md).
import json, math, random, os

random.seed(7)
areas = []


# Big things are kept off the tile lines (spec: 大的不要壓在格線上).
BIG = {"plc_emptywagon", "plc_fullwagon", "plc_ruinwagon", "plc_sarco1", "plc_sarco2", "plc_sarco3", "plc_tree", "plc_treeautumn",
       "plc_boulder", "x0_boulder", "plc_statue1", "plc_statue2", "plc_statue3", "plc_well", "plc_throneevil", "x0_overgrownrui",
       "x0_fallentimber", "plc_bookshelf", "plc_armoire", "tm_pl_fireplace1", "x0_fenceruined", "x0_cityrubble1", "plc_cot",
       "tm_pl_stallmark1", "tm_pl_stallmark3", "plc_stocks", "plc_watertrough", "plc_animalcage", "plc_weaponrack", "x0_runecircle"}


def off_line(c):
    """A coordinate moved at least 1.5 m into its tile."""
    r = c % 10
    return c + (1.5 - r) if r < 1.5 else c - (r - 8.5) if r > 8.5 else c


def P(template, x, y, facing=None, name="摆设"):
    """A dressing placeable; facing is random unless given."""
    if template in BIG:
        x, y = off_line(x), off_line(y)
    return {"tag": "ow_stage_prop", "template": template, "at": [round(x, 2), round(y, 2)],
            "facing": float(random.randint(0, 359) if facing is None else facing), "name": name}


def scatter(template, cx, cy, n, r, name="摆设"):
    """n of one thing loosely round a spot: a pile, a grove, a heap, never a row."""
    out = []
    for i in range(n):
        a = random.uniform(0, 2 * math.pi)
        d = r * math.sqrt(random.uniform(0.15, 1))
        out.append(P(template, cx + d * math.cos(a), cy + d * math.sin(a), name=name))
    return out


def table_set(x, y, facing=0, chairs=3, table="plc_table", chair="plc_chair"):
    """A table with chairs pulled up round it at uneven angles."""
    out = [P(table, x, y, facing, "桌子")]
    for k in range(chairs):
        a = math.radians(facing + k * 360 / chairs + random.uniform(-25, 25))
        out.append(P(chair, x + 1.3 * math.cos(a), y + 1.3 * math.sin(a), (math.degrees(a) + 180) % 360, "椅子"))
    return out


def W(kind, n, x, y, facing=0, z=None):
    return {"tag": f"ow_stage_{kind}_{n}", "at": [x, y] if z is None else [x, y, z], "facing": float(facing)}


def area(resref, name, tileset, paint, light, sound, waypoints, placeables, flags=0, people=None, secrets=None, ground=0):
    a = {"resref": resref, "tag": resref.upper(), "name": name, "tileset": tileset, "terrain": None, "map": None,
         "paint": paint, "light": light, "sound": sound, "waypoints": waypoints, "placeables": placeables, "flags": flags}
    if people: a["people"] = people
    if secrets: a["secrets"] = secrets
    if ground: a["ground"] = ground
    areas.append(a)


# ---- tavern (start area): a hall with the street door to the south, a bar to the north, a hearth to the west;
# east of it a kitchen, a booth for private talk, and the stairs up.
area("stg_tavern", "酒馆", "tin01",
     {"legend": {"W": "Wall", "I": "Inn"},
      "corners": ["WWWWW",
                  "WIIWW",
                  "WIIWW",
                  "WIIWW",
                  "WWWWW"],
      "groups": [{"name": "DoorInn01", "at": [1, 0], "turns": 3}, {"name": "KitchenRoom", "at": [3, 0], "turns": 1},
                 {"name": "InnRoom", "at": [3, 2], "turns": 1}]},
     {"sunAmbient": 0x203050, "sunDiffuse": 0x305890, "main1": 29, "main2": 28, "source1": 31, "source2": 30, "skyBox": 0, "shadowOpacity": 70},
     {"musicDay": 22, "musicNight": 23, "musicBattle": 34, "ambientDay": 7, "ambientNight": 8, "ambientDayVolume": 45, "ambientNightVolume": 35},
     [{"tag": "ow_stage_start", "at": [15, 8], "facing": 90}, W("entry", 1, 13, 8, 90), W("hidden", 1, 36, 4),
      W("mid", 1, 9, 17, 0), W("mid", 2, 21, 25), W("mid", 3, 14, 31, 90), W("nook", 1, 34, 23, 180), W("nook", 2, 35, 5, 180), W("nook", 3, 3, 37, 0)],
     table_set(8, 12, 10) + table_set(20, 14, 50, 4) + table_set(9, 24, 80) + table_set(21, 19, 20, 3, "tm_pl_tablepoor")
     + table_set(35.5, 25.5, 0, 2, "tm_pl_tablefancy")
     + [P("tm_pl_fireplace1", 3, 20, 0, "壁炉"), P("plc_keg", 25.5, 36.5, None, "酒桶"), P("tm_pl_brlstack1", 27, 31, 180, "酒桶堆"),
        P("tm_pl_mugbrnfl", 15, 32.6), P("tm_pl_tnkrdwdfl", 17.6, 32.4),
        P("plc_candelabra", 33.5, 27.5, None, "烛台"), P("tm_pl_rugoriyel1", 35, 25, 0, "地毯"), P("plc_bookshelf", 37.5, 26.5, 270, "书架"),
        P("tm_pl_cardtable1", 25, 7, 20, "牌桌"), P("tm_pl_stool01", 26.5, 6), P("tm_pl_stool01", 24, 8.5),
        P("x0_cookpot", 35, 4, None, "汤锅"), P("plc_sacks", 36, 2), P("plc_barrel", 32.5, 2.5), P("tm_pl_meatrack1", 33.5, 7.5, 180, "肉架"),
        P("tm_pl_trophydeer", 3, 30, 0, "鹿头"), P("plc_bench", 4, 9, 90, "长凳"), P("tm_pl_drum01", 4, 34), P("tm_pl_lutemah", 5, 35.5)],
     flags=1,
     people=[{"template": "nw_innkeeper", "at": [15, 36.5], "facing": 270, "tag": "ow_stage_innkeeper", "name": "酒馆老板", "silent": True}])

# ---- shop: the sales floor with the street door, a counter, and a back room to the east.
area("stg_shop", "商店", "tin01",
     {"legend": {"W": "Wall", "S": "Shop"},
      "corners": ["WWWWW",
                  "WSSWW",
                  "WSSWW",
                  "WWWWW"],
      "groups": [{"name": "DoorShop01", "at": [1, 0], "turns": 3}, {"name": "ShopRoom", "at": [3, 1], "turns": 1}]},
     {"sunAmbient": 0x384858, "sunDiffuse": 0x6080A0, "main1": 6, "main2": 5, "source1": 30, "source2": 7, "skyBox": 0},
     {"musicDay": 26, "musicNight": 26, "musicBattle": 34, "ambientDay": 72, "ambientNight": 73, "ambientDayVolume": 40, "ambientNightVolume": 30},
     [W("entry", 1, 14, 8, 90), W("hidden", 1, 36, 13), W("mid", 1, 15, 19, 270), W("mid", 2, 7, 10), W("mid", 3, 23, 12),
      W("nook", 1, 33, 14, 180), W("nook", 2, 5, 25, 0), W("nook", 3, 26, 27, 270)],
     [P("plc_weaponrack", 3, 20, 0, "兵器架"), P("plc_armoire", 26, 26, 180, "衣柜"),
      P("plc_bookshelf", 4, 10, 0, "书架"), P("plc_chstdrwrs", 26, 16, 180, "抽屉柜"), P("tm_pl_rackshld01", 9, 27, 270, "盾架"),
      P("tm_pl_potclaylg", 22, 5), P("tm_pl_potclaymed", 23.2, 4.2), P("plc_box1", 34, 13),
      P("plc_box2", 37, 14), P("plc_chest2", 37, 12.5, 180, "箱子"), P("plc_sacks", 34, 12), P("x0_globe", 8, 6, None, "地球仪"),
      P("plc_pottedplant", 25, 3), P("plc_candelabra", 24, 24, 0, "烛台"), P("tm_pl_basket01", 6, 24), P("x0_tomepile", 8, 14),
      P("plc_chair", 23, 20), P("tm_pl_rugrectred", 15, 9, 0, "地毯"), P("plc_box3", 33, 16.5)],
     flags=1)

# ---- camp (ttf01): a clearing with a camp in the middle; a road comes in from the west, a track from the south.
area("stg_camp", "营地", "ttf01",
     {"legend": {"F": "Forest"},
      "corners": ["FFFFF"] * 5,
      "paths": [{"crosser": "Road", "cells": [[0, 1], [1, 1]], "from": "W"},
                {"crosser": "Road", "cells": [[3, 0], [3, 1]], "from": "S"}],
      "groups": [{"name": "Camp01_2x2", "at": [1, 2]}]},
     {"sunAmbient": 0x506050, "sunDiffuse": 0x90A0A0, "moonAmbient": 0x302020, "moonDiffuse": 0x604040, "main1": 1, "main2": 8,
      "source1": 31, "source2": 29, "dayNight": True, "skyBox": 1, "wind": 1, "fogClip": 60},
     {"musicDay": 65, "musicNight": 6, "musicBattle": 35, "ambientDay": 49, "ambientNight": 53},
     [W("entry", 1, 6, 15, 0), W("entry", 2, 35, 6, 90), W("gate", 1, 12, 14), W("gate", 2, 35, 12), W("mid", 1, 22, 21), W("mid", 2, 25, 14), W("mid", 3, 8, 24), W("nook", 1, 6, 34), W("nook", 2, 36, 34),
      W("nook", 3, 34, 22)],
     [P("plc_campfrwpot", 24, 18.5, 0, "篝火"), P("plc_bedrolls", 20, 16.5), P("plc_bedrolls", 28.5, 20), P("plc_woodpile", 27, 22, None, "柴堆"),
      P("plc_sacks", 13, 22), P("plc_barrel", 12.5, 24), P("plc_lootbag2", 14, 20.5), P("plc_emptywagon", 6, 8, 30, "马车"),
      P("tm_pl_meatrack2", 31, 29, 200, "肉架"), P("plc_weaponrack", 32, 26, 180, "兵器架")]
     + scatter("plc_tree", 4, 30, 3, 4, "树") + scatter("plc_shrub", 34, 30, 3, 3, "灌木") + scatter("tm_pl_bushsm01", 10, 4, 3, 3, "灌木"),
     flags=4)

# ---- forest road (ttf01): the road runs west to east and crosses a stream; a track leaves it to the north and
# comes back on the far side; cliffs to the south-east.
area("stg_forest_road", "林间道路", "ttf01",
     {"legend": {"F": "Forest", "C": "Cliff"},
      "corners": ["FFFFFFFFF",
                  "FFFFFFFFF",
                  "FFFFFFFFF",
                  "FFFFFFFFF",
                  "FFFFFFFFF",
                  "FFFFFFFFF",
                  "FFFFFFCCF",
                  "FFFFFFCCF",
                  "FFFFFFFFF"],
      "paths": [{"crosser": "Road", "cells": [[0, 3], [1, 3], [2, 3], [3, 3], [4, 3], [5, 3], [6, 3], [7, 3]], "from": "W", "to": "E"},
                {"crosser": "Road", "cells": [[1, 3], [1, 4], [1, 5], [2, 5], [3, 5], [4, 5], [5, 5], [6, 5], [6, 4], [6, 3]]},
                {"crosser": "Stream", "cells": [[4, 7], [4, 6], [4, 5], [4, 4], [4, 3], [4, 2], [4, 1], [4, 0]], "from": "N", "to": "S"}],
      "groups": []},
     {"sunAmbient": 0x405040, "sunDiffuse": 0x80A090, "moonAmbient": 0x302020, "moonDiffuse": 0x504040, "main1": 1, "main2": 9,
      "dayNight": True, "skyBox": 1, "wind": 2, "fogClip": 70, "sunFog": 8, "sunFogColor": 0x506050},
     {"musicDay": 4, "musicNight": 6, "musicBattle": 35, "ambientDay": 50, "ambientNight": 54},
     [W("entry", 1, 6, 35, 0), W("entry", 2, 74, 35, 180), W("hidden", 1, 66, 2), W("gate", 1, 14, 36), W("gate", 2, 66, 36), W("mid", 1, 30, 55),
      W("mid", 2, 45, 34), W("nook", 1, 52, 6), W("nook", 2, 12, 70), W("heart", 1, 42, 54)],
     scatter("plc_tree", 20, 15, 5, 7, "树") + scatter("plc_treeautumn", 60, 70, 4, 6, "树") + scatter("plc_fern", 30, 25, 4, 5, "蕨")
     + scatter("plc_boulder", 47, 12, 3, 4, "巨石") + scatter("plc_shrub", 10, 50, 4, 5, "灌木") + scatter("tm_pl_bushgrs01", 70, 50, 4, 5, "灌木")
     + [P("plc_signpost", 12, 33, 0, "路牌"), P("tm_pl_milestone1", 70, 33, 0, "里程碑"), P("plc_woodpile", 24, 60, None, "柴堆"),
        P("plc_ruinwagon", 34, 40, 15, "破马车"), P("tm_pl_carvnwhl1", 36.5, 38.5), P("nw_plc_rock1", 46, 58)],
     flags=4)

# ---- cave (tdm01): two ways in, a ring of tunnels round a pillar of rock, and a flooded cavern at the far end.
area("stg_cave", "洞穴", "tdm01",
     {"legend": {"W": "Wall", "F": "Floor", "A": "Water"},
      "corners": ["WWWWWWWWW",
                  "WFFWWWFFW",
                  "WFFWWWFAW",
                  "WWFFFFFAW",
                  "WWFWWWFFW",
                  "WWFWWWFWW",
                  "WFFFFFFFW",
                  "WFFWWWFFW",
                  "WWWWWWWWW"],
      "groups": [{"name": "Exit01", "at": [1, 0], "turns": 2}, {"name": "Exit01", "at": [6, 0], "turns": 2}]},
     {"sunAmbient": 0x101418, "sunDiffuse": 0x203040, "main1": 16, "main2": 0, "source1": 13, "source2": 0, "skyBox": 0, "shadowOpacity": 90, "fogClip": 30,
      "sunFog": 20, "sunFogColor": 0x101010},
     {"musicDay": 9, "musicNight": 9, "musicBattle": 37, "ambientDay": 60, "ambientNight": 61, "envAudio": 8},
     [W("entry", 1, 15, 10, 90), W("entry", 2, 65, 10, 90), W("gate", 1, 15, 17), W("gate", 2, 65, 17), W("hidden", 1, 6, 70), W("mid", 1, 40, 22), W("mid", 2, 40, 50),
      W("nook", 1, 15, 70), W("nook", 2, 25, 40), W("heart", 1, 66, 70)],
     scatter("plc_stones", 16, 58, 3, 3, "碎石") + scatter("plc_rubble", 22, 30, 2, 3, "碎石") + scatter("nw_plc_mushroom1", 12, 66, 3, 3, "蘑菇")
     + [P("plc_bones", 62, 52, None, "骸骨"), P("plc_pileskulls", 64, 68, None, "头骨堆"), P("plc_waterdrip", 70, 72, 0, "滴水"),
        P("plc_flamesmall", 40, 20, 0, "火堆"), P("plc_bedrolls", 46, 21), P("plc_lootbag3", 16, 72, None, "破包"),
        P("plc_spdcocoon", 26, 46, None, "蛛网茧"), P("nw_plc_fungus", 58, 24), P("nw_plc_mushroom2", 60, 40), P("tm_pl_shroomblu1", 24, 36),
        P("plc_bones", 20, 12), P("x0_boulder", 19, 33), P("plc_spearcorpse", 70, 14, 0, "尸体"), P("nw_plc_mushroom3", 56, 70), P("x0_deadtree", 4, 20)]
     + scatter("nw_plc_puddle1", 60, 30, 2, 2, "水洼") + scatter("tm_pl_stone12a", 30, 52, 3, 4, "石块"),
     flags=7)

# ---- dungeon (tde01): six rooms by corridors. Two ways in to the north-south main hall; the deepest room (north-east)
# is reached by the east wing or round through the west wing and the cross corridor; a locked secret room off the
# west wing.
area("stg_dungeon", "地城房间", "tde01",
     {"legend": {"W": "Wall", "F": "Floor"},
      "corners": ["WWWWWWWWWWW",
                  "WWWWWWWWWWW",
                  "WWWWWWWFFWW",
                  "WFFWWWWFFWW",
                  "WFFWFFWWWWW",
                  "WFFWFFWWWWW",
                  "WWWWWWWFWWW",
                  "WWWWWWWFWWW",
                  "WFWWFFWFWFW",
                  "WFWWFFWWWFW",
                  "WWWWWWWWWWW"],
      "paths": [{"crosser": "Corridor", "cells": [[3, 1], [2, 1], [1, 1]]},
                {"crosser": "Corridor", "cells": [[4, 2], [4, 3], [4, 4]]},
                {"crosser": "Corridor", "cells": [[1, 2], [1, 3], [1, 4]]},
                {"crosser": "Doorway", "cells": [[5, 1], [6, 1]]},
                {"crosser": "Doorway", "cells": [[7, 1], [8, 1]]},
                {"crosser": "Corridor", "cells": [[7, 4], [7, 5], [7, 6]]},
                {"crosser": "Corridor", "cells": [[2, 7], [3, 7], [4, 7], [5, 7], [6, 7]]},
                {"crosser": "Corridor", "cells": [[4, 6], [4, 7]]}],
      "groups": [{"name": "Exit01", "at": [4, 0], "turns": 2}, {"name": "Exit01", "at": [1, 7]}]},
     {"sunAmbient": 0x0C0C10, "sunDiffuse": 0x182028, "main1": 24, "main2": 0, "source1": 29, "source2": 28, "skyBox": 0, "shadowOpacity": 90, "fogClip": 30},
     {"musicDay": 13, "musicNight": 14, "musicBattle": 38, "ambientDay": 57, "ambientNight": 58, "envAudio": 10},
     [W("entry", 1, 45, 9, 90), W("entry", 2, 15, 72, 270), W("gate", 1, 45, 18), W("gate", 2, 12, 62), W("gate", 3, 75, 52),
      W("mid", 1, 45, 45), W("mid", 2, 8, 15), W("mid", 3, 70, 20), W("nook", 1, 90, 12), W("nook", 2, 5, 22), W("nook", 3, 28, 76),
      W("heart", 1, 80, 74), W("hidden", 1, 92, 20), W("hidden", 2, 86, 84)],
     [P("plc_brazier", 36, 50, 0, "火盆"), P("plc_brazier", 54, 56, 0, "火盆"), P("plc_sarco1", 80, 80, 90, "石棺"), P("plc_statue1", 80, 72, 45, "雕像"),
      P("plc_pillar2", 66, 80, 0, "石柱"), P("plc_bones", 8, 52), P("plc_chest3", 92, 18, 180, "箱子"), P("plc_bookpiles", 86, 8),
      P("plc_flrshackles", 74, 66, 0, "镣铐"), P("plc_torture1", 78, 68, 180, "刑具"), P("plc_rubble", 30, 74), P("plc_pileskulls", 34, 72),
      P("plc_barrel", 4, 22), P("plc_box3", 6, 6), P("plc_candelabra", 52, 14, 0, "烛台"), P("plc_throneevil", 85, 82, 270, "王座"),
      P("plc_pillar1", 36, 8), P("plc_pillar1", 54, 8), P("x0_fallentimber", 40, 18), P("plc_bloodstain", 48, 12), P("plc_cot", 6, 20),
      P("plc_table", 10, 10), P("plc_chair", 12, 8.5), P("plc_sarco2", 8, 66, 0, "石棺"), P("plc_sarco3", 12, 56, 0, "石棺"), P("nw_plc_candle1", 6, 70),
      P("x0_runecircle", 40, 46, 0, "符文圈"), P("plc_statue2", 38, 62, 270, "雕像"), P("plc_weaponrack", 72, 20, 270, "兵器架"), P("plc_barrel", 66, 16),
      P("plc_box2", 68, 18), P("plc_treasuremed", 94, 22, 270, "宝物"), P("plc_candelabra", 70, 84, 0, "烛台"), P("plc_candelabra", 86, 66, 0, "烛台"),
      P("tm_pl_flrblood1", 78, 74)],
     flags=3, secrets=[[80, 15, 20]])

# ---- ruins (tdr01): an open ruined plaza under the sky, a broken tower to climb and stairs down into the dark.
area("stg_ruins", "废墟", "tdr01",
     {"legend": {"W": "Wall", "P": "Plaza", "C": "Chasm"},
      "corners": ["WWWWWWWWW",
                  "WPPPPPPPW",
                  "WPPPPPPPW",
                  "WPPPCCPPW",
                  "WPPPCCPPW",
                  "WPPPPPPPW",
                  "WPPPPPPPW",
                  "WPPPPPPPW",
                  "WWWWWWWWW"],
      "groups": [{"name": "ExteriorExit01", "at": [1, 0], "turns": 2}, {"name": "ExteriorExit01", "at": [7, 5], "turns": 3},
                 {"name": "ExteriorRuinedTower_2x2", "at": [5, 5]}, {"name": "ExteriorStairsDown_2x2", "at": [1, 5]}, {"name": "ExteriorStage_2x2", "at": [5, 1]}]},
     {"sunAmbient": 0x303840, "sunDiffuse": 0x607080, "moonAmbient": 0x201818, "moonDiffuse": 0x403030, "main1": 1, "main2": 0,
      "source1": 29, "source2": 0, "dayNight": True, "skyBox": 1, "wind": 2, "fogClip": 50, "sunFog": 15, "sunFogColor": 0x404850, "shadowOpacity": 80},
     {"musicDay": 7, "musicNight": 7, "musicBattle": 37, "ambientDay": 96, "ambientNight": 97},
     [W("entry", 1, 15, 9, 90), W("entry", 2, 70, 55, 180), W("gate", 1, 15, 17), W("gate", 2, 62, 55), W("hidden", 1, 17, 60, 0, -4), W("mid", 1, 30, 30), W("mid", 2, 44, 70),
      W("nook", 1, 12, 48), W("nook", 2, 70, 12), W("heart", 1, 60, 20, 90, 3.0), W("heart", 2, 24, 52)],
     scatter("x0_ruinedpillar", 35, 20, 3, 6, "断柱") + scatter("plc_rubble", 66, 40, 3, 5, "碎石") + scatter("x0_cityrubble1", 25, 45, 2, 5, "瓦砾")
     + scatter("tm_pl_ivy12a", 45, 70, 2, 5, "藤蔓") + [P("plc_statue3", 30, 50, 90, "残像"), P("x0_brokenpillar", 52, 32), P("plc_headstone", 70, 30),
        P("plc_brazier", 48, 62, 0, "火盆"), P("x0_overgrownrui", 15, 35, 0, "长满草的残垣"), P("x0_runestone1", 30, 8, 0, "符文石"),
        P("plc_urn", 20, 30), P("plc_pillar3", 40, 28), P("x0_moss", 70, 70), P("plc_bones", 8, 70), P("x0_fenceruined", 60, 34, 0, "残破的栅栏"), P("plc_well", 62, 72, 0, "枯井")]
     + scatter("tm_pl_weed12a", 25, 18, 3, 5, "杂草") + scatter("tm_pl_weed13a", 66, 66, 3, 5, "杂草"),
     flags=0)

# ---- village square (tno01): a well in the middle of a market, an inn and houses round it, roads out west, east and south.
area("stg_square", "村庄广场", "tno01",
     {"legend": {"G": "Grass", "D": "Dirt"},
      "corners": ["GGGGGGGGG",
                  "GGGGGGGGG",
                  "GGDDDDDGG",
                  "GGDDDDDGG",
                  "GGDDDDDGG",
                  "GGDDDDDGG",
                  "GGDDDDDGG",
                  "GGGGGGGGG",
                  "GGGGGGGGG"],
      "paths": [{"crosser": "Road", "cells": [[0, 4], [1, 4]], "from": "W"},
                {"crosser": "Road", "cells": [[7, 4], [6, 4]], "from": "E"},
                {"crosser": "Road", "cells": [[4, 0], [4, 1]], "from": "S"}],
      "groups": [{"name": "MarketStall_2x2 m54", "at": [2, 4]}, {"name": "well_grass", "at": [4, 4]},
                 {"name": "House_Inn_2x2", "at": [5, 6]}, {"name": "MarketStall02", "at": [5, 3]}, {"name": "Thatch_House_1", "at": [1, 1]},
                 {"name": "Thatch_House_2", "at": [6, 1]}, {"name": "house 1x1 m61", "at": [1, 6]}]},
     {"sunAmbient": 0x506878, "sunDiffuse": 0xA0B8C8, "moonAmbient": 0x302828, "moonDiffuse": 0x605050, "main1": 2, "main2": 4,
      "source1": 30, "source2": 0, "dayNight": True, "skyBox": 1, "wind": 1, "fogClip": 80},
     {"musicDay": 20, "musicNight": 3, "musicBattle": 34, "ambientDay": 15, "ambientNight": 17},
     [W("entry", 1, 6, 45, 0), W("entry", 2, 74, 45, 180), W("entry", 3, 45, 6, 90), W("gate", 1, 15, 45), W("gate", 2, 45, 15), W("gate", 3, 66, 45),
      W("hidden", 1, 66, 79), W("mid", 1, 38, 38),
      W("mid", 2, 52, 50), W("nook", 1, 12, 72), W("nook", 2, 72, 12), W("heart", 1, 44, 56)],
     [P("tm_pl_stallmark1", 32, 30, 90, "货摊"), P("tm_pl_stallmark3", 58, 42, 180, "货摊"), P("plc_haybundle", 36, 25), P("plc_barrel", 60, 30),
      P("plc_box2", 61.5, 31.5), P("plc_sacks", 30, 33), P("plc_fullwagon", 64, 20, 120, "满载马车"), P("plc_lamppost", 38, 52, 0, "灯柱"),
      P("plc_lamppost", 54, 36, 0, "灯柱"), P("plc_bench", 48, 60, 0, "长凳"), P("plc_signpost", 20, 40, 0, "路牌"), P("plc_watertrough", 25, 58, 0, "水槽"),
      P("plc_animalcage", 18, 30), P("tm_pl_drum02", 50, 28), P("plc_stocks", 70, 60, 270, "刑枷"), P("plc_woodpile", 10, 20)]
     + [P("plc_tree", 68, 57, None, "树"), P("plc_tree", 73, 59, None, "树"), P("plc_tree", 12, 75, None, "树")] + scatter("tm_pl_flower03", 30, 70, 3, 4, "花") + scatter("plc_shrub", 12, 55, 3, 3, "灌木"),
     flags=0, ground=5)

spec = {
    "module": {"name": "OW_Stage", "description": "AI 城主的舞台：没有剧情的通用场景范本，城主复制来开新场景。只用原版资源。",
               "haks": [], "tlk": "", "entry": "ow_stage_start", "events": {}, "ints": {},
               "tag": "OW_STAGE", "id": "OW_STAGE_ZH_01", "scripts": "", "files": ["fork_ai_scenes.2da"]},
    "areas": areas, "dialogs": {}, "tests": [],
}
# ---- the scene table the AI game master's scene cards read (V: fork_ai_scenes.2da)
SCENES = [
    ("tavern", "stg_tavern", "interior", "酒馆",
     "A tavern hall with a bar, a hearth and tables; a booth to the east for private talk and a kitchen behind it. One street door. The module starts here; the innkeeper has no dialog, the game master speaks for him."),
    ("shop", "stg_shop", "interior", "商店",
     "A small shop: the sales floor with a built-in counter and shelves, one street door, and a back room through a door to the east. Good for buying, selling and haggling."),
    ("camp", "stg_camp", "outdoor", "营地",
     "A forest clearing with a tent, a campfire, bedrolls and a wagon; a road comes in from the west and a track from the south. A rest stop, or an enemy camp to scout and raid from two sides."),
    ("forest_road", "stg_forest_road", "outdoor", "林间道路",
     "A road through open woods from west to east, crossing a stream by a ford; a track leaves it to the north and rejoins on the far side; cliffs to the south-east. For travel, ambushes and chases."),
    ("cave", "stg_cave", "underground", "洞穴",
     "A dark cave with two mouths on the south side. The tunnels form a ring round a mass of rock, so a party can go either way, and lead north-east to a cavern by underground water. A lair or a small dungeon."),
    ("dungeon", "stg_dungeon", "underground", "地城房间",
     "Seven rooms joined by corridors, with ways in at both ends (south and north-west) and a loop between them through the middle hall. The deepest room (north-east, wide, a throne and a sarcophagus) is reached by the east wing or along the north corridor. A secret door off the east wing (Search DC 20) hides a small treasure room. Fits a five-room dungeon."),
    ("ruins", "stg_ruins", "outdoor", "废墟",
     "An overgrown ruined plaza walled round, with a chasm in the middle, a broken tower (north-east), a raised stage to fight on (south-east), and two ways that look like they lead underground: stairs going down into the dark (north-west, ending at a door) and a dry well (north-east). Two ways in, south and east."),
    ("village_square", "stg_square", "outdoor", "村庄广场",
     "A village square round a well and a market stall, with an inn, houses, a wagon and stocks; roads leave west, east and south. For markets, rumours, crowds and meetings."),
]


def write_2da(path):
    def q(v):
        return '"' + v.replace('"', "'") + '"' if (" " in v or not v) else v
    rows = ["2DA V2.0", "", "   Label Area Kind Name Description Pack Entries Gate Mid Nook Heart"]
    for i, (label, area_, kind, name, desc) in enumerate(SCENES):
        tags = [w["tag"] for a in areas if a["resref"] == area_ for w in a["waypoints"]]
        n = [sum(t.startswith(f"ow_stage_{k}_") for t in tags) for k in ("entry", "gate", "mid", "nook", "heart")]
        rows.append(f"{i} {label} {area_} {kind} {q(name)} {q(desc)} base " + " ".join(map(str, n)))
    with open(path, "w", encoding="utf-8", newline="\r\n") as f:
        f.write("\n".join(rows) + "\n")


assert sorted(r[1] for r in SCENES) == sorted(a["resref"] for a in areas)
here = os.path.dirname(os.path.abspath(__file__))
write_2da(os.path.join(here, "fork_ai_scenes.2da"))
with open(os.path.join(here, "stage.json"), "w", encoding="utf-8") as f:
    json.dump(spec, f, ensure_ascii=False, indent=1)
print(len(areas), "areas")

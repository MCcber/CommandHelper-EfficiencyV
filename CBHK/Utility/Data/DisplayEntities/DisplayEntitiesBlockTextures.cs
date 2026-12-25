using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace CBHK.Utility.Data.DisplayEntities;

/// <summary>方块预览贴图解析结果：四面贴图名（Resource/Common/Image/Block 下的相对路径，无扩展名）、64×16 图集与逐面 UV 的 geo JSON。</summary>
public sealed class DisplayEntitiesBlockTextureSet
{
    public string Side { get; init; } = string.Empty;
    public string Top { get; init; } = string.Empty;
    public string Bottom { get; init; } = string.Empty;
    public string Front { get; init; } = string.Empty;
    public BitmapSource Atlas { get; init; }
    public string GeoJson { get; init; } = string.Empty;
}

/// <summary>
/// 展示实体方块预览的面贴图解析与图集构建：把方块状态 id 解析为 side/top/bottom/front 四张 16×16 平面面贴图，
/// 拼成 64×16 图集后按 Bedrock geo 逐面 UV 生成几何 JSON，交由 GeoModelParser/GeoMeshBuilder 折成网格并用受光材质渲染。
/// </summary>
public static class DisplayEntitiesBlockTextures
{
    private const int TileSize = 16;
    private const int AtlasWidth = 64;
    private const int AtlasHeight = 16;
    private const int XSide = 0;
    private const int XTop = 16;
    private const int XBottom = 32;
    private const int XFront = 48;

    private static readonly object Gate = new();
    private static Dictionary<string, string> textureIndex;
    private static bool indexTried;
    private static string indexDiagnostic = string.Empty;

    private static readonly Dictionary<string, string[]> Special = new(StringComparer.Ordinal)
    {
        ["grass_block"] = ["grass_side_carried", "grass_top", "dirt", "grass_side_carried"],
        ["dirt_path"] = ["grass_path_side", "grass_path_top", "dirt", "grass_path_side"],
        ["podzol"] = ["dirt_podzol_side", "dirt_podzol_top", "dirt", "dirt_podzol_side"],
        ["mycelium"] = ["mycelium_side", "mycelium_top", "dirt", "mycelium_side"],
        ["crimson_nylium"] = ["crimson_nylium_side", "crimson_nylium_top", "netherrack", "crimson_nylium_side"],
        ["warped_nylium"] = ["warped_nylium_side", "warped_nylium_top", "netherrack", "warped_nylium_side"],
        ["farmland"] = ["dirt", "farmland_wet", "dirt", "dirt"],
        ["sandstone"] = ["sandstone_normal", "sandstone_top", "sandstone_bottom", "sandstone_normal"],
        ["chiseled_sandstone"] = ["sandstone_carved", "sandstone_top", "sandstone_bottom", "sandstone_carved"],
        ["cut_sandstone"] = ["sandstone_smooth", "sandstone_top", "sandstone_bottom", "sandstone_smooth"],
        ["smooth_sandstone"] = ["sandstone_smooth", "sandstone_top", "sandstone_bottom", "sandstone_smooth"],
        ["red_sandstone"] = ["red_sandstone_normal", "red_sandstone_top", "red_sandstone_bottom", "red_sandstone_normal"],
        ["chiseled_red_sandstone"] = ["red_sandstone_carved", "red_sandstone_top", "red_sandstone_bottom", "red_sandstone_carved"],
        ["cut_red_sandstone"] = ["red_sandstone_smooth", "red_sandstone_top", "red_sandstone_bottom", "red_sandstone_smooth"],
        ["smooth_red_sandstone"] = ["red_sandstone_smooth", "red_sandstone_top", "red_sandstone_bottom", "red_sandstone_smooth"],
        ["quartz_block"] = ["quartz_block_side", "quartz_block_top", "quartz_block_bottom", "quartz_block_side"],
        ["chiseled_quartz_block"] = ["quartz_block_chiseled", "quartz_block_chiseled_top", "quartz_block_chiseled_top", "quartz_block_chiseled"],
        ["quartz_pillar"] = ["quartz_block_lines", "quartz_block_lines_top", "quartz_block_lines_top", "quartz_block_lines"],
        ["quartz_bricks"] = ["quartz_bricks", "quartz_bricks", "quartz_bricks", "quartz_bricks"],
        ["smooth_quartz"] = ["quartz_block_bottom", "quartz_block_bottom", "quartz_block_bottom", "quartz_block_bottom"],
        ["purpur_pillar"] = ["purpur_pillar", "purpur_pillar_top", "purpur_pillar_top", "purpur_pillar"],
        ["basalt"] = ["basalt_side", "basalt_top", "basalt_top", "basalt_side"],
        ["polished_basalt"] = ["polished_basalt_side", "polished_basalt_top", "polished_basalt_top", "polished_basalt_side"],
        ["deepslate"] = ["deepslate/deepslate", "deepslate/deepslate_top", "deepslate/deepslate_top", "deepslate/deepslate"],
        ["bone_block"] = ["bone_block_side", "bone_block_top", "bone_block_top", "bone_block_side"],
        ["hay_block"] = ["hay_block_side", "hay_block_top", "hay_block_top", "hay_block_side"],
        ["dried_kelp_block"] = ["dried_kelp_side_a", "dried_kelp_top", "dried_kelp_top", "dried_kelp_side_a"],
        ["ancient_debris"] = ["ancient_debris_side", "ancient_debris_top", "ancient_debris_top", "ancient_debris_side"],
        ["pumpkin"] = ["pumpkin_side", "pumpkin_top", "pumpkin_top", "pumpkin_side"],
        ["carved_pumpkin"] = ["pumpkin_side", "pumpkin_top", "pumpkin_top", "pumpkin_face_off"],
        ["jack_o_lantern"] = ["pumpkin_side", "pumpkin_top", "pumpkin_top", "pumpkin_face_on"],
        ["melon"] = ["melon_side", "melon_top", "melon_top", "melon_side"],
        ["mushroom_stem"] = ["mushroom_block_skin_stem", "mushroom_block_inside", "mushroom_block_inside", "mushroom_block_skin_stem"],
        ["brown_mushroom_block"] = ["mushroom_block_skin_brown", "mushroom_block_skin_brown", "mushroom_block_skin_brown", "mushroom_block_skin_brown"],
        ["red_mushroom_block"] = ["mushroom_block_skin_red", "mushroom_block_skin_red", "mushroom_block_skin_red", "mushroom_block_skin_red"],
        ["crafting_table"] = ["crafting_table_side", "crafting_table_top", "planks_oak", "crafting_table_front"],
        ["fletching_table"] = ["fletcher_table_side1", "fletcher_table_top", "planks_oak", "fletcher_table_side2"],
        ["cartography_table"] = ["cartography_table_side1", "cartography_table_top", "planks_oak", "cartography_table_side2"],
        ["smithing_table"] = ["smithing_table_side", "smithing_table_top", "smithing_table_bottom", "smithing_table_front"],
        ["loom"] = ["loom_side", "loom_top", "loom_bottom", "loom_front"],
        ["lectern"] = ["lectern_sides", "lectern_top", "lectern_base", "lectern_front"],
        ["composter"] = ["composter_side", "composter_top", "composter_bottom", "composter_side"],
        ["barrel"] = ["barrel_side", "barrel_top", "barrel_bottom", "barrel_side"],
        ["smoker"] = ["smoker_side", "smoker_top", "smoker_bottom", "smoker_front_off"],
        ["blast_furnace"] = ["blast_furnace_side", "blast_furnace_top", "blast_furnace_top", "blast_furnace_front_off"],
        ["furnace"] = ["furnace_side", "furnace_top", "furnace_top", "furnace_front_off"],
        ["dispenser"] = ["furnace_side", "furnace_top", "furnace_top", "dispenser_front_horizontal"],
        ["dropper"] = ["furnace_side", "furnace_top", "furnace_top", "dropper_front_horizontal"],
        ["observer"] = ["observer_side", "observer_top", "observer_back", "observer_front"],
        ["piston"] = ["piston_side", "piston_top_normal", "piston_bottom", "piston_side"],
        ["sticky_piston"] = ["piston_side", "piston_top_sticky", "piston_bottom", "piston_side"],
        ["piston_head"] = ["piston_side", "piston_top_normal", "piston_bottom", "piston_side"],
        ["moving_piston"] = ["piston_side", "piston_top_normal", "piston_bottom", "piston_side"],
        ["jukebox"] = ["jukebox_side", "jukebox_top", "jukebox_bottom", "jukebox_side"],
        ["enchanting_table"] = ["enchanting_table_side", "enchanting_table_top", "enchanting_table_bottom", "enchanting_table_side"],
        ["chest"] = ["chest_side", "chest_top", "chest_top", "chest_front"],
        ["trapped_chest"] = ["chest_side", "chest_top", "chest_top", "trapped_chest_front"],
        ["ender_chest"] = ["ender_chest_side", "ender_chest_top", "ender_chest_top", "ender_chest_front"],
        ["chiseled_bookshelf"] = ["chiseled_bookshelf_side", "chiseled_bookshelf_top", "planks_oak", "chiseled_bookshelf_empty"],
        ["campfire"] = ["campfire_log", "campfire_log_lit", "campfire_log", "campfire_log"],
        ["soul_campfire"] = ["soul_campfire_log_lit", "soul_campfire_log_lit", "soul_campfire_log_lit", "soul_campfire_log_lit"],
        ["respawn_anchor"] = ["respawn_anchor_side0", "respawn_anchor_top_off", "respawn_anchor_bottom", "respawn_anchor_side0"],
        ["end_portal_frame"] = ["endframe_side", "endframe_top", "end_stone", "endframe_eye"],
        ["target"] = ["target_side", "target_top", "target_top", "target_side"],
        ["tnt"] = ["tnt_side", "tnt_top", "tnt_bottom", "tnt_side"],
        ["sculk_catalyst"] = ["sculk_catalyst_side", "sculk_catalyst_top", "sculk_catalyst_bottom", "sculk_catalyst_side"],
        ["sculk_sensor"] = ["sculk_sensor_side", "sculk_sensor_top", "sculk_sensor_bottom", "sculk_sensor_side"],
        ["calibrated_sculk_sensor"] = ["calibrated_sculk_sensor_input_side", "calibrated_sculk_sensor_top", "sculk_sensor_bottom", "calibrated_sculk_sensor_input_side"],
        ["sculk_shrieker"] = ["sculk_shrieker_side", "sculk_shrieker_top", "sculk_shrieker_bottom", "sculk_shrieker_side"],
        ["ochre_froglight"] = ["ochre_froglight_side", "ochre_froglight_top", "ochre_froglight_top", "ochre_froglight_side"],
        ["verdant_froglight"] = ["verdant_froglight_side", "verdant_froglight_top", "verdant_froglight_top", "verdant_froglight_side"],
        ["pearlescent_froglight"] = ["pearlescent_froglight_side", "pearlescent_froglight_top", "pearlescent_froglight_top", "pearlescent_froglight_side"],
        ["reinforced_deepslate"] = ["reinforced_deepslate_side", "reinforced_deepslate_top", "reinforced_deepslate_bottom", "reinforced_deepslate_side"],
        ["creaking_heart"] = ["creaking_heart_side_dormant", "creaking_heart_top_dormant", "creaking_heart_top_dormant", "creaking_heart_side_dormant"],
        ["turtle_egg"] = ["turtle_egg_not_cracked", "turtle_egg_not_cracked", "turtle_egg_not_cracked", "turtle_egg_not_cracked"],
        ["sniffer_egg"] = ["sniffer_egg_not_cracked_north", "sniffer_egg_not_cracked_top", "sniffer_egg_not_cracked_bottom", "sniffer_egg_not_cracked_north"],
        ["dried_ghast"] = ["dried_ghast_state_1_left", "dried_ghast_state_1_top", "dried_ghast_state_1_bottom", "dried_ghast_state_1_front"],
        ["decorated_pot"] = ["decorated_pot_side", "decorated_pot_base", "decorated_pot_base", "decorated_pot_side"],
        ["cauldron"] = ["cauldron_side", "cauldron_top", "cauldron_bottom", "cauldron_side"],
        ["water_cauldron"] = ["cauldron_side", "cauldron_water", "cauldron_bottom", "cauldron_side"],
        ["lava_cauldron"] = ["cauldron_side", "cauldron_water", "cauldron_bottom", "cauldron_side"],
        ["powder_snow_cauldron"] = ["cauldron_side", "cauldron_water", "cauldron_bottom", "cauldron_side"],
        ["bell"] = ["bell_side", "bell_top", "bell_bottom", "bell_side"],
        ["trial_spawner"] = ["trial_spawner_side", "trial_spawner_top", "trial_spawner_bottom", "trial_spawner_side"],
        ["vault"] = ["vault_side_off", "vault_top", "vault_bottom", "vault_front_off"],
        ["crafter"] = ["crafter_east", "crafter_top", "crafter_bottom", "crafter_north"],
        ["bee_nest"] = ["bee_nest_side", "bee_nest_top", "bee_nest_bottom", "bee_nest_front"],
        ["beehive"] = ["beehive_side", "beehive_top", "beehive_side", "beehive_front"],
        ["honey_block"] = ["honey_side", "honey_top", "honey_bottom", "honey_side"],
        ["bamboo_block"] = ["bamboo_block", "bamboo_block_top", "bamboo_block_top", "bamboo_block"],
        ["stripped_bamboo_block"] = ["stripped_bamboo_block", "stripped_bamboo_block_top", "stripped_bamboo_block_top", "stripped_bamboo_block"],
        ["glass_pane"] = ["glass_pane_top", "glass_pane_top", "glass_pane_top", "glass_pane_top"],
        ["copper_chest"] = ["copper_chest_inventory_side", "copper_chest_inventory_top", "copper_chest_inventory_top", "copper_chest_inventory_front"],
        ["exposed_copper_chest"] = ["exposed_copper_chest_inventory_side", "exposed_copper_chest_inventory_top", "exposed_copper_chest_inventory_top", "exposed_copper_chest_inventory_front"],
        ["weathered_copper_chest"] = ["weathered_copper_chest_inventory_side", "weathered_copper_chest_inventory_top", "weathered_copper_chest_inventory_top", "weathered_copper_chest_inventory_front"],
        ["oxidized_copper_chest"] = ["oxidized_copper_chest_inventory_side", "oxidized_copper_chest_inventory_top", "oxidized_copper_chest_inventory_top", "oxidized_copper_chest_inventory_front"],
        ["sulfur_spike"] = ["sulfur_spike_up_middle", "sulfur_spike_up_middle", "sulfur_spike_down_middle", "sulfur_spike_up_middle"],
        ["potted_azalea_bush"] = ["potted_azalea_bush_side", "potted_azalea_bush_top", "flower_pot", "potted_azalea_bush_side"],
        ["potted_flowering_azalea_bush"] = ["potted_flowering_azalea_bush_side", "potted_flowering_azalea_bush_top", "flower_pot", "potted_flowering_azalea_bush_side"],
        ["brown_mushroom"] = ["mushroom_brown", "mushroom_brown", "mushroom_brown", "mushroom_brown"],
        ["red_mushroom"] = ["mushroom_red", "mushroom_red", "mushroom_red", "mushroom_red"],
        ["crimson_fungus"] = ["crimson_fungus", "crimson_fungus", "crimson_fungus", "crimson_fungus"],
        ["warped_fungus"] = ["warped_fungus", "warped_fungus", "warped_fungus", "warped_fungus"],
        ["shelf_mushroom"] = ["shelf_mushroom_small", "shelf_mushroom_small", "shelf_mushroom_small", "shelf_mushroom_small"],
        ["pale_moss_carpet"] = ["pale_moss", "pale_moss", "pale_moss", "pale_moss"],
        ["pale_moss_block"] = ["pale_moss_block", "pale_moss_block", "pale_moss_block", "pale_moss_block"],
        ["pale_hanging_moss"] = ["pale_hanging_moss_middle", "pale_hanging_moss_middle", "pale_hanging_moss_middle", "pale_hanging_moss_middle"],
        ["moss_carpet"] = ["moss_block", "moss_block", "moss_block", "moss_block"],
        ["muddy_mangrove_roots"] = ["muddy_mangrove_roots_side", "muddy_mangrove_roots_top", "mud", "muddy_mangrove_roots_side"],
        ["mangrove_roots"] = ["mangrove_roots_side", "mangrove_roots_top", "mud", "mangrove_roots_side"],
        ["cake"] = ["cake_side", "cake_top", "cake_bottom", "cake_side"],
    };

    private static readonly Dictionary<string, string> Alias = new(StringComparer.Ordinal)
    {
        ["stone_bricks"] = "stonebrick",
        ["stone_brick"] = "stonebrick",
        ["mossy_stone_bricks"] = "stonebrick_mossy",
        ["mossy_stone_brick"] = "stonebrick_mossy",
        ["cracked_stone_bricks"] = "stonebrick_cracked",
        ["chiseled_stone_bricks"] = "stonebrick_carved",
        ["smooth_stone"] = "stone",
        ["mossy_cobblestone"] = "cobblestone_mossy",
        ["granite"] = "stone_granite",
        ["polished_granite"] = "stone_granite_smooth",
        ["diorite"] = "stone_diorite",
        ["polished_diorite"] = "stone_diorite_smooth",
        ["andesite"] = "stone_andesite",
        ["polished_andesite"] = "stone_andesite_smooth",
        ["end_stone_bricks"] = "end_bricks",
        ["end_stone_brick"] = "end_bricks",
        ["nether_bricks"] = "nether_brick",
        ["nether_brick"] = "nether_brick",
        ["red_nether_bricks"] = "red_nether_brick",
        ["red_nether_brick"] = "red_nether_brick",
        ["nether_quartz_ore"] = "quartz_ore",
        ["quartz_ore"] = "quartz_ore",
        ["quartz"] = "quartz_block_side",
        ["purpur_block"] = "purpur_block",
        ["purpur"] = "purpur_block",
        ["anvil"] = "anvil_base",
        ["chipped_anvil"] = "anvil_base",
        ["damaged_anvil"] = "anvil_base",
        ["heavy_weighted_pressure_plate"] = "iron_block",
        ["light_weighted_pressure_plate"] = "gold_block",
        ["note_block"] = "noteblock",
        ["slime_block"] = "slime",
        ["honeycomb_block"] = "honeycomb",
        ["magma_block"] = "magma",
        ["cobweb"] = "web",
        ["dead_bush"] = "deadbush",
        ["lily_pad"] = "waterlily",
        ["spawner"] = "mob_spawner",
        ["wet_sponge"] = "sponge_wet",
        ["snow_block"] = "snow",
        ["powder_snow"] = "powder_snow",
        ["iron_chain"] = "chain1",
        ["chain"] = "chain1",
        ["lightning_rod"] = "lightning_rod",
        ["torch"] = "torch_on",
        ["wall_torch"] = "torch_on",
        ["soul_torch"] = "soul_torch",
        ["soul_wall_torch"] = "soul_torch",
        ["redstone_torch"] = "redstone_torch_on",
        ["redstone_wall_torch"] = "redstone_torch_on",
        ["redstone_wire"] = "redstone_dust_cross",
        ["tripwire"] = "trip_wire",
        ["tripwire_hook"] = "trip_wire_source",
        ["redstone_lamp"] = "redstone_lamp_off",
        ["powered_rail"] = "rail_golden_powered",
        ["detector_rail"] = "rail_detector",
        ["activator_rail"] = "rail_activator",
        ["rail"] = "rail_normal",
        ["comparator"] = "comparator_off",
        ["repeater"] = "repeater_off",
        ["target"] = "target_side",
        ["prismarine"] = "prismarine_rough",
        ["dark_prismarine"] = "prismarine_dark",
        ["bricks"] = "brick",
        ["conduit"] = "conduit_cage",
        ["chorus_flower"] = "chorus_flower",
        ["chorus_plant"] = "chorus_plant",
        ["melon_stem"] = "melon_stem_disconnected",
        ["attached_melon_stem"] = "melon_stem_connected",
        ["pumpkin_stem"] = "pumpkin_stem_disconnected",
        ["attached_pumpkin_stem"] = "pumpkin_stem_connected",
        ["wheat"] = "wheat_stage_7",
        ["carrots"] = "carrots_stage_3",
        ["potatoes"] = "potatoes_stage_3",
        ["beetroots"] = "beetroots_stage_3",
        ["nether_wart"] = "nether_wart_stage_2",
        ["cocoa"] = "cocoa_stage_2",
        ["sweet_berry_bush"] = "sweet_berry_bush_stage3",
        ["torchflower_crop"] = "torchflower",
        ["pitcher_crop"] = "pitcher_crop_top",
        ["pitcher_plant"] = "pitcher_crop_top",
        ["short_grass"] = "tallgrass",
        ["tall_grass"] = "tallgrass",
        ["fern"] = "double_plant_fern_carried",
        ["large_fern"] = "double_plant_fern_carried",
        ["sunflower"] = "double_plant_sunflower_front",
        ["lilac"] = "double_plant_rose_top",
        ["peony"] = "double_plant_paeonia_top",
        ["rose_bush"] = "double_plant_rose_top",
        ["allium"] = "flower_allium",
        ["azure_bluet"] = "flower_houstonia",
        ["blue_orchid"] = "flower_blue_orchid",
        ["cornflower"] = "flower_cornflower",
        ["dandelion"] = "flower_dandelion",
        ["golden_dandelion"] = "golden_dandelion",
        ["lily_of_the_valley"] = "flower_lily_of_the_valley",
        ["oxeye_daisy"] = "flower_oxeye_daisy",
        ["poppy"] = "flower_rose",
        ["red_tulip"] = "flower_tulip_red",
        ["orange_tulip"] = "flower_tulip_orange",
        ["pink_tulip"] = "flower_tulip_pink",
        ["white_tulip"] = "flower_tulip_white",
        ["wither_rose"] = "flower_wither_rose",
        ["fire"] = "fire_0",
        ["soul_fire"] = "soul_fire_0",
        ["water"] = "water_still",
        ["lava"] = "lava_still",
        ["bubble_column"] = "bubble_column_inner_a",
        ["nether_portal"] = "portal",
        ["frosted_ice"] = "frosted_ice_0",
        ["pointed_dripstone"] = "pointed_dripstone_up_tip",
        ["big_dripleaf"] = "big_dripleaf_top",
        ["small_dripleaf"] = "small_dripleaf_top",
        ["azalea"] = "azalea_side",
        ["flowering_azalea"] = "flowering_azalea_side",
        ["cave_vines"] = "cave_vines_head",
        ["cave_vines_plant"] = "cave_vines_body",
        ["twisting_vines"] = "twisting_vines_base",
        ["twisting_vines_plant"] = "twisting_vines_bottom",
        ["weeping_vines"] = "weeping_vines_base",
        ["seagrass"] = "seagrass",
        ["tall_seagrass"] = "seagrass_carried",
        ["bamboo"] = "bamboo_singleleaf",
        ["azalea_leaves"] = "azalea_leaves_opaque",
        ["flowering_azalea_leaves"] = "azalea_leaves_flowers_opaque",
        ["iron_door"] = "door_iron_lower",
        ["tinted_glass"] = "tinted_glass",
        ["structure_block"] = "structure_block",
        ["jigsaw"] = "jigsaw_side",
        ["stonecutter"] = "stonecutter_side",
        ["lodestone"] = "lodestone_side",
        ["packed_ice"] = "ice_packed",
        ["rooted_dirt"] = "dirt_with_roots",
        ["suspicious_gravel"] = "suspicious_gravel_0",
        ["suspicious_sand"] = "suspicious_sand_0",
        ["closed_eyeblossom"] = "eyeblossom_dormant",
        ["open_eyeblossom"] = "eyeblossom_blooming",
        ["dripstone_block"] = "dripstone_block",
        ["heavy_core"] = "heavy_core",
        ["deepslate_bricks"] = "deepslate/deepslate_bricks",
        ["deepslate_brick"] = "deepslate/deepslate_bricks",
        ["deepslate_tiles"] = "deepslate/deepslate_tiles",
        ["deepslate_tile"] = "deepslate/deepslate_tiles",
        ["cracked_deepslate_bricks"] = "deepslate/cracked_deepslate_bricks",
        ["cracked_deepslate_tiles"] = "deepslate/cracked_deepslate_tiles",
        ["chiseled_deepslate"] = "deepslate/chiseled_deepslate",
        ["polished_deepslate"] = "deepslate/polished_deepslate",
        ["cobbled_deepslate"] = "deepslate/cobbled_deepslate",
        ["deepslate_coal_ore"] = "deepslate/deepslate_coal_ore",
        ["deepslate_copper_ore"] = "deepslate/deepslate_copper_ore",
        ["deepslate_diamond_ore"] = "deepslate/deepslate_diamond_ore",
        ["deepslate_emerald_ore"] = "deepslate/deepslate_emerald_ore",
        ["deepslate_gold_ore"] = "deepslate/deepslate_gold_ore",
        ["deepslate_iron_ore"] = "deepslate/deepslate_iron_ore",
        ["deepslate_lapis_ore"] = "deepslate/deepslate_lapis_ore",
        ["deepslate_redstone_ore"] = "deepslate/deepslate_redstone_ore",
        ["mud_bricks"] = "mud_bricks",
        ["mud_brick"] = "mud_bricks",
        ["resin_bricks"] = "resin_bricks",
        ["resin_brick"] = "resin_bricks",
        ["tuff_bricks"] = "tuff_bricks",
        ["tuff_brick"] = "tuff_bricks",
        ["sulfur_bricks"] = "sulfur_bricks",
        ["sulfur_brick"] = "sulfur_bricks",
        ["cinnabar_bricks"] = "cinnabar_bricks",
        ["cinnabar_brick"] = "cinnabar_bricks",
        ["polished_blackstone_bricks"] = "polished_blackstone_bricks",
        ["polished_blackstone_brick"] = "polished_blackstone_bricks",
        ["prismarine_bricks"] = "prismarine_bricks",
        ["prismarine_brick"] = "prismarine_bricks",
        ["petrified_oak_slab"] = "planks_oak",
        ["copper_wall_torch"] = "copper_torch",
    };

    private static readonly Dictionary<string, string> LegacyWood = new(StringComparer.Ordinal)
    {
        ["oak"] = "oak",
        ["spruce"] = "spruce",
        ["birch"] = "birch",
        ["jungle"] = "jungle",
        ["acacia"] = "acacia",
        ["dark_oak"] = "big_oak",
    };

    private static readonly string[] ModernWoods = ["mangrove", "cherry", "pale_oak", "poplar"];
    private static readonly string[] AllWoods = BuildAllWoods();

    private static readonly string[] Colors = ["white", "orange", "magenta", "light_blue", "yellow", "lime", "pink", "gray", "light_gray", "cyan", "purple", "blue", "brown", "green", "red", "black"];
    private static readonly Dictionary<string, string> LegacyColors = new(StringComparer.Ordinal) { ["light_gray"] = "silver" };
    private static readonly Dictionary<string, string> CoralColors = new(StringComparer.Ordinal)
    {
        ["tube"] = "blue",
        ["brain"] = "pink",
        ["bubble"] = "purple",
        ["fire"] = "red",
        ["horn"] = "yellow",
    };
    private static readonly string[] DerivedSuffixes = ["stairs", "slab", "wall", "fence_gate", "fence", "pressure_plate", "button", "wall_hanging_sign", "hanging_sign", "wall_sign", "sign", "trapdoor", "door", "pane", "carpet", "wall_fan", "fan"];
    private static readonly Regex CoralRegex = new("^(dead_)?(tube|brain|bubble|fire|horn)_coral(_block|_fan|_wall_fan)?$", RegexOptions.CultureInvariant);
    private static readonly Regex CopperRegex = new("^(exposed_|weathered_|oxidized_)?copper_(.+)$", RegexOptions.CultureInvariant);
    private static readonly Regex LightningRodRegex = new("^(exposed_|weathered_|oxidized_)?lightning_rod$", RegexOptions.CultureInvariant);

    /// <summary>贴图索引的诊断信息（目录缺失或扫描失败时非空）。</summary>
    public static string IndexDiagnostic
    {
        get
        {
            EnsureIndex();
            return indexDiagnostic;
        }
    }

    /// <summary>已索引的方块面贴图数量（0 表示未找到贴图目录）。</summary>
    public static int IndexedTextureCount
    {
        get { return EnsureIndex().Count; }
    }

    /// <summary>把方块状态 id 解析成 side/top/bottom/front 四个面贴图名；无法解析时返回 false。</summary>
    public static bool TryResolveFaces(string blockId, out string side, out string top, out string bottom, out string front)
    {
        string[] resolved = ResolveBlock(blockId, 0);
        if (resolved is null)
        {
            side = string.Empty;
            top = string.Empty;
            bottom = string.Empty;
            front = string.Empty;
            return false;
        }
        side = resolved[0];
        top = resolved[1];
        bottom = resolved[2];
        front = resolved[3];
        return true;
    }

    /// <summary>解析方块贴图并合成 64×16 图集与逐面 UV geo JSON；贴图索引缺失、方块未解析或贴图读取失败时返回 null。</summary>
    public static DisplayEntitiesBlockTextureSet TryCreate(string blockId)
    {
        Dictionary<string, string> index = EnsureIndex();
        if (index.Count == 0)
        {
            return null;
        }
        string[] resolved = ResolveBlock(blockId, 0);
        if (resolved is null)
        {
            return null;
        }
        string[] names = [resolved[0], resolved[1], resolved[2], resolved[3]];
        int[] offsets = [XSide, XTop, XBottom, XFront];
        byte[] atlas = new byte[AtlasWidth * AtlasHeight * 4];
        for (int i = 0; i < names.Length; i++)
        {
            if (!index.TryGetValue(names[i], out string path))
            {
                return null;
            }
            byte[] tile = LoadTile(path);
            if (tile is null)
            {
                return null;
            }
            BlitTile(atlas, tile, offsets[i]);
        }
        BitmapSource bitmap = BitmapSource.Create(AtlasWidth, AtlasHeight, 96, 96, PixelFormats.Bgra32, null, atlas, AtlasWidth * 4);
        bitmap.Freeze();
        return new DisplayEntitiesBlockTextureSet
        {
            Side = resolved[0],
            Top = resolved[1],
            Bottom = resolved[2],
            Front = resolved[3],
            Atlas = bitmap,
            GeoJson = TexturedBlockGeoJson,
        };
    }

    private static string[] BuildAllWoods()
    {
        List<string> list = new(LegacyWood.Keys);
        list.AddRange(ModernWoods);
        list.Add("bamboo");
        list.Add("crimson");
        list.Add("warped");
        list.Sort(static (string a, string b) =>
        {
            int byLength = b.Length.CompareTo(a.Length);
            return byLength != 0 ? byLength : StringComparer.Ordinal.Compare(a, b);
        });
        return list.ToArray();
    }

    private static Dictionary<string, string> EnsureIndex()
    {
        lock (Gate)
        {
            if (indexTried)
            {
                return textureIndex;
            }
            indexTried = true;
            Dictionary<string, string> map = new(StringComparer.OrdinalIgnoreCase);
            try
            {
                string directory = Path.Combine(AppContext.BaseDirectory, "Resource", "Common", "Image", "Block");
                if (Directory.Exists(directory))
                {
                    foreach (string file in Directory.EnumerateFiles(directory, "*.png", SearchOption.AllDirectories))
                    {
                        string relative = Path.GetRelativePath(directory, file).Replace(Path.DirectorySeparatorChar, '/');
                        if (relative.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
                        {
                            relative = relative.Substring(0, relative.Length - ".png".Length);
                        }
                        map[relative] = file;
                    }
                }
                indexDiagnostic = map.Count > 0 ? string.Empty : "未找到方块贴图目录 Resource/Common/Image/Block";
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
            {
                indexDiagnostic = "扫描方块贴图目录失败：" + ex.Message;
            }
            textureIndex = map;
            return textureIndex;
        }
    }

    private static byte[] LoadTile(string path)
    {
        try
        {
            PngBitmapDecoder decoder = new(new Uri(path, UriKind.Absolute), BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            if (decoder.Frames.Count == 0)
            {
                return null;
            }
            BitmapSource source = decoder.Frames[0];
            if (source.Format != PixelFormats.Bgra32)
            {
                FormatConvertedBitmap converted = new(source, PixelFormats.Bgra32, null, 0);
                converted.Freeze();
                source = converted;
            }
            int width = source.PixelWidth;
            int height = source.PixelHeight;
            if (width <= 0 || height <= 0)
            {
                return null;
            }
            byte[] sourcePixels = new byte[width * height * 4];
            source.CopyPixels(sourcePixels, width * 4, 0);
            // 动画贴图是帧条（如 16×512）：只取第一帧；其余非 16×16 尺寸最近邻采样到 16×16。
            int frameWidth = width;
            int frameHeight = height;
            if (height > width && height % width == 0)
            {
                frameHeight = width;
            }
            else if (width > height && width % height == 0)
            {
                frameWidth = height;
            }
            byte[] tile = new byte[TileSize * TileSize * 4];
            for (int y = 0; y < TileSize; y++)
            {
                int sy = Math.Min(frameHeight - 1, y * frameHeight / TileSize);
                for (int x = 0; x < TileSize; x++)
                {
                    int sx = Math.Min(frameWidth - 1, x * frameWidth / TileSize);
                    int sourceOffset = (sy * width + sx) * 4;
                    int targetOffset = (y * TileSize + x) * 4;
                    tile[targetOffset] = sourcePixels[sourceOffset];
                    tile[targetOffset + 1] = sourcePixels[sourceOffset + 1];
                    tile[targetOffset + 2] = sourcePixels[sourceOffset + 2];
                    tile[targetOffset + 3] = sourcePixels[sourceOffset + 3];
                }
            }
            return tile;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or InvalidOperationException or FileFormatException)
        {
            return null;
        }
    }

    private static void BlitTile(byte[] atlas, byte[] tile, int xOffset)
    {
        for (int y = 0; y < TileSize; y++)
        {
            Buffer.BlockCopy(tile, y * TileSize * 4, atlas, (y * AtlasWidth + xOffset) * 4, TileSize * 4);
        }
    }

    private const string TexturedBlockGeoJson = """{"format_version":"1.12.0","minecraft:geometry":[{"description":{"identifier":"geometry.display_block_textured","texture_width":64,"texture_height":16},"bones":[{"name":"body","pivot":[0,8,0],"cubes":[{"origin":[-8,0,-8],"size":[16,16,16],"uv":{"north":{"uv":[48,0],"uv_size":[16,16]},"south":{"uv":[0,0],"uv_size":[16,16]},"east":{"uv":[0,0],"uv_size":[16,16]},"west":{"uv":[0,0],"uv_size":[16,16]},"up":{"uv":[16,0],"uv_size":[16,16]},"down":{"uv":[32,0],"uv_size":[16,16]}}}]}]}]}""";

    private static string[] ResolveBlock(string rawId, int depth)
    {
        if (depth > 6)
        {
            return null;
        }
        string id = (rawId ?? string.Empty).Trim().ToLowerInvariant();
        int bracket = id.IndexOf('[');
        if (bracket >= 0)
        {
            id = id.Substring(0, bracket).Trim();
        }
        if (id.StartsWith("minecraft:", StringComparison.Ordinal))
        {
            id = id.Substring("minecraft:".Length);
        }
        if (id.Length == 0)
        {
            return null;
        }
        int colon = id.LastIndexOf(':');
        if (colon >= 0)
        {
            id = id.Substring(colon + 1);
        }
        Dictionary<string, string> index = EnsureIndex();
        if (Special.TryGetValue(id, out string[] special))
        {
            return [special[0], special[1], special[2], special[3]];
        }
        if (id == "air" || id == "cave_air" || id == "void_air")
        {
            return null;
        }
        if (id.StartsWith("potted_", StringComparison.Ordinal))
        {
            string direct = Pick(index, id + "_plant");
            if (direct is not null)
            {
                return Faces(direct);
            }
            string inner = id.Substring("potted_".Length);
            string[] potted = ResolveBlock(inner, depth + 1) ?? ResolveBlock(inner + "s", depth + 1);
            if (potted is not null)
            {
                return Faces(potted[1] ?? potted[0]);
            }
            return Faces("flower_pot");
        }
        if (id.StartsWith("waxed_", StringComparison.Ordinal))
        {
            return ResolveBlock(id.Substring("waxed_".Length), depth + 1);
        }
        if (id.StartsWith("infested_", StringComparison.Ordinal))
        {
            return ResolveBlock(id.Substring("infested_".Length), depth + 1);
        }
        Match coral = CoralRegex.Match(id);
        if (coral.Success)
        {
            string dead = coral.Groups[1].Success ? "_dead" : string.Empty;
            string coralColor = CoralColors[coral.Groups[2].Value];
            string coralKind = coral.Groups[3].Value;
            if (coralKind == "_fan" || coralKind == "_wall_fan")
            {
                return Faces("coral_fan_" + coralColor + dead);
            }
            return Faces("coral_" + coralColor + dead);
        }
        if (id == "terracotta")
        {
            return Faces("hardened_clay");
        }
        if (id == "shulker_box")
        {
            return Faces("shulker_top_undyed");
        }
        if (id == "candle")
        {
            return Faces("candles/candle");
        }
        if (id == "candle_cake")
        {
            return Faces("cake_top");
        }
        if (id == "glass")
        {
            return Faces("glass");
        }
        string[] wood = ResolveWood(id, index);
        if (wood is not null)
        {
            return wood;
        }
        string[] colored = ResolveColor(id, index);
        if (colored is not null)
        {
            return colored;
        }
        if (Alias.TryGetValue(id, out string alias))
        {
            return Faces(alias);
        }
        if (index.ContainsKey(id))
        {
            return Faces(id);
        }
        if (index.ContainsKey(id + "_side"))
        {
            return Faces(id + "_side", Pick(index, id + "_top", id + "_side"), Pick(index, id + "_bottom", id + "_top", id + "_side"), Pick(index, id + "_front", id + "_side"));
        }
        if (index.ContainsKey(id + "_top"))
        {
            return Faces(Pick(index, id + "_side", id + "_top"), id + "_top", Pick(index, id + "_bottom", id + "_top"));
        }
        Match copper = CopperRegex.Match(id);
        if (copper.Success)
        {
            string copperBase = copper.Groups[1].Value + "copper";
            string copperRest = copper.Groups[2].Value;
            if (copperRest == "door")
            {
                return Faces(copperBase + "_door_bottom", copperBase + "_door_top", copperBase + "_door_top");
            }
            if (copperRest == "chain")
            {
                return Faces(Pick(index, copperBase + "_chain1", "copper_chain1"));
            }
            if (copperRest == "golem_statue")
            {
                return Faces(Pick(index, copperBase + "_block", "copper_block"));
            }
            if (copperRest == "trapdoor" || copperRest == "grate" || copperRest == "bulb" || copperRest == "bars" || copperRest == "lantern")
            {
                return Faces(Pick(index, copperBase + "_" + copperRest));
            }
        }
        if (LightningRodRegex.IsMatch(id))
        {
            return Faces(index.ContainsKey(id) ? id : "lightning_rod");
        }
        foreach (string suffix in DerivedSuffixes)
        {
            string tail = "_" + suffix;
            if (id.Length > tail.Length && id.EndsWith(tail, StringComparison.Ordinal))
            {
                string[] derived = ResolveBlock(id.Substring(0, id.Length - tail.Length), depth + 1);
                if (derived is not null)
                {
                    return Faces(derived[0], derived[1], derived[2], derived[3]);
                }
            }
        }
        return null;
    }

    private sealed class WoodParts
    {
        public string Planks { get; set; }
        public string LogSide { get; set; }
        public string LogTop { get; set; }
        public string StrippedSide { get; set; }
        public string StrippedTop { get; set; }
        public string Leaves { get; set; }
        public string Sapling { get; set; }
        public string DoorLow { get; set; }
        public string DoorTop { get; set; }
        public string Trapdoor { get; set; }
        public string Shelf { get; set; }
        public string Mosaic { get; set; }
    }

    private static string[] ResolveWood(string id, Dictionary<string, string> index)
    {
        foreach (string wood in AllWoods)
        {
            string prefix = wood + "_";
            if (!id.StartsWith(prefix, StringComparison.Ordinal))
            {
                continue;
            }
            string rest = id.Substring(prefix.Length);
            WoodParts parts = GetWoodParts(wood, index);
            switch (rest)
            {
                case "planks":
                    return Faces(parts.Planks);
                case "log":
                case "stem":
                case "block":
                    return Faces(parts.LogSide, parts.LogTop, parts.LogTop);
                case "wood":
                case "hyphae":
                    return Faces(parts.LogSide, parts.LogSide, parts.LogSide);
                case "shelf":
                    return Faces(parts.Shelf);
                case "mosaic":
                    return Faces(parts.Mosaic);
                case "leaves":
                    return Faces(parts.Leaves);
                case "sapling":
                    return Faces(parts.Sapling);
                case "door":
                    return Faces(parts.DoorLow, parts.DoorTop, parts.DoorTop);
                case "trapdoor":
                    return Faces(parts.Trapdoor);
                case "button":
                case "pressure_plate":
                case "fence":
                case "fence_gate":
                case "sign":
                case "wall_sign":
                case "hanging_sign":
                case "wall_hanging_sign":
                case "slab":
                case "stairs":
                case "wall":
                    return Faces(parts.Planks);
            }
        }
        foreach (string wood in AllWoods)
        {
            WoodParts parts = GetWoodParts(wood, index);
            if (id == "stripped_" + wood + "_log" || id == "stripped_" + wood + "_stem" || id == "stripped_" + wood + "_block")
            {
                return Faces(parts.StrippedSide, parts.StrippedTop, parts.StrippedTop);
            }
            if (id == "stripped_" + wood + "_wood" || id == "stripped_" + wood + "_hyphae")
            {
                return Faces(parts.StrippedSide, parts.StrippedSide, parts.StrippedSide);
            }
        }
        return null;
    }

    private static WoodParts GetWoodParts(string wood, Dictionary<string, string> index)
    {
        bool legacy = LegacyWood.TryGetValue(wood, out string leg);
        bool nether = wood == "crimson" || wood == "warped";
        bool bamboo = wood == "bamboo";
        WoodParts parts = new();
        if (legacy)
        {
            parts.Planks = Pick(index, "planks_" + leg);
            parts.LogSide = Pick(index, "log_" + leg);
            parts.LogTop = Pick(index, "log_" + leg + "_top");
            parts.StrippedSide = Pick(index, "stripped_" + wood + "_log");
            parts.StrippedTop = Pick(index, "stripped_" + wood + "_log_top");
            parts.Leaves = Pick(index, "leaves_" + leg + "_opaque");
            parts.Sapling = wood == "dark_oak" ? Pick(index, "sapling_roofed_oak") : Pick(index, "sapling_" + leg);
            parts.DoorLow = Pick(index, wood == "oak" ? "door_wood_lower" : "door_" + wood + "_lower");
            parts.DoorTop = Pick(index, wood == "oak" ? "door_wood_upper" : "door_" + wood + "_upper");
            parts.Trapdoor = Pick(index, wood == "oak" ? "trapdoor" : wood + "_trapdoor");
            parts.Shelf = Pick(index, wood + "_shelf");
        }
        else if (nether)
        {
            parts.Planks = Pick(index, "huge_fungus/" + wood + "_planks");
            parts.LogSide = Pick(index, "huge_fungus/" + wood + "_stem_side", "huge_fungus/" + wood + "_log_side");
            parts.LogTop = Pick(index, "huge_fungus/" + wood + "_stem_top", "huge_fungus/" + wood + "_log_top");
            parts.StrippedSide = Pick(index, "huge_fungus/stripped_" + wood + "_stem_side", "huge_fungus/stripped_" + wood + "_log_side");
            parts.StrippedTop = Pick(index, "huge_fungus/stripped_" + wood + "_stem_top", "huge_fungus/stripped_" + wood + "_log_top");
            parts.Leaves = Pick(index, wood == "crimson" ? "nether_wart_block" : "warped_wart_block");
            parts.DoorLow = Pick(index, "huge_fungus/" + wood + "_door_lower");
            parts.DoorTop = Pick(index, "huge_fungus/" + wood + "_door_upper", "huge_fungus/" + wood + "_door_top");
            parts.Trapdoor = Pick(index, "huge_fungus/" + wood + "_trapdoor");
        }
        else if (bamboo)
        {
            parts.Planks = Pick(index, "bamboo_planks");
            parts.LogSide = Pick(index, "bamboo_block");
            parts.LogTop = Pick(index, "bamboo_block_top");
            parts.StrippedSide = Pick(index, "stripped_bamboo_block");
            parts.StrippedTop = Pick(index, "stripped_bamboo_block_top");
            parts.Sapling = Pick(index, "bamboo_sapling");
            parts.DoorLow = Pick(index, "bamboo_door_bottom");
            parts.DoorTop = Pick(index, "bamboo_door_top");
            parts.Trapdoor = Pick(index, "bamboo_trapdoor");
            parts.Shelf = Pick(index, "bamboo_shelf");
            parts.Mosaic = Pick(index, "bamboo_mosaic");
        }
        else
        {
            parts.Planks = Pick(index, wood + "_planks");
            parts.LogSide = Pick(index, wood + "_log_side");
            parts.LogTop = Pick(index, wood + "_log_top");
            parts.StrippedSide = Pick(index, "stripped_" + wood + "_log_side");
            parts.StrippedTop = Pick(index, "stripped_" + wood + "_log_top");
            parts.Leaves = wood == "poplar" ? Pick(index, "orange_poplar_leaves", "poplar_leaves") : Pick(index, wood + "_leaves", wood + "_leaves_opaque");
            parts.Sapling = wood == "mangrove" ? Pick(index, "mangrove_propagule") : Pick(index, wood + "_sapling");
            parts.DoorLow = Pick(index, wood + "_door_bottom");
            parts.DoorTop = Pick(index, wood + "_door_top");
            parts.Trapdoor = Pick(index, wood + "_trapdoor");
            parts.Shelf = Pick(index, wood + "_shelf");
        }
        return parts;
    }

    private static string[] ResolveColor(string id, Dictionary<string, string> index)
    {
        foreach (string color in Colors)
        {
            string prefix = color + "_";
            if (!id.StartsWith(prefix, StringComparison.Ordinal))
            {
                continue;
            }
            string rest = id.Substring(prefix.Length);
            string legacy = LegacyColors.TryGetValue(color, out string mapped) ? mapped : color;
            switch (rest)
            {
                case "wool":
                case "banner":
                case "wall_banner":
                case "carpet":
                    return Faces(Pick(index, "wool_colored_" + legacy));
                case "concrete":
                    return Faces(Pick(index, "concrete_" + legacy));
                case "concrete_powder":
                    return Faces(Pick(index, "concrete_powder_" + legacy));
                case "terracotta":
                    return Faces(Pick(index, "hardened_clay_stained_" + legacy));
                case "glazed_terracotta":
                    return Faces(Pick(index, "glazed_terracotta_" + legacy));
                case "stained_glass":
                    return Faces(Pick(index, "glass_" + legacy));
                case "stained_glass_pane":
                    return Faces(Pick(index, "glass_pane_top_" + legacy, "glass_" + legacy));
                case "candle":
                    return Faces(Pick(index, "candles/" + color + "_candle"));
                case "candle_cake":
                    return Faces(Pick(index, "candles/" + color + "_candle_lit", "candles/" + color + "_candle", "cake_top"));
                case "shulker_box":
                    return Faces(Pick(index, "shulker_top_" + legacy));
                case "bed":
                    return Faces("bed_head_side", "bed_head_top", "planks_oak", "bed_head_side");
            }
        }
        return null;
    }

    private static string[] Faces(string side, string top = null, string bottom = null, string front = null)
    {
        if (side is null)
        {
            return null;
        }
        return [side, top ?? side, bottom ?? top ?? side, front ?? side];
    }

    private static string Pick(Dictionary<string, string> index, params string[] names)
    {
        foreach (string name in names)
        {
            if (name is not null && index.ContainsKey(name))
            {
                return name;
            }
        }
        return null;
    }
}

using System;
using ArchiveDef;
using BepInEx;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using GameDef;
using HarmonyLib;
using Recipe = Il2CppSystem.Collections.Generic.List<GameDef.LevelUpConsumptionInfo>;
using WeaponList = Il2CppSystem.Collections.Generic.List<ArchiveDef.WeaponInfo>;

namespace HiddenPipe;

[BepInPlugin(PluginId, "Hidden Pipe", "1.1.0")]
public sealed class Plugin : BasePlugin
{
    private const string PluginId = "local.ailimit.hiddenpipe";
    private const int RewardShop = 2099;
    private const int WeaponId = 1166;
    private const int LastStage = 1169;
    private const int RustyRod = 45;
    private const int Carbon = 101;
    private const int FirstModule = 11001;
    // 自定义编号只用于本次打开的商店，避开游戏自带的商品编号。
    private const int GoodsId = 20991166;
    private static ManualLogSource log = null!;

    public override void Load()
    {
        log = Log;
        new Harmony(PluginId).PatchAll(typeof(Plugin));
        log.LogInfo("Ready: Sword_SuperWaterPipe (1166), DLC reward shop 2099, free.");
    }

    // The current definition, not its successor, pays for the next step.
    // Switch the shared definitions so already owned weapons use the same
    // recipe in the menu and at checkout. Never edit a player's inventory.
    private sealed class Recipes
    {
        internal readonly WeaponDefine[] Pipe = new WeaponDefine[LastStage - WeaponId];
        internal readonly Recipe[] Trial = new Recipe[LastStage - WeaponId];
        internal readonly Recipe[] Story = new Recipe[LastStage - WeaponId];
        internal bool InTrial = true;
    }

    private static Recipes? recipes;
    private static Recipes? ReadRecipes(Config data)
    {
        var set = new Recipes();
        for (int i = 0; i <= set.Pipe.Length; ++i)
        {
            int id = WeaponId + i;
            var pipe = data.GetWeaponByID(id, null);
            if (pipe == null || pipe.ID != id || pipe.FamilyID != 999 || pipe.NameID != 1101133
                || pipe.Resource != "Sword_SuperWaterPipe" || pipe.PreID != (i == 0 ? 0 : id - 1)
                || pipe.NextID != (id == LastStage ? 0 : id + 1)) return null;
            if (id == LastStage) break;
            var trial = pipe.LevelUpConsumption;
            var rod = data.GetWeaponByID(RustyRod + i, null);
            var cost = rod?.LevelUpConsumption;
            if (trial == null || trial.Count != 1 || trial[0].ItemID != FirstModule + i || trial[0].ItemCount != 1
                || rod == null || rod.Resource != "Sword_WaterPipe" || rod.FamilyID != 5 || rod.NextID != RustyRod + i + 1
                || cost == null || cost.Count != 1 || cost[0].ItemID != Carbon || cost[0].ItemCount != 3 + i) return null;

            set.Pipe[i] = pipe;
            set.Trial[i] = trial;
            set.Story[i] = new Recipe();
            set.Story[i].Add(new LevelUpConsumptionInfo { ItemID = cost[0].ItemID, ItemCount = cost[0].ItemCount });
        }
        return set;
    }

    private static void SetMode(bool trial)
    {
        try
        {
            var data = GlobalConfig.ConfigData;
            if (data?.Weapon == null || data.Weapon.Count == 0) return;
            if (recipes == null || data.GetWeaponByID(WeaponId, null)?.Pointer != recipes.Pipe[0].Pointer)
                recipes = ReadRecipes(data);
            var set = recipes;
            if (set == null)
            {
                log.LogWarning("Unexpected pipe or rod definitions. Upgrade materials left unchanged.");
                return;
            }
            if (set.InTrial == trial) return;
            var source = trial ? set.Story : set.Trial;
            var target = trial ? set.Trial : set.Story;
            for (int i = 0; i < set.Pipe.Length; ++i)
                if (set.Pipe[i].LevelUpConsumption?.Pointer != source[i].Pointer) return;
            for (int i = 0; i < set.Pipe.Length; ++i)
                set.Pipe[i].LevelUpConsumption = target[i];
            set.InTrial = trial;
            log.LogInfo(trial ? "Trial: restored original module costs." : "Story: pipe upgrades use item 101 x3, x4, x5.");
        }
        catch (Exception ex)
        {
            log.LogError($"Cannot switch pipe recipes: {ex}");
        }
    }

    [HarmonyPrefix, HarmonyPatch(typeof(EquipUpgradeView), nameof(EquipUpgradeView.OnShow))]
    private static void UpgradeMenu() => SetMode(PlayerSys.Instance?.RoguelikeModeRunning == true);

    [HarmonyPrefix, HarmonyPatch(typeof(PlayerSys), nameof(PlayerSys.WeaponLevelUp))]
    private static void BeforeUpgrade(PlayerSys __instance, WeaponInfo __0)
    {
        if (__0 != null && __0.DefineId is >= WeaponId and < LastStage)
            SetMode(__instance.RoguelikeModeRunning);
    }

    [HarmonyPrefix, HarmonyPatch(typeof(Logic.RoguelikeAbility.RoguelikeWeaponUpgradeView), "OnEnable")]
    private static void TrialMenu() => SetMode(true);

    private static bool HasPipe(WeaponList? weapons)
    {
        if (weapons is null) return false;
        for (int i = 0; i < weapons.Count; i++)
        {
            var weapon = weapons[i];
            if (weapon != null && weapon.DefineId is >= WeaponId and <= LastStage)
                return true;
        }
        return false;
    }

    private static bool CheckConfig(GameDef.Config data)
    {
        var weapon = data.GetWeaponByID(WeaponId, null);
        return weapon != null && weapon.Resource == "Sword_SuperWaterPipe"
            && weapon.NameID == 1101133 && weapon.FamilyID == 999 && weapon.PreID == 0
            && data.GetShopItemInfoByID(100010, null)?.ShopID == RewardShop
            && data.GetShopItemInfoByID(100012, null)?.ShopID == RewardShop
            && data.GetShopItemInfoByID(GoodsId, null) == null;
    }

    // GetShop 构建本次交易的临时字典。游戏的分类、确认、发放流程仍由原生商店处理。
    [HarmonyPostfix, HarmonyPatch(typeof(ShopManager), nameof(ShopManager.GetShop))]
    private static void Offer(int __0, ShopInfo? __result)
    {
        if (__0 != RewardShop || __result == null) return;
        try
        {
            var shop = __result;
            if (shop.Model?.ID != RewardShop || shop.ShopData?.ShopID != RewardShop) return;
            var items = shop.ShopItemsDic;
            if (items == null || items.ContainsKey(GoodsId)) return;
            var player = PlayerSys.Instance;
            if (player == null || player.RoguelikeModeRunning) return;
            var archive = player.Archive;
            if (archive == null || archive.BackPackInfo == null) return;
            var data = GlobalConfig.ConfigData;
            if (data == null || !CheckConfig(data))
            {
                log.LogWarning("Weapon or shop data changed. No offer added.");
                return;
            }

            SetMode(false);
            bool owned = HasPipe(archive.BackPackInfo.WeaponInfoList)
                      || HasPipe(archive.PersonalStorage?.WeaponInfoList);
            var definition = new ShopItemInfoDefine
            {
                ID = GoodsId, ShopID = RewardShop, GoodsType = ItemType.Weapon,
                ItemID = WeaponId, ItemCount = 1, Price = 0,
                PriceItemID = 0, PriceItemCount = 0, AdditionalItemId = 0
            };
            var row = new ShopItemInfo
            {
                GoodsDefineId = GoodsId, ItemDefineId = WeaponId,
                BoughtCount = owned ? 1 : 0, _ShopItemDefine = definition
            };
            // 不调用 AddNewShopItem。它会把自定义商品号写入存档中的商店列表。
            items.Add(GoodsId, row);
            log.LogInfo($"Shop {RewardShop}: weapon {WeaponId}, price 0, materials 0, stock {row.ItemCount}.");
        }
        catch (Exception ex)
        {
            log.LogError($"Cannot add the hidden pipe: {ex}");
        }
    }
}

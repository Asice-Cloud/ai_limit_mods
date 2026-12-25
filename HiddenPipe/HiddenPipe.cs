using System;
using ArchiveDef;
using BepInEx;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using GameDef;
using HarmonyLib;
using WeaponList = Il2CppSystem.Collections.Generic.List<ArchiveDef.WeaponInfo>;

namespace HiddenPipe;

[BepInPlugin(PluginId, "Hidden Pipe", "1.0.0")]
public sealed class Plugin : BasePlugin
{
    private const string PluginId = "local.ailimit.hiddenpipe";
    private const int RewardShop = 2099;
    private const int WeaponId = 1166;
    private const int LastStage = 1169;
    // 自定义编号只用于本次打开的商店，避开游戏自带的商品编号。
    private const int GoodsId = 20991166;
    private static ManualLogSource log = null!;

    public override void Load()
    {
        log = Log;
        new Harmony(PluginId).PatchAll(typeof(Plugin));
        log.LogInfo("Ready: Sword_SuperWaterPipe (1166), DLC reward shop 2099, free.");
    }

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

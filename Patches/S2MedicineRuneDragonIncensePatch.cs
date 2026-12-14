extern alias GSD2;

using System;
using HarmonyLib;

namespace PKCore.Patches;

/// <summary>
/// Allows the Suikoden II Medicine Rune (emblem 0x51, e.g. Tuta) to trigger using an equipped
/// Dragon Incense / Dragon Censer (DOGU item ID 0x1C) in addition to Medicine (1) and Mega Medicine (2).
///
/// Priority when multiple healing items are equipped on the Medicine Rune bearer:
///   Dragon Incense (0x1C) > Mega Medicine (2) > Medicine (1)
///
/// Consumption guarantee:
///   BattlePlayerCharacter.PlayerCalcItem natively skips G2_SYS.G2_cnt_use when item_no == 0x1C,
///   so Dragon Incense remains unlimited and is never consumed when triggered by the Medicine Rune.
/// </summary>
public static class S2MedicineRuneDragonIncensePatch
{
    private const byte ItemIdMedicine = 1;
    private const byte ItemIdMegaMedicine = 2;
    private const byte ItemIdDragonIncense = 0x1C; // 28: Dragon Incense / Dragon Censer (party-wide, unlimited)
    private const byte ItemKindMask = 0x70;
    private const int EquipSlotCount = 3;

    public static void Initialize(Harmony harmony)
    {
        harmony.PatchAll(typeof(CheckOkushuriEquipPatch));
    }

    [HarmonyPatch(typeof(GSD2::BattlePlayerCharacter), nameof(GSD2::BattlePlayerCharacter.CheckOkushuriEquip))]
    private static class CheckOkushuriEquipPatch
    {
        [HarmonyPrefix]
        private static bool Prefix(GSD2::BattlePlayerCharacter __instance, ref int __result)
        {
            if (Plugin.Config == null || !Plugin.Config.EnableMedicineRuneDragonIncense.Value)
                return true;

            try
            {
                var variaList = GSD2::OldSrcBase.game_work?.chara_data?.c_varia_dat;
                if (variaList == null)
                    return true;

                int canosIdx = GSD2::OldSrcBase.CANOS(__instance.chara_id);
                if (canosIdx < 0 || canosIdx >= variaList.Length)
                    return true;

                var eqpItems = variaList[canosIdx]?.item_eqp;
                if (eqpItems == null)
                    return true;

                int dragonIncenseSlot = -1;
                int megaMedicineSlot = -1;
                int medicineSlot = -1;

                int count = Math.Min(EquipSlotCount, eqpItems.Length);
                for (int i = 0; i < count; i++)
                {
                    var item = eqpItems[i];
                    if (item == null)
                        continue;

                    // Only normal DOGU items (kind bits 0x70 == 0), matching vanilla CheckOkushuriEquip.
                    if ((item.use_cnt & ItemKindMask) != 0)
                        continue;

                    if (item.item_no == ItemIdDragonIncense)
                        dragonIncenseSlot = i;
                    else if (item.item_no == ItemIdMegaMedicine)
                        megaMedicineSlot = i;
                    else if (item.item_no == ItemIdMedicine)
                        medicineSlot = i;
                }

                if (dragonIncenseSlot >= 0)
                    __result = dragonIncenseSlot;
                else if (megaMedicineSlot >= 0)
                    __result = megaMedicineSlot;
                else if (medicineSlot >= 0)
                    __result = medicineSlot;
                else
                    __result = -1;

                return false;
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"[S2MedicineRuneDragonIncensePatch] Error in CheckOkushuriEquip: {ex.Message}");
                return true;
            }
        }
    }
}

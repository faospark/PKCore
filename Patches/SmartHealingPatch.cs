extern alias GSD1;
extern alias GSD2;

using System;
using System.Collections.Generic;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using ShareUI.Menu;
using UnityEngine.SceneManagement;

namespace PKCore.Patches;

/// <summary>
/// Smart After-Battle Healing Patch for Suikoden 1 &amp; 2:
/// - Suikoden 1: Uses Medicine (+100 HP), Mega Medicine (+500 HP), and Antitoxin (cures Poison)
///   from party members' personal inventories (no shared Party Bag in S1; consumes the injured
///   character's own items first, then allies' inventories).
/// - Suikoden 2: Automatically consumes healing items (Medicine, Fried Tacos, Mega Medicine,
///   Kindness Drops, Kindness Rain, Healing Wind, Antitoxin) from the Party Bag first, then
///   character personal inventories. Runs after SetDeadCharaHpOne so KO'd allies are revived
///   to 1 HP by vanilla without consuming Sacrificial Jizos.
/// Controlled entirely via the master toggle EnableSmartHealing.
/// </summary>
public static class SmartHealingPatch
{
    public const byte KindDogu = 0;
    public const byte KindDish = 6;
    public const byte FriedTacosItemNo = 54;
    public const byte ToastyStatusBit = 0x08;

    public static bool IsLoaded { get; private set; }
    private static bool _hasHealedThisBattle = false;
    private static bool _s1HasHealedThisBattle = false;

    public class ItemSourceRef
    {
        public bool IsBag;
        public int CharaNo;
        public string OwnerName;
        public int SlotIndex;
        public GSD2::PARTY_ITEM ItemRef;
        public byte ItemNo;
        public byte Kind;
        public byte Count;
        public int HealAmount;
        public bool IsPartyWide;
        public string ItemName;
    }

    /// <summary>
    /// Gets the count / charges from a PARTY_ITEM.
    /// In Suikoden 2, charges are stored strictly in the lower 4 bits (use_cnt & 0x0F).
    /// </summary>
    public static byte GetItemCount(GSD2::PARTY_ITEM item)
    {
        return item != null ? (byte)(item.use_cnt & 0x0F) : (byte)0;
    }

    /// <summary>
    /// Gets the item kind / category table index from a PARTY_ITEM.
    /// In Suikoden 2, kind is stored in bits 4-6 ((use_cnt >> 4) & 0x07).
    /// Kind 0 represents dogu_data (consumables, tools, scrolls).
    /// Kind 6 represents dish_data (cooked food dishes such as Fried Tacos).
    /// </summary>
    public static byte GetItemKind(GSD2::PARTY_ITEM item)
    {
        return item != null ? (byte)((item.use_cnt >> 4) & 0x07) : (byte)0;
    }

    /// <summary>
    /// Consumes 1 charge from a PARTY_ITEM.
    /// Decrements the lower 4 bits (Count) while preserving the upper bits (Kind and flags).
    /// When charges reach 0, completely zeroes out the slot (item_no = 0, use_cnt = 0).
    /// Returns true if the slot was completely depleted and emptied.
    /// </summary>
    public static bool ConsumeItemCharge(GSD2::PARTY_ITEM item)
    {
        if (item == null || item.item_no == 0) return true;
        byte count = (byte)(item.use_cnt & 0x0F);
        if (count > 0) count--;

        if (count > 0)
        {
            item.use_cnt = (byte)((item.use_cnt & 0xF0) | (count & 0x0F));
            return false;
        }
        else
        {
            item.item_no = 0;
            item.use_cnt = 0;
            return true;
        }
    }

    public class InjuredMember
    {
        public int SlotIndex;
        public int CharaNo;
        public string CharaName;
        public int CurHp;
        public int MaxHp;
        public GSD2::C_VARIA_DAT Varia;
        public GSD2::BattlePlayerCharacter Bpc;
    }

    public static void Initialize(Harmony harmony)
    {
        try
        {
            if (Plugin.Config.DetailedLogs.Value)
                Plugin.Log.LogInfo("[SmartHealingPatch] Initializing Smart Auto-Healing for Suikoden 1 & 2...");
            harmony.PatchAll(typeof(SmartHealingPatch));
            harmony.PatchAll(typeof(S1SmartHealingHooks));
            SceneManager.sceneLoaded += (UnityEngine.Events.UnityAction<Scene, LoadSceneMode>)OnSceneLoaded;
            IsLoaded = true;
            if (Plugin.Config.DetailedLogs.Value)
                Plugin.Log.LogInfo("[SmartHealingPatch] Initialized Smart Auto-Healing successfully.");
        }
        catch (Exception ex)
        {
            Plugin.Log.LogError($"[SmartHealingPatch] Failed to initialize: {ex}");
        }
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        _hasHealedThisBattle = false;
        _s1HasHealedThisBattle = false;
    }

    public static void ResetBattleState()
    {
        _hasHealedThisBattle = false;
        _s1HasHealedThisBattle = false;
    }

    /// <summary>
    /// Reset healing lock when a new battle initializes player party.
    /// </summary>
    [HarmonyPatch(typeof(GSD2::BattleManager), "PlayerInit")]
    [HarmonyPostfix]
    public static void BattleManager_PlayerInit_Postfix()
    {
        _hasHealedThisBattle = false;
    }

    /// <summary>
    /// Trigger smart healing right after vanilla SetDeadCharaHpOne revives KO'd allies to 1 HP.
    /// This avoids wasting Sacrificial Jizos on post-battle KOs and lets normal healing items top them off.
    /// </summary>
    [HarmonyPatch(typeof(GSD2::BattleManager), "SetDeadCharaHpOne")]
    [HarmonyPostfix]
    public static void BattleManager_SetDeadCharaHpOne_Postfix(GSD2::BattleManager __instance)
    {
        TryPerformSmartHeal(__instance, "Battle End (SetDeadCharaHpOne)");
    }

    /// <summary>
    /// Trigger smart healing at battle exit cleanup (fallback for escapes / early exits).
    /// </summary>
    [HarmonyPatch(typeof(GSD2::BattleManager), "battle_exit99")]
    [HarmonyPostfix]
    public static void BattleManager_battle_exit99_Postfix(GSD2::BattleManager __instance)
    {
        TryPerformSmartHeal(__instance, "Battle Exit (battle_exit99)");
    }

    /// <summary>
    /// Safety net: Trigger smart healing when accessing the field menu.
    /// Ensures any consumed items and restored health are instantly applied when checking the party list.
    /// </summary>
    [HarmonyPatch(typeof(UIMainMenu), nameof(UIMainMenu.Open))]
    [HarmonyPrefix]
    public static void UIMainMenu_Open_Prefix()
    {
        TryPerformSmartHeal(null, "Menu Access (UIMainMenu.Open)");
    }

    public static void TryPerformSmartHeal(GSD2::BattleManager battleManager, string sourceTrigger)
    {
        try
        {
            if (Plugin.Config == null || !Plugin.Config.EnableSmartHealing.Value)
                return;

            if (battleManager == null)
            {
                var party = GSD2::G2_SYS.G2_party_dat();
                if (party == null || party.party_cha_no == null)
                    return;
            }

            if (battleManager != null)
            {
                if (_hasHealedThisBattle)
                    return;
                _hasHealedThisBattle = true;
            }

            // Evaluates party recovery silently unless healing occurs
            PerformSmartHealGSD2(battleManager, sourceTrigger);
        }
        catch (Exception ex)
        {
            Plugin.Log.LogError($"[SmartHealing] Error during smart heal ({sourceTrigger}): {ex}");
        }
    }

    private static GSD2::BattlePlayerCharacter FindBattlePlayerCharacter(GSD2::BattleManager battleManager, int charaNo)
    {
        if (battleManager != null)
        {
            var party = battleManager.PlayerParty;
            if (party == null && battleManager.parties != null && battleManager.parties.Length > 0)
                party = battleManager.parties[0];

            if (party != null)
            {
                for (int p = 0; p < party.Count; p++)
                {
                    var pm = party[p];
                    if (pm != null && (pm.chara_no == charaNo || pm.chara_id == charaNo))
                    {
                        return pm.TryCast<GSD2::BattlePlayerCharacter>();
                    }
                }
            }
        }
        return null;
    }

    /// <summary>
    /// Applies the Toasty ("Hoka-Hoka") status effect to a party member slot after consuming spicy food (Fried Tacos).
    /// Uses native G2_SYS.G2_hoka(1, slotIndex) which sets partyData.status[slotIndex] |= 0x08 and hoka_cnt = 600.
    /// </summary>
    private static void ApplyToastyStatusGSD2(GSD2::PARTY_DATA partyData, int slotIndex, GSD2::BattlePlayerCharacter bpc)
    {
        try
        {
            GSD2::G2_SYS.G2_hoka(1, slotIndex);
        }
        catch { }

        if (partyData != null)
        {
            if (partyData.status != null && slotIndex >= 0 && slotIndex < partyData.status.Length)
            {
                partyData.status[slotIndex] |= ToastyStatusBit;
            }
            if (partyData.hoka_time != null && slotIndex >= 0 && slotIndex < partyData.hoka_time.Length)
            {
                if (partyData.hoka_time[slotIndex] < 600)
                    partyData.hoka_time[slotIndex] = 600;
            }
        }

        if (bpc != null)
        {
            bpc.status |= ToastyStatusBit;
        }
    }

    private static void PerformSmartHealGSD2(GSD2::BattleManager battleManager, string sourceTrigger)
    {
        var partyData = GSD2::G2_SYS.G2_party_dat();
        if (partyData == null) return;

        var partyChaNo = partyData.party_cha_no;
        if (partyChaNo == null) return;

        int totalPoisonCuredCount = 0;
        int totalHealedCount = 0;
        int totalItemsUsed = 0;
        bool bagModified = false;

        // Note: In Suikoden 2, vanilla BattleManager.SetDeadCharaHpOne automatically revives KO'd allies
        // to 1 HP after battle, so SmartHealing intentionally does NOT consume Sacrificial Jizos here.
        // Phase 1: Cure Poison on living party members using Antitoxin
        for (int i = 0; i < partyChaNo.Length; i++)
        {
            int charaNo = partyChaNo[i];
            if (charaNo <= 0) continue;

            var varia = GSD2::G2_SYS.G2_varia_dat(charaNo);
            if (varia == null) continue;

            var bpc = FindBattlePlayerCharacter(battleManager, charaNo);
            ushort pamemHp = 0;
            try { GSD2::G2_SYS.G2_pamem_hp(0, 0, i, ref pamemHp); } catch { }

            int curHp = Math.Max((int)varia.now_hp, (int)pamemHp);
            if (bpc != null && curHp <= 0) curHp = Math.Max(0, (int)bpc.hp);

            // Skip dead characters
            if (curHp <= 0)
                continue;

            string charaName = null;
            try { charaName = GSD2::G2_SYS.G2_name_get(charaNo); } catch { }
            if (string.IsNullOrEmpty(charaName)) charaName = $"Chara #{charaNo}";

            if (TryCurePoisonGSD2(partyData, i, charaNo, charaName, bpc, ref totalItemsUsed, out bool poisonBagModified))
            {
                if (poisonBagModified) bagModified = true;
                totalPoisonCuredCount++;
            }
        }

        // Phase 2: Gather living injured party members (including those revived to 1 HP by SetDeadCharaHpOne)
        var injuredMembers = new List<InjuredMember>();
        const int minDeficit = 10;

        for (int i = 0; i < partyChaNo.Length; i++)
        {
            int charaNo = partyChaNo[i];
            if (charaNo <= 0) continue;

            var varia = GSD2::G2_SYS.G2_varia_dat(charaNo);
            if (varia == null) continue;

            var bpc = FindBattlePlayerCharacter(battleManager, charaNo);
            ushort pamemHp = 0;
            try { GSD2::G2_SYS.G2_pamem_hp(0, 0, i, ref pamemHp); } catch { }

            int curHp = Math.Max((int)varia.now_hp, (int)pamemHp);
            if (bpc != null && curHp <= 0) curHp = Math.Max(0, (int)bpc.hp);

            int maxHp = Math.Max((int)varia.max_hp, bpc != null ? (int)bpc.max_hp : 0);

            // Skip dead characters
            if (curHp <= 0)
                continue;

            int missing = maxHp - curHp;
            if (missing >= minDeficit)
            {
                string charaName = null;
                try { charaName = GSD2::G2_SYS.G2_name_get(charaNo); } catch { }
                if (string.IsNullOrEmpty(charaName)) charaName = $"Chara #{charaNo}";

                injuredMembers.Add(new InjuredMember
                {
                    SlotIndex = i,
                    CharaNo = charaNo,
                    CharaName = charaName,
                    CurHp = curHp,
                    MaxHp = maxHp,
                    Varia = varia,
                    Bpc = bpc
                });
            }
        }

        // Phase 4: Heal injured party members with Medicine / Fried Tacos / Mega Medicine / Kindness Drops / Kindness Rain / Healing Wind
        if (injuredMembers.Count > 0)
        {
            var availableItems = GatherHealingItemsGSD2(partyData);
            if (availableItems.Count > 0)
            {
                // Step 4A: Evaluate Party-Wide Healing if multiple members are wounded
                while (injuredMembers.Count >= 2)
                {
                    int totalDeficit = 0;
                    for (int m = 0; m < injuredMembers.Count; m++)
                        totalDeficit += (injuredMembers[m].MaxHp - injuredMembers[m].CurHp);

                    if (totalDeficit < 300)
                        break;

                    var partyItem = SelectBestPartyItemGSD2(availableItems, totalDeficit, injuredMembers.Count);
                    if (partyItem == null)
                        break;

                    string pSource = partyItem.IsBag ? "Party Bag" : $"{partyItem.OwnerName}'s Inventory";
                    Plugin.Log.LogInfo($"[SmartHealing] Using party-wide {partyItem.ItemName} from {pSource} for {injuredMembers.Count} injured member(s) (Total deficit: {totalDeficit} HP)...");

                    foreach (var member in injuredMembers)
                    {
                        int deficit = member.MaxHp - member.CurHp;
                        if (deficit <= 0) continue;

                        int heal = Math.Min(partyItem.HealAmount, deficit);
                        member.CurHp += heal;
                        member.Varia.now_hp = (ushort)member.CurHp;
                        try
                        {
                            ushort dummyHp = 0;
                            GSD2::G2_SYS.G2_pamem_hp(2, member.CurHp, member.SlotIndex, ref dummyHp);
                        }
                        catch { }

                        if (member.Bpc != null)
                        {
                            member.Bpc.hp = (short)member.CurHp;
                            member.Bpc.disp_hp = (short)member.CurHp;
                            if (member.Bpc.c_varia_dat != null)
                                member.Bpc.c_varia_dat.now_hp = (ushort)member.CurHp;
                        }

                        Plugin.Log.LogInfo($"[SmartHealing] -> {member.CharaName} healed +{heal} HP ({member.CurHp}/{member.MaxHp}).");
                    }

                    bool slotEmptied = ConsumeItemCharge(partyItem.ItemRef);
                    partyItem.Count = GetItemCount(partyItem.ItemRef);
                    totalItemsUsed++;
                    totalHealedCount++;

                    if (partyItem.IsBag && slotEmptied)
                        bagModified = true;

                    if (slotEmptied)
                    {
                        availableItems.Remove(partyItem);
                    }

                    // Remove any members who reached full HP or have deficit < minDeficit
                    injuredMembers.RemoveAll(m => (m.MaxHp - m.CurHp) < minDeficit);
                }

                // Step 4B: Single-Target Smart Healing for remaining injured members
                if (injuredMembers.Count > 0)
                {
                    // Sort by HP percentage ascending: lowest HP% gets healed first!
                    injuredMembers.Sort((a, b) => ((float)a.CurHp / a.MaxHp).CompareTo((float)b.CurHp / b.MaxHp));

                    foreach (var member in injuredMembers)
                    {
                        bool memberHealed = false;

                        while (member.CurHp < member.MaxHp)
                        {
                            int deficit = member.MaxHp - member.CurHp;
                            if (deficit < minDeficit)
                                break;

                            var chosen = SelectBestSingleItemGSD2(availableItems, deficit, minDeficit);
                            if (chosen == null)
                                break;

                            int heal = Math.Min(chosen.HealAmount, deficit);
                            member.CurHp += heal;
                            member.Varia.now_hp = (ushort)member.CurHp;
                            try
                            {
                                ushort dummyHp = 0;
                                GSD2::G2_SYS.G2_pamem_hp(2, member.CurHp, member.SlotIndex, ref dummyHp);
                            }
                            catch { }

                            if (member.Bpc != null)
                            {
                                member.Bpc.hp = (short)member.CurHp;
                                member.Bpc.disp_hp = (short)member.CurHp;
                                if (member.Bpc.c_varia_dat != null)
                                    member.Bpc.c_varia_dat.now_hp = (ushort)member.CurHp;
                            }

                            bool appliedToasty = false;
                            if (chosen.Kind == KindDish && chosen.ItemNo == FriedTacosItemNo)
                            {
                                ApplyToastyStatusGSD2(partyData, member.SlotIndex, member.Bpc);
                                appliedToasty = true;
                            }

                            bool slotEmptied = ConsumeItemCharge(chosen.ItemRef);
                            chosen.Count = GetItemCount(chosen.ItemRef);
                            totalItemsUsed++;
                            memberHealed = true;

                            if (chosen.IsBag && slotEmptied)
                                bagModified = true;

                            string source = chosen.IsBag ? "Party Bag" : $"{chosen.OwnerName}'s Inventory";
                            string statusSuffix = appliedToasty ? " [+Toasty status]" : "";
                            Plugin.Log.LogInfo($"[SmartHealing] {member.CharaName} healed +{heal} HP ({member.CurHp}/{member.MaxHp}) using {chosen.ItemName} from {source} ({chosen.Count} use(s) left){statusSuffix}.");

                            if (slotEmptied)
                            {
                                availableItems.Remove(chosen);
                            }
                        }

                        if (memberHealed)
                            totalHealedCount++;
                    }
                }
            }
            else
            {
                Plugin.Log.LogInfo($"[SmartHealing] {injuredMembers.Count} member(s) damaged, but no healing items available in inventory.");
            }
        }
        else if (totalPoisonCuredCount == 0)
        {
            // No-op when all living members are full HP
        }

        // Compact bag if any bag slots became empty
        if (bagModified && partyData.party_item != null)
        {
            CompactPartyBag(partyData.party_item);
        }

        if (totalPoisonCuredCount > 0 || totalHealedCount > 0)
        {
            Plugin.Log.LogInfo($"[SmartHealing] Smart Auto-Heal complete ({sourceTrigger}): {totalPoisonCuredCount} cured of poison, {totalHealedCount} member(s) healed, {totalItemsUsed} total item(s) consumed.");
        }
    }

    public static (int healAmount, bool isPartyWide, string name) GetItemInfo(byte kind, byte itemNo)
    {
        if (itemNo == 0) return (0, false, null);

        // Support Fried Tacos (Dish Kind 6, ItemNo 54: 250 HP + Toasty status)
        if (kind == KindDish)
        {
            if (itemNo != FriedTacosItemNo)
                return (0, false, null);

            int tacoHeal = 250;
            string tacoName = null;
            try
            {
                var ovit = GSD2::OldSrcBase.game_work?.ovit_data;
                if (ovit != null)
                {
                    if (ovit.dish_data != null && itemNo < ovit.dish_data.Length)
                    {
                        var dish = ovit.dish_data[itemNo];
                        if (dish != null && dish.eff_val > 0)
                            tacoHeal = dish.eff_val;
                    }
                    try { tacoName = GSD2::G2_SYS.G2_item_name(ovit, KindDish, itemNo); } catch { }
                }
            }
            catch { }

            if (string.IsNullOrEmpty(tacoName))
                tacoName = "Fried Tacos";

            return (tacoHeal, false, tacoName);
        }

        if (kind != KindDogu) return (0, false, null);

        // Dynamic query via game's ovit_data if available
        try
        {
            var ovit = GSD2::OldSrcBase.game_work?.ovit_data;
            if (ovit != null && ovit.dogu_data != null && itemNo < ovit.dogu_data.Length)
            {
                var dogu = ovit.dogu_data[itemNo];
                if (dogu != null && dogu.eff_val > 0)
                {
                    // CRITICAL: In Suikoden 2, dogu.info[0] specifies target type:
                    // (info[0] & 0x30) == 0x10 specifies ally target
                    // (info[0] & 0xC0) == 0x40 specifies all allies (party-wide)
                    // and dogu.info[1] & 0x20 specifies HP recovery items!
                    // (Bit 0x04 specifies permanent stat-booster stones such as Stone of Power, Stone of Magic, etc.)
                    // NEVER consume stat booster stones, attack scrolls, or non-HP items!
                    bool isAllyTarget = dogu.info != null && dogu.info.Length > 0 && (dogu.info[0] & 0x30) == 0x10;
                    bool isHpHeal = dogu.info != null && dogu.info.Length > 1 && (dogu.info[1] & 0x20) != 0;
                    bool isStatStone = dogu.info != null && dogu.info.Length > 1 && (dogu.info[1] & 0x04) != 0;

                    if (isAllyTarget && isHpHeal && !isStatStone)
                    {
                        bool isPartyWide = (dogu.info[0] & 0xC0) == 0x40;
                        string name = null;
                        try { name = GSD2::G2_SYS.G2_item_name(ovit, 0, itemNo); } catch { }
                        if (string.IsNullOrEmpty(name))
                        {
                            name = itemNo switch
                            {
                                1 => "Medicine",
                                2 => "Mega Medicine",
                                4 => "Dragon Mist",
                                9 => "Kindness Drops",
                                11 => "Kindness Rain",
                                13 => "Healing Wind",
                                _ => $"Item #{itemNo}"
                            };
                        }
                        int healAmount = dogu.eff_val >= 999 ? 999 : dogu.eff_val;
                        if (itemNo == 9) healAmount = 999;
                        if (itemNo == 11) { healAmount = 300; isPartyWide = true; }
                        if (itemNo == 13) { healAmount = 999; isPartyWide = true; }
                        return (healAmount, isPartyWide, name);
                    }
                }
            }
        }
        catch { }

        // Fallback to static lookup for standard known items if ovit_data is unavailable
        if (itemNo == 1) return (100, false, "Medicine");
        if (itemNo == 2) return (500, false, "Mega Medicine");
        if (itemNo == 4) return (100, false, "Dragon Mist");
        if (itemNo == 9) return (999, false, "Kindness Drops");
        if (itemNo == 11) return (300, true, "Kindness Rain");
        if (itemNo == 13) return (999, true, "Healing Wind");

        return (0, false, null);
    }

    private static List<ItemSourceRef> GatherHealingItemsGSD2(GSD2::PARTY_DATA partyData)
    {
        var list = new List<ItemSourceRef>();

        // 1. Party Bag (Shared Stash) - searched first
        if (partyData.party_item != null)
        {
            for (int i = 0; i < partyData.party_item.Length; i++)
            {
                var it = partyData.party_item[i];
                if (it == null || it.item_no == 0)
                    continue;

                byte kind = GetItemKind(it);
                byte count = GetItemCount(it);
                if (count == 0 || (kind != KindDogu && kind != KindDish))
                    continue;

                var (healAmount, isPartyWide, name) = GetItemInfo(kind, it.item_no);
                if (healAmount > 0)
                {
                    list.Add(new ItemSourceRef
                    {
                        IsBag = true,
                        CharaNo = 0,
                        OwnerName = "Party Bag",
                        SlotIndex = i,
                        ItemRef = it,
                        ItemNo = it.item_no,
                        Kind = kind,
                        Count = count,
                        HealAmount = healAmount,
                        IsPartyWide = isPartyWide,
                        ItemName = name
                    });
                }
            }
        }

        // 2. Active Party Members' Personal Item Slots - fallback after Party Bag
        var partyChaNo = partyData.party_cha_no;
        if (partyChaNo != null)
        {
            for (int p = 0; p < partyChaNo.Length; p++)
            {
                int pCharaNo = partyChaNo[p];
                if (pCharaNo <= 0) continue;

                var varia = GSD2::G2_SYS.G2_varia_dat(pCharaNo);
                if (varia != null && varia.item_eqp != null)
                {
                    string pName = null;
                    try { pName = GSD2::G2_SYS.G2_name_get(pCharaNo); } catch { }
                    if (string.IsNullOrEmpty(pName)) pName = $"Chara #{pCharaNo}";

                    for (int s = 0; s < varia.item_eqp.Length; s++)
                    {
                        var it = varia.item_eqp[s];
                        if (it == null || it.item_no == 0)
                            continue;

                        byte kind = GetItemKind(it);
                        byte count = GetItemCount(it);
                        if (count == 0 || (kind != KindDogu && kind != KindDish))
                            continue;

                        var (healAmount, isPartyWide, name) = GetItemInfo(kind, it.item_no);
                        if (healAmount > 0)
                        {
                            list.Add(new ItemSourceRef
                            {
                                IsBag = false,
                                CharaNo = pCharaNo,
                                OwnerName = pName,
                                SlotIndex = s,
                                ItemRef = it,
                                ItemNo = it.item_no,
                                Kind = kind,
                                Count = count,
                                HealAmount = healAmount,
                                IsPartyWide = isPartyWide,
                                ItemName = name
                            });
                        }
                    }
                }
            }
        }

        return list;
    }

    private static ItemSourceRef SelectBestPartyItemGSD2(List<ItemSourceRef> items, int totalDeficit, int injuredCount)
    {
        if (items == null || items.Count == 0 || injuredCount < 2 || totalDeficit < 300) return null;

        // Party-wide items: Kindness Rain (300 HP all), Healing Wind (999 HP all)
        // Partition into Party Bag first (pass 0), then Character Equips (pass 1)
        for (int pass = 0; pass < 2; pass++)
        {
            bool checkBag = pass == 0;

            // If total deficit is massive (>= 600) or high injured count, prefer Healing Wind
            if (totalDeficit >= 600)
            {
                for (int i = 0; i < items.Count; i++)
                {
                    var it = items[i];
                    if (it.IsBag == checkBag && it.IsPartyWide && it.HealAmount >= 900)
                        return it;
                }
            }

            // Otherwise prefer Kindness Rain (300 HP all)
            for (int i = 0; i < items.Count; i++)
            {
                var it = items[i];
                if (it.IsBag == checkBag && it.IsPartyWide && it.HealAmount >= 300 && it.HealAmount < 900)
                    return it;
            }

            // Fallback to Healing Wind if totalDeficit >= 450
            if (totalDeficit >= 450)
            {
                for (int i = 0; i < items.Count; i++)
                {
                    var it = items[i];
                    if (it.IsBag == checkBag && it.IsPartyWide && it.HealAmount >= 900)
                        return it;
                }
            }
        }

        return null;
    }

    private static ItemSourceRef SelectBestSingleItemGSD2(List<ItemSourceRef> items, int deficit, int minDeficit)
    {
        if (items == null || items.Count == 0 || deficit < minDeficit) return null;

        // Partition into Party Bag first (pass 0), then Character Equips (pass 1)
        for (int pass = 0; pass < 2; pass++)
        {
            bool checkBag = pass == 0;

            // 1. If deficit >= 400:
            // Prefer Kindness Drops (999 HP), then Mega Medicine (500 HP), then Fried Tacos (250 HP), then Medicine (100 HP)
            if (deficit >= 400)
            {
                for (int i = 0; i < items.Count; i++)
                {
                    var it = items[i];
                    if (it.IsBag == checkBag && !it.IsPartyWide && it.HealAmount >= 900)
                        return it;
                }
                for (int i = 0; i < items.Count; i++)
                {
                    var it = items[i];
                    if (it.IsBag == checkBag && !it.IsPartyWide && it.HealAmount > 300 && it.HealAmount < 900)
                        return it;
                }
                for (int i = 0; i < items.Count; i++)
                {
                    var it = items[i];
                    if (it.IsBag == checkBag && !it.IsPartyWide && it.HealAmount > 150 && it.HealAmount <= 300)
                        return it;
                }
                for (int i = 0; i < items.Count; i++)
                {
                    var it = items[i];
                    if (it.IsBag == checkBag && !it.IsPartyWide && it.HealAmount <= 150)
                        return it;
                }
            }
            // 2. If 300 <= deficit < 400:
            // Prefer Mega Medicine (500 HP), then Fried Tacos (250 HP), then Medicine (100 HP), then Kindness Drops (999 HP)
            else if (deficit >= 300)
            {
                for (int i = 0; i < items.Count; i++)
                {
                    var it = items[i];
                    if (it.IsBag == checkBag && !it.IsPartyWide && it.HealAmount > 300 && it.HealAmount < 900)
                        return it;
                }
                for (int i = 0; i < items.Count; i++)
                {
                    var it = items[i];
                    if (it.IsBag == checkBag && !it.IsPartyWide && it.HealAmount > 150 && it.HealAmount <= 300)
                        return it;
                }
                for (int i = 0; i < items.Count; i++)
                {
                    var it = items[i];
                    if (it.IsBag == checkBag && !it.IsPartyWide && it.HealAmount <= 150)
                        return it;
                }
                for (int i = 0; i < items.Count; i++)
                {
                    var it = items[i];
                    if (it.IsBag == checkBag && !it.IsPartyWide && it.HealAmount >= 900)
                        return it;
                }
            }
            // 3. If 180 <= deficit < 300:
            // Prefer Fried Tacos (250 HP), then Mega Medicine (500 HP), then Medicine (100 HP), then Kindness Drops (999 HP)
            else if (deficit >= 180)
            {
                for (int i = 0; i < items.Count; i++)
                {
                    var it = items[i];
                    if (it.IsBag == checkBag && !it.IsPartyWide && it.HealAmount > 150 && it.HealAmount <= 300)
                        return it;
                }
                for (int i = 0; i < items.Count; i++)
                {
                    var it = items[i];
                    if (it.IsBag == checkBag && !it.IsPartyWide && it.HealAmount > 300 && it.HealAmount < 900)
                        return it;
                }
                for (int i = 0; i < items.Count; i++)
                {
                    var it = items[i];
                    if (it.IsBag == checkBag && !it.IsPartyWide && it.HealAmount <= 150)
                        return it;
                }
                for (int i = 0; i < items.Count; i++)
                {
                    var it = items[i];
                    if (it.IsBag == checkBag && !it.IsPartyWide && it.HealAmount >= 900)
                        return it;
                }
            }
            // 4. If deficit < 180:
            // Prefer Medicine (100 HP) first to avoid waste.
            // If Medicine is depleted / unavailable, fall back to Fried Tacos (250 HP), then Mega Medicine (500 HP), then Kindness Drops!
            else
            {
                for (int i = 0; i < items.Count; i++)
                {
                    var it = items[i];
                    if (it.IsBag == checkBag && !it.IsPartyWide && it.HealAmount <= 150)
                        return it;
                }
                for (int i = 0; i < items.Count; i++)
                {
                    var it = items[i];
                    if (it.IsBag == checkBag && !it.IsPartyWide && it.HealAmount > 150 && it.HealAmount <= 300)
                        return it;
                }
                for (int i = 0; i < items.Count; i++)
                {
                    var it = items[i];
                    if (it.IsBag == checkBag && !it.IsPartyWide && it.HealAmount > 300 && it.HealAmount < 900)
                        return it;
                }
                for (int i = 0; i < items.Count; i++)
                {
                    var it = items[i];
                    if (it.IsBag == checkBag && !it.IsPartyWide && it.HealAmount >= 900)
                        return it;
                }
            }

            // 5. If no single-target items exist in this source, allow party-wide items as emergency fallback
            if (deficit >= 150)
            {
                for (int i = 0; i < items.Count; i++)
                {
                    var it = items[i];
                    if (it.IsBag == checkBag && it.IsPartyWide)
                        return it;
                }
            }
        }

        return null;
    }

    private static bool IsAntitoxinItem(GSD2::PARTY_ITEM item)
    {
        if (item == null || item.item_no == 0) return false;
        byte kind = GetItemKind(item);
        if (kind != 0) return false;
        if (item.item_no == 3 || item.item_no == 5) return true;
        try
        {
            var ovit = GSD2::OldSrcBase.game_work?.ovit_data;
            if (ovit != null && ovit.dogu_data != null && item.item_no < ovit.dogu_data.Length)
            {
                var dogu = ovit.dogu_data[item.item_no];
                if (dogu != null && dogu.status != null && dogu.status.Length > 0)
                {
                    return (dogu.status[0] & 4) != 0;
                }
            }
        }
        catch { }
        return false;
    }

    private static bool TryCurePoisonGSD2(
        GSD2::PARTY_DATA partyData,
        int slotIndex,
        int charaNo,
        string charaName,
        GSD2::BattlePlayerCharacter bpc,
        ref int totalItemsUsed,
        out bool bagModified)
    {
        bagModified = false;
        try
        {
            uint poisonStatus = 0x10;
            try { poisonStatus = GSD2::b_game_h.STATUS_POISON; } catch { }

            int poisonVal = 0;
            try { poisonVal = GSD2::G2_SYS.G2_poison(0, 0, slotIndex); } catch { }

            bool isPoisoned = poisonVal != 0;
            if (!isPoisoned && bpc != null)
            {
                try
                {
                    isPoisoned = bpc.PlayerStatusCheck((ushort)poisonStatus) || bpc.PlayerStatusCheck(2);
                }
                catch { }
            }

            if (!isPoisoned) return false;

            GSD2::PARTY_ITEM antitoxin = null;
            bool isBag = true;
            string source = "Party Bag";

            // 1. Search in Party Bag first
            if (partyData.party_item != null)
            {
                for (int i = 0; i < partyData.party_item.Length; i++)
                {
                    var it = partyData.party_item[i];
                    if (it != null && IsAntitoxinItem(it) && GetItemCount(it) > 0)
                    {
                        antitoxin = it;
                        isBag = true;
                        source = "Party Bag";
                        break;
                    }
                }
            }

            // 2. Search in active party characters' personal inventories
            if (antitoxin == null)
            {
                var partyChaNo = partyData.party_cha_no;
                if (partyChaNo != null)
                {
                    for (int p = 0; p < partyChaNo.Length; p++)
                    {
                        int pCharaNo = partyChaNo[p];
                        if (pCharaNo <= 0) continue;

                        var pVaria = GSD2::G2_SYS.G2_varia_dat(pCharaNo);
                        if (pVaria != null && pVaria.item_eqp != null)
                        {
                            for (int s = 0; s < pVaria.item_eqp.Length; s++)
                            {
                                var it = pVaria.item_eqp[s];
                                if (it != null && IsAntitoxinItem(it) && GetItemCount(it) > 0)
                                {
                                    antitoxin = it;
                                    isBag = false;
                                    string pName = null;
                                    try { pName = GSD2::G2_SYS.G2_name_get(pCharaNo); } catch { }
                                    source = string.IsNullOrEmpty(pName) ? $"Chara #{pCharaNo}'s Inventory" : $"{pName}'s Inventory";
                                    break;
                                }
                            }
                        }
                        if (antitoxin != null) break;
                    }
                }
            }

            if (antitoxin != null)
            {
                bool emptied = ConsumeItemCharge(antitoxin);
                totalItemsUsed++;
                if (emptied && isBag) bagModified = true;

                // G2_SYS.G2_poison mode 2 clears poison
                try { GSD2::G2_SYS.G2_poison(2, 0, slotIndex); } catch { }
                if (partyData != null && partyData.status != null && slotIndex < partyData.status.Length)
                {
                    partyData.status[slotIndex] = (byte)(partyData.status[slotIndex] & ~1);
                }
                if (bpc != null)
                {
                    try
                    {
                        bpc.PlayerStatusClear((ushort)poisonStatus);
                        bpc.PlayerStatusClear(2);
                    }
                    catch { }
                }

                Plugin.Log.LogInfo($"[SmartHealing] Cured Poison on {charaName} using Antitoxin from {source} ({GetItemCount(antitoxin)} use(s) remaining).");
                return true;
            }
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning($"[SmartHealing] Error checking/curing poison for {charaName}: {ex.Message}");
        }

        return false;
    }

    private static void CompactPartyBag(Il2CppReferenceArray<GSD2::PARTY_ITEM> bag)
    {
        if (bag == null) return;
        int writeIdx = 0;
        for (int readIdx = 0; readIdx < bag.Length; readIdx++)
        {
            var item = bag[readIdx];
            if (item != null && item.item_no != 0)
            {
                if (writeIdx != readIdx)
                {
                    var target = bag[writeIdx];
                    if (target == null)
                    {
                        target = new GSD2::PARTY_ITEM();
                        bag[writeIdx] = target;
                    }
                    target.item_no = item.item_no;
                    target.use_cnt = item.use_cnt;

                    item.item_no = 0;
                    item.use_cnt = 0;
                }
                writeIdx++;
            }
        }

        // Clear trailing slots
        for (int i = writeIdx; i < bag.Length; i++)
        {
            if (bag[i] != null)
            {
                bag[i].item_no = 0;
                bag[i].use_cnt = 0;
            }
        }
    }

    // =========================================================================
    // Suikoden 1 (GSD1) — Personal-Inventory Smart After-Battle Healing
    // =========================================================================

    private sealed class S1MemberInfo
    {
        public int Slot;
        public int CharaId;
        public string Name;
        public GSD1::PLAYER_BASE PlayerBase;
        public GSD1::PM_DATA PmData;
    }

    private sealed class S1ItemRef
    {
        public S1MemberInfo Owner;
        public int SlotIndex;
        public GSD1::PLAYER_ITEM Item;
        public ushort ItemId;
        public int HealAmount;
        public string ItemName;
    }

    private static class S1SmartHealingHooks
    {
        [HarmonyPatch(typeof(GSD1::BattleBase), nameof(GSD1::BattleBase.BattleUpdateInit))]
        [HarmonyPostfix]
        public static void BattleUpdateInit_Postfix()
        {
            _s1HasHealedThisBattle = false;
        }

        [HarmonyPatch(typeof(GSD1::BattleBase), nameof(GSD1::BattleBase.battle_end))]
        [HarmonyPostfix]
        public static void BattleEnd_Postfix()
        {
            TryPerformSmartHealS1("Battle End (battle_end)");
        }
    }

    private static bool ConsumeS1ItemCharge(GSD1::PLAYER_BASE ownerBase, int slotIndex, GSD1::PLAYER_ITEM item)
    {
        if (ownerBase == null || item == null)
            return true;

        // Per native GSD1 BattleBase.player_item_sub (0x1810dbd90):
        // decrement item.data; if previous value was 1, call G_item_c.del_item_base to remove & compact.
        if (item.data > 0)
        {
            byte prev = item.data;
            item.data = (byte)(prev - 1);
            if (prev == 1)
            {
                GSD1::G_item_c.del_item_base(ownerBase, slotIndex);
                return true;
            }
            return false;
        }

        // Single-use item stored with data == 0
        GSD1::G_item_c.del_item_base(ownerBase, slotIndex);
        return true;
    }

    private static bool TryFindS1Item(List<S1MemberInfo> party, int preferredOwnerSlot, ushort targetItemId, out S1ItemRef found)
    {
        found = null;

        // Pass 0: check the injured/poisoned character's own inventory first
        // Pass 1: check remaining party members' inventories
        for (int pass = 0; pass < 2; pass++)
        {
            foreach (var member in party)
            {
                bool isOwner = member.Slot == preferredOwnerSlot;
                if ((pass == 0) != isOwner)
                    continue;

                var pb = member.PlayerBase;
                if (pb?.item == null)
                    continue;

                int count = Math.Min((int)pb.item_kazu, pb.item.Length);
                for (int s = 0; s < count; s++)
                {
                    var it = pb.item[s];
                    if (it == null || it.item_id != targetItemId)
                        continue;

                    found = new S1ItemRef
                    {
                        Owner = member,
                        SlotIndex = s,
                        Item = it,
                        ItemId = it.item_id,
                        HealAmount = targetItemId == (ushort)GSD1::G1_item_h.TOKKOUYAKU ? 500
                                   : targetItemId == (ushort)GSD1::G1_item_h.OKUSURI_1 ? 100 : 0,
                        ItemName = targetItemId == (ushort)GSD1::G1_item_h.TOKKOUYAKU ? "Mega Medicine"
                                 : targetItemId == (ushort)GSD1::G1_item_h.OKUSURI_1 ? "Medicine"
                                 : targetItemId == (ushort)GSD1::G1_item_h.DOKUKESHI_1 ? "Antitoxin"
                                 : $"Item #{targetItemId}"
                    };
                    return true;
                }
            }
        }

        return false;
    }

    private static bool TryFindBestS1HealingItem(List<S1MemberInfo> party, int targetSlot, int deficit, out S1ItemRef found)
    {
        ushort medicineId = (ushort)GSD1::G1_item_h.OKUSURI_1;
        ushort megaMedId = (ushort)GSD1::G1_item_h.TOKKOUYAKU;

        // For large wounds (>= 400 HP), prefer Mega Medicine (+500), then Medicine (+100).
        // For smaller wounds, prefer Medicine (+100), falling back to Mega Medicine (+500) only if no Medicine remains.
        if (deficit >= 400)
        {
            if (TryFindS1Item(party, targetSlot, megaMedId, out found))
                return true;
            if (TryFindS1Item(party, targetSlot, medicineId, out found))
                return true;
        }
        else
        {
            if (TryFindS1Item(party, targetSlot, medicineId, out found))
                return true;
            if (TryFindS1Item(party, targetSlot, megaMedId, out found))
                return true;
        }

        found = null;
        return false;
    }

    private static void TryPerformSmartHealS1(string sourceTrigger)
    {
        try
        {
            if (Plugin.Config == null || !Plugin.Config.EnableSmartHealing.Value)
                return;

            if (_s1HasHealedThisBattle)
                return;
            _s1HasHealedThisBattle = true;

            var bw = GSD1::BattleBase.battle_work;
            if (bw?.p_battle_data == null || bw.pm_data == null)
                return;

            var party = new List<S1MemberInfo>();
            int maxSlot = Math.Min(bw.player_kazu, Math.Min(bw.p_battle_data.Length - 1, bw.pm_data.Length - 1));
            // Per native GSD1 BattleBase.battle_end (0x180ffc070), active party slots are 1..player_kazu.
            for (int i = 1; i <= maxSlot; i++)
            {
                var pData = bw.p_battle_data[i].player_data;
                var pb = pData?.player_base;
                if (pData == null || pb == null)
                    continue;

                string name = $"Chara #{pData.chara_id}";
                try
                {
                    var resolved = GSD1::G1_string_id_h.G1_SID_MSG((int)pData.chara_name);
                    if (!string.IsNullOrEmpty(resolved))
                        name = resolved;
                }
                catch { }

                party.Add(new S1MemberInfo
                {
                    Slot = i,
                    CharaId = pData.chara_id,
                    Name = name,
                    PlayerBase = pb,
                    PmData = bw.pm_data[i]
                });
            }

            if (party.Count == 0)
                return;

            int totalPoisonCured = 0;
            int totalHealed = 0;
            int totalItemsUsed = 0;

            ushort antitoxinId = (ushort)GSD1::G1_item_h.DOKUKESHI_1;

            // Phase 1: Cure Poison on living party members (status bit 0x01 per G_cmd_c.field_dokukeshi_func)
            foreach (var member in party)
            {
                var pb = member.PlayerBase;
                if (pb.hp == 0 || (pb.status & 0x01) == 0)
                    continue;

                if (TryFindS1Item(party, member.Slot, antitoxinId, out var antitoxin))
                {
                    pb.status = (ushort)(pb.status & 0xFFFE);
                    if (member.PmData != null)
                        member.PmData.status = (ushort)(member.PmData.status & 0xFFFE);

                    ConsumeS1ItemCharge(antitoxin.Owner.PlayerBase, antitoxin.SlotIndex, antitoxin.Item);
                    totalPoisonCured++;
                    totalItemsUsed++;

                    Plugin.Log.LogInfo($"[SmartHealing:S1] {member.Name} cured of Poison using {antitoxin.ItemName} from {antitoxin.Owner.Name}'s inventory.");
                }
            }

            // Phase 2: Heal living injured party members (missing >= 10 HP), lowest HP% first
            const int minDeficit = 10;
            var injured = new List<S1MemberInfo>();
            foreach (var member in party)
            {
                var pb = member.PlayerBase;
                if (pb.hp == 0 || pb.max_hp == 0)
                    continue;

                if (pb.max_hp - pb.hp >= minDeficit)
                    injured.Add(member);
            }

            injured.Sort((a, b) =>
                ((float)a.PlayerBase.hp / a.PlayerBase.max_hp)
                    .CompareTo((float)b.PlayerBase.hp / b.PlayerBase.max_hp));

            foreach (var member in injured)
            {
                var pb = member.PlayerBase;
                bool memberHealed = false;

                while (pb.hp < pb.max_hp)
                {
                    int deficit = pb.max_hp - pb.hp;
                    if (deficit < minDeficit)
                        break;

                    if (!TryFindBestS1HealingItem(party, member.Slot, deficit, out var chosen))
                        break;

                    int newHp = Math.Min((int)pb.max_hp, pb.hp + chosen.HealAmount);
                    int healed = newHp - pb.hp;
                    pb.hp = (ushort)newHp;
                    if (member.PmData != null)
                        member.PmData.hp = (ushort)newHp;

                    ConsumeS1ItemCharge(chosen.Owner.PlayerBase, chosen.SlotIndex, chosen.Item);
                    totalItemsUsed++;
                    memberHealed = true;

                    Plugin.Log.LogInfo($"[SmartHealing:S1] {member.Name} healed +{healed} HP ({pb.hp}/{pb.max_hp}) using {chosen.ItemName} from {chosen.Owner.Name}'s inventory.");
                }

                if (memberHealed)
                    totalHealed++;
            }

            if (totalPoisonCured > 0 || totalHealed > 0)
            {
                Plugin.Log.LogInfo($"[SmartHealing:S1] Complete ({sourceTrigger}): {totalPoisonCured} cured of poison, {totalHealed} member(s) healed, {totalItemsUsed} item(s) consumed.");
            }
        }
        catch (Exception ex)
        {
            Plugin.Log.LogError($"[SmartHealing:S1] Error during smart heal ({sourceTrigger}): {ex}");
        }
    }
}

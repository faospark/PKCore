extern alias GSD1;

using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;

namespace PKCore.Patches;

/// <summary>
/// Restores Sega Saturn-exclusive Suikoden I equipment &amp; rune using native byte-patching
/// of GameAssembly.dll static array allocators (verified via Zword):
/// - Silver Armor (Item 181: DEF +70, +20 HP/turn in battle, 170,000 Potch, Toran Castle Armor Shop)
/// - Darkness Rune (Rune 34 / Orb Item 180: 170,000 Potch, Jeane's Rune Store; Lv1 Deadly Fingertips,
///   Lv2 Stealer of Souls [Spell 0x28: 300 dark dmg + HP drain], Lv3 Black Shadow, Lv4 Hell)
/// </summary>
public static class S1SaturnItemsPatch
{
    // Exact slot indices allocated by our 8 native byte patches
    public const int DarknessOrbItemId = 180;
    public const int SilverArmorItemId = 181;
    public const int DarknessRuneId = 34;
    public const int DarknessFuuinIndex = 31;
    public const int StealerOfSoulsSpellId = 40; // 0x28

    // Custom G1_SID_MSG text IDs
    private const int TextIdDarknessOrbName = 90001;
    private const int TextIdSilverArmorName = 90002;
    private const int TextIdDarknessOrbHelp = 90003;
    private const int TextIdSilverArmorHelp = 90004;
    private const int TextIdDarknessRuneName = 90005;
    private const int TextIdDarknessRuneHelp = 90006;
    private const int TextIdStealerOfSoulsName = 90007;
    private const int TextIdStealerOfSoulsHelp = 90008;

    // Authentic Saturn binary values (extracted from disc binary `0`)
    private const int SaturnAuthenticPrice = 170000;
    private const ushort ArmorBodyType = 0x00a0;
    private const byte SilverArmorSoubiType = 0x0c; // Medium/Heavy fighters (Dragon Armor / Master Garb class)
    private const byte SilverArmorDefense = 70;     // 0x46
    private const int SilverArmorTurnRegenHp = 20;
    private const int StealerOfSoulsDamage = 300;

    // Vanilla Soul Eater spell IDs (1-indexed in BattleBase.magic_data_table)
    private const byte SpellDeadlyFingertips = 0x19;
    private const byte SpellBlackShadow = 0x1a;
    private const byte SpellHell = 0x1b;

    private const uint PAGE_EXECUTE_READWRITE = 0x40;

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr GetModuleHandle(string lpModuleName);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool VirtualProtect(IntPtr lpAddress, UIntPtr dwSize, uint flNewProtect, out uint lpflOldProtect);

    private readonly struct BytePatchDef
    {
        public readonly string Label;
        public readonly int Rva;
        public readonly byte[] Expected;
        public readonly int PatchOffset;
        public readonly byte PatchedByte;

        public BytePatchDef(string label, int rva, byte[] expected, int patchOffset, byte patchedByte)
        {
            Label = label;
            Rva = rva;
            Expected = expected;
            PatchOffset = patchOffset;
            PatchedByte = patchedByte;
        }
    }

    // All 8 sites verified in GameAssembly.dll via Zword (observed bytes & RVAs)
    private static readonly BytePatchDef[] NativeTablePatches =
    {
        // 1. G_item_c_data$$.cctor: lea edx, [r12+34h] (180 -> 182)
        new("G_item_c_data.item_data_table (180->182)", 0x1151D24, new byte[] { 0x41, 0x8D, 0x54, 0x24, 0x34 }, 4, 0x36),
        // 2. G_item_c$$.cctor: mov edx, 0AFh (175 -> 182)
        new("G_item_c.item_help_table (175->182)", 0x1222721, new byte[] { 0xBA, 0xAF, 0x00, 0x00, 0x00 }, 1, 0xB6),
        // 3. G_monsyo_c_data$$.cctor: mov edx, 22h (34 -> 35)
        new("G_monsyo_c_data.monsyo_data_table (34->35)", 0x1155ECA, new byte[] { 0xBA, 0x22, 0x00, 0x00, 0x00 }, 1, 0x23),
        // 4. G_monsyo_c_data$$.cctor: mov edx, 22h (34 -> 35)
        new("G_monsyo_c_data.monsyo_help_table (34->35)", 0x1156938, new byte[] { 0xBA, 0x22, 0x00, 0x00, 0x00 }, 1, 0x23),
        // 5. h_monsyo_c$$.cctor: mov edx, 1Fh (31 -> 32)
        new("h_monsyo_c.monsyo_fuuin_table (31->32)", 0x123C5E8, new byte[] { 0xBA, 0x1F, 0x00, 0x00, 0x00 }, 1, 0x20),
        // 6. BattleBase$$.cctor: mov edx, 28h (40 -> 41)
        new("BattleBase.magic_data_table (40->41)", 0x0FF17FE, new byte[] { 0xBA, 0x28, 0x00, 0x00, 0x00 }, 1, 0x29),
        // 7. BattleBase$$.cctor: mov edx, 27h (39 -> 41)
        new("BattleBase.menu_magic_help_table (39->41)", 0x0FF24A2, new byte[] { 0xBA, 0x27, 0x00, 0x00, 0x00 }, 1, 0x29),
        // 8. BattleBase$$.cctor: mov edx, 27h (39 -> 41)
        new("BattleBase.battle_magic_help_table (39->41)", 0x0FF24FA, new byte[] { 0xBA, 0x27, 0x00, 0x00, 0x00 }, 1, 0x29),
    };

    // Loop-bound patches applied only when h_monsyo_c.monsyo_fuuin_table is confirmed expanded to 32 slots
    private static readonly BytePatchDef[] MonsyoLoopBoundPatches =
    {
        // h_monsyo_c$$make_monsyo_item_window: inc ebx; cmp ebx, 1Eh (30 -> 31)
        new("h_monsyo_c.make_monsyo_item_window loop bound (30->31)", 0x123E15B, new byte[] { 0xFF, 0xC3, 0x83, 0xFB, 0x1E }, 4, 0x1F),
        // h_monsyo_c$$monsyo_tsukeru02: inc ebx; cmp ebx, 1Eh (30 -> 31)
        new("h_monsyo_c.monsyo_tsukeru02 loop bound (30->31)", 0x124220B, new byte[] { 0xFF, 0xC3, 0x83, 0xFB, 0x1E }, 4, 0x1F),
    };

    private static bool _bytePatchesApplied;
    private static bool _monsyoLoopPatchesApplied;
    private static bool _slotsPopulated;

    // Keep managed roots to populated IL2CPP objects & any fallback-expanded arrays
    private static GSD1::ITEM_DATA _darknessOrb;
    private static GSD1::BOUGU_DATA _silverArmor;
    private static GSD1::MONSYO_DATA _darknessRune;
    private static GSD1::h_monsyo_c.MONSYO_FUUIN _darknessFuuin;
    private static GSD1::MAGIC_DATA _stealerSpell;
    private static Il2CppReferenceArray<GSD1::MAGIC_DATA> _expandedMagicTable;
    private static Il2CppStructArray<int> _expandedMenuMagicHelp;
    private static Il2CppStructArray<int> _expandedBattleMagicHelp;

    // Battle runtime state for Stealer of Souls drain
    private static int _activeDrainCasterPm = -1;
    private static int _activeDrainTargetPm = -1;

    private static readonly Dictionary<int, (string en, string ja)> CustomStrings = new()
    {
        [TextIdDarknessOrbName] = ("Darkness Orb", "闇の封印球"),
        [TextIdSilverArmorName] = ("Silver Armor", "白銀の鎧"),
        [TextIdDarknessOrbHelp] = ("A Darkness Rune is sealed inside.", "闇の紋章が封印されている"),
        [TextIdSilverArmorHelp] = ("DEF +70 / Recovers 20 HP per turn", "防御+70 毎ターンHP20回復"),
        [TextIdDarknessRuneName] = ("Darkness Rune", "闇の紋章"),
        [TextIdDarknessRuneHelp] = ("Unleashes dark magic and drains enemy life.", "闇の魔法を操る紋章"),
        [TextIdStealerOfSoulsName] = ("Stealer of Souls", "闇の魔手"),
        [TextIdStealerOfSoulsHelp] = ("300 damage to 1 enemy and absorbs HP.", "敵単体に300ダメージ＋HP吸収"),
    };

    public static void Initialize(Harmony harmony)
    {
        try
        {
            if (!ApplyNativeBytePatches())
            {
                Plugin.Log.LogWarning("[S1SaturnItems] Skipping hooks because native byte patches could not all be verified.");
                return;
            }

            harmony.PatchAll(typeof(S1SaturnTextHook));
            harmony.PatchAll(typeof(S1SaturnMonsyoHook));
            harmony.PatchAll(typeof(S1SaturnCastleArmorShopHook));
            harmony.PatchAll(typeof(S1SaturnBattleHook));

            Plugin.Log.LogInfo("[S1SaturnItems] Initialized byte-patched Silver Armor & Darkness Rune restoration.");
        }
        catch (Exception ex)
        {
            Plugin.Log.LogError($"[S1SaturnItems] Failed to initialize: {ex}");
        }
    }

    public static bool ApplyNativeBytePatches()
    {
        if (_bytePatchesApplied)
            return true;

        if (!ApplyBytePatchSet(NativeTablePatches, "GSD1 native table allocators"))
            return false;

        _bytePatchesApplied = true;
        return true;
    }

    private static bool ApplyBytePatchSet(BytePatchDef[] patches, string groupLabel)
    {
        IntPtr gameAssemblyBase = GetModuleHandle("GameAssembly.dll");
        if (gameAssemblyBase == IntPtr.Zero)
        {
            Plugin.Log.LogError("[S1SaturnItems] Could not locate GameAssembly.dll module handle.");
            return false;
        }

        // First verify all byte signatures before modifying anything
        var buf = new byte[8];
        foreach (var p in patches)
        {
            IntPtr addr = IntPtr.Add(gameAssemblyBase, p.Rva);
            Marshal.Copy(addr, buf, 0, p.Expected.Length);

            bool alreadyPatched = true;
            bool matchesExpected = true;
            for (int i = 0; i < p.Expected.Length; i++)
            {
                if (buf[i] != p.Expected[i])
                    matchesExpected = false;
                byte expectedPatched = (i == p.PatchOffset) ? p.PatchedByte : p.Expected[i];
                if (buf[i] != expectedPatched)
                    alreadyPatched = false;
            }

            if (!matchesExpected && !alreadyPatched)
            {
                Plugin.Log.LogError($"[S1SaturnItems] Signature mismatch at RVA 0x{p.Rva:X} ({p.Label}). Aborting byte patches.");
                return false;
            }
        }

        // Apply all 1-byte patches
        int applied = 0;
        foreach (var p in patches)
        {
            IntPtr patchAddr = IntPtr.Add(gameAssemblyBase, p.Rva + p.PatchOffset);
            if (!VirtualProtect(patchAddr, (UIntPtr)1, PAGE_EXECUTE_READWRITE, out uint oldProtect))
            {
                Plugin.Log.LogError($"[S1SaturnItems] VirtualProtect failed at RVA 0x{p.Rva:X} ({p.Label}).");
                return false;
            }

            try
            {
                Marshal.WriteByte(patchAddr, p.PatchedByte);
                applied++;
            }
            finally
            {
                VirtualProtect(patchAddr, (UIntPtr)1, oldProtect, out _);
            }
        }

        Plugin.Log.LogInfo($"[S1SaturnItems] Byte-patched {applied}/{patches.Length} {groupLabel} in GameAssembly.dll.");
        return true;
    }

    /// <summary>
    /// Populates the byte-patched native slots in-place; if earlier plugins (e.g. Suikoden Fix)
    /// already triggered h_monsyo_c or BattleBase .cctors before PKCore loaded, safely expands
    /// those arrays with pinned managed roots.
    /// </summary>
    public static void EnsureSlotsPopulated()
    {
        if (_slotsPopulated || !_bytePatchesApplied)
            return;

        try
        {
            var itemTable = GSD1::G_item_c_data.item_data_table;
            var itemHelp = GSD1::G_item_c.item_help_table;
            var monsyoTable = GSD1::G_monsyo_c_data.monsyo_data_table;
            var monsyoHelp = GSD1::G_monsyo_c_data.monsyo_help_table;
            var fuuinTable = GSD1::h_monsyo_c.monsyo_fuuin_table;
            var magicTable = GSD1::BattleBase.magic_data_table;
            var menuMagicHelp = GSD1::BattleBase.menu_magic_help_table;
            var battleMagicHelp = GSD1::BattleBase.battle_magic_help_table;

            if (itemTable == null || itemHelp == null || monsyoTable == null || monsyoHelp == null ||
                fuuinTable == null || magicTable == null || menuMagicHelp == null || battleMagicHelp == null)
                return;

            // Core item & rune tables must be natively byte-patched
            if (itemTable.Length <= SilverArmorItemId ||
                itemHelp.Length <= SilverArmorItemId ||
                monsyoTable.Length <= DarknessRuneId ||
                monsyoHelp.Length <= DarknessRuneId)
            {
                Plugin.Log.LogError(
                    $"[S1SaturnItems] Core item/rune tables smaller than expected: item={itemTable.Length}, " +
                    $"help={itemHelp.Length}, monsyo={monsyoTable.Length}, monsyoHelp={monsyoHelp.Length}");
                return;
            }

            // Expand magic tables only if an earlier plugin initialized BattleBase.cctor before PKCore loaded.
            // NEVER replace h_monsyo_c.monsyo_fuuin_table at runtime (causes coreclr.dll AV in Il2CppReferenceArray<MONSYO_FUUIN>);
            // only write slot [31] in-place if our native byte patch expanded it, otherwise Harmony prefixes handle DarknessRune <-> DarknessOrb.
            if (magicTable.Length <= StealerOfSoulsSpellId)
            {
                _expandedMagicTable = new Il2CppReferenceArray<GSD1::MAGIC_DATA>(StealerOfSoulsSpellId + 1);
                for (int i = 0; i < magicTable.Length; i++)
                    _expandedMagicTable[i] = magicTable[i];
                GSD1::BattleBase.magic_data_table = _expandedMagicTable;
                magicTable = _expandedMagicTable;
            }

            if (menuMagicHelp.Length <= StealerOfSoulsSpellId)
            {
                _expandedMenuMagicHelp = new Il2CppStructArray<int>(StealerOfSoulsSpellId + 1);
                for (int i = 0; i < menuMagicHelp.Length; i++)
                    _expandedMenuMagicHelp[i] = menuMagicHelp[i];
                GSD1::BattleBase.menu_magic_help_table = _expandedMenuMagicHelp;
                menuMagicHelp = _expandedMenuMagicHelp;
            }

            if (battleMagicHelp.Length <= StealerOfSoulsSpellId)
            {
                _expandedBattleMagicHelp = new Il2CppStructArray<int>(StealerOfSoulsSpellId + 1);
                for (int i = 0; i < battleMagicHelp.Length; i++)
                    _expandedBattleMagicHelp[i] = battleMagicHelp[i];
                GSD1::BattleBase.battle_magic_help_table = _expandedBattleMagicHelp;
                battleMagicHelp = _expandedBattleMagicHelp;
            }

            // 1. Stealer of Souls (Spell 0x28 = 40)
            var templateSpell = magicTable[SpellDeadlyFingertips];
            _stealerSpell = new GSD1::MAGIC_DATA(
                TextIdStealerOfSoulsName,
                0x0003,
                0,
                templateSpell != null ? templateSpell.func_no : (byte)0,
                templateSpell?.magic_func,
                templateSpell?.opd_datas
            );
            magicTable[StealerOfSoulsSpellId] = _stealerSpell;
            menuMagicHelp[StealerOfSoulsSpellId] = TextIdStealerOfSoulsHelp;
            battleMagicHelp[StealerOfSoulsSpellId] = TextIdStealerOfSoulsHelp;

            // 2. Darkness Rune (Rune 34)
            _darknessRune = new GSD1::MONSYO_DATA
            {
                name = TextIdDarknessRuneName,
                type = 0x0000,
                mahou_kazu = 4,
                magic = new Il2CppStructArray<byte>(8)
            };
            _darknessRune.magic[0] = 0x00;
            _darknessRune.magic[1] = SpellDeadlyFingertips;
            _darknessRune.magic[2] = (byte)StealerOfSoulsSpellId;
            _darknessRune.magic[3] = SpellBlackShadow;
            _darknessRune.magic[4] = SpellHell;
            monsyoTable[DarknessRuneId] = _darknessRune;
            monsyoHelp[DarknessRuneId] = TextIdDarknessRuneHelp;

            // 3. Darkness Orb (Item 180) & Silver Armor (Item 181)
            _darknessOrb = new GSD1::ITEM_DATA
            {
                name = (uint)TextIdDarknessOrbName,
                nedan = SaturnAuthenticPrice,
                type = 0x0000,
                times = 0,
                func_no = 0
            };

            _silverArmor = new GSD1::BOUGU_DATA
            {
                name = (uint)TextIdSilverArmorName,
                nedan = SaturnAuthenticPrice,
                type = ArmorBodyType,
                soubi_type = SilverArmorSoubiType,
                func_no = 0,
                equip_data = new Il2CppStructArray<byte>(8)
            };
            _silverArmor.equip_data[7] = SilverArmorDefense;

            itemTable[DarknessOrbItemId] = _darknessOrb;
            itemTable[SilverArmorItemId] = _silverArmor;
            itemHelp[DarknessOrbItemId] = (uint)TextIdDarknessOrbHelp;
            itemHelp[SilverArmorItemId] = (uint)TextIdSilverArmorHelp;

            // 4. Darkness Rune <-> Darkness Orb mapping in h_monsyo_c.monsyo_fuuin_table[31] (only if natively expanded)
            if (fuuinTable.Length > DarknessFuuinIndex)
            {
                _darknessFuuin = new GSD1::h_monsyo_c.MONSYO_FUUIN((short)DarknessRuneId, (short)DarknessOrbItemId);
                fuuinTable[DarknessFuuinIndex] = _darknessFuuin;
                GSD1::h_monsyo_c.FUUIN_KAZU = fuuinTable.Length;

                if (!_monsyoLoopPatchesApplied)
                    _monsyoLoopPatchesApplied = ApplyBytePatchSet(MonsyoLoopBoundPatches, "h_monsyo_c Attach loop bounds");
            }

            _slotsPopulated = true;
            Plugin.Log.LogInfo(
                $"[S1SaturnItems] Populated native slots in-place: DarknessOrb={DarknessOrbItemId}, " +
                $"SilverArmor={SilverArmorItemId}, DarknessRune={DarknessRuneId}, StealerOfSouls=0x{StealerOfSoulsSpellId:X2}");
        }
        catch (Exception ex)
        {
            Plugin.Log.LogError($"[S1SaturnItems] EnsureSlotsPopulated failed: {ex}");
        }
    }

    private static string GetLocalizedString(int textId)
    {
        if (!CustomStrings.TryGetValue(textId, out var pair))
            return null;

        try
        {
            if (TextMasterData.InJapanese)
                return pair.ja;
        }
        catch { }

        return pair.en;
    }

    // =========================================================================
    // 1. Custom Text Hook (G1_string_id_h.G1_SID_MSG)
    // =========================================================================

    [HarmonyPatch(typeof(GSD1::G1_string_id_h), nameof(GSD1::G1_string_id_h.G1_SID_MSG), new[] { typeof(int) })]
    private static class S1SaturnTextHook
    {
        public static bool Prefix(int index, ref string __result)
        {
            string text = GetLocalizedString(index);
            if (text != null)
            {
                __result = text;
                return false;
            }
            return true;
        }
    }

    // =========================================================================
    // 2. Toran Castle Armor Shop (Chapman) — adds Silver Armor (ID 181)
    // =========================================================================

    [HarmonyPatch(typeof(GSD1::Event_c), nameof(GSD1::Event_c.shiro_bougu_data))]
    private static class S1SaturnCastleArmorShopHook
    {
        public static void Postfix(GSD1::OMISE_DATA __result)
        {
            EnsureSlotsPopulated();
            if (!_slotsPopulated || __result == null || __result.syohin == null)
                return;

            try
            {
                var syohin = __result.syohin;
                int count = 0;
                for (int i = 0; i < syohin.Length; i++)
                {
                    if (syohin[i] == (byte)SilverArmorItemId)
                        return;
                    if (syohin[i] == 0)
                        break;
                    count++;
                }

                var expanded = new Il2CppStructArray<byte>(count + 1);
                for (int i = 0; i < count; i++)
                    expanded[i] = syohin[i];
                expanded[count] = (byte)SilverArmorItemId;
                __result.syohin = expanded;
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"[S1SaturnItems] Castle armor shop injection error: {ex}");
            }
        }
    }

    // =========================================================================
    // 3. Rune Master & Field Menu Initialization Trigger
    // =========================================================================

    [HarmonyPatch]
    private static class S1SaturnMonsyoHook
    {
        [HarmonyPatch(typeof(GSD1::h_monsyo_c), nameof(GSD1::h_monsyo_c.init_monsyo))]
        [HarmonyPrefix]
        public static void InitMonsyo_Prefix()
        {
            EnsureSlotsPopulated();
        }

        [HarmonyPatch(typeof(GSD1::h_monsyo_c), nameof(GSD1::h_monsyo_c.GetMonsyoItemId))]
        [HarmonyPrefix]
        public static bool GetMonsyoItemId_Prefix(int monsyo_id, ref int __result)
        {
            EnsureSlotsPopulated();
            if (_slotsPopulated && monsyo_id == DarknessRuneId)
            {
                __result = DarknessOrbItemId;
                return false;
            }
            return true;
        }

        [HarmonyPatch(typeof(GSD1::h_monsyo_c), nameof(GSD1::h_monsyo_c.GetMonsyoHelp))]
        [HarmonyPrefix]
        public static bool GetMonsyoHelp_Prefix(int monsyo_id, ref string __result)
        {
            EnsureSlotsPopulated();
            if (_slotsPopulated && monsyo_id == DarknessRuneId)
            {
                __result = GetLocalizedString(TextIdDarknessRuneHelp) ?? "";
                return false;
            }
            return true;
        }

        [HarmonyPatch(typeof(GSD1::h_monsyo_c), nameof(GSD1::h_monsyo_c.GetMonsyoHelpByItemId))]
        [HarmonyPrefix]
        public static bool GetMonsyoHelpByItemId_Prefix(int item_id, ref string __result)
        {
            EnsureSlotsPopulated();
            if (_slotsPopulated && item_id == DarknessOrbItemId)
            {
                __result = GetLocalizedString(TextIdDarknessRuneHelp) ?? "";
                return false;
            }
            return true;
        }

        [HarmonyPatch(typeof(GSD1::G_cmd_c), nameof(GSD1::G_cmd_c.make_magic_window))]
        [HarmonyPrefix]
        public static void FieldMagicWindow_Prefix()
        {
            EnsureSlotsPopulated();
        }
    }

    // =========================================================================
    // 4. Battle Hooks: Stealer of Souls (300 dark dmg + drain) & Silver Armor (+20 HP/turn)
    // =========================================================================

    [HarmonyPatch]
    private static class S1SaturnBattleHook
    {
        [HarmonyPatch(typeof(GSD1::BattleBase), nameof(GSD1::BattleBase.g1_battle_turn))]
        [HarmonyPrefix]
        public static void BattleTurn_Prefix()
        {
            EnsureSlotsPopulated();
        }

        [HarmonyPatch(typeof(GSD1::BattleBase), nameof(GSD1::BattleBase.battle_turn_magic_load))]
        [HarmonyPrefix]
        public static void BattleTurnMagicLoad_Prefix()
        {
            EnsureSlotsPopulated();
            _activeDrainCasterPm = -1;
            _activeDrainTargetPm = -1;

            try
            {
                var bw = GSD1::BattleBase.battle_work;
                if (bw == null || bw.pm_data == null)
                    return;

                int casterIdx = bw.battle_chara_no;
                if (casterIdx < 0 || casterIdx >= bw.pm_data.Length)
                    return;

                var caster = bw.pm_data[casterIdx];
                if (caster != null && caster.c_item == StealerOfSoulsSpellId)
                {
                    _activeDrainCasterPm = casterIdx;
                    _activeDrainTargetPm = caster.c_mokuhyo;
                }
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"[S1SaturnItems] BattleTurnMagicLoad_Prefix error: {ex}");
            }
        }

        [HarmonyPatch(typeof(GSD1::BattleBase), nameof(GSD1::BattleBase.kmagic25_func02))]
        [HarmonyPrefix]
        public static void KMagic25Func02_Prefix(out (bool isDrain, int targetHpBefore) __state)
        {
            __state = (false, 0);
            if (_activeDrainCasterPm < 0 || _activeDrainTargetPm < 0)
                return;

            try
            {
                var bw = GSD1::BattleBase.battle_work;
                if (bw == null || bw.pm_data == null)
                    return;

                if (_activeDrainTargetPm >= 0 && _activeDrainTargetPm < bw.pm_data.Length)
                {
                    var target = bw.pm_data[_activeDrainTargetPm];
                    if (target != null && !target.IsDead)
                        __state = (true, target.hp);
                }
            }
            catch { }
        }

        [HarmonyPatch(typeof(GSD1::BattleBase), nameof(GSD1::BattleBase.kmagic25_func02))]
        [HarmonyPostfix]
        public static void KMagic25Func02_Postfix((bool isDrain, int targetHpBefore) __state)
        {
            if (!__state.isDrain)
                return;

            try
            {
                var bw = GSD1::BattleBase.battle_work;
                if (bw == null || bw.pm_data == null)
                    return;

                if (_activeDrainCasterPm >= 0 && _activeDrainCasterPm < bw.pm_data.Length &&
                    _activeDrainTargetPm >= 0 && _activeDrainTargetPm < bw.pm_data.Length)
                {
                    var caster = bw.pm_data[_activeDrainCasterPm];
                    var target = bw.pm_data[_activeDrainTargetPm];
                    if (caster != null && target != null)
                    {
                        int dmg = Math.Min(StealerOfSoulsDamage, __state.targetHpBefore);
                        int newTargetHp = Math.Max(0, __state.targetHpBefore - StealerOfSoulsDamage);
                        target.hp = (ushort)newTargetHp;
                        target.damage = (short)Math.Min((int)short.MaxValue, StealerOfSoulsDamage);
                        target.dead_flg = (byte)(newTargetHp == 0 ? 1 : 0);

                        if (!caster.IsDead && caster.hp > 0 && dmg > 0)
                            caster.hp = (ushort)Math.Min((int)caster.max_hp, (int)caster.hp + dmg);
                    }
                }
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"[S1SaturnItems] Stealer of Souls drain error: {ex}");
            }
            finally
            {
                _activeDrainCasterPm = -1;
                _activeDrainTargetPm = -1;
            }
        }

        [HarmonyPatch(typeof(GSD1::BattleBase), nameof(GSD1::BattleBase.battle_turn99))]
        [HarmonyPostfix]
        public static void BattleTurn99_Postfix(int __result)
        {
            if (!_slotsPopulated || __result != 1)
                return;

            try
            {
                var bw = GSD1::BattleBase.battle_work;
                if (bw == null || bw.pm_data == null || bw.p_battle_data == null)
                    return;

                int maxIdx = Math.Min(bw.player_kazu, Math.Min(bw.pm_data.Length - 1, bw.p_battle_data.Length - 1));
                bool healedAny = false;

                for (int pmIdx = 1; pmIdx <= maxIdx; pmIdx++)
                {
                    var pBase = bw.p_battle_data[pmIdx]?.player_data?.player_base;
                    if (pBase == null || pBase.item == null)
                        continue;

                    bool wearingSilverArmor = false;
                    for (int k = 0; k < pBase.item.Length; k++)
                    {
                        var it = pBase.item[k];
                        if (it != null && it.soubi != 0 && it.item_id == SilverArmorItemId)
                        {
                            wearingSilverArmor = true;
                            break;
                        }
                    }

                    if (!wearingSilverArmor)
                        continue;

                    var pm = bw.pm_data[pmIdx];
                    if (pm != null && !pm.IsDead && pm.hp > 0 && pm.hp < pm.max_hp)
                    {
                        pm.hp = (ushort)Math.Min((int)pm.max_hp, (int)pm.hp + SilverArmorTurnRegenHp);
                        healedAny = true;
                    }
                }

                if (healedAny)
                    GSD1::BattleBase.disp_hp();
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"[S1SaturnItems] Silver Armor turn regen error: {ex}");
            }
        }
    }
}

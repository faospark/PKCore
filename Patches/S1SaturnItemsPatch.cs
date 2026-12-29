extern alias GSD1;
extern alias GSD2;

using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using HarmonyLib;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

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

    // Safe in-place temporary swap on vanilla monsyo_fuuin_table[30] when attaching Darkness Orb (180)
    // (avoids replacing the native IL2CPP array or patching loop bounds when an earlier plugin ran h_monsyo_c..cctor)
    private static bool _fuuin30Swapped;
    private static short _savedFuuin30MonsyoId;
    private static short _savedFuuin30ItemId;
    private static bool _attachingDarknessOrb;

    // Battle runtime state for Stealer of Souls (runs inside native magic71 flow — zero hang)
    private static bool _stealerCastActive;
    private static bool _darkEmblemSwappedThisTurn;
    private static bool _stealerVfxSpawnedThisTurn;
    private static int _stealerCasterPm = -1;
    private static int _stealerTargetPm = -1;
    private static bool _stealerDamageApplied;
    private static int _stealerTargetHpBefore;

    // Cross-game S2 Stealer of Souls HD VFX bridge (Magic.Mil -> M_MIL_00 on target + M_MIL_01 on caster)
    private const string S2Mil00Path = "gsd2/hd/effect/magic/mil/M_MIL_00";
    private const string S2Mil01Path = "gsd2/hd/effect/magic/mil/M_MIL_01";
    private const string S2MilDrainSe = "SD_SE_BON_SUIKOMI";
    private const float S2MilDestroySec = 4.5f;

    // Official S2 message table IDs (from GSD2 TextMasterData "message")
    private const int S2MsgIdStealerOfSoulsDesc = 1951;
    private const int S2MsgIdDarknessRuneDesc = 2565;

    private static ResourceLoader _mil00Loader;
    private static ResourceLoader _mil01Loader;
    private static GameObject _mil00Prefab;
    private static GameObject _mil01Prefab;
    private static bool _milLoadAttempted;
    private static bool _mil00Failed;
    private static bool _mil01Failed;

    // Cross-game S2 Darkness Rune emblem texture source (EMBL_DARK_EMBL -> Eff_tex_Coat_10)
    private const string S2EmblDarkEmblName = "EMBL_DARK_EMBL";
    private const string S2DarkEmblemTexName = "Eff_tex_Coat_10";
    private static ResourceLoader _emblDarkEmblLoader;
    private static GameObject _emblDarkEmblPrefab;
    private static Texture _darkEmblemTexture;
    private static bool _emblDarkEmblFailed;

    // Cached native S1 HD effect transform from MagicManager (exact parent/height/scale/layer for S1 HD effects)
    private static Vector3 _lastCasterEffectPos;
    private static Quaternion _lastCasterEffectRot = Quaternion.identity;
    private static Transform _lastCasterEffectParent;
    private static int _lastCasterEffectLayer = -1;
    private static bool _hasLastCasterEffectTransform;

    // Track whether the active magic cast belongs to Darkness Rune (34) so we swap S1's native emblem texture
    private static bool _activeCastIsDarknessRune;

    private static readonly Dictionary<int, (string en, string ja)> CustomStrings = new()
    {
        [TextIdDarknessOrbName] = ("Darkness Orb", "闇の封印球"),
        [TextIdSilverArmorName] = ("Silver Armor", "白銀の鎧"),
        [TextIdDarknessOrbHelp] = ("A Darkness Rune is sealed inside.", "闇の紋章が封印されている"),
        [TextIdSilverArmorHelp] = ("DEF +70 / Recovers 20 HP per turn", "防御+70 毎ターンHP20回復"),
        [TextIdDarknessRuneName] = ("Darkness Rune", "闇の紋章"),
        [TextIdDarknessRuneHelp] = ("Unleashes dark magic and drains enemy life.", "闇の魔法を操る紋章"),
        [TextIdStealerOfSoulsName] = ("Stealer of Souls", "魂の盗人"),
        [TextIdStealerOfSoulsHelp] = ("300 DMG to 1 enemy, absorbs HP", "敵単体に300ダメージ＋HP吸収"),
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
            harmony.PatchAll(typeof(S1SaturnSystemTextHook));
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

            // 4. Darkness Rune <-> Darkness Orb mapping in h_monsyo_c.monsyo_fuuin_table[31] (ONLY if natively expanded by cctor byte patch)
            if (fuuinTable != null && fuuinTable.Length > DarknessFuuinIndex)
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

    // Battle/menu help descriptions lookup via TextMasterData.GetSystemText("add_message", 90001..90008)
    [HarmonyPatch(typeof(TextMasterData), nameof(TextMasterData.GetSystemText))]
    private static class S1SaturnSystemTextHook
    {
        public static bool Prefix(string id, int index, ref string __result)
        {
            if (id != "add_message" && id != "message")
                return true;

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

        private static void SwapFuuin30ForDarkness()
        {
            var tbl = GSD1::h_monsyo_c.monsyo_fuuin_table;
            if (tbl == null || tbl.Length > DarknessFuuinIndex || tbl.Length <= 30 || tbl[30] == null)
                return;
            if (!_fuuin30Swapped)
            {
                _savedFuuin30MonsyoId = tbl[30].monsyo_id;
                _savedFuuin30ItemId = tbl[30].item_id;
                _fuuin30Swapped = true;
            }
            tbl[30].monsyo_id = (short)DarknessRuneId;
            tbl[30].item_id = (short)DarknessOrbItemId;
        }

        private static void RestoreFuuin30()
        {
            if (!_fuuin30Swapped)
                return;
            var tbl = GSD1::h_monsyo_c.monsyo_fuuin_table;
            if (tbl != null && tbl.Length > 30 && tbl[30] != null)
            {
                tbl[30].monsyo_id = _savedFuuin30MonsyoId;
                tbl[30].item_id = _savedFuuin30ItemId;
            }
            _fuuin30Swapped = false;
        }

        [HarmonyPatch(typeof(GSD1::h_monsyo_c), "make_monsyo_item_window")]
        [HarmonyPrefix]
        public static void MakeMonsyoItemWindow_Prefix()
        {
            EnsureSlotsPopulated();
            if (_slotsPopulated)
                SwapFuuin30ForDarkness();
        }

        [HarmonyPatch(typeof(GSD1::h_monsyo_c), "make_monsyo_item_window")]
        [HarmonyPostfix]
        public static void MakeMonsyoItemWindow_Postfix()
        {
            if (!_attachingDarknessOrb)
                RestoreFuuin30();
        }

        [HarmonyPatch(typeof(GSD1::h_monsyo_c), "monsyo_tsukeru02")]
        [HarmonyPrefix]
        public static void MonsyoTsukeru02_Prefix()
        {
            EnsureSlotsPopulated();
            if (!_slotsPopulated)
                return;
            var mw = GSD1::h_monsyo_c.monsyo_work;
            if (mw?.item_data != null && mw.index >= 0 && mw.index < mw.item_data.Length && mw.item_data[mw.index] == DarknessOrbItemId)
            {
                _attachingDarknessOrb = true;
                SwapFuuin30ForDarkness();
            }
            else if (!_attachingDarknessOrb)
            {
                RestoreFuuin30();
            }
        }

        [HarmonyPatch(typeof(GSD1::h_monsyo_c), "monsyo_tsukeru02")]
        [HarmonyPostfix]
        public static void MonsyoTsukeru02_Postfix()
        {
            var mw = GSD1::h_monsyo_c.monsyo_work;
            if (_attachingDarknessOrb && (mw == null || mw.fuuin_no != 30))
            {
                _attachingDarknessOrb = false;
                RestoreFuuin30();
            }
        }

        [HarmonyPatch(typeof(GSD1::h_monsyo_c), "monsyo_tsukeru03")]
        [HarmonyPrefix]
        public static void MonsyoTsukeru03_Prefix()
        {
            if (_attachingDarknessOrb)
                SwapFuuin30ForDarkness();
        }

        [HarmonyPatch(typeof(GSD1::h_monsyo_c), "monsyo_tsukeru99")]
        [HarmonyPostfix]
        public static void MonsyoTsukeru99_Postfix()
        {
            _attachingDarknessOrb = false;
            RestoreFuuin30();
        }

        [HarmonyPatch(typeof(GSD1::h_monsyo_c), "monsyo_exit")]
        [HarmonyPostfix]
        public static void MonsyoExit_Postfix()
        {
            _attachingDarknessOrb = false;
            RestoreFuuin30();
        }
    }

    // =========================================================================
    // 4. Battle Hooks: Stealer of Souls (300 dark dmg + drain) & Silver Armor (+20 HP/turn)
    // =========================================================================

    [HarmonyPatch]
    private static class S1SaturnBattleHook
    {
        [HarmonyPatch(typeof(GSD1::BattleBase), nameof(GSD1::BattleBase.make_magic_window))]
        [HarmonyPrefix]
        public static void BattleMakeMagicWindow_Prefix()
        {
            EnsureSlotsPopulated();
            EnsureS2MilEffectsLoading();
            PollS2MilEffects();
        }

        [HarmonyPatch(typeof(GSD1::BattleBase), nameof(GSD1::BattleBase.g1_battle_turn))]
        [HarmonyPrefix]
        public static void BattleTurn_Prefix()
        {
            EnsureSlotsPopulated();
            EnsureS2MilEffectsLoading();
            PollS2MilEffects();
            ResetStealerCastState();
            _activeCastIsDarknessRune = false;
            _darkEmblemSwappedThisTurn = false;
        }

        [HarmonyPatch(typeof(GSD1::BattleBase), nameof(GSD1::BattleBase.battle_turn_magic_load))]
        [HarmonyPrefix]
        public static void BattleTurnMagicLoad_Prefix()
        {
            EnsureSlotsPopulated();
            EnsureS2MilEffectsLoading();
            PollS2MilEffects();
            ResetStealerCastState();
            _activeCastIsDarknessRune = false;
            _darkEmblemSwappedThisTurn = false;

            try
            {
                if (TryGetCurrentCasterSpell(out int casterIdx, out int targetIdx, out byte runeId, out byte spellId))
                {
                    Plugin.Log.LogInfo($"[S1SaturnItems] battle_turn_magic_load: caster={casterIdx}, target={targetIdx}, rune={runeId}, spell=0x{spellId:X2}");
                    if (runeId == DarknessRuneId)
                        _activeCastIsDarknessRune = true;
                }
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"[S1SaturnItems] BattleTurnMagicLoad_Prefix error: {ex}");
            }
        }

        // Non-blocking observer on battle_turn_magic: lets S1's native magic71 state machine run (emblem animation + FinishFunc = no hang),
        // swaps S1's native emblem texture to Eff_tex_Coat_10 for Darkness Rune (34), and swaps SOU1_00 -> S2 M_MIL_00 for Stealer of Souls (0x28).
        [HarmonyPatch(typeof(GSD1::BattleBase), nameof(GSD1::BattleBase.battle_turn_magic))]
        [HarmonyPrefix]
        public static void BattleTurnMagic_Prefix()
        {
            EnsureS2MilEffectsLoading();
            PollS2MilEffects();

            try
            {
                var bw = GSD1::BattleBase.battle_work;
                if (bw == null || bw.pm_data == null)
                    return;

                if (!_stealerCastActive && !_activeCastIsDarknessRune)
                {
                    if (TryGetCurrentCasterSpell(out int casterIdx, out int targetIdx, out byte runeId, out byte spellId))
                    {
                        if (runeId == DarknessRuneId)
                            _activeCastIsDarknessRune = true;

                        if (spellId == StealerOfSoulsSpellId)
                        {
                            _stealerCastActive = true;
                            _stealerCasterPm = casterIdx;
                            _stealerTargetPm = targetIdx;
                            _stealerVfxSpawnedThisTurn = false;
                            _stealerDamageApplied = false;
                            _stealerTargetHpBefore = (targetIdx >= 0 && targetIdx < bw.pm_data.Length && bw.pm_data[targetIdx] != null)
                                ? bw.pm_data[targetIdx].hp
                                : 0;

                            Plugin.Log.LogInfo($"[S1SaturnItems] Armed Stealer of Souls in native magic71: caster={casterIdx}, target={targetIdx}, rune={runeId}, spell=0x{spellId:X2}, targetHp={_stealerTargetHpBefore}");
                        }
                    }
                }

                // Swap texture on S1's native embl_soul_embl once it spawns
                if (_activeCastIsDarknessRune && !_darkEmblemSwappedThisTurn)
                    TryApplyDarknessTextureToS1Emblem();

                // During Stealer of Souls, SOU1/SOU1_00 is already replaced with S2 M_MIL_00 inside MagicManager.AddHdEffect.
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"[S1SaturnItems] BattleTurnMagic_Prefix error: {ex}");
            }
        }

        // Native prefab replacement inside S1's MagicManager.AddHdEffect (0x1810F0EE0):
        // When Stealer of Souls (0x28) casts, swap "SOU1/SOU1_00" (Finger of Death) -> S2's M_MIL_00 BEFORE instantiation,
        // so S1's own MagicManager parents M_MIL_00 under EffectNR (layer 12), positions it, and cleans it up cleanly.
        [HarmonyPatch(typeof(GSD1::MagicManager), nameof(GSD1::MagicManager.AddHdEffect))]
        [HarmonyPrefix]
        public static void MagicManager_AddHdEffect_Prefix(string name, ref GameObject obj)
        {
            if (!_stealerCastActive || _mil00Prefab == null || string.IsNullOrEmpty(name))
                return;

            if (string.Equals(name, "SOU1/SOU1_00", StringComparison.OrdinalIgnoreCase))
            {
                obj = _mil00Prefab;
                _stealerVfxSpawnedThisTurn = true;
                Plugin.Log.LogInfo("[S1SaturnItems] Replaced 'SOU1/SOU1_00' prefab with S2 'M_MIL_00' inside MagicManager.AddHdEffect.");
            }
        }

        // Exact S1 HD emblem spawner (0x1810F2CB0): called by magic11..74_func03 with ("embl_soul", b_chara, player_no).
        // Instantiates & positions "{name}_aura" and "{name}_embl" at caster_height + 20.
        // For Darkness Rune (34), swaps the live "{name}_embl" instance texture to S2's Eff_tex_Coat_10.
        [HarmonyPatch(typeof(GSD1::MagicManager), nameof(GSD1::MagicManager.PlayHDEmblem))]
        [HarmonyPostfix]
        public static void MagicManager_PlayHDEmblem_Postfix(GSD1::MagicManager __instance, string name, int player_no)
        {
            if (__instance == null || string.IsNullOrEmpty(name))
                return;

            try
            {
                byte runeId = GetCasterRuneId(player_no);
                if (runeId != DarknessRuneId)
                    return;

                _activeCastIsDarknessRune = true;

                string emblKey = $"{name}_embl";
                var emblGo = __instance.GetHdEffect(emblKey);
                if (emblGo != null)
                {
                    if (emblGo.transform != null)
                    {
                        _lastCasterEffectPos = emblGo.transform.position;
                        _lastCasterEffectRot = emblGo.transform.rotation;
                        _lastCasterEffectParent = emblGo.transform.parent;
                        _lastCasterEffectLayer = emblGo.layer;
                        _hasLastCasterEffectTransform = true;
                    }

                    ApplyDarknessTextureToGameObject(emblGo);
                }
                else
                {
                    Plugin.Log.LogWarning($"[S1SaturnItems] PlayHDEmblem Postfix: GetHdEffect('{emblKey}') returned null (player_no={player_no}).");
                }
            }
            catch (Exception ex)
            {
                Plugin.Log.LogWarning($"[S1SaturnItems] MagicManager_PlayHDEmblem_Postfix error: {ex.Message}");
            }
        }

        // Verified via binary_scanner: magic71_func03 / magic72_func03 / magic74_func03 all call
        // MagicManager.SetHdEffectPosition(string, XYZ, XYZ) (0x1810F31A0).
        // NOTE: Do NOT patch the (string, Vector3, Nullable<float>) overload — Il2CppInterop's trampoline
        // crashes in Buffer.Memmove when marshaling Il2CppSystem.Nullable<float>.
        [HarmonyPatch(typeof(GSD1::MagicManager), nameof(GSD1::MagicManager.SetHdEffectPosition), new[] { typeof(string), typeof(GSD1::XYZ), typeof(GSD1::XYZ) })]
        [HarmonyPostfix]
        public static void MagicManager_SetHdEffectPosition_XYZ_Postfix(GSD1::MagicManager __instance, string name)
        {
            OnMagicManagerEffectPositioned(__instance, name);
        }

        // Prevent Finger of Death's own instant-death / miss roll from executing while Stealer of Souls (0x28) is active.
        [HarmonyPatch(typeof(GSD1::BattleBase), nameof(GSD1::BattleBase.DamageHantei))]
        [HarmonyPrefix]
        public static bool BattleBase_DamageHantei_Prefix(ref int __result)
        {
            if (!_stealerCastActive)
                return true;

            __result = 0;
            return false;
        }

        [HarmonyPatch(typeof(GSD1::BattleBase), nameof(GSD1::BattleBase.magic71_func03))]
        [HarmonyPrefix]
        public static void Magic71Func03_Prefix(out (bool tracked, ushort hp, byte deadFlg) __state)
        {
            __state = (false, 0, 0);
            if (!_stealerCastActive || _stealerDamageApplied)
                return;

            try
            {
                var bw = GSD1::BattleBase.battle_work;
                if (bw?.pm_data != null && _stealerTargetPm >= 0 && _stealerTargetPm < bw.pm_data.Length)
                {
                    var t = bw.pm_data[_stealerTargetPm];
                    if (t != null)
                        __state = (true, t.hp, t.dead_flg);
                }
            }
            catch { }
        }

        [HarmonyPatch(typeof(GSD1::BattleBase), nameof(GSD1::BattleBase.magic71_func03))]
        [HarmonyPostfix]
        public static void Magic71Func03_Postfix(int __result, (bool tracked, ushort hp, byte deadFlg) __state)
        {
            if (!_stealerCastActive)
                return;

            try
            {
                var bw = GSD1::BattleBase.battle_work;
                if (bw == null || bw.pm_data == null)
                    return;

                // Undo any Finger of Death instant-death mutation that occurred mid-animation before our 300 DMG lands
                if (!__state.tracked && _stealerTargetPm >= 0 && _stealerTargetPm < bw.pm_data.Length)
                {
                    // no-op
                }
                else if (__state.tracked && !_stealerDamageApplied && __result == -1 &&
                         _stealerTargetPm >= 0 && _stealerTargetPm < bw.pm_data.Length)
                {
                    var t = bw.pm_data[_stealerTargetPm];
                    if (t != null && (t.hp != __state.hp || t.dead_flg != __state.deadFlg))
                    {
                        t.hp = __state.hp;
                        t.dead_flg = __state.deadFlg;
                    }
                }

                // When magic71_func03 completes (returns != -1), apply S2 Stealer of Souls: 300 DMG + HP drain + M_MIL_01
                if (__result != -1 && !_stealerDamageApplied)
                {
                    if (__state.tracked && _stealerTargetPm >= 0 && _stealerTargetPm < bw.pm_data.Length)
                    {
                        var t = bw.pm_data[_stealerTargetPm];
                        if (t != null)
                        {
                            t.hp = __state.hp;
                            t.dead_flg = __state.deadFlg;
                        }
                    }

                    _stealerDamageApplied = true;
                    ApplyStealerOfSoulsDamage(bw);
                }
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"[S1SaturnItems] Magic71Func03_Postfix error: {ex}");
            }
        }

        [HarmonyPatch(typeof(GSD1::BattleBase), nameof(GSD1::BattleBase.magic71_func99))]
        [HarmonyPostfix]
        public static void Magic71Func99_Postfix()
        {
            if (_stealerCastActive && !_stealerDamageApplied)
            {
                try
                {
                    var bw = GSD1::BattleBase.battle_work;
                    if (bw != null && bw.pm_data != null)
                    {
                        _stealerDamageApplied = true;
                        ApplyStealerOfSoulsDamage(bw);
                    }
                }
                catch { }
            }

            ResetStealerCastState();
            _activeCastIsDarknessRune = false;
            _darkEmblemSwappedThisTurn = false;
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

    // =========================================================================
    // 5. Cross-Game S2 Stealer of Souls VFX Bridge (M_MIL_00 + EMBL_DARK)
    // =========================================================================

    private static void OnMagicManagerEffectPositioned(GSD1::MagicManager mgr, string name)
    {
        if (mgr == null || string.IsNullOrEmpty(name))
            return;

        try
        {
            if (!_activeCastIsDarknessRune && !_stealerCastActive)
            {
                if (TryGetCurrentCasterSpell(out int casterIdx, out int targetIdx, out byte runeId, out byte spellId))
                {
                    if (runeId == DarknessRuneId)
                        _activeCastIsDarknessRune = true;

                    if (spellId == StealerOfSoulsSpellId)
                    {
                        _stealerCastActive = true;
                        _stealerCasterPm = casterIdx;
                        _stealerTargetPm = targetIdx;
                        _stealerVfxSpawnedThisTurn = false;
                        _stealerDamageApplied = false;

                        var bw = GSD1::BattleBase.battle_work;
                        _stealerTargetHpBefore = (bw?.pm_data != null && targetIdx >= 0 && targetIdx < bw.pm_data.Length && bw.pm_data[targetIdx] != null)
                            ? bw.pm_data[targetIdx].hp
                            : 0;
                    }
                }
            }

            if (!_activeCastIsDarknessRune && !_stealerCastActive)
                return;

            var go = mgr.GetHdEffect(name);
            if (go == null)
                return;

            // 1. Darkness Rune (34) casting emblem: swap S1's native "embl_soul_embl" texture to Eff_tex_Coat_10
            //    and record the exact native HD effect transform for caster-side VFX (M_MIL_01).
            if (_activeCastIsDarknessRune && string.Equals(name, "embl_soul_embl", StringComparison.OrdinalIgnoreCase))
            {
                if (go.transform != null)
                {
                    _lastCasterEffectPos = go.transform.position;
                    _lastCasterEffectRot = go.transform.rotation;
                    _lastCasterEffectParent = go.transform.parent;
                    _lastCasterEffectLayer = go.layer;
                    _hasLastCasterEffectTransform = true;
                }

                if (!_darkEmblemSwappedThisTurn)
                    ApplyDarknessTextureToGameObject(go);
            }

            // 2. Stealer of Souls (0x28): SOU1/SOU1_00 is already replaced with M_MIL_00 via AddHdEffect Prefix,
            //    so SetHdEffectPosition natively places M_MIL_00 at the exact target EffectNR coordinates.
            if (_stealerCastActive && string.Equals(name, "SOU1/SOU1_00", StringComparison.OrdinalIgnoreCase))
            {
                if (go.transform != null)
                    Plugin.Log.LogInfo($"[S1SaturnItems] Native MagicManager positioned S2 M_MIL_00 at {go.transform.position} (parent='{go.transform.parent?.name}', layer={go.layer})");
            }
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning($"[S1SaturnItems] OnMagicManagerEffectPositioned('{name}') error: {ex.Message}");
        }
    }

    private static void ResetStealerCastState()
    {
        _stealerCastActive = false;
        _stealerVfxSpawnedThisTurn = false;
        _stealerCasterPm = -1;
        _stealerTargetPm = -1;
        _stealerDamageApplied = false;
        _stealerTargetHpBefore = 0;
        _hasLastCasterEffectTransform = false;
    }

    private static bool SuppressS1Sou1Effect()
    {
        bool hidAny = false;
        try
        {
            string[] souNames = { "SOU1_00(Clone)", "SOU1_00" };
            for (int i = 0; i < souNames.Length; i++)
            {
                var go = GameObject.Find(souNames[i]);
                if (go != null && go.activeSelf)
                {
                    go.SetActive(false);
                    hidAny = true;
                }
            }
        }
        catch { }
        return hidAny;
    }

    private static byte GetCasterRuneId(int playerNo)
    {
        try
        {
            var bw = GSD1::BattleBase.battle_work;
            if (bw == null || bw.p_battle_data == null || playerNo < 0 || playerNo >= bw.p_battle_data.Length)
                return 0;

            var pBase = bw.p_battle_data[playerNo]?.player_data?.player_base;
            return pBase?.monsyo_data != null ? pBase.monsyo_data.monsyo_id : (byte)0;
        }
        catch
        {
            return 0;
        }
    }

    private static bool TryGetCurrentCasterSpell(out int casterIdx, out int targetIdx, out byte runeId, out byte spellId)
    {
        casterIdx = -1;
        targetIdx = -1;
        runeId = 0;
        spellId = 0;

        var bw = GSD1::BattleBase.battle_work;
        if (bw == null || bw.pm_data == null || bw.p_battle_data == null)
            return false;

        casterIdx = bw.battle_chara_no;
        if (casterIdx < 0 || casterIdx >= bw.pm_data.Length || casterIdx >= bw.p_battle_data.Length)
            return false;

        var caster = bw.pm_data[casterIdx];
        var pBase = bw.p_battle_data[casterIdx]?.player_data?.player_base;
        if (caster == null || pBase == null || pBase.monsyo_data == null)
            return false;

        runeId = pBase.monsyo_data.monsyo_id;
        targetIdx = caster.c_mokuhyo;

        var monsyoTable = GSD1::G_monsyo_c_data.monsyo_data_table;
        if (monsyoTable == null || runeId >= monsyoTable.Length)
            return false;

        var monsyo = monsyoTable[runeId];
        int spellSlot = caster.c_item;
        if (monsyo?.magic == null || spellSlot < 0 || spellSlot >= monsyo.magic.Length)
            return false;

        spellId = monsyo.magic[spellSlot];
        return true;
    }

    private static void ApplyStealerOfSoulsDamage(GSD1::BATTLE_WORK bw)
    {
        if (_stealerTargetPm < 0 || _stealerTargetPm >= bw.pm_data.Length)
            return;

        var target = bw.pm_data[_stealerTargetPm];
        if (target == null)
            return;

        int hpBeforeTarget = target.hp > 0 ? target.hp : _stealerTargetHpBefore;
        int actualDmg = Math.Min(StealerOfSoulsDamage, hpBeforeTarget);
        int newTargetHp = Math.Max(0, hpBeforeTarget - StealerOfSoulsDamage);
        target.hp = (ushort)newTargetHp;
        target.damage = (short)Math.Min((int)short.MaxValue, StealerOfSoulsDamage);
        target.dead_flg = (byte)(newTargetHp == 0 ? 1 : 0);

        GSD1::BattleBase.damage_disp(_stealerTargetPm, StealerOfSoulsDamage, false);

        // S2 Stealer of Souls drain: heal caster for HP drained & spawn M_MIL_01 on caster
        int healed = 0;
        if (_stealerCasterPm >= 0 && _stealerCasterPm < bw.pm_data.Length)
        {
            var caster = bw.pm_data[_stealerCasterPm];
            if (caster != null && !caster.IsDead && caster.hp > 0 && actualDmg > 0)
            {
                int hpBeforeCaster = caster.hp;
                int hpAfterCaster = Math.Min((int)caster.max_hp, hpBeforeCaster + actualDmg);
                healed = hpAfterCaster - hpBeforeCaster;
                caster.hp = (ushort)hpAfterCaster;

                if (healed > 0)
                    GSD1::BattleBase.damage_disp(_stealerCasterPm, healed, true);
            }

            TryPlayS2Mil01(_stealerCasterPm);
        }

        GSD1::BattleBase.disp_hp();

        try
        {
            GSD2::OldSrcBase.SD_call(S2MilDrainSe, 0f);
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning($"[S1SaturnItems] Failed to play {S2MilDrainSe}: {ex.Message}");
        }

        Plugin.Log.LogInfo($"[S1SaturnItems] Stealer of Souls hit target pm[{_stealerTargetPm}] for {StealerOfSoulsDamage} (hp {hpBeforeTarget}->{newTargetHp}), drained +{healed} HP to caster pm[{_stealerCasterPm}]");
    }

    private static void EnsureS2MilEffectsLoading()
    {
        if (_milLoadAttempted)
            return;

        _milLoadAttempted = true;
        try
        {
            _mil00Loader = ResourceLoader.LoadAssetFile<UnityEngine.Object>(S2Mil00Path);
            Plugin.Log.LogInfo($"[S1SaturnItems] Started loading S2 VFX: {S2Mil00Path}");
        }
        catch (Exception ex)
        {
            _mil00Failed = true;
            Plugin.Log.LogWarning($"[S1SaturnItems] Failed to start loading {S2Mil00Path}: {ex.Message}");
        }

        try
        {
            _mil01Loader = ResourceLoader.LoadAssetFile<UnityEngine.Object>(S2Mil01Path);
            Plugin.Log.LogInfo($"[S1SaturnItems] Started loading S2 VFX: {S2Mil01Path}");
        }
        catch (Exception ex)
        {
            _mil01Failed = true;
            Plugin.Log.LogWarning($"[S1SaturnItems] Failed to start loading {S2Mil01Path}: {ex.Message}");
        }

        try
        {
            string emblPath = GSD2::BATTLE_CHARA.MAGIC_EMBLEM_PATH;
            if (!string.IsNullOrEmpty(emblPath))
            {
                _emblDarkEmblLoader = ResourceLoader.LoadAssetFile<UnityEngine.Object>(emblPath, S2EmblDarkEmblName);
                Plugin.Log.LogInfo($"[S1SaturnItems] Started loading S2 emblem texture source from '{emblPath}': {S2EmblDarkEmblName}");
            }
            else
            {
                _emblDarkEmblFailed = true;
                Plugin.Log.LogWarning("[S1SaturnItems] GSD2::BATTLE_CHARA.MAGIC_EMBLEM_PATH is null or empty.");
            }
        }
        catch (Exception ex)
        {
            _emblDarkEmblFailed = true;
            Plugin.Log.LogWarning($"[S1SaturnItems] Failed to start loading S2 Darkness emblem: {ex.Message}");
        }
    }

    private static void PollS2MilEffects()
    {
        if (_mil00Loader != null)
        {
            try
            {
                if (!_mil00Loader.IsLoading)
                {
                    var asset = _mil00Loader.Asset;
                    _mil00Loader = null;
                    if (asset != null)
                    {
                        _mil00Prefab = asset.TryCast<GameObject>();
                        Plugin.Log.LogInfo($"[S1SaturnItems] Loaded {S2Mil00Path}: type={asset.GetIl2CppType().Name}, name='{asset.name}', asGameObject={(_mil00Prefab != null)}");
                    }
                    else
                    {
                        _mil00Failed = true;
                        Plugin.Log.LogWarning($"[S1SaturnItems] {S2Mil00Path} resolved to null asset.");
                    }
                }
            }
            catch (Exception ex)
            {
                _mil00Loader = null;
                _mil00Failed = true;
                Plugin.Log.LogWarning($"[S1SaturnItems] Error polling {S2Mil00Path}: {ex.Message}");
            }
        }

        if (_mil01Loader != null)
        {
            try
            {
                if (!_mil01Loader.IsLoading)
                {
                    var asset = _mil01Loader.Asset;
                    _mil01Loader = null;
                    if (asset != null)
                    {
                        _mil01Prefab = asset.TryCast<GameObject>();
                        Plugin.Log.LogInfo($"[S1SaturnItems] Loaded {S2Mil01Path}: type={asset.GetIl2CppType().Name}, name='{asset.name}', asGameObject={(_mil01Prefab != null)}");
                    }
                    else
                    {
                        _mil01Failed = true;
                        Plugin.Log.LogWarning($"[S1SaturnItems] {S2Mil01Path} resolved to null asset.");
                    }
                }
            }
            catch (Exception ex)
            {
                _mil01Loader = null;
                _mil01Failed = true;
                Plugin.Log.LogWarning($"[S1SaturnItems] Error polling {S2Mil01Path}: {ex.Message}");
            }
        }

        if (_emblDarkEmblLoader != null)
        {
            try
            {
                if (!_emblDarkEmblLoader.IsLoading)
                {
                    var asset = _emblDarkEmblLoader.Asset;
                    _emblDarkEmblLoader = null;
                    if (asset != null)
                    {
                        _emblDarkEmblPrefab = asset.TryCast<GameObject>();
                        ExtractDarkEmblemTexture();
                    }
                    else
                    {
                        _emblDarkEmblFailed = true;
                        Plugin.Log.LogWarning($"[S1SaturnItems] S2 emblem {S2EmblDarkEmblName} resolved to null asset.");
                    }
                }
            }
            catch (Exception ex)
            {
                _emblDarkEmblLoader = null;
                _emblDarkEmblFailed = true;
                Plugin.Log.LogWarning($"[S1SaturnItems] Error polling S2 emblem {S2EmblDarkEmblName}: {ex.Message}");
            }
        }
    }

    private static void ExtractDarkEmblemTexture()
    {
        if (_emblDarkEmblPrefab == null || _darkEmblemTexture != null)
            return;

        try
        {
            var renderers = _emblDarkEmblPrefab.GetComponentsInChildren<Renderer>(true);
            if (renderers != null)
            {
                foreach (var r in renderers)
                {
                    if (r == null) continue;
                    var mats = r.sharedMaterials;
                    if (mats == null) continue;
                    foreach (var m in mats)
                    {
                        if (m == null) continue;
                        var tex = m.mainTexture;
                        if (tex != null)
                        {
                            if (string.Equals(tex.name, S2DarkEmblemTexName, StringComparison.OrdinalIgnoreCase))
                            {
                                _darkEmblemTexture = tex;
                                Plugin.Log.LogInfo($"[S1SaturnItems] Extracted S2 Darkness emblem texture '{tex.name}' from {S2EmblDarkEmblName}.");
                                return;
                            }
                            if (_darkEmblemTexture == null)
                                _darkEmblemTexture = tex;
                        }
                    }
                }
            }

            if (_darkEmblemTexture != null)
                Plugin.Log.LogInfo($"[S1SaturnItems] Extracted fallback S2 emblem texture '{_darkEmblemTexture.name}' from {S2EmblDarkEmblName}.");
            else
                Plugin.Log.LogWarning($"[S1SaturnItems] No mainTexture found inside {S2EmblDarkEmblName}.");
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning($"[S1SaturnItems] Failed extracting {S2DarkEmblemTexName}: {ex.Message}");
        }
    }

    /// <summary>
    /// Swaps the emblem texture on S1's native "embl_soul_embl" GameObject to S2's Eff_tex_Coat_10
    /// while keeping S1's exact native emblem motion, scale, glow, and timing.
    /// </summary>
    private static void ApplyDarknessTextureToGameObject(GameObject go)
    {
        if (go == null || _darkEmblemTexture == null)
            return;

        try
        {
            var renderers = go.GetComponentsInChildren<Renderer>(true);
            if (renderers == null) return;

            int swapped = 0;
            foreach (var r in renderers)
            {
                if (r == null) continue;
                var mat = r.material; // instance material so Soul Eater's shared asset is never mutated
                if (mat != null && mat.mainTexture != null &&
                    mat.mainTexture.name.IndexOf("Eff_tex_Coat_", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    string oldName = mat.mainTexture.name;
                    mat.mainTexture = _darkEmblemTexture;
                    swapped++;
                    Plugin.Log.LogInfo($"[S1SaturnItems] Swapped native S1 emblem '{go.name}' renderer '{r.name}' texture '{oldName}' -> '{_darkEmblemTexture.name}'.");
                }
            }

            if (swapped > 0)
                _darkEmblemSwappedThisTurn = true;
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning($"[S1SaturnItems] Failed swapping texture on '{go.name}': {ex.Message}");
        }
    }

    private static void TryApplyDarknessTextureToS1Emblem()
    {
        if (_darkEmblemTexture == null)
            return;

        try
        {
            string[] targetNames = { "embl_soul_embl(Clone)", "embl_soul_embl" };
            for (int i = 0; i < targetNames.Length; i++)
            {
                var go = GameObject.Find(targetNames[i]);
                if (go != null)
                {
                    ApplyDarknessTextureToGameObject(go);
                    if (_darkEmblemSwappedThisTurn)
                        return;
                }
            }
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning($"[S1SaturnItems] Failed swapping S1 emblem texture: {ex.Message}");
        }
    }

    private static Quaternion GetBattleEffectRotation()
    {
        var cam = Camera.main;
        if (cam != null && cam.transform != null)
            return Quaternion.Euler(0f, cam.transform.eulerAngles.y, 0f);
        return Quaternion.identity;
    }

    private static void SetLayerRecursive(GameObject root, int layer)
    {
        if (root == null) return;
        root.layer = layer;
        var t = root.transform;
        if (t == null) return;
        int count = t.childCount;
        for (int i = 0; i < count; i++)
        {
            var child = t.GetChild(i);
            if (child != null && child.gameObject != null)
                SetLayerRecursive(child.gameObject, layer);
        }
    }

    private static bool TryGetS1BattleCharaTransform(int pmIndex, out Vector3 worldPos, out Transform parent, out int layer)
    {
        worldPos = Vector3.zero;
        parent = null;
        layer = -1;
        try
        {
            var bw = GSD1::BattleBase.battle_work;
            if (bw == null || bw.b_chara == null || pmIndex < 0 || pmIndex >= bw.b_chara.Length)
                return false;

            var bc = bw.b_chara[pmIndex];
            if (bc == null)
                return false;

            // Primary: live Unity transform of the character's OPDSprite in S1 HD battle
            var opdSprite = bc.anime_sp?.opd_sprite;
            if (opdSprite != null && opdSprite.transform != null)
            {
                worldPos = opdSprite.transform.position;
                parent = opdSprite.transform.parent;
                layer = opdSprite.gameObject.layer;
                return true;
            }

            // Secondary: HD_PREFAB spawnedObject if present
            if (bc.spawnedObj != null && bc.spawnedObj.spawnedObject != null && bc.spawnedObj.spawnedObject.transform != null)
            {
                worldPos = bc.spawnedObj.spawnedObject.transform.position;
                parent = bc.spawnedObj.spawnedObject.transform.parent;
                layer = bc.spawnedObj.spawnedObject.layer;
                return true;
            }
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning($"[S1SaturnItems] Could not resolve S1 transform for pm[{pmIndex}]: {ex.Message}");
        }
        return false;
    }

    private static void SpawnS2Effect(GameObject prefab, string label, Vector3 pos, Quaternion rot, Transform parent, int layer)
    {
        if (prefab == null)
            return;

        try
        {
            var inst = parent != null
                ? UnityEngine.Object.Instantiate(prefab, pos, rot, parent)
                : UnityEngine.Object.Instantiate(prefab, pos, rot);
            if (inst != null)
            {
                if (layer >= 0) SetLayerRecursive(inst, layer);
                inst.SetActive(true);
                UnityEngine.Object.Destroy(inst, S2MilDestroySec);
                Plugin.Log.LogInfo($"[S1SaturnItems] Spawned S2 {label} at {pos} (parent='{parent?.name}', layer={layer})");
            }
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning($"[S1SaturnItems] Failed to spawn {label}: {ex.Message}");
        }
    }

    private static void TryPlayS2Mil00(int targetPmIndex)
    {
        if (_mil00Prefab == null)
        {
            if (_mil00Failed)
                Plugin.Log.LogDebug("[S1SaturnItems] M_MIL_00 unavailable; skipping S2 VFX bridge.");
            return;
        }

        TryGetS1BattleCharaTransform(targetPmIndex, out var pos, out var parent, out int layer);
        SpawnS2Effect(_mil00Prefab, "M_MIL_00", pos, GetBattleEffectRotation(), parent, layer);
    }

    private static void TryPlayS2Mil01(int casterPmIndex)
    {
        if (_mil01Prefab == null)
        {
            if (_mil01Failed)
                Plugin.Log.LogDebug("[S1SaturnItems] M_MIL_01 unavailable; skipping drain VFX.");
            return;
        }

        if (_hasLastCasterEffectTransform)
        {
            SpawnS2Effect(_mil01Prefab, "M_MIL_01", _lastCasterEffectPos, _lastCasterEffectRot, _lastCasterEffectParent, _lastCasterEffectLayer);
            return;
        }

        TryGetS1BattleCharaTransform(casterPmIndex, out var pos, out var parent, out int layer);
        SpawnS2Effect(_mil01Prefab, "M_MIL_01", pos, GetBattleEffectRotation(), parent, layer);
    }
}

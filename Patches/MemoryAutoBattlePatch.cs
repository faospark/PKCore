extern alias GSD1;
extern alias GSD2;

using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine.SceneManagement;

namespace PKCore.Patches;

/// <summary>
/// Memory Auto-Battle patch for Suikoden 1 (GSD1) and Suikoden 2 (GSD2):
/// 1. Remembers the last action chosen by the player per character (Attack, Defend, or Magic/Rune).
/// 2. In Auto-Battle (Omakase), replays the remembered action instead of forcing basic Attack.
/// 3. If MP for that spell level is depleted or the character cannot use magic (e.g. silenced),
///    falls back cleanly to basic Attack.
/// 4. Persists across battles and clears when returning to Title / MainMenu.
/// </summary>
public static class MemoryAutoBattlePatch
{
    public static bool IsLoaded { get; private set; }

    public struct RememberedAction
    {
        public sbyte Koudou;  // 0 = Attack, 1 = Defend, 2 = Magic/Rune
        public sbyte Item;    // Magic ID / Spell level (0..3) or command rune sub-ID
        public sbyte Monsyo;  // Emblem / Rune slot (0..2)
    }

    public struct S1RememberedAction
    {
        public sbyte Koudou;  // 0 = Attack, 1 = Defend, 2 = Magic/Rune
        public sbyte Item;    // Spell level (1..4) for magic runes, 0 for command runes
    }

    private static readonly Dictionary<int, RememberedAction> _rememberedActions = new();
    private static bool _isAutoBattle;
    private static bool _isReplayingOmakase;
    private static bool _turnRecorded;

    private static readonly Dictionary<int, S1RememberedAction> _s1RememberedActions = new();
    private static bool _s1IsAutoBattle;
    private static bool _s1TurnRecorded;

    private static int GetCharacterId(GSD2::PM_DATA charData)
    {
        if (charData == null)
            return -1;

        if (charData.chara_id > 0)
            return charData.chara_id;

        if (charData.chara_no >= 0)
        {
            try
            {
                int id = GSD2::G2_SYS.G2_p_chano_get(charData.chara_no);
                if (id > 0)
                    return id;
            }
            catch { }
        }

        return -1;
    }

    private static int FindLivingEnemyTarget(GSD2::BattleManager manager, GSD2::BattleParty playerParty)
    {
        int playerCount = playerParty != null ? playerParty.Count : 0;

        // First check if vanilla omakase_window already assigned a valid enemy target to another party member
        if (playerParty != null)
        {
            for (int i = 0; i < playerCount; i++)
            {
                var member = playerParty[i];
                if (member != null && member.c_mokuhyo >= playerCount)
                    return member.c_mokuhyo;
            }
        }

        // Otherwise scan EnemyParty for the first living targetable monster
        var enemyParty = manager?.EnemyParty;
        if (enemyParty != null)
        {
            for (int i = 0; i < enemyParty.Count; i++)
            {
                var enemy = enemyParty[i];
                if (enemy != null && enemy.dead_flg == 0 && enemy.hp > 0 && enemy.chara_no >= playerCount)
                    return enemy.chara_no;
            }

            for (int i = 0; i < enemyParty.Count; i++)
            {
                var enemy = enemyParty[i];
                if (enemy != null && enemy.chara_no >= playerCount)
                    return enemy.chara_no;
            }
        }

        return -1;
    }

    public static void Initialize(Harmony harmony)
    {
        try
        {
            if (Plugin.Config.DetailedLogs.Value)
                Plugin.Log.LogInfo("[MemoryAutoBattlePatch] Initializing Memory Auto-Battle for Suikoden 1 & 2...");
            harmony.PatchAll(typeof(MemoryAutoBattlePatch));
            harmony.PatchAll(typeof(S1MemoryAutoBattleHooks));
            SceneManager.sceneLoaded += (UnityEngine.Events.UnityAction<Scene, LoadSceneMode>)OnSceneLoaded;
            IsLoaded = true;
            if (Plugin.Config.DetailedLogs.Value)
                Plugin.Log.LogInfo("[MemoryAutoBattlePatch] Initialized Memory Auto-Battle successfully.");
        }
        catch (Exception ex)
        {
            Plugin.Log.LogError($"[MemoryAutoBattlePatch] Failed to initialize: {ex}");
        }
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (scene.name == "Title" || scene.name == "MainMenu")
        {
            ResetMemory();
        }
    }

    public static void ResetMemory()
    {
        _rememberedActions.Clear();
        _isAutoBattle = false;
        _isReplayingOmakase = false;
        _turnRecorded = false;

        _s1RememberedActions.Clear();
        _s1IsAutoBattle = false;
        _s1TurnRecorded = false;
    }

    /// <summary>
    /// When character selects a magic/rune command programmatically, track it immediately.
    /// </summary>
    [HarmonyPatch(typeof(GSD2::BattlePlayerCharacter), nameof(GSD2::BattlePlayerCharacter.SetUseMagicIDs))]
    [HarmonyPostfix]
    public static void BattlePlayerCharacter_SetUseMagicIDs_Postfix(GSD2::BattlePlayerCharacter __instance, int magicID, int emblemID)
    {
        try
        {
            if (_isReplayingOmakase)
                return;

            if (Plugin.Config == null || !Plugin.Config.EnableMemoryAutoBattle.Value)
                return;

            if (__instance == null)
                return;

            int charaId = GetCharacterId(__instance);
            if (charaId <= 0)
                return;

            _rememberedActions[charaId] = new RememberedAction
            {
                Koudou = 2,
                Item = (sbyte)magicID,
                Monsyo = (sbyte)emblemID
            };

            if (Plugin.Config.DetailedLogs.Value)
                Plugin.Log.LogInfo($"[MemoryAutoBattle] Remembered Rune/Magic for charaId {charaId} (slot {__instance.chara_no}): emblem={emblemID}, magic={magicID}");
        }
        catch (Exception ex)
        {
            Plugin.Log.LogError($"[MemoryAutoBattle:SetUseMagicIDs] Error: {ex}");
        }
    }

    /// <summary>
    /// When the player finishes selecting a Rune/Magic command in the battle UI, remember it immediately.
    /// </summary>
    [HarmonyPatch(typeof(GSD2::BattleManager), "command_magic99")]
    [HarmonyPrefix]
    public static void BattleManager_command_magic99_Prefix(GSD2::BattleManager __instance)
    {
        try
        {
            if (Plugin.Config == null || !Plugin.Config.EnableMemoryAutoBattle.Value)
                return;

            var party = __instance?.PlayerParty;
            if (party == null)
                return;

            var bw = GSD2::BATTLE_WORK.instance;
            if (bw?.window_work == null)
                return;

            int idx = bw.window_work.selected_player;
            if (idx >= 0 && idx < party.Count)
            {
                var charData = party[idx];
                int charaId = GetCharacterId(charData);
                if (charData != null && charaId > 0 && charData.c_koudou == 2)
                {
                    _rememberedActions[charaId] = new RememberedAction
                    {
                        Koudou = 2,
                        Item = charData.c_item,
                        Monsyo = charData.c_monsyo
                    };

                    if (Plugin.Config.DetailedLogs.Value)
                        Plugin.Log.LogInfo($"[MemoryAutoBattle] Remembered Rune/Magic for charaId {charaId} (slot {charData.chara_no}): emblem={charData.c_monsyo}, magic={charData.c_item}");
                }
            }
        }
        catch (Exception ex)
        {
            Plugin.Log.LogError($"[MemoryAutoBattle:command_magic99] Error: {ex}");
        }
    }

    /// <summary>
    /// When the player chooses Defend (Guard) for a character, remember it immediately.
    /// </summary>
    [HarmonyPatch(typeof(GSD2::BattleManager), "command_guard")]
    [HarmonyPostfix]
    public static void BattleManager_command_guard_Postfix(GSD2::BattleManager __instance)
    {
        try
        {
            if (Plugin.Config == null || !Plugin.Config.EnableMemoryAutoBattle.Value)
                return;

            if (__instance == null)
                return;

            var party = __instance.PlayerParty;
            if (party == null)
                return;

            var bw = GSD2::BATTLE_WORK.instance;
            if (bw != null && bw.window_work != null)
            {
                int idx = bw.window_work.selected_player;
                if (idx >= 0 && idx < party.Count)
                {
                    var charData = party[idx];
                    int charaId = GetCharacterId(charData);
                    if (charData != null && charaId > 0 && charData.c_koudou == 1)
                    {
                        _rememberedActions[charaId] = new RememberedAction
                        {
                            Koudou = 1,
                            Item = 0,
                            Monsyo = 0
                        };

                        if (Plugin.Config.DetailedLogs.Value)
                            Plugin.Log.LogInfo($"[MemoryAutoBattle] Remembered Defend for charaId {charaId} (slot {charData.chara_no})");
                        return;
                    }
                }
            }
        }
        catch (Exception ex)
        {
            Plugin.Log.LogError($"[MemoryAutoBattle:command_guard] Error: {ex}");
        }
    }

    /// <summary>
    /// When command entry begins for a new turn, reset auto-battle flags.
    /// </summary>
    [HarmonyPatch(typeof(GSD2::BattleManager), "init_player_command")]
    [HarmonyPrefix]
    public static void BattleManager_init_player_command_Prefix()
    {
        _isAutoBattle = false;
        _turnRecorded = false;
    }

    /// <summary>
    /// Flag auto-battle when Omakase is triggered.
    /// </summary>
    [HarmonyPatch(typeof(GSD2::BattleManager), "omakase_window")]
    [HarmonyPrefix]
    public static void BattleManager_omakase_window_Prefix()
    {
        _isAutoBattle = true;
    }

    /// <summary>
    /// When a manual turn begins execution, record all characters' submitted actions.
    /// </summary>
    [HarmonyPatch(typeof(GSD2::BattleManager), "battle_turn")]
    [HarmonyPrefix]
    public static void BattleManager_battle_turn_Prefix(GSD2::BattleManager __instance)
    {
        try
        {
            if (_turnRecorded)
                return;

            _turnRecorded = true;

            if (Plugin.Config == null || !Plugin.Config.EnableMemoryAutoBattle.Value)
                return;

            if (__instance == null)
                return;

            // If auto-battle is active for this turn, do not overwrite manual memory with auto-battle actions.
            // Checking __instance.IsAuto ensures that if the player selected Auto and then pressed Cancel on the
            // confirmation window (which resets IsAuto = false), their subsequent manual commands ARE recorded.
            if (__instance.IsAuto && _isAutoBattle)
                return;

            var party = __instance.PlayerParty;
            if (party == null)
                return;

            int count = party.Count;
            for (int i = 0; i < count; i++)
            {
                var charData = party[i];
                if (charData == null)
                    continue;

                int charaId = GetCharacterId(charData);
                if (charaId <= 0)
                    continue;

                // 0 = Attack, 1 = Defend, 2 = Magic/Rune
                if (charData.c_koudou == 0)
                {
                    _rememberedActions[charaId] = new RememberedAction
                    {
                        Koudou = 0,
                        Item = 0,
                        Monsyo = 0
                    };
                }
                else if (charData.c_koudou == 1)
                {
                    _rememberedActions[charaId] = new RememberedAction
                    {
                        Koudou = 1,
                        Item = 0,
                        Monsyo = 0
                    };
                }
                else if (charData.c_koudou == 2)
                {
                    _rememberedActions[charaId] = new RememberedAction
                    {
                        Koudou = 2,
                        Item = charData.c_item,
                        Monsyo = charData.c_monsyo
                    };
                }
            }
        }
        catch (Exception ex)
        {
            Plugin.Log.LogError($"[MemoryAutoBattle:battle_turn] Error: {ex}");
        }
    }

    /// <summary>
    /// When Auto-Battle (Omakase) is selected, replay remembered actions.
    /// Vanilla omakase_window has already set c_koudou = 0 (or 1 if out of attack range) and selected enemy targets.
    /// </summary>
    [HarmonyPatch(typeof(GSD2::BattleManager), "omakase_window")]
    [HarmonyPostfix]
    public static void BattleManager_omakase_window_Postfix(GSD2::BattleManager __instance)
    {
        try
        {
            if (Plugin.Config == null || !Plugin.Config.EnableMemoryAutoBattle.Value)
                return;

            if (__instance == null)
                return;

            var party = __instance.PlayerParty;
            if (party == null)
                return;

            int count = party.Count;
            for (int i = 0; i < count; i++)
            {
                try
                {
                    var charData = party[i];
                    if (charData == null)
                        continue;

                    int charaId = GetCharacterId(charData);
                    if (charaId <= 0)
                        continue;

                    if (!_rememberedActions.TryGetValue(charaId, out var action))
                        continue;

                    // If remembered action is Rune / Magic
                    if (action.Koudou == 2)
                    {
                        var bpc = charData.TryCast<GSD2::BattlePlayerCharacter>();
                        if (bpc == null)
                            continue;

                        var varia = bpc.c_varia_dat ?? GSD2::G2_SYS.G2_varia_dat(charaId);
                        if (varia == null || varia.mon_eqp == null || action.Monsyo < 0 || action.Monsyo >= varia.mon_eqp.Length)
                            continue;

                        byte runeId = varia.mon_eqp[action.Monsyo];
                        if (runeId == 0)
                        {
                            if (Plugin.Config.DetailedLogs.Value)
                                Plugin.Log.LogInfo($"[MemoryAutoBattle] CharaId {charaId} (slot {charData.chara_no}) has no rune in slot {action.Monsyo}, falling back.");
                            continue;
                        }

                        // Match native PlayerCalcMagic / SetUseMagicIDs (0x181B7B7F7): look up emblem via G2_data_get(null, 2, runeId).
                        var uniData = GSD2::G2_SYS.G2_data_get(null, 2, runeId);
                        var emblData = uniData?.embl_data;
                        if (emblData == null)
                        {
                            var ovit = GSD2::G2_SYS.Get_ovit_data();
                            emblData = (ovit?.embl_data != null && runeId < ovit.embl_data.Length) ? ovit.embl_data[runeId] : null;
                        }
                        bool isCommandRune = emblData?.info != null && emblData.info.Length > 1 && (emblData.info[1] & 2) != 0;

                        if (isCommandRune)
                        {
                            if (!charData.SpecialCanCheck() || __instance.GetEmblMagicNum(charData.chara_no, runeId) <= 0)
                            {
                                if (Plugin.Config.DetailedLogs.Value)
                                    Plugin.Log.LogInfo($"[MemoryAutoBattle] CharaId {charaId} (slot {charData.chara_no}) cannot use command rune #{runeId}, falling back.");
                                continue;
                            }
                        }
                        else
                        {
                            // Check if character can cast magic (not dead, sleeping, panic, silenced, etc.)
                            if (!charData.MagicCanCheck())
                            {
                                if (Plugin.Config.DetailedLogs.Value)
                                    Plugin.Log.LogInfo($"[MemoryAutoBattle] CharaId {charaId} (slot {charData.chara_no}) cannot cast magic (status), falling back.");
                                continue;
                            }

                            // In GSD2 C_VARIA_DAT.mp[0..3], upper nibble ((mp >> 4) & 0x0F) is Current MP and lower nibble (mp & 0x0F) is Max MP.
                            // Per native BattlePlayerCharacter.PlayerCalcMagic (0x181B77E80), direct magic IDs (c_item >= 4) consume Lv4 MP (mp[3]).
                            int mpSlot = (action.Item >= 0 && action.Item < 4) ? action.Item : 3;
                            if (varia.mp != null && mpSlot < varia.mp.Length)
                            {
                                int curMp = (varia.mp[mpSlot] >> 4) & 0x0F;
                                if (curMp <= 0)
                                {
                                    if (Plugin.Config.DetailedLogs.Value)
                                        Plugin.Log.LogInfo($"[MemoryAutoBattle] CharaId {charaId} (slot {charData.chara_no}) out of MP for spell level {mpSlot + 1}, falling back.");
                                    continue;
                                }
                            }
                        }

                        // Resolve spell target flags so we guarantee a valid c_mokuhyo before calling SetUseMagicIDs.
                        // Per native BattleParty.FindMagicPlayerMokuhyo (0x181A73D10) & SetUseMagicIDs (0x181B7B770),
                        // magi.info[1] & 0x30: 0x10 = Ally target, 0x20 = Enemy target, 0x30 = Self target.
                        byte magicNo = 0;
                        if (action.Item >= 0 && action.Item < 4 && emblData?.magic_no != null && action.Item < emblData.magic_no.Length)
                            magicNo = emblData.magic_no[action.Item];
                        else if (action.Item >= 4)
                            magicNo = (byte)action.Item;

                        var magiData = magicNo > 0 ? GSD2::G2_SYS.G2_magi_data(magicNo) : null;
                        byte targetFlags = (magiData?.info != null && magiData.info.Length > 1) ? magiData.info[1] : (byte)0;
                        int targetMode = targetFlags & 0x30;
                        bool isFriendlyOrSelfTarget = (targetMode == 0x10 || targetMode == 0x30);

                        if (isFriendlyOrSelfTarget)
                        {
                            bpc.c_mokuhyo = (sbyte)bpc.chara_no;
                        }
                        else if (bpc.c_mokuhyo < count)
                        {
                            // Character had no valid enemy target (e.g. Short-range mage in back row set to Defend by vanilla omakase_window)
                            int enemyTarget = FindLivingEnemyTarget(__instance, party);
                            if (enemyTarget < 0)
                                continue;

                            bpc.c_mokuhyo = (sbyte)enemyTarget;
                        }

                        _isReplayingOmakase = true;
                        try
                        {
                            bpc.SetUseMagicIDs(action.Item, action.Monsyo, true);
                        }
                        finally
                        {
                            _isReplayingOmakase = false;
                        }

                        bpc.c_koudou = 2;
                        if (Plugin.Config.DetailedLogs.Value)
                            Plugin.Log.LogInfo($"[MemoryAutoBattle] Replaying Rune/Magic for charaId {charaId} (slot {charData.chara_no}): runeId={runeId}, emblem={action.Monsyo}, magic={action.Item}, magicNo={magicNo}, targetFlags=0x{targetFlags:X2}, ally={isFriendlyOrSelfTarget}, target={bpc.c_mokuhyo}");
                    }
                    else if (action.Koudou == 1)
                    {
                        if (charData.ActionCanCheck())
                        {
                            charData.c_koudou = 1;
                            charData.c_item = 0;
                            charData.c_monsyo = 0;
                            charData.c_mokuhyo = -1;

                            if (Plugin.Config.DetailedLogs.Value)
                                Plugin.Log.LogInfo($"[MemoryAutoBattle] Replaying Defend for charaId {charaId} (slot {charData.chara_no})");
                        }
                    }
                }
                catch (Exception charEx)
                {
                    Plugin.Log.LogError($"[MemoryAutoBattle:omakase_window] Error processing party slot {i}: {charEx}");
                }
            }
        }
        catch (Exception ex)
        {
            Plugin.Log.LogError($"[MemoryAutoBattle:omakase_window] Error: {ex}");
        }
    }

    // =========================================================================
    // Suikoden 1 (GSD1) — BattleBase Memory Auto-Battle
    // =========================================================================

    private static int GetS1CharacterId(GSD1::BATTLE_WORK bw, int slot)
    {
        if (bw?.p_battle_data == null || slot < 0 || slot >= bw.p_battle_data.Length)
            return -1;

        var playerData = bw.p_battle_data[slot].player_data;
        if (playerData == null)
            return -1;

        return playerData.chara_id > 0 ? playerData.chara_id : -1;
    }

    private static int FindS1LivingEnemyTarget(GSD1::BATTLE_WORK bw)
    {
        if (bw?.pm_data == null)
            return -1;

        var winWork = GSD1::BattleBase.window_work;
        if (winWork?.monster_window_data != null && bw.monster_kazu > 0)
        {
            int count = Math.Min(bw.monster_kazu, winWork.monster_window_data.Length);
            for (int i = 0; i < count; i++)
            {
                int slot = winWork.monster_window_data[i];
                if (slot >= 0 && slot < bw.pm_data.Length)
                {
                    var monster = bw.pm_data[slot];
                    if (monster != null && monster.dead_flg == 0)
                        return slot;
                }
            }
        }

        // Fallback: scan monster slots starting after player_kazu
        int start = Math.Max(0, bw.player_kazu);
        for (int i = start; i < bw.pm_data.Length; i++)
        {
            var monster = bw.pm_data[i];
            if (monster != null && monster.dead_flg == 0)
                return i;
        }

        return -1;
    }

    private static bool IsS1ValidLivingEnemySlot(GSD1::BATTLE_WORK bw, int slot)
    {
        if (bw?.pm_data == null || slot < 0 || slot >= bw.pm_data.Length)
            return false;

        var target = bw.pm_data[slot];
        if (target == null || target.dead_flg != 0)
            return false;

        var winWork = GSD1::BattleBase.window_work;
        if (winWork?.monster_window_data != null && bw.monster_kazu > 0)
        {
            int count = Math.Min(bw.monster_kazu, winWork.monster_window_data.Length);
            for (int i = 0; i < count; i++)
            {
                if (winWork.monster_window_data[i] == slot)
                    return true;
            }
        }

        return slot >= bw.player_kazu;
    }

    private static class S1MemoryAutoBattleHooks
    {
        [HarmonyPatch(typeof(GSD1::BattleBase), nameof(GSD1::BattleBase.init_player_command))]
        [HarmonyPrefix]
        public static void InitPlayerCommand_Prefix()
        {
            _s1IsAutoBattle = false;
            _s1TurnRecorded = false;
        }

        [HarmonyPatch(typeof(GSD1::BattleBase), nameof(GSD1::BattleBase.command_magic99))]
        [HarmonyPrefix]
        public static void CommandMagic99_Prefix()
        {
            try
            {
                if (Plugin.Config == null || !Plugin.Config.EnableMemoryAutoBattle.Value)
                    return;

                var bw = GSD1::BattleBase.battle_work;
                var winWork = GSD1::BattleBase.window_work;
                if (bw?.pm_data == null || winWork == null)
                    return;

                int slot = winWork.selected_player;
                if (slot < 0 || slot >= bw.pm_data.Length)
                    return;

                var pm = bw.pm_data[slot];
                int charaId = GetS1CharacterId(bw, slot);
                if (pm != null && charaId > 0 && pm.c_koudou == 2)
                {
                    _s1RememberedActions[charaId] = new S1RememberedAction
                    {
                        Koudou = 2,
                        Item = pm.c_item
                    };

                    if (Plugin.Config.DetailedLogs.Value)
                        Plugin.Log.LogInfo($"[MemoryAutoBattle:S1] Remembered Magic/Rune for charaId {charaId} (slot {slot}): item={pm.c_item}");
                }
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"[MemoryAutoBattle:S1:command_magic99] Error: {ex}");
            }
        }

        [HarmonyPatch(typeof(GSD1::BattleBase), nameof(GSD1::BattleBase.g1_battle_turn))]
        [HarmonyPrefix]
        public static void BattleTurn_Prefix()
        {
            try
            {
                if (_s1TurnRecorded)
                    return;

                _s1TurnRecorded = true;

                if (Plugin.Config == null || !Plugin.Config.EnableMemoryAutoBattle.Value)
                    return;

                var bw = GSD1::BattleBase.battle_work;
                if (bw?.pm_data == null || bw.p_battle_data == null)
                    return;

                // Do not overwrite manual memory with auto-battle commands.
                if (bw.is_auto && _s1IsAutoBattle)
                    return;

                int count = Math.Min(bw.player_kazu, bw.p_battle_data.Length);
                var winWork = GSD1::BattleBase.window_work;
                for (int i = 0; i < count; i++)
                {
                    int slot = (winWork?.player_window_data != null && i < winWork.player_window_data.Length)
                        ? winWork.player_window_data[i]
                        : i;

                    if (slot < 0 || slot >= bw.pm_data.Length)
                        continue;

                    var pm = bw.pm_data[slot];
                    if (pm == null)
                        continue;

                    int charaId = GetS1CharacterId(bw, slot);
                    if (charaId <= 0)
                        continue;

                    if (pm.c_koudou == 0)
                    {
                        _s1RememberedActions[charaId] = new S1RememberedAction { Koudou = 0, Item = 0 };
                    }
                    else if (pm.c_koudou == 1)
                    {
                        _s1RememberedActions[charaId] = new S1RememberedAction { Koudou = 1, Item = 0 };
                    }
                    else if (pm.c_koudou == 2)
                    {
                        _s1RememberedActions[charaId] = new S1RememberedAction { Koudou = 2, Item = pm.c_item };
                    }
                }
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"[MemoryAutoBattle:S1:g1_battle_turn] Error: {ex}");
            }
        }

        [HarmonyPatch(typeof(GSD1::BattleBase), nameof(GSD1::BattleBase.omakase_window))]
        [HarmonyPrefix]
        public static void OmakaseWindow_Prefix()
        {
            _s1IsAutoBattle = true;
        }

        [HarmonyPatch(typeof(GSD1::BattleBase), nameof(GSD1::BattleBase.omakase_window))]
        [HarmonyPostfix]
        public static void OmakaseWindow_Postfix()
        {
            try
            {
                if (Plugin.Config == null || !Plugin.Config.EnableMemoryAutoBattle.Value)
                    return;

                var bw = GSD1::BattleBase.battle_work;
                var winWork = GSD1::BattleBase.window_work;
                if (bw?.pm_data == null || bw.p_battle_data == null || winWork?.player_window_data == null)
                    return;

                var monsyoTable = GSD1::G_monsyo_c_data.monsyo_data_table;
                var magicTable = GSD1::BattleBase.magic_data_table;

                int count = Math.Min(bw.player_kazu, winWork.player_window_data.Length);
                for (int i = 0; i < count; i++)
                {
                    try
                    {
                        int slot = winWork.player_window_data[i];
                        if (slot < 0 || slot >= bw.pm_data.Length || slot >= bw.p_battle_data.Length)
                            continue;

                        var pm = bw.pm_data[slot];
                        if (pm == null || pm.dead_flg != 0)
                            continue;

                        // In GSD1 BattleBase.omakase_window, status bits 0x20 and 0x40 force Defend.
                        if ((pm.status & 0x60) != 0)
                            continue;

                        int charaId = GetS1CharacterId(bw, slot);
                        if (charaId <= 0)
                            continue;

                        if (!_s1RememberedActions.TryGetValue(charaId, out var action))
                            continue;

                        if (action.Koudou == 1)
                        {
                            pm.c_koudou = 1;
                            pm.c_item = 0;
                            pm.c_mokuhyo = 0;

                            if (Plugin.Config.DetailedLogs.Value)
                                Plugin.Log.LogInfo($"[MemoryAutoBattle:S1] Replaying Defend for charaId {charaId} (slot {slot})");
                            continue;
                        }

                        if (action.Koudou != 2)
                            continue;

                        var playerBase = bw.p_battle_data[slot].player_data?.player_base;
                        byte monsyoId = playerBase?.monsyo_data != null ? playerBase.monsyo_data.monsyo_id : (byte)0;
                        if (monsyoId == 0 || monsyoTable == null || monsyoId >= monsyoTable.Length)
                            continue;

                        var monsyoData = monsyoTable[monsyoId];
                        if (monsyoData?.magic == null)
                            continue;

                        byte magicNo;
                        if (monsyoData.type == 0)
                        {
                            // Normal magic rune: spell levels are 1-indexed (1..4) in magic[] and magic_point[].
                            int spellLv = action.Item;
                            if (spellLv <= 0 || spellLv > monsyoData.mahou_kazu || spellLv >= monsyoData.magic.Length)
                                continue;

                            if (playerBase.magic_point == null || spellLv >= playerBase.magic_point.Length || playerBase.magic_point[spellLv] == 0)
                            {
                                if (Plugin.Config.DetailedLogs.Value)
                                    Plugin.Log.LogInfo($"[MemoryAutoBattle:S1] CharaId {charaId} (slot {slot}) out of MP for spell level {spellLv}, falling back.");
                                continue;
                            }

                            magicNo = monsyoData.magic[spellLv];
                        }
                        else if (monsyoData.type == 1)
                        {
                            // Command/special rune: no MP cost, entry is magic[0].
                            if (monsyoData.magic.Length == 0)
                                continue;

                            magicNo = monsyoData.magic[0];
                        }
                        else
                        {
                            continue;
                        }

                        var magicData = (magicTable != null && magicNo < magicTable.Length) ? magicTable[magicNo] : null;
                        if (magicData != null && (magicData.type & 2) != 0)
                        {
                            bool isEnemyTarget = (magicData.type & 1) != 0;
                            if (isEnemyTarget)
                            {
                                if (!IsS1ValidLivingEnemySlot(bw, pm.c_mokuhyo))
                                {
                                    int enemySlot = FindS1LivingEnemyTarget(bw);
                                    if (enemySlot < 0)
                                        continue;

                                    pm.c_mokuhyo = (sbyte)enemySlot;
                                }
                            }
                            else
                            {
                                // Friendly / self target
                                pm.c_mokuhyo = (sbyte)slot;
                            }
                        }

                        pm.c_koudou = 2;
                        pm.c_item = action.Item;

                        if (Plugin.Config.DetailedLogs.Value)
                            Plugin.Log.LogInfo($"[MemoryAutoBattle:S1] Replaying Magic/Rune for charaId {charaId} (slot {slot}): monsyo={monsyoId}, item={action.Item}, magicNo={magicNo}, target={pm.c_mokuhyo}");
                    }
                    catch (Exception charEx)
                    {
                        Plugin.Log.LogError($"[MemoryAutoBattle:S1:omakase_window] Error processing party index {i}: {charEx}");
                    }
                }
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"[MemoryAutoBattle:S1:omakase_window] Error: {ex}");
            }
        }
    }
}

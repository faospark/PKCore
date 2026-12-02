extern alias GSD2;

using System;
using System.Collections.Generic;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;

namespace PKCore.Patches;

/// <summary>
/// Adds ending epilogue cards right after Mukumuku (slot 2 of end_dat5 / section 5) for any
/// recruited bonus Squirrel Squad members (Makumaku, Mikumiku, Mekumeku, Mokumoku) in Suikoden II,
/// with the Star of Destiny badge hidden on their cards.
/// </summary>
public static class S2SquirrelEndingCardsPatch
{
    private const int ModeCheckRecruited = 2;
    private const uint EndingTextBase = 3001000000u;
    private const byte FallbackPaletteNo = 0x06;
    private const byte FallbackStarNo = 0x51; // Chikou Star (valid starTable key; badge is hidden on UI)

    private readonly struct SquirrelCardDef
    {
        public readonly byte CharaId;
        public readonly int OfficialNameTextId;
        public readonly int EndingNameOffset;
        public readonly int EndingTextOffset;
        public readonly string DefaultName;

        public SquirrelCardDef(byte charaId, int officialNameTextId, int endingNameOffset, int endingTextOffset, string defaultName)
        {
            CharaId = charaId;
            OfficialNameTextId = officialNameTextId;
            EndingNameOffset = endingNameOffset;
            EndingTextOffset = endingTextOffset;
            DefaultName = defaultName;
        }
    }

    private static readonly SquirrelCardDef[] BonusSquirrels =
    {
        new(0x4B, 76, 900, 901, "Makumaku"),
        new(0x4C, 77, 902, 903, "Mikumiku"),
        new(0x4D, 78, 904, 905, "Mekumeku"),
        new(0x4E, 79, 906, 907, "Mokumoku"),
    };

    private static readonly Dictionary<string, Dictionary<uint, string>> LocalizedEpilogueTexts = new(StringComparer.OrdinalIgnoreCase)
    {
        ["en"] = new()
        {
            [3001000901u] = "Returned to the woods near Two River, where travelers∠still spot a flash of blue cape gliding overhead.",
            [3001000903u] = "Returned to the Greenhill woods, though Klaus still∠swears a pink cape follows him from time to time.",
            [3001000905u] = "Glided back to the canopy near the Matilda border,∠keeping watch over the forest trails below.",
            [3001000907u] = "Settled back among the tall trees of Forest Village,∠sharing acorns with Mukumuku and the rest of the squad."
        },
        ["ja"] = new()
        {
            [3001000901u] = "トゥーリバー近くの森へ戻った。今も旅人が時折、∠頭上を滑空する青いマントの影を見かけるという。",
            [3001000903u] = "グリンヒルの森へ戻ったが、クラウスは今でも∠ピンクのマントが後ろをつけてくる気がしてならないという。",
            [3001000905u] = "マチルダ国境付近の木立へと飛び帰り、∠眼下の森の小道を見守り続けている。",
            [3001000907u] = "森の村の大樹の梢に落ち着き、∠ムクムクや仲間たちと木の実を分け合って暮らしている。"
        },
        ["fr"] = new()
        {
            [3001000901u] = "Retourné dans les bois près de Two River, où les voyageurs∠aperçoivent encore une cape bleue planer au-dessus d'eux.",
            [3001000903u] = "Retourné dans les bois de Greenhill, même si Klaus jure∠qu'une cape rose le suit encore de temps à autre.",
            [3001000905u] = "A plané jusqu'à la canopée près de la frontière de Matilda,∠veillant sur les sentiers forestiers en contrebas.",
            [3001000907u] = "S'est réinstallé dans les grands arbres du Village Forestier,∠partageant des glands avec Mukumuku et toute la bande."
        },
        ["de"] = new()
        {
            [3001000901u] = "Kehrte in die Wälder nahe Two River zurück, wo Reisende∠noch immer einen blauen Umhang vorbeigleiten sehen.",
            [3001000903u] = "Kehrte in den Wald von Greenhill zurück, doch Klaus schwört,∠dass ihm ab und zu noch ein rosa Umhang folgt.",
            [3001000905u] = "Glitt zurück in die Baumkronen nahe der Grenze zu Matilda∠und wacht über die Waldwege darunter.",
            [3001000907u] = "Ließ sich wieder in den hohen Bäumen von Forest Village nieder∠und teilt Eicheln mit Mukumuku und dem Rest der Truppe."
        },
        ["es"] = new()
        {
            [3001000901u] = "Regresó a los bosques cerca de Two River, donde los viajeros∠aún ven pasar una capa azul planeando por lo alto.",
            [3001000903u] = "Regresó al bosque de Greenhill, aunque Klaus aún jura∠que una capa rosa lo sigue de vez en cuando.",
            [3001000905u] = "Planeó de vuelta a las copas junto a la frontera de Matilda,∠vigilando desde arriba los senderos del bosque.",
            [3001000907u] = "Volvió a instalarse entre los altos árboles de Forest Village,∠compartiendo bellotas con Mukumuku y el resto del grupo."
        },
        ["it"] = new()
        {
            [3001000901u] = "Tornò nei boschi vicino a Two River, dove i viaggiatori∠scorgono ancora un mantello blu planare tra le fronde.",
            [3001000903u] = "Tornò nei boschi di Greenhill, anche se Klaus giura ancora∠che un mantello rosa lo segua di tanto in tanto.",
            [3001000905u] = "Planò di nuovo tra le chiome vicino al confine di Matilda,∠vegliando sui sentieri del bosco sottostanti.",
            [3001000907u] = "Si sistemò tra gli alti alberi di Forest Village, condividendo∠ghiande con Mukumuku e il resto della squadra."
        },
        ["ko"] = new()
        {
            [3001000901u] = "투리버 근처의 숲으로 돌아갔다. 지금도 여행자들이∠머리 위를 스쳐 가는 파란 망토를 목격하곤 한다.",
            [3001000903u] = "그린힐 숲으로 돌아갔지만, 클라우스는 지금도 가끔∠분홍 망토가 뒤를 따라온다고 굳게 믿고 있다.",
            [3001000905u] = "마틸다 국경 근처의 숲속 나뭇가지로 날아 돌아가∠아래로 이어진 숲길을 조용히 지켜보고 있다.",
            [3001000907u] = "숲의 마을 큰 나무 위에 다시 자리 잡아∠무쿠무쿠와 동료들과 함께 도토리를 나누며 지낸다."
        },
        ["zh-TW"] = new()
        {
            [3001000901u] = "回到了圖里巴附近的森林，至今仍有旅人會看見∠一抹藍色披風從頭頂滑翔而過。",
            [3001000903u] = "回到了格林希爾的森林，不過克勞斯至今仍堅稱∠偶爾會有件粉紅披風跟在自己身後。",
            [3001000905u] = "滑翔回到了瑪蒂爾達邊境附近的樹冠之間，∠靜靜守望著下方的林間小徑。",
            [3001000907u] = "重新在森林之村的大樹間安頓下來，∠與穆庫穆庫以及夥伴們一同分享橡實。"
        },
        ["zh-CN"] = new()
        {
            [3001000901u] = "回到了图里巴附近的森林，至今仍有旅人会看见∠一抹蓝色披风从头顶滑翔而过。",
            [3001000903u] = "回到了格林希尔的森林，不过克劳斯至今仍坚称∠偶尔会有件粉红披风跟在自己身后。",
            [3001000905u] = "滑翔回到了玛蒂尔达边境附近的树冠之间，∠静静守望着下方的林间小径。",
            [3001000907u] = "重新在森林之村的大树间安顿下来，∠与穆库穆库以及伙伴们一同分享橡实。"
        }
    };

    private static byte _vanillaEndDat5Max = 14;
    private static bool _capturedVanillaMax;
    private static int _activeSquirrelCount;
    private static int _squirrelBaseIndex;
    private static bool _currentCardIsBonusSquirrel;
    private static readonly Dictionary<IntPtr, (bool spriteActive, bool textActive)> _originalStarState = new();
    private static readonly HashSet<IntPtr> _hiddenStarBoards = new();

    [ThreadStatic]
    private static bool _resolvingOfficialName;

    public static bool IsEnabled => Plugin.Config?.EnableSquirrelSquadEndingCards?.Value == true;

    public static void Initialize(Harmony harmony)
    {
        harmony.PatchAll(typeof(IdpInitEndDat5Patch));
        harmony.PatchAll(typeof(GetCharaNoPatch));
        harmony.PatchAll(typeof(StringBoardInitHdPatch));
        harmony.PatchAll(typeof(SetInfoPatch));
        harmony.PatchAll(typeof(AfterLifeDestroyPatch));
        harmony.PatchAll(typeof(GetSystemTextPatch));
        harmony.PatchAll(typeof(GetSystemTextExPatch));
    }

    private static bool IsBonusSquirrelCharaId(byte charaId)
    {
        for (int i = 0; i < BonusSquirrels.Length; i++)
        {
            if (BonusSquirrels[i].CharaId == charaId)
                return true;
        }
        return false;
    }

    private static string ResolveActiveLanguageCode()
    {
        try
        {
            return TextMasterData.CurrentLanguage switch
            {
                TextMasterData.Lang.Japanese => "ja",
                TextMasterData.Lang.French => "fr",
                TextMasterData.Lang.German => "de",
                TextMasterData.Lang.Spanish => "es",
                TextMasterData.Lang.Italian => "it",
                TextMasterData.Lang.ChineseZhHant => "zh-TW",
                TextMasterData.Lang.ChineseZhHans => "zh-CN",
                TextMasterData.Lang.English => "en",
                _ => LanguageSelectionPatch.ActiveLanguageCode
            };
        }
        catch
        {
            LanguageSelectionPatch.EnsureLanguageDetected();
            return LanguageSelectionPatch.ActiveLanguageCode;
        }
    }

    private static void ResetStateAndMax()
    {
        var maxArr = GSD2::af_disp.chara_no_max;
        if (_capturedVanillaMax && maxArr != null && maxArr.Length > 5)
            maxArr[5] = _vanillaEndDat5Max;

        _activeSquirrelCount = 0;
        _squirrelBaseIndex = 0;
        _currentCardIsBonusSquirrel = false;
    }

    private static void ApplyStarVisibility(UISystemEDChara.RootInfo info, bool hide)
    {
        if (info == null) return;

        if (!_originalStarState.TryGetValue(info.Pointer, out var orig))
        {
            bool spriteActive = info.StartNameSprite != null && info.StartNameSprite.gameObject != null && info.StartNameSprite.gameObject.activeSelf;
            bool textActive = info.StarNameText != null && info.StarNameText.gameObject != null && info.StarNameText.gameObject.activeSelf;
            orig = (spriteActive, textActive);
            _originalStarState[info.Pointer] = orig;
        }

        if (hide)
        {
            if (info.StartNameSprite != null)
            {
                info.StartNameSprite.enabled = false;
                if (info.StartNameSprite.gameObject != null)
                    info.StartNameSprite.gameObject.SetActive(false);
            }
            if (info.StarNameText != null && info.StarNameText.gameObject != null)
                info.StarNameText.gameObject.SetActive(false);
        }
        else
        {
            if (info.StartNameSprite != null)
            {
                info.StartNameSprite.enabled = true;
                if (info.StartNameSprite.gameObject != null)
                    info.StartNameSprite.gameObject.SetActive(orig.spriteActive);
            }
            if (info.StarNameText != null && info.StarNameText.gameObject != null)
                info.StarNameText.gameObject.SetActive(orig.textActive);
        }
    }

    private static void TryOverrideText(int index, ref string result)
    {
        uint key = unchecked((uint)index);
        if (key < EndingTextBase + 900u || key > EndingTextBase + 907u)
            return;
        if (!IsEnabled || !GameDetection.IsGSD2())
            return;

        int offset = (int)(key - EndingTextBase);
        for (int i = 0; i < BonusSquirrels.Length; i++)
        {
            var s = BonusSquirrels[i];
            if (offset == s.EndingNameOffset)
            {
                if (_resolvingOfficialName)
                    return;

                _resolvingOfficialName = true;
                try
                {
                    string official = TextMasterData.GetSystemText("message", s.OfficialNameTextId);
                    result = !string.IsNullOrEmpty(official) ? official : s.DefaultName;
                }
                catch
                {
                    result = s.DefaultName;
                }
                finally
                {
                    _resolvingOfficialName = false;
                }
                return;
            }

            if (offset == s.EndingTextOffset)
            {
                string lang = ResolveActiveLanguageCode();
                if (string.IsNullOrEmpty(lang) || !LocalizedEpilogueTexts.TryGetValue(lang, out var table))
                    table = LocalizedEpilogueTexts["en"];

                if (table.TryGetValue(key, out string epilogue))
                    result = epilogue;
                return;
            }
        }
    }

    // =========================================================================
    // 1. Expand disk.end_data_5 (assigned to disk.end_data_p) with recruited squirrels
    // =========================================================================
    [HarmonyPatch(typeof(GSD2::end_dat5), nameof(GSD2::end_dat5.idp_init_end_dat5))]
    private static class IdpInitEndDat5Patch
    {
        [HarmonyPostfix]
        public static void Postfix()
        {
            try
            {
                var maxArr = GSD2::af_disp.chara_no_max;
                if (!_capturedVanillaMax && maxArr != null && maxArr.Length > 5)
                {
                    _vanillaEndDat5Max = maxArr[5];
                    _capturedVanillaMax = true;
                }

                ResetStateAndMax();

                if (!IsEnabled || !GameDetection.IsGSD2())
                    return;

                var recruited = new List<SquirrelCardDef>(BonusSquirrels.Length);
                for (int i = 0; i < BonusSquirrels.Length; i++)
                {
                    var s = BonusSquirrels[i];
                    if (GSD2::G2_SYS.G2_cha_flag(ModeCheckRecruited, s.CharaId) != 0)
                        recruited.Add(s);
                }

                if (recruited.Count == 0)
                    return;

                var endData = GSD2::disk.end_data_p;
                var orig = endData?.personal;
                if (orig == null)
                    return;

                int k = recruited.Count;
                var expanded = new Il2CppReferenceArray<GSD2::ending_h.EndingPersonalDataType>(orig.Length + k);
                for (int i = 0; i < orig.Length; i++)
                    expanded[i] = orig[i];

                for (int i = 0; i < k; i++)
                {
                    var s = recruited[i];
                    var entry = new GSD2::ending_h.EndingPersonalDataType(
                        0,
                        FallbackPaletteNo,
                        FallbackStarNo,
                        s.CharaId,
                        s.EndingNameOffset,
                        null
                    );

                    if (entry.text == null || entry.text.Length < 2)
                        entry.text = new Il2CppStructArray<int>(2);
                    entry.text[0] = s.EndingTextOffset;
                    entry.text[1] = s.EndingTextOffset;

                    expanded[orig.Length + i] = entry;
                }

                endData.personal = expanded;

                if (maxArr != null && maxArr.Length > 5)
                    maxArr[5] = (byte)(_vanillaEndDat5Max + k);

                _activeSquirrelCount = k;
                _squirrelBaseIndex = orig.Length;

                Plugin.Log.LogInfo($"[S2SquirrelEndingCards] Injected {k} bonus Squirrel Squad ending card(s) after Mukumuku (chara_no_max[5] = {_vanillaEndDat5Max + k}).");
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"[S2SquirrelEndingCards] Error in IdpInitEndDat5Patch: {ex}");
            }
        }
    }

    // =========================================================================
    // 2. Place bonus squirrels right after Mukumuku (slot 2) while preserving LC slots
    // =========================================================================
    [HarmonyPatch(typeof(GSD2::af_disp), nameof(GSD2::af_disp.GetCharaNo))]
    private static class GetCharaNoPatch
    {
        [HarmonyPrefix]
        public static bool Prefix(int no, ref int __result)
        {
            if (_activeSquirrelCount <= 0 || !IsEnabled || !GameDetection.IsGSD2())
                return true;

            var ending = GSD2::ending_c.ending;
            if (ending == null || ending.data_no != 5)
                return true;

            if (no <= 2)
                return true;

            if (no < 3 + _activeSquirrelCount)
            {
                __result = _squirrelBaseIndex + (no - 3);
                return false;
            }

            if (no <= _vanillaEndDat5Max + _activeSquirrelCount)
            {
                __result = no - _activeSquirrelCount;
                return false;
            }

            return true;
        }
    }

    // =========================================================================
    // 3. Track whether the current StringBoardInitHD call is a bonus squirrel card
    // =========================================================================
    [HarmonyPatch(typeof(GSD2::af_disp), nameof(GSD2::af_disp.StringBoardInitHD))]
    private static class StringBoardInitHdPatch
    {
        [HarmonyPrefix]
        public static void Prefix(int chara_no)
        {
            _currentCardIsBonusSquirrel = false;
            if (_activeSquirrelCount <= 0 || !IsEnabled || !GameDetection.IsGSD2())
                return;

            try
            {
                var personal = GSD2::disk.end_data_p?.personal;
                if (personal != null && chara_no >= 0 && chara_no < personal.Length && personal[chara_no] != null)
                    _currentCardIsBonusSquirrel = IsBonusSquirrelCharaId(personal[chara_no].chara_id);
            }
            catch
            {
                _currentCardIsBonusSquirrel = false;
            }
        }

        [HarmonyFinalizer]
        public static void Finalizer()
        {
            _currentCardIsBonusSquirrel = false;
        }
    }

    // =========================================================================
    // 4. Hide Star of Destiny badge on bonus squirrel boards and restore for reuse
    // =========================================================================
    [HarmonyPatch(typeof(UISystemEDChara), nameof(UISystemEDChara.SetInfo))]
    private static class SetInfoPatch
    {
        [HarmonyPostfix]
        public static void Postfix(UISystemEDChara __instance)
        {
            if (__instance == null)
                return;

            try
            {
                if (_currentCardIsBonusSquirrel)
                {
                    _hiddenStarBoards.Add(__instance.Pointer);
                    ApplyStarVisibility(__instance.root, true);
                    if (__instance.rootInfo != null)
                    {
                        for (int i = 0; i < __instance.rootInfo.Count; i++)
                            ApplyStarVisibility(__instance.rootInfo[i], true);
                    }
                }
                else if (_hiddenStarBoards.Remove(__instance.Pointer))
                {
                    ApplyStarVisibility(__instance.root, false);
                    if (__instance.rootInfo != null)
                    {
                        for (int i = 0; i < __instance.rootInfo.Count; i++)
                            ApplyStarVisibility(__instance.rootInfo[i], false);
                    }
                }
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"[S2SquirrelEndingCards] Error in SetInfoPatch: {ex}");
            }
        }
    }

    // =========================================================================
    // 5. Clean up state when section 5 finishes
    // =========================================================================
    [HarmonyPatch(typeof(GSD2::af_disp), nameof(GSD2::af_disp.AfterLifeDestroy))]
    private static class AfterLifeDestroyPatch
    {
        [HarmonyPostfix]
        public static void Postfix()
        {
            ResetStateAndMax();
            _hiddenStarBoards.Clear();
            _originalStarState.Clear();
        }
    }

    // =========================================================================
    // 6. Supply localized names and epilogue text for synthetic ending text IDs
    // =========================================================================
    [HarmonyPatch(typeof(TextMasterData), nameof(TextMasterData.GetSystemText))]
    private static class GetSystemTextPatch
    {
        [HarmonyPriority(Priority.Low)]
        [HarmonyPostfix]
        public static void Postfix(string id, int index, ref string __result)
        {
            TryOverrideText(index, ref __result);
        }
    }

    [HarmonyPatch(typeof(TextMasterData), nameof(TextMasterData.GetSystemTextEx))]
    private static class GetSystemTextExPatch
    {
        [HarmonyPriority(Priority.Low)]
        [HarmonyPostfix]
        public static void Postfix(string id, int index, int gsd, ref string __result)
        {
            TryOverrideText(index, ref __result);
        }
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace PKCore.Patches;

/// <summary>
/// Centralized localization helper for PKCore-injected Settings / Settings 2 UI rows.
/// Resolves strings in order:
/// 1. Optional user/translator overrides from PKCore/Config/SettingsUiOverrides.json (via LocalizedOverrideMap).
/// 2. Built-in translations for all 9 game languages (en, ja, fr, de, es, it, ko, zh-TW, zh-CN).
/// 3. English fallback.
/// </summary>
internal static class SettingsUiLocalization
{
    private static bool _loaded = false;
    private static readonly LocalizedOverrideMap _overrides = new();

    private static readonly Dictionary<string, Dictionary<string, string>> BuiltIn = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Launcher"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Launcher",
            ["ja"] = "ランチャー",
            ["fr"] = "Lanceur",
            ["de"] = "Launcher",
            ["es"] = "Lanzador",
            ["it"] = "Launcher",
            ["ko"] = "런처",
            ["zh-TW"] = "啟動畫面",
            ["zh-CN"] = "启动画面",
        },
        ["Launcher.Default"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Default",
            ["ja"] = "デフォルト",
            ["fr"] = "Par défaut",
            ["de"] = "Standard",
            ["es"] = "Predeterminado",
            ["it"] = "Predefinito",
            ["ko"] = "기본값",
            ["zh-TW"] = "預設",
            ["zh-CN"] = "默认",
        },
        ["Launcher.Beta"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Beta",
            ["ja"] = "ベータ",
            ["fr"] = "Bêta",
            ["de"] = "Beta",
            ["es"] = "Beta",
            ["it"] = "Beta",
            ["ko"] = "베타",
            ["zh-TW"] = "測試版",
            ["zh-CN"] = "测试版",
        },
        ["Launcher.PSP"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "PSP",
            ["ja"] = "PSP",
            ["fr"] = "PSP",
            ["de"] = "PSP",
            ["es"] = "PSP",
            ["it"] = "PSP",
            ["ko"] = "PSP",
            ["zh-TW"] = "PSP",
            ["zh-CN"] = "PSP",
        },
        ["Launcher.Description"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Switches between the Default launcher, Beta (unused assets) launcher, and PSP-inspired launcher.",
            ["ja"] = "デフォルト、ベータ（未使用アセット）、PSP風の3種類のランチャーを切り替えます。",
            ["fr"] = "Permet de basculer entre le lanceur par défaut, le lanceur Bêta (ressources inutilisées) et le lanceur de style PSP.",
            ["de"] = "Wechselt zwischen dem Standard-Launcher, dem Beta-Launcher (ungenutzte Assets) und dem PSP-inspirierten Launcher.",
            ["es"] = "Cambia entre el lanzador predeterminado, el lanzador Beta (recursos sin usar) y el lanzador estilo PSP.",
            ["it"] = "Alterna tra il launcher predefinito, il launcher Beta (asset inutilizzati) e il launcher in stile PSP.",
            ["ko"] = "기본 런처, 베타(미사용 에셋) 런처, PSP 스타일 런처 간에 전환합니다.",
            ["zh-TW"] = "在預設啟動畫面、測試版（未使用素材）啟動畫面與 PSP 風格啟動畫面之間切換。",
            ["zh-CN"] = "在默认启动画面、测试版（未使用素材）启动画面与 PSP 风格启动画面之间切换。",
        },
        ["NewGamePlus"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "New Game+",
            ["ja"] = "強くてニューゲーム",
            ["fr"] = "Nouvelle partie+",
            ["de"] = "Neues Spiel+",
            ["es"] = "Nueva partida+",
            ["it"] = "Nuova partita+",
            ["ko"] = "뉴 게임+",
            ["zh-TW"] = "二周目 (New Game+)",
            ["zh-CN"] = "二周目 (New Game+)",
        },
        ["NewGamePlus.Description"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Enables New Game+ on the Suikoden I & II Title Screens when a cleared save exists.",
            ["ja"] = "クリアデータがある場合に幻想水滸伝I・IIのタイトル画面に強くてニューゲームを追加します。",
            ["fr"] = "Active Nouvelle partie+ sur les écrans titres de Suikoden I et II lorsqu'une sauvegarde terminée existe.",
            ["de"] = "Aktiviert Neues Spiel+ im Titelbildschirm von Suikoden I & II, wenn ein abgeschlossener Spielstand existiert.",
            ["es"] = "Activa Nueva partida+ en las pantallas de título de Suikoden I y II si existe una partida completada.",
            ["it"] = "Attiva Nuova partita+ nelle schermate del titolo di Suikoden I e II se esiste un salvataggio completato.",
            ["ko"] = "클리어 데이터가 있을 때 환상수호전 I·II 타이틀 화면에 뉴 게임+를 활성화합니다.",
            ["zh-TW"] = "擁有通關存檔時，在幻想水滸傳 I 與 II 標題畫面啟用 New Game+。",
            ["zh-CN"] = "拥有通关存档时，在幻想水浒传 I 与 II 标题画面启用 New Game+。",
        },
        ["SpriteMode"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "PK Sprite",
            ["ja"] = "PK スプライト",
            ["fr"] = "PK Sprite",
            ["de"] = "PK-Sprite",
            ["es"] = "PK Sprite",
            ["it"] = "PK Sprite",
            ["ko"] = "PK 스프라이트",
            ["zh-TW"] = "PK 精靈",
            ["zh-CN"] = "PK 精灵",
        },
        ["SpriteMode.Smooth"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "On",
            ["ja"] = "オン",
            ["fr"] = "Activé",
            ["de"] = "Ein",
            ["es"] = "Sí",
            ["it"] = "Attivo",
            ["ko"] = "켜기",
            ["zh-TW"] = "開啟",
            ["zh-CN"] = "开启",
        },
        ["SpriteMode.Pixel"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Off",
            ["ja"] = "オフ",
            ["fr"] = "Désactivé",
            ["de"] = "Aus",
            ["es"] = "No",
            ["it"] = "Disattivo",
            ["ko"] = "끄기",
            ["zh-TW"] = "關閉",
            ["zh-CN"] = "关闭",
        },
        ["SpriteMode.Description"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Turns Project Kyaro HD sprites (filtering + SMAA) On or Off. Automatically turns Off when a Sprite Upscaler is selected.",
            ["ja"] = "Project Kyaroのスムーススプライト（HD＋フィルタ＋SMAA）とオリジナルのピクセルスプライトを切り替えます。",
            ["fr"] = "Bascule entre les sprites lisses Project Kyaro (HD + filtrage + SMAA) et les sprites pixel d'origine.",
            ["de"] = "Wechselt zwischen glatten Project-Kyaro-Sprites (HD + Filterung + SMAA) und originalen Pixel-Sprites.",
            ["es"] = "Cambia entre los sprites suaves de Project Kyaro (HD + filtrado + SMAA) y los sprites pixelados originales.",
            ["it"] = "Alterna tra gli sprite fluidi di Project Kyaro (HD + filtro + SMAA) e gli sprite pixel originali.",
            ["ko"] = "Project Kyaro 스무스 스프라이트(HD + 필터링 + SMAA)와 원본 픽셀 스프라이트 간에 전환합니다.",
            ["zh-TW"] = "在 Project Kyaro 平滑精靈（HD＋濾鏡＋SMAA）與原始像素精靈之間切換。",
            ["zh-CN"] = "在 Project Kyaro 平滑精灵（HD＋滤镜＋SMAA）与原始像素精灵之间切换。",
        },
        ["SpriteUpscaler"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Sprite Upscaler",
        },
        ["SpriteUpscaler.Off"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Off",
        },
        ["SpriteUpscaler.MMPX"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "MMPX",
        },
        ["SpriteUpscaler.Scale2x"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Scale2x",
        },
        ["SpriteUpscaler.HQ2x"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "HQ2x",
        },
        ["SpriteUpscaler.xBRZ"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "xBRZ",
        },
        ["SpriteUpscaler.SuperEagle"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "SuperEagle",
        },
        ["SpriteUpscaler.SuperXBR"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Super-xBR",
        },
        ["SpriteUpscaler.Eagle2x"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Eagle2x",
        },
        ["SpriteUpscaler.xBR"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "xBR",
        },
        ["SpriteUpscaler.Description"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Applies a runtime 4x C# upscaler to sprite atlases. Automatically disables PK Sprite when active.",
        },
        ["ButtonPrompts"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Button Prompts",
            ["ja"] = "ボタン表示",
            ["fr"] = "Icônes de touches",
            ["de"] = "Tastensymbole",
            ["es"] = "Iconos de botones",
            ["it"] = "Icone dei tasti",
            ["ko"] = "버튼 표시",
            ["zh-TW"] = "按鍵圖示",
            ["zh-CN"] = "按键图标",
        },
        ["ButtonPrompts.Description"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Changes the controller button prompt icons shown in-game.",
            ["ja"] = "ゲーム内に表示されるコントローラーのボタンアイコンを変更します。",
            ["fr"] = "Modifie les icônes de touches de la manette affichées en jeu.",
            ["de"] = "Ändert die im Spiel angezeigten Controller-Tastensymbole.",
            ["es"] = "Cambia los iconos de botones del mando mostrados en el juego.",
            ["it"] = "Cambia le icone dei tasti del controller mostrate nel gioco.",
            ["ko"] = "게임 내에 표시되는 컨트롤러 버튼 아이콘을 변경합니다.",
            ["zh-TW"] = "變更遊戲中顯示的控制器按鍵圖示。",
            ["zh-CN"] = "更改游戏中显示的控制器按键图标。",
        },
        ["SavePointColor"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Save Point Color",
            ["ja"] = "セーブポイントの色",
            ["fr"] = "Couleur du point de sauvegarde",
            ["de"] = "Speicherpunkt-Farbe",
            ["es"] = "Color del punto de guardado",
            ["it"] = "Colore punto di salvataggio",
            ["ko"] = "세이브 포인트 색상",
            ["zh-TW"] = "存檔點顏色",
            ["zh-CN"] = "存档点颜色",
        },
        ["SavePointColor.Description"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Changes the color of save point crystals in the game.",
            ["ja"] = "ゲーム内のセーブポイントの色を変更します。",
            ["fr"] = "Modifie la couleur des cristaux de point de sauvegarde dans le jeu.",
            ["de"] = "Ändert die Farbe der Speicherpunkt-Kristalle im Spiel.",
            ["es"] = "Cambia el color de los cristales de punto de guardado en el juego.",
            ["it"] = "Cambia il colore dei cristalli dei punti di salvataggio nel gioco.",
            ["ko"] = "게임 내 세이브 포인트 크리스탈의 색상을 변경합니다.",
            ["zh-TW"] = "變更遊戲中存檔點水晶的顏色。",
            ["zh-CN"] = "更改游戏中存档点水晶的颜色。",
        },
        ["SavePointGlow"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Save Point Glow",
            ["ja"] = "セーブポイントの発光",
            ["fr"] = "Lueur du point de sauvegarde",
            ["de"] = "Speicherpunkt-Leuchten",
            ["es"] = "Brillo del punto de guardado",
            ["it"] = "Bagliore punto di salvataggio",
            ["ko"] = "세이브 포인트 발광",
            ["zh-TW"] = "存檔點發光效果",
            ["zh-CN"] = "存档点发光效果",
        },
        ["SavePointGlow.Vanilla"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Vanilla",
            ["ja"] = "オリジナル",
            ["fr"] = "Original",
            ["de"] = "Original",
            ["es"] = "Original",
            ["it"] = "Originale",
            ["ko"] = "원본",
            ["zh-TW"] = "原版",
            ["zh-CN"] = "原版",
        },
        ["SavePointGlow.Enhanced"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Enhanced",
            ["ja"] = "強化",
            ["fr"] = "Améliorée",
            ["de"] = "Erweitert",
            ["es"] = "Mejorado",
            ["it"] = "Migliorato",
            ["ko"] = "강화",
            ["zh-TW"] = "強化",
            ["zh-CN"] = "增强",
        },
        ["SavePointGlow.Description"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Sets the save point crystal glow: Enhanced (color-matched pulsing halo), Vanilla (original glow), or Off.",
            ["ja"] = "セーブポイントの発光を設定します：強化（色に連動するパルス光輪）、オリジナル、オフ。",
            ["fr"] = "Définit la lueur du cristal : Améliorée (halo pulsant assorti à la couleur), Originale ou Désactivée.",
            ["de"] = "Legt das Kristall-Leuchten fest: Erweitert (farblich abgestimmter pulsierender Halo), Original oder Aus.",
            ["es"] = "Ajusta el brillo del cristal: Mejorado (halo pulsante del color del cristal), Original o Desactivado.",
            ["it"] = "Imposta il bagliore del cristallo: Migliorato (alone pulsante abbinato al colore), Originale o Off.",
            ["ko"] = "세이브 포인트 발광 설정: 강화(색상 연동 펄스 후광), 원본 또는 꺼짐.",
            ["zh-TW"] = "設定存檔點水晶發光：強化（與水晶顏色同步的脈動光環）、原版或關閉。",
            ["zh-CN"] = "设置存档点水晶发光：增强（与水晶颜色同步的脉动光环）、原版或关闭。",
        },
        ["ScreenshotHotkey"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Screenshot Hotkey",
            ["ja"] = "スクリーンショットキー",
            ["fr"] = "Touche capture d'écran",
            ["de"] = "Screenshot-Taste",
            ["es"] = "Tecla de captura",
            ["it"] = "Tasto screenshot",
            ["ko"] = "스크린샷 단축키",
            ["zh-TW"] = "截圖快捷鍵",
            ["zh-CN"] = "截图快捷键",
        },
        ["ScreenshotHotkey.Description"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Allows taking native PNG screenshots with Numpad Minus (-), saved to Screenshots/.",
            ["ja"] = "テンキーのマイナス（-）でネイティブPNGスクリーンショットを撮影し、Screenshots/に保存します。",
            ["fr"] = "Permet de prendre des captures d'écran PNG natives avec le moins du pavé numérique (-), enregistrées dans Screenshots/.",
            ["de"] = "Ermöglicht native PNG-Screenshots mit Numpad-Minus (-), gespeichert in Screenshots/.",
            ["es"] = "Permite tomar capturas de pantalla PNG nativas con la tecla menos del teclado numérico (-), guardadas en Screenshots/.",
            ["it"] = "Consente di scattare screenshot PNG nativi con il tasto meno del tastierino numerico (-), salvati in Screenshots/.",
            ["ko"] = "숫자 패드 마이너스(-) 키로 네이티브 PNG 스크린샷을 찍어 Screenshots/에 저장합니다.",
            ["zh-TW"] = "允許使用數字鍵盤減號 (-) 拍攝原生 PNG 截圖，並儲存至 Screenshots/。",
            ["zh-CN"] = "允许使用小键盘减号 (-) 拍摄原生 PNG 截图，并保存至 Screenshots/。",
        },
        ["ClassicWindowSet"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Classic Window Set",
            ["ja"] = "クラシックウィンドウセット",
            ["fr"] = "Fenêtre classique",
            ["de"] = "Klassisches Fensterdesign",
            ["es"] = "Ventana clásica",
            ["it"] = "Finestra classica",
            ["ko"] = "클래식 윈도우 세트",
            ["zh-TW"] = "經典視窗樣式",
            ["zh-CN"] = "经典窗口样式",
        },
        ["ClassicWindowSet.Description"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Replaces the modern default window with the classic one.",
            ["ja"] = "モダンなデフォルトウィンドウをクラシック版に置き換えます。",
            ["fr"] = "Remplace la fenêtre moderne par défaut par la fenêtre classique.",
            ["de"] = "Ersetzt das moderne Standardfenster durch das klassische Fenster.",
            ["es"] = "Reemplaza la ventana moderna predeterminada por la clásica.",
            ["it"] = "Sostituisce la finestra moderna predefinita con quella classica.",
            ["ko"] = "기본 모던 윈도우를 클래식 윈도우로 대체합니다.",
            ["zh-TW"] = "將現代預設視窗替換為經典樣式視窗。",
            ["zh-CN"] = "将现代默认窗口替换为经典样式窗口。",
        },
        ["WorldMapClouds"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "World Map Clouds",
            ["ja"] = "ワールドマップの雲",
            ["fr"] = "Nuages de la carte du monde",
            ["de"] = "Weltkarten-Wolken",
            ["es"] = "Nubes del mapa del mundo",
            ["it"] = "Nuvole mappa del mondo",
            ["ko"] = "월드맵 구름",
            ["zh-TW"] = "世界地圖雲層",
            ["zh-CN"] = "世界地图云层",
        },
        ["WorldMapClouds.Description"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Toggles cloud effects on the world map on or off.",
            ["ja"] = "ワールドマップ上の雲エフェクトを切り替えます。",
            ["fr"] = "Active ou désactive les effets de nuages sur la carte du monde.",
            ["de"] = "Schaltet die Wolkeneffekte auf der Weltkarte ein oder aus.",
            ["es"] = "Activa o desactiva los efectos de nubes en el mapa del mundo.",
            ["it"] = "Attiva o disattiva gli effetti delle nuvole sulla mappa del mondo.",
            ["ko"] = "월드맵의 구름 효과를 켜거나 끕니다.",
            ["zh-TW"] = "開啟或關閉世界地圖上的雲層效果。",
            ["zh-CN"] = "开启或关闭世界地图上的云层效果。",
        },
        ["WorldMapSunrays"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "World Map Sunrays",
            ["ja"] = "ワールドマップの陽光",
            ["fr"] = "Rayons du soleil (carte)",
            ["de"] = "Weltkarten-Sonnenstrahlen",
            ["es"] = "Rayos de sol del mapa",
            ["it"] = "Raggi solari mappa del mondo",
            ["ko"] = "월드맵 햇살",
            ["zh-TW"] = "世界地圖陽光",
            ["zh-CN"] = "世界地图阳光",
        },
        ["WorldMapSunrays.Description"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Toggles sunray glow effects on the world map on or off.",
            ["ja"] = "ワールドマップ上の陽光エフェクトを切り替えます。",
            ["fr"] = "Active ou désactive les effets de rayons du soleil sur la carte du monde.",
            ["de"] = "Schaltet die Sonnenstrahlen-Effekte auf der Weltkarte ein oder aus.",
            ["es"] = "Activa o desactiva los efectos de rayos de sol en el mapa del mundo.",
            ["it"] = "Attiva o disattiva gli effetti dei raggi solari sulla mappa del mondo.",
            ["ko"] = "월드맵의 햇살 빛 효과를 켜거나 끕니다.",
            ["zh-TW"] = "開啟或關閉世界地圖上的陽光光暈效果。",
            ["zh-CN"] = "开启或关闭世界地图上的阳光光晕效果。",
        },
        ["ColoredIntro"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Colored Intro",
            ["ja"] = "イントロのカラー化",
            ["fr"] = "Intro en couleur",
            ["de"] = "Farbiges Intro",
            ["es"] = "Intro en color",
            ["it"] = "Intro a colori",
            ["ko"] = "인트로 컬러화",
            ["zh-TW"] = "彩色片頭",
            ["zh-CN"] = "彩色片头",
        },
        ["ColoredIntro.Description"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Unlocks the native 108-battle full-color opening intro without modifying shaders.",
            ["ja"] = "108戦達成時のカラー版オープニングをそのまま解放します。",
            ["fr"] = "Débloque l'intro en couleur d'origine des 108 combats sans modifier les shaders.",
            ["de"] = "Schaltet das originale farbige 108-Kämpfe-Intro ohne Shader-Änderungen frei.",
            ["es"] = "Desbloquea la intro en color original de las 108 batallas sin modificar shaders.",
            ["it"] = "Sblocca l'intro a colori originale delle 108 battaglie senza modificare gli shader.",
            ["ko"] = "셰이더를 수정하지 않고 108전투 달성 시의 컬러 인트로를 해금합니다.",
            ["zh-TW"] = "不修改著色器，直接解鎖原生 108 場戰鬥的全彩片頭。",
            ["zh-CN"] = "不修改着色器，直接解锁原生 108 场战斗的全彩片头。",
        },
        ["ColoredFlashbacks"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Colored Flashbacks",
            ["ja"] = "回想シーンのカラー化",
            ["fr"] = "Flashbacks en couleur",
            ["de"] = "Farbige Rückblenden",
            ["es"] = "Recuerdos en color",
            ["it"] = "Flashback a colori",
            ["ko"] = "회상 장면 컬러화",
            ["zh-TW"] = "彩色回憶場景",
            ["zh-CN"] = "彩色回忆场景",
        },
        ["ColoredFlashbacks.Description"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Restores full color to sepia and monotone flashback cutscenes.",
            ["ja"] = "セピア調・モノトーンの回想シーンをフルカラーで表示します。",
            ["fr"] = "Restaure les couleurs d'origine dans les scènes de flashback sépia ou monochromes.",
            ["de"] = "Stellt die volle Farbe in Sepia- und Monochrom-Rückblendenszenen wieder her.",
            ["es"] = "Restaura el color completo en las escenas de recuerdos en sepia o monocromo.",
            ["it"] = "Ripristina i colori completi nelle scene di flashback seppia o monocromatici.",
            ["ko"] = "세피아 및 모노톤 회상 장면을 풀 컬러로 복원합니다.",
            ["zh-TW"] = "將懷舊棕與單色回憶場景還原為全彩顯示。",
            ["zh-CN"] = "将怀旧棕与单色回忆场景还原为全彩显示。",
        },
        ["ColorGradingLut"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "World Map LUT",
            ["ja"] = "ワールドマップ LUT",
            ["fr"] = "LUT carte du monde",
            ["de"] = "Weltkarten-LUT",
            ["es"] = "LUT del mapa del mundo",
            ["it"] = "LUT mappa del mondo",
            ["ko"] = "월드맵 LUT",
            ["zh-TW"] = "世界地圖 LUT",
            ["zh-CN"] = "世界地图 LUT",
        },
        ["ButtonPrompts.AutoOff"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Auto (Off)",
            ["ja"] = "自動 (オフ)",
            ["fr"] = "Auto (Non)",
            ["de"] = "Auto (Aus)",
            ["es"] = "Auto (No)",
            ["it"] = "Auto (No)",
            ["ko"] = "자동 (꺼짐)",
            ["zh-TW"] = "自動（關閉）",
            ["zh-CN"] = "自动（关闭）",
        },
        ["ButtonPrompts.Custom"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Custom",
            ["ja"] = "カスタム",
            ["fr"] = "Personnalisé",
            ["de"] = "Benutzerdefiniert",
            ["es"] = "Personalizado",
            ["it"] = "Personalizzato",
            ["ko"] = "사용자 지정",
            ["zh-TW"] = "自訂",
            ["zh-CN"] = "自定义",
        },
        ["ButtonPrompts.Generic"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Generic",
            ["ja"] = "汎用",
            ["fr"] = "Générique",
            ["de"] = "Standard",
            ["es"] = "Genérico",
            ["it"] = "Generico",
            ["ko"] = "일반",
            ["zh-TW"] = "通用",
            ["zh-CN"] = "通用",
        },
        ["SavePointColor.Default"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Default",
            ["ja"] = "デフォルト",
            ["fr"] = "Par défaut",
            ["de"] = "Standard",
            ["es"] = "Predeterminado",
            ["it"] = "Predefinito",
            ["ko"] = "기본값",
            ["zh-TW"] = "預設",
            ["zh-CN"] = "默认",
        },
        ["SavePointColor.Black"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Black",
            ["ja"] = "ブラック",
            ["fr"] = "Noir",
            ["de"] = "Schwarz",
            ["es"] = "Negro",
            ["it"] = "Nero",
            ["ko"] = "블랙",
            ["zh-TW"] = "黑色",
            ["zh-CN"] = "黑色",
        },
        ["SavePointColor.Blue"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Blue",
            ["ja"] = "ブルー",
            ["fr"] = "Bleu",
            ["de"] = "Blau",
            ["es"] = "Azul",
            ["it"] = "Blu",
            ["ko"] = "블루",
            ["zh-TW"] = "藍色",
            ["zh-CN"] = "蓝色",
        },
        ["SavePointColor.Cyan"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Cyan",
            ["ja"] = "シアン",
            ["fr"] = "Cyan",
            ["de"] = "Cyan",
            ["es"] = "Cian",
            ["it"] = "Ciano",
            ["ko"] = "시안",
            ["zh-TW"] = "青色",
            ["zh-CN"] = "青色",
        },
        ["SavePointColor.Green"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Green",
            ["ja"] = "グリーン",
            ["fr"] = "Vert",
            ["de"] = "Grün",
            ["es"] = "Verde",
            ["it"] = "Verde",
            ["ko"] = "그린",
            ["zh-TW"] = "綠色",
            ["zh-CN"] = "绿色",
        },
        ["SavePointColor.Navy"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Navy",
            ["ja"] = "ネイビー",
            ["fr"] = "Bleu marine",
            ["de"] = "Marineblau",
            ["es"] = "Azul marino",
            ["it"] = "Blu marino",
            ["ko"] = "네이비",
            ["zh-TW"] = "深藍色",
            ["zh-CN"] = "藏青色",
        },
        ["SavePointColor.Pink"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Pink",
            ["ja"] = "ピンク",
            ["fr"] = "Rose",
            ["de"] = "Pink",
            ["es"] = "Rosa",
            ["it"] = "Rosa",
            ["ko"] = "핑크",
            ["zh-TW"] = "粉紅色",
            ["zh-CN"] = "粉色",
        },
        ["SavePointColor.Purple"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Purple",
            ["ja"] = "パープル",
            ["fr"] = "Violet",
            ["de"] = "Lila",
            ["es"] = "Morado",
            ["it"] = "Viola",
            ["ko"] = "퍼플",
            ["zh-TW"] = "紫色",
            ["zh-CN"] = "紫色",
        },
        ["SavePointColor.Red"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Red",
            ["ja"] = "レッド",
            ["fr"] = "Rouge",
            ["de"] = "Rot",
            ["es"] = "Rojo",
            ["it"] = "Rosso",
            ["ko"] = "레드",
            ["zh-TW"] = "紅色",
            ["zh-CN"] = "红色",
        },
        ["SavePointColor.White"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "White",
            ["ja"] = "ホワイト",
            ["fr"] = "Blanc",
            ["de"] = "Weiß",
            ["es"] = "Blanco",
            ["it"] = "Bianco",
            ["ko"] = "화이트",
            ["zh-TW"] = "白色",
            ["zh-CN"] = "白色",
        },
        ["SavePointColor.Yellow"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Yellow",
            ["ja"] = "イエロー",
            ["fr"] = "Jaune",
            ["de"] = "Gelb",
            ["es"] = "Amarillo",
            ["it"] = "Giallo",
            ["ko"] = "옐로우",
            ["zh-TW"] = "黃色",
            ["zh-CN"] = "黄色",
        },
        ["SavePointColor.Random"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Random",
            ["ja"] = "ランダム",
            ["fr"] = "Aléatoire",
            ["de"] = "Zufällig",
            ["es"] = "Aleatorio",
            ["it"] = "Casuale",
            ["ko"] = "랜덤",
            ["zh-TW"] = "隨機",
            ["zh-CN"] = "随机",
        },
        ["SavePointColor.Continuous"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Continuous",
            ["ja"] = "連続",
            ["fr"] = "Continu",
            ["de"] = "Fortlaufend",
            ["es"] = "Continuo",
            ["it"] = "Continuo",
            ["ko"] = "연속",
            ["zh-TW"] = "連續",
            ["zh-CN"] = "连续",
        },
        ["ColorGradingLut.Description"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Toggles color grading (LUT), which mainly affects world map grass and structures in both games.",
            ["ja"] = "カラーグレーディング（LUT）を切り替えます。主に両作のワールドマップの草地や建物に影響します。",
            ["fr"] = "Active ou désactive l'étalonnage des couleurs (LUT), qui affecte principalement l'herbe et les structures de la carte du monde dans les deux jeux.",
            ["de"] = "Schaltet die Farbkorrektur (LUT) ein oder aus, die hauptsächlich Gras und Bauwerke auf der Weltkarte in beiden Spielen betrifft.",
            ["es"] = "Activa o desactiva la gradación de color (LUT), que afecta principalmente al césped y las estructuras del mapa del mundo en ambos juegos.",
            ["it"] = "Attiva o disattiva la gradazione colore (LUT), che influisce principalmente su erba e strutture della mappa del mondo in entrambi i giochi.",
            ["ko"] = "두 게임 모두에서 주로 월드맵의 잔디와 구조물에 영향을 주는 색상 보정(LUT)을 켜거나 끕니다.",
            ["zh-TW"] = "開啟或關閉色彩分級（LUT），主要影響兩款遊戲中世界地圖的草地與建築物。",
            ["zh-CN"] = "开启或关闭色彩分级（LUT），主要影响两款游戏中世界地图的草地与建筑物。",
        },
        ["LiveMinimap"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Live Minimap",
            ["ja"] = "ライブミニマップ",
            ["fr"] = "Minicarte en direct",
            ["de"] = "Live-Minikarte",
            ["es"] = "Minimapa en vivo",
            ["it"] = "Minimappa live",
            ["ko"] = "실시간 미니맵",
            ["zh-TW"] = "即時小地圖",
            ["zh-CN"] = "实时小地图",
        },
        ["LiveMinimap.Description"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Toggles the live minimap overlay on or off.",
            ["ja"] = "ライブミニマップの表示を切り替えます。",
            ["fr"] = "Active ou désactive l'affichage de la minicarte en direct.",
            ["de"] = "Schaltet die Live-Minikarte ein oder aus.",
            ["es"] = "Activa o desactiva la superposición del minimapa en vivo.",
            ["it"] = "Attiva o disattiva la minimappa live.",
            ["ko"] = "실시간 미니맵 오버레이 표시를 켜거나 끕니다.",
            ["zh-TW"] = "開啟或關閉即時小地圖顯示。",
            ["zh-CN"] = "开启或关闭实时小地图显示。",
        },
        ["On"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "On",
            ["ja"] = "オン",
            ["fr"] = "Activé",
            ["de"] = "Ein",
            ["es"] = "Sí",
            ["it"] = "Sì",
            ["ko"] = "켜기",
            ["zh-TW"] = "開啟",
            ["zh-CN"] = "开启",
        },
        ["Off"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Off",
            ["ja"] = "オフ",
            ["fr"] = "Désactivé",
            ["de"] = "Aus",
            ["es"] = "No",
            ["it"] = "No",
            ["ko"] = "끄기",
            ["zh-TW"] = "關閉",
            ["zh-CN"] = "关闭",
        },
        ["ResolutionScale"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Resolution Scale",
            ["ja"] = "解像度スケール",
            ["fr"] = "Échelle de résolution",
            ["de"] = "Auflösungsskalierung",
            ["es"] = "Escala de resolución",
            ["it"] = "Scala di risoluzione",
            ["ko"] = "해상도 스케일",
            ["zh-TW"] = "解析度縮放",
            ["zh-CN"] = "分辨率缩放",
        },
        ["ResolutionScale.Description"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Adjusts world render resolution scale (50% to 200% in 5% steps) while keeping UI at native resolution.",
            ["ja"] = "UIをネイティブ解像度に保ったまま、ワールドの描画解像度スケールを50%〜200%（5%刻み）で調整します。",
            ["fr"] = "Ajuste l'échelle de résolution du rendu du monde (de 50 % à 200 % par paliers de 5 %) tout en conservant l'interface en résolution native.",
            ["de"] = "Passt die Welt-Renderauflösung (50 % bis 200 % in 5-%-Schritten) an, während die Benutzeroberfläche in nativer Auflösung bleibt.",
            ["es"] = "Ajusta la escala de resolución del mundo (del 50 % al 200 % en pasos del 5 %) manteniendo la interfaz en resolución nativa.",
            ["it"] = "Regola la scala di risoluzione del mondo (dal 50% al 200% con incrementi del 5%) mantenendo l'interfaccia alla risoluzione nativa.",
            ["ko"] = "UI는 기본 해상도로 유지하면서 월드 렌더링 해상도 스케일을 50%~200%(5% 단위)로 조정합니다.",
            ["zh-TW"] = "在保持介面為原生解析度的同時，以 5% 為單位將遊戲世界渲染解析度從 50% 調整至 200%。",
            ["zh-CN"] = "在保持界面为原生分辨率的同时，以 5% 为步进将游戏世界渲染分辨率从 50% 调整至 200%。",
        },
        ["StatsUniteBox"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Stats Unite Box",
            ["ja"] = "ステータス協力攻撃表示",
            ["fr"] = "Encadré Coop. (Stats)",
            ["de"] = "Status-Kombo-Fenster",
            ["es"] = "Panel Unión (Estado)",
            ["it"] = "Riquadro Unione (Stato)",
            ["ko"] = "스테이터스 협력공격 창",
            ["zh-TW"] = "狀態欄協力攻擊視窗",
            ["zh-CN"] = "状态栏协力攻击窗口",
        },
        ["StatsUniteBox.Description"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Shows or hides the Unite attacks info box on the Stats menu.",
            ["ja"] = "ステータス画面の協力攻撃情報ウィンドウの表示・非表示を切り替えます。",
            ["fr"] = "Affiche ou masque l'encadré des attaques de coopération dans le menu Stats.",
            ["de"] = "Zeigt das Info-Fenster für Kombo-Angriffe im Status-Menü an oder blendet es aus.",
            ["es"] = "Muestra u oculta el panel de ataques de unión en el menú de Estado.",
            ["it"] = "Mostra o nasconde il riquadro degli attacchi Unione nel menu Stato.",
            ["ko"] = "스테이터스 메뉴의 협력공격 정보 창을 표시하거나 숨깁니다.",
            ["zh-TW"] = "開啟或關閉狀態選單上的協力攻擊資訊視窗。",
            ["zh-CN"] = "开启或关闭状态菜单上的协力攻击信息窗口。",
        },
        ["RuneAffinitiesBox"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Rune Affinities Box",
            ["ja"] = "紋章適性表示",
            ["fr"] = "Affinités de runes",
            ["de"] = "Runen-Affinitäten-Fenster",
            ["es"] = "Panel Afinidad Runas",
            ["it"] = "Riquadro Affinità Rune",
            ["ko"] = "문장 적성 창",
            ["zh-TW"] = "紋章適性視窗",
            ["zh-CN"] = "纹章适性窗口",
        },
        ["RuneAffinitiesBox.Description"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Shows or hides the Elemental Rune Affinities panel on the Suikoden II Runes menu.",
            ["ja"] = "幻想水滸伝IIの紋章メニューに属性紋章適性パネルを表示・非表示にします。",
            ["fr"] = "Affiche ou masque le panneau des affinités élémentaires des runes dans le menu Runes de Suikoden II.",
            ["de"] = "Zeigt das Elementar-Runen-Affinitäten-Fenster im Runen-Menü von Suikoden II an oder blendet es aus.",
            ["es"] = "Muestra u oculta el panel de afinidades elementales de runas en el menú de Runas de Suikoden II.",
            ["it"] = "Mostra o nasconde il pannello delle affinità elementali delle rune nel menu Rune di Suikoden II.",
            ["ko"] = "환상수호전 II 문장 메뉴의 속성 문장 적성 패널을 표시하거나 숨깁니다.",
            ["zh-TW"] = "開啟或關閉幻想水滸傳 II 紋章選單上的屬性紋章適性面板。",
            ["zh-CN"] = "开启或关闭幻想水浒传 II 纹章菜单上的属性纹章适性面板。",
        },
        ["BattleUITips"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Battle UI Tips",
            ["ja"] = "戦闘UIヒント",
            ["fr"] = "Astuces UI en combat",
            ["de"] = "Kampf-UI-Hinweise",
            ["es"] = "Consejos de UI en combate",
            ["it"] = "Suggerimenti UI in battaglia",
            ["ko"] = "전투 UI 팁",
            ["zh-TW"] = "戰鬥介面提示",
            ["zh-CN"] = "战斗界面提示",
        },
        ["BattleUITips.Description"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Shows or hides the control button tips bar during battles.",
            ["ja"] = "戦闘中の操作ボタンヒントバーの表示・非表示を切り替えます。",
            ["fr"] = "Affiche ou masque la barre d'astuces des commandes pendant les combats.",
            ["de"] = "Zeigt die Tastenhinweis-Leiste während Kämpfen an oder blendet sie aus.",
            ["es"] = "Muestra u oculta la barra de consejos de controles durante los combates.",
            ["it"] = "Mostra o nasconde la barra dei suggerimenti dei comandi durante le battaglie.",
            ["ko"] = "전투 중 조작 버튼 팁 표시줄을 표시하거나 숨깁니다.",
            ["zh-TW"] = "在戰鬥中顯示或隱藏操作按鍵提示列。",
            ["zh-CN"] = "在战斗中显示或隐藏操作按键提示栏。",
        },
        ["BattleCameraZoom"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Battle Camera Zoom",
            ["ja"] = "戦闘カメラズーム",
            ["fr"] = "Zoom caméra de combat",
            ["de"] = "Kampfkamera-Zoom",
            ["es"] = "Zoom de cámara en combate",
            ["it"] = "Zoom telecamera battaglia",
            ["ko"] = "전투 카메라 줌",
            ["zh-TW"] = "戰鬥鏡頭縮放",
            ["zh-CN"] = "战斗镜头缩放",
        },
        ["BattleCameraZoom.Description"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Adjusts battle camera zoom-out (100% to 125% in 5% steps) for a wider view of the battlefield in both games.",
            ["ja"] = "両作の戦闘カメラの引き具合を100%〜125%（5%刻み）で調整し、戦場をより広く見渡せるようにします。",
            ["fr"] = "Ajuste le dézoom de la caméra de combat (de 100 % à 125 % par paliers de 5 %) pour une vue plus large du champ de bataille dans les deux jeux.",
            ["de"] = "Passt den Kampfkamera-Zoom (100 % bis 125 % in 5-%-Schritten) für eine breitere Sicht auf das Schlachtfeld in beiden Spielen an.",
            ["es"] = "Ajusta el alejamiento de la cámara en combate (del 100 % al 125 % en pasos del 5 %) para una vista más amplia del campo de batalla en ambos juegos.",
            ["it"] = "Regola lo zoom indietro della telecamera in battaglia (dal 100% al 125% con incrementi del 5%) per una visuale più ampia del campo di battaglia in entrambi i giochi.",
            ["ko"] = "두 게임 모두에서 전장을 더 넓게 볼 수 있도록 전투 카메라 줌을 100%~125%(5% 단위)로 조정합니다.",
            ["zh-TW"] = "以 5% 為單位將兩款遊戲的戰鬥鏡頭拉遠比例從 100% 調整至 125%，以獲得更寬廣的戰場視野。",
            ["zh-CN"] = "以 5% 为步进将两款游戏的战斗镜头拉远比例从 100% 调整至 125%，以获得更宽广的战场视野。",
        },
        ["ScaledDownMenu"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Scaled-Down Menu",
            ["ja"] = "縮小メニュー",
            ["fr"] = "Menus réduits",
            ["de"] = "Verkleinerte Menüs",
            ["es"] = "Menús reducidos",
            ["it"] = "Menu ridotti",
            ["ko"] = "축소된 메뉴",
            ["zh-TW"] = "縮小選單介面",
            ["zh-CN"] = "缩小菜单界面",
        },
        ["ScaledDownMenu.Description"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Scales down in-game menus to a more compact layout. Takes effect when reopening menus.",
            ["ja"] = "ゲーム内メニューをよりコンパクトなサイズに縮小します。メニューを開き直すと反映されます。",
            ["fr"] = "Réduit la taille des menus en jeu pour un affichage plus compact. Prend effet à la réouverture des menus.",
            ["de"] = "Verkleinert die Spielmenüs für ein kompakteres Layout. Wird beim erneuten Öffnen der Menüs wirksam.",
            ["es"] = "Reduce el tamaño de los menús del juego para un diseño más compacto. Surte efecto al volver a abrir los menús.",
            ["it"] = "Riduce le dimensioni dei menu di gioco per un layout più compatto. Ha effetto alla riapertura dei menu.",
            ["ko"] = "게임 내 메뉴를 더 컴팩트한 크기로 축소합니다. 메뉴를 다시 열 때 적용됩니다.",
            ["zh-TW"] = "將遊戲內選單縮小為更精簡的版面配置。重新開啟選單時生效。",
            ["zh-CN"] = "将游戏内菜单缩小为更紧凑的布局。重新打开菜单时生效。",
        },
        ["BattlePosition"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Battle Position",
            ["ja"] = "戦闘陣形の間隔",
            ["fr"] = "Position en combat",
            ["de"] = "Kampfposition",
            ["es"] = "Posición en combate",
            ["it"] = "Posizione in battaglia",
            ["ko"] = "전투 배치 간격",
            ["zh-TW"] = "戰鬥站位間距",
            ["zh-CN"] = "战斗站位间距",
        },
        ["BattlePosition.Description"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Adjusts party formation spacing in battles for both games. Takes effect in the next battle.",
            ["ja"] = "両作の戦闘におけるパーティ陣形の間隔を調整します。次の戦闘から反映されます。",
            ["fr"] = "Ajuste l'espacement de la formation du groupe en combat dans les deux jeux. Prend effet au combat suivant.",
            ["de"] = "Passt den Abstand der Gruppenformation im Kampf in beiden Spielen an. Wirkt ab dem nächsten Kampf.",
            ["es"] = "Ajusta el espaciado de la formación del grupo en combate en ambos juegos. Surte efecto en el próximo combate.",
            ["it"] = "Regola la spaziatura della formazione del gruppo in battaglia in entrambi i giochi. Ha effetto nella prossima battaglia.",
            ["ko"] = "두 게임 모두에서 전투 시 파티 진형 간격을 조정합니다. 다음 전투부터 적용됩니다.",
            ["zh-TW"] = "調整兩款遊戲中戰鬥時的隊伍站位間距。將於下一場戰鬥生效。",
            ["zh-CN"] = "调整两款游戏中战斗时的队伍站位间距。将在下一场战斗生效。",
        },
        ["BattlePosition.Default"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Default",
            ["ja"] = "デフォルト",
            ["fr"] = "Par défaut",
            ["de"] = "Standard",
            ["es"] = "Predeterminado",
            ["it"] = "Predefinito",
            ["ko"] = "기본값",
            ["zh-TW"] = "預設",
            ["zh-CN"] = "默认",
        },
        ["BattlePosition.Wide"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Wide",
            ["ja"] = "広め",
            ["fr"] = "Large",
            ["de"] = "Breit",
            ["es"] = "Amplio",
            ["it"] = "Ampio",
            ["ko"] = "넓게",
            ["zh-TW"] = "較寬",
            ["zh-CN"] = "较宽",
        },
        ["BattlePosition.Widest"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Widest",
            ["ja"] = "最大",
            ["fr"] = "Très large",
            ["de"] = "Am breitesten",
            ["es"] = "Muy amplio",
            ["it"] = "Massimo",
            ["ko"] = "최대",
            ["zh-TW"] = "最寬",
            ["zh-CN"] = "最宽",
        },
        ["DialogBoxSize"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Dialog Box Size",
            ["ja"] = "メッセージ枠サイズ",
            ["fr"] = "Taille des dialogues",
            ["de"] = "Dialogfenster-Größe",
            ["es"] = "Tamaño de diálogo",
            ["it"] = "Dimensione dialoghi",
            ["ko"] = "대화창 크기",
            ["zh-TW"] = "對話框大小",
            ["zh-CN"] = "对话框大小",
        },
        ["DialogBoxSize.Normal"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Normal",
            ["ja"] = "標準",
            ["fr"] = "Normal",
            ["de"] = "Normal",
            ["es"] = "Normal",
            ["it"] = "Normale",
            ["ko"] = "보통",
            ["zh-TW"] = "標準",
            ["zh-CN"] = "标准",
        },
        ["DialogBoxSize.Compact"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Compact",
            ["ja"] = "コンパクト",
            ["fr"] = "Compact",
            ["de"] = "Kompakt",
            ["es"] = "Compacto",
            ["it"] = "Compatto",
            ["ko"] = "컴팩트",
            ["zh-TW"] = "精簡",
            ["zh-CN"] = "紧凑",
        },
        ["DialogBoxSize.Description"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Switches between Normal (100%) and Compact (80%) dialog box size.",
            ["ja"] = "会話ウィンドウのサイズを標準（100%）とコンパクト（80%）で切り替えます。",
            ["fr"] = "Bascule la taille de la boîte de dialogue entre Normal (100 %) et Compact (80 %).",
            ["de"] = "Wechselt die Größe des Dialogfensters zwischen Normal (100 %) und Kompakt (80 %).",
            ["es"] = "Cambia el tamaño del cuadro de diálogo entre Normal (100%) y Compacto (80%).",
            ["it"] = "Alterna la dimensione della finestra di dialogo tra Normale (100%) e Compatto (80%).",
            ["ko"] = "대화창 크기를 보통(100%)과 컴팩트(80%) 사이에서 전환합니다.",
            ["zh-TW"] = "在標準（100%）與精簡（80%）之間切換對話框大小。",
            ["zh-CN"] = "在标准（100%）与紧凑（80%）之间切换对话框大小。",
        },
        ["AlternativeRun"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Alternative Run",
            ["ja"] = "別ダッシュモーション",
            ["fr"] = "Course alternative",
            ["de"] = "Alternatives Rennen",
            ["es"] = "Carrera alternativa",
            ["it"] = "Corsa alternativa",
            ["ko"] = "대체 달리기 모션",
            ["zh-TW"] = "替換奔跑動作",
            ["zh-CN"] = "替换奔跑动作",
        },
        ["AlternativeRun.Description"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Uses Tir's alternative running animation (works with both Smooth and Pixel sprites).",
            ["ja"] = "主人公の別バージョンのダッシュアニメーションを使用します（スムース・ピクセル両対応）。",
            ["fr"] = "Utilise l'animation de course alternative de Tir (compatible avec les sprites lisses et pixel).",
            ["de"] = "Verwendet Tirs alternative Rennanimation (funktioniert mit glatten und Pixel-Sprites).",
            ["es"] = "Usa la animación de carrera alternativa de Tir (compatible con sprites suaves y de píxeles).",
            ["it"] = "Usa l'animazione di corsa alternativa di Tir (compatibile con sprite fluidi e pixel).",
            ["ko"] = "주인공의 대체 달리기 애니메이션을 사용합니다(부드럽게 및 픽셀 스프라이트 모두 지원).",
            ["zh-TW"] = "使用主角的替換版奔跑動畫（同時支援平滑與像素精靈模式）。",
            ["zh-CN"] = "使用主角的替换版奔跑动画（同时支持平滑与像素精灵模式）。",
        },
        ["CookOffHelper"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Cooking Helper",
            ["ja"] = "料理対決ヘルパー",
            ["fr"] = "Aide au concours de cuisine",
            ["de"] = "Kochduell-Helfer",
            ["es"] = "Asistente de cocina",
            ["it"] = "Aiuto gara di cucina",
            ["ko"] = "요리 대결 도우미",
            ["zh-TW"] = "料理對決助手",
            ["zh-CN"] = "料理对决助手",
        },
        ["CookOffHelper.Description"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Displays real-time scoring predictions and optimal menu recommendations during cook-off battles.",
            ["ja"] = "料理対決中にリアルタイムの予想スコアと最適なメニューのおすすめを表示します。",
            ["fr"] = "Affiche en temps réel les prédictions de score et les meilleurs plats recommandés pendant les concours de cuisine.",
            ["de"] = "Zeigt während Kochduellen Echtzeit-Punktzahlprognosen und optimale Menüempfehlungen an.",
            ["es"] = "Muestra predicciones de puntuación en tiempo real y recomendaciones de menú óptimas durante los duelos de cocina.",
            ["it"] = "Mostra previsioni del punteggio in tempo reale e i piatti consigliati durante le gare di cucina.",
            ["ko"] = "요리 대결 중 실시간 예상 점수와 최적의 메뉴 추천을 표시합니다.",
            ["zh-TW"] = "在料理對決中即時顯示評分預測與最佳料理菜單推薦。",
            ["zh-CN"] = "在料理对决中实时显示评分预测与最佳料理菜单推荐。",
        },
        ["S1ScaledDownWorldMap"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Scaled-Down World Map",
            ["ja"] = "ワールドマップ縮小",
            ["fr"] = "Carte du monde réduite",
            ["de"] = "Verkleinerte Weltkarte",
            ["es"] = "Mapa del mundo reducido",
            ["it"] = "Mappa del mondo ridotta",
            ["ko"] = "월드맵 축소",
            ["zh-TW"] = "縮小世界地圖",
            ["zh-CN"] = "缩小世界地图",
        },
        ["S1ScaledDownWorldMap.Description"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Scales down the Suikoden I world map UI to 80% for better visibility.",
            ["ja"] = "幻想水滸伝Iのワールドマップ表示を80%に縮小して見やすくします。",
            ["fr"] = "Réduit la carte du monde de Suikoden I à 80 % pour une meilleure lisibilité.",
            ["de"] = "Verkleinert die Weltkarte in Suikoden I auf 80 % für bessere Übersicht.",
            ["es"] = "Reduce el mapa del mundo de Suikoden I al 80 % para una mejor visibilidad.",
            ["it"] = "Riduce la mappa del mondo di Suikoden I all'80% per una migliore visibilità.",
            ["ko"] = "환상수호전 I의 월드맵 UI를 80%로 축소하여 가시성을 높입니다.",
            ["zh-TW"] = "將幻想水滸傳 I 的世界地圖介面縮小至 80%，提升畫面可視性。",
            ["zh-CN"] = "将幻想水浒传 I 的世界地图界面缩小至 80%，提升画面可视性。",
        },
        ["S1ApplePartySwitch"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Apple Party Switch",
            ["ja"] = "アップルのパーティ編成",
            ["fr"] = "Changement d'équipe (Apple)",
            ["de"] = "Gruppenwechsel bei Apple",
            ["es"] = "Cambio de grupo (Apple)",
            ["it"] = "Cambio squadra (Apple)",
            ["ko"] = "애플 파티 편성",
            ["zh-TW"] = "愛普露隊伍編成",
            ["zh-CN"] = "爱普露队伍编成",
        },
        ["S1ApplePartySwitch.Description"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Allows Apple in Toran Castle HQ to open the party-switching menu after her dialogue.",
            ["ja"] = "トラン湖の城でアップルと会話した後にパーティ編成画面を開けるようにします。",
            ["fr"] = "Permet à Apple, au QG du château de Toran, d'ouvrir le menu de changement d'équipe après son dialogue.",
            ["de"] = "Ermöglicht es Apple in der Burg Toran, nach ihrem Dialog das Gruppenwechsel-Menü zu öffnen.",
            ["es"] = "Permite que Apple, en el cuartel del Castillo de Toran, abra el menú de cambio de grupo tras su diálogo.",
            ["it"] = "Permette ad Apple, nel quartier generale del Castello di Toran, di aprire il menu di cambio squadra dopo il suo dialogo.",
            ["ko"] = "토란 호수 성 본거지에서 애플과 대화한 후 파티 편성 메뉴를 열 수 있게 합니다.",
            ["zh-TW"] = "讓托蘭城據點中的愛普露在對話結束後開啟隊伍編成選單。",
            ["zh-CN"] = "让托兰城据点中的爱普露在对话结束后开启队伍编成菜单。",
        },
        ["S1ExtraEventViewer"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Extra Event Viewer",
            ["ja"] = "追加イベントビューアー",
            ["fr"] = "Visionneuse d'événements étendue",
            ["de"] = "Zusätzliche Ereignis-Szenen",
            ["es"] = "Visor de eventos adicional",
            ["it"] = "Visualizzatore eventi extra",
            ["ko"] = "추가 이벤트 뷰어",
            ["zh-TW"] = "額外事件檢視器",
            ["zh-CN"] = "额外事件查看器",
        },
        ["S1ExtraEventViewer.Description"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Adds 8 extra Suikoden I story scenes to the Gallery Event Viewer.",
            ["ja"] = "ギャラリーのイベントビューアーに幻想水滸伝Iのストーリーイベントを8つ追加します。",
            ["fr"] = "Ajoute 8 scènes supplémentaires de Suikoden I à la visionneuse d'événements de la galerie.",
            ["de"] = "Fügt der Ereignis-Galerie 8 zusätzliche Story-Szenen aus Suikoden I hinzu.",
            ["es"] = "Añade 8 escenas adicionales de Suikoden I al visor de eventos de la galería.",
            ["it"] = "Aggiunge 8 scene aggiuntive di Suikoden I al visualizzatore eventi nella galleria.",
            ["ko"] = "갤러리 이벤트 뷰어에 환상수호전 I 스토리 장면 8개를 추가합니다.",
            ["zh-TW"] = "在畫廊事件檢視器中新增 8 個幻想水滸傳 I 劇情事件。",
            ["zh-CN"] = "在画廊事件查看器中新增 8 个幻想水浒传 I 剧情事件。",
        },
        ["S1AdditionalEventEffects"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Additional Event Effects",
            ["ja"] = "追加イベント演出",
            ["fr"] = "Effets d'événements supplémentaires",
            ["de"] = "Zusätzliche Ereigniseffekte",
            ["es"] = "Efectos de eventos adicionales",
            ["it"] = "Effetti eventi aggiuntivi",
            ["ko"] = "추가 이벤트 효과",
            ["zh-TW"] = "額外事件特效",
            ["zh-CN"] = "额外事件特效",
        },
        ["S1AdditionalEventEffects.Description"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Enables enhanced Suikoden I story cutscene visuals and continuous montage BGM.",
            ["ja"] = "幻想水滸伝Iのストーリーイベントの追加演出と決戦前夜モンタージュの連続BGMを有効にします。",
            ["fr"] = "Active les effets visuels améliorés des cinématiques de Suikoden I et la musique continue du montage.",
            ["de"] = "Aktiviert verbesserte Zwischensequenz-Effekte in Suikoden I und durchgehende Montage-BGM.",
            ["es"] = "Activa efectos visuales mejorados en escenas de Suikoden I y música continua en el montaje.",
            ["it"] = "Attiva effetti visivi migliorati per le scene di Suikoden I e la musica continua del montaggio.",
            ["ko"] = "환상수호전 I 스토리 컷신 강화 연출 및 결전 전야 몽타주 연속 BGM을 활성화합니다.",
            ["zh-TW"] = "啟用幻想水滸傳 I 劇情過場強化視覺特效與決戰前夜連續 BGM。",
            ["zh-CN"] = "启用幻想水浒传 I 剧情过场强化视觉特效与决战前夜连续 BGM。",
        },
        ["S1WarDebugBootMenu"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "War Debug Boot Menu (F9)",
            ["ja"] = "戦争デバッグ起動メニュー (F9)",
            ["fr"] = "Menu de débogage des guerres (F9)",
            ["de"] = "Kriegs-Debug-Startmenü (F9)",
            ["es"] = "Menú depuración guerras (F9)",
            ["it"] = "Menu debug battaglie campali (F9)",
            ["ko"] = "전쟁 디버그 부트 메뉴 (F9)",
            ["zh-TW"] = "戰爭偵錯啟動選單 (F9)",
            ["zh-CN"] = "战争调试启动菜单 (F9)",
        },
        ["S1WarDebugBootMenu.Description"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Restores Suikoden I's unused WarDebugBootMenu (9-battle launcher with live HD/Classic toggle). Press F9 to toggle.",
            ["ja"] = "幻想水滸伝Iの未使用WarDebugBootMenuを復元します（HD/Classic切替対応の9戦ランチャー）。F9キーで開閉。",
            ["fr"] = "Restaure le menu inutilisé WarDebugBootMenu de Suikoden I (9 batailles avec bascule HD/Classique). Touche F9.",
            ["de"] = "Stellt Suikoden Is ungenutztes WarDebugBootMenu wieder her (9 Schlachten mit HD/Classic-Umschalter). Taste F9.",
            ["es"] = "Restaura el menú oculto WarDebugBootMenu de Suikoden I (9 batallas con cambio HD/Clásico). Pulsa F9.",
            ["it"] = "Ripristina WarDebugBootMenu inutilizzato di Suikoden I (9 battaglie con switch HD/Classico). Premi F9.",
            ["ko"] = "환상수호전 I의 미사용 WarDebugBootMenu를 복원합니다(HD/Classic 전환 지원 9전 런처). F9 키로 전환.",
            ["zh-TW"] = "還原幻想水滸傳 I 未使用的 WarDebugBootMenu（支援即時 HD/經典 切換的 9 場戰爭啟動器）。按 F9 開關。",
            ["zh-CN"] = "还原幻想水浒传 I 未使用的 WarDebugBootMenu（支持实时 HD/经典 切换的 9 场战争启动器）。按 F9 开关。",
        },
        ["KyaroDebugRunes"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Kyaro Debug Runes (F9)",
            ["ja"] = "キャロ デバッグ紋章 (F9)",
            ["fr"] = "Runes de débogage Kyaro (F9)",
            ["de"] = "Kyaro-Debug-Runen (F9)",
            ["es"] = "Runas depuración Kyaro (F9)",
            ["it"] = "Rune debug Kyaro (F9)",
            ["ko"] = "캬로 디버그 문장 (F9)",
            ["zh-TW"] = "凱洛偵錯紋章 (F9)",
            ["zh-CN"] = "凯洛调试纹章 (F9)",
        },
        ["KyaroDebugRunes.Description"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Restores Kyaro Town's unused developer debug event granting Bright Shield & Black Sword orbs. Press F9 to toggle.",
            ["ja"] = "キャロの町の未使用開発者デバッグイベント（輝く盾・黒き刃の封印球入手）を復元します。F9キーで切替。",
            ["fr"] = "Restaure l'événement de débogage inutilisé de Kyaro offrant les orbes Bouclier brillant et Épée noire. Touche F9.",
            ["de"] = "Stellt das ungenutzte Entwickler-Debug-Event in Kyaro für Glänzender-Schild- & Schwarzes-Schwert-Orbs wieder her. Taste F9.",
            ["es"] = "Restaura el evento oculto de depuración en Kyaro que otorga las runas Escudo Brillante y Espada Negra. Pulsa F9.",
            ["it"] = "Ripristina l'evento debug inutilizzato a Kyaro che dona le rune Scudo Lucente e Spada Nera. Premi F9.",
            ["ko"] = "캬로 마을의 미사용 개발자 디버그 이벤트(빛나는 방패·검은 칼날 봉인구 획득)를 복원합니다. F9 키로 전환.",
            ["zh-TW"] = "還原凱洛鎮未使用的開發者偵錯事件（獲得輝盾與黑刃封印球）。按 F9 切換。",
            ["zh-CN"] = "还原凯洛镇未使用的开发者调试事件（获得辉盾与黑刃封印球）。按 F9 切换。",
        },
        ["ShowBattleMaxHP"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Battle Max HP",
            ["ja"] = "戦闘時最大HP表示",
            ["fr"] = "PV max en combat",
            ["de"] = "Max.-LP im Kampf",
            ["es"] = "PV máx. en combate",
            ["it"] = "PV max in battaglia",
            ["ko"] = "전투 최대 HP 표시",
            ["zh-TW"] = "戰鬥最大 HP 顯示",
            ["zh-CN"] = "战斗最大 HP 显示",
        },
        ["ShowBattleMaxHP.Description"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Displays both current and maximum HP in the battle party window.",
            ["ja"] = "戦闘中のパーティウィンドウに現在HPと最大HPの両方を表示します。",
            ["fr"] = "Affiche les PV actuels et maximum dans la fenêtre de groupe en combat.",
            ["de"] = "Zeigt aktuelle und maximale LP im Kampfgruppenfenster an.",
            ["es"] = "Muestra los PV actuales y máximos en la ventana del grupo durante el combate.",
            ["it"] = "Mostra sia i PV attuali che quelli massimi nella finestra del gruppo in battaglia.",
            ["ko"] = "전투 파티 창에 현재 HP와 최대 HP를 함께 표시합니다.",
            ["zh-TW"] = "在戰鬥隊伍視窗中同時顯示目前 HP 與最大 HP。",
            ["zh-CN"] = "在战斗队伍窗口中同时显示当前 HP 与最大 HP。",
        },
        ["ShowEnemyLevel"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Enemy Level",
            ["ja"] = "敵レベル表示",
            ["fr"] = "Niveau des ennemis",
            ["de"] = "Gegnerstufe",
            ["es"] = "Nivel de enemigos",
            ["it"] = "Livello nemici",
            ["ko"] = "적 레벨 표시",
            ["zh-TW"] = "顯示敵人等級",
            ["zh-CN"] = "显示敌人等级",
        },
        ["ShowEnemyLevel.Description"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Displays enemy levels in the battle target selection window.",
            ["ja"] = "戦闘中のターゲット選択ウィンドウに敵のレベルを表示します。",
            ["fr"] = "Affiche le niveau des ennemis dans la fenêtre de sélection de cible en combat.",
            ["de"] = "Zeigt die Stufe der Gegner im Zielauswahlfenster im Kampf an.",
            ["es"] = "Muestra el nivel de los enemigos en la ventana de selección de objetivo en combate.",
            ["it"] = "Mostra il livello dei nemici nella finestra di selezione bersaglio in battaglia.",
            ["ko"] = "전투 대상 선택 창에 적의 레벨을 표시합니다.",
            ["zh-TW"] = "在戰鬥目標選擇視窗中顯示敵人等級。",
            ["zh-CN"] = "在战斗目标选择窗口中显示敌人等级。",
        },
        ["ShowEnemyHp"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Enemy HP",
            ["ja"] = "敵HP表示",
            ["fr"] = "PV des ennemis",
            ["de"] = "Gegner-LP",
            ["es"] = "PV de enemigos",
            ["it"] = "PV nemici",
            ["ko"] = "적 HP 표시",
            ["zh-TW"] = "顯示敵人 HP",
            ["zh-CN"] = "显示敌人 HP",
        },
        ["ShowEnemyHp.Description"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Displays enemy current and maximum HP in the battle target selection window.",
            ["ja"] = "戦闘中のターゲット選択ウィンドウに敵の現在HPと最大HPを表示します。",
            ["fr"] = "Affiche les PV actuels et maximum des ennemis dans la fenêtre de sélection de cible.",
            ["de"] = "Zeigt aktuelle und maximale LP der Gegner im Zielauswahlfenster an.",
            ["es"] = "Muestra los PV actuales y máximos de los enemigos en la ventana de selección de objetivo.",
            ["it"] = "Mostra i PV attuali e massimi dei nemici nella finestra di selezione bersaglio.",
            ["ko"] = "전투 대상 선택 창에 적의 현재 HP와 최대 HP를 표시합니다.",
            ["zh-TW"] = "在戰鬥目標選擇視窗中顯示敵人的目前 HP 與最大 HP。",
            ["zh-CN"] = "在战斗目标选择窗口中显示敌人的当前 HP 与最大 HP。",
        },
        ["MemoryAutoBattle"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Memory Auto-Battle",
            ["ja"] = "おまかせ行動記憶",
            ["fr"] = "Combat auto mémorisé",
            ["de"] = "Auto-Kampf-Speicher",
            ["es"] = "Combate auto con memoria",
            ["it"] = "Battaglia auto con memoria",
            ["ko"] = "기억형 자동 전투",
            ["zh-TW"] = "記憶自動戰鬥",
            ["zh-CN"] = "记忆自动战斗",
        },
        ["MemoryAutoBattle.Description"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Remembers each character's last manually chosen action and replays it during Auto-Battle.",
            ["ja"] = "各キャラクターが最後に手動選択した行動を記憶し、おまかせ戦闘時に繰り返します。",
            ["fr"] = "Mémorise la dernière action choisie manuellement par chaque personnage et la répète en combat auto.",
            ["de"] = "Merkt sich die zuletzt manuell gewählte Aktion jedes Charakters und wiederholt sie im Auto-Kampf.",
            ["es"] = "Recuerda la última acción elegida manualmente por cada personaje y la repite en combate automático.",
            ["it"] = "Ricorda l'ultima azione scelta manualmente da ogni personaggio e la ripete in battaglia automatica.",
            ["ko"] = "각 캐릭터가 마지막으로 수동 선택한 행동을 기억해 자동 전투 시 반복합니다.",
            ["zh-TW"] = "記住每位角色最後一次手動選擇的行動，並在自動戰鬥時重複執行。",
            ["zh-CN"] = "记住每位角色最后一次手动选择的行动，并在自动战斗时重复执行。",
        },
        ["SmartHealing"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Smart Healing",
            ["ja"] = "スマート回復",
            ["fr"] = "Soin intelligent",
            ["de"] = "Intelligente Heilung",
            ["es"] = "Curación inteligente",
            ["it"] = "Cura intelligente",
            ["ko"] = "스마트 회복",
            ["zh-TW"] = "智慧恢復",
            ["zh-CN"] = "智能恢复",
        },
        ["SmartHealing.Description"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Automatically revives fallen allies, cures poison, and heals wounds after battle using party items.",
            ["ja"] = "戦闘終了後に所持アイテムを使って自動的に蘇生・解毒・HP回復を行います。",
            ["fr"] = "Réanime les alliés, guérit le poison et soigne les blessures automatiquement après le combat.",
            ["de"] = "Belebt gefallene Verbündete wieder, heilt Gift und stellt LP nach dem Kampf automatisch mit Items her.",
            ["es"] = "Revive aliados caídos, cura el veneno y restaura PV automáticamente tras el combate usando objetos.",
            ["it"] = "Rianima gli alleati caduti, cura il veleno e ripristina i PV automaticamente dopo la battaglia.",
            ["ko"] = "전투 후 보유 아이템을 사용해 자동으로 부활, 해독 및 HP 회복을 수행합니다.",
            ["zh-TW"] = "戰鬥結束後自動使用隊伍道具復活陣亡隊友、解毒並恢復 HP。",
            ["zh-CN"] = "战斗结束后自动使用队伍道具复活阵亡队友、解毒并恢复 HP。",
        },
        ["EnhancedSaveWindow"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Enhanced Save Window",
            ["ja"] = "拡張セーブウィンドウ",
            ["fr"] = "Fenêtre de sauvegarde améliorée",
            ["de"] = "Erweitertes Speicherfenster",
            ["es"] = "Ventana de guardado mejorada",
            ["it"] = "Finestra salvataggio migliorata",
            ["ko"] = "확장 저장 창",
            ["zh-TW"] = "強化存檔視窗",
            ["zh-CN"] = "增强存档窗口",
        },
        ["EnhancedSaveWindow.Description"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Enables the enhanced Save/Load screen with classic styling, party portraits, and area screenshots.",
            ["ja"] = "クラシック風レイアウト・パーティ顔アイコン・エリア画像付きの拡張セーブ／ロード画面を有効にします。",
            ["fr"] = "Active l'écran de sauvegarde/chargement amélioré avec style classique, portraits du groupe et aperçus de zone.",
            ["de"] = "Aktiviert das erweiterte Speicher-/Lademenü mit klassischem Stil, Gruppenporträts und Gebietsvorschaubildern.",
            ["es"] = "Activa la pantalla de guardado/carga mejorada con estilo clásico, retratos del grupo y capturas de zona.",
            ["it"] = "Attiva la schermata di salvataggio/caricamento migliorata con stile classico, ritratti del gruppo e anteprime delle aree.",
            ["ko"] = "클래식 스타일, 파티 초상화, 지역 미리보기가 포함된 확장 저장/불러오기 화면을 활성화합니다.",
            ["zh-TW"] = "啟用包含經典風格、隊伍頭像與區域預覽圖的強化存檔／讀檔視窗。",
            ["zh-CN"] = "启用包含经典风格、队伍头像与区域预览图的增强存档/读档窗口。",
        },
        ["LoopCookOffMatches"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Loop Cook-Off Matches",
            ["ja"] = "料理対決ループ",
            ["fr"] = "Rejouer les concours de cuisine",
            ["de"] = "Kochduelle wiederholen",
            ["es"] = "Repetir duelos de cocina",
            ["it"] = "Ripeti gare di cucina",
            ["ko"] = "요리 대결 반복",
            ["zh-TW"] = "循環料理對決",
            ["zh-CN"] = "循环料理对决",
        },
        ["LoopCookOffMatches.Description"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Allows replaying all 12 Hai Yo cook-off battles after completing the questline.",
            ["ja"] = "全12戦の料理対決クリア後に最初から繰り返し再戦できるようにします。",
            ["fr"] = "Permet de rejouer les 12 concours de cuisine de Hai Yo après les avoir terminés.",
            ["de"] = "Ermöglicht das Wiederholen aller 12 Kochduelle von Hai Yo nach Abschluss.",
            ["es"] = "Permite volver a jugar los 12 duelos de cocina de Hai Yo tras completarlos.",
            ["it"] = "Permette di rigiocare tutte e 12 le gare di cucina di Hai Yo dopo il completamento.",
            ["ko"] = "하이 요 요리 대결 12전을 모두 완료한 후 다시 반복 플레이할 수 있게 합니다.",
            ["zh-TW"] = "完成海約全部 12 場料理對決後可重新循環挑戰。",
            ["zh-CN"] = "完成海约全部 12 场料理对决后可重新循环挑战。",
        },
        ["CookOffCooldown"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Cook-Off Cooldown",
            ["ja"] = "料理対決待機時間短縮",
            ["fr"] = "Délai des concours de cuisine",
            ["de"] = "Kochduell-Abklingzeit",
            ["es"] = "Espera de duelos de cocina",
            ["it"] = "Attesa gare di cucina",
            ["ko"] = "요리 대결 대기 시간",
            ["zh-TW"] = "料理對決冷卻",
            ["zh-CN"] = "料理对决冷却",
        },
        ["CookOffCooldown.Instant"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Instant",
            ["ja"] = "即時",
            ["fr"] = "Instantané",
            ["de"] = "Sofort",
            ["es"] = "Instantáneo",
            ["it"] = "Istantaneo",
            ["ko"] = "즉시",
            ["zh-TW"] = "立即",
            ["zh-CN"] = "立即",
        },
        ["CookOffCooldown.MenuBoard"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Menu Board",
            ["ja"] = "メニュー板",
            ["fr"] = "Tableau de menu",
            ["de"] = "Menütafel",
            ["es"] = "Tablero de menú",
            ["it"] = "Lavagna menu",
            ["ko"] = "메뉴판",
            ["zh-TW"] = "菜單板",
            ["zh-CN"] = "菜单板",
        },
        ["CookOffCooldown.Description"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Controls cooldown between Hai Yo cook-off challenges: Off (vanilla), Instant, or Menu Board.",
            ["ja"] = "料理対決の待ち時間を設定します：オフ（原作）、即時、またはメニュー板。",
            ["fr"] = "Règle le délai entre les concours de cuisine : Désactivé, Instantané ou Tableau de menu.",
            ["de"] = "Steuert die Wartezeit zwischen Kochduellen: Aus, Sofort oder Menütafel.",
            ["es"] = "Controla la espera entre duelos de cocina: Desactivado, Instantáneo o Tablero de menú.",
            ["it"] = "Controlla l'attesa tra le gare di cucina: Off, Istantaneo o Lavagna menu.",
            ["ko"] = "요리 대결 사이의 대기 시간을 설정합니다: 꺼짐, 즉시, 또는 메뉴판.",
            ["zh-TW"] = "控制海約料理對決之間的冷卻時間：關閉（原版）、立即或透過菜單板觸發。",
            ["zh-CN"] = "控制海约料理对决之间的冷却时间：关闭（原版）、立即或通过菜单板触发。",
        },
        ["HaiYoAllSeasonings"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Hai Yo All Seasonings",
            ["ja"] = "全調味料アンロック",
            ["fr"] = "Tous les assaisonnements",
            ["de"] = "Alle Gewürze (Hai Yo)",
            ["es"] = "Todos los condimentos",
            ["it"] = "Tutti i condimenti",
            ["ko"] = "하이 요 모든 조미료",
            ["zh-TW"] = "海約全調味料解鎖",
            ["zh-CN"] = "海约全调味料解锁",
        },
        ["HaiYoAllSeasonings.Description"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Unlocks all 5 seasonings in Hai Yo's kitchen without needing trade items in inventory.",
            ["ja"] = "所持品に交易品がなくてもハイ・ヨーの食堂で全5種類の調味料を使用可能にします。",
            ["fr"] = "Débloque les 5 assaisonnements dans la cuisine de Hai Yo sans les avoir dans l'inventaire.",
            ["de"] = "Schaltet alle 5 Gewürze in Hai Yos Küche frei, ohne sie im Inventar zu benötigen.",
            ["es"] = "Desbloquea los 5 condimentos en la cocina de Hai Yo sin tenerlos en el inventario.",
            ["it"] = "Sblocca tutti e 5 i condimenti nella cucina di Hai Yo senza doverli avere nell'inventario.",
            ["ko"] = "인벤토리에 교역품이 없어도 하이 요의 주방에서 5가지 조미료를 모두 사용할 수 있게 합니다.",
            ["zh-TW"] = "在海約廚房中直接解鎖全部 5 種調味料，無需背包持有交易道具。",
            ["zh-CN"] = "在海约厨房中直接解锁全部 5 种调味料，无需背包持有交易道具。",
        },
        ["RopeClimbHoldR1"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Rope Climb: Hold R1 = 6",
            ["ja"] = "綱登り：R1で6固定",
            ["fr"] = "Corde : Maintenir R1 = 6",
            ["de"] = "Seilklettern: R1 = 6",
            ["es"] = "Cuerda: Mantener R1 = 6",
            ["it"] = "Corda: Tieni R1 = 6",
            ["ko"] = "밧줄 타기: R1 유지 = 6",
            ["zh-TW"] = "爬繩：按住 R1 必出 6",
            ["zh-CN"] = "爬绳：按住 R1 必出 6",
        },
        ["RopeClimbHoldR1.Description"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Holding R1 while rolling the die in the Rope Climbing minigame always rolls a 6.",
            ["ja"] = "綱登りミニゲームでR1を押しながらサイコロを振ると必ず6が出ます。",
            ["fr"] = "Maintenir R1 en lançant le dé au mini-jeu d'escalade à la corde donne toujours un 6.",
            ["de"] = "Halte R1 beim Würfeln im Seilklettern-Minispiel gedrückt, um immer eine 6 zu würfeln.",
            ["es"] = "Mantener R1 al lanzar el dado en el minijuego de trepar la cuerda siempre saca un 6.",
            ["it"] = "Tenere premuto R1 mentre si lancia il dado nel minigioco della corda fa uscire sempre 6.",
            ["ko"] = "밧줄 타기 미니게임에서 R1을 누른 채 주사위를 굴리면 항상 6이 나옵니다.",
            ["zh-TW"] = "在爬繩小遊戲中按住 R1 擲骰子必定擲出 6。",
            ["zh-CN"] = "在爬绳小游戏中按住 R1 掷骰子必定掷出 6。",
        },
        ["RopeClimbWinnerTakesAll"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Rope Climb: Winner Takes All",
            ["ja"] = "綱登り：総取りルール",
            ["fr"] = "Corde : Le gagnant prend tout",
            ["de"] = "Seilklettern: Alles-oder-nichts",
            ["es"] = "Cuerda: El ganador se lleva todo",
            ["it"] = "Corda: Chi vince prende tutto",
            ["ko"] = "밧줄 타기: 승자 독식",
            ["zh-TW"] = "爬繩：贏家通吃",
            ["zh-CN"] = "爬绳：赢家通吃",
        },
        ["RopeClimbWinnerTakesAll.Description"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Enables Winner-Takes-All mode in the Rope Climbing minigame.",
            ["ja"] = "綱登りミニゲームで総取りルールを有効にします。",
            ["fr"] = "Active le mode « Le gagnant prend tout » dans le mini-jeu d'escalade à la corde.",
            ["de"] = "Aktiviert den Alles-oder-nichts-Modus im Seilklettern-Minispiel.",
            ["es"] = "Activa el modo «El ganador se lleva todo» en el minijuego de trepar la cuerda.",
            ["it"] = "Attiva la modalità «Chi vince prende tutto» nel minigioco della corda.",
            ["ko"] = "밧줄 타기 미니게임에서 승자 독식 모드를 활성화합니다.",
            ["zh-TW"] = "在爬繩小遊戲中啟用贏家通吃模式。",
            ["zh-CN"] = "在爬绳小游戏中启用赢家通吃模式。",
        },
        ["IndependentBathUpgrade"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Independent Bath Upgrade",
            ["ja"] = "風呂改装独立解放",
            ["fr"] = "Amélioration bains indépendante",
            ["de"] = "Unabhängiger Bad-Ausbau",
            ["es"] = "Mejora de baños independiente",
            ["it"] = "Miglioria bagni indipendente",
            ["ko"] = "목욕탕 독립 업그레이드",
            ["zh-TW"] = "浴場獨立升級",
            ["zh-CN"] = "浴场独立升级",
        },
        ["IndependentBathUpgrade.Description"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Unlocks castle bathhouse remodel tiers based on total recruits (including non-Stars) independently of HQ level.",
            ["ja"] = "本拠地レベルに関係なく、宿星外を含む総仲間数に応じて風呂の改装段階を解放します。",
            ["fr"] = "Débloque les niveaux des bains selon le nombre total de recrues (hors Étoiles inclus), indépendamment du niveau du QG.",
            ["de"] = "Schaltet Badehaus-Ausbaustufen anhand aller Rekruten (inkl. Nicht-Sterne) unabhängig vom HQ-Level frei.",
            ["es"] = "Desbloquea mejoras de los baños según el total de reclutas (incluidos no-Estrellas) sin depender del nivel del cuartel.",
            ["it"] = "Sblocca i livelli delle terme in base al totale delle reclute (incluse non-Stelle), indipendentemente dal livello del QG.",
            ["ko"] = "본거지 레벨과 무관하게 비숙성을 포함한 전체 동료 수에 따라 목욕탕 개조 단계를 해금합니다.",
            ["zh-TW"] = "不受據點等級限制，依總招募人數（含非宿星角色）解鎖城內浴場改裝階段。",
            ["zh-CN"] = "不受据点等级限制，按总招募人数（含非宿星角色）解锁城内浴场改装阶段。",
        },
        ["RepeatStatueRewards"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Repeat Statue Rewards",
            ["ja"] = "守護神像報酬リピート",
            ["fr"] = "Récompenses statue répétables",
            ["de"] = "Wiederholbare Statuen-Belohnung",
            ["es"] = "Recompensas de estatua repetibles",
            ["it"] = "Ricompense statua ripetibili",
            ["ko"] = "수호신상 보상 반복",
            ["zh-TW"] = "守護神像重複獎勵",
            ["zh-CN"] = "守护神像重复奖励",
        },
        ["RepeatStatueRewards.Description"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Re-arms the Guardian Deity statue blessing reward whenever the statue is rebuilt or altered.",
            ["ja"] = "守護神像を作り直したり変更するたびに祝福の報酬を再度受け取れるようにします。",
            ["fr"] = "Réactive la récompense de la statue gardienne à chaque reconstruction ou modification.",
            ["de"] = "Aktiviert die Belohnung der Schutzgott-Statue bei jedem Umbau erneut.",
            ["es"] = "Vuelve a activar la recompensa de la estatua guardiana cada vez que se reconstruye o modifica.",
            ["it"] = "Riattiva la ricompensa della statua guardiana ogni volta che viene ricostruita o modificata.",
            ["ko"] = "수호신상을 다시 만들거나 변경할 때마다 축복 보상을 다시 받을 수 있게 합니다.",
            ["zh-TW"] = "每次重建或更改守護神像時重新啟用祝福獎勵。",
            ["zh-CN"] = "每次重建或更改守护神像时重新启用祝福奖励。",
        },
        ["AlwaysKeepStatueAssembled"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Keep Statue Assembled",
            ["ja"] = "守護神像を常に完成表示",
            ["fr"] = "Garder la statue assemblée",
            ["de"] = "Statue immer zusammengebaut",
            ["es"] = "Mantener estatua armada",
            ["it"] = "Mantieni statua assemblata",
            ["ko"] = "수호신상 완성 상태 유지",
            ["zh-TW"] = "保持神像組裝外觀",
            ["zh-CN"] = "保持神像组装外观",
        },
        ["AlwaysKeepStatueAssembled.Description"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Keeps the Guardian Deity statue's assembled 3D model instead of reverting to plain stone.",
            ["ja"] = "守護神像が元の石材に戻らず、常に組み立て済みの3Dモデルを維持します。",
            ["fr"] = "Conserve le modèle 3D assemblé de la statue gardienne au lieu de revenir à la pierre brute.",
            ["de"] = "Behält das zusammengebaute 3D-Modell der Schutzgott-Statue bei, statt zu schlichtem Stein zurückzukehren.",
            ["es"] = "Mantiene el modelo 3D armado de la estatua guardiana en lugar de volver a piedra simple.",
            ["it"] = "Mantiene il modello 3D assemblato della statua guardiana invece di tornare a pietra grezza.",
            ["ko"] = "수호신상이 일반 돌로 되돌아가지 않고 조립된 3D 모델을 유지합니다.",
            ["zh-TW"] = "維持守護神像組裝後的 3D 模型外觀，不再還原為普通石塊。",
            ["zh-CN"] = "维持守护神像组装后的 3D 模型外观，不再还原为普通石块。",
        },
        ["MinimalUI"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Minimal UI",
            ["ja"] = "ミニマルUI",
            ["fr"] = "Interface minimaliste",
            ["de"] = "Minimale UI",
            ["es"] = "Interfaz minimalista",
            ["it"] = "Interfaccia minimale",
            ["ko"] = "미니멀 UI",
            ["zh-TW"] = "極簡介面",
            ["zh-CN"] = "极简界面",
        },
        ["MinimalUI.Description"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Enables minimal UI texture variants. Takes effect when reopening menus or changing areas.",
            ["ja"] = "ミニマルUIテクスチャを有効にします。メニューを開き直すかエリア移動で反映されます。",
            ["fr"] = "Active les textures d'interface minimaliste. Prend effet à la réouverture des menus ou au changement de zone.",
            ["de"] = "Aktiviert minimale UI-Texturen. Wird beim erneuten Öffnen von Menüs oder Gebietswechsel wirksam.",
            ["es"] = "Activa variantes de texturas de interfaz minimalista. Surte efecto al reabrir menús o cambiar de zona.",
            ["it"] = "Attiva le texture dell'interfaccia minimale. Ha effetto alla riapertura dei menu o al cambio di area.",
            ["ko"] = "미니멀 UI 텍스처를 활성화합니다. 메뉴를 다시 열거나 지역 이동 시 적용됩니다.",
            ["zh-TW"] = "啟用極簡 UI 材質樣式，重新開啟選單或切換區域後生效。",
            ["zh-CN"] = "启用极简 UI 材质样式，重新打开菜单或切换区域后生效。",
        },
        ["LoopCliveQuest"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Loop Clive's Quest",
            ["ja"] = "クライブイベント再挑戦",
            ["fr"] = "Rejouer la quête de Clive",
            ["de"] = "Clives Quest wiederholen",
            ["es"] = "Repetir misión de Clive",
            ["it"] = "Ripeti missione di Clive",
            ["ko"] = "클라이브 퀘스트 반복",
            ["zh-TW"] = "循環克萊夫任務",
            ["zh-CN"] = "循环克莱夫任务",
        },
        ["LoopCliveQuest.Description"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Resets Clive's pursuit quest upon entering Lakewest after completing Sajah Village so it can be replayed.",
            ["ja"] = "サジャの村クリア後にレイクウェストへ入るとクライブのイベントを最初から再挑戦できるようにします。",
            ["fr"] = "Réinitialise la quête de Clive en entrant à Lakewest après Sajah pour pouvoir la rejouer.",
            ["de"] = "Setzt Clives Quest beim Betreten von Lakewest nach Abschluss in Sajah zurück, um sie erneut zu spielen.",
            ["es"] = "Reinicia la misión de Clive al entrar en Lakewest tras completar Sajah para poder repetirla.",
            ["it"] = "Ripristina la missione di Clive entrando a Lakewest dopo Sajah per poterla rigiocare.",
            ["ko"] = "사자 마을 완료 후 레이크웨스트 입장 시 클라이브 퀘스트를 초기화해 다시 플레이할 수 있게 합니다.",
            ["zh-TW"] = "完成薩賈村結局後進入湖西鎮時重置克萊夫追蹤任務以便重玩。",
            ["zh-CN"] = "完成萨贾村结局后进入湖西镇时重置克莱夫追踪任务以便重玩。",
        },
        ["LoopFinalBossGauntlet"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Loop Final Boss Gauntlet",
            ["ja"] = "ルルノイエ最終決戦再挑戦",
            ["fr"] = "Rejouer les boss de L'Renouille",
            ["de"] = "Endboss-Spießrutenlauf wiederholen",
            ["es"] = "Repetir jefes de L'Renouille",
            ["it"] = "Ripeti boss di L'Renouille",
            ["ko"] = "루르노이에 최종전 반복",
            ["zh-TW"] = "循環最終頭目連戰",
            ["zh-CN"] = "循环最终头目连战",
        },
        ["LoopFinalBossGauntlet.Description"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Automatically resets enabled L'Renouille boss encounters upon entering the outer gates after victory.",
            ["ja"] = "ラスボス撃破後にルルノイエ城門へ入ると有効なボス戦を自動的にリセットします。",
            ["fr"] = "Réinitialise automatiquement les boss de L'Renouille activés en entrant aux portes extérieures après la victoire.",
            ["de"] = "Setzt aktivierte Bosskämpfe in L'Renouille beim Betreten der äußeren Tore nach dem Sieg automatisch zurück.",
            ["es"] = "Reinicia automáticamente los combates de jefes de L'Renouille al entrar en las puertas exteriores tras la victoria.",
            ["it"] = "Ripristina automaticamente i boss di L'Renouille abilitati entrando alle porte esterne dopo la vittoria.",
            ["ko"] = "최종 보스 격파 후 루르노이에 외성문 입장 시 활성화된 보스전을 자동으로 초기화합니다.",
            ["zh-TW"] = "擊敗最終頭目後進入魯魯諾伊城門時，自動重置已啟用的頭目連戰。",
            ["zh-CN"] = "击败最终头目后进入鲁鲁诺伊城门时，自动重置已启用的头目连战。",
        },
        ["LeonaPostFinalBoss"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Post-Game Leona",
            ["ja"] = "クリア後のレオナ復帰",
            ["fr"] = "Leona après le boss final",
            ["de"] = "Leona nach dem Endboss",
            ["es"] = "Leona tras el jefe final",
            ["it"] = "Leona dopo il boss finale",
            ["ko"] = "엔딩 후 레오나 복귀",
            ["zh-TW"] = "通關後恢復蕾歐娜",
            ["zh-CN"] = "通关后恢复蕾欧娜",
        },
        ["LeonaPostFinalBoss.Description"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Restores Leona and party switching in Dunan Castle's tavern after defeating the final boss.",
            ["ja"] = "ラスボス撃破後も本拠地の酒場にレオナを復帰させ、パーティ編成を利用可能にします。",
            ["fr"] = "Restaure Leona et le changement d'équipe à la taverne du château de Dunan après le boss final.",
            ["de"] = "Stellt Leona und den Gruppenwechsel in der Taverne der Burg Dunan nach dem Endboss wieder her.",
            ["es"] = "Restaura a Leona y el cambio de grupo en la taberna del Castillo de Dunan tras derrotar al jefe final.",
            ["it"] = "Ripristina Leona e il cambio squadra nella taverna del Castello di Dunan dopo il boss finale.",
            ["ko"] = "최종 보스 격파 후에도 듀난 성 선술집에서 레오나와 파티 편성을 이용할 수 있게 합니다.",
            ["zh-TW"] = "擊敗最終頭目後在杜南城酒館恢復蕾歐娜與隊伍編成功能。",
            ["zh-CN"] = "击败最终头目后在杜南城酒馆恢复蕾欧娜与队伍编成功能。",
        },
        ["CastleMinigamesPostFinalBoss"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Post-Game Castle Minigames",
            ["ja"] = "クリア後の城ミニゲーム解放",
            ["fr"] = "Mini-jeux du château post-boss",
            ["de"] = "Burg-Minispiele nach Endboss",
            ["es"] = "Minijuegos del castillo post-jefe",
            ["it"] = "Minigiochi castello post-boss",
            ["ko"] = "엔딩 후 성 미니게임 유지",
            ["zh-TW"] = "通關後保留城內小遊戲",
            ["zh-CN"] = "通关后保留城内小游戏",
        },
        ["CastleMinigamesPostFinalBoss.Description"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Keeps Dunan Castle minigames accessible during the post-final-boss epilogue.",
            ["ja"] = "ラスボス撃破後のエピローグ中でも本拠地のミニゲームを遊べるようにします。",
            ["fr"] = "Garde les mini-jeux du château de Dunan accessibles pendant l'épilogue après le boss final.",
            ["de"] = "Hält Minispiele in der Burg Dunan während des Epilogs nach dem Endboss zugänglich.",
            ["es"] = "Mantiene accesibles los minijuegos del Castillo de Dunan durante el epílogo tras el jefe final.",
            ["it"] = "Mantiene accessibili i minigiochi del Castello di Dunan durante l'epilogo dopo il boss finale.",
            ["ko"] = "최종 보스 격파 후 에필로그 중에도 듀난 성 미니게임을 이용할 수 있게 합니다.",
            ["zh-TW"] = "在最終頭目戰後的尾聲階段仍可遊玩杜南城內的小遊戲。",
            ["zh-CN"] = "在最终头目战后的尾声阶段仍可游玩杜南城内的小游戏。",
        },
        ["Header.Visuals"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Visuals",
            ["ja"] = "グラフィック",
            ["fr"] = "Visuels",
            ["de"] = "Grafik",
            ["es"] = "Gráficos",
            ["it"] = "Grafica",
            ["ko"] = "그래픽",
            ["zh-TW"] = "畫面",
            ["zh-CN"] = "画面",
        },
        ["Header.WorldMap"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "World Map",
            ["ja"] = "ワールドマップ",
            ["fr"] = "Carte du monde",
            ["de"] = "Weltkarte",
            ["es"] = "Mapa del mundo",
            ["it"] = "Mappa del mondo",
            ["ko"] = "월드맵",
            ["zh-TW"] = "世界地圖",
            ["zh-CN"] = "世界地图",
        },
        ["Header.UiMenus"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "UI & Menus",
            ["ja"] = "UI・メニュー",
            ["fr"] = "Interface et menus",
            ["de"] = "UI & Menüs",
            ["es"] = "Interfaz y menús",
            ["it"] = "Interfaccia e menu",
            ["ko"] = "UI 및 메뉴",
            ["zh-TW"] = "介面與選單",
            ["zh-CN"] = "界面与菜单",
        },
        ["Header.Battle"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Battle",
            ["ja"] = "バトル",
            ["fr"] = "Combat",
            ["de"] = "Kampf",
            ["es"] = "Combate",
            ["it"] = "Battaglia",
            ["ko"] = "전투",
            ["zh-TW"] = "戰鬥",
            ["zh-CN"] = "战斗",
        },
        ["Header.Suikoden1"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Suikoden I",
            ["ja"] = "幻想水滸伝I",
            ["fr"] = "Suikoden I",
            ["de"] = "Suikoden I",
            ["es"] = "Suikoden I",
            ["it"] = "Suikoden I",
            ["ko"] = "환상수호전 I",
            ["zh-TW"] = "幻想水滸傳 I",
            ["zh-CN"] = "幻想水浒传 I",
        },
        ["Header.Suikoden2"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Suikoden II",
            ["ja"] = "幻想水滸伝II",
            ["fr"] = "Suikoden II",
            ["de"] = "Suikoden II",
            ["es"] = "Suikoden II",
            ["it"] = "Suikoden II",
            ["ko"] = "환상수호전 II",
            ["zh-TW"] = "幻想水滸傳 II",
            ["zh-CN"] = "幻想水浒传 II",
        },
        ["Header.Cooking"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Cooking",
            ["ja"] = "料理",
            ["fr"] = "Cuisine",
            ["de"] = "Kochen",
            ["es"] = "Cocina",
            ["it"] = "Cucina",
            ["ko"] = "요리",
            ["zh-TW"] = "料理",
            ["zh-CN"] = "料理",
        },
        ["NpcBathVisitors"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "NPC Bath Visitors",
            ["ja"] = "風呂NPC訪問",
            ["fr"] = "Visiteurs PNJ aux bains",
            ["de"] = "NPC-Badegäste",
            ["es"] = "Visitantes PNJ en el baño",
            ["it"] = "Visitatori PNG alle terme",
            ["ko"] = "목욕탕 NPC 방문",
            ["zh-TW"] = "澡堂 NPC 訪客",
            ["zh-CN"] = "澡堂 NPC 访客",
        },
        ["NpcBathVisitors.Description"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Allows recruited castle companions to visit and join you in the castle bathhouse.",
            ["ja"] = "本拠地の仲間キャラクターが風呂にランダムで訪れて一緒に入浴できるようになります。",
            ["fr"] = "Permet aux compagnons recrutés au château de vous rejoindre dans les bains.",
            ["de"] = "Ermöglicht es rekrutierten Schlossgefährten, dich im Badehaus zu besuchen.",
            ["es"] = "Permite que los compañeros reclutados en el castillo te acompañen en el baño.",
            ["it"] = "Permette ai compagni reclutati nel castello di unirsi a te alle terme.",
            ["ko"] = "성에 합류한 동료들이 목욕탕에 찾아와 함께 목욕할 수 있게 합니다.",
            ["zh-TW"] = "讓已招募的城堡夥伴隨機造訪澡堂並與你一同泡澡。",
            ["zh-CN"] = "让已招募的城堡伙伴随机造访澡堂并与你一同泡澡。",
        },
        ["KrakenDialogue"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Kraken Dialogue",
            ["ja"] = "クラーケン会話",
            ["fr"] = "Dialogue des Krakens",
            ["de"] = "Kraken-Dialog",
            ["es"] = "Diálogo de los Kraken",
            ["it"] = "Dialogo dei Kraken",
            ["ko"] = "크라켄 대화",
            ["zh-TW"] = "克拉肯對話",
            ["zh-CN"] = "克拉肯对话",
        },
        ["KrakenDialogue.Legacy"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Legacy",
            ["ja"] = "レガシー",
            ["fr"] = "Classique",
            ["de"] = "Legacy",
            ["es"] = "Clásico",
            ["it"] = "Classico",
            ["ko"] = "레거시",
            ["zh-TW"] = "傳統",
            ["zh-CN"] = "传统",
        },
        ["KrakenDialogue.Description"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Selects Kraken family dialogue in SquidFam: On (Bright Shield readable dialogue) or Legacy (original kraken noises).",
            ["ja"] = "SquidFamのクラーケン一家の会話を選択します：オン（輝く盾の読める会話）またはレガシー（オリジナルの鳴き声）。",
            ["fr"] = "Choisit les dialogues de la famille Kraken dans SquidFam : Activé (dialogue lisible) ou Classique (bruits d'origine).",
            ["de"] = "Wählt den Kraken-Familiendialog in SquidFam: Ein (lesbarer Dialog) oder Legacy (Originalgeräusche).",
            ["es"] = "Elige el diálogo de la familia Kraken en SquidFam: Activado (diálogo legible) o Clásico (ruidos originales).",
            ["it"] = "Sceglie i dialoghi della famiglia Kraken in SquidFam: Attivo (dialogo leggibile) o Classico (versi originali).",
            ["ko"] = "SquidFam 크라켄 가족 대사를 선택합니다: 켜기(읽을 수 있는 대사) 또는 레거시(원본 울음소리).",
            ["zh-TW"] = "選擇 SquidFam 的克拉肯一家對話：開啟（輝盾可讀對話）或傳統（原始叫聲）。",
            ["zh-CN"] = "选择 SquidFam 的克拉肯一家对话：开启（辉盾可读对话）或传统（原始叫声）。",
        },
        ["LanguagePack"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Language Pack",
            ["ja"] = "言語パック",
            ["fr"] = "Pack de langue",
            ["de"] = "Sprachpaket",
            ["es"] = "Paquete de idioma",
            ["it"] = "Pacchetto lingua",
            ["ko"] = "언어 팩",
            ["zh-TW"] = "語言包",
            ["zh-CN"] = "语言包",
        },
        ["LanguagePack.Description"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Selects a custom community language pack from PKCore/Languages/. Takes effect when switching languages or restarting.",
            ["ja"] = "PKCore/Languages/ のカスタムコミュニティ言語パックを選択します。言語の切り替えまたは再起動時に反映されます。",
            ["fr"] = "Sélectionne un pack de langue communautaire depuis PKCore/Languages/. Prend effet au changement de langue ou au redémarrage.",
            ["de"] = "Wählt ein benutzerdefiniertes Community-Sprachpaket aus PKCore/Languages/. Wirkt beim Sprachwechsel oder Neustart.",
            ["es"] = "Selecciona un paquete de idioma comunitario de PKCore/Languages/. Surte efecto al cambiar de idioma o reiniciar.",
            ["it"] = "Seleziona un pacchetto lingua della community da PKCore/Languages/. Ha effetto al cambio lingua o al riavvio.",
            ["ko"] = "PKCore/Languages/의 사용자 지정 커뮤니티 언어 팩을 선택합니다. 언어 변경 또는 재시작 시 적용됩니다.",
            ["zh-TW"] = "選擇 PKCore/Languages/ 中的自訂社群語言包。切換語言或重新啟動後生效。",
            ["zh-CN"] = "选择 PKCore/Languages/ 中的自定义社区语言包。切换语言或重新启动后生效。",
        },
        ["S2LargeEncounterMode"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Large Encounters",
            ["ja"] = "大人数エンカウント",
            ["fr"] = "Grandes rencontres",
            ["de"] = "Große Begegnungen",
            ["es"] = "Encuentros grandes",
            ["it"] = "Incontri grandi",
            ["ko"] = "대규모 조우",
            ["zh-TW"] = "大型遭遇戰",
            ["zh-CN"] = "大型遭遇战",
        },
        ["S2LargeEncounterMode.Normal"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Normal",
            ["ja"] = "標準",
            ["fr"] = "Normal",
            ["de"] = "Normal",
            ["es"] = "Normal",
            ["it"] = "Normale",
            ["ko"] = "보통",
            ["zh-TW"] = "標準",
            ["zh-CN"] = "标准",
        },
        ["S2LargeEncounterMode.Increased"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Increased",
            ["ja"] = "増加",
            ["fr"] = "Augmenté",
            ["de"] = "Erhöht",
            ["es"] = "Aumentado",
            ["it"] = "Aumentato",
            ["ko"] = "증가",
            ["zh-TW"] = "提高",
            ["zh-CN"] = "提高",
        },
        ["S2LargeEncounterMode.Highest"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Highest",
            ["ja"] = "最大",
            ["fr"] = "Max",
            ["de"] = "Höchste",
            ["es"] = "Máximo",
            ["it"] = "Massimo",
            ["ko"] = "최대",
            ["zh-TW"] = "最高",
            ["zh-CN"] = "最高",
        },
        ["S2LargeEncounterMode.Description"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Adjusts Suikoden 1 & 2 random encounter sizes: Normal, Increased (75% for 5-6 enemies), or Highest (largest available in the area).",
            ["ja"] = "幻想水滸伝IIの通常エンカウント人数を調整します：標準、増加（5〜6体75%）、または最大（エリア内の最大編成）。",
            ["fr"] = "Ajuste la taille des rencontres aléatoires de Suikoden II : Normal, Augmenté (75 % pour 5-6 ennemis) ou Max (la plus grande de la zone).",
            ["de"] = "Passt die Größe von Zufallsbegegnungen in Suikoden II an: Normal, Erhöht (75 % für 5-6 Gegner) oder Höchste (größte im Gebiet).",
            ["es"] = "Ajusta el tamaño de los encuentros aleatorios de Suikoden II: Normal, Aumentado (75 % para 5-6 enemigos) o Máximo (el mayor de la zona).",
            ["it"] = "Regola la dimensione degli incontri casuali di Suikoden II: Normale, Aumentato (75% per 5-6 nemici) o Massimo (il più grande nella zona).",
            ["ko"] = "환상수호전 II 랜덤 인카운터 규모를 조정합니다: 보통, 증가(5~6명 75%), 또는 최대(지역 내 최대 편성).",
            ["zh-TW"] = "調整幻想水滸傳 II 隨機遇敵人數：標準、提高（5-6 名 75%）或最高（區域內最大編隊）。",
            ["zh-CN"] = "调整幻想水浒传 II 随机遇敌人数：标准、提高（5-6 名 75%）或最高（区域内最大编队）。",
        },
    };

    private static void EnsureLoaded()
    {
        if (_loaded) return;
        _loaded = true;

        try
        {
            string path = Path.Combine(BepInEx.Paths.GameRootPath, "PKCore", "Config", "SettingsUiOverrides.json");
            _overrides.LoadFromFile(path, "SettingsUiOverrides");
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning($"[SettingsUiLocalization] Failed to load SettingsUiOverrides.json: {ex.Message}");
        }
    }

    public static string GetActiveLanguageCode()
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
                _ => LocalizedOverrideMap.NormalizeTag(LanguageSelectionPatch.ActiveLanguageCode)
            };
        }
        catch
        {
            return LocalizedOverrideMap.NormalizeTag(LanguageSelectionPatch.ActiveLanguageCode);
        }
    }

    public static string Get(string key, string fallback = null)
    {
        EnsureLoaded();

        if (CustomLanguagePackPatch.TryGetSettingsUiText(key, out string packText) && !string.IsNullOrEmpty(packText))
            return packText;

        if (_overrides.TryGetValue(key, out string custom) && !string.IsNullOrEmpty(custom))
            return custom;

        string lang = GetActiveLanguageCode();
        if (BuiltIn.TryGetValue(key, out var langDict))
        {
            if (!string.IsNullOrEmpty(lang) && langDict.TryGetValue(lang, out string localized))
                return localized;
            if (langDict.TryGetValue("en", out string en))
                return en;
        }

        return fallback ?? key;
    }

    private static UITips _cachedTips;

    public static void SetCustomTooltipText(Il2CppSystem.Action<UITips.TIPS_TYPE> tipsCallback, string text)
    {
        try
        {
            UITips tips = null;

            if (tipsCallback != null && tipsCallback.Target != null)
            {
                tips = tipsCallback.Target.TryCast<UITips>();
            }

            if (tips == null && _cachedTips != null && _cachedTips.gameObject != null && _cachedTips.gameObject.activeInHierarchy)
            {
                tips = _cachedTips;
            }

            if (tips == null)
            {
                var allTips = UnityEngine.Object.FindObjectsOfType<UITips>();
                if (allTips != null)
                {
                    for (int i = 0; i < allTips.Length; i++)
                    {
                        var candidate = allTips[i];
                        if (candidate == null || candidate.gameObject == null)
                            continue;

                        if (candidate.gameObject.activeInHierarchy)
                        {
                            tips = candidate;
                            if (candidate.IsTipsOpented)
                                break;
                        }
                        else if (tips == null)
                        {
                            tips = candidate;
                        }
                    }
                }
            }

            if (tips != null)
            {
                _cachedTips = tips;
                tips.SetTipsText(text ?? string.Empty);
            }
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning($"[SettingsUiLocalization] Failed to update tooltip text: {ex.Message}");
        }
    }
}

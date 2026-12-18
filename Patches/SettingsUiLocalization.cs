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
            ["en"] = "Switches between the default launcher and the PSP-inspired launcher.",
            ["ja"] = "デフォルトのランチャーとPSP風ランチャーを切り替えます。",
            ["fr"] = "Permet de basculer entre le lanceur par défaut et le lanceur de style PSP.",
            ["de"] = "Wechselt zwischen dem Standard-Launcher und dem PSP-inspirierten Launcher.",
            ["es"] = "Cambia entre el lanzador predeterminado y el lanzador estilo PSP.",
            ["it"] = "Alterna tra il launcher predefinito e il launcher in stile PSP.",
            ["ko"] = "기본 런처와 PSP 스타일 런처 간에 전환합니다.",
            ["zh-TW"] = "在預設啟動畫面與 PSP 風格啟動畫面之間切換。",
            ["zh-CN"] = "在默认启动画面与 PSP 风格启动画面之间切换。",
        },
        ["SpriteMode"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Sprite Mode",
            ["ja"] = "スプライトモード",
            ["fr"] = "Mode des sprites",
            ["de"] = "Sprite-Modus",
            ["es"] = "Modo de sprites",
            ["it"] = "Modalità sprite",
            ["ko"] = "스프라이트 모드",
            ["zh-TW"] = "精靈模式",
            ["zh-CN"] = "精灵模式",
        },
        ["SpriteMode.Smooth"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Smooth",
            ["ja"] = "スムース",
            ["fr"] = "Lisse",
            ["de"] = "Glatt",
            ["es"] = "Suave",
            ["it"] = "Fluido",
            ["ko"] = "부드럽게",
            ["zh-TW"] = "平滑",
            ["zh-CN"] = "平滑",
        },
        ["SpriteMode.Pixel"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Pixel",
            ["ja"] = "ピクセル",
            ["fr"] = "Pixel",
            ["de"] = "Pixel",
            ["es"] = "Píxel",
            ["it"] = "Pixel",
            ["ko"] = "픽셀",
            ["zh-TW"] = "像素",
            ["zh-CN"] = "像素",
        },
        ["SpriteMode.Description"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Switches between Project Kyaro Smooth sprites (HD + filtering + SMAA) and original Pixel sprites.",
            ["ja"] = "Project Kyaroのスムーススプライト（HD＋フィルタ＋SMAA）とオリジナルのピクセルスプライトを切り替えます。",
            ["fr"] = "Bascule entre les sprites lisses Project Kyaro (HD + filtrage + SMAA) et les sprites pixel d'origine.",
            ["de"] = "Wechselt zwischen glatten Project-Kyaro-Sprites (HD + Filterung + SMAA) und originalen Pixel-Sprites.",
            ["es"] = "Cambia entre los sprites suaves de Project Kyaro (HD + filtrado + SMAA) y los sprites pixelados originales.",
            ["it"] = "Alterna tra gli sprite fluidi di Project Kyaro (HD + filtro + SMAA) e gli sprite pixel originali.",
            ["ko"] = "Project Kyaro 스무스 스프라이트(HD + 필터링 + SMAA)와 원본 픽셀 스프라이트 간에 전환합니다.",
            ["zh-TW"] = "在 Project Kyaro 平滑精靈（HD＋濾鏡＋SMAA）與原始像素精靈之間切換。",
            ["zh-CN"] = "在 Project Kyaro 平滑精灵（HD＋滤镜＋SMAA）与原始像素精灵之间切换。",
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
        ["SavePointGlow.Description"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Toggles the glow effect on save point orbs on or off.",
            ["ja"] = "セーブポイントのオーブの発光エフェクトを切り替えます。",
            ["fr"] = "Active ou désactive l'effet de lueur sur les orbes de point de sauvegarde.",
            ["de"] = "Schaltet den Leuchteffekt der Speicherpunkt-Kugeln ein oder aus.",
            ["es"] = "Activa o desactiva el efecto de brillo en los orbes de punto de guardado.",
            ["it"] = "Attiva o disattiva l'effetto bagliore sulle sfere dei punti di salvataggio.",
            ["ko"] = "세이브 포인트 오브의 발광 효과를 켜거나 끕니다.",
            ["zh-TW"] = "開啟或關閉存檔點水晶球的發光效果。",
            ["zh-CN"] = "开启或关闭存档点水晶球的发光效果。",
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
        ["ColoredIntroAndFlashbacks"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Colored Intro & Flashbacks",
            ["ja"] = "イントロ・回想シーンのカラー化",
            ["fr"] = "Intro et flashbacks en couleur",
            ["de"] = "Farbiges Intro & Rückblenden",
            ["es"] = "Intro y recuerdos en color",
            ["it"] = "Intro e flashback a colori",
            ["ko"] = "인트로 및 회상 컬러화",
            ["zh-TW"] = "彩色片頭與回憶場景",
            ["zh-CN"] = "彩色片头与回忆场景",
        },
        ["ColoredIntroAndFlashbacks.Description"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Restores full color to sepia and monotone intro and flashback scenes.",
            ["ja"] = "セピア調・モノトーンのイントロや回想シーンをフルカラーで表示します。",
            ["fr"] = "Restaure les couleurs d'origine dans les scènes d'intro et de flashback sépia ou monochromes.",
            ["de"] = "Stellt die volle Farbe in Sepia- und Monochrom-Intro- und Rückblendenszenen wieder her.",
            ["es"] = "Restaura el color completo en las escenas de intro y recuerdos en sepia o monocromo.",
            ["it"] = "Ripristina i colori completi nelle scene introduttive e nei flashback seppia o monocromatici.",
            ["ko"] = "세피아 및 모노톤 인트로와 회상 장면을 풀 컬러로 복원합니다.",
            ["zh-TW"] = "將懷舊棕與單色片頭及回憶場景還原為全彩顯示。",
            ["zh-CN"] = "将怀旧棕与单色片头及回忆场景还原为全彩显示。",
        },
        ["ColorGradingLut"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Color Grading (LUT)",
            ["ja"] = "カラーグレーディング (LUT)",
            ["fr"] = "Étalonnage des couleurs (LUT)",
            ["de"] = "Farbkorrektur (LUT)",
            ["es"] = "Gradación de color (LUT)",
            ["it"] = "Gradazione colore (LUT)",
            ["ko"] = "색상 보정 (LUT)",
            ["zh-TW"] = "色彩分級 (LUT)",
            ["zh-CN"] = "色彩分级 (LUT)",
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
        ["KrakenDialogue.Apology"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Apology",
            ["ja"] = "謝罪",
            ["fr"] = "Excuses",
            ["de"] = "Entschuldigung",
            ["es"] = "Disculpa",
            ["it"] = "Scuse",
            ["ko"] = "사과",
            ["zh-TW"] = "道歉",
            ["zh-CN"] = "道歉",
        },
        ["KrakenDialogue.Description"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Selects Kraken family dialogue in SquidFam: On (Bright Shield readable dialogue), Legacy (original kraken noises), or Apology (sarcastic fan-fiction apology).",
            ["ja"] = "SquidFamのクラーケン一家の会話を選択します：オン（輝く盾の読める会話）、レガシー（オリジナルの鳴き声）、謝罪（皮肉な二次創作謝罪）。",
            ["fr"] = "Choisit les dialogues de la famille Kraken dans SquidFam : Activé (dialogue lisible), Classique (bruits d'origine) ou Excuses (excuses sarcastiques fan-fiction).",
            ["de"] = "Wählt den Kraken-Familiendialog in SquidFam: Ein (lesbarer Dialog), Legacy (Originalgeräusche) oder Entschuldigung (sarkastische Fan-Fiction-Entschuldigung).",
            ["es"] = "Elige el diálogo de la familia Kraken en SquidFam: Activado (diálogo legible), Clásico (ruidos originales) o Disculpa (disculpa sarcástica fan-fiction).",
            ["it"] = "Sceglie i dialoghi della famiglia Kraken in SquidFam: Attivo (dialogo leggibile), Classico (versi originali) o Scuse (scuse sarcastiche fan-fiction).",
            ["ko"] = "SquidFam 크라켄 가족 대사를 선택합니다: 켜기(읽을 수 있는 대사), 레거시(원본 울음소리), 사과(풍자 팬픽 사과).",
            ["zh-TW"] = "選擇 SquidFam 的克拉肯一家對話：開啟（輝盾可讀對話）、傳統（原始叫聲）或道歉（諷刺同人道歉）。",
            ["zh-CN"] = "选择 SquidFam 的克拉肯一家对话：开启（辉盾可读对话）、传统（原始叫声）或道歉（讽刺同人道歉）。",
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

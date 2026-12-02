using System.Linq;
using TMPro;
using TTBT.Core;
using UnityEngine;
using UnityEngine.UI;

namespace TTBT.Game
{
    /// <summary>Title screen (live board behind it), district map with chapter gates, settings, how-to, credits.</summary>
    public sealed class MenuView : MonoBehaviour
    {
        public HudView Hud; public PlacementController Placement; public CameraRig Rig; public AudioDirector Audio;
        Canvas _canvas; RectTransform _title, _select, _chapters; TextMeshProUGUI _progress;
        GameSession S => GameSession.I;

        void Awake() => Build();

        void Build()
        {
            UiKit.KillBaked(transform, "Menus");
            _canvas = UiKit.MakeCanvas("Menus", 5); _canvas.transform.SetParent(transform, false); UiKit.TagPreview(_canvas.gameObject);
            BuildTitle(); BuildSelect();
        }

        /// <summary>Editor scene preview: title and district map both built (map filled with every district); one switched on.</summary>
        public void EditorPreview(GameSession.PreviewScreen screen)
        {
            Build(); FillSelect();
            _title.gameObject.SetActive(screen == GameSession.PreviewScreen.Title);
            _select.gameObject.SetActive(screen == GameSession.PreviewScreen.DistrictMap);
        }

        void Start() => ShowTitle();

        void BuildTitle()
        {
            _title = UiKit.Stretch(_canvas.transform, "Title");
            var shade = UiKit.Img(_title, "Shade", null, new Color(0.09f, 0.11f, 0.14f, 0.82f)); var srt = (RectTransform)shade.transform; srt.anchorMax = new Vector2(0.42f, 1);
            var col = UiKit.Rect(_title, "Column", new Vector2(0, .5f), new Vector2(0, .5f), new Vector2(0, .5f), new Vector2(130, 0), new Vector2(640, 760));
            UiKit.Layout<VerticalLayoutGroup>(col, 14, new RectOffset(0, 0, 0, 0), TextAnchor.MiddleLeft);
            UiKit.Le(UiKit.Text(col, "A CIVIC-ENGINEERING PUZZLE", 18, UiKit.Head, UiKit.Ochre), -1, 30);
            UiKit.Le(UiKit.Text(col, "Tiny Town\n<color=#D9A441>Big Trouble</color>", 104, UiKit.Head, UiKit.Paper), -1, 230).GetComponent<TextMeshProUGUI>().lineSpacing = -18;
            UiKit.Le(UiKit.Text(col, "The storm took the roads, the water and the power. You have exactly enough pieces to bring them back. Not one more.", 22, UiKit.Body, UiKit.Mute), -1, 90);
            var btns = UiKit.Stretch(col, "Buttons"); UiKit.Layout<VerticalLayoutGroup>(btns, 10, new RectOffset(0, 360, 10, 0)); UiKit.Le(btns, -1, 260);
            UiKit.Button(btns, "Play", ShowSelect, accent: true, h: 54);
            UiKit.Button(btns, "How it works", ShowHowTo, h: 54);
            UiKit.Button(btns, "Settings", ShowSettings, h: 54);
            UiKit.Button(btns, "Credits", ShowCredits, h: 54);
            var foot = UiKit.Text(_title, $"No timer. No randomness. Unlimited undo.", 16, UiKit.Body, UiKit.Mute, TextAlignmentOptions.BottomLeft);
            ((RectTransform)foot.transform).offsetMin = new Vector2(130, 28);
        }

        void BuildSelect()
        {
            _select = UiKit.Stretch(_canvas.transform, "Select");
            UiKit.Img(_select, "Bg", null, new Color(0.09f, 0.11f, 0.14f, 0.92f));
            var bar = UiKit.Rect(_select, "Bar", new Vector2(0, 1), new Vector2(1, 1), new Vector2(.5f, 1), Vector2.zero, new Vector2(-220, 90));
            UiKit.Layout<HorizontalLayoutGroup>(bar, 18, new RectOffset(0, 0, 20, 10), TextAnchor.MiddleLeft);
            UiKit.Button(bar, "‹ Title", ShowTitle, h: 48);
            UiKit.Le(UiKit.Text(bar, "Districts", 34, UiKit.Head, UiKit.Paper, TextAlignmentOptions.MidlineLeft), 300);
            _progress = UiKit.Text(bar, "", 20, UiKit.Body, UiKit.Mute, TextAlignmentOptions.MidlineRight); UiKit.Le(_progress, -1, -1, 1);
            // scroll view
            var view = UiKit.Rect(_select, "Viewport", Vector2.zero, Vector2.one, new Vector2(.5f, 1), new Vector2(0, -100), new Vector2(-220, -110));
            view.gameObject.AddComponent<RectMask2D>();
            _chapters = UiKit.Rect(view, "Content", new Vector2(0, 1), new Vector2(1, 1), new Vector2(.5f, 1), Vector2.zero, Vector2.zero);
            UiKit.Layout<VerticalLayoutGroup>(_chapters, 12, new RectOffset(0, 0, 0, 60));
            _chapters.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            var sr = view.gameObject.AddComponent<ScrollRect>(); sr.content = _chapters; sr.horizontal = false; sr.scrollSensitivity = 40; sr.viewport = view;
        }

        void SetScreen(RectTransform which)
        {
            _title.gameObject.SetActive(which == _title); _select.gameObject.SetActive(which == _select);
            Hud.Show(which == null); Placement.InputEnabled = which == null; Hud.CloseModal();
        }

        public void ShowTitle()
        {
            var d = S.Levels.FirstOrDefault(x => x.Id == "E1") ?? S.Levels[0];
            S.LoadBackdrop(d); SetScreen(_title); Rig.TitleMode = true; Rig.Fit(true); Audio.Music("Music/mus_title_loop");
        }

        public void ShowSelect()
        {
            SetScreen(_select); Rig.TitleMode = false; Audio.Music("Music/mus_title_loop");
            FillSelect();
        }

        void FillSelect()
        {
            UiKit.Clear(_chapters);
            _progress.text = $"{S.Levels.Count(l => S.Save.Solved.ContainsKey(l.Id))} of {S.Levels.Count} districts restored";
            var tiers = new[] { ("tutorial", "Chapter 1 — After the Storm", "One rule at a time. Spare pieces allowed."),
                                ("mastery", "Chapter 2 — Shared Crossings", "Two networks, tight budgets. The first route you think of is usually wrong."),
                                ("expert", "Chapter 3 — One Bottleneck", "Three networks. Building each demand by its cheapest route never works."),
                                ("blackout", "Chapter 4 — Blackout", "The whole town is dark. Four or five demands, one exact answer, no spare piece. Plan before you place.") };
            foreach (var (tier, title, sub) in tiers)
            {
                var levels = S.Levels.Where(l => l.Tier == tier).ToList(); if (levels.Count == 0) continue;
                bool open = S.Save.IsUnlocked(levels[0]);
                UiKit.Le(UiKit.Text(_chapters, title, 26, UiKit.Head), -1, 40);
                UiKit.Le(UiKit.Text(_chapters, sub + (open ? "" : tier == "mastery" ? " Opens after T3." : tier == "blackout" ? " Opens after E3." : " Opens after M3."), 17, UiKit.Body, UiKit.Mute), -1, 30);
                var grid = UiKit.Stretch(_chapters, "Grid"); var gl = grid.gameObject.AddComponent<GridLayoutGroup>();
                gl.cellSize = new Vector2(270, 136); gl.spacing = new Vector2(16, 16); gl.constraint = GridLayoutGroup.Constraint.FixedColumnCount; gl.constraintCount = 6;
                UiKit.Le(grid, -1, Mathf.Ceil(levels.Count / 6f) * 152 + 10);
                foreach (var l in levels) Card(grid, l);
            }
        }

        void Card(Transform parent, LevelData l)
        {
            bool open = S.Save.IsUnlocked(l); S.Save.Solved.TryGetValue(l.Id, out var s);
            var rt = UiKit.Rect(parent, l.Id, Vector2.zero, Vector2.zero, new Vector2(.5f, .5f), Vector2.zero, Vector2.zero);
            var bg = UiKit.PanelBg(rt); bg.color = open ? Color.white : new Color(1, 1, 1, .45f);
            var b = rt.gameObject.AddComponent<Button>(); b.targetGraphic = bg; b.interactable = open;
            var t = UiKit.Text(rt, $"<color=#D9A441><b>{l.Id}</b></color>{(l.Generated ? "  <size=12><color=#D9A441>NEW</color></size>" : "")}\n<size=22><b>{l.Name}</b></size>\n<size=15><color=#A9B0B8>{l.Budget.Total} pieces · {l.Demands.Length} demand{(l.Demands.Length > 1 ? "s" : "")}{(s != null ? $" · solved {s.Ms / 60000}:{s.Ms / 1000 % 60:00}" : "")}</color></size>", 16);
            ((RectTransform)t.transform).offsetMin = new Vector2(16, 12); ((RectTransform)t.transform).offsetMax = new Vector2(-16, -12);
            if (s != null || !open)
            {
                var badge = UiKit.Img(rt, "Badge", s != null ? "../UI/Icons/btn_check" : "../UI/Icons/btn_lock"); var brt = (RectTransform)badge.transform;
                brt.anchorMin = brt.anchorMax = new Vector2(1, 1); brt.pivot = new Vector2(1, 1); brt.sizeDelta = new Vector2(30, 30); brt.anchoredPosition = new Vector2(-10, -10);
            }
            if (open) b.onClick.AddListener(() => { SetScreen(null); Rig.TitleMode = false; S.Load(l); Rig.Fit(); });
        }

        public void ShowHowTo() => Hud.Modal("How it works",
            "Place a fixed supply of pieces so <b>every demand holds at the same time</b>. The budget is a hard cap.\n\n" +
            "<b>Road.</b> Joins road cells of the same height. A <b>ramp</b> on the lower cell joins a neighbour one level up. Two levels never join.\n" +
            "<b>Bridge.</b> A road cell on the river. Joins height-0 banks only.\n" +
            "<b>Pipe.</b> Water leaves the Reservoir and only flows to cells as low or lower. It never climbs.\n" +
            "<b>Pump.</b> A <i>powered</i> pump lets water rise one level. Unpowered, it is just a pipe. Every pump must be powered.\n" +
            "<b>Cable.</b> Carries power from the Generator. Ignores height.\n" +
            "<b>Culvert.</b> Spent automatically when a pipe or cable shares a road or bridge cell.\n\n" +
            "<color=#A9B0B8>Left click place · Right click remove · 1–6 pieces · Ctrl+Z / Ctrl+Y undo/redo · R reset · H hint · Space report · Q W E T overlays</color>",
            ("Got it", null, true));

        public void ShowCredits() => Hud.Modal("Credits",
            "<b>Design, code, in-house art and audio:</b> Aditya Pangarkar\n\n" +
            "Road, town, pathway and object art — <b>Screaming Brain Studios</b> (CC0). Roads recoloured; buildings composed from wall and roof tiles.\n" +
            "Interface sounds — <b>ObsydianX</b>, Interface SFX Pack 1 (CC0).\n" +
            "Fonts — <b>Space Grotesk</b> (Florian Karsten) and <b>Atkinson Hyperlegible</b> (Braille Institute), SIL Open Font License 1.1.\n" +
            "River, bridges, ramps, pumps, reservoir, generator, pipes, cables, storm, water, pump hum and music: made in-house.",
            ("Close", null, true));

        public void ShowSettings()
        {
            var v = S.Save;
            string Pct(float x) => $"{Mathf.RoundToInt(x * 100)}%";
            System.Action reopen = ShowSettings;
            var body = Hud.Modal("Settings", "", ("Done", () => S.WriteSave(), true));
            void Row(string label, string value, System.Action minus, System.Action plus)
            {
                var r = UiKit.Stretch(body, label); UiKit.Layout<HorizontalLayoutGroup>(r, 10, new RectOffset(0, 0, 0, 0), TextAnchor.MiddleLeft); UiKit.Le(r, -1, 50);
                UiKit.Le(UiKit.Text(r, label, 20, align: TextAlignmentOptions.MidlineLeft), -1, -1, 1);
                if (minus != null) UiKit.Button(r, "–", () => { minus(); S.WriteSave(); reopen(); }, w: 50, h: 44);
                UiKit.Le(UiKit.Text(r, value, 20, UiKit.Head, UiKit.Paper, TextAlignmentOptions.Midline), 90);
                UiKit.Button(r, minus != null ? "+" : "Toggle", () => { plus(); S.WriteSave(); reopen(); }, w: minus != null ? 50 : 110, h: 44);
            }
            Row("Music", Pct(v.Music), () => v.Music = Mathf.Max(0, v.Music - .1f), () => v.Music = Mathf.Min(1, v.Music + .1f));
            Row("Ambience", Pct(v.Ambience), () => v.Ambience = Mathf.Max(0, v.Ambience - .1f), () => v.Ambience = Mathf.Min(1, v.Ambience + .1f));
            Row("Effects", Pct(v.Sfx), () => v.Sfx = Mathf.Max(0, v.Sfx - .1f), () => v.Sfx = Mathf.Min(1, v.Sfx + .1f));
            Row("Reduce motion (no rain or lightning)", v.ReduceMotion ? "On" : "Off", null, () => v.ReduceMotion = !v.ReduceMotion);
            Row("Open every district (playtesters, reviewers)", v.UnlockAll ? "On" : "Off", null, () => { v.UnlockAll = !v.UnlockAll; if (_select.gameObject.activeSelf) ShowSelect(); });
            Row("Fullscreen", UnityEngine.Screen.fullScreen ? "On" : "Off", null, () => UnityEngine.Screen.fullScreen = !UnityEngine.Screen.fullScreen);
        }
    }
}

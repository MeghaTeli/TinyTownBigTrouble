using System.Collections.Generic;
using System.Linq;
using TMPro;
using TTBT.Core;
using UnityEngine;
using UnityEngine.UI;

namespace TTBT.Game
{
    /// <summary>In-district HUD: demands with live reasons, toolbar with remaining budget, overlays, hint, report, solved card.</summary>
    public sealed class HudView : MonoBehaviour
    {
        public BoardView Board; public MenuView Menus; public CameraRig Rig;
        Canvas _canvas; RectTransform _root, _demandList, _pieces, _tip, _toast, _modal, _modalBody, _modalBtns;
        TextMeshProUGUI _lvlId, _lvlName, _lvlTier, _hintText, _hintStep, _tipText, _toastText, _modalTitle, _modalText;
        Button _undo, _redo, _van, _build; TMP_Text _vanLabel, _buildLabel; RectTransform _demandsPanel, _toolbar;
        ModeController.Mode _mode = ModeController.Mode.Plan; bool _inTown, _canPlanHere, _building;
        RectTransform _buildBar, _buildFill; TMP_Text _buildText; readonly Dictionary<float, Button> _speedBtns = new Dictionary<float, Button>();
        readonly Dictionary<string, Button> _ov = new Dictionary<string, Button>();
        readonly Dictionary<Piece, (Button b, TextMeshProUGUI n, Image bg)> _pieceBtns = new Dictionary<Piece, (Button, TextMeshProUGUI, Image)>();
        float _toastUntil;
        GameSession S => GameSession.I;
        public bool ModalOpen => _modal && _modal.gameObject.activeSelf;

        void Awake() => Build();

        /// <summary>Editor scene preview: the HUD built and filled for the GameSession's preview district.</summary>
        public void EditorPreview(bool visible) { Build(); OnLevel(); Refresh(); Show(visible); }

        void Build()
        {
            UiKit.KillBaked(transform, "HUD");
            _canvas = UiKit.MakeCanvas("HUD", 10); _canvas.transform.SetParent(transform, false); UiKit.TagPreview(_canvas.gameObject);
            _ov.Clear(); _pieceBtns.Clear();
            _root = UiKit.Stretch(_canvas.transform, "Root");
            BuildTop(); BuildDemands(); BuildToolbar(); BuildBuildBar(); BuildTip(); BuildModal(_canvas.transform);
            Show(false);
        }

        void OnEnable() { S.LevelLoaded += OnLevel; S.Simulated += Refresh; S.Toast += Toast; S.Solved += OnSolved; }
        void OnDisable() { if (S) { S.LevelLoaded -= OnLevel; S.Simulated -= Refresh; S.Toast -= Toast; S.Solved -= OnSolved; } }

        public void Show(bool on) { _root.gameObject.SetActive(on); }

        // ---------------- build ----------------
        void BuildTop()
        {
            var bar = UiKit.Rect(_root, "TopBar", new Vector2(0, 1), new Vector2(1, 1), new Vector2(.5f, 1), Vector2.zero, new Vector2(0, 76));
            var hl = UiKit.Layout<HorizontalLayoutGroup>(bar, 14, new RectOffset(18, 18, 12, 12), TextAnchor.MiddleLeft);
            UiKit.Button(bar, "‹ Map", () => Menus.ShowSelect(), h: 48);
            // Survey, Plan, Build: leave the district for the van, or start planning where the van is parked
            _van = UiKit.Button(bar, "‹ Van", () => { var m = ModeController.I; if (!m) return; if (m.Current == ModeController.Mode.Travel) m.PlanHere(); else m.ToTravel(); }, h: 48);
            _vanLabel = _van.GetComponentInChildren<TMP_Text>(); _van.gameObject.SetActive(false);
            _lvlId = UiKit.Text(bar, "", 22, UiKit.Head, UiKit.Ochre, TextAlignmentOptions.MidlineLeft); UiKit.Le(_lvlId, 50);
            _lvlName = UiKit.Text(bar, "", 32, UiKit.Head, UiKit.Paper, TextAlignmentOptions.MidlineLeft); UiKit.Le(_lvlName, -1, -1, 1);
            _lvlTier = UiKit.Text(bar, "", 18, UiKit.Body, UiKit.Mute, TextAlignmentOptions.MidlineLeft); UiKit.Le(_lvlTier, 120);
            _clock = UiKit.Text(bar, "", 18, UiKit.Body, UiKit.Mute, TextAlignmentOptions.MidlineRight); UiKit.Le(_clock, 190);   // time of day and weather
            foreach (var o in new[] { "height", "road", "water", "power" }) { var k = o; _ov[o] = UiKit.IconButton(bar, $"../UI/Icons/btn_overlay_{o}", () => ToggleOverlay(k)); }
            UiKit.IconButton(bar, "../UI/Icons/btn_settings", () => Menus.ShowSettings());
        }

        void BuildDemands()
        {
            var p = _demandsPanel = UiKit.Rect(_root, "Demands", new Vector2(0, 1), new Vector2(0, 1), new Vector2(0, 1), new Vector2(18, -90), new Vector2(380, 0));
            UiKit.PanelBg(p); var vl = UiKit.Layout<VerticalLayoutGroup>(p, 8, new RectOffset(18, 18, 16, 16));
            p.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            UiKit.Text(p, "DEMANDS", 16, UiKit.Head, UiKit.Mute);
            _demandList = UiKit.Stretch(p, "List"); UiKit.Layout<VerticalLayoutGroup>(_demandList, 6, new RectOffset(0, 0, 0, 0));
            var row = UiKit.Stretch(p, "Row"); UiKit.Layout<HorizontalLayoutGroup>(row, 8, new RectOffset(0, 0, 4, 0));
            UiKit.Button(row, "Report", ShowReport, "../UI/Icons/btn_report", h: 40, fontSize: 18);
            var hb = UiKit.Button(row, "Hint", () => S.NextHint(), "../UI/Icons/btn_hint", h: 40, fontSize: 18);
            _hintStep = UiKit.Text(hb.transform, "", 16, UiKit.Body, UiKit.Mute, TextAlignmentOptions.Midline); UiKit.Le(_hintStep, 34);
            _hintText = UiKit.Text(p, "", 17, UiKit.Body, UiKit.Paper); _hintText.gameObject.SetActive(false);
        }

        void BuildToolbar()
        {
            var t = _toolbar = UiKit.Rect(_root, "Toolbar", new Vector2(.5f, 0), new Vector2(.5f, 0), new Vector2(.5f, 0), new Vector2(0, 18), new Vector2(0, 112));
            UiKit.PanelBg(t); UiKit.Layout<HorizontalLayoutGroup>(t, 10, new RectOffset(14, 14, 12, 12), TextAnchor.MiddleCenter);
            t.gameObject.AddComponent<ContentSizeFitter>().horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            _pieces = UiKit.Stretch(t, "Pieces"); UiKit.Layout<HorizontalLayoutGroup>(_pieces, 10, new RectOffset(0, 0, 0, 0), TextAnchor.MiddleCenter);
            var sep = UiKit.Img(t, "Sep", null, new Color(1, 1, 1, .2f)); UiKit.Le(sep, 2, 60);
            _undo = UiKit.IconButton(t, "../UI/Icons/btn_undo", () => S.Undo(), 56);
            _redo = UiKit.IconButton(t, "../UI/Icons/btn_redo", () => S.Redo(), 56);
            UiKit.IconButton(t, "../UI/Icons/btn_reset", () => S.ResetDistrict(), 56);
            // Build: only when the plan works (every demand, every pump powered). Instant until W4's crew arrives.
            _build = UiKit.Button(t, "Build", () => S.Build(), accent: true, h: 56);
            _buildLabel = _build.GetComponentInChildren<TMP_Text>(); _build.gameObject.SetActive(false);
        }

        /// <summary>While the crew builds (§5.3): a slim progress bar, speed buttons and Skip, in place of the toolbar.</summary>
        void BuildBuildBar()
        {
            var b = _buildBar = UiKit.Rect(_root, "BuildBar", new Vector2(.5f, 0), new Vector2(.5f, 0), new Vector2(.5f, 0), new Vector2(0, 18), new Vector2(760, 84));
            UiKit.PanelBg(b); UiKit.Layout<HorizontalLayoutGroup>(b, 12, new RectOffset(18, 18, 14, 14), TextAnchor.MiddleCenter);
            var left = UiKit.Rect(b, "Progress", Vector2.zero, Vector2.zero, new Vector2(.5f, .5f), Vector2.zero, new Vector2(10, 56)); UiKit.Le(left, -1, 56, 1);
            UiKit.Layout<VerticalLayoutGroup>(left, 6, new RectOffset(0, 0, 0, 0));
            _buildText = UiKit.Text(left, "", 18, UiKit.Body, UiKit.Paper);
            var track = UiKit.Rect(left, "Track", Vector2.zero, Vector2.zero, new Vector2(.5f, .5f), Vector2.zero, new Vector2(10, 10)); UiKit.Le(track, -1, 10, 1);
            UiKit.Img(track, "Bg", null, new Color(1, 1, 1, .15f)); var bg = (RectTransform)track.GetChild(0); bg.anchorMin = Vector2.zero; bg.anchorMax = Vector2.one; bg.offsetMin = bg.offsetMax = Vector2.zero;
            UiKit.Img(track, "Fill", null, UiKit.Ochre); _buildFill = (RectTransform)track.GetChild(1);
            _buildFill.anchorMin = Vector2.zero; _buildFill.anchorMax = new Vector2(0, 1); _buildFill.offsetMin = _buildFill.offsetMax = Vector2.zero;
            foreach (var sp in new[] { 1f, 2f, 4f }) { var s = sp; _speedBtns[s] = UiKit.Button(b, $"{s:0}x", () => { if (CrewDirector.I) CrewDirector.I.SetSpeed(s); }, h: 48, fontSize: 18); }
            UiKit.Button(b, "Skip", () => { if (CrewDirector.I) CrewDirector.I.Skip(); }, accent: true, h: 48, fontSize: 18);
            b.gameObject.SetActive(false);
        }

        void BuildTip()
        {
            _tip = UiKit.Rect(_canvas.transform, "Tooltip", Vector2.zero, Vector2.zero, new Vector2(0, 1), Vector2.zero, new Vector2(360, 10));
            UiKit.PanelBg(_tip, "../UI/Panels/panel_dark"); UiKit.Layout<VerticalLayoutGroup>(_tip, 0, new RectOffset(12, 12, 8, 8));
            _tip.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            _tipText = UiKit.Text(_tip, "", 17); _tip.gameObject.SetActive(false);
            _toast = UiKit.Rect(_root, "Toast", new Vector2(.5f, 1), new Vector2(.5f, 1), new Vector2(.5f, 1), new Vector2(0, -90), new Vector2(620, 10));
            UiKit.PanelBg(_toast, "../UI/Panels/panel_dark"); UiKit.Layout<VerticalLayoutGroup>(_toast, 0, new RectOffset(16, 16, 10, 10));
            _toast.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            _toastText = UiKit.Text(_toast, "", 18, align: TextAlignmentOptions.Midline); _toast.gameObject.SetActive(false);
        }

        void BuildModal(Transform parent)
        {
            _modal = UiKit.Stretch(parent, "Modal"); UiKit.Img(_modal, "Dim", null, new Color(0.04f, 0.05f, 0.06f, 0.6f));
            var card = UiKit.Rect(_modal, "Card", new Vector2(.5f, .5f), new Vector2(.5f, .5f), new Vector2(.5f, .5f), Vector2.zero, new Vector2(760, 10));
            UiKit.PanelBg(card); UiKit.Layout<VerticalLayoutGroup>(card, 14, new RectOffset(32, 32, 28, 26));
            card.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            _modalTitle = UiKit.Text(card, "", 34, UiKit.Head);
            _modalBody = UiKit.Stretch(card, "Body"); UiKit.Layout<VerticalLayoutGroup>(_modalBody, 10, new RectOffset(0, 0, 0, 0));
            _modalText = UiKit.Text(_modalBody, "", 20, UiKit.Body, new Color32(214, 210, 200, 255));
            _modalBtns = UiKit.Stretch(card, "Buttons"); UiKit.Layout<HorizontalLayoutGroup>(_modalBtns, 10, new RectOffset(0, 0, 8, 0), TextAnchor.MiddleRight);
            _modal.gameObject.SetActive(false);
        }

        // ---------------- modal API (also used by MenuView) ----------------
        public RectTransform Modal(string title, string body, params (string label, System.Action fn, bool accent)[] buttons)
        {
            _modalTitle.text = title; _modalText.text = body; _modalText.gameObject.SetActive(!string.IsNullOrEmpty(body));
            for (int i = _modalBody.childCount - 1; i >= 1; i--) UiKit.Kill(_modalBody.GetChild(i).gameObject);
            UiKit.Clear(_modalBtns);
            foreach (var b in buttons) { var bb = b; UiKit.Button(_modalBtns, bb.label, () => { CloseModal(); bb.fn?.Invoke(); }, accent: bb.accent); }
            _modal.gameObject.SetActive(true); _modal.SetAsLastSibling(); return _modalBody;
        }
        public void CloseModal() { _modal.gameObject.SetActive(false); }

        // ---------------- refresh ----------------
        void OnLevel()
        {
            var lv = S.Level; _lvlId.text = lv.Id; _lvlName.text = lv.Name; _lvlTier.text = char.ToUpper(lv.Tier[0]) + lv.Tier.Substring(1);
            UiKit.Clear(_pieces); _pieceBtns.Clear();
            int key = 1;
            foreach (var p in Pieces.Placeable.Concat(new[] { Piece.Culvert }))
            {
                int k = key++;
                if (lv.Budget[p] <= 0) continue;
                var piece = p;
                var rt = UiKit.Rect(_pieces, p.ToString(), new Vector2(.5f, .5f), new Vector2(.5f, .5f), new Vector2(.5f, .5f), Vector2.zero, new Vector2(84, 88));
                var bg = UiKit.PanelBg(rt, "../UI/Panels/button"); var b = rt.gameObject.AddComponent<Button>(); b.targetGraphic = bg; UiKit.Le(rt, 84, 88);
                var icon = UiKit.Img(rt, "Icon", $"../UI/Icons/piece_{Budget.ToName(p)}"); var irt = (RectTransform)icon.transform;
                irt.anchorMin = irt.anchorMax = new Vector2(.5f, 1); irt.pivot = new Vector2(.5f, 1); irt.sizeDelta = new Vector2(52, 52); irt.anchoredPosition = new Vector2(0, -6);
                var n = UiKit.Text(rt, "0", 24, UiKit.Head, UiKit.Paper, TextAlignmentOptions.Bottom); ((RectTransform)n.transform).offsetMin = new Vector2(0, 2);
                var kt = UiKit.Text(rt, p == Piece.Culvert ? "auto" : k.ToString(), 13, UiKit.Body, UiKit.Mute); ((RectTransform)kt.transform).offsetMin = new Vector2(7, 0); ((RectTransform)kt.transform).offsetMax = new Vector2(0, -3);
                if (p != Piece.Culvert) b.onClick.AddListener(() => { S.Tool = piece; RefreshToolbar(); S.UiSfx("SFX/sfx_hover"); });
                else b.interactable = false;
                _pieceBtns[p] = (b, n, bg);
            }
            _hintText.gameObject.SetActive(false); _hintStep.text = "";
            Show(true);
        }

        public void RefreshToolbar()
        {
            foreach (var kv in _pieceBtns)
            {
                int rem = S.Grid.Remaining(kv.Key);
                kv.Value.n.text = rem.ToString(); kv.Value.n.color = rem > 0 ? UiKit.Paper : UiKit.Red;
                kv.Value.bg.sprite = TTBTAssets.I.Sprite(kv.Key == S.Tool ? "../UI/Panels/button_hover" : "../UI/Panels/button");
                kv.Value.bg.color = rem > 0 || kv.Key == S.Tool ? Color.white : new Color(1, 1, 1, .45f);
            }
            _undo.interactable = S.History.UndoCount > 0 && !S.Built; _redo.interactable = S.History.RedoCount > 0 && !S.Built;
            if (_build)
            {
                _build.gameObject.SetActive(_inTown && S.DeferSolve);
                _build.interactable = S.Sim != null && S.Sim.Solved && !S.Built;
                _buildLabel.text = S.Built ? "Built" : "Build";
            }
        }

        void Refresh()
        {
            if (S.Level == null) return;
            RefreshToolbar();
            UiKit.Clear(_demandList);
            foreach (var rep in S.Sim.Report)
            {
                var row = UiKit.Stretch(_demandList, "Demand"); UiKit.Layout<HorizontalLayoutGroup>(row, 10, new RectOffset(0, 0, 4, 4));
                var ic = UiKit.Img(row, "State", rep.Met ? "../UI/Icons/btn_check" : "../UI/Icons/btn_cross"); UiKit.Le(ic, 26, 26);
                string why = rep.Met ? "" : rep.Text.StartsWith(rep.Label) ? rep.Text.Substring(rep.Label.Length).TrimStart(':', '—', ' ') : rep.Text;
                if (why.Length > 0) why = char.ToUpper(why[0]) + why.Substring(1);
                var t = UiKit.Text(row, $"<b>{rep.Label}</b>{(rep.Met ? "" : $"\n<size=16><color=#A9B0B8>{why}</color></size>")}", 19); UiKit.Le(t, 300, -1, 1);
            }
            if (S.HintText != null) { _hintText.text = S.HintText; _hintText.gameObject.SetActive(true); _hintStep.text = $"{S.HintStep}/3"; }
            foreach (var kv in _ov) kv.Value.image.sprite = TTBTAssets.I.Sprite(IsOn(kv.Key) ? "../UI/Panels/button_hover" : "../UI/Panels/button");
        }

        bool IsOn(string o) => o switch { "height" => Board.ShowHeights, "road" => Board.ShowRoad, "water" => Board.ShowWater, _ => Board.ShowPower };

        public void ToggleOverlay(string o)
        {
            switch (o) { case "height": Board.ShowHeights = !Board.ShowHeights; break; case "road": Board.ShowRoad = !Board.ShowRoad; break; case "water": Board.ShowWater = !Board.ShowWater; break; default: Board.ShowPower = !Board.ShowPower; break; }
            Board.Redraw(); Refresh();
        }

        public void SetTooltip(string text, bool ok, Vector2 screen)
        {
            if (!_tip) return;
            bool on = text != null && !ModalOpen && _root.gameObject.activeSelf; _tip.gameObject.SetActive(on); if (!on) return;
            _tipText.text = text; _tipText.color = ok ? UiKit.Paper : new Color32(255, 200, 190, 255);
            float k = 1920f / Mathf.Max(1, Screen.width) * 0.5f + 1080f / Mathf.Max(1, Screen.height) * 0.5f;
            _tip.anchoredPosition = screen * k + new Vector2(18, -18);
        }

        /// <summary>Per-mode HUD (Docs/Design/SURVEY_PLAN_BUILD.md §5): Travel shows the top bar only (no puzzle panels),
        /// Survey shows nothing but the top bar while the camera settles, Plan shows everything plus Build and "‹ Van".</summary>
        public void SetMode(ModeController.Mode mode, bool inTown, bool canPlanHere, bool building = false)
        {
            if (mode == _mode && inTown == _inTown && canPlanHere == _canPlanHere && building == _building) return;
            _mode = mode; _inTown = inTown; _canPlanHere = canPlanHere; _building = building;
            bool plan = mode == ModeController.Mode.Plan, crew = building && CrewDirector.I;
            if (_demandsPanel) _demandsPanel.gameObject.SetActive(plan && !crew);
            if (_toolbar) _toolbar.gameObject.SetActive(plan && !crew);
            if (_buildBar) _buildBar.gameObject.SetActive(plan && crew);
            foreach (var b in _ov.Values) b.gameObject.SetActive(plan);
            if (_van)
            {
                _van.gameObject.SetActive(inTown && mode != ModeController.Mode.Survey && !building);
                _vanLabel.text = mode == ModeController.Mode.Travel ? "Plan here" : "‹ Van";
                _van.interactable = mode != ModeController.Mode.Travel || canPlanHere;
            }
            if (!plan) SetTooltip(null, false, Vector2.zero);
            if (S && S.Level != null && S.Grid != null) RefreshToolbar();
        }

        public void Toast(string msg) { _toastText.text = msg; _toast.gameObject.SetActive(true); _toastUntil = Time.time + 2.2f; }
        TMP_Text _clock;
        void Update()
        {
            if (_toast && _toast.gameObject.activeSelf && Time.time > _toastUntil) _toast.gameObject.SetActive(false);
            if (_clock) _clock.text = EnvironmentDirector.I ? EnvironmentDirector.I.Label : "";
            var crew = CrewDirector.I;
            if (_buildBar && _buildBar.gameObject.activeSelf && crew)
            {
                _buildText.text = crew.Stage;
                _buildFill.anchorMax = new Vector2(Mathf.Clamp01(crew.Progress), 1);
                foreach (var kv in _speedBtns) kv.Value.image.sprite = TTBTAssets.I.Sprite(Mathf.Approximately(kv.Key, crew.Speed) ? "../UI/Panels/button_hover" : "../UI/Panels/button");
            }
        }

        public void ShowReport()
        {
            var used = S.Grid.Used(); var b = S.Level.Budget;
            var bud = string.Join(" · ", System.Enum.GetValues(typeof(Piece)).Cast<Piece>().Where(p => b[p] > 0).Select(p => $"{p} {used[p]}/{b[p]}"));
            var body = Modal("Simulation report", "", ("Close", null, true));
            // One row per demand with the same check/cross icons as the Demands panel.
            // (The game fonts have no tick/cross glyphs (U+2713, U+2717), so text symbols would render as empty boxes.)
            foreach (var r in S.Sim.Report)
            {
                var row = UiKit.Stretch(body, "Line"); UiKit.Layout<HorizontalLayoutGroup>(row, 10, new RectOffset(0, 0, 2, 2));
                UiKit.Le(UiKit.Img(row, "State", r.Met ? "../UI/Icons/btn_check" : "../UI/Icons/btn_cross"), 26, 26);
                UiKit.Le(UiKit.Text(row, r.Text, 20, UiKit.Body, new Color32(214, 210, 200, 255)), -1, -1, 1);
            }
            UiKit.Text(body, $"\nBudget used: {bud}\nWet cells {S.Sim.Wet.Count} · live cables {S.Sim.Live.Count} · powered pumps {S.Sim.Powered.Count}. Same layout, same report, every time.", 20, UiKit.Body, new Color32(169, 176, 184, 255));
        }

        void OnSolved()
        {
            var used = S.Grid.Used().Total; var budget = S.Level.Budget.Total; var t = S.ElapsedSeconds;
            var next = S.NextUnlocked(); var lv = S.Level;
            string stats = $"<size=30><b>{used}/{budget}</b></size> pieces    <size=30><b>{(int)t / 60}:{(int)t % 60:00}</b></size> time    <size=30><b>{S.Undos}</b></size> undos    <size=30><b>{S.HintsUsed}</b></size> hint steps";
            string solver = $"<size=17><color=#A9B0B8>The solver found {(lv.Distinct == 1 ? "exactly one minimal layout" : lv.Distinct + " minimal layouts")} for this district; building each demand by its cheapest route works in {lv.GreedyWins} of {lv.GreedyRuns} orders.</color></size>";
            Invoke(nameof(Delayed), 1.5f);
            _pending = () =>
            {
                var btns = new List<(string, System.Action, bool)> { ("Stay here", null, false), ("District map", () => Menus.ShowSelect(), false) };
                if (ModeController.I && ModeController.I.CanTravel) btns.Add(("Back to the van", () => ModeController.I.ToTravel(), false));
                if (next != null) btns.Add(("Next: " + next.Name, () => S.Load(next), true));
                Modal($"<color=#7EB076>{lv.Name}</color> is running again","Every demand holds at once, inside the budget.\n\n" + stats + "\n\n" + solver, btns.ToArray());
            };
        }
        System.Action _pending; void Delayed() => _pending?.Invoke();
    }
}

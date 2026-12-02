using System;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace TTBT.Game
{
    /// <summary>Tiny factory for code-built uGUI so the scene needs no hand-wired prefabs. Reference resolution 1920x1080.</summary>
    public static class UiKit
    {
        public static readonly Color Ink = new Color32(23, 28, 35, 255), Slate = new Color32(43, 51, 61, 240), Panel = new Color32(53, 62, 74, 255),
            Paper = new Color32(232, 228, 218, 255), Mute = new Color32(169, 176, 184, 255), Ochre = new Color32(217, 164, 65, 255),
            Red = new Color32(208, 87, 75, 255), Green = new Color32(126, 176, 118, 255);

        static TMP_FontAsset _head, _body, _bold;
        public static TMP_FontAsset Head => _head ? _head : (_head = TTBTAssets.I.headingTMP ? TTBTAssets.I.headingTMP : TMP_FontAsset.CreateFontAsset(TTBTAssets.I.headingFont));
        public static TMP_FontAsset Body => _body ? _body : (_body = TTBTAssets.I.bodyTMP ? TTBTAssets.I.bodyTMP : TMP_FontAsset.CreateFontAsset(TTBTAssets.I.bodyFont));
        public static TMP_FontAsset Bold => _bold ? _bold : (_bold = TTBTAssets.I.bodyBoldTMP ? TTBTAssets.I.bodyBoldTMP : TMP_FontAsset.CreateFontAsset(TTBTAssets.I.bodyBoldFont));

        public static void ResetFontCache() { _head = _body = _bold = null; }

        /// <summary>Destroy that also works in edit mode (scene preview).</summary>
        public static void Kill(UnityEngine.Object o) { if (!o) return; if (Application.isPlaying) UnityEngine.Object.Destroy(o); else UnityEngine.Object.DestroyImmediate(o); }

        /// <summary>Removes a scene-baked preview child (tagged EditorOnly) before the runtime copy is built.</summary>
        public static void KillBaked(Transform parent, string name)
        {
            for (int i = parent.childCount - 1; i >= 0; i--) { var c = parent.GetChild(i); if (c.name == name) { c.gameObject.SetActive(false); Kill(c.gameObject); } }
        }

        /// <summary>Marks an object built in edit mode as preview-only: visible in the scene, stripped from player builds.</summary>
        public static void TagPreview(GameObject go) { if (!Application.isPlaying) go.tag = "EditorOnly"; }

        public static Canvas MakeCanvas(string name, int order)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            var c = go.GetComponent<Canvas>(); c.renderMode = RenderMode.ScreenSpaceOverlay; c.sortingOrder = order;
            var s = go.GetComponent<CanvasScaler>(); s.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; s.referenceResolution = new Vector2(1920, 1080); s.matchWidthOrHeight = 0.5f;
            return c;
        }

        public static RectTransform Rect(Transform parent, string name, Vector2 aMin, Vector2 aMax, Vector2 pivot, Vector2 pos, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform)); var rt = (RectTransform)go.transform; rt.SetParent(parent, false);
            rt.anchorMin = aMin; rt.anchorMax = aMax; rt.pivot = pivot; rt.anchoredPosition = pos; rt.sizeDelta = size; return rt;
        }

        public static RectTransform Stretch(Transform parent, string name) => Rect(parent, name, Vector2.zero, Vector2.one, new Vector2(.5f, .5f), Vector2.zero, Vector2.zero);

        public static Image Img(Transform parent, string name, string sprite, Color? color = null, bool sliced = false)
        {
            var rt = Stretch(parent, name); var im = rt.gameObject.AddComponent<Image>();
            if (sprite != null) im.sprite = TTBTAssets.I.Sprite(sprite);
            im.type = sliced ? Image.Type.Sliced : Image.Type.Simple; im.color = color ?? Color.white; im.preserveAspect = !sliced && sprite != null;
            return im;
        }

        public static Image PanelBg(RectTransform rt, string sprite = "../UI/Panels/panel")
        {
            var im = rt.gameObject.AddComponent<Image>(); im.sprite = TTBTAssets.I.Sprite(sprite); im.type = Image.Type.Sliced; return im;
        }

        public static TextMeshProUGUI Text(Transform parent, string text, float size, TMP_FontAsset font = null, Color? color = null, TextAlignmentOptions align = TextAlignmentOptions.TopLeft)
        {
            var rt = Stretch(parent, "Text"); var t = rt.gameObject.AddComponent<TextMeshProUGUI>();
            t.font = font ?? Body; t.text = text; t.fontSize = size; t.color = color ?? Paper; t.alignment = align; t.raycastTarget = false; t.richText = true;
            return t;
        }

        public static Button Button(Transform parent, string label, UnityAction onClick, string icon = null, bool accent = false, float w = 0, float h = 52, float fontSize = 22)
        {
            var rt = Rect(parent, "Btn " + label, new Vector2(.5f, .5f), new Vector2(.5f, .5f), new Vector2(.5f, .5f), Vector2.zero, new Vector2(w, h));
            var bg = PanelBg(rt, accent ? "../UI/Panels/button_accent" : "../UI/Panels/button");
            var b = rt.gameObject.AddComponent<Button>(); b.targetGraphic = bg;
            var sp = b.spriteState; sp.highlightedSprite = TTBTAssets.I.Sprite(accent ? "../UI/Panels/button_accent" : "../UI/Panels/button_hover"); b.spriteState = sp; b.transition = Selectable.Transition.SpriteSwap;
            var hl = rt.gameObject.AddComponent<HorizontalLayoutGroup>(); hl.padding = new RectOffset(16, 16, 6, 6); hl.spacing = 8; hl.childAlignment = TextAnchor.MiddleCenter;
            hl.childControlWidth = hl.childControlHeight = true; hl.childForceExpandWidth = false; hl.childForceExpandHeight = true;
            if (icon != null) { var im = Img(rt, "Icon", icon); var le = im.gameObject.AddComponent<LayoutElement>(); le.preferredWidth = le.preferredHeight = h * 0.5f; le.flexibleHeight = 0; }
            if (!string.IsNullOrEmpty(label))
            {
                var t = Text(rt, label, fontSize, Head, accent ? Ink : Paper, TextAlignmentOptions.Midline);
                t.gameObject.AddComponent<LayoutElement>();
            }
            if (w <= 0) { var f = rt.gameObject.AddComponent<ContentSizeFitter>(); f.horizontalFit = ContentSizeFitter.FitMode.PreferredSize; }
            var le2 = rt.gameObject.AddComponent<LayoutElement>(); le2.preferredHeight = h; if (w > 0) le2.preferredWidth = w;
            if (onClick != null) b.onClick.AddListener(onClick);
            b.onClick.AddListener(() => GameSession.I.UiSfx("SFX/sfx_ui_click"));
            return b;
        }

        public static Button IconButton(Transform parent, string icon, UnityAction onClick, float size = 48)
        {
            var rt = Rect(parent, "Icon " + icon, new Vector2(.5f, .5f), new Vector2(.5f, .5f), new Vector2(.5f, .5f), Vector2.zero, new Vector2(size, size));
            var bg = PanelBg(rt, "../UI/Panels/button"); var b = rt.gameObject.AddComponent<Button>(); b.targetGraphic = bg;
            var im = Img(rt, "Icon", icon); ((RectTransform)im.transform).offsetMin = new Vector2(7, 7); ((RectTransform)im.transform).offsetMax = new Vector2(-7, -7);
            var le = rt.gameObject.AddComponent<LayoutElement>(); le.preferredWidth = le.preferredHeight = size;
            b.onClick.AddListener(onClick); return b;
        }

        public static T Layout<T>(RectTransform rt, int spacing, RectOffset pad, TextAnchor align = TextAnchor.UpperLeft) where T : HorizontalOrVerticalLayoutGroup
        {
            var l = rt.gameObject.AddComponent<T>(); l.spacing = spacing; l.padding = pad; l.childAlignment = align;
            l.childControlWidth = l.childControlHeight = true; l.childForceExpandWidth = typeof(T) == typeof(VerticalLayoutGroup); l.childForceExpandHeight = false; return l;
        }

        public static void Clear(Transform t) { for (int i = t.childCount - 1; i >= 0; i--) Kill(t.GetChild(i).gameObject); }

        public static LayoutElement Le(Component c, float pw = -1, float ph = -1, float fw = -1)
        {
            var le = c.gameObject.GetComponent<LayoutElement>(); if (le == null) le = c.gameObject.AddComponent<LayoutElement>();
            if (pw >= 0) le.preferredWidth = pw; if (ph >= 0) le.preferredHeight = ph; if (fw >= 0) le.flexibleWidth = fw; return le;
        }
    }
}

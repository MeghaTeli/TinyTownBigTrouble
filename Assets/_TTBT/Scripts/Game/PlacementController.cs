using TTBT.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace TTBT.Game
{
    /// <summary>Mouse + keyboard. Converts the cursor to a cell, shows the ghost, places/removes. Owns no rules.</summary>
    public sealed class PlacementController : MonoBehaviour
    {
        public BoardView Board; public HudView Hud; public Camera Cam;
        public bool InputEnabled;
        Cell? _hover;
        GameSession S => GameSession.I;

        void Update()
        {
            if (!InputEnabled || S.Level == null || Mouse.current == null || ModeController.BlocksPlanning) { Board.SetGhost(null, default, S.Tool); Hud?.SetTooltip(null, false, Vector2.zero); return; }
            var kb = Keyboard.current; bool ctrl = kb != null && (kb.leftCtrlKey.isPressed || kb.rightCtrlKey.isPressed || kb.leftCommandKey.isPressed);
            if (kb != null && !Hud.ModalOpen)
            {
                for (int i = 0; i < 6; i++)
                    if (kb[Key.Digit1 + i].wasPressedThisFrame && S.Level.Budget[Pieces.Placeable[i]] > 0) { S.Tool = Pieces.Placeable[i]; Hud.RefreshToolbar(); }
                if (ctrl && kb.zKey.wasPressedThisFrame) { if (kb.shiftKey.isPressed) S.Redo(); else S.Undo(); }
                else if (ctrl && kb.yKey.wasPressedThisFrame) S.Redo();
                else if (kb.rKey.wasPressedThisFrame) S.ResetDistrict();
                else if (kb.hKey.wasPressedThisFrame) S.NextHint();
                else if (kb.spaceKey.wasPressedThisFrame) Hud.ShowReport();
                else if (kb.qKey.wasPressedThisFrame) Hud.ToggleOverlay("height");
                else if (kb.wKey.wasPressedThisFrame) Hud.ToggleOverlay("road");
                else if (kb.eKey.wasPressedThisFrame) Hud.ToggleOverlay("water");
                else if (kb.tKey.wasPressedThisFrame) Hud.ToggleOverlay("power");
            }
            if (kb != null && kb.escapeKey.wasPressedThisFrame)
            {
                if (Hud.ModalOpen) Hud.CloseModal();
                else if (ModeController.I && ModeController.I.CanTravel) ModeController.I.ToTravel();   // back into the van
                else Hud.Menus.ShowSelect();
                return;
            }

            bool overUI = EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
            Vector2 screen = Mouse.current.position.ReadValue();
            Vector2 world = Cam.ScreenToWorldPoint(screen);
            _hover = overUI || Hud.ModalOpen ? null : Board.Pick(world);
            if (_hover.HasValue)
            {
                var p = S.Preview(_hover.Value);
                Board.SetGhost(_hover, p, S.Tool);
                string text;
                if (p.Ok)
                {
                    var cur = S.Grid.Get(_hover.Value);
                    bool culvert = cur.Road != RoadKind.None && cur.Util == Utility.None && (S.Tool == Piece.Pipe || S.Tool == Piece.Cable);
                    text = $"{S.Tool} at {_hover.Value}, height {S.Level.HeightOf(_hover.Value)}.{(culvert ? " Spends a culvert." : "")}{(p.Warning != null ? " " + p.Warning : "")}";
                }
                else text = PlacementValidator.Sentence(p, S.Tool);
                Hud.SetTooltip(text, p.Ok, screen);
                if (Mouse.current.leftButton.wasPressedThisFrame) S.PlaceAt(_hover.Value);
                else if (Mouse.current.rightButton.wasPressedThisFrame) S.RemoveAt(_hover.Value);
            }
            else { Board.SetGhost(null, default, S.Tool); Hud.SetTooltip(null, false, screen); }
        }
    }
}

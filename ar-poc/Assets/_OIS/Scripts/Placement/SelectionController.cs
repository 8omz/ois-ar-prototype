using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace OIS.Placement
{
    /// <summary>
    /// Tracks selected furniture, applies/clears highlights, and handles Editor keyboard
    /// shortcuts (E/R rotate, Z/X or scroll scale, Delete remove, Escape deselect).
    /// </summary>
    public class SelectionController : MonoBehaviour
    {
        [SerializeField] private float rotateSpeedDegPerSec = 90f;
        [SerializeField] private float scaleSpeedPerSec = 0.75f;

        public PlacedFurniture Selected { get; private set; }

        public event Action<PlacedFurniture> OnSelectionChanged;
        public event Action<PlacedFurniture> OnSelectedModified;

        public void Select(PlacedFurniture item)
        {
            if (Selected == item)
            {
                OnSelectionChanged?.Invoke(Selected);
                return;
            }

            if (Selected != null)
                Selected.SetSelected(false);

            Selected = item;
            if (Selected != null)
                Selected.SetSelected(true);

            OnSelectionChanged?.Invoke(Selected);
        }

        public void Deselect() => Select(null);

        public void RotateSelected(float degrees)
        {
            if (Selected == null) return;
            Selected.RotateDegrees(degrees);
            OnSelectedModified?.Invoke(Selected);
        }

        public void AdjustScale(float delta)
        {
            if (Selected == null) return;
            Selected.AdjustScale(delta);
            OnSelectedModified?.Invoke(Selected);
        }

        public void DeleteSelected()
        {
            if (Selected == null) return;
            GameObject go = Selected.gameObject;
            Selected.SetSelected(false);
            Selected = null;
            OnSelectionChanged?.Invoke(null);
            Destroy(go);
        }

        private void Update()
        {
            if (Selected == null) return;

            bool modified = false;
            Keyboard kb = Keyboard.current;
            if (kb != null)
            {
                float dt = Time.deltaTime;
                if (kb.eKey.isPressed)
                {
                    Selected.RotateDegrees(-rotateSpeedDegPerSec * dt);
                    modified = true;
                }
                if (kb.rKey.isPressed)
                {
                    Selected.RotateDegrees(rotateSpeedDegPerSec * dt);
                    modified = true;
                }
                if (kb.zKey.isPressed)
                {
                    Selected.AdjustScale(-scaleSpeedPerSec * dt);
                    modified = true;
                }
                if (kb.xKey.isPressed)
                {
                    Selected.AdjustScale(scaleSpeedPerSec * dt);
                    modified = true;
                }
                if (kb.deleteKey.wasPressedThisFrame || kb.backspaceKey.wasPressedThisFrame)
                {
                    DeleteSelected();
                    return;
                }
                if (kb.escapeKey.wasPressedThisFrame)
                {
                    Deselect();
                    return;
                }
            }

            Mouse mouse = Mouse.current;
            if (mouse != null)
            {
                float scrollY = mouse.scroll.ReadValue().y;
                if (Mathf.Abs(scrollY) > 0.01f)
                {
                    Selected.AdjustScale(Mathf.Sign(scrollY) * 0.05f);
                    modified = true;
                }
            }

            if (modified)
                OnSelectedModified?.Invoke(Selected);
        }
    }
}

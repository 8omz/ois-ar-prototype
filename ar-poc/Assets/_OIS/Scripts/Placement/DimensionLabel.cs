using UnityEngine;
using UnityEngine.UI;

namespace OIS.Placement
{
    /// <summary>
    /// Formats and updates a UI text readout with selected item name, source badge, and cm dimensions.
    /// </summary>
    public class DimensionLabel : MonoBehaviour
    {
        [SerializeField] private Text labelText;
        [SerializeField] private SelectionController selectionController;

        public void Bind(Text targetText, SelectionController selection)
        {
            labelText = targetText;
            if (selectionController != null)
            {
                selectionController.OnSelectionChanged -= Refresh;
                selectionController.OnSelectedModified -= Refresh;
            }

            selectionController = selection;
            if (selectionController != null)
            {
                selectionController.OnSelectionChanged += Refresh;
                selectionController.OnSelectedModified += Refresh;
                Refresh(selectionController.Selected);
            }
        }

        private void OnDestroy()
        {
            if (selectionController != null)
            {
                selectionController.OnSelectionChanged -= Refresh;
                selectionController.OnSelectedModified -= Refresh;
            }
        }

        public void Refresh(PlacedFurniture item)
        {
            if (labelText == null) return;

            if (item == null)
            {
                labelText.text = "No item selected — tap a floor plane to place furniture.";
                return;
            }

            string title = item.Definition != null ? item.Definition.DisplayName : item.name;
            string badge = item.Definition != null ? item.Definition.SourceBadgeText : "Stock";
            string dims = item.GetFormattedDimensionsCm();
            labelText.text = $"{title}  [{badge}]\n{dims}  (Scale {item.CurrentScaleFactor:0.00}x)";
        }
    }
}

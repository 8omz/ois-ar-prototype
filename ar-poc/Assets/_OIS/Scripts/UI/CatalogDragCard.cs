using System;
using OIS.Catalog;
using OIS.Placement;
using UnityEngine;
using UnityEngine.EventSystems;

namespace OIS.UI
{
    /// <summary>
    /// Mobile-friendly Catalog card supporting BOTH direct Hold-and-Drag from the sheet
    /// into the 3D/AR floor space AND quick tap-to-place in front of the camera.
    /// </summary>
    public class CatalogDragCard : MonoBehaviour, IPointerClickHandler, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        private FurnitureDefinition _definition;
        private PlacementController _placement;
        private Action<FurnitureDefinition> _onDragStarted;
        private Action<FurnitureDefinition> _onQuickTapped;
        private bool _draggingItem;

        public void Configure(
            FurnitureDefinition definition,
            PlacementController placement,
            Action<FurnitureDefinition> onDragStarted,
            Action<FurnitureDefinition> onQuickTapped)
        {
            _definition = definition;
            _placement = placement;
            _onDragStarted = onDragStarted;
            _onQuickTapped = onQuickTapped;
        }

        public void OnBeginDrag(PointerEventData eventData)
        {
            if (_definition == null || _placement == null) return;
            _draggingItem = true;
            _onDragStarted?.Invoke(_definition);
            _ = _placement.BeginCatalogDragAsync(_definition, eventData.position);
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (!_draggingItem || _placement == null) return;
            _placement.UpdateCatalogDrag(eventData.position);
        }

        public void OnEndDrag(PointerEventData eventData)
        {
            if (!_draggingItem || _placement == null) return;
            _placement.EndCatalogDrag();
            _draggingItem = false;
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            if (_draggingItem || eventData.dragging || _definition == null) return;
            _onQuickTapped?.Invoke(_definition);
        }
    }
}

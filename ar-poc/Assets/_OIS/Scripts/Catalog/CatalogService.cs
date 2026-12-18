using System;
using System.Collections.Generic;
using UnityEngine;

namespace OIS.Catalog
{
    public class CatalogService : MonoBehaviour
    {
        [SerializeField] private List<FurnitureDefinition> initialItems = new List<FurnitureDefinition>();

        private readonly List<FurnitureDefinition> _items = new List<FurnitureDefinition>();

        public IReadOnlyList<FurnitureDefinition> Items => _items;
        public FurnitureDefinition ActiveItem { get; private set; }

        public event Action OnCatalogChanged;
        public event Action<FurnitureDefinition> OnActiveItemChanged;

        private void Awake()
        {
            _items.Clear();
            foreach (FurnitureDefinition def in initialItems)
            {
                if (def != null)
                    _items.Add(def);
            }

            if (_items.Count > 0 && ActiveItem == null)
                ActiveItem = _items[0];
        }

        public void SetInitialItems(IEnumerable<FurnitureDefinition> definitions)
        {
            initialItems.Clear();
            _items.Clear();
            if (definitions != null)
            {
                foreach (FurnitureDefinition def in definitions)
                {
                    if (def == null) continue;
                    initialItems.Add(def);
                    _items.Add(def);
                }
            }

            if (_items.Count > 0)
                ActiveItem = _items[0];

            OnCatalogChanged?.Invoke();
            OnActiveItemChanged?.Invoke(ActiveItem);
        }

        public void SelectItem(string id)
        {
            foreach (FurnitureDefinition item in _items)
            {
                if (item != null && item.Id == id)
                {
                    ActiveItem = item;
                    OnActiveItemChanged?.Invoke(ActiveItem);
                    return;
                }
            }
        }

        public void SelectItem(FurnitureDefinition item)
        {
            if (item == null) return;
            if (!_items.Contains(item))
                _items.Add(item);
            ActiveItem = item;
            OnActiveItemChanged?.Invoke(ActiveItem);
        }

        public FurnitureDefinition RegisterGeneratedItem(
            string id,
            string displayName,
            string category,
            string glbPath,
            Vector3 realWorldSizeMeters,
            bool isPreGenerated,
            string providerName)
        {
            var def = ScriptableObject.CreateInstance<FurnitureDefinition>();
            def.Id = id;
            def.DisplayName = displayName;
            def.Category = string.IsNullOrEmpty(category) ? "AI Generated" : category;
            def.GlbPath = glbPath;
            def.RealWorldSizeMeters = realWorldSizeMeters;
            def.Source = isPreGenerated ? ItemSource.PreGenerated : ItemSource.Generated;
            def.ProviderName = providerName;

            _items.Add(def);
            ActiveItem = def;
            OnCatalogChanged?.Invoke();
            OnActiveItemChanged?.Invoke(ActiveItem);
            return def;
        }
    }
}

using UnityEngine;

namespace OIS.Catalog
{
    [CreateAssetMenu(fileName = "FurnitureItem", menuName = "OIS/Furniture Definition")]
    public class FurnitureDefinition : ScriptableObject
    {
        public string Id;
        public string DisplayName;
        public string Category = "Seating";
        public GameObject Prefab;
        public string GlbPath;
        public Vector3 RealWorldSizeMeters = new Vector3(0.8f, 0.8f, 0.8f);
        public ItemSource Source = ItemSource.Stock;
        public string ProviderName = "Kenney CC0";

        public string SourceBadgeText => Source switch
        {
            ItemSource.Generated => "AI · Live",
            ItemSource.PreGenerated => "AI · Pre-Generated",
            _ => "Stock · CC0"
        };

        public string ExportSourceTag => Source switch
        {
            ItemSource.Generated => "generated",
            ItemSource.PreGenerated => "pre-generated",
            _ => "stock"
        };
    }
}

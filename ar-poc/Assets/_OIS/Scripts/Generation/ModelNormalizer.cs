using OIS.Core;
using UnityEngine;

namespace OIS.Generation
{
    /// <summary>
    /// Normalizes runtime-loaded GLBs to a requested real-world height, places pivot at bottom-center,
    /// and attaches a fitted BoxCollider.
    /// </summary>
    public static class ModelNormalizer
    {
        public static GameObject NormalizeToFloorPivot(GameObject rawModel, float targetHeightMeters, string rootName)
        {
            var root = new GameObject(rootName);
            rawModel.transform.SetParent(root.transform, false);
            rawModel.transform.localPosition = Vector3.zero;
            rawModel.transform.localRotation = Quaternion.identity;
            rawModel.transform.localScale = Vector3.one;

            if (TryGetCombinedBounds(rawModel, out Bounds bounds))
            {
                float scale = ModelMath.ComputeUniformScaleForTargetHeight(bounds.size.y, targetHeightMeters);
                rawModel.transform.localScale = Vector3.one * scale;

                var offset = ModelMath.ComputeBottomCenterOffset(
                    bounds.min.y,
                    bounds.center.x,
                    bounds.center.z,
                    scale);

                rawModel.transform.localPosition = new Vector3(offset.OffsetX, offset.OffsetY, offset.OffsetZ);
            }

            AddFittedBoxCollider(root);
            return root;
        }

        public static void AddFittedBoxCollider(GameObject root)
        {
            if (root == null) return;
            BoxCollider col = root.GetComponent<BoxCollider>();
            if (col == null) col = root.AddComponent<BoxCollider>();

            if (TryGetCombinedBounds(root, out Bounds worldBounds))
            {
                col.center = root.transform.InverseTransformPoint(worldBounds.center);
                Vector3 lossy = root.transform.lossyScale;
                col.size = new Vector3(
                    lossy.x > 1e-4f ? worldBounds.size.x / lossy.x : worldBounds.size.x,
                    lossy.y > 1e-4f ? worldBounds.size.y / lossy.y : worldBounds.size.y,
                    lossy.z > 1e-4f ? worldBounds.size.z / lossy.z : worldBounds.size.z);
            }
            else
            {
                col.center = new Vector3(0f, 0.4f, 0f);
                col.size = new Vector3(0.6f, 0.8f, 0.6f);
            }
        }

        public static bool TryGetCombinedBounds(GameObject go, out Bounds combined)
        {
            combined = default;
            Renderer[] renderers = go.GetComponentsInChildren<Renderer>(true);
            bool found = false;
            foreach (Renderer r in renderers)
            {
                if (r == null) continue;
                if (!found)
                {
                    combined = r.bounds;
                    found = true;
                }
                else
                {
                    combined.Encapsulate(r.bounds);
                }
            }
            return found;
        }
    }
}

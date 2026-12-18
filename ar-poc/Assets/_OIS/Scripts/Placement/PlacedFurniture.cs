using System.Collections.Generic;
using OIS.Catalog;
using OIS.Core;
using UnityEngine;

namespace OIS.Placement
{
    /// <summary>
    /// Runtime instance state for placed furniture: normalized base scale, clamped multiplier,
    /// selection highlight via MaterialPropertyBlock, and live cm dimensions.
    /// </summary>
    public class PlacedFurniture : MonoBehaviour
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        private static readonly Color HighlightTint = new Color(0.84f, 0.94f, 0.86f, 1.0f);
        private static readonly Color HighlightEmission = new Color(0.05f, 0.12f, 0.07f, 1.0f);

        private readonly List<Renderer> _renderers = new List<Renderer>();
        private MaterialPropertyBlock _mpb;
        private GameObject _selectionRing;

        public string InstanceId { get; private set; }
        public FurnitureDefinition Definition { get; private set; }
        public Vector3 BaseScale { get; private set; } = Vector3.one;
        public float CurrentScaleFactor { get; private set; } = 1.0f;
        public bool IsSelected { get; private set; }

        public void Initialize(string instanceId, FurnitureDefinition definition, Vector3 baseScale)
        {
            InstanceId = instanceId;
            Definition = definition;
            BaseScale = baseScale == Vector3.zero ? Vector3.one : baseScale;
            CurrentScaleFactor = 1.0f;
            transform.localScale = BaseScale;
            CacheRenderers();
        }

        private void Awake()
        {
            _mpb = new MaterialPropertyBlock();
            CacheRenderers();
        }

        public void CacheRenderers()
        {
            _renderers.Clear();
            var all = new List<Renderer>();
            GetComponentsInChildren(true, all);
            foreach (Renderer r in all)
            {
                if (r != null && (_selectionRing == null || r.gameObject != _selectionRing))
                    _renderers.Add(r);
            }
        }

        public void SetScaleFactor(float factor)
        {
            CurrentScaleFactor = ScaleLimits.Clamp(factor);
            transform.localScale = BaseScale * CurrentScaleFactor;
        }

        public void AdjustScale(float delta)
        {
            SetScaleFactor(CurrentScaleFactor + delta);
        }

        public void RotateDegrees(float deltaY)
        {
            transform.Rotate(0f, deltaY, 0f, Space.World);
        }

        public void SetSelected(bool selected)
        {
            IsSelected = selected;
            if (_mpb == null) _mpb = new MaterialPropertyBlock();
            if (_renderers.Count == 0) CacheRenderers();

            foreach (Renderer r in _renderers)
            {
                if (r == null) continue;
                r.GetPropertyBlock(_mpb);
                if (selected)
                {
                    _mpb.SetColor(BaseColorId, HighlightTint);
                    _mpb.SetColor(ColorId, HighlightTint);
                    _mpb.SetColor(EmissionColorId, HighlightEmission);
                }
                else
                {
                    _mpb.Clear();
                }
                r.SetPropertyBlock(_mpb);
            }

            if (selected)
            {
                EnsureSelectionRing();
                _selectionRing.SetActive(true);
            }
            else if (_selectionRing != null)
            {
                _selectionRing.SetActive(false);
            }
        }

        private void EnsureSelectionRing()
        {
            if (_selectionRing != null) return;

            var ringGo = new GameObject("OIS_SelectionRing");
            ringGo.transform.SetParent(transform, false);
            ringGo.transform.localPosition = new Vector3(0f, 0.014f, 0f);
            ringGo.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);

            Vector3 size = GetWorldSizeMeters();
            float dia = Mathf.Clamp(Mathf.Max(size.x, size.z) * 1.15f, 0.45f, 2.4f);
            // Compensate for parent transform base scale so ring stays true world meters
            float parentScale = Mathf.Max(0.05f, transform.lossyScale.x);
            ringGo.transform.localScale = new Vector3(dia / parentScale, dia / parentScale, 1f);

            MeshFilter mf = ringGo.AddComponent<MeshFilter>();
            mf.sharedMesh = BuildQuadMesh();

            MeshRenderer mr = ringGo.AddComponent<MeshRenderer>();
            mr.sharedMaterial = CreateRingMaterial(new Color32(67, 89, 74, 230));
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            _selectionRing = ringGo;
        }

        internal static Material CreateRingMaterial(Color32 ringColor)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color");
            var mat = new Material(shader);
            Texture2D ringTex = BuildRingTexture(ringColor);
            mat.mainTexture = ringTex;
            if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", ringTex);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", Color.white);
            if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
            mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            mat.SetInt("_ZWrite", 0);
            mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            return mat;
        }

        internal static Mesh BuildQuadMesh()
        {
            var m = new Mesh { name = "OIS_RingQuad" };
            m.vertices = new[]
            {
                new Vector3(-0.5f, -0.5f, 0f),
                new Vector3( 0.5f, -0.5f, 0f),
                new Vector3( 0.5f,  0.5f, 0f),
                new Vector3(-0.5f,  0.5f, 0f)
            };
            m.uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) };
            m.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            m.RecalculateNormals();
            return m;
        }

        private static Texture2D BuildRingTexture(Color32 ringColor)
        {
            const int sz = 128;
            var tex = new Texture2D(sz, sz, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            var px = new Color32[sz * sz];
            float c = (sz - 1) * 0.5f;
            float outer = sz * 0.48f;
            float inner = sz * 0.40f;

            for (int y = 0; y < sz; y++)
            {
                for (int x = 0; x < sz; x++)
                {
                    float d = Vector2.Distance(new Vector2(x, y), new Vector2(c, c));
                    float aOuter = Mathf.Clamp01(outer + 0.7f - d);
                    float aInner = Mathf.Clamp01(d - inner + 0.7f);
                    float alpha = aOuter * aInner;
                    px[y * sz + x] = new Color32(ringColor.r, ringColor.g, ringColor.b, (byte)Mathf.RoundToInt(alpha * ringColor.a));
                }
            }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            return tex;
        }

        public Vector3 GetWorldSizeMeters()
        {
            if (_renderers.Count == 0) CacheRenderers();

            bool hasBounds = false;
            Bounds combined = default;
            foreach (Renderer r in _renderers)
            {
                if (r == null || !r.enabled) continue;
                if (!hasBounds)
                {
                    combined = r.bounds;
                    hasBounds = true;
                }
                else
                {
                    combined.Encapsulate(r.bounds);
                }
            }

            if (hasBounds)
                return combined.size;

            if (Definition != null && Definition.RealWorldSizeMeters != Vector3.zero)
                return Definition.RealWorldSizeMeters * CurrentScaleFactor;

            return Vector3.one * 0.5f * CurrentScaleFactor;
        }

        public string GetFormattedDimensionsCm()
        {
            Vector3 size = GetWorldSizeMeters();
            return Units.FormatDimensionsCm(size.x, size.z, size.y);
        }
    }
}

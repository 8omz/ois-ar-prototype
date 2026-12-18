using UnityEngine;

namespace OIS.Scan
{
    /// <summary>
    /// Identifies a procedurally constructed 3D Studio floor or wall surface and allows
    /// URP-compatible runtime color tinting without allocating duplicate materials.
    /// </summary>
    public class StudioSurface : MonoBehaviour
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");

        public bool IsWall;
        public string WallId = "";
        public string CurrentHex = "#EFECE6";

        private Renderer _renderer;
        private MaterialPropertyBlock _mpb;

        private void Awake()
        {
            _renderer = GetComponent<Renderer>();
            _mpb = new MaterialPropertyBlock();
        }

        public void ApplyColor(string hex)
        {
            if (string.IsNullOrWhiteSpace(hex)) return;
            CurrentHex = hex.Trim();

            if (!ColorUtility.TryParseHtmlString(CurrentHex, out Color color))
                color = new Color(0.937f, 0.925f, 0.902f, 1f);
            color.a = 1f;

            if (_renderer == null) _renderer = GetComponent<Renderer>();
            if (_mpb == null) _mpb = new MaterialPropertyBlock();
            if (_renderer == null) return;

            _renderer.GetPropertyBlock(_mpb);
            _mpb.SetColor(BaseColorId, color);
            _mpb.SetColor(ColorId, color);
            _renderer.SetPropertyBlock(_mpb);
        }
    }
}

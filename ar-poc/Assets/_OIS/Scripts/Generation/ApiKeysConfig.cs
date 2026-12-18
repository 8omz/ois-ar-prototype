using UnityEngine;

namespace OIS.Generation
{
    /// <summary>
    /// Holds optional local API keys. Real keys live only in gitignored Secrets/ApiKeys.asset.
    /// </summary>
    [CreateAssetMenu(fileName = "ApiKeys", menuName = "OIS/Secrets Config")]
    public class ApiKeysConfig : ScriptableObject
    {
        [Tooltip("Leave empty for $0 offline/cached mode.")]
        public string MeshyApiKey = "";
    }
}

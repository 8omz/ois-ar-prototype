using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using GLTFast;
using UnityEngine;

namespace OIS.Generation
{
    /// <summary>
    /// Runtime GLB loader powered by Unity glTFast.
    /// </summary>
    public class GlbLoader : MonoBehaviour
    {
        public async Task<GameObject> LoadAsync(string glbFilePath, CancellationToken ct)
        {
            if (string.IsNullOrEmpty(glbFilePath) || !File.Exists(glbFilePath))
            {
                Debug.LogError($"[OIS] GLB file not found: {glbFilePath}");
                return null;
            }

            byte[] data = File.ReadAllBytes(glbFilePath);
            ct.ThrowIfCancellationRequested();

            var gltf = new GltfImport();
            bool loaded = await gltf.LoadGltfBinary(data, new Uri(glbFilePath), cancellationToken: ct);
            if (!loaded)
            {
                Debug.LogError($"[OIS] glTFast failed to parse {glbFilePath}");
                return null;
            }

            var container = new GameObject(Path.GetFileNameWithoutExtension(glbFilePath));
            bool instantiated = await gltf.InstantiateMainSceneAsync(container.transform, ct);
            if (!instantiated)
            {
                Destroy(container);
                Debug.LogError($"[OIS] glTFast failed to instantiate {glbFilePath}");
                return null;
            }

            return container;
        }
    }
}

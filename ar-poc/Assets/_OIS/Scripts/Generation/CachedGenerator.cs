using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using UnityEngine;

namespace OIS.Generation
{
    /// <summary>
    /// Zero-cost cached/pre-generated GLB provider reading StreamingAssets/Generated/manifest.json.
    /// Always sets IsPreGenerated = true on locally cached assets.
    /// </summary>
    public sealed class CachedGenerator : IModelGenerator
    {
        public async Task<GeneratedModel> GenerateAsync(
            GenerationRequest request,
            IProgress<float> progress,
            CancellationToken ct)
        {
            if (request == null) throw new ArgumentNullException(nameof(request));

            string generatedDir = Path.Combine(Application.streamingAssetsPath, "Generated");
            string manifestPath = Path.Combine(generatedDir, "manifest.json");

            if (!File.Exists(manifestPath))
                throw new FileNotFoundException($"Cached generation manifest not found at {manifestPath}");

            progress?.Report(0.15f);
            string json = File.ReadAllText(manifestPath);
            CachedManifest manifest = JsonConvert.DeserializeObject<CachedManifest>(json);

            if (manifest?.items == null || manifest.items.Count == 0)
                throw new InvalidOperationException("Cached manifest contains no entries.");

            CachedManifestEntry match = FindBestMatch(manifest, request.Prompt);

            // Brief async progress simulation so the UI progress bar behaves identically to live polling
            for (int step = 1; step <= 4; step++)
            {
                ct.ThrowIfCancellationRequested();
                await Task.Delay(180, ct);
                progress?.Report(0.25f + step * 0.18f);
            }

            string glbFullPath = Path.Combine(generatedDir, match.glbFile);
            if (!File.Exists(glbFullPath))
                throw new FileNotFoundException($"Cached GLB missing: {glbFullPath}");

            progress?.Report(1.0f);
            return new GeneratedModel
            {
                Id = match.id,
                DisplayName = match.displayName,
                Category = match.category,
                GlbPath = glbFullPath,
                Provider = string.IsNullOrEmpty(match.provider) ? "Pre-Generated Cache" : match.provider,
                TaskId = $"cached-{match.id}",
                CreatedUtc = DateTime.UtcNow,
                IsPreGenerated = true,
                TargetHeightCm = match.targetHeightCm > 0 ? match.targetHeightCm : request.TargetHeightCm
            };
        }

        private static CachedManifestEntry FindBestMatch(CachedManifest manifest, string prompt)
        {
            if (string.IsNullOrWhiteSpace(prompt))
                return manifest.items[0];

            string lower = prompt.ToLowerInvariant();
            CachedManifestEntry best = manifest.items[0];
            int bestScore = -1;

            foreach (CachedManifestEntry entry in manifest.items)
            {
                int score = 0;
                if (entry.keywords != null)
                {
                    foreach (string kw in entry.keywords)
                    {
                        if (!string.IsNullOrEmpty(kw) && lower.Contains(kw.ToLowerInvariant()))
                            score++;
                    }
                }
                if (score > bestScore)
                {
                    bestScore = score;
                    best = entry;
                }
            }

            return best;
        }
    }
}

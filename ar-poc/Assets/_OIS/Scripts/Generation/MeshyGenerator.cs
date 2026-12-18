using System;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace OIS.Generation
{
    /// <summary>
    /// Async Meshy OpenAPI v2 text-to-3D client. Automatically falls back to CachedGenerator
    /// when no Meshy API key is configured (default $0 mode).
    /// </summary>
    public sealed class MeshyGenerator : IModelGenerator
    {
        private const string Endpoint = "https://api.meshy.ai/openapi/v2/text-to-3d";
        private static readonly HttpClient Http = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };

        private readonly string _apiKey;
        private readonly CachedGenerator _fallback = new CachedGenerator();

        public MeshyGenerator(ApiKeysConfig keys)
        {
            _apiKey = keys != null ? keys.MeshyApiKey?.Trim() : string.Empty;
        }

        public bool HasApiKey => !string.IsNullOrEmpty(_apiKey);

        public async Task<GeneratedModel> GenerateAsync(
            GenerationRequest request,
            IProgress<float> progress,
            CancellationToken ct)
        {
            if (!HasApiKey)
            {
                return await _fallback.GenerateAsync(request, progress, ct);
            }

            try
            {
                progress?.Report(0.05f);
                string taskId = await CreatePreviewTaskAsync(request.Prompt, ct);
                string glbUrl = await PollUntilSucceededAsync(taskId, progress, ct);
                string localPath = await DownloadGlbAsync(taskId, glbUrl, ct);

                progress?.Report(1.0f);
                return new GeneratedModel
                {
                    Id = $"meshy_{taskId}",
                    DisplayName = ShortLabel(request.Prompt),
                    Category = "AI Generated",
                    GlbPath = localPath,
                    Provider = "Meshy API v2",
                    TaskId = taskId,
                    CreatedUtc = DateTime.UtcNow,
                    IsPreGenerated = false,
                    TargetHeightCm = request.TargetHeightCm
                };
            }
            catch (Exception ex) when (!(ex is OperationCanceledException))
            {
                Debug.LogWarning($"[OIS] Live Meshy generation failed ({ex.Message}); falling back to cached GLB.");
                return await _fallback.GenerateAsync(request, progress, ct);
            }
        }

        private async Task<string> CreatePreviewTaskAsync(string prompt, CancellationToken ct)
        {
            var body = new JObject
            {
                ["mode"] = "preview",
                ["prompt"] = $"single piece of furniture, centered, realistic proportions, {prompt}",
                ["ai_model"] = "meshy-6-lite"
            };

            using var req = new HttpRequestMessage(HttpMethod.Post, Endpoint);
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _apiKey);
            req.Content = new StringContent(body.ToString(), Encoding.UTF8, "application/json");

            using HttpResponseMessage resp = await Http.SendAsync(req, ct);
            string json = await resp.Content.ReadAsStringAsync();
            if (!resp.IsSuccessStatusCode)
                throw new InvalidOperationException($"Meshy POST {(int)resp.StatusCode}: {json}");

            JObject obj = JObject.Parse(json);
            string taskId = obj["result"]?.ToString();
            if (string.IsNullOrEmpty(taskId))
                throw new InvalidOperationException("Meshy POST returned no task id.");
            return taskId;
        }

        private async Task<string> PollUntilSucceededAsync(string taskId, IProgress<float> progress, CancellationToken ct)
        {
            for (int attempt = 0; attempt < 60; attempt++)
            {
                ct.ThrowIfCancellationRequested();
                await Task.Delay(3000, ct);

                using var req = new HttpRequestMessage(HttpMethod.Get, $"{Endpoint}/{taskId}");
                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _apiKey);

                using HttpResponseMessage resp = await Http.SendAsync(req, ct);
                string json = await resp.Content.ReadAsStringAsync();
                if (!resp.IsSuccessStatusCode)
                    throw new InvalidOperationException($"Meshy GET {(int)resp.StatusCode}");

                JObject obj = JObject.Parse(json);
                string status = obj["status"]?.ToString() ?? string.Empty;
                float pct = obj["progress"]?.Value<float>() ?? (attempt * 2f);
                progress?.Report(Mathf.Clamp(0.1f + (pct / 100f) * 0.8f, 0.1f, 0.9f));

                if (string.Equals(status, "SUCCEEDED", StringComparison.OrdinalIgnoreCase))
                {
                    string glbUrl = obj["model_urls"]?["glb"]?.ToString();
                    if (string.IsNullOrEmpty(glbUrl))
                        throw new InvalidOperationException("Meshy task succeeded without a GLB URL.");
                    return glbUrl;
                }
                if (string.Equals(status, "FAILED", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(status, "CANCELED", StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidOperationException($"Meshy task {status}");
                }
            }

            throw new TimeoutException("Meshy generation timed out.");
        }

        private static async Task<string> DownloadGlbAsync(string taskId, string url, CancellationToken ct)
        {
            byte[] bytes = await Http.GetByteArrayAsync(url);
            ct.ThrowIfCancellationRequested();

            string dir = Path.Combine(Application.persistentDataPath, "Generated");
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, $"{taskId}.glb");
            File.WriteAllBytes(path, bytes);
            return path;
        }

        private static string ShortLabel(string prompt)
        {
            if (string.IsNullOrWhiteSpace(prompt)) return "AI Furniture";
            string trimmed = prompt.Trim();
            return trimmed.Length <= 28 ? trimmed : trimmed.Substring(0, 25) + "...";
        }
    }
}

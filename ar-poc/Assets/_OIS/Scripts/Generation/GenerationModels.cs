using System;
using System.Collections.Generic;

namespace OIS.Generation
{
    [Serializable]
    public class GenerationRequest
    {
        public string Prompt;
        public bool Textured = true;
        public int TargetHeightCm = 80;
    }

    [Serializable]
    public class GeneratedModel
    {
        public string Id;
        public string DisplayName;
        public string Category;
        public string GlbPath;
        public string Provider;
        public string TaskId;
        public DateTime CreatedUtc;
        public bool IsPreGenerated;
        public int TargetHeightCm = 80;
    }

    [Serializable]
    public class CachedManifest
    {
        public string schema;
        public string generatedUtc;
        public List<CachedManifestEntry> items = new List<CachedManifestEntry>();
    }

    [Serializable]
    public class CachedManifestEntry
    {
        public string id;
        public string prompt;
        public string displayName;
        public string category;
        public string glbFile;
        public string provider;
        public string license;
        public bool isPreGenerated = true;
        public int targetHeightCm = 80;
        public List<string> keywords = new List<string>();
    }
}

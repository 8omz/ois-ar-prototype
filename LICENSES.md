# Third-Party Licenses & Attribution

All third-party assets and tools used in the OIS AR Prototype were selected for **zero cost ($0)** and permissive commercial/educational compatibility.

## 1. 3D Stock Furniture Assets
- **Kenney Furniture Kit**
  - Source: https://kenney.nl/assets/furniture-kit
  - License: **CC0 1.0 Universal (Public Domain Dedication)**
  - Usage: 8 curated FBX models (`loungeDesignSofa.fbx`, `chairModernFrameCushion.fbx`, `tableCoffee.fbx`, `bookcaseOpen.fbx`, `lampRoundFloor.fbx`, `pottedPlant.fbx`, `desk.fbx`, `rugRectangle.fbx`) plus textures under `ar-poc/Assets/_OIS/Models/Stock/`.

## 2. AI 3D Generation Models / Tooling
- **Microsoft TRELLIS.2** (pre-generated `.glb` assets, when generated via Hugging Face Space `microsoft/TRELLIS.2`)
  - Source: https://github.com/microsoft/TRELLIS.2 · https://huggingface.co/microsoft/TRELLIS.2-4B
  - License: **MIT License** (model weights and code; individual upstream dependencies carry their own open licenses noted in the repository).
- **Meshy OpenAPI v2** (optional live client in `MeshyGenerator.cs`, disabled unless user provides an API key)
  - Source: https://docs.meshy.ai
  - License/Terms: Proprietary API; not used in the $0 build unless configured locally.

## 3. Unity Packages (Unity 6.3 LTS / `6000.3.31f1`)
All Unity packages installed in `ar-poc/Packages/manifest.json` (`com.unity.xr.arfoundation`, `com.unity.xr.arkit`, `com.unity.xr.arcore`, `com.unity.xr.management`, `com.unity.xr.interaction.toolkit`, `com.unity.inputsystem`, `com.unity.cloud.gltfast`, `com.unity.render-pipelines.universal`, `com.unity.ugui`, `com.unity.test-framework`, `com.unity.nuget.newtonsoft-json`) are distributed under Unity Technologies' standard Unity Companion / Package licenses.

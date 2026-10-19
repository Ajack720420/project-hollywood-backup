# Neighborhood environment textures — 19 October 2026

Four original textures were generated with the built-in imagegen tool and assigned in the saved DetroitNeighborhood Unity scene. The complete final prompt set is in [generation_prompts.json](generation_prompts.json). All original generated PNGs are retained unchanged under Textures/.

| New artwork | Flint PBR source | Updated material slots |
| --- | --- | ---: |
| Grass with clover, straw and small flowers | Grass001 | 26 |
| Packed earth and fragmented leaf litter | Ground071 | 6 |
| Weathered asphalt | Asphalt001 | 33 |
| Aged sidewalk concrete | Concrete035 | 158 |

The pass updates 214 MeshRenderers (223 slots) using 15 material variants. Existing lawn, walkway, driveway, street, trail and commercial-spur surfaces are included. Materials use standard URP Lit, conservative normal strength, a matte dry response, and a wetter driveway variant. Albedo/normal/mask UV scales agree; mipmaps, repeat wrapping, anisotropic filtering and a 1024 import cap are configured. No new environment objects are required.

Flint integration uses the existing local toolkit bank at C:/Users/aubre/Downloads/flint/Samples~/BuiltInTextures/PBR. Original normal, roughness and available AO maps are copied byte-for-byte. URP metallic/smoothness maps reproduce FlintBuiltInStyleInstaller.LoadOrPackMetallicGloss: metallic RGB=0, alpha=255-source roughness R. Color maps are sRGB; normals and masks are linear. Source maps provide restrained surface detail; the generated artwork is a creative albedo, not a measured matching scan. The Flint Unity editor installer itself was not executed or added as a package. Licensing is retained in Flint_THIRD_PARTY_NOTICES.md.

Nineteen existing visual ground meshes lacked tangents. Separate copies add a tangent basis while preserving their vertex positions, normals, UVs and triangle indices. Original mesh assets and every collider reference remain unchanged.

Verification: the independent asset audit passes. Among 40,649 scene records, only 214 renderer material records and 19 visual MeshFilter references differ. All other records, including transforms, collisions, network/gameplay objects and lighting, are preserved. Eighty-five source assets/settings, including Mansion and MainMenu, match their original hashes. There are no GUID collisions for new assets. Texture channel packing, import color space, source-image identity and tangent geometry checks pass.

Unity import and in-engine rendering have not been run for this pass. No Windows build was created. Disk space was already around 5.6 GiB before integration, below the existing 10 GiB project reserve; asset payload is about 45 MiB. Open DetroitNeighborhood.unity in Unity after making space, let the new assets import, and review street/trail/yard surfaces under the current map lighting.

Evidence and repeatable preparation scripts are in Porting/EnvironmentTextures20261019 at the workspace root. verification.json contains exact bindings and source hashes; independent_asset_verification.json records the separate audit. DetroitNeighborhood.before.unity.gz is the exact scene rollback snapshot. integrate_textures.py refuses to reapply if the scene has advanced beyond this checkpoint.

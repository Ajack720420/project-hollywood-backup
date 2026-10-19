# Detroit retail interiors: Unity setup

This delivery contains 199 reusable assets, three mesh LODs per asset, actual PBR textures, and three furnished shops. These are original satire businesses and merchandise.

## Import

1. Import Detroit_Retail_120.unitypackage into a Unity 2022.3 or Unity 6 project. Alternatively, copy the included Assets/DetroitRetailInteriors2026 folder into your project's Assets folder.
2. Let Unity finish importing and compiling.
3. Choose **Tools > Detroit > Retail Interiors > Build Materials and Prefabs**.
4. Reusable assets appear in **Assets/DetroitRetailInteriors2026/Prefabs**. Furnished rooms appear in **Examples**. Drag a room prefab into your scene.

The builder assigns actual exported albedo, normal, metallic/smoothness, occlusion and emission maps, and creates LODGroups. Color and normal artwork is preserved byte-for-byte. Only the scalar channel layout is converted for Unity. Models use meters and retain their authored pivots and two UV channels.

Large fixtures and architecture receive persistent static mesh collision from the far LOD. The cashier glazing, return panels, staff door, extended counter, premium backbar, and revision 21 ATM receive scene mesh collision. Open doorway/frame meshes retain their openings. Small merchandise is decorative; add collision or interaction components to the specific items your game needs. Door leaves retain hinge pivots; door animation and interaction are not supplied.

Built-in Standard and URP Lit material setup is supplied. Glass, liquid and clear packaging use approximate transparent Unity materials; the native BLEND/GLB retain their transmission/IOR information. Standard/URP Lit do not reproduce all Blender refraction, volume, anisotropy or clearcoat features. HDRP conversion is not supplied.

## Furnished rooms

- Gaslighting Mart: mixed drinks, packaged food, coffee/soda equipment, roller grill, checkout, small merchandise, everyday goods, pantry/household shelves, and a dense protected cashier enclosure with a pass tray and staff door.
- Last Call Credit: spirits shelves, coolers, counter stock, lottery equipment, everyday goods, pantry/household shelves, larger liquor formats, and a protected cashier enclosure with high-value bottles behind the cashier.
- Rent Money Outfitters: stocked jeans/cargo/jogger/shorts racks with clip hangers; puffer and work jackets; folded denim; hats, beanies, belts, sock packs, bags, boxed footwear, paired shoe displays, fitting booths, and a few checkout goods.

The builder replaces catalog stock in the imported room with shared library LOD prefabs. Custom signs and shoe brackets stay as authored. The editable preview light is a starting point; use your game's lighting and reflection/light probes.

Revision 20 uses actual Detroit party-store and gas-station checkout references. The glass barrier, deal tray, access door, rear liquor wall, tobacco display, and notices are separately named scene meshes in the gas and liquor examples. See Documentation/DETROIT_CHECKOUT_REFERENCE_20.md for sources. The model does not certify ballistic resistance; adjust gameplay collision, glass shaders, reflections, and door behavior in your project.

Revision 21 adds fuller two-deep stock rows, mesh price rails, a low entry mat, and a named Fees First ATM to each gas/liquor scene. The ATM is static and has a collider; screen interaction, cash dispensing, payment, and navigation checks belong in the target game.

Revision 22 adds fitting-room mirrors, hook rails, base trim, low thresholds, ceiling fixtures and a compact overhead sign to the clothing shop reference, plus footwear shelf-edge price tickets. The fittings are static scene meshes; mirror reflection, booth illumination and fitting-room interaction depend on the target Unity render pipeline and gameplay code. Blender preview area lights are not exported to FBX/GLB.

Revision 23 redirects the existing sneaker asset ID to a separately packed corrected source/FBX. After importing the updated package, choose **Tools > Detroit > Retail Interiors > Build Materials and Prefabs** so the store displays use the corrected toe and side detail. The prop remains static, with the same three LOD counts.

## Portable source files

Packed_Blender_Sources contains editable packed BLEND libraries and furnished examples. Embedded_GLB contains individual props and furnished example rooms with image payloads inside each file. These folders sit outside Assets, so importing the Unity package does not require Blender or a GLB importer.

## Current readiness

Saved geometry, texture payloads, copy hashes and architectural pivots have been inspected. The delivery includes refined garments, folded displays, mannequin hands, terminal keys, charging-socket geometry, and 50 recent everyday/pantry/checkout merchandise and security assets. The earlier 447 saved mesh lightmap channels were checked for overlaps, with 72 repaired; the newer 150 LOD meshes carry authored secondary UVs but have not had the same full overlap audit. The authored surface textures and colors were preserved. Actual Blender room photographs are supplied.

**The Unity editor build/import and player collision have not been run on this PC.** The supplied editor builder still needs a first run and review in your destination project. Complete library rear/LOD art review, destination lighting and transparent-material checks remain pending. No Flint editor-tool execution has been performed.

Material channel conventions follow the [Unity metallic/smoothness documentation](https://docs.unity.com/en-us/engine/6000.3/manual/materials-and-shaders/built-in/shader-built-in-configure-properties/standard-shader-material-parameter-metallic) and [URP Lit material documentation](https://docs.unity3d.com/Packages/com.unity.render-pipelines.universal@14.0/manual/lit-shader.html).

## Clothing expansion

The clothing store expansion includes 29 reusable props / 87 LOD meshes. The existing folder and package names retain 120 to preserve established import paths; the current catalog contains 199 assets / 597 LOD meshes. Hanging trouser assemblies use their hook origin at the rail center. Standalone clip hangers and two-tier racks are supplied for your own layouts.

## Checkout and liquor expansion

Revision 19 adds 18 independently selectable props, including scratch tickets, tobacco cartons, prepaid cards, energy shots, liquor bottles and a six-pack, an open till, deposit envelope, coin rolls, tip jar, security monitor, undercounter safe, and gum stock. The open till is an alternate gameplay state; replacing or animating the closed register is left to the destination game. The props contain no robbery logic or interactable scripts.

## Clothing shape revision 16

Seventeen hanging apparel assets now use revised shirt/hoodie shoulders and sleeves, rounded sewn edges, a closer trouser leg stance and continuous hip/crotch drape. All 51 affected LOD meshes and the clothing reference shop were refreshed. Original artwork and color schemes are retained. See Documentation/CLOTHING_SHAPE_REVIEW_16.json for saved-model photograph coverage and the current archive readback for export status.

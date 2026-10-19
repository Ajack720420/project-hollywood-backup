# Start here: Detroit retail interiors

## Import on your other PC

1. Copy **Detroit_Retail_120.unitypackage** from this folder to your other PC.
2. Import it into your Unity project and let the scripts compile.
3. Run **Tools > Detroit > Retail Interiors > Build Materials and Prefabs**.
4. Use the generated **Prefabs** for individual objects or **Examples** for the three furnished shops, under **Assets/DetroitRetailInteriors2026**.

The Unity package contains its models, PBR texture images, material specifications, room placements and editor material/prefab builder. Texture files are included inside this one package. No separate texture download or original PC path is required. Run the builder to connect the materials and textures; simply dragging a raw FBX into a scene does not perform that setup.

## Included content

- **199 unique reusable assets and 597 authored LOD meshes**: three LODs per asset.
- **Three furnished examples**: Gaslighting Mart, Last Call Credit and Rent Money Outfitters.
- **150 material specifications and 42 shared PBR texture payloads**.
- **Clothing:** hanging and folded apparel, trousers on clip hangers, jackets, caps, bags, footwear, mannequins, several rack styles, slatwall, mirrors and fitting booths.
- **Gas station:** drinks, snacks, hot-food and coffee fixtures, toiletries, pantry and household goods, counter merchandise, lottery stock, tobacco items and checkout/security equipment.
- **Liquor store:** spirits, wine, beer, large bottles, shelf stock, coolers, impulse merchandise and checkout/security equipment.
- Protected cashier enclosures, pass trays, staff doors, premium rear bottle displays and ATM fixtures are included in the furnished gas/liquor examples. Preserve or reuse their named scene meshes when rearranging those rooms.
- Modular floors, walls, doorways, doors, ceiling sections, trim and common fixtures are shared across store types.

## Making different stores

There is enough content for several shops per category by changing room footprints, fixture placement, product mix, rack density and checkout position. The pack contains three premade layouts. Additional layouts are assembled in Unity; an automatic store generator is not included.

- Clothing: rack-heavy neighborhood shop, folded-apparel shop, outerwear/denim shop or accessories-led shop.
- Gas station: compact counter-focused shop, larger convenience aisles, hot-food/coffee-focused shop or dense household-stock shop.
- Liquor: narrow party-store aisles, rear-wall spirits focus, cooler-heavy beer shop or counter-focused neighborhood store.

## Editable and embedded-material alternatives

- **Packed_Blender_Sources**: editable packed Blender libraries, plus the three furnished shops in **Example_Shops**.
- **Embedded_GLB**: individual props with embedded image payloads, plus furnished shops in **Example_Shops**. Unity requires a compatible GLB importer for this alternative; use the Unity package for the supplied workflow.
- **Assets/DetroitRetailInteriors2026**: an unpacked copy of the Unity payload.
- **ASSET_LIST.md**: the item list.

The historical folder/package name contains 120; the current library has **199** assets. Keep the folder names to retain stable Unity import paths.

## Integration limits

Archive and portable copy bytes have been checked. The first Unity editor import and gameplay pass are still pending. The builder supplies Built-in Standard and URP Lit materials; HDRP conversion is not included. Glass/liquid appearance, reflections, light baking, collisions and performance should be reviewed in the destination project. Small merchandise is decorative until you add the interactions and collision your game needs.

See **IMPORT_IN_UNITY.md** for detailed setup and **UNITY_ARCHIVE_READBACK_12.json** for the final package verification record.

# Full supercenter expansion, revision 2.0

The furnished store now measures 120 x 96 x 8.6 metres, with 11,520 square metres of floor area. This is 6.67 times the previous 48 x 36 metre floor. Reusable merchandise and furniture retain their original physical dimensions.

The expansion adds continuous shelf runs, cross-aisles, a refrigerated perimeter, a broad apparel floor, housewares, larger electronics displays and a full checkout bank. Department banners and numbered aisle ends make the enlarged floor legible.

## Dense stock without one object per product

805 stocked bays contain 39,662 physical product meshes, combined into 77 shared bay mesh templates. Front aisle mouths include a second merchandise depth. This reduces scene object overhead; it is not a benchmark of destination-game performance. Batched stock uses fixed authored middle/far meshes. Independent fixture and product prefabs retain the library LODs. High-value electronics boxes are individually selectable.

The furnished store has 4,719 mesh placements and 14,180,836 instanced render triangles. Automatic LOD switching for stock batches and a complete lightmap packing pass are still destination integration work. The batch UV2s retain the source item UVs and overlap across repeated products; use light probes or regenerate those batches' secondary UVs before baked lightmaps.

## Delivery

The packed native scene and embedded-texture FBX/GLB are regenerated. The Unity delivery builder uses the expanded shop, updated anchors and larger light grid. Unity import, collision traversal and target-game performance have not been tested in an editor here.

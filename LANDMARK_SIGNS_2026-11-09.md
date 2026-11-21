# Landmark sign identities — 9 November 2026

Eight sign assemblies across four maps now carry six distinct identities:

- **Cristal Lake:** dark teal enamel, a brass mountain-and-water crest, double perimeter trim and estate lettering. The arrival gate, departure face and lodge plaque share that identity.
- **HexLeaf:** a modeled five-blade leaf inside a hexagon, jade perimeter tubing, a larger store name and a separate information line.
- **Baby Oil Outlet:** an extruded bottle silhouette with a raised label, ribbed cap and BO monogram. Cream and copper headlines form a two-line lockup above the existing offer.
- **White Party:** a pearl-and-champagne Art Deco marquee, stepped side ornaments, central lozenges and a small rose accent.
- **After Hours:** a rose circular night mark with a mint star, plum backing and a separate late-set line.
- **The After-Party:** a lightning-bolt silhouette and cream stage lettering inside a rose perimeter.

The pass changes signs in the saved AfterParty, CristalLake, FreakwoodHills and WhiteParty scenes. It does not rebuild the surrounding maps. Original text objects remain available with their renderers disabled; new geometry is grouped beneath `Landmark identity:` roots. Geometry is combined by material, uses saved mesh assets, and adds no colliders, network objects, dynamic lights or animation.

`LandmarkSignPass.Build` is available under **ProjectHollywood > Art > Build landmark sign identities**. It replaces its previous assemblies when rerun, preserves the initial before images and backups, and checks the existing collider identities/transforms and network object count before saving each scene. The general world-font refresh now leaves these individually fitted lockups alone.

## Evidence

`Recordings/LandmarkSigns_2026-11-09` contains the original scene backups, matched before/after engine views, longer-distance views, compilation logs and `verification.txt`. Close views were inspected for all six identities; the second pass enlarged the commercial headlines while retaining spacing around the emblems and supporting text.

Both runtime and editor compilation completed without errors. Scene validation checks passed for all four maps. This updates project source and saved scenes; existing delivery builds need rebuilding to include the changes.

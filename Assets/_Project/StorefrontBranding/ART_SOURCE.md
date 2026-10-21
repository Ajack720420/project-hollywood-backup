# Wal-Debt and Combover Burger branding

Production sign artwork for the saved DetroitNeighborhood level. Original fictional business names are retained.

`Recordings/StorefrontBranding_2026-10-20/source/make_brand_art.py` reproducibly typesets the sign faces, menu boards and campaign prints using Windows Arial and Impact fonts. It preserves the generated meal image as a separate source PNG and composites it into the menu and meal promotion layouts. Vector-style burger badge and discount spark are drawn by that script.

The meal cutout was generated with the built-in imagegen tool. Prompt:

> Use case: product-mockup. Asset type: transparent food photograph cutout for an in-game fast-food restaurant menu and promotional poster. A mouthwatering classic double cheeseburger with glossy sesame brioche bun, two flame-grilled beef patties, melted yellow American cheese, crisp lettuce, sliced tomato and pickles; a generous small pile of golden thin french fries at its right. Professional fast-food advertising food photography, believable real ingredients, carefully styled but natural, warm studio key light and soft fill, three-quarter front view, burger dominates left 70 percent, fries right 30 percent, all food completely in frame with generous transparent margin. No packaging, plates, logos, words, labels, hands, humans or props. True transparent background. Horizontal composition.

The editor menu `ProjectHollywood > Detroit expansion > Polish business branding` applies `StorefrontBrandingPass` to the saved scene. It replaces its own art root on rerun, replaces obsolete sign rendering and LOD groups, preserves existing colliders and network objects, saves the scene, and captures night-lit verification views. It does not regenerate the district or rebuild the Windows executable.

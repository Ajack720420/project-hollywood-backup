# Lived-in map corners — 9 November 2026

Eight authored scenes add local character to four maps without rebuilding the environments:

- **AfterParty:** the DJ booth now has two modeled turntables, tonearms, cartridges, pitch controls, a mixer, cue sheet, cable and mug. The stage's bare side wall has taped gig flyers and keepsakes beneath the landmark sign.
- **Cristal Lake:** the boathouse repair counter has a marine radio, antenna, wound rope spool, chart, tool and enamel mug. The nearby solid wall carries a drilled timber board, hanging rope and numbered key tags, clear of the window.
- **Freakwood Hills:** Star Maps has a travel-memory shadowbox with a street grid, pinned route, LA/NYC postcards and a ledge of miniature keepsakes. It covers one existing framed picture and gives that shop a more specific souvenir-store identity.
- **WhiteParty:** the laundromat's existing folding table has a wire laundry basket, rumpled clothes, striped folded towels, detergent, a mug and an open printed magazine. The rear wall has a collection of unpaired socks on wooden pegs. Not-Ray's pickup counter has branded takeaway boxes, spice shakers, an order ticket and a modeled warm heat lamp.

## Placement and verification

The worktops were checked against existing collision before dressing: DJ booth y=2.000, boathouse counter y=1.220, laundry table y=0.920, pizza counter y=1.100. Props sit within those existing furnishings; wall pieces avoid doors and the boathouse window. Existing pickup locations were left clear.

The pass checks the existing collider identities, enabled/trigger states, positions, rotations and scales, plus network object counts. All four maps passed. New decorations have no colliders or network objects. Geometry is saved and combined by material. The pizza corner adds one local point light with a 2 m range, low intensity and no shadows; the other areas reuse existing lighting.

Runtime/editor compile checks completed without errors. Engine captures were inspected for all eight scenes. Review corrections moved a mug away from a turntable, reversed the sock rack to face the room, covered the old picture's frame completely, and added printed pages to the magazine. The initial before images remain unchanged.

Evidence, original scene backups, and verification logs are under `Recordings/MapPersonality_2026-11-09`. The authoring command is **ProjectHollywood > Art > Dress map personality corners** (`MapPersonalityPass.Build`); rerunning replaces the owned dressing group rather than adding copies. `VerifySaved` reloads the saved scenes and checks their owned groups and material references before taking fresh review images.

These changes are saved in the four map scenes. They do not replace existing delivery builds or constitute a fresh multiplayer/device playtest.

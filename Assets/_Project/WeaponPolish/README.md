# Weapon presentation pass — 20 October 2026

Baby oil uses the fictional **Slippin' & Slippin'** brand: a clear rectangular PET bottle, colourless contents with a visible fill surface, blue ribbed cap, and printed white label. The pressure gun, held throwable, projectile and live pickups share this model. Its printed slogan is “Slippery When Guilty.”

Sprayed players receive a temporary Unity URP Complex Lit clear coat. Each player owns its wet material instances; original skin/clothing textures are retained, reflections are enabled on the film, and the dry shared materials are restored when the replicated oil status expires. It fades during the last 1.2 seconds and is released on disable/death/despawn. This follows the existing oil pull and slow state on every peer. It adds no damage, duration or RPC.

The oil gun has a moving pump, feed hose, pressure gauge, charge lights, live sight glass, aligned muzzle, pressure sound, restrained camera spring feedback, clear liquid beads and splash particles. Freeze/time guns have distinct cooling fins/clockwork assemblies, coloured native particle effects, and their own sounds. The axe, bat, slotted spatula, camera, horn and legal folder have new cosmetic geometry. Meshes contain no gameplay colliders. Shot effects and audio voices have concurrency limits and expiry cleanup.

## Generated bitmap assets

Created with the built-in **image_gen** tool and copied into this project. The actual game materials consume these assets:

| File | Use |
| --- | --- |
| [Textures/SlippinLabel.png](Textures/SlippinLabel.png) | Printed bottle label |
| [Textures/ClearOilSplash.png](Textures/ClearOilSplash.png) | Transparent oil contact/slick artwork |
| [Textures/WornGunmetal.png](Textures/WornGunmetal.png) | Receiver and forged-metal albedo |

Exact final clear-oil prompts are in [clear-oil-generation-prompts.json](clear-oil-generation-prompts.json). The metal prompt is in [generation-prompts.json](generation-prompts.json). The original amber splash/industrial label in that first generation set are superseded; game materials use the clear revision above. Alpha was preserved on ClearOilSplash (RGBA, transparent corners).

Geometry, glass/clear coat, liquid particles, lights, trails, recoil and sound playback are native Unity components. No generated concept image substitutes for the runtime weapon.

## Review and validation

`Tools > Project Hollywood > Build polished weapon art and previews` rebuilds the resource materials and studio previews. It does not regenerate or save the main level. Runtime presentation attaches to the existing network player and pickup components in every level.

Review files are in `Recordings/WeaponPolish_2026-10-20/`: model/FX renders, actual host gameplay captures, same-pose dry/oiled character captures, test XML, logs and `live_verification.txt`. Character comparison uses identical temporary review lighting and camera; those lights are not added to gameplay. Gameplay captures use NetworkTest; studio renders are explicitly asset reviews. The current Windows executable has not been rebuilt by this pass.

Run `python Recordings/WeaponPolish_2026-10-20/run_review.py` from the Unity project to build resources and run the 41 targeted checks. The runner waits for other uses of the shared Unity editor to finish. Checks cover confirmed oil/freeze/time hits, ammo, temporary player coating, restoration and material isolation, bottle/pickup consistency, non-blocking art, pressure indication, resources/audio and transient-effect cleanup.

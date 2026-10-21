"""Copy only the clips selected for the proposed mechanics; never scan/import the whole library."""
from pathlib import Path
import hashlib
import json
import shutil

PROJECT = Path(__file__).resolve().parents[1]
LIBRARY = Path(r'C:/Users/aubre/Downloads/mix engine/public/assets/animations')
ANIMATION = PROJECT / 'Assets/_Project/Animation'
SOURCE = ANIMATION / 'Source'

# key, library category, source name, system, proposed loop, root mode, purpose
SELECTION = [
 ('oil_slip', 'uncategorized', 'slipping', 'Oil reactions', False, 'inplace', 'Initial loss of footing; keep existing slide as a separate state.'),
 ('oil_balance_fall', 'death-fall', 'falling_from_losing_balance', 'Oil reactions', False, 'inplace', 'Optional fall presentation for a server-controlled knockdown.'),
 ('oil_stumble_back', 'uncategorized', 'stumble_backwards', 'Oil reactions', False, 'inplace', 'Short backward stagger without adding another damage event.'),
 ('oil_get_up', 'uncategorized', 'getting_up', 'Oil reactions', False, 'inplace', 'Recovery candidate; match starting posture to chosen fall before wiring.'),
 ('emote_silly_dance', 'dance', 'silly_dancing', 'Emotes', True, 'loop', 'Cancellable comedy dance.'),
 ('emote_chicken', 'dance', 'chicken_dance', 'Emotes', True, 'loop', 'Cancellable chicken dance.'),
 ('emote_point', 'emotes-gestures', 'angry_point', 'Emotes', False, 'inplace', 'Standing directional gesture; visual gesture alone does not create a gameplay ping.'),
 ('emote_clap', 'pose-stance', 'standing_clap', 'Emotes', True, 'loop', 'Standing applause loop.'),
 ('emote_shrug', 'uncategorized', 'shrugging', 'Emotes', False, 'inplace', 'Short shrug.'),
 ('emote_taunt', 'emotes-gestures', 'taunt_gesture', 'Emotes', False, 'inplace', 'Comedy taunt; optional deliberately signaled noise.'),
 ('emote_cheer', 'emotes-gestures', 'cheering', 'Emotes', False, 'inplace', 'Short celebration.'),
 ('emote_victory', 'emotes-gestures', 'victory', 'Emotes', False, 'inplace', 'Round-end victory pose.'),
 ('seat_enter', 'cinematic-transitions', 'stand_to_sit', 'Seating and drinks', False, 'inplace', 'Enter an authored seat anchor.'),
 ('seat_idle', 'pose-stance', 'sitting_idle_1_', 'Seating and drinks', True, 'loop', 'Seated idle after entry; align to seat anchor.'),
 ('seat_exit', 'cinematic-transitions', 'sit_to_stand', 'Seating and drinks', False, 'inplace', 'Exit a seat to a collision-checked standing location.'),
 ('seat_drink', 'interaction-props', 'sitting_drinking', 'Seating and drinks', False, 'inplace', 'Seated cup use; requires hand attachment and a consumption event.'),
 ('store_carry', 'interaction-props', 'carrying', 'Store interactions', True, 'loop', 'Carry pose/motion candidate; preview before deciding upper-body layering.'),
 ('store_push_enter', 'cinematic-transitions', 'push_start', 'Store interactions', False, 'inplace', 'Begin cart-pushing stance.'),
 ('store_push_loop', 'uncategorized', 'pushing', 'Store interactions', True, 'loop', 'Pushing loop; not cart-specific, requires grip alignment.'),
 ('store_push_exit', 'uncategorized', 'push_stop', 'Store interactions', False, 'inplace', 'Release pushing stance.'),
 ('store_search_high', 'uncategorized', 'searching_files_high', 'Store interactions', True, 'loop', 'Search high shelf/container; actor and prop anchors must match.'),
 ('store_search_pockets', 'uncategorized', 'searching_pockets', 'Store interactions', False, 'inplace', 'Search own inventory/pockets; do not assume it reaches world containers.'),
 ('dodge_forward', 'acrobatics-evasion', 'dive_roll', 'Dodge', False, 'inplace', 'Forward roll; movement and collision remain server controlled.'),
 ('dodge_left', 'acrobatics-evasion', 'standing_dodge_left', 'Dodge', False, 'inplace', 'Standing left evade; side dodge is a step/lean, not a prone roll.'),
 ('dodge_right', 'acrobatics-evasion', 'standing_dodge_right', 'Dodge', False, 'inplace', 'Standing right evade matching the left side-dodge family.'),
 ('react_fear', 'uncategorized', 'terrified', 'Character reactions and NPCs', False, 'inplace', 'Fear reaction; cancellable by higher-priority combat states.'),
 ('react_disappointed', 'emotes-gestures', 'disappointed', 'Character reactions and NPCs', False, 'inplace', 'Disappointment reaction or emote.'),
 ('ambient_talk', 'emotes-gestures', 'talking', 'Character reactions and NPCs', True, 'loop', 'Standing conversational idle.'),
 ('ambient_seated_talk', 'pose-stance', 'sitting_talking', 'Character reactions and NPCs', True, 'loop', 'Seated conversational idle.'),
 ('ambient_phone', 'interaction-props', 'talking_on_phone', 'Character reactions and NPCs', True, 'loop', 'Ambient phone conversation; not a replacement for current payphone upload timing.'),
]

def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()

def main():
    # Resolve the complete curated set before copying anything.
    resolved = []
    for key, category, name, system, loop, root_mode, purpose in SELECTION:
        relative = f'mixamo-all/{category}/Mixamo_{name}_mixamo_Motion.Fbx'
        origin = LIBRARY / relative
        if not origin.is_file():
            raise FileNotFoundError(origin)
        dest = SOURCE / f'{key}.fbx'
        digest = sha(origin)
        if dest.exists() and sha(dest) != digest:
            raise RuntimeError(f'Refusing to overwrite different existing asset: {dest}')
        resolved.append((key, category, system, loop, root_mode, purpose, relative, origin, dest, digest))
    SOURCE.mkdir(parents=True, exist_ok=True)
    records = []
    for key, category, system, loop, root_mode, purpose, relative, origin, dest, digest in resolved:
        if not dest.exists():
            shutil.copy2(origin, dest)
        if sha(dest) != digest:
            raise RuntimeError(f'Copy checksum mismatch: {dest}')
        records.append(dict(key=key, source=relative, asset=dest.relative_to(PROJECT).as_posix(),
            category=category, system=system, loop=loop, rootMode=root_mode, yMode='keep',
            trimStart=0, trimEnd=0, contact=0, intendedUse=purpose,
            bytes=dest.stat().st_size, sha256=digest))
    manifest = dict(description='Curated candidates only. Imported source assets; not active gameplay states or baked runtime additions.',
        sourceLibrary=str(LIBRARY), loopSettings='Proposals for future bake, not visually approved seamless loops.',
        clips=records,
        reuseExisting=[dict(key='interact_heal', purpose='Standing drinking source; also currently used for healing.'),
            dict(key='interact_pickup', purpose='Existing pickup animation.'),
            dict(key='interact_door', purpose='Existing door animation.'),
            dict(key='oil_slide', purpose='Existing oil-drag slide.'),
            dict(key='vault', purpose='Existing obstacle vault.')])
    (ANIMATION / 'mechanic_candidates.json').write_text(json.dumps(manifest, indent=2)+'\n', encoding='utf-8')
    print(json.dumps(dict(selected=len(records), bytes=sum(r['bytes'] for r in records), checksums='all matched',
        active_manifest='unchanged', runtime_packs='unchanged'), indent=2))

if __name__ == '__main__':
    main()

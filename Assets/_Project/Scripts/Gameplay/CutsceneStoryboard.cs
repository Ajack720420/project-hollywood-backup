using System;
using System.Collections.Generic;
using Flint.WorldBuilder;
using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    /// <summary>A prop the scene puts on the map for its length.</summary>
    public struct CutsceneProp
    {
        public enum Kind : byte { Evidence, Starlink, RaidVan }
        public Kind kind;
        public int item;
        public Vector3 at;
        public float yaw;
    }

    /// <summary>A role in the scene, and the actor ids it appears under in the sequence ("hero.photo", "hero.upload"...).</summary>
    public struct CutsceneRole
    {
        public string key;
        public bool diddy, ghost, phone;
    }

    /// <summary>Who's on screen in a shot, and where.</summary>
    public struct CutsceneAppearance
    {
        public string actorId, role;
        public int shot;
        public bool phoneUp;
        /// <summary>An actor id or point their head turns to; none when weight is 0.</summary>
        public Vector3 lookAt;
        public float lookWeight, lookFrom;
    }

    /// <summary>What Flint plays, and what the director has to put on the map and in the characters' hands for it.</summary>
    public sealed class CutsceneScript
    {
        public FlintCinematicSequence sequence;
        public readonly List<CutsceneRole> cast = new List<CutsceneRole>();
        public readonly List<CutsceneAppearance> appearances = new List<CutsceneAppearance>();
        public readonly List<CutsceneProp> props = new List<CutsceneProp>();
        /// <summary>The shot each objective is shown over; the closer lands this far into the last shot.</summary>
        public readonly int[] stepShots = new int[3];
        public int photoShot = -1, uploadShot = -1;
        public float closerAt;
        public float Duration => FlintCinematicEvaluation.Duration(sequence);
    }

    /// <summary>
    /// The pre-match scene for one side on one map, as a Flint sequence. The story is the same everywhere, told at each map's own
    /// places (CutsceneStages), and shows the objectives in the order you'll do them: a guest photographs the evidence, sends it from a
    /// Starlink, runs for a gate the Feds just blew open, and Diddy is coming; Diddy finds them through the walls, catches one at a
    /// Starlink, smashes the evidence and walks at the lens. The camera moves are in each mark's own space (+Z away from the lens),
    /// so a map only has to say where and which way round.
    /// </summary>
    public static class CutsceneStoryboard
    {
        public const string ClipPrefix = "clip:", AxeCue = "axe", SfxPrefix = "sfx:";
        public const string Flash = "flash", Blood = "blood", Collapse = "collapse", Smoke = "smoke", XRay = "xray", Jolt = "jolt", Music = "music";
        /// <summary>The guest's hero, Diddy, his victim, the X-ray's figures, and the people cheering him on.</summary>
        public const string Hero = "hero", Diddy = "diddy", Victim = "victim", GhostA = "ghostA", GhostB = "ghostB", FanA = "fanA", FanB = "fanB";

        /// <summary>
        /// Which body a role wears. The hero is the player's own character. Everyone else in the scene is one of the two Malik looks,
        /// the game's fictional cast, so it's never a real person's likeness who takes the axe or stands around cheering.
        /// </summary>
        public static int LookFor(string role, int heroLook) => role switch
        {
            Hero => heroLook,
            Victim => 1,
            FanB => 1,
            _ => 0,
        };

        private sealed class Board
        {
            public CutsceneScript script;
            public FlintCinematicSequence sequence;
            public Func<Vector3, float> ground;
        }

        public static CutsceneScript Build(CutsceneStage stage, bool diddy, Func<Vector3, float> ground)
        {
            var sequence = ScriptableObject.CreateInstance<FlintCinematicSequence>();
            sequence.hideFlags = HideFlags.DontSave;
            sequence.sequenceId = (stage.scene + (diddy ? "-diddy" : "-guest")).ToLowerInvariant();
            sequence.displayName = stage.slate + (diddy ? " (Diddy)" : " (guest)");
            sequence.dramaticPurpose = diddy ? "You're the host. Show what he hunts, how he kills and what he destroys, and end on the threat."
                : "You're a spy. Show the three things to do, in order, and end on what's coming for you.";
            sequence.aspectRatio = MatchCutsceneRules.PlanAspect;
            sequence.frameRate = 30;
            sequence.fadeOutSeconds = .3f;
            var board = new Board { script = new CutsceneScript { sequence = sequence }, sequence = sequence, ground = ground };
            if (diddy) DiddyStory(board, stage); else GuestStory(board, stage);
            return board.script;
        }

        // ------------------------------------------------------------------------------------------------------ the guest

        private static void GuestStory(Board b, CutsceneStage stage)
        {
            Role(b, Hero, false, phone: true);
            Role(b, Diddy, true);
            Opening(b, stage, 2.4f);
            b.sequence.cues.Add(Event(0, .1f, Music));

            // 1. The evidence: over their shoulder at head height as they line it up, and the flash goes.
            var e = Mark(b, stage.evidence);
            Prop(b, CutsceneProp.Kind.Evidence, stage.guestItem, e, 1f, 2.4f, 200f);
            int photo = Shot(b, "photo", 2.3f, e, Hero + ".photo", new Vector3(-1.95f, 1.62f, -.6f), new Vector3(-1.75f, 1.6f, -.32f),
                new Vector3(.3f, 1.25f, 3.3f), new Vector3(.42f, 1.3f, 3.3f), 32f, 30f);
            b.script.photoShot = photo; b.script.stepShots[0] = photo;
            Stand(b, photo, Hero + ".photo", Hero, e, -1.55f, .95f, Toward(-1.55f, .95f, 1f, 2.4f), "idle", phoneUp: true);
            Sfx(b, photo, .95f, "CameraFlash", .95f);
            Fx(b, photo, .95f, Flash, e.World(-1.1f, 1.55f, 1.25f));

            // 2. The Starlink: from the side, the rack and its dish beside them, the upload running.
            var s = Mark(b, stage.starlink);
            Prop(b, CutsceneProp.Kind.Starlink, 0, s, .75f, 2.4f, 165f);
            int upload = Shot(b, "upload", 2.1f, s, Hero + ".upload", new Vector3(2.75f, 1.42f, -.75f), new Vector3(2.45f, 1.45f, -.45f),
                new Vector3(-.05f, 1.72f, 1.7f), new Vector3(0f, 1.78f, 1.7f), 26f, 26f);
            b.script.uploadShot = upload; b.script.stepShots[1] = upload;
            Stand(b, upload, Hero + ".upload", Hero, s, .05f, 1.45f, Toward(.05f, 1.45f, .75f, 2.4f), "interact_phone", offset: 1.1f);
            Sfx(b, upload, .1f, "MonitorsOn", .75f);

            // 3. The gate: they run for it, the camera behind them, and the Feds blow it: their shape against the smoke and the lights.
            var g = Mark(b, stage.gate);
            // Left of the middle and slightly angled inward so the gate framing shows the FBI flank, lightbar & push-bar nose together.
            Prop(b, CutsceneProp.Kind.RaidVan, 0, g, -2.35f, 9.2f, 76f);
            int gate = Shot(b, "gate", 1.7f, g, Hero + ".gate", new Vector3(-1.7f, 2.6f, -13.2f), new Vector3(-1.25f, 2.5f, -11f),
                new Vector3(-.1f, .9f, 2f), new Vector3(0f, 1.3f, 4f), 26f, 26f, handheld: true);
            b.sequence.shots[gate].shotSize = FlintCinematicShotSize.Wide;
            b.script.stepShots[2] = gate;
            // Up the right of the picture, clear of the objective's card, and short of the gate itself.
            Walk(b, gate, Hero + ".gate", Hero, g, .8f, -8.5f, .2f, -1.2f, 2.4f, "run_f", lead: .7f);
            Sfx(b, gate, .5f, "Explosion", .85f);
            Sfx(b, gate, .5f, "Siren", .35f);
            Fx(b, gate, .5f, Smoke, g.World(0f, .2f, 4.5f));
            Fx(b, gate, .5f, Flash, g.World(0f, 2f, 2.5f));
            Fx(b, gate, .5f, Jolt, g.World(0f, 0f, 0f));

            // And what's coming for you.
            Reveal(b, stage, 2.1f);
        }

        // ------------------------------------------------------------------------------------------------------ Diddy

        private static void DiddyStory(Board b, CutsceneStage stage)
        {
            Role(b, Diddy, true);
            Role(b, Victim, false, phone: true);
            Role(b, GhostA, false, ghost: true);
            Role(b, GhostB, false, ghost: true);
            if (Application.isMobilePlatform == false) { Role(b, FanA, false); Role(b, FanB, false); }
            Opening(b, stage, 2.3f);
            b.sequence.cues.Add(Event(0, .1f, Music));

            // 1. Find them: over his shoulder, the X-ray goes out and shows who's hiding in there.
            var p = Mark(b, stage.Find);
            int find = Shot(b, "find", 2.3f, p, Diddy + ".find", new Vector3(1.75f, 1.7f, -.95f), new Vector3(1.55f, 1.7f, -.72f),
                new Vector3(-.2f, 1.55f, 9f), new Vector3(.1f, 1.6f, 9f), 30f, 27f);
            b.script.stepShots[0] = find;
            Stand(b, find, Diddy + ".find", Diddy, p, .95f, .85f, 0f, "idle");
            Fx(b, find, .55f, XRay, p.World(.95f, .1f, .85f));
            Sfx(b, find, .55f, "XRay", .9f);
            Stand(b, find, GhostA + ".find", GhostA, p, 3.4f, stage.ghostDepth, 180f, "ambient_phone");
            Stand(b, find, GhostB + ".find", GhostB, p, .2f, stage.ghostDepth + 3f, 200f, "react_fear");

            // 2. Take them out: he catches one at a Starlink, their back to him.
            var s = Mark(b, stage.starlink);
            Prop(b, CutsceneProp.Kind.Starlink, 0, s, .75f, 2.4f, 165f);
            int strike = Shot(b, "strike", 2.2f, s, Victim + ".strike", new Vector3(-1.05f, 1.42f, -2.15f), new Vector3(-.75f, 1.5f, -1.8f),
                new Vector3(-.35f, 1.22f, 1.5f), new Vector3(-.3f, 1.22f, 1.5f), 28f, 28f, handheld: true);
            b.script.stepShots[1] = strike;
            Vector3 victim = new Vector3(.05f, 0f, 1.45f);
            string walker = Diddy + ".strike";
            Actor(b, Victim + ".strike", Victim, s, victim.x, victim.z, Toward(victim.x, victim.z, .75f, 2.4f));
            Appear(b, strike, Victim + ".strike", Victim);
            Clip(b, strike, Victim + ".strike", 0f, "interact_phone", 0f, .5f);
            Clip(b, strike, Victim + ".strike", 1f, "death_back", .1f);
            Walk(b, strike, walker, Diddy, s, -3.4f, 1.85f, -.95f, 1.5f, .8f, "run_f", lead: .15f);
            Clip(b, strike, walker, .75f, "idle", .15f);
            Axe(b, strike, walker, .65f);
            float contact = .65f + CombatTimeline.AxeContact;
            Sfx(b, strike, .65f, "MeleeSwing", .9f);
            Sfx(b, strike, contact, "GoreImpact", 1f);
            Fx(b, strike, contact, Blood, s.World(victim.x - .1f, 1.3f, victim.z));
            Fx(b, strike, contact, Jolt, s.World(0f, 0f, 0f));

            // 3. Destroy the evidence: he walks up from the edge of the frame, one swing, and it comes down, seen from low beside it.
            var e = Mark(b, stage.evidence);
            Prop(b, CutsceneProp.Kind.Evidence, stage.diddyItem, e, .75f, 1.75f, 200f);
            int smash = Shot(b, "smash", 2f, e, Diddy + ".smash", new Vector3(.1f, .95f, -1.9f), new Vector3(.1f, .98f, -1.55f),
                new Vector3(-.05f, 1.15f, 1.7f), new Vector3(-.05f, 1.15f, 1.7f), 24f, 24f);
            b.sequence.shots[smash].shotSize = FlintCinematicShotSize.Wide;
            b.script.stepShots[2] = smash;
            string smasher = Diddy + ".smash";
            Walk(b, smash, smasher, Diddy, e, -1.9f, 1.15f, -.95f, 1.6f, 1f, "walk_f");
            Clip(b, smash, smasher, .95f, "idle", .15f);
            Axe(b, smash, smasher, .8f);
            float crash = .8f + CombatTimeline.AxeContact;
            Sfx(b, smash, .8f, "MeleeSwing", .9f);
            Sfx(b, smash, crash, "BarricadeCrash", 1f);
            Sfx(b, smash, crash + .05f, "Shred", .7f);
            Fx(b, smash, crash, Collapse, e.World(.75f, 1f, 1.75f));
            Fx(b, smash, crash, Jolt, e.World(0f, 0f, 0f));

            // And he walks at the lens, the party cheering him on.
            Reveal(b, stage, 2f);
        }

        // ------------------------------------------------------------------------------------------------------ shared shots

        private static void Opening(Board b, CutsceneStage stage, float seconds)
        {
            var shot = new FlintCinematicShot
            {
                id = "opening", beatId = "opening", label = "Establishing — " + stage.slate, intent = "Where the party is, and whose side you're on.",
                durationSeconds = seconds, shotSize = FlintCinematicShotSize.ExtremeWide, transition = FlintCinematicTransition.FadeToBlack, transitionSeconds = .45f,
                ease = FlintCinematicEase.EaseOut, motion = FlintCinematicMotion.Bezier, aim = FlintCinematicAim.AuthoredRotation,
                cameraStartPosition = stage.craneFrom, cameraEndPosition = stage.craneTo,
                bezierControl1 = Vector3.Lerp(stage.craneFrom, stage.craneTo, .3f), bezierControl2 = Vector3.Lerp(stage.craneFrom, stage.craneTo, .7f),
                cameraStartEuler = Quaternion.LookRotation(stage.craneAimFrom - stage.craneFrom, Vector3.up).eulerAngles,
                cameraEndEuler = Quaternion.LookRotation(stage.craneAimTo - stage.craneTo, Vector3.up).eulerAngles,
                fieldOfView = MatchCutsceneRules.LensToFov(stage.craneLens), endFieldOfView = MatchCutsceneRules.LensToFov(stage.craneLensEnd),
                subjectPosition = stage.craneAimTo - Vector3.up * .9f, subjectHeight = 1.8f, allowSubjectOcclusion = true,
            };
            b.sequence.shots.Add(shot);
        }

        // Diddy walks straight at a low lens with the party behind him. The last thing you see before the match.
        private static void Reveal(Board b, CutsceneStage stage, float seconds)
        {
            var p = Mark(b, stage.party);
            string walker = Diddy + ".reveal";
            int shot = Shot(b, "reveal", seconds, p, walker, new Vector3(-.45f, .62f, -1.5f), new Vector3(-.4f, .62f, -1.05f),
                new Vector3(0f, 1.6f, 4f), new Vector3(0f, 1.6f, 2f), 30f, 30f);
            var s = b.sequence.shots[shot];
            s.aim = FlintCinematicAim.LookAtSubject;
            s.shotSize = FlintCinematicShotSize.Wide;
            s.allowSubjectOcclusion = true;   // he comes out of a doorway on some maps
            s.aimHeightNormalized = .8f;
            s.subjectViewport = new Vector2(.5f, .62f);
            Walk(b, shot, walker, Diddy, p, .15f, 6.1f, .05f, 1.75f, seconds, "walk_f");
            Sfx(b, shot, 0f, "BodySlam", .7f);
            foreach (var role in b.script.cast)
            {
                if (role.key != FanA && role.key != FanB) continue;
                bool a = role.key == FanA;
                Stand(b, shot, role.key + ".reveal", role.key, p, a ? -2.5f : 2.7f, a ? 4.6f : 5.4f, a ? 130f : 220f, a ? "emote_cheer" : "emote_clap");
            }
            b.script.closerAt = .55f;
        }

        // ------------------------------------------------------------------------------------------------------ building blocks

        private static StageMark Mark(Board b, StageMark mark) => new StageMark(new Vector3(mark.at.x, b.ground(mark.at), mark.at.z), mark.yaw);

        private static void Role(Board b, string key, bool diddy, bool ghost = false, bool phone = false) =>
            b.script.cast.Add(new CutsceneRole { key = key, diddy = diddy, ghost = ghost, phone = phone });

        private static void Prop(Board b, CutsceneProp.Kind kind, int item, StageMark mark, float x, float z, float yaw)
        {
            Vector3 at = mark.World(x, 0f, z);
            at.y = b.ground(at);
            b.script.props.Add(new CutsceneProp { kind = kind, item = item, at = at, yaw = mark.yaw + yaw });
        }

        private static float Toward(float x, float z, float toX, float toZ) => Mathf.Atan2(toX - x, toZ - z) * Mathf.Rad2Deg;

        // A camera move in a mark's space. Lenses are full-frame millimetres at the plan's shape.
        private static int Shot(Board b, string id, float seconds, StageMark mark, string subject, Vector3 from, Vector3 to, Vector3 aimFrom, Vector3 aimTo,
            float lens, float lensEnd, bool handheld = false)
        {
            Vector3 start = mark.World(from.x, from.y, from.z), end = mark.World(to.x, to.y, to.z);
            Vector3 lookStart = mark.World(aimFrom.x, aimFrom.y, aimFrom.z), lookEnd = mark.World(aimTo.x, aimTo.y, aimTo.z);
            var shot = new FlintCinematicShot
            {
                id = id, beatId = id, label = id, durationSeconds = seconds, subjectActorId = subject, shotSize = FlintCinematicShotSize.Medium,
                transition = FlintCinematicTransition.Cut, ease = FlintCinematicEase.Linear, motion = FlintCinematicMotion.Linear, aim = FlintCinematicAim.AuthoredRotation,
                cameraStartPosition = start, cameraEndPosition = end, bezierControl1 = start, bezierControl2 = end,
                cameraStartEuler = Quaternion.LookRotation(lookStart - start, Vector3.up).eulerAngles,
                cameraEndEuler = Quaternion.LookRotation(lookEnd - end, Vector3.up).eulerAngles,
                fieldOfView = MatchCutsceneRules.LensToFov(lens), endFieldOfView = MatchCutsceneRules.LensToFov(lensEnd),
                handheld = handheld, handheldStrength = handheld ? .5f : .15f, subjectHeight = 1.8f, subjectPosition = mark.at, aimHeightNormalized = .7f,
            };
            b.sequence.shots.Add(shot);
            return b.sequence.shots.Count - 1;
        }

        private static string ShotId(Board b, int shot) => b.sequence.shots[shot].id;

        private static void Actor(Board b, string id, string role, StageMark mark, float x, float z, float yaw)
        {
            Vector3 at = mark.World(x, 0f, z);
            at.y = b.ground(at);
            b.sequence.actors.Add(new FlintCinematicActor { id = id, position = at, facingEuler = new Vector3(0f, mark.yaw + yaw, 0f), height = 1.8f });
        }

        private static void Appear(Board b, int shot, string id, string role, bool phoneUp = false) =>
            b.script.appearances.Add(new CutsceneAppearance { actorId = id, role = role, shot = shot, phoneUp = phoneUp });

        private static void Stand(Board b, int shot, string id, string role, StageMark mark, float x, float z, float yaw, string clip, bool phoneUp = false, float offset = 0f)
        {
            Actor(b, id, role, mark, x, z, yaw);
            Appear(b, shot, id, role, phoneUp);
            Clip(b, shot, id, 0f, clip, 0f, offset);
        }

        // A straight walk or run between two points over this many seconds. The feet follow the ground it really covers. With a lead
        // the move starts that long before the shot does, so they're already at speed when we cut to them (Flint eases a move's ends).
        private static void Walk(Board b, int shot, string id, string role, StageMark mark, float x0, float z0, float x1, float z1, float seconds, string clip, float lead = 0f)
        {
            Vector3 end = mark.World(x1, 0f, z1);
            end.y = b.ground(end);
            Actor(b, id, role, mark, x0, z0, Toward(x0, z0, x1, z1));
            Appear(b, shot, id, role);
            // Times from the start of the scene (no shot id): a lead can begin in the shot before.
            float at = Mathf.Max(0f, FlintCinematicEvaluation.ShotStart(b.sequence, shot) - lead);
            b.sequence.cues.Add(new FlintCinematicCue
            {
                id = id + "-move", kind = FlintCinematicCueKind.Move, actorId = id, position = end, durationSeconds = seconds, timeSeconds = at,
            });
            b.sequence.cues.Add(new FlintCinematicCue
            {
                id = id + "-walk", kind = FlintCinematicCueKind.Event, actorId = id, value = ClipPrefix + clip, durationSeconds = seconds, timeSeconds = at, blendSeconds = 0f,
            });
        }

        private static void Clip(Board b, int shot, string actor, float at, string clip, float blend, float offset = 0f) =>
            b.sequence.cues.Add(new FlintCinematicCue
            {
                id = actor + "-" + clip + "-" + b.sequence.cues.Count, shotId = ShotId(b, shot), kind = FlintCinematicCueKind.Event, actorId = actor,
                value = ClipPrefix + clip, timeSeconds = at, blendSeconds = blend, offsetSeconds = offset,
            });

        private static void Axe(Board b, int shot, string actor, float at) =>
            b.sequence.cues.Add(new FlintCinematicCue
            {
                id = actor + "-axe-" + b.sequence.cues.Count, shotId = ShotId(b, shot), kind = FlintCinematicCueKind.Event, actorId = actor, value = AxeCue, timeSeconds = at,
            });

        private static void Sfx(Board b, int shot, float at, string cue, float volume) =>
            b.sequence.cues.Add(new FlintCinematicCue
            {
                id = ShotId(b, shot) + "-sfx-" + b.sequence.cues.Count, shotId = ShotId(b, shot), kind = FlintCinematicCueKind.Event,
                value = SfxPrefix + cue, timeSeconds = at, blendSeconds = volume,
            });

        private static void Fx(Board b, int shot, float at, string name, Vector3 where) =>
            b.sequence.cues.Add(new FlintCinematicCue
            {
                id = ShotId(b, shot) + "-" + name + "-" + b.sequence.cues.Count, shotId = ShotId(b, shot), kind = FlintCinematicCueKind.Event,
                value = name, timeSeconds = at, position = where,
            });

        private static FlintCinematicCue Event(int shot, float at, string name) => new FlintCinematicCue
        {
            id = "event-" + name, timeSeconds = at, kind = FlintCinematicCueKind.Event, value = name,
        };
    }
}

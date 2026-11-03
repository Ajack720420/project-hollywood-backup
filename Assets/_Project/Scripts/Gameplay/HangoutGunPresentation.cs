using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// The gun a guest holds at a hangout (NetworkPlayerCharacter.HangoutGunId): a pistol, SMG or shotgun built from the same
    /// meter-scale parts as the other held weapons, in both hands with the arms posed by IK exactly like the field ray gun.
    /// Cosmetic only; the shots, the hits and the ammo (there is none) are the host's.
    /// </summary>
    [DefaultExecutionOrder(201)]
    public sealed class HangoutGunPresentation : MonoBehaviour
    {
        private NetworkPlayerCharacter _player;
        private Transform _hand;
        private readonly WeaponModelRig[] _rigs = new WeaponModelRig[HangoutGunRules.Count];
        private HangoutGun _shown = HangoutGun.Fists;
        private float _hold, _shotAge = 10f;
        private Vector3 _shotEnd;
        private SurvivorArms _arms;

        // Same wrist socket as the ray gun (grip_r: fingers -z, index side +y, palm +x): the grip is at each model's origin.
        private static readonly Vector3 GunInHand = new Vector3(.035f, .094f, -.062f), GunEuler = new Vector3(-8, 180, 0);
        private static readonly Vector3[] SupportPalm =
        {
            Vector3.zero, new Vector3(0, -.082f, .055f), new Vector3(0, -.08f, .24f), new Vector3(0, -.06f, .4f),
        };
        private const float GunSize = .9f;

        public Transform Muzzle => _rigs[(int)_shown]?.muzzle;
        public HangoutGun Shown => _shown;

        public static void Attach(NetworkPlayerCharacter player)
        {
            if (!player || player.GetComponent<HangoutGunPresentation>()) return;
            player.gameObject.AddComponent<HangoutGunPresentation>().Build(player);
        }

        private void Build(NetworkPlayerCharacter player)
        {
            _player = player;
            var parent = player.survivorVisualRoot.transform;
            _rigs[(int)HangoutGun.Pistol] = BuildPistol(parent);
            _rigs[(int)HangoutGun.Smg] = BuildSmg(parent);
            _rigs[(int)HangoutGun.Shotgun] = BuildShotgun(parent);
            foreach (var rig in _rigs) if (rig != null) rig.root.gameObject.SetActive(false);
            foreach (var t in parent.GetComponentsInChildren<Transform>(true))
            {
                string n = t.name.ToLowerInvariant();
                if ((n == "hand_r" || n == "cc_base_r_hand") && !_hand) _hand = t;
            }
            foreach (var socket in parent.GetComponentsInChildren<Transform>(true)) if (socket.name == "grip_r") { _hand = socket; break; }
            if (player.IsOwner && !player.IsBot.Value) UI.HangoutHud.Attach(player);
        }

        // ---------------------------------------------------------------- models (+z is the way it points, the grip sits at the origin)
        private static WeaponModelRig BuildPistol(Transform parent)
        {
            var rig = new WeaponModelRig { root = WeaponModelFactory.Root(parent, "Hangout pistol") };
            var r = rig.root;
            WeaponModelFactory.Box(r, "Polymer frame", new Vector3(0, .012f, .055f), new Vector3(.03f, .032f, .15f), "Rubber", .008f);
            WeaponModelFactory.Box(r, "Grip", new Vector3(0, -.052f, .004f), new Vector3(.032f, .108f, .056f), "Rubber", .01f, new Vector3(-14, 0, 0));
            WeaponModelFactory.Box(r, "Trigger guard", new Vector3(0, -.004f, .066f), new Vector3(.012f, .012f, .05f), "Rubber", .003f);
            WeaponModelFactory.Box(r, "Trigger", new Vector3(0, -.014f, .046f), new Vector3(.006f, .02f, .008f), "Steel", .002f);
            rig.slide = WeaponModelFactory.Box(r, "Steel slide", new Vector3(0, .045f, .075f), new Vector3(.034f, .04f, .19f), "Gunmetal", .009f);
            rig.slideRest = rig.slide.localPosition;
            WeaponModelFactory.Cylinder(r, "Barrel tip", new Vector3(0, .045f, .175f), .009f, .03f, "Steel", new Vector3(90, 0, 0));
            WeaponModelFactory.Box(r, "Front sight", new Vector3(0, .069f, .16f), new Vector3(.006f, .01f, .012f), "Steel", .002f);
            WeaponModelFactory.Box(r, "Rear sight", new Vector3(0, .069f, -.005f), new Vector3(.016f, .01f, .01f), "Steel", .002f);
            rig.muzzle = WeaponModelFactory.Root(r, "Muzzle"); rig.muzzle.localPosition = new Vector3(0, .045f, .195f);
            return rig;
        }

        private static WeaponModelRig BuildSmg(Transform parent)
        {
            var rig = new WeaponModelRig { root = WeaponModelFactory.Root(parent, "Hangout SMG") };
            var r = rig.root;
            WeaponModelFactory.Box(r, "Receiver", new Vector3(0, .03f, .14f), new Vector3(.05f, .075f, .3f), "Gunmetal", .01f);
            WeaponModelFactory.Box(r, "Top cover", new Vector3(0, .074f, .22f), new Vector3(.04f, .014f, .22f), "Steel", .004f);
            WeaponModelFactory.Box(r, "Handguard", new Vector3(0, .028f, .32f), new Vector3(.056f, .062f, .14f), "Rubber", .01f);
            WeaponModelFactory.Cylinder(r, "Barrel", new Vector3(0, .032f, .415f), .014f, .12f, "Steel", new Vector3(90, 0, 0));
            WeaponModelFactory.Box(r, "Pistol grip", new Vector3(0, -.058f, .004f), new Vector3(.038f, .118f, .05f), "Rubber", .01f, new Vector3(-12, 0, 0));
            WeaponModelFactory.Box(r, "Magazine", new Vector3(0, -.09f, .15f), new Vector3(.03f, .17f, .052f), "Steel", .006f, new Vector3(6, 0, 0));
            WeaponModelFactory.Box(r, "Wire stock", new Vector3(0, .03f, -.15f), new Vector3(.022f, .034f, .18f), "Steel", .004f);
            WeaponModelFactory.Box(r, "Stock pad", new Vector3(0, .03f, -.245f), new Vector3(.03f, .08f, .014f), "Rubber", .004f);
            rig.slide = WeaponModelFactory.Box(r, "Cocking handle", new Vector3(.03f, .045f, .1f), new Vector3(.012f, .018f, .04f), "Steel", .003f);
            rig.slideRest = rig.slide.localPosition;
            rig.muzzle = WeaponModelFactory.Root(r, "Muzzle"); rig.muzzle.localPosition = new Vector3(0, .032f, .48f);
            return rig;
        }

        private static WeaponModelRig BuildShotgun(Transform parent)
        {
            var rig = new WeaponModelRig { root = WeaponModelFactory.Root(parent, "Hangout shotgun") };
            var r = rig.root;
            WeaponModelFactory.Box(r, "Receiver", new Vector3(0, .028f, .1f), new Vector3(.05f, .078f, .24f), "Gunmetal", .01f);
            WeaponModelFactory.Cylinder(r, "Barrel", new Vector3(0, .045f, .5f), .02f, .72f, "Steel", new Vector3(90, 0, 0));
            WeaponModelFactory.Cylinder(r, "Magazine tube", new Vector3(0, .0f, .42f), .016f, .56f, "Gunmetal", new Vector3(90, 0, 0));
            WeaponModelFactory.Box(r, "Bead sight", new Vector3(0, .07f, .84f), new Vector3(.008f, .012f, .012f), "Brass", .002f);
            rig.slide = WeaponModelFactory.Box(r, "Pump", new Vector3(0, -.004f, .4f), new Vector3(.052f, .046f, .16f), "Wood", .008f);
            rig.slideRest = rig.slide.localPosition;
            WeaponModelFactory.Box(r, "Pistol grip", new Vector3(0, -.058f, .004f), new Vector3(.036f, .112f, .05f), "Wood", .01f, new Vector3(-14, 0, 0));
            WeaponModelFactory.Box(r, "Stock", new Vector3(0, .0f, -.2f), new Vector3(.04f, .095f, .34f), "Wood", .012f, new Vector3(-5, 0, 0));
            WeaponModelFactory.Box(r, "Recoil pad", new Vector3(0, -.014f, -.372f), new Vector3(.044f, .104f, .014f), "Rubber", .004f, new Vector3(-5, 0, 0));
            rig.muzzle = WeaponModelFactory.Root(r, "Muzzle"); rig.muzzle.localPosition = new Vector3(0, .045f, .87f);
            return rig;
        }

        // ---------------------------------------------------------------- following the hand
        private void LateUpdate()
        {
            if (!_player) return;
            var actor = _player;
            bool visible = actor.IsSpawned && actor.IsAlive.Value && !actor.IsHidden.Value && !actor.IsRecoveryProxy.Value;
            var gun = visible && MatchStateNetwork.HangoutLive && actor.Role.Value == PlayerRole.Survivor && actor.survivorVisualRoot.activeInHierarchy &&
                !actor.HandsOccupiedByMechanics && !actor.IsRidingVehicle ? actor.HangoutGunHeld : HangoutGun.Fists;
            if (gun != _shown)
            {
                if (_rigs[(int)_shown] != null) _rigs[(int)_shown].root.gameObject.SetActive(false);
                _shown = gun;
                if (_rigs[(int)_shown] != null) _rigs[(int)_shown].root.gameObject.SetActive(true);
            }
            bool armed = _shown != HangoutGun.Fists;
            _hold = Mathf.MoveTowards(_hold, armed ? 1f : 0f, Time.deltaTime / .15f);
            // A bat in the other hand has no business next to a gun.
            if (armed && actor.equippedBatVisual) actor.equippedBatVisual.SetActive(false);
            if (!armed) return;

            var rig = _rigs[(int)_shown];
            _arms ??= SurvivorArms.Of(actor);
            bool ik = _arms != null && _arms.RightArm && _hand && _hand.name == "grip_r";
            if (ik && _hold > 0f) HoldGun(_hold);
            WeaponGrip.Follow(rig.root, _hand, actor.transform, new Vector3(.32f, 1.15f, .3f), GunInHand, GunEuler, GunSize);
            if (!ik) WeaponGrip.Aim(rig.root, actor.transform, _shotAge < .35f ? _shotEnd - rig.root.position : actor.FlashlightDirection);
            _shotAge += Time.deltaTime;
            float kick = Mathf.Sin(Mathf.Clamp01(_shotAge / .16f) * Mathf.PI);
            rig.root.position -= rig.root.forward * (kick * (_shown == HangoutGun.Shotgun ? .05f : .03f));
            rig.root.rotation *= Quaternion.Euler(-kick * (_shown == HangoutGun.Shotgun ? 7f : 4f), 0, 0);
            rig.Kick(_shotAge / .16f);
            if (ik && _hold > 0f && _arms.LeftArm && !SurvivorHold.Pouring(actor)) SteadyGun(rig, _hold);
        }

        // In front of the right side of the chest, pointing where the guest looks (shots point at their end), pitch kept to
        // what an arm can hold. The right hand's socket is then solved onto it.
        private void HoldGun(float weight)
        {
            var actor = _player.transform;
            Vector3 aim = _shotAge < .35f ? _shotEnd - (actor.position + Vector3.up * 1.3f) : _player.FlashlightDirection;
            if (aim.sqrMagnitude < .001f) aim = actor.forward;
            aim.Normalize();
            Vector3 flat = Vector3.ProjectOnPlane(aim, Vector3.up);
            if (flat.sqrMagnitude < .01f || Vector3.Dot(flat.normalized, actor.forward) < .25f) flat = actor.forward;
            flat.Normalize();
            float pitch = Mathf.Clamp(Mathf.Asin(Mathf.Clamp(aim.y, -1f, 1f)) * Mathf.Rad2Deg, -25f, 35f) * Mathf.Deg2Rad;
            Vector3 dir = flat * Mathf.Cos(pitch) + Vector3.up * Mathf.Sin(pitch);
            Quaternion gunRot = Quaternion.LookRotation(dir, Vector3.up);
            Vector3 gunPos = _arms.upperR.position - Vector3.up * .25f - actor.right * .04f + flat * .3f;
            Quaternion gripRot = gunRot * Quaternion.Inverse(Quaternion.Euler(GunEuler));
            Vector3 gripPos = gunPos - gripRot * GunInHand;
            TwoBoneIK.HandForSocket(_arms.handR, _hand, gripPos, gripRot, out var handPos, out var handRot);
            TwoBoneIK.Solve(_arms.upperR, _arms.lowerR, _arms.handR, handPos, handRot, actor.right * .5f - Vector3.up * .85f - actor.forward * .2f, weight);
        }

        // The other hand cupped under the front of the gun, fingers across and the thumb along the barrel.
        private void SteadyGun(WeaponModelRig rig, float weight)
        {
            var actor = _player.transform;
            Vector3 palm = rig.root.TransformPoint(SupportPalm[(int)_shown]), hint = -actor.right * .6f - Vector3.up * .75f;
            var gun = rig.root;
            if (!_arms.gripL) { TwoBoneIK.Solve(_arms.upperL, _arms.lowerL, _arms.handL, palm - gun.forward * .06f, Quaternion.identity, hint, weight, false); return; }
            Vector3 fingers = Vector3.ProjectOnPlane(gun.right * .75f + gun.forward * .6f, gun.up).normalized, x = -gun.up;
            Quaternion socketRot = Quaternion.LookRotation(fingers, Vector3.Cross(fingers, x));
            Vector3 socketPos = palm - socketRot * new Vector3(-.035f, 0, .075f);
            TwoBoneIK.HandForSocket(_arms.handL, _arms.gripL, socketPos, socketRot, out var handPos, out var handRot);
            TwoBoneIK.Solve(_arms.upperL, _arms.lowerL, _arms.handL, handPos, handRot, hint, weight);
        }

        /// <summary>The host's confirmed shot, on every peer: recoil, the tracer from the muzzle, and the sound once per shot.</summary>
        public void Fire(Vector3 origin, Vector3 end, HangoutGun gun, bool hit, bool sound)
        {
            _shotAge = 0f; _shotEnd = end;
            var muzzle = _rigs[(int)gun]?.muzzle;
            if (muzzle && _shown == gun) origin = muzzle.position;
            // Stopped short of its range: it hit something, so it sparks there. One flash and one crack per trigger pull.
            BulletTracers.Fire(origin, end, hit || Vector3.Distance(origin, end) < HangoutGunRules.Of(gun).range - .5f, sound);
            if (sound) GunSfx.Shot(gun, origin);
            _player?.WeaponFireFeel(false, hit);
        }
    }
}

using System;
using System.Collections.Generic;
using ProjectHollywood.Audio;
using ProjectHollywood.Interaction;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using Unity.Netcode;
using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// One drivable model: its name, body size (x width, y height, z length) and the Resources path of the prefab that draws it.
    /// Models are loaded when a car of that model first exists, so the game never holds them in memory otherwise.
    /// </summary>
    [Serializable]
    public struct VehicleModelInfo
    {
        public string name;
        public Vector3 size;
        public string resource;
    }

    /// <summary>
    /// A car at a hangout (VehicleRules): a networked prefab the host drives with simple arcade physics, four seats (the
    /// first is the driver's), a horn, an engine that follows the speed and headlights at night. Clients draw it from the
    /// transform the host sends. Riders are hidden bodies carried along (like the D train's passengers); stepping out puts
    /// them beside a door, and bailing out of a fast car throws them.
    /// </summary>
    [RequireComponent(typeof(NetworkObject))]
    public sealed class HangoutVehicle : NetworkBehaviour
    {
        public VehicleModelInfo[] models = new VehicleModelInfo[0];

        public NetworkVariable<byte> Model = new NetworkVariable<byte>(0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        public NetworkVariable<VehicleSeats> Seats = new NetworkVariable<VehicleSeats>(VehicleSeats.Empty, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        /// <summary>The radio's preset (CarRadioRules; 0 = off). It stays as the last rider left it and plays while anyone sits in the car.</summary>
        public NetworkVariable<byte> Station = new NetworkVariable<byte>(CarRadioRules.Off, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        public static readonly List<HangoutVehicle> All = new List<HangoutVehicle>();

        private Rigidbody _body;
        private BoxCollider _hull;
        private readonly List<Collider> _colliders = new List<Collider>();
        private readonly List<GameObject> _doors = new List<GameObject>();
        private PhysicsMaterial _slick;
        private AudioSource _engine;
        private CarRadio _radio;
        private float _nextTune;
        private Light[] _lights;
        private GameObject _visual;
        private int _visualModel = -1;
        private Vector3 _home; private float _homeYaw;
        // The open world (HangoutWorldLayout): a longer top end, the body follows the road's rise and fall, headlights reach further.
        private bool _world;
        private Vector3 _groundNormalSum; private int _groundContacts;

        // host
        private DriveInput _input;
        private float _lastGrounded = -10f, _nextHonk;
        private float _speed;
        private readonly Dictionary<ulong, float> _rammed = new Dictionary<ulong, float>();
        private readonly Collider[] _sweep = new Collider[24];

        // every peer (the host reads its own physics, a client the transform it was sent)
        private Vector3 _lastPosition;
        private bool _haveLast;
        private float _speedShown;

        public int ModelIndex => Mathf.Clamp(Model.Value, 0, Mathf.Max(0, models.Length - 1));
        public VehicleModelInfo Info => models != null && models.Length > 0 ? models[ModelIndex] : new VehicleModelInfo { name = "car", size = new Vector3(1.9f, 1.5f, 4.6f) };
        public string DisplayName => Info.name;
        /// <summary>Signed speed along the car's heading, m/s (negative reversing).</summary>
        public float SpeedMetresPerSecond => _speedShown;
        public Vector3 Home => _home;
        /// <summary>True for a car in the open world (its top speed and steering are the open world's).</summary>
        public bool OpenWorld => _world;
        /// <summary>This peer's speaker for the car's radio (null on a host with nobody to play to).</summary>
        public CarRadio Radio => _radio;

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();
            if (!All.Contains(this)) All.Add(this);
            _body = GetComponent<Rigidbody>();
            if (_body)
            {
                _body.isKinematic = !IsServer;
                _body.interpolation = IsServer ? RigidbodyInterpolation.Interpolate : RigidbodyInterpolation.None;
            }
            Model.OnValueChanged += OnModelChanged;
            // A client already holds the model it was sent; the host sets it right after spawning (HangoutVehicles.SpawnServer).
            if (!IsServer) ApplyModel();
            if (IsServer) { _home = transform.position; _homeYaw = transform.eulerAngles.y; }
            _world = gameObject.scene.name == HangoutWorldLayout.Scene || UnityEngine.SceneManagement.SceneManager.GetActiveScene().name == HangoutWorldLayout.Scene;
            _lastPosition = transform.position; _haveLast = false;
        }

        public override void OnNetworkDespawn()
        {
            Model.OnValueChanged -= OnModelChanged;
            All.Remove(this);
            if (_engine) _engine.Stop();
            base.OnNetworkDespawn();
        }

        public override void OnDestroy()
        {
            All.Remove(this);
            base.OnDestroy();
        }

        private void OnModelChanged(byte previous, byte next) => ApplyModel();

        // ---------------------------------------------------------------- the body (the model drawn and the colliders around it)
        /// <summary>Draws the current model and fits the colliders and lights to it. Safe to repeat.</summary>
        public void ApplyModel()
        {
            int index = ModelIndex;
            if (_visualModel != index)
            {
                if (_visual) Destroy(_visual);
                _visual = null; _visualModel = index;
                if (models.Length > 0 && !string.IsNullOrEmpty(models[index].resource))
                {
                    var template = Resources.Load<GameObject>(models[index].resource);
                    if (template != null)
                    {
                        _visual = Instantiate(template, transform);
                        _visual.name = "Model — " + models[index].name;
                        _visual.transform.localPosition = Vector3.zero; _visual.transform.localRotation = Quaternion.identity;
                        // A phone's shadow budget is spent on the world: a car casts none there.
                        if (Application.isMobilePlatform)
                            foreach (var renderer in _visual.GetComponentsInChildren<Renderer>(true)) renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    }
                    else Debug.LogWarning("[Hangout] Car model missing: " + models[index].resource);
                }
            }
            BuildColliders();
            BuildLights();
            if (_body)
            {
                _body.mass = 1400f; _body.linearDamping = 0f; _body.angularDamping = 0f;
                _body.constraints = RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ;
                _body.collisionDetectionMode = IsServer ? CollisionDetectionMode.ContinuousDynamic : CollisionDetectionMode.Discrete;
                _body.centerOfMass = new Vector3(0f, .25f, 0f);
                // A resting body falls asleep and stops reporting ground contacts, which the host drives by.
                _body.sleepThreshold = 0f;
            }
        }

        private void BuildColliders()
        {
            foreach (var c in _colliders) if (c) Destroy(c.gameObject == gameObject ? (UnityEngine.Object)c : c.gameObject);
            _colliders.Clear();
            foreach (var d in _doors) if (d) Destroy(d);
            _doors.Clear();
            var size = Info.size;
            if (!_slick)
                _slick = new PhysicsMaterial("Vehicle slick")
                { dynamicFriction = 0f, staticFriction = 0f, bounciness = 0f, frictionCombine = PhysicsMaterialCombine.Minimum, bounceCombine = PhysicsMaterialCombine.Minimum };
            // A body held above the road on four round wheels: curbs roll under it instead of stopping it.
            const float wheel = .34f;
            float hullBottom = .5f, hullHeight = Mathf.Max(.6f, size.y - hullBottom);
            _hull = gameObject.AddComponent<BoxCollider>();
            _hull.size = new Vector3(size.x * .96f, hullHeight, size.z * .97f);
            _hull.center = new Vector3(0f, hullBottom + hullHeight * .5f, 0f);
            _hull.sharedMaterial = _slick;
            _colliders.Add(_hull);
            for (int i = 0; i < 4; i++)
            {
                var go = new GameObject("Wheel " + i) { layer = gameObject.layer };
                go.transform.SetParent(transform, false);
                go.transform.localPosition = new Vector3((i % 2 == 0 ? -1f : 1f) * size.x * .42f, wheel, (i < 2 ? 1f : -1f) * size.z * .32f);
                var sphere = go.AddComponent<SphereCollider>();
                sphere.radius = wheel; sphere.sharedMaterial = _slick;
                _colliders.Add(sphere);
            }
            // The prompt is measured to the thing you're facing, and a car's middle is too far from where you stand: one door
            // trigger by each seat, so the prompt appears beside the car and never through it.
            for (int i = 0; i < 4; i++)
            {
                var door = new GameObject("Door " + i) { layer = gameObject.layer };
                door.transform.SetParent(transform, false);
                var at = VehicleRules.ExitOffset(i, 0, size.x * .5f, size.z); at.x *= (size.x * .5f + .15f) / (size.x * .5f + .95f);
                door.transform.localPosition = new Vector3(at.x, .9f, at.z);
                var trigger = door.AddComponent<BoxCollider>();
                trigger.isTrigger = true; trigger.size = new Vector3(.9f, 1.6f, 1.3f);
                door.AddComponent<VehicleDoor>().vehicle = this;
                _doors.Add(door);
            }
        }

        private void BuildLights()
        {
            if (_lights != null) foreach (var l in _lights) if (l) Destroy(l.gameObject);
            _lights = null;
            // Headlights only where a phone's light budget isn't at stake.
            if (Application.isMobilePlatform || SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return;
            var size = Info.size;
            _lights = new Light[2];
            for (int i = 0; i < 2; i++)
            {
                var go = new GameObject("Headlight " + i);
                go.transform.SetParent(transform, false);
                go.transform.localPosition = new Vector3((i == 0 ? -1f : 1f) * size.x * .3f, .75f, size.z * .5f);
                go.transform.localRotation = Quaternion.Euler(4f, 0f, 0f);
                var light = go.AddComponent<Light>();
                light.type = LightType.Spot; light.spotAngle = 64f; light.innerSpotAngle = 30f; light.range = 24f; light.intensity = 5f;
                light.color = new Color(1f, .96f, .84f); light.shadows = LightShadows.None; light.enabled = false;
                _lights[i] = light;
            }
        }

        // ---------------------------------------------------------------- seats
        public int SeatOf(NetworkPlayerCharacter player) => player == null ? -1 : Seats.Value.IndexOf(player.SessionClientId);
        public NetworkPlayerCharacter Driver => PlayerAt(0);
        public string DriverName => Driver != null ? Driver.PlayerNameNet.Value.ToString() : "nobody";
        public bool HasDriver => Seats.Value.Get(0) != VehicleSeats.Free;

        public NetworkPlayerCharacter PlayerAt(int seat)
        {
            ulong id = Seats.Value.Get(seat);
            if (id == VehicleSeats.Free) return null;
            var actors = NetworkPlayerCharacter.MechanicsActors;
            for (int i = 0; i < actors.Count; i++) if (actors[i] != null && actors[i].IsSpawned && actors[i].SessionClientId == id) return actors[i];
            return null;
        }

        /// <summary>The car this guest is sitting in, from the replicated seats (every peer).</summary>
        public static HangoutVehicle Carrying(NetworkPlayerCharacter player)
        {
            if (player == null) return null;
            for (int i = 0; i < All.Count; i++) if (All[i] != null && All[i].IsSpawned && All[i].SeatOf(player) >= 0) return All[i];
            return null;
        }

        public Vector3 SeatWorld(int seat)
        {
            var size = Info.size;
            return transform.TransformPoint(VehicleRules.SeatOffset(seat, size.x * .5f, size.z) + Vector3.up * .35f);
        }

        // ---------------------------------------------------------------- boarding (the doors, VehicleDoor, are the interactables)
        public bool CanInteract(NetworkPlayerCharacter player)
        {
            if (player == null || !IsSpawned || !MatchStateNetwork.HangoutLive || !player.IsAlive.Value || player.IsHidden.Value) return false;
            if (player.Role.Value != PlayerRole.Survivor || player.IsRidingVehicle) return false;
            if (!VehicleRules.CanBoard(_speedShown, Seats.Value.FirstFree())) return false;
            if (_hull == null) return false;
            Vector3 reach = _hull.ClosestPoint(player.transform.position + Vector3.up * .9f);
            return (reach - (player.transform.position + Vector3.up * .9f)).sqrMagnitude <= VehicleRules.ReachToDoor * VehicleRules.ReachToDoor;
        }

        public bool HasAvailableAction(NetworkPlayerCharacter player) => Seats.Value.FirstFree() >= 0;

        public string GetPromptText(NetworkPlayerCharacter player)
        {
            int free = Seats.Value.FirstFree();
            if (free < 0) return "Car is full";
            return free == 0 ? $"[F] Drive the {DisplayName}" : $"[F] Ride with {DriverName}";
        }

        // ---------------------------------------------------------------- host: getting in and out
        public bool TryEnterServer(NetworkPlayerCharacter player)
        {
            if (!IsServer || !CanInteract(player)) return false;
            int seat = Seats.Value.FirstFree();
            if (seat < 0) return false;
            Seats.Value = Seats.Value.With(seat, player.SessionClientId);
            player.OnEnterVehicleServer(this, seat);
            return true;
        }

        public bool ExitServer(NetworkPlayerCharacter player, bool force = false)
        {
            if (!IsServer || player == null) return false;
            int seat = SeatOf(player);
            if (seat < 0) return false;
            FindExit(seat, out Vector3 spot, out float yaw);
            float speed = _speed;
            Vector3 heading = _body ? _body.linearVelocity : Vector3.zero;
            Seats.Value = Seats.Value.With(seat, VehicleSeats.Free);
            if (seat == 0) _input = default;
            player.OnExitVehicleServer(spot, yaw, VehicleRules.BailsOut(speed) && !force ? heading : Vector3.zero);
            return true;
        }

        public void EjectAllServer()
        {
            for (int seat = 0; seat < VehicleSeats.Count; seat++) { var p = PlayerAt(seat); if (p != null) ExitServer(p, true); }
            Seats.Value = VehicleSeats.Empty;
        }

        // A clear floor point beside the seat's door, else the other side, the back, the front; the roof as a last resort.
        private void FindExit(int seat, out Vector3 spot, out float yaw)
        {
            var size = Info.size;
            yaw = transform.eulerAngles.y;
            for (int attempt = 0; attempt < VehicleRules.ExitAttempts; attempt++)
            {
                Vector3 world = transform.TransformPoint(VehicleRules.ExitOffset(seat, attempt, size.x * .5f, size.z));
                if (!Physics.Raycast(world + Vector3.up * 2f, Vector3.down, out var hit, 4.5f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ||
                    hit.collider.transform.IsChildOf(transform)) continue;
                Vector3 feet = hit.point + Vector3.up * .04f;
                if (GameplayPhysics.CanOccupy(feet, 1.8f, .36f, null)) { spot = feet; return; }
            }
            spot = transform.position + Vector3.up * (size.y + .4f);
        }

        // ---------------------------------------------------------------- host: driving
        /// <summary>Server: the driver's controls (NetworkPlayerCharacter.SubmitDriveInputRpc).</summary>
        public void SetInputServer(DriveInput input) => _input = input;

        public void HonkServer()
        {
            if (!IsServer || Time.time < _nextHonk) return;
            _nextHonk = Time.time + 2.5f;
            HonkRpc();
        }

        [Rpc(SendTo.Everyone, InvokePermission = RpcInvokePermission.Server)]
        private void HonkRpc() => GunSfx.Horn(transform.position);

        /// <summary>Server: a rider turns the dial (+1 next preset, -1 back; OFF is on the dial too). Anyone in the car may.</summary>
        public bool TuneServer(NetworkPlayerCharacter rider, int step)
        {
            if (!IsServer || step == 0 || SeatOf(rider) < 0 || Time.unscaledTime < _nextTune) return false;
            _nextTune = Time.unscaledTime + CarRadioRules.TuneCooldownSeconds;
            Station.Value = CarRadioRules.Step(Station.Value, step);
            return true;
        }

        // The thump when a car meets someone: the same hit sound as a bat, heavier.
        [Rpc(SendTo.Everyone, InvokePermission = RpcInvokePermission.Server)]
        private void RamRpc(Vector3 at) => AudioManager.Instance?.Play3D(SoundCue.MeleeHit, at, 40f, 1.4f);

        /// <summary>Server: surges or governs the car along its ramp or runway heading and adds an optional vertical launch kick.</summary>
        public void ApplyStuntBoostServer(float minForwardSpeed, float upImpulse = 0f, Vector3 alignDir = default, float maxForwardSpeed = 0f)
        {
            if (!IsServer || _body == null) return;
            Vector3 v = _body.linearVelocity;
            Vector3 horizFwd = transform.forward; horizFwd.y = 0f;
            horizFwd = horizFwd.sqrMagnitude > .001f ? horizFwd.normalized : Vector3.forward;
            float alignSlope = 0f;
            if (alignDir.sqrMagnitude > .01f)
            {
                Vector3 a = new Vector3(alignDir.x, 0f, alignDir.z);
                float hLen = a.magnitude;
                if (hLen > .001f)
                {
                    a /= hLen;
                    // Ignore boost pads when backing or driving wrong-way into a jump lip.
                    if (Vector3.Dot(horizFwd, a) < .2f && Vector3.Dot(v, a) < 2f) return;
                    if (Vector3.Dot(horizFwd, a) > .45f) horizFwd = Vector3.Slerp(horizFwd, a, .38f).normalized;
                    if (alignDir.y > .08f) alignSlope = Mathf.Clamp(alignDir.y / hLen, 0f, .95f);
                }
            }
            float horizSpeed = Mathf.Sqrt(v.x * v.x + v.z * v.z);
            float slope = v.y > 0f && horizSpeed > 2f ? Mathf.Clamp(v.y / horizSpeed, 0f, .95f) : 0f;
            slope = Mathf.Max(slope, alignSlope);
            Vector3 boostDir = new Vector3(horizFwd.x, slope, horizFwd.z).normalized;
            float current = Vector3.Dot(v, boostDir);
            if (current < minForwardSpeed) v += boostDir * (minForwardSpeed - current);
            else if (maxForwardSpeed > 0f && current > maxForwardSpeed) v -= boostDir * ((current - maxForwardSpeed) * .95f);
            if (upImpulse > 0f) v.y = Mathf.Max(v.y, upImpulse);
            _body.linearVelocity = v;
            StuntPulseRpc(0, transform.position);
        }

        /// <summary>Server: adds a modest horizontal speed bonus on true rigidbody velocity when threading a sky ring.</summary>
        public void AddStuntSpeedServer(float delta)
        {
            if (!IsServer || _body == null || delta <= 0f) return;
            Vector3 v = _body.linearVelocity;
            Vector3 dir = new Vector3(v.x, 0f, v.z);
            dir = dir.sqrMagnitude > .25f ? dir.normalized : new Vector3(transform.forward.x, 0f, transform.forward.z).normalized;
            _body.linearVelocity = v + dir * delta;
        }

        [Rpc(SendTo.Everyone, InvokePermission = RpcInvokePermission.Server)]
        public void StuntPulseRpc(byte kind, Vector3 at)
        {
            if (kind == 0) GunSfx.StuntBoost(at);
            else if (kind == 1) GunSfx.StuntChime(at);
        }

        private void FixedUpdate()
        {
            if (!IsServer || !IsSpawned || _body == null) return;
            PruneSeats();
            var driver = Driver;
            DriveInput input = driver != null && VehicleRules.InputFresh(driver.DriveInputAge) ? _input : default;
            Drive(input, Time.fixedDeltaTime);
            Ram();
            if (transform.position.y < VehicleRules.FallY(_world)) GoHome();
        }

        private void Drive(DriveInput input, float dt)
        {
            Vector3 velocity = _body.linearVelocity;
            Vector3 forward = transform.forward; forward.y = 0f;
            forward = forward.sqrMagnitude > .001f ? forward.normalized : Vector3.forward;
            Vector3 right = Vector3.Cross(Vector3.up, forward);
            // In the open world the car drives along the ground under it (long grades at 40 m/s), not a level plane.
            Vector3 up = Vector3.up;
            if (_world && _groundContacts > 0)
            {
                Vector3 n = _groundNormalSum / _groundContacts;
                if (n.y > .7f)
                {
                    up = n.normalized;
                    forward = Vector3.ProjectOnPlane(forward, up).normalized;
                    right = Vector3.Cross(up, forward);
                }
            }
            _groundNormalSum = Vector3.zero; _groundContacts = 0;
            float along = Vector3.Dot(velocity, forward), across = Vector3.Dot(velocity, right), lift = Vector3.Dot(velocity, up);
            if (Time.time - _lastGrounded < .15f)
            {
                along = VehicleRules.ForwardStep(along, input.throttle, input.handbrake, dt, _world);
                across = VehicleRules.LateralStep(across, input.handbrake, dt);
                _body.angularVelocity = Vector3.up * (VehicleRules.YawRate(along, input.steer, _world) * Mathf.Deg2Rad);
                _body.linearVelocity = forward * along + right * across + up * lift;
            }
            _speed = along;
        }

        private void OnCollisionStay(Collision collision)
        {
            if (!IsServer) return;
            bool grounded = false;
            for (int i = 0; i < collision.contactCount; i++)
            {
                var normal = collision.GetContact(i).normal;
                if (normal.y <= .45f) continue;
                grounded = true;
                if (!_world) break;
                _groundNormalSum += normal; _groundContacts++;
            }
            if (grounded) _lastGrounded = Time.time;
        }

        // A moving car throws whoever it meets, just ahead of the bumper, before the two ever touch.
        private void Ram()
        {
            if (!VehicleRules.Rams(_speed)) return;
            var driver = Driver;
            bool allowPlayerPrank = driver == null || !driver.IsHangoutChilling;
            var size = Info.size;
            float sign = _speed >= 0f ? 1f : -1f;
            float lookAhead = Mathf.Clamp(Mathf.Abs(_speed) * .08f, .4f, 1.8f);
            Vector3 centre = transform.TransformPoint(new Vector3(0f, 1f, sign * (size.z * .5f + lookAhead * .5f - .2f)));
            Vector3 half = new Vector3(size.x * .5f + .15f, .95f, lookAhead * .5f + .35f);
            int count = Physics.OverlapBoxNonAlloc(centre, half, _sweep, transform.rotation, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                var hitCol = _sweep[i];
                if (hitCol == null) continue;
                var zombie = hitCol.GetComponentInParent<HangoutZombie>();
                if (zombie != null && zombie.IsActive && !zombie.IsDead)
                {
                    Vector3 zAway = (transform.forward * sign + Vector3.up * .35f).normalized;
                    zombie.CarSplatterServer(driver, zAway);
                    continue;
                }
                if (!allowPlayerPrank) continue;
                var victim = hitCol.GetComponentInParent<NetworkPlayerCharacter>();
                if (victim == null || !victim.IsSpawned || !victim.IsAlive.Value || victim.IsHidden.Value || victim.IsRecoveryProxy.Value || victim.IsHangoutChilling || SeatOf(victim) >= 0) continue;
                if (_rammed.TryGetValue(victim.SessionClientId, out float until) && Time.time < until) continue;
                Vector3 side = transform.right * (Vector3.Dot(victim.transform.position - transform.position, transform.right) >= 0f ? 1f : -1f);
                Vector3 away = transform.forward * sign + side * .45f;
                away.y = 0f;
                if (victim.LaunchServer(away.normalized, VehicleRules.RamLaunchSpeed(_speed), VehicleRules.RamLaunchUp, "RUN OVER"))
                {
                    _rammed[victim.SessionClientId] = Time.time + VehicleRules.RamCooldownSeconds;
                    _body.linearVelocity *= .94f;
                    RamRpc(victim.transform.position);
                }
            }
        }

        private void PruneSeats()
        {
            var seats = Seats.Value;
            if (seats.Occupants == 0) return;
            bool live = MatchStateNetwork.HangoutLive;
            for (int seat = 0; seat < VehicleSeats.Count; seat++)
            {
                ulong id = seats.Get(seat);
                if (id == VehicleSeats.Free) continue;
                var rider = PlayerAt(seat);
                // Gone, down, or put back on their feet by something else (BACK TO SPAWN): the seat is theirs no longer.
                if (!live || rider == null || !rider.IsAlive.Value || !rider.IsHidden.Value) { seats = seats.With(seat, VehicleSeats.Free); if (seat == 0) _input = default; }
            }
            if (!seats.Equals(Seats.Value)) Seats.Value = seats;
        }

        /// <summary>Server: puts the car down at a point (the open world's edge brought it back in), riders and heading kept, stopped.</summary>
        public void PutBackServer(Vector3 at)
        {
            if (!IsServer || _body == null) return;
            _body.linearVelocity = Vector3.zero; _body.angularVelocity = Vector3.zero;
            var rotation = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);
            Vector3 position = at + Vector3.up * .3f;
            _body.position = position; _body.rotation = rotation;
            transform.SetPositionAndRotation(position, rotation);
        }

        public void GoHome()
        {
            if (!IsServer || _body == null) return;
            EjectAllServer();
            _body.linearVelocity = Vector3.zero; _body.angularVelocity = Vector3.zero;
            _body.position = _home; _body.rotation = Quaternion.Euler(0f, _homeYaw, 0f);
            transform.SetPositionAndRotation(_home, Quaternion.Euler(0f, _homeYaw, 0f));
        }

        // ---------------------------------------------------------------- every peer: engine, lights and the speed readout
        private void Update()
        {
            if (!IsSpawned) return;
            float dt = Mathf.Max(Time.deltaTime, .0001f);
            float speed;
            if (IsServer && _body) speed = _speed;
            else
            {
                Vector3 delta = transform.position - _lastPosition; delta.y = 0f;
                speed = _haveLast && delta.sqrMagnitude < 25f ? Vector3.Dot(delta, transform.forward) / dt : 0f;
            }
            _lastPosition = transform.position; _haveLast = true;
            _speedShown = Mathf.Lerp(_speedShown, speed, 1f - Mathf.Exp(-12f * dt));
            bool driven = HasDriver;
            UpdateEngine(driven);
            if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
            {
                if (_radio == null) _radio = CarRadio.Attach(this);
                _radio.Tick(Time.unscaledDeltaTime);
            }
            if (_lights != null)
                foreach (var l in _lights)
                {
                    if (!l) continue;
                    l.enabled = driven;
                    if (_world && driven) { l.range = VehicleRules.LightRange(_speedShown, true); l.intensity = VehicleRules.LightIntensity(_speedShown, true); }
                }
        }

        private void UpdateEngine(bool on)
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null || !Application.isPlaying) return;
            if (_engine == null)
            {
                _engine = gameObject.AddComponent<AudioSource>();
                _engine.clip = GunSfx.EngineClip(); _engine.loop = true; _engine.spatialBlend = 1f; _engine.rolloffMode = AudioRolloffMode.Logarithmic;
                _engine.minDistance = 4f; _engine.maxDistance = 45f; _engine.playOnAwake = false; _engine.dopplerLevel = 0f;
            }
            float rpm = VehicleRules.Revs(_speedShown, _world);
            float wanted = on ? .28f + rpm * .3f : 0f;
            _engine.volume = Mathf.MoveTowards(_engine.volume, wanted, Time.deltaTime * 2f);
            _engine.pitch = Mathf.Lerp(.8f, 2.2f, rpm);
            if (_engine.volume > .001f && !_engine.isPlaying) _engine.Play();
            else if (_engine.volume <= .001f && !on && _engine.isPlaying) _engine.Pause();
        }
    }
    /// <summary>A door trigger on a hangout car: the thing the interact prompt finds, handing the use to the car.</summary>
    public sealed class VehicleDoor : MonoBehaviour, IInteractable, IInteractionAvailability
    {
        public HangoutVehicle vehicle;
        public bool CanInteract(NetworkPlayerCharacter player) => vehicle != null && vehicle.CanInteract(player);
        public bool HasAvailableAction(NetworkPlayerCharacter player) => vehicle != null && vehicle.HasAvailableAction(player);
        public string GetPromptText(NetworkPlayerCharacter player) => vehicle != null ? vehicle.GetPromptText(player) : string.Empty;
        public void InteractServer(NetworkPlayerCharacter player) { if (vehicle != null) vehicle.TryEnterServer(player); }
    }
}

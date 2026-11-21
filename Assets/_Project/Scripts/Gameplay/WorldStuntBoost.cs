using System.Collections.Generic;
using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// Server-side turbo boost / launch pad trigger placed flush on stunt ramp entries and kicker lips.
    /// Leaves the main roads clear while giving any HangoutVehicle plenty of air speed when taking side jumps.
    /// </summary>
    public sealed class WorldStuntBoost : MonoBehaviour
    {
        public float boostSpeed = 54f;
        public float upKick;
        public float maxForwardSpeed;
        public Vector3 pushDirection = Vector3.forward;

        private static readonly Dictionary<HangoutVehicle, float> Cooldowns = new Dictionary<HangoutVehicle, float>(16);

        private void OnTriggerEnter(Collider other) => TryBoost(other);
        private void OnTriggerStay(Collider other) => TryBoost(other);

        private void TryBoost(Collider other)
        {
            var car = other.GetComponentInParent<HangoutVehicle>();
            if (car == null || !car.IsServer || !car.IsSpawned || !car.HasDriver) return;
            float now = Time.time;
            if (Cooldowns.TryGetValue(car, out float until) && now < until) return;
            if (Cooldowns.Count > 32) Cooldowns.Clear();
            Cooldowns[car] = now + .55f;
            car.ApplyStuntBoostServer(boostSpeed, upKick, pushDirection, maxForwardSpeed);
        }
    }
}

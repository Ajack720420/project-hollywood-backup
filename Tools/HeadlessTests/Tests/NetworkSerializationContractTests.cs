using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using ProjectHollywood.Gameplay;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace ProjectHollywood.Headless.Tests
{
    /// <summary>
    /// Contract for every replicated struct in the headless build (PlayerSessionData, CharacterActionState,
    /// MovementCommand, ...), discovered by reflection so new structs are covered without editing this file.
    ///
    /// 1. NetworkSerialize must write and read every field, in the same order. A forgotten field silently keeps its
    ///    default on every other peer.
    /// 2. IEquatable.Equals must compare every field. NetworkVariable and NetworkList only send a value when Equals
    ///    says it changed, so a field Equals ignores never replicates on its own.
    /// </summary>
    public sealed class NetworkSerializationContractTests
    {
        private static IEnumerable<Type> ReplicatedStructs() =>
            typeof(Networking.PlayerSessionData).Assembly.GetTypes()
                .Where(t => t.IsValueType && !t.IsEnum && typeof(INetworkSerializable).IsAssignableFrom(t)
                            && t.Namespace != null && t.Namespace.StartsWith("ProjectHollywood"))
                .OrderBy(t => t.FullName);

        private static FieldInfo[] Fields(Type type) =>
            type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

        [Test]
        public void DiscoveryFindsTheKnownReplicatedStructs()
        {
            var names = ReplicatedStructs().Select(t => t.Name).ToList();
            CollectionAssert.IsSubsetOf(new[]
            {
                "PlayerSessionData", "CharacterActionState", "InteractionState",
                "MovementCommand", "MovementSnapshot", "MatchResultSummary"
            }, names);
        }

        [TestCaseSource(nameof(ReplicatedStructs))]
        public void RoundTripPreservesEveryField(Type type)
        {
            object original = Populate(type, variant: 1);
            object copy = HeadlessNetworkSerializer.RoundTrip(type, original);
            foreach (var field in Fields(type))
                Assert.AreEqual(field.GetValue(original), field.GetValue(copy),
                    $"{type.Name}.{field.Name} did not survive NetworkSerialize; peers would see its default.");
        }

        [TestCaseSource(nameof(ReplicatedStructs))]
        public void EqualsNoticesAChangeToAnySingleField(Type type)
        {
            var equatable = typeof(IEquatable<>).MakeGenericType(type);
            if (!equatable.IsAssignableFrom(type)) Assert.Ignore($"{type.Name} is not IEquatable; NGO compares it by memory.");
            MethodInfo equals = equatable.GetMethod("Equals");

            object baseline = Populate(type, variant: 1);
            Assert.IsTrue((bool)equals.Invoke(baseline, new[] { Populate(type, variant: 1) }), $"{type.Name} must equal an identical copy.");
            foreach (var field in Fields(type))
            {
                object changed = Populate(type, variant: 1);
                field.SetValue(changed, Sample(field.FieldType, variant: 2, field.Name));
                Assert.IsFalse((bool)equals.Invoke(baseline, new[] { changed }),
                    $"{type.Name}.Equals ignores '{field.Name}', so changing only that field would never replicate.");
            }
        }

        // ------------------------------------------------------------------ sample data

        private static object Populate(Type type, int variant)
        {
            object boxed = Activator.CreateInstance(type);
            foreach (var field in Fields(type)) field.SetValue(boxed, Sample(field.FieldType, variant, field.Name));
            return boxed;
        }

        // Distinct, non-default values per field name and variant, so swapped or skipped fields cannot pass by luck.
        private static object Sample(Type type, int variant, string fieldName)
        {
            int salt = Math.Abs(fieldName.GetHashCode() % 97) + 3;
            int n = variant * 1000 + salt;
            if (type == typeof(bool)) return variant % 2 == 1;
            // Not n % 250: n steps by 1000 per variant, a multiple of 250, so every variant gave the same byte.
            if (type == typeof(byte)) return (byte)((salt + variant * 50) % 250 + 1);
            if (type == typeof(sbyte)) return (sbyte)(n % 120 + 1);
            if (type == typeof(short)) return (short)n;
            if (type == typeof(ushort)) return (ushort)n;
            if (type == typeof(int)) return n;
            if (type == typeof(uint)) return (uint)n;
            if (type == typeof(long)) return (long)n * 100000;
            if (type == typeof(ulong)) return (ulong)n * 100000;
            if (type == typeof(float)) return n + .25f;
            if (type == typeof(double)) return n + .125;
            if (type == typeof(Vector2)) return new Vector2(n, -n);
            if (type == typeof(Vector3)) return new Vector3(n, -n, n * 2);
            if (type == typeof(JumpWindowState)) return new JumpWindowState { buffered = n + .25f, grounded = n + .5f };
            if (type == typeof(FixedString32Bytes)) return new FixedString32Bytes($"v{n}");
            if (type == typeof(FixedString64Bytes)) return new FixedString64Bytes($"value-{n}");
            if (type == typeof(FixedString128Bytes)) return new FixedString128Bytes($"value-{n}");
            if (type.IsEnum)
            {
                Array values = Enum.GetValues(type);
                // Variant 1 avoids the zero/default member so a dropped field is visible; variant 2 is any other member.
                var nonDefault = values.Cast<object>().Where(v => Convert.ToInt64(v) != 0).ToArray();
                if (nonDefault.Length == 0) return values.GetValue(0);
                object first = nonDefault[salt % nonDefault.Length];
                if (variant == 1) return first;
                return values.Cast<object>().First(v => !v.Equals(first));
            }
            throw new NotSupportedException($"Add a sample value for {type.Name} (field '{fieldName}') to NetworkSerializationContractTests.");
        }
    }
}

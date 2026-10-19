// Hand stubs for closed-source Unity packages (Collections, Burst, Test Framework).
using System;
namespace Unity.Collections
{
    public interface IUTF8Bytes { }
    public interface INativeList<T> where T : unmanaged { int Length { get; set; } int Capacity { get; set; } bool IsEmpty { get; } T this[int index] { get; set; } void Clear(); }
    public struct NativeList<T> : IDisposable where T : unmanaged { public NativeList(int capacity, Allocator allocator) { throw null; } public int Length => throw null; public T this[int i] { get => throw null; set => throw null; } public void Add(in T v) => throw null; public void Dispose() => throw null; }
    public struct FixedString32Bytes : INativeList<byte>, IUTF8Bytes, IEquatable<FixedString32Bytes> { public FixedString32Bytes(string s) { throw null; } public static implicit operator FixedString32Bytes(string s) => throw null; public int Length { get => throw null; set => throw null; } public int Capacity { get => throw null; set => throw null; } public bool IsEmpty => throw null; public byte this[int i] { get => throw null; set => throw null; } public void Clear() => throw null; public bool Equals(FixedString32Bytes o) => throw null; public static bool operator ==(FixedString32Bytes a, FixedString32Bytes b) => throw null; public static bool operator !=(FixedString32Bytes a, FixedString32Bytes b) => throw null; public string Value => throw null; public override bool Equals(object o) => throw null; public override int GetHashCode() => throw null; public override string ToString() => throw null; }
    public struct FixedString64Bytes : INativeList<byte>, IUTF8Bytes, IEquatable<FixedString64Bytes> { public FixedString64Bytes(string s) { throw null; } public static implicit operator FixedString64Bytes(string s) => throw null; public int Length { get => throw null; set => throw null; } public int Capacity { get => throw null; set => throw null; } public bool IsEmpty => throw null; public byte this[int i] { get => throw null; set => throw null; } public void Clear() => throw null; public bool Equals(FixedString64Bytes o) => throw null; public static bool operator ==(FixedString64Bytes a, FixedString64Bytes b) => throw null; public static bool operator !=(FixedString64Bytes a, FixedString64Bytes b) => throw null; public string Value => throw null; public override bool Equals(object o) => throw null; public override int GetHashCode() => throw null; public override string ToString() => throw null; }
    public struct FixedString128Bytes : INativeList<byte>, IUTF8Bytes, IEquatable<FixedString128Bytes> { public FixedString128Bytes(string s) { throw null; } public static implicit operator FixedString128Bytes(string s) => throw null; public int Length { get => throw null; set => throw null; } public int Capacity { get => throw null; set => throw null; } public bool IsEmpty => throw null; public byte this[int i] { get => throw null; set => throw null; } public void Clear() => throw null; public bool Equals(FixedString128Bytes o) => throw null; public static bool operator ==(FixedString128Bytes a, FixedString128Bytes b) => throw null; public static bool operator !=(FixedString128Bytes a, FixedString128Bytes b) => throw null; public string Value => throw null; public override bool Equals(object o) => throw null; public override int GetHashCode() => throw null; public override string ToString() => throw null; }
    public struct FixedString512Bytes : INativeList<byte>, IUTF8Bytes, IEquatable<FixedString512Bytes> { public FixedString512Bytes(string s) { throw null; } public static implicit operator FixedString512Bytes(string s) => throw null; public int Length { get => throw null; set => throw null; } public int Capacity { get => throw null; set => throw null; } public bool IsEmpty => throw null; public byte this[int i] { get => throw null; set => throw null; } public void Clear() => throw null; public bool Equals(FixedString512Bytes o) => throw null; public static bool operator ==(FixedString512Bytes a, FixedString512Bytes b) => throw null; public static bool operator !=(FixedString512Bytes a, FixedString512Bytes b) => throw null; public string Value => throw null; public override bool Equals(object o) => throw null; public override int GetHashCode() => throw null; public override string ToString() => throw null; }
}
namespace Unity.Burst { public sealed class BurstCompileAttribute : Attribute { } public sealed class BurstDiscardAttribute : Attribute { } }
namespace UnityEngine.TestTools
{
    [AttributeUsage(AttributeTargets.Method)] public class UnityTestAttribute : NUnit.Framework.CombiningStrategyAttribute { public UnityTestAttribute() : base(null, null) { } }
    [AttributeUsage(AttributeTargets.Method)] public class UnitySetUpAttribute : NUnit.Framework.NUnitAttribute { }
    [AttributeUsage(AttributeTargets.Method)] public class UnityTearDownAttribute : NUnit.Framework.NUnitAttribute { }
    public static class LogAssert
    {
        public static bool ignoreFailingMessages { get; set; }
        public static void Expect(UnityEngine.LogType type, string message) => throw null;
        public static void Expect(UnityEngine.LogType type, System.Text.RegularExpressions.Regex message) => throw null;
        public static void Expect(string message) => throw null;
        public static void NoUnexpectedReceived() => throw null;
    }
}

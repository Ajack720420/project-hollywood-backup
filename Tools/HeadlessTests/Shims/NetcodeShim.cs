// Headless stand-ins for the Unity.Netcode / Unity.Collections types that Project Hollywood's network structs use.
//
// BufferSerializer records every SerializeValue call when writing and replays the same sequence when reading,
// so a struct whose NetworkSerialize forgets a field (or reads in a different order than it writes) fails a
// round-trip test here exactly as it would desync between peers in NGO.
using System;
using System.Collections.Generic;
using System.Text;

namespace Unity.Netcode
{
    public interface IReaderWriter
    {
        bool IsReader { get; }
        bool IsWriter { get; }
    }

    public interface INetworkSerializable
    {
        void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter;
    }

    public sealed class HeadlessWriter : IReaderWriter
    {
        public readonly List<object> Values = new List<object>();
        public bool IsReader => false;
        public bool IsWriter => true;
    }

    public sealed class HeadlessReader : IReaderWriter
    {
        private readonly List<object> _values;
        private int _next;
        public HeadlessReader(List<object> values) { _values = values; }
        public bool IsReader => true;
        public bool IsWriter => false;
        public bool Exhausted => _next == _values.Count;
        public object Next()
        {
            if (_next >= _values.Count) throw new InvalidOperationException("NetworkSerialize read more values than were written.");
            return _values[_next++];
        }
    }

    public struct BufferSerializer<TReaderWriter> where TReaderWriter : IReaderWriter
    {
        private readonly TReaderWriter _impl;
        public BufferSerializer(TReaderWriter impl) { _impl = impl; }
        public bool IsReader => _impl.IsReader;
        public bool IsWriter => _impl.IsWriter;
        public TReaderWriter GetFastBufferReader() => _impl;

        public void SerializeValue<TValue>(ref TValue value)
        {
            if (_impl is HeadlessWriter writer)
            {
                if (value is INetworkSerializable nested)
                {
                    var inner = new HeadlessWriter();
                    nested.NetworkSerialize(new BufferSerializer<HeadlessWriter>(inner));
                    writer.Values.Add(inner.Values);
                }
                else writer.Values.Add(value);
            }
            else if (_impl is HeadlessReader reader)
            {
                object stored = reader.Next();
                if (typeof(INetworkSerializable).IsAssignableFrom(typeof(TValue)) && stored is List<object> nestedValues)
                {
                    object boxed = Activator.CreateInstance(typeof(TValue));
                    var innerReader = new HeadlessReader(nestedValues);
                    ((INetworkSerializable)boxed).NetworkSerialize(new BufferSerializer<HeadlessReader>(innerReader));
                    if (!innerReader.Exhausted) throw new InvalidOperationException("Nested NetworkSerialize read fewer values than were written.");
                    value = (TValue)boxed;
                }
                else if (stored is TValue typed) value = typed;
                else throw new InvalidOperationException(
                    $"NetworkSerialize read a {typeof(TValue).Name} where a {stored?.GetType().Name ?? "null"} was written (fields out of order?).");
            }
        }
    }

    /// <summary>Test helper: write a struct, read it back into a fresh instance, as one peer to another.</summary>
    public static class HeadlessNetworkSerializer
    {
        public static T RoundTrip<T>(T value) where T : INetworkSerializable, new()
        {
            var writer = new HeadlessWriter();
            value.NetworkSerialize(new BufferSerializer<HeadlessWriter>(writer));
            var reader = new HeadlessReader(writer.Values);
            var copy = new T();
            copy.NetworkSerialize(new BufferSerializer<HeadlessReader>(reader));
            if (!reader.Exhausted) throw new InvalidOperationException("NetworkSerialize read fewer values than were written.");
            return copy;
        }

        public static object RoundTrip(Type type, object value)
        {
            var writer = new HeadlessWriter();
            ((INetworkSerializable)value).NetworkSerialize(new BufferSerializer<HeadlessWriter>(writer));
            var reader = new HeadlessReader(writer.Values);
            object copy = Activator.CreateInstance(type);
            ((INetworkSerializable)copy).NetworkSerialize(new BufferSerializer<HeadlessReader>(reader));
            if (!reader.Exhausted) throw new InvalidOperationException("NetworkSerialize read fewer values than were written.");
            return copy;
        }
    }
}

namespace Unity.Collections
{
    /// <summary>Base for the fixed-capacity UTF-8 strings. Over-long text throws, as the editor's collection checks do.</summary>
    public abstract class FixedStringCapacity
    {
        internal static string Check(string value, int capacity, string typeName)
        {
            value ??= "";
            if (Encoding.UTF8.GetByteCount(value) > capacity)
                throw new ArgumentException($"Value '{value}' is {Encoding.UTF8.GetByteCount(value)} UTF-8 bytes; {typeName} holds {capacity}.");
            return value;
        }
    }

    public struct FixedString32Bytes : IEquatable<FixedString32Bytes>
    {
        public const int UTF8MaxLengthInBytes = 29;
        private string _value;
        public FixedString32Bytes(string source) { _value = FixedStringCapacity.Check(source, UTF8MaxLengthInBytes, nameof(FixedString32Bytes)); }
        public static implicit operator FixedString32Bytes(string s) => new FixedString32Bytes(s);
        public bool IsEmpty => string.IsNullOrEmpty(_value);
        public int Length => Encoding.UTF8.GetByteCount(_value ?? "");
        public override string ToString() => _value ?? "";
        public bool Equals(FixedString32Bytes other) => ToString() == other.ToString();
        public override bool Equals(object obj) => obj is FixedString32Bytes other && Equals(other);
        public override int GetHashCode() => ToString().GetHashCode();
    }

    public struct FixedString64Bytes : IEquatable<FixedString64Bytes>
    {
        public const int UTF8MaxLengthInBytes = 61;
        private string _value;
        public FixedString64Bytes(string source) { _value = FixedStringCapacity.Check(source, UTF8MaxLengthInBytes, nameof(FixedString64Bytes)); }
        public static implicit operator FixedString64Bytes(string s) => new FixedString64Bytes(s);
        public bool IsEmpty => string.IsNullOrEmpty(_value);
        public int Length => Encoding.UTF8.GetByteCount(_value ?? "");
        public override string ToString() => _value ?? "";
        public bool Equals(FixedString64Bytes other) => ToString() == other.ToString();
        public override bool Equals(object obj) => obj is FixedString64Bytes other && Equals(other);
        public override int GetHashCode() => ToString().GetHashCode();
    }

    public struct FixedString128Bytes : IEquatable<FixedString128Bytes>
    {
        public const int UTF8MaxLengthInBytes = 125;
        private string _value;
        public FixedString128Bytes(string source) { _value = FixedStringCapacity.Check(source, UTF8MaxLengthInBytes, nameof(FixedString128Bytes)); }
        public static implicit operator FixedString128Bytes(string s) => new FixedString128Bytes(s);
        public bool IsEmpty => string.IsNullOrEmpty(_value);
        public int Length => Encoding.UTF8.GetByteCount(_value ?? "");
        public override string ToString() => _value ?? "";
        public bool Equals(FixedString128Bytes other) => ToString() == other.ToString();
        public override bool Equals(object obj) => obj is FixedString128Bytes other && Equals(other);
        public override int GetHashCode() => ToString().GetHashCode();
    }
}

using System;

namespace Flint.WorldBuilder
{
    /// <summary>
    /// Small, runtime-safe metadata surface for Flint's native editor inspector.
    /// It intentionally contains no UnityEditor or vendor references so projects can use the
    /// annotations from runtime assemblies while the editor renderer remains optional.
    /// </summary>
    public enum FlintInspectorButtonSize
    {
        Small,
        Medium,
        Large
    }

    public enum FlintInspectorMessageType
    {
        Info,
        Warning,
        Error
    }

    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct, AllowMultiple = true, Inherited = true)]
    public sealed class FlintInspectorInfoBoxAttribute : Attribute
    {
        public FlintInspectorInfoBoxAttribute(string message, FlintInspectorMessageType messageType = FlintInspectorMessageType.Info)
        {
            Message = message ?? string.Empty;
            MessageType = messageType;
        }

        public string Message { get; }
        public FlintInspectorMessageType MessageType { get; }
    }

    [AttributeUsage(AttributeTargets.Field | AttributeTargets.Property | AttributeTargets.Method, AllowMultiple = false, Inherited = true)]
    public sealed class FlintInspectorTitleAttribute : Attribute
    {
        public FlintInspectorTitleAttribute(string title, int order = 0)
        {
            Title = title ?? string.Empty;
            Order = order;
        }

        public string Title { get; }
        public int Order { get; }
    }

    [AttributeUsage(AttributeTargets.Field | AttributeTargets.Property | AttributeTargets.Method, AllowMultiple = false, Inherited = true)]
    public sealed class FlintInspectorGroupAttribute : Attribute
    {
        public FlintInspectorGroupAttribute(string group, int order = 0)
        {
            Group = group ?? string.Empty;
            Order = order;
        }

        public string Group { get; }
        public int Order { get; }
    }

    [AttributeUsage(AttributeTargets.Field | AttributeTargets.Property | AttributeTargets.Method, AllowMultiple = false, Inherited = true)]
    public sealed class FlintInspectorLabelAttribute : Attribute
    {
        public FlintInspectorLabelAttribute(string label)
        {
            Label = label ?? string.Empty;
        }

        public string Label { get; }
    }

    [AttributeUsage(AttributeTargets.Field | AttributeTargets.Property, AllowMultiple = false, Inherited = true)]
    public sealed class FlintInspectorReadOnlyAttribute : Attribute
    {
    }

    [AttributeUsage(AttributeTargets.Field | AttributeTargets.Property, AllowMultiple = false, Inherited = true)]
    public sealed class FlintInspectorInlineEditorAttribute : Attribute
    {
        public FlintInspectorInlineEditorAttribute(bool expanded = true)
        {
            Expanded = expanded;
        }

        public bool Expanded { get; }
    }

    [AttributeUsage(AttributeTargets.Field | AttributeTargets.Property, AllowMultiple = false, Inherited = true)]
    public sealed class FlintInspectorFolderPathAttribute : Attribute
    {
        public FlintInspectorFolderPathAttribute(bool projectRelative = true)
        {
            ProjectRelative = projectRelative;
        }

        public bool ProjectRelative { get; }
    }

    [AttributeUsage(AttributeTargets.Field | AttributeTargets.Property, AllowMultiple = false, Inherited = true)]
    public sealed class FlintInspectorShowIfAttribute : Attribute
    {
        public FlintInspectorShowIfAttribute(string conditionMember, bool expectedValue = true)
        {
            ConditionMember = conditionMember ?? string.Empty;
            ExpectedValue = expectedValue;
        }

        public string ConditionMember { get; }
        public bool ExpectedValue { get; }
    }

    [AttributeUsage(AttributeTargets.Property, AllowMultiple = false, Inherited = true)]
    public sealed class FlintInspectorShowInInspectorAttribute : Attribute
    {
    }

    [AttributeUsage(AttributeTargets.Method, AllowMultiple = false, Inherited = true)]
    public sealed class FlintInspectorButtonAttribute : Attribute
    {
        public FlintInspectorButtonAttribute(string label = null,
            FlintInspectorButtonSize size = FlintInspectorButtonSize.Medium, int order = 0,
            bool confirm = false, string tooltip = null)
        {
            Label = label;
            Size = size;
            Order = order;
            Confirm = confirm;
            Tooltip = tooltip;
        }

        public string Label { get; }
        public FlintInspectorButtonSize Size { get; }
        public int Order { get; }
        public bool Confirm { get; }
        public string Tooltip { get; }
    }
}

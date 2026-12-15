#if NETSTANDARD2_0 || NETSTANDARD2_1 || NET48
using System;

namespace System.Runtime.Versioning;

/// <summary>
/// Compatibility definition for target frameworks that do not expose the
/// platform-compatibility attribute supplied by modern .NET runtimes.
/// </summary>
[AttributeUsage(AttributeTargets.Assembly | AttributeTargets.Class | AttributeTargets.Constructor |
                AttributeTargets.Delegate | AttributeTargets.Enum | AttributeTargets.Event |
                AttributeTargets.Field | AttributeTargets.Interface | AttributeTargets.Method |
                AttributeTargets.Module | AttributeTargets.Parameter | AttributeTargets.Property |
                AttributeTargets.ReturnValue | AttributeTargets.Struct, AllowMultiple = true,
                Inherited = false)]
public sealed class SupportedOSPlatformAttribute(string platform) : Attribute
{
    public string PlatformName { get; } = platform;
}
#endif

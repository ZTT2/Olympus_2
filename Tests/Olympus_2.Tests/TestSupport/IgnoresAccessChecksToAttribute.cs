using System;

namespace System.Runtime.CompilerServices;

/// <summary>Lets a dynamic assembly use another assembly's internal members (the drag-start tests emit an implementation of an Avalonia interface that user code cannot implement).</summary>
[AttributeUsage(AttributeTargets.Assembly, AllowMultiple = true)]
internal sealed class IgnoresAccessChecksToAttribute : Attribute
{
    public IgnoresAccessChecksToAttribute(string assemblyName) => AssemblyName = assemblyName;

    public string AssemblyName { get; }
}

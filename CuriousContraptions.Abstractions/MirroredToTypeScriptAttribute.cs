namespace CuriousContraptions.Abstractions;

/// <summary>ENGINE-CAPABILITY-INSTANCES D2: marks a closed C# set that TypeScript reads but that crosses no worker or thread
/// boundary in an encoded record (those are schema enums in schemas/workshop_wire.fbs). The build's tools/EnumMirror reads
/// the marked declaration from this project's source and writes its TypeScript before tsc runs, so TypeScript never declares
/// the set by hand. Every member value must be an integer literal, a shift of two, or implicit.</summary>
[AttributeUsage(AttributeTargets.Enum, AllowMultiple = false, Inherited = false)]
public sealed class MirroredToTypeScriptAttribute : Attribute;

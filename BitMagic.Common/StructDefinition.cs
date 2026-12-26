using System.Collections.Generic;
using System.Linq;

namespace BitMagic.Common;

/// <summary>
/// The layout of a `.struct`: its fields, packed byte by byte in the order they're declared.
/// </summary>
public class StructDefinition
{
    public string Name { get; }
    public List<StructField> Fields { get; } = new();
    public int Size => Fields.Count == 0 ? 0 : Fields.Max(f => f.Offset + f.Size);
    public SourceFilePosition? SourceFilePosition { get; set; }

    public StructDefinition(string name)
    {
        Name = name;
    }

    public StructField? GetField(string name) => Fields.FirstOrDefault(f => f.Name == name);
}

/// <summary>
/// One field of a struct. <see cref="Length"/> is the element count for an array (1 otherwise), or the
/// length of a fixed string, as for a variable.
/// </summary>
public class StructField
{
    public string Name { get; set; } = "";
    public int Offset { get; set; }
    public VariableDataType VariableDataType { get; set; }
    public int Length { get; set; } = 1;
    public bool Array { get; set; }

    /// <summary>
    /// The fields of one `.union` share a number, and an offset. Null outside a union.
    /// </summary>
    public int? Union { get; set; }

    /// <summary>
    /// For a field that is a struct, or a pointer to one, its layout.
    /// </summary>
    public StructDefinition? Struct { get; set; }

    /// <summary>
    /// Bytes for one element.
    /// </summary>
    public int ElementSize => VariableDataTypes.Size(VariableDataType, Struct);

    /// <summary>
    /// Bytes the field takes up, all elements.
    /// </summary>
    public int Size => VariableDataType == VariableDataType.FixedStrings ? Length : ElementSize * (Array ? Length : 1);
}

/// <summary>
/// A machine that defines structs over its hardware, eg VERA's registers.
/// </summary>
public interface IMachineStructs
{
    /// <summary>The struct types, and an instance of each at a fixed address.</summary>
    IEnumerable<(StructDefinition Definition, string Instance, int Address)> Structs { get; }
}

public static class VariableDataTypes
{
    /// <summary>
    /// The size of one value of the type in memory. A fixed string is 1 a character.
    /// </summary>
    public static int Size(VariableDataType type, StructDefinition? structDefinition = null) => type switch
    {
        VariableDataType.Byte => 1,
        VariableDataType.Sbyte => 1,
        VariableDataType.Char => 1,
        VariableDataType.Short => 2,
        VariableDataType.Ushort => 2,
        VariableDataType.Int => 4,
        VariableDataType.Uint => 4,
        VariableDataType.Long => 8,
        VariableDataType.Ulong => 8,
        VariableDataType.FixedStrings => 1,
        VariableDataType.String => 1,
        VariableDataType.ProcStart => 2,
        VariableDataType.Struct => structDefinition?.Size ?? 0,
        VariableDataType.Ptr => 2,
        VariableDataType.BytePtr => 2,
        VariableDataType.SbytePtr => 2,
        VariableDataType.CharPtr => 2,
        VariableDataType.ShortPtr => 2,
        VariableDataType.UshortPtr => 2,
        VariableDataType.IntPtr => 2,
        VariableDataType.UintPtr => 2,
        VariableDataType.LongPtr => 2,
        VariableDataType.UlongPtr => 2,
        VariableDataType.StringPtr => 2,
        VariableDataType.FixedStringsPtr => 2,
        VariableDataType.StructPtr => 2,
        _ => 0
    };
}

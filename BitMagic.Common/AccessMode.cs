using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace BitMagic.Common;

/// <summary>What a parameter of an instruction is.</summary>
public enum ParameterKind
{
    Value,      // the value itself
    Address,    // where the value is, or where to go
    Relative,   // where to go, stored as how far it is from here
    Offset,     // from the stack pointer
    Bank        // of a 24 bit address
}

/// <summary>
/// One parameter of an instruction. Bytes is its size, but if it depends on one of the CPU's settings (eg the size of the
/// accumulator) that's SizedBy, and it has a size for each of the setting's values.
/// </summary>
public sealed record AccessParameter(ParameterKind Kind, int Bytes)
{
    public CpuSetting? SizedBy { get; init; }
    public IReadOnlyList<int> Sizes { get; init; } = [Bytes];

    /// <summary>For Relative: how far after the start of the instruction it's from. If it isn't given, that's the end of it.</summary>
    public int? RelativeTo { get; init; }

    public static AccessParameter Sized(ParameterKind kind, CpuSetting by, params int[] sizes) => new(kind, sizes[0]) { SizedBy = by, Sizes = sizes };

    public int BytesFor(CpuSettings settings) => SizedBy == null ? Bytes : Sizes[settings[SizedBy] ?? 0];
}

/// <summary>
/// A way to give an instruction its parameter: how it's written, how it's stored and what it means. Everything that reads,
/// writes or shows one uses this, so a CPU with a mode of its own only has to describe it.
/// </summary>
public sealed class AccessMode
{
    // eg "({0}, x)" is an index inside the pointer's brackets, and "({0}), y" one outside
    private static readonly Regex _shape = new(@"^(?<open>[#(\[]?)\{0\}(?:, (?<in>\w+))?(?<close>[)\]]?)(?:, (?<out>\w+))?$", RegexOptions.Compiled);

    // the 6502's, and the ones the 65C02 added
    public static readonly AccessMode Implied = new("implied", "");
    public static readonly AccessMode Accumulator = new("accumulator", "");
    public static readonly AccessMode Immediate = new("immediate", "#{0}", new AccessParameter(ParameterKind.Value, 1));
    public static readonly AccessMode ZeroPage = new("zero page", "{0}", new AccessParameter(ParameterKind.Address, 1));
    public static readonly AccessMode ZeroPageX = new("zero page,X", "{0}, x", new AccessParameter(ParameterKind.Address, 1));
    public static readonly AccessMode ZeroPageY = new("zero page,Y", "{0}, y", new AccessParameter(ParameterKind.Address, 1));
    public static readonly AccessMode Absolute = new("absolute", "{0}", new AccessParameter(ParameterKind.Address, 2));
    public static readonly AccessMode AbsoluteX = new("absolute,X", "{0}, x", new AccessParameter(ParameterKind.Address, 2));
    public static readonly AccessMode AbsoluteY = new("absolute,Y", "{0}, y", new AccessParameter(ParameterKind.Address, 2));
    public static readonly AccessMode Indirect = new("indirect", "({0})", new AccessParameter(ParameterKind.Address, 2));
    public static readonly AccessMode IndirectX = new("(zero page,X)", "({0}, x)", new AccessParameter(ParameterKind.Address, 1));
    public static readonly AccessMode IndirectY = new("(zero page),Y", "({0}), y", new AccessParameter(ParameterKind.Address, 1));
    public static readonly AccessMode Relative = new("relative", "{0}", new AccessParameter(ParameterKind.Relative, 1));
    public static readonly AccessMode ZeroPageIndirect = new("(zero page)", "({0})", new AccessParameter(ParameterKind.Address, 1));
    public static readonly AccessMode IndAbsoluteX = new("(absolute,X)", "({0}, x)", new AccessParameter(ParameterKind.Address, 2));
    public static readonly AccessMode ZerpPageRel = new("zero page, relative", "{0}, {1}", new AccessParameter(ParameterKind.Address, 1), new AccessParameter(ParameterKind.Relative, 1));

    /// <summary>What it's called, for people.</summary>
    public string Name { get; }

    /// <summary>How it's written, with {0} and {1} for the parameters. Lower case, with a space after a comma.</summary>
    public string Format { get; }

    /// <summary>In the order they're written.</summary>
    public IReadOnlyList<AccessParameter> Parameters { get; }

    /// <summary>The last parameter is first in memory.</summary>
    public bool Reversed { get; init; }

    /// <summary>The bytes of the parameters, with the CPU's settings at their defaults.</summary>
    public int Bytes => Parameters.Sum(i => i.Bytes);

    public int BytesFor(CpuSettings settings) => Parameters.Sum(i => i.BytesFor(settings));

    /// <summary>What's before the parameter, for a mode with one: nothing, #, ( or [.</summary>
    public string Before { get; }

    /// <summary>What's after the parameter, without spaces, eg "),y".</summary>
    public string After { get; }

    /// <summary>The parameter is the value itself, rather than where it is.</summary>
    public bool IsImmediate => Before == "#";

    /// <summary>The parameter is where the address is, rather than the address.</summary>
    public bool IsPointer => Before is "(" or "[";

    /// <summary>The register that's added to the pointer or address before it's read, eg "x", or null.</summary>
    public string? Index { get; }

    /// <summary>The register that's added to the address that was read from the pointer, eg "y", or null.</summary>
    public string? PointerIndex { get; }

    /// <summary>The first parameter is an address the CPU uses, so it could be shown as a symbol.</summary>
    public bool HasAddress => Parameters.Count != 0 && Parameters[0].Kind is ParameterKind.Address or ParameterKind.Relative;

    public AccessMode(string name, string format, params AccessParameter[] parameters)
    {
        Name = name;
        Format = format;
        Parameters = parameters;
        Before = After = "";

        if (parameters.Length != 1)
            return;

        var shape = _shape.Match(format);
        if (!shape.Success)
            throw new ArgumentException($"'{format}' isn't a format for an address mode.");

        Before = shape.Groups["open"].Value;
        After = format[(format.IndexOf('}') + 1)..].Replace(" ", "");

        string? inside = shape.Groups["in"].Success ? shape.Groups["in"].Value : null;
        string? outside = shape.Groups["out"].Success ? shape.Groups["out"].Value : null;
        Index = IsPointer ? inside : inside ?? outside;
        PointerIndex = IsPointer ? outside : null;
    }

    /// <summary>
    /// The parameters as numbers, in the order they're written, from their bytes as one number. A Relative one is where it
    /// goes to. address is the instruction's.
    /// </summary>
    public IReadOnlyList<int> Values(int operand, int address, int opCodeLength = 1)
    {
        // on its own it can have a bank above it, which is kept
        if (Parameters.Count == 1 && Parameters[0].Kind != ParameterKind.Relative)
            return [operand];

        var toReturn = new int[Parameters.Count];
        var shift = 0;

        for (var i = 0; i < Parameters.Count; i++)
        {
            var index = Reversed ? Parameters.Count - 1 - i : i;
            var parameter = Parameters[index];
            var bits = parameter.Bytes * 8;
            var value = (operand >> shift) & ((1 << bits) - 1);
            shift += bits;

            toReturn[index] = parameter.Kind == ParameterKind.Relative ?
                ((value << (32 - bits)) >> (32 - bits)) + address + (parameter.RelativeTo ?? opCodeLength + Bytes) :
                value;

            if (parameter.Kind == ParameterKind.Relative && bits > 8)
                toReturn[index] &= 0xffff;
        }

        return toReturn;
    }

    /// <summary>A parameter as it's written, eg $1234.</summary>
    public string ValueText(int index, int value) => Hex(value, Parameters[index].Kind == ParameterKind.Relative ? 2 : Parameters[index].Bytes);

    /// <summary>A parameter as it's written, at the size it is when the CPU's settings are these.</summary>
    public string ValueText(int index, int value, CpuSettings settings) => Parameters[index].SizedBy == null ? ValueText(index, value) : Hex(value, Parameters[index].BytesFor(settings));

    private static string Hex(int value, int bytes) => bytes switch
    {
        1 => $"${value & 0xff:X2}",
        2 => $"${value:X4}",
        3 => $"${value:X6}",
        _ => $"${value:X8}"
    };

    /// <summary>The parameters as they're written, from their bytes as one number.</summary>
    public string Text(int operand, int address, int opCodeLength = 1) =>
        Text(Values(operand, address, opCodeLength).Select((value, i) => ValueText(i, value)).ToArray());

    /// <summary>
    /// The parameters as they're written, when the CPU's settings are these. The operand can be more bytes than it needs.
    /// </summary>
    public string Text(int operand, int address, int opCodeLength, CpuSettings settings)
    {
        if (Parameters.Count != 1 || Parameters[0].Kind == ParameterKind.Relative)
            return Text(operand, address, opCodeLength);

        var bytes = Parameters[0].BytesFor(settings);
        return Text(Hex(bytes < 4 ? operand & ((1 << (bytes * 8)) - 1) : operand, bytes));
    }

    /// <summary>The parameters as they're written, with text for each, such as a symbol.</summary>
    public string Text(params string[] values) => string.Format(Format, values.Cast<object>().ToArray());

    public override string ToString() => Name;
}

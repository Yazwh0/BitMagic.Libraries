using System;
using System.Collections.Generic;

namespace BitMagic.Common;

/// <summary>
/// What a CPU runs: its instructions and how their parameters are written. The template engine, compiler, disassembler and
/// debugger all work from this, so a new CPU only has to be described once.
/// </summary>
public interface ICpu
{
    string Name { get; }

    /// <summary>
    /// Everything it runs. Where the same opcode can be written in more than one way, the first is how it's shown.
    /// </summary>
    IReadOnlyList<CpuInstruction> Instructions { get; }

    /// <summary>
    /// The instructions the compiler knows, by what they're called.
    /// </summary>
    IReadOnlyDictionary<string, ICpuOpCode> OpCodes { get; }

    /// <summary>
    /// The instruction that starts with these bytes, or null if there isn't one. There can be more bytes than it needs.
    /// </summary>
    CpuInstruction? GetInstruction(ReadOnlySpan<byte> data);

    /// <summary>
    /// What the program can change that the compiler has to follow, if there's anything.
    /// </summary>
    IReadOnlyList<CpuSetting> Settings => [];

    /// <summary>
    /// Changes the settings to what they are after this instruction. False if that depends on the operand, and it's null as
    /// it isn't known.
    /// </summary>
    bool FollowSettings(ICpuOpCode opCode, int? operand, CpuSettingsState state) => true;
}

/// <summary>
/// One instruction. OpCode is all of its bytes before the parameter, and Code is the mnemonic. It isn't Documented if the CPU
/// runs it but it's not meant to be used, so the compiler doesn't know it.
/// </summary>
public sealed record CpuInstruction(IReadOnlyList<byte> OpCode, string Code, AccessMode Mode, InstructionFlow Flow = InstructionFlow.Next, bool Documented = true)
{
    /// <summary>With the CPU's settings at their defaults.</summary>
    public int Length => OpCode.Count + Mode.Bytes;

    /// <summary>The CPU's settings that change what it does.</summary>
    public IReadOnlyList<CpuSetting> UsesSettings { get; init; } = [];

    /// <summary>For a Call, how many bytes of return address it pushes.</summary>
    public int ReturnSize { get; init; } = 2;
}

/// <summary>
/// What an instruction does to the flow of the program.
/// </summary>
public enum InstructionFlow
{
    Next,               // carries on
    Branch,             // might go somewhere else
    Jump,               // goes somewhere else
    Call,               // goes somewhere else, and is expected to come back
    Return,             // back from a Call
    SoftwareInterrupt,  // eg BRK
    InterruptReturn,
    Wait,               // for an interrupt
    Stop
}

public interface IExpressionEvaluator
{
    public void Reset();
    public (int Result, bool RequiresRecalc) Evaluate(string expression, SourceFilePosition source, IVariables variables, int address, bool final);
    public IVariables? Variables { get; }
}

/// <summary>
/// The instructions with the same mnemonic.
/// </summary>
public interface ICpuOpCode
{
    string Code { get; }

    /// <summary>One for each mode, in the order to try them where more than one could match: smallest first.</summary>
    IReadOnlyList<CpuInstruction> Instructions { get; }

    InstructionFlow Flow { get; }

    /// <summary>What it does, for the editor to show. Empty if nobody has said.</summary>
    string Description { get; }

    /// <summary>The flags it changes, eg "N Z". Empty if it doesn't.</summary>
    string Flags { get; }
}

public interface IFlags
{
    int NumFlags { get; }
    bool GetFlag(int index);
    void SetFlag(int index, bool value);
    string GetFlagName(int index);
    byte Register { get; set; }
}

public interface IRegisters
{
    int NumRegisters { get; }
    byte GetRegister(int index);
    void SetRegister(int index, byte value);
    string GetRegisterName(int index);
    IFlags Flags {get;}
}

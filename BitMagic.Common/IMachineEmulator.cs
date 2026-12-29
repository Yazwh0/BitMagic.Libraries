using System;
using System.Collections.Generic;

namespace BitMagic.Common
{
    public interface IMachine
    {
        string Name { get; }
        int Version { get; }
        IVariables Variables { get; }
        ICpu Cpu { get; }

        /// <summary>
        /// Whether a CPU with 24 bit addresses only has 64K here: the bank byte goes nowhere, so every bank is the same.
        /// </summary>
        bool IgnoresAddressBank => false;

        /// <summary>
        /// The CPU's settings that are needed to call this address, if it's one of the machine's own routines.
        /// </summary>
        RoutineSettings? GetRoutineSettings(ICpu cpu, int address) => null;
    }

    public enum VariableDataType
    {
        Constant,
        ProcStart,
        ProcEnd,
        SegmentStart,
        LabelPointer,
        Byte,
        Sbyte,
        Char,
        Short,
        Ushort,
        Int,
        Uint,
        Long,
        Ulong,
        String,
        FixedStrings,

        Ptr,

        BytePtr,
        SbytePtr,
        CharPtr,
        ShortPtr,
        UshortPtr,
        IntPtr,
        UintPtr,
        LongPtr,
        UlongPtr,
        StringPtr,
        FixedStringsPtr,

        // added at the end, so the values above keep their numbers
        Struct,
        StructPtr
    }

    public enum Visibility
    {
        Public,
        Private
    }

    public enum VariableType
    {
        CompileConstant,
        DebuggerExpression
    }

    public interface IAsmVariable
    {
        string Name { get; }
        int Value { get; }
        VariableDataType VariableDataType { get; }
        VariableType VariableType { get; }
        int Length { get; }
        bool Array { get; }
        bool RequiresReval { get; set; }
        Func<bool, (int Value, bool RequiresReval)> Evaluate { get; }
        void Move(int offset);
    }

    public interface IVariables
    {
        IReadOnlyDictionary<string, IAsmVariable> Values { get; }
        IList<IAsmVariable> AmbiguousVariables { get; }
        bool TryGetValue(string name, SourceFilePosition source, out IAsmVariable? result);
        bool TryGetValue(int value, SourceFilePosition source, out IAsmVariable? result);
    }
}

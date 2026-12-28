using System;
using System.Collections.Generic;
using System.Linq;

namespace BitMagic.Common;

/// <summary>
/// Something about a CPU that the program changes as it runs, and that the compiler has to know to make the right code. eg
/// the size of the 65816's accumulator. Name is how it's described, eg "A". It starts as the first of its values.
/// </summary>
public sealed record CpuSetting(string Name, params CpuSettingValue[] Values)
{
    /// <summary>The bit of the status register it is, which is set for the first value and clear for the second.</summary>
    public byte Flag { get; init; }
}

/// <summary>
/// One of a setting's values. Word is what it's called in the source, as a directive (.a16) and on a .proc. Text is how it's
/// described (16 bit), and Code is the instruction that sets it, to suggest.
/// </summary>
public sealed record CpuSettingValue(string Word, string Text, string Code);

/// <summary>
/// A value for each of a CPU's settings, as an index into its values. Null is one that isn't known, or for what a routine
/// needs, one that doesn't matter.
/// </summary>
public sealed class CpuSettings : IEquatable<CpuSettings>
{
    public static readonly CpuSettings None = new([], []);

    private readonly int?[] _values;

    public IReadOnlyList<CpuSetting> Settings { get; }

    private CpuSettings(IReadOnlyList<CpuSetting> settings, int?[] values)
    {
        Settings = settings;
        _values = values;
    }

    /// <summary>All as they start.</summary>
    public static CpuSettings Default(IReadOnlyList<CpuSetting> settings) => All(settings, 0);

    /// <summary>None of them known.</summary>
    public static CpuSettings Unknown(IReadOnlyList<CpuSetting> settings) => All(settings, null);

    /// <summary>What they are when these are the CPU's flags, as they're pushed.</summary>
    public static CpuSettings FromFlags(IReadOnlyList<CpuSetting> settings, byte flags) => settings.Count == 0 ? None :
        new(settings, settings.Select(i => (int?)((flags & i.Flag) != 0 ? 0 : 1)).ToArray());

    private static CpuSettings All(IReadOnlyList<CpuSetting> settings, int? value) =>
        settings.Count == 0 ? None : new(settings, Enumerable.Repeat(value, settings.Count).ToArray());

    public int? this[CpuSetting setting] => _values[IndexOf(setting)];

    public CpuSettings With(CpuSetting setting, int? value)
    {
        var values = _values.ToArray();
        values[IndexOf(setting)] = value;
        return new(Settings, values);
    }

    /// <summary>These, with any that aren't known from the other.</summary>
    public CpuSettings Or(CpuSettings other) => new(Settings, _values.Select((value, i) => value ?? other._values[i]).ToArray());

    /// <summary>The ones where both are known, and they aren't the same.</summary>
    public IEnumerable<(CpuSetting Setting, CpuSettingValue Value, CpuSettingValue Other)> Differences(CpuSettings other)
    {
        for (var i = 0; i < _values.Length; i++)
        {
            if (_values[i] is { } value && other._values[i] is { } otherValue && value != otherValue)
                yield return (Settings[i], Settings[i].Values[value], Settings[i].Values[otherValue]);
        }
    }

    /// <summary>The setting and value a word is for, or null.</summary>
    public static (CpuSetting Setting, int Value)? Find(IEnumerable<CpuSetting> settings, string word)
    {
        foreach (var setting in settings)
        {
            var value = Array.FindIndex(setting.Values, i => i.Word == word);
            if (value != -1)
                return (setting, value);
        }

        return null;
    }

    private int IndexOf(CpuSetting setting)
    {
        for (var i = 0; i < Settings.Count; i++)
            if (ReferenceEquals(Settings[i], setting))
                return i;

        throw new ArgumentException($"The CPU has no '{setting.Name}' setting.");
    }

    public bool Equals(CpuSettings? other) => other != null && _values.AsSpan().SequenceEqual(other._values);
    public override bool Equals(object? obj) => Equals(obj as CpuSettings);
    public override int GetHashCode() => _values.Aggregate(0, HashCode.Combine);
}

/// <summary>
/// The settings a routine is called with, and what they are when it returns.
/// </summary>
/// <param name="Entry">What it needs, null where any will do.</param>
/// <param name="Exit">What they are after it, null where it leaves the caller's. All null if there's no telling.</param>
public sealed record RoutineSettings(CpuSettings Entry, CpuSettings? Exit);

/// <summary>
/// The CPU's settings and an instruction, as they're kept with its address in the emulator (the top byte of Breakpoints) and in
/// the compiler's debug data: what it needs them to be, and what they were when it last ran. There's a bit for each setting,
/// which is set for its first value, with the last setting as bit 0. There's room for two.
/// </summary>
public static class CodeSettings
{
    public const int Shift = 24;

    private const uint Needs = 0b0000_0011;
    private const int ValuesShift = 2;
    private const uint Kernal = 0b0001_0000;
    private const uint Ran = 0b0010_0000;
    private const int RanShift = 6;

    /// <summary>All of what an address needs, so not what it ran with.</summary>
    public const uint NeedsMask = (Needs | Needs << ValuesShift | Kernal) << Shift;

    /// <summary>
    /// For an instruction that needs these settings, where they're known. If it's the kernal's it needs whatever else that does
    /// too: on a 65816 the direct page has to be at $0000, and the stack in page 1.
    /// </summary>
    public static uint ForNeeds(CpuSettings settings, bool kernal = false)
    {
        uint needs = 0, values = 0;
        var count = settings.Settings.Count;

        for (var i = 0; i < count; i++)
        {
            if (settings[settings.Settings[i]] is not { } value)
                continue;

            var bit = 1u << (count - 1 - i);
            needs |= bit;
            if (value == 0)
                values |= bit;
        }

        return (needs | values << ValuesShift | (kernal ? Kernal : 0)) << Shift;
    }

    public static bool HasNeeds(uint flags) => (flags >> Shift & (Needs | Kernal)) != 0;
    public static bool NeedsKernal(uint flags) => (flags >> Shift & Kernal) != 0;

    /// <summary>What the instruction needs, where that's known.</summary>
    public static CpuSettings GetNeeds(IReadOnlyList<CpuSetting> settings, uint flags) =>
        Get(settings, flags >> Shift & Needs, flags >> (Shift + ValuesShift));

    /// <summary>What they were the last time it ran, or null if it hasn't.</summary>
    public static CpuSettings? GetRanWith(IReadOnlyList<CpuSetting> settings, uint flags) =>
        (flags >> Shift & Ran) == 0 ? null : Get(settings, Needs, flags >> (Shift + RanShift));

    private static CpuSettings Get(IReadOnlyList<CpuSetting> settings, uint known, uint values)
    {
        var toReturn = CpuSettings.Unknown(settings);

        for (var i = 0; i < settings.Count; i++)
        {
            var bit = 1u << (settings.Count - 1 - i);
            if ((known & bit) != 0)
                toReturn = toReturn.With(settings[i], (values & bit) != 0 ? 0 : 1);
        }

        return toReturn;
    }
}

/// <summary>
/// Follows a CPU's settings through the code, a line at a time from top to bottom.
/// </summary>
public sealed class CpuSettingsState
{
    private readonly Stack<(CpuSettings Compile, CpuSettings Known)> _saved = new();
    private (CpuSettings Compile, CpuSettings Known)? _lastRestored;

    /// <summary>What the code is compiled for. There's always a value: where one isn't known, it's the last that was.</summary>
    public CpuSettings Compile { get; private set; }

    /// <summary>What they are, where that's known.</summary>
    public CpuSettings Known { get; private set; }

    public CpuSettingsState(CpuSettings start)
    {
        Known = start;
        Compile = start.Or(CpuSettings.Default(start.Settings));
    }

    public void Set(CpuSetting setting, int value)
    {
        Compile = Compile.With(setting, value);
        Known = Known.With(setting, value);
    }

    /// <summary>It could be anything now.</summary>
    public void Forget(CpuSetting setting) => Known = Known.With(setting, null);

    public void Save() => _saved.Push((Compile, Known));

    /// <summary>
    /// Back to what was last saved. A routine with more than one way out restores more often than it saves, so once
    /// they've all been used it's the last of them again.
    /// </summary>
    public void Restore()
    {
        if (_saved.TryPop(out var saved))
            _lastRestored = saved;

        if (_lastRestored is { } restored)
            (Compile, Known) = restored;
        else
            Known = CpuSettings.Unknown(Known.Settings);
    }
}

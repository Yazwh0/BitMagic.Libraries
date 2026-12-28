using System;
using System.Collections.Generic;
using System.Linq;

namespace BitMagic.Common;

/// <summary>
/// Something about a CPU that the program changes as it runs, and that the compiler has to know to make the right code. eg
/// the size of the 65816's accumulator. Name is how it's described, eg "A". It starts as the first of its values.
/// </summary>
public sealed record CpuSetting(string Name, params CpuSettingValue[] Values);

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

using System.Collections.Generic;
using DLSS_Swapper.Helpers;

namespace DLSS_Swapper.Core.Models;

public class DlssPresetItem
{
    // Preset values used by the NVIDIA driver for "always use the latest/recommended preset".
    private const string AlwaysUseLatestValue = "16777215";      // 0x00FFFFFF
    private const string AlwaysUseLatestFgValue = "16777214";    // 0x00FFFFFE

    // Preset letter for lettered presets, or null for the Default / NVIDIA recommended options.
    private readonly string? _letter;

    /// <summary>
    /// Display name, resolved from the current language each time it is read so it follows language changes.
    /// </summary>
    public string Name => Value switch
    {
        "0" => ResourceHelper.GetString("DLSS_Preset_Default", "Default"),
        AlwaysUseLatestValue or AlwaysUseLatestFgValue => ResourceHelper.GetString("DLSS_Preset_AlwaysUseLatest", "NVIDIA recommended"),
        _ when _letter is not null => ResourceHelper.GetFormattedResourceTemplate("DLSS_Preset_Letter", _letter),
        _ => Value
    };

    public string Value { get; } = string.Empty; // e.g. "0", "1", "10", "16777215"
    public string EnvironmentValue { get; } = string.Empty;

    private DlssPresetItem(string value, string? letter = null)
    {
        Value = value;
        EnvironmentValue = value;
        _letter = letter;
    }

    public override string ToString() => Name;

    private static DlssPresetItem Default() => new("0");
    private static DlssPresetItem Letter(string letter, string value) => new(value, letter);

    public static List<DlssPresetItem> GetSrPresetOptions()
    {
        return new List<DlssPresetItem>
        {
            Default(),
            Letter("A", "1"),
            Letter("B", "2"),
            Letter("C", "3"),
            Letter("D", "4"),
            Letter("E", "5"),
            Letter("F", "6"),
            Letter("J", "10"),
            Letter("K", "11"),
            Letter("L", "12"),
            Letter("M", "13"),
            new(AlwaysUseLatestValue)
        };
    }

    public static List<DlssPresetItem> GetRrPresetOptions()
    {
        return new List<DlssPresetItem>
        {
            Default(),
            Letter("D", "4"),
            Letter("E", "5"),
            Letter("F", "6"),
            new(AlwaysUseLatestValue)
        };
    }

    public static List<DlssPresetItem> GetFgPresetOptions()
    {
        return new List<DlssPresetItem>
        {
            Default(),
            Letter("A", "1"),
            Letter("B", "2"),
            Letter("C", "3"),
            new(AlwaysUseLatestFgValue)
        };
    }
}

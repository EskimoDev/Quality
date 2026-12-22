using QualityLib;

namespace Quality;

/// <summary>
/// The iamgri mod does some of the same things as Quality in its own way. The menu says so, so nobody wonders why an option does nothing.
/// The notes name its Realism Pack instead of checking for it: a career started with the pack keeps it, whatever the setting says now.
/// </summary>
internal static class Iamgri
{
    internal const string Id = "com.gri.emskin";

    internal static bool IsHere => OtherMods.IsLoaded(Id);
}

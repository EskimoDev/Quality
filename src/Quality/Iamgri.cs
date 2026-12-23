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

    /// <summary>Said about an option that steps aside. The player's choice stays saved, so it is back when they remove that mod.</summary>
    internal static MenuPage OffNote(this MenuPage page, string what) =>
        page.Group(() => IsHere, note => note.Note(T($"Off while the iamgri mod is installed, because it has {what} of its own. Your choices here are kept for when it isn't.")));
}

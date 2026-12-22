namespace QualityLib;

/// <summary>What the library itself keeps with each career.</summary>
internal static class LibraryData
{
    public sealed class Kept
    {
        public WatchedMaps.Kept WatchedMaps = new();
        public TransferNews.Kept TransferNews = new();
    }

    private static readonly CareerData<Kept> Career = new(Plugin.Id);

    internal static Kept Now => Career.Value;
}

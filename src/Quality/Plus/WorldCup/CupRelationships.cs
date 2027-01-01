using System.Runtime.CompilerServices;

namespace Quality;

internal static class CupRelationships
{
    [MethodImpl(MethodImplOptions.NoInlining)] // The tests stand in for an answer.
    internal static bool AreRivals(string one, string other) => PersonCharacter.AreRivals(one, other);
    internal static string? PartnerOf(string id) => PersonSettings.Rivals.Value ? PersonCharacter.PartnerOf(id) : null;

    /// <summary>Whether a player who is fit wants to play in the Nations Masters or the May Cup. With Personality off everyone does.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)] // The tests stand in for an answer.
    internal static bool WantsToPlay(string id, int year) => PersonCharacter.WantsMasters(id, year);
}

using BepInEx.Configuration;
using QualityLib;

namespace Quality;

/// <summary>The world's best players turn down a much weaker club. Your scout says so before a bid, and the player when you offer a contract.</summary>
internal static class PlusStars
{
    internal static readonly string Name = Mark("Stars choose their club");
    internal static readonly string Help = Mark("One of the world's 250 best players only joins if your club isn't much weaker than theirs. No wage changes that. Your scout tells you before you bid.");
    private static ConfigEntry<bool> _switch = null!;

    internal static ConfigEntry<bool> Switch => _switch;

    // Without the refusal the scout's words would be wrong.
    private static bool IsOn => _switch.Value && PlusContracts.IsActive && Negotiations.CanRefuse && !Cheats.AreOffersAccepted;

    internal static void Load(ConfigFile file) =>
        _switch = file.Bind("Quality Plus", "StarsChoose", false, "Lets the world's best players turn down a much weaker club.");

    internal static void Attach() => Negotiations.ScoutAdds += (player, type) => Words(player, type);

    /// <summary>Nobody asks for a loan, at a renewal, or when someone moves up from your academy.</summary>
    internal static bool IsAsked(DataPlayer player, TypeContract type) => IsOn && type != TypeContract.LOAN && !DataTeam.IsOwnedByUser(player.TeamId ?? "");

    /// <summary>The game has a rule of its own for free agents. This is asked from inside it, so asking it here would never end.</summary>
    internal static bool Refuses(ContractOffer offer) => DataUsers.Get(offer.UserId)?.TryCast<DataPlayer>() is { } player && IsAsked(player, offer.TypeContract)
        && !PlayerPersonalWillingnessCalculator.IsFreeAgent(player) && !PlusCharacter.Joins(player, PlusCharacter.ForJoining(player, offer)).Yes;

    /// <summary>What your scout thinks about it, or null if there is nothing to worry about.</summary>
    internal static string? Words(DataPlayer player, TypeContract type, PlusContracts.Terms? terms = null)
    {
        if (!IsAsked(player, type)) return null;
        if (terms == null && PlusCharacter.ToJoin(player, false) is { Clause: true, Mate: { } mate, Either: false })
            return T($"Would consider us with a clause and {mate.Nick} in the five.");
        var (joins, isClear) = PlayerPersonalWillingnessCalculator.IsFreeAgent(player)
            ? (!PlayerPersonalWillingnessCalculator.FreeAgentRefusesBuyer(player, GlobalValues.DataTeam), true) : PlusCharacter.Joins(player, terms);
        return !isClear ? T("I'm not sure they would come to a club of our rank.") : joins ? null : T("I don't think they would come to a club of our rank.");
    }
}

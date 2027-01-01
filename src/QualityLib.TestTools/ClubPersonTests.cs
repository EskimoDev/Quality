using System.Collections.Generic;

namespace QualityLib.TestTools;

internal static class ClubPersonTests
{
    internal static void Register() =>
        Tests.BuiltIn("clubs change bench wage", PlusTests.Mod, () => LoanContractDateTests.WithCleanCareer(AfterMove), fresh: true);

    private static IEnumerable<Wait> AfterMove()
    {
        JobsTests.Enable();
        PersonTests.Enable();
        PlusOfferTests.On(PlusPlaceTests.Stars, PlusPlaceTests.Places);
        ClubMoveTests.Move(ClubMoveTests.Free());
        return PersonOfferTests.BenchWage();
    }
}

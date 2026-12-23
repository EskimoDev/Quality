using System.Linq;
using BepInEx.Configuration;
using QualityLib;

namespace Quality;

/// <summary>Limits the scout's regular report to the regions, ages and roles the player picks. Nothing picked means everything.</summary>
internal sealed class ScoutWishes
{
    // At either end the slider sets no limit.
    private const int Youngest = 15, Oldest = 40;

    // The same regions as the filter on the Scouting page, with the short names it shows.
    private static readonly (NationalityBarrier.ERegion Region, string Name)[] AllRegions =
    {
        (NationalityBarrier.ERegion.EU, T("Europe (EU)")), (NationalityBarrier.ERegion.CIS, T("CIS")), (NationalityBarrier.ERegion.UA, T("Ukraine (UA)")),
        (NationalityBarrier.ERegion.NA, T("North America (NA)")), (NationalityBarrier.ERegion.BR, T("Brazil (BR)")), (NationalityBarrier.ERegion.SA, T("South America (SA)")),
        (NationalityBarrier.ERegion.CN, T("China (CN)")), (NationalityBarrier.ERegion.ASIA, T("Asia (ASIA)")), (NationalityBarrier.ERegion.OCE, T("Oceania (OCE)")),
        (NationalityBarrier.ERegion.MENA, T("Middle East and North Africa (MENA)")), (NationalityBarrier.ERegion.Other, T("Other")),
    };

    // The same roles as the filter on the Scouting page. A player can have several.
    private static readonly (PlayerRoles Role, string Name)[] AllRoles =
    {
        (PlayerRoles.AWPer, T("AWPer")), (PlayerRoles.Rifler, T("Rifler")), (PlayerRoles.Leader, T("In-game leader")),
        (PlayerRoles.Support, T("Support")), (PlayerRoles.Lurker, T("Lurker")), (PlayerRoles.Sniper, T("Sniper")),
    };

    private readonly ConfigEntry<bool> _on;
    private readonly ConfigEntry<int> _ageFrom, _ageTo;
    private readonly (NationalityBarrier.ERegion Region, string Name, ConfigEntry<bool> Wanted)[] _regions;
    private readonly (PlayerRoles Role, string Name, ConfigEntry<bool> Wanted)[] _roles;
    private bool _started;

    internal ScoutWishes(ConfigFile file)
    {
        const string s = "Skip day";
        _on = file.Bind(s, "ScoutWishes", false, "Limits the scout's regular report to the regions, ages and roles below.");
        _regions = AllRegions.Select(r => (r.Region, r.Name, file.Bind(s, $"ScoutRegion{r.Region}", false, $"Players from this region: {r.Name}. No region at all means every region."))).ToArray();
        _ageFrom = file.Bind(s, "ScoutAgeFrom", Youngest, $"The youngest age. {Youngest} means no limit.");
        _ageTo = file.Bind(s, "ScoutAgeTo", Oldest, $"The oldest age. {Oldest} means no limit.");
        _roles = AllRoles.Select(r => (r.Role, r.Name, file.Bind(s, $"ScoutRole{r.Role}", false, $"Players with this role: {r.Name}. No role at all means every role."))).ToArray();
        _on.SettingChanged += (_, _) => Start();
        Start();
    }

    internal void AddRows() => ModMenu.Page(Plugin.Id, "Quality").SubPage(T("Skip day"))
        .Header(T("Scout reports"))
        .Toggle(T("Tell the scout what you want"), _on, T("Limits the scout's report every 14 days to the players you pick here. If nobody fits, you get the usual list and the email says so. Tips in Talk stay as they are."))
        .Group(() => _on.Value, rows =>
        {
            rows.Note(T("Regions, as on the Scouting page. Leave them all off for every region."));
            foreach (var (_, name, wanted) in _regions) rows.Toggle($"   {name}", wanted);
            rows.Slider(T("   Age from"), _ageFrom, Youngest, Oldest, v => v <= Youngest ? T("Any") : $"{v}")
                .Slider(T("   Age to"), _ageTo, Youngest, Oldest, v => v >= Oldest ? T("Any") : $"{v}")
                .Note(T("Roles. One of them is enough. Leave them all off for every role."));
            foreach (var (_, name, wanted) in _roles) rows.Toggle($"   {name}", wanted);
        });

    /// <summary>Only once it is wanted, so the game runs untouched for everyone else.</summary>
    private void Start()
    {
        if (!_on.Value || _started) return;
        _started = true;
        ScoutReports.LeftOut += player => _on.Value && !Fits(player);
    }

    /// <summary>The library keeps the answer, so asking for each player is fine.</summary>
    private bool Fits(DataPlayer player) => PlayerSearch.Find(new()
    {
        AgeFrom = _ageFrom.Value > Youngest ? _ageFrom.Value : null,
        AgeTo = _ageTo.Value < Oldest ? _ageTo.Value : null,
        Roles = _roles.Where(r => r.Wanted.Value).Aggregate(PlayerRoles.Any, (all, r) => all | r.Role),
        Regions = _regions.Where(r => r.Wanted.Value).Select(r => r.Region).ToList(),
    }).Has(player);
}

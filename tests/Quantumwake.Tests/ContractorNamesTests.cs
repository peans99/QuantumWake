using Quantumwake.Core.GameData;
using Quantumwake.Core.State;
using Quantumwake.Data;

namespace Quantumwake.Tests;

/// <summary>
/// The issuer comes from the game's contract catalogue, not the first word of
/// the id: "Iasi" was 180 of this install's 392 contracts, from nine companies
/// (1.2.92).
/// </summary>
public class ContractorNamesTests
{
    static GameMissionInfo Mission(string id, string name, string? contractorKey, string? faction = null) =>
        new(id, name, "Gen", null, null, null, faction, null, null, contractorKey,
            [], [], null, null, [], null, null, null, null, false, null, null, false, false);

    static ContractRecord Contract(string raw, string? definitionId = null) =>
        new(DateTimeOffset.UnixEpoch, raw, raw, ContractNameParser.Parse(raw).Issuer, null, null, null, false) { DefinitionId = definitionId };

    static readonly GameReputationCatalogue Rep = new([], [new GameRepOrganisation("FactionReputation_Headhunters", "Headhunters", null)])
    {
        Details = new GameMissionCatalogue
        {
            Missions =
            [
                Mission("a1", "Iasi_Pyro_DefendShip", "contractor_Foxwell"),
                Mission("a2", "Iasi_Stanton_Courier", "contractor_Northrock"),
                Mission("b1", "HH_Pyro_RegionB_LRT_Criminals_KillShip", null, "FactionReputation_Headhunters"),
                Mission("c1", "Shared_Name", "contractor_Foxwell"),
                Mission("c2", "Shared_Name", "contractor_Northrock"),
            ],
            Texts = new(StringComparer.OrdinalIgnoreCase)
            {
                ["contractor_Foxwell"] = "Foxwell Enforcement",
                ["contractor_Northrock"] = "Northrock Service Group",
            },
        },
    };

    [Fact]
    public void The_definition_id_names_the_company_behind_an_Iasi_contract()
    {
        var names = ContractorNames.From(Rep);
        Assert.Equal("Iasi", Contract("Iasi_Pyro_DefendShip").Issuer);
        Assert.Equal("Foxwell Enforcement", names.IssuerOf(Contract("Iasi_Pyro_DefendShip", "a1")));
        Assert.Equal("Northrock Service Group", names.IssuerOf(Contract("whatever", "a2")));
    }

    [Fact]
    public void Without_an_id_the_debug_name_joins_and_the_faction_names_it_when_the_contractor_line_is_empty()
    {
        Assert.Equal("Headhunters", ContractorNames.From(Rep).IssuerOf(Contract("HH_Pyro_RegionB_LRT_Criminals_KillShip")));
    }

    [Fact]
    public void A_debug_name_two_contractors_share_keeps_the_ids_word()
    {
        var names = ContractorNames.From(Rep);
        Assert.Equal("Shared", names.IssuerOf(Contract("Shared_Name")));
        Assert.Equal("Northrock Service Group", names.IssuerOf(Contract("Shared_Name", "c2")));
    }

    [Fact]
    public void A_contract_the_catalogue_does_not_know_keeps_the_ids_word()
    {
        Assert.Equal("Gillys Pilot School", ContractorNames.From(Rep).IssuerOf(Contract("GillysPilotSchool_Mission06_2")));
        Assert.Equal("Red Wind", ContractorNames.From(GameReputationCatalogue.Empty).IssuerOf(Contract("RedWind_Stanton_Haul")));
    }

    [Fact]
    public void A_new_catalogue_is_noticed()
    {
        var names = ContractorNames.From(GameReputationCatalogue.Empty);
        Assert.True(names.IsFor(GameReputationCatalogue.Empty));
        Assert.False(names.IsFor(Rep));
    }
}

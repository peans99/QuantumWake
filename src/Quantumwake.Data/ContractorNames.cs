using Quantumwake.Core.GameData;
using Quantumwake.Core.State;

namespace Quantumwake.Data;

/// <summary>
/// The company the game names for each contract, by definition id and by
/// debug name.
/// </summary>
/// <remarks>
/// <para>
/// A contract's issuer used to be the first word of its id, which is often
/// wrong: <c>Iasi_...</c> is a family of sub-contracts that nine companies
/// hand out, <c>HH_</c> is Headhunters and <c>HaulCargo_</c> is mostly
/// Covalex Independent Contractors. On this install 180 of 392 contracts read
/// "Iasi", 19 read "HH" beside 81 "Head Hunters", and all 392 join the
/// catalogue (2026-11-30).
/// </para>
/// <para>
/// A debug name two contractors share is left to the id's word: picking one
/// of them would be a guess. A class rather than a tuple, because requests
/// read it while loading game data replaces it.
/// </para>
/// </remarks>
public sealed class ContractorNames
{
    private readonly GameReputationCatalogue _source;
    private readonly Dictionary<string, string> _byId;
    private readonly Dictionary<string, string> _byName;

    private ContractorNames(GameReputationCatalogue source, Dictionary<string, string> byId, Dictionary<string, string> byName) =>
        (_source, _byId, _byName) = (source, byId, byName);

    public bool IsFor(GameReputationCatalogue rep) => ReferenceEquals(rep, _source);

    public static ContractorNames From(GameReputationCatalogue rep)
    {
        var details = rep.Details ?? GameMissionCatalogue.Empty;
        var organisations = (rep.Organisations ?? []).GroupBy(o => o.Id, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First().Name, StringComparer.OrdinalIgnoreCase);
        var byId = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var byName = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);

        foreach (var info in details.Missions)
        {
            // The mobiGlas's contractor line first, as Reference → Missions shows it.
            var name = details.Text(info.ContractorKey)
                ?? (info.Faction is { } faction && organisations.TryGetValue(faction, out var org) ? org : null);
            if (name is not { Length: > 0 }) continue;

            byId.TryAdd(info.Id, name);
            byName[info.Name] = byName.TryGetValue(info.Name, out var seen) && !string.Equals(seen, name, StringComparison.Ordinal)
                ? null : name;
        }

        return new ContractorNames(rep, byId,
            byName.Where(p => p.Value is not null).ToDictionary(p => p.Key, p => p.Value!, StringComparer.OrdinalIgnoreCase));
    }

    public string IssuerOf(ContractRecord contract) =>
        contract.DefinitionId is { } id && _byId.TryGetValue(id, out var byDefinition) ? byDefinition
        : _byName.TryGetValue(contract.Raw, out var byDebugName) ? byDebugName
        : contract.Issuer;
}

namespace Quantumwake.Data;

/// <summary>
/// Which shelf a crafting recipe belongs on (1.4.72): "return them by
/// categories" (Nicolas, 2026-12-30, of the MCP's blueprints).
/// </summary>
/// <remarks>
/// The game files have categories of their own, but they are for the crafting
/// bench, not for reading: 942 of 1,720 recipes on 5.0 are one
/// <c>FPSArmours</c>, a cooler and a shield of one size share
/// <c>VehicleComponentS1</c>, and mining lasers sit among them. So the shelf
/// comes from what the output is - its item type and sub-type - and only a
/// personal weapon's kind is read from its name, because its sub-type says
/// how big it is and not whether it is a rifle.
/// </remarks>
/// <param name="Key">What a caller asks by.</param>
/// <param name="Part">The narrower kind on that shelf: Helmet, Cooler, Shotgun.</param>
/// <param name="Weight">Light, Medium or Heavy, for armour that has one.</param>
public sealed record BlueprintCategory(string Key, string Part, string? Weight = null)
{
    /// <summary>Every shelf in the order they are listed, with its heading.</summary>
    public static readonly IReadOnlyList<(string Key, string Title)> All =
    [
        ("armour", "Armour"),
        ("clothing", "Clothing"),
        ("personal-weapons", "Personal weapons"),
        ("weapon-attachments", "Weapon attachments"),
        ("magazines", "Magazines and refills"),
        ("ship-weapons", "Ship weapons"),
        ("ship-components", "Ship components"),
        ("mining", "Mining equipment"),
        ("salvage", "Salvage equipment"),
        ("tractor-beams", "Tractor beams"),
        ("refuelling", "Refuelling nozzles"),
        ("other", "Mission items and other"),
    ];

    private static readonly (string Word, string Part)[] Guns =
    [
        ("sniper", "Sniper rifle"), ("smg", "SMG"), ("lmg", "LMG"), ("hmg", "HMG"), ("shotgun", "Shotgun"),
        ("crossbow", "Crossbow"), ("launcher", "Launcher"), ("knife", "Knife"), ("pistol", "Pistol"), ("rifle", "Rifle"),
    ];

    public static BlueprintCategory Of(string? type, string? subType, string? name, string? outputClass)
    {
        // The size 3 beams are filed as salvage heads and the hand-held one as
        // a weapon; the class says what all of them are.
        if (outputClass?.Contains("tractor", StringComparison.OrdinalIgnoreCase) == true || type == "TractorBeam")
            return new("tractor-beams", type == "WeaponPersonal" ? "Hand-held" : "Ship");

        var weight = subType is "Light" or "Medium" or "Heavy" ? subType : subType == "LightArmor" ? "Light" : null;
        return type switch
        {
            "Char_Armor_Helmet" => new("armour", "Helmet", weight),
            "Char_Armor_Torso" => new("armour", "Core", weight),
            "Char_Armor_Arms" => new("armour", "Arms", weight),
            "Char_Armor_Legs" => new("armour", "Legs", weight),
            "Char_Armor_Backpack" => new("armour", "Backpack", weight),
            "Char_Armor_Undersuit" => new("armour", "Undersuit", weight),
            "WeaponPersonal" => new("personal-weapons", Gun(name)),
            "WeaponAttachment" when subType == "Magazine" => new("magazines", "Magazine or refill"),
            "WeaponAttachment" => new("weapon-attachments", subType switch
            {
                "IronSight" => "Sight",
                "Barrel" => "Barrel",
                "BottomAttachment" => "Underbarrel",
                _ => "Attachment",
            }),
            "WeaponGun" => new("ship-weapons", "Gun"),
            "PowerPlant" => new("ship-components", "Power plant"),
            "Cooler" => new("ship-components", "Cooler"),
            "Shield" => new("ship-components", "Shield"),
            "QuantumDrive" => new("ship-components", "Quantum drive"),
            "Radar" => new("ship-components", "Radar"),
            "WeaponMining" => new("mining", "Laser"),
            "MiningModifier" => new("mining", "Module"),
            "Gadget" => new("mining", "Gadget"),
            "Container" => new("mining", "Ore pod"),
            "SalvageHead" => new("salvage", "Head"),
            "SalvageModifier" => new("salvage", "Module"),
            "DockingCollar" => new("refuelling", "Nozzle"),
            _ when type?.StartsWith("Char_Clothing", StringComparison.Ordinal) == true => new("clothing", "Clothing"),
            _ => new("other", "Other"),
        };
    }

    private static string Gun(string? name) =>
        Guns.FirstOrDefault(g => name?.Contains(g.Word, StringComparison.OrdinalIgnoreCase) == true).Part ?? "Other";
}

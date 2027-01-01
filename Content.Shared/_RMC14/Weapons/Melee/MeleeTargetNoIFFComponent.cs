using Robust.Shared.GameStates;

namespace Content.Shared._RMC14.Weapons.Melee;

/// <summary>
/// In general, melee sprite clicks try to defer targets that share an IFF faction with you.
/// But if you need a weapon to NOT defer such targets, give it this component.
/// Useful for policing tools or other weapons intended to be used against your own faction.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class MeleeTargetNoIFFComponent : Component;

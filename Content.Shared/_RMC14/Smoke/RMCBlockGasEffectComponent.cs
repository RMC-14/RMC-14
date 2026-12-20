using Robust.Shared.GameStates;

namespace Content.Shared._RMC14.Smoke;

[RegisterComponent, NetworkedComponent]
[Access(typeof(RMCGasProtectionSystem))]
public sealed partial class RMCBlockGasEffectComponent : Component;

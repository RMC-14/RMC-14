using Robust.Shared.GameObjects;

namespace Content.Shared._RMC14.Tools;

[RegisterComponent, AutoGenerateComponentState]
public sealed partial class BreachingHammerComponent : Component
{
    [DataField, AutoNetworkedField]
    public TimeSpan DoAfterTime = TimeSpan.FromSeconds(3);
}

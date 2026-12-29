namespace Content.Client._RMC14.Popups;

/// <summary>
///     on somebody else while text scrolls over them
/// </summary>
[RegisterComponent, Access(typeof(RMCPopupSystem))]
public sealed partial class RMCPopupDeluxeComponent : Component
{
    public readonly RMCPopupDeluxeStream Stream = new();
}

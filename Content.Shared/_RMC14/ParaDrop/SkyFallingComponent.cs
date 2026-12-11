using System.Numerics;
using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Map;

namespace Content.Shared._RMC14.ParaDrop;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class SkyFallingComponent : Component
{
    /// <summary>
    ///     The remaining duration of the animation.
    /// </summary>
    [DataField, AutoNetworkedField]
    public float RemainingTime = 1.5f;

    /// <summary>
    ///     The original scale of the entity so it can be restored
    /// </summary>
    [DataField]
    public Vector2? OriginalScale;

    /// <summary>
    ///     Scale that the animation should bring entities to.
    /// </summary>
    [DataField]
    public Vector2 AnimationScale = new (0.01f, 0.01f);

    /// <summary>
    ///     The location the entity should be teleported to after the animation is done.
    /// </summary>
    [DataField]
    public EntityCoordinates? TargetCoordinates;

    /// <summary>
    ///     The sound to play at the target location when the eneity is teleported to the map.
    /// </summary>
    [DataField]
    public SoundSpecifier? DropSound;

    /// <summary>
    ///     The original sprite offset.
    /// </summary>
    [DataField]
    public Vector2 OriginalSpriteOffset;
}

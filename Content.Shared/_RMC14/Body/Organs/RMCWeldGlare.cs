using Content.Shared.Destructible.Thresholds;
using Content.Shared.FixedPoint;

namespace Content.Shared._RMC14.Body.Organs;

[DataDefinition]
public sealed partial class RMCWeldGlare
{
    /// <summary>
    ///     only happens with less eye protection than this
    /// </summary>
    [DataField(required: true)]
    public TimeSpan Under;

    [DataField(required: true)]
    public MinMax Damage;

    /// <summary>
    ///     eyes hurt more than this take the extra damage too
    /// </summary>
    [DataField]
    public FixedPoint2 ExtraOver;

    [DataField]
    public MinMax ExtraDamage;

    [DataField(required: true)]
    public LocId Popup;
}

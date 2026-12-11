using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared._RMC14.Camera;

[Serializable, NetSerializable]
public sealed partial class RMCCameraAerialDoAfterEvent : SimpleDoAfterEvent;

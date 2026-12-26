using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._RMC14.Medical.Surgery.Tools;

public abstract partial class RMCSurgeryToolCapabilityComponent : Component
{
    public abstract EntProtoId<RMCSurgeryToolQualityComponent> Quality { get; set; }

    public abstract List<RMCSurgeryStepToolOverride> StepOverrides { get; set; }
}

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
[Access(typeof(SharedCMSurgerySystem))]
public sealed partial class RMCSurgeryToolRetractorComponent : RMCSurgeryToolCapabilityComponent
{
    [DataField, AutoNetworkedField]
    public override EntProtoId<RMCSurgeryToolQualityComponent> Quality { get; set; } = "RMCSurgeryToolQualityIdeal";

    [DataField, AutoNetworkedField]
    public override List<RMCSurgeryStepToolOverride> StepOverrides { get; set; } = new();
}

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
[Access(typeof(SharedCMSurgerySystem))]
public sealed partial class RMCSurgeryToolHemostatComponent : RMCSurgeryToolCapabilityComponent
{
    [DataField, AutoNetworkedField]
    public override EntProtoId<RMCSurgeryToolQualityComponent> Quality { get; set; } = "RMCSurgeryToolQualityIdeal";

    [DataField, AutoNetworkedField]
    public override List<RMCSurgeryStepToolOverride> StepOverrides { get; set; } = new();
}

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
[Access(typeof(SharedCMSurgerySystem))]
public sealed partial class RMCSurgeryToolFixOVeinComponent : RMCSurgeryToolCapabilityComponent
{
    [DataField, AutoNetworkedField]
    public override EntProtoId<RMCSurgeryToolQualityComponent> Quality { get; set; } = "RMCSurgeryToolQualityIdeal";

    [DataField, AutoNetworkedField]
    public override List<RMCSurgeryStepToolOverride> StepOverrides { get; set; } = new();
}

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
[Access(typeof(SharedCMSurgerySystem))]
public sealed partial class RMCSurgeryToolCauteryComponent : RMCSurgeryToolCapabilityComponent
{
    [DataField, AutoNetworkedField]
    public override EntProtoId<RMCSurgeryToolQualityComponent> Quality { get; set; } = "RMCSurgeryToolQualityIdeal";

    [DataField, AutoNetworkedField]
    public override List<RMCSurgeryStepToolOverride> StepOverrides { get; set; } = new();

    [DataField, AutoNetworkedField]
    public bool RequiresHot;
}

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
[Access(typeof(SharedCMSurgerySystem))]
public sealed partial class RMCSurgeryToolDrillComponent : RMCSurgeryToolCapabilityComponent
{
    [DataField, AutoNetworkedField]
    public override EntProtoId<RMCSurgeryToolQualityComponent> Quality { get; set; } = "RMCSurgeryToolQualityIdeal";

    [DataField, AutoNetworkedField]
    public override List<RMCSurgeryStepToolOverride> StepOverrides { get; set; } = new();
}

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
[Access(typeof(SharedCMSurgerySystem))]
public sealed partial class RMCSurgeryToolScalpelComponent : RMCSurgeryToolCapabilityComponent
{
    [DataField, AutoNetworkedField]
    public override EntProtoId<RMCSurgeryToolQualityComponent> Quality { get; set; } = "RMCSurgeryToolQualityIdeal";

    [DataField, AutoNetworkedField]
    public override List<RMCSurgeryStepToolOverride> StepOverrides { get; set; } = new();
}

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
[Access(typeof(SharedCMSurgerySystem))]
public sealed partial class RMCSurgeryToolBoneSawComponent : RMCSurgeryToolCapabilityComponent
{
    [DataField, AutoNetworkedField]
    public override EntProtoId<RMCSurgeryToolQualityComponent> Quality { get; set; } = "RMCSurgeryToolQualityIdeal";

    [DataField, AutoNetworkedField]
    public override List<RMCSurgeryStepToolOverride> StepOverrides { get; set; } = new();
}

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
[Access(typeof(SharedCMSurgerySystem))]
public sealed partial class RMCSurgeryToolBoneGelComponent : RMCSurgeryToolCapabilityComponent
{
    [DataField, AutoNetworkedField]
    public override EntProtoId<RMCSurgeryToolQualityComponent> Quality { get; set; } = "RMCSurgeryToolQualityIdeal";

    [DataField, AutoNetworkedField]
    public override List<RMCSurgeryStepToolOverride> StepOverrides { get; set; } = new();
}

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
[Access(typeof(SharedCMSurgerySystem))]
public sealed partial class RMCSurgeryToolScalpelManagerComponent : RMCSurgeryToolCapabilityComponent
{
    [DataField, AutoNetworkedField]
    public override EntProtoId<RMCSurgeryToolQualityComponent> Quality { get; set; } = "RMCSurgeryToolQualityIdeal";

    [DataField, AutoNetworkedField]
    public override List<RMCSurgeryStepToolOverride> StepOverrides { get; set; } = new();
}

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
[Access(typeof(SharedCMSurgerySystem))]
public sealed partial class RMCSurgeryToolLaserScalpelComponent : RMCSurgeryToolCapabilityComponent
{
    [DataField, AutoNetworkedField]
    public override EntProtoId<RMCSurgeryToolQualityComponent> Quality { get; set; } = "RMCSurgeryToolQualityIdeal";

    [DataField, AutoNetworkedField]
    public override List<RMCSurgeryStepToolOverride> StepOverrides { get; set; } = new();

    [DataField, AutoNetworkedField]
    public float ClampBleedersChance;
}

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
[Access(typeof(SharedCMSurgerySystem))]
public sealed partial class RMCSurgeryToolPictSystemComponent : RMCSurgeryToolCapabilityComponent
{
    [DataField, AutoNetworkedField]
    public override EntProtoId<RMCSurgeryToolQualityComponent> Quality { get; set; } = "RMCSurgeryToolQualityIdeal";

    [DataField, AutoNetworkedField]
    public override List<RMCSurgeryStepToolOverride> StepOverrides { get; set; } = new();
}

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
[Access(typeof(SharedCMSurgerySystem))]
public sealed partial class RMCSurgeryToolGraftComponent : RMCSurgeryToolCapabilityComponent
{
    [DataField, AutoNetworkedField]
    public override EntProtoId<RMCSurgeryToolQualityComponent> Quality { get; set; } = "RMCSurgeryToolQualityIdeal";

    [DataField, AutoNetworkedField]
    public override List<RMCSurgeryStepToolOverride> StepOverrides { get; set; } = new();
}

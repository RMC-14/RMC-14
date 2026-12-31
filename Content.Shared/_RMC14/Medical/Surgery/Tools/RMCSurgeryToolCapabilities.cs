using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._RMC14.Medical.Surgery.Tools;

public abstract partial class RMCSurgeryToolCapabilityComponent : Component
{
    public abstract EntProtoId<RMCSurgeryToolQualityComponent> Quality { get; set; }

    public abstract List<RMCSurgeryStepToolOverride> StepOverrides { get; set; }

    public abstract EntProtoId<RMCSurgeryToolComponent> RecommendedToolPrototype { get; }
}

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
[Access(typeof(SharedCMSurgerySystem))]
public sealed partial class RMCSurgeryToolRetractorComponent : RMCSurgeryToolCapabilityComponent
{
    public override EntProtoId<RMCSurgeryToolComponent> RecommendedToolPrototype { get; } = "CMRetractor";

    [DataField, AutoNetworkedField]
    public override EntProtoId<RMCSurgeryToolQualityComponent> Quality { get; set; } = "RMCSurgeryToolQualityIdeal";

    [DataField, AutoNetworkedField]
    public override List<RMCSurgeryStepToolOverride> StepOverrides { get; set; } = new();
}

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
[Access(typeof(SharedCMSurgerySystem))]
public sealed partial class RMCSurgeryToolHemostatComponent : RMCSurgeryToolCapabilityComponent
{
    public override EntProtoId<RMCSurgeryToolComponent> RecommendedToolPrototype { get; } = "CMHemostat";

    [DataField, AutoNetworkedField]
    public override EntProtoId<RMCSurgeryToolQualityComponent> Quality { get; set; } = "RMCSurgeryToolQualityIdeal";

    [DataField, AutoNetworkedField]
    public override List<RMCSurgeryStepToolOverride> StepOverrides { get; set; } = new();
}

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
[Access(typeof(SharedCMSurgerySystem))]
public sealed partial class RMCSurgeryToolCauteryComponent : RMCSurgeryToolCapabilityComponent
{
    public override EntProtoId<RMCSurgeryToolComponent> RecommendedToolPrototype { get; } = "CMCautery";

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
    public override EntProtoId<RMCSurgeryToolComponent> RecommendedToolPrototype { get; } = "CMSurgicalDrill";

    [DataField, AutoNetworkedField]
    public override EntProtoId<RMCSurgeryToolQualityComponent> Quality { get; set; } = "RMCSurgeryToolQualityIdeal";

    [DataField, AutoNetworkedField]
    public override List<RMCSurgeryStepToolOverride> StepOverrides { get; set; } = new();
}

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
[Access(typeof(SharedCMSurgerySystem))]
public sealed partial class RMCSurgeryToolScalpelComponent : RMCSurgeryToolCapabilityComponent
{
    public override EntProtoId<RMCSurgeryToolComponent> RecommendedToolPrototype { get; } = "CMScalpel";

    [DataField, AutoNetworkedField]
    public override EntProtoId<RMCSurgeryToolQualityComponent> Quality { get; set; } = "RMCSurgeryToolQualityIdeal";

    [DataField, AutoNetworkedField]
    public override List<RMCSurgeryStepToolOverride> StepOverrides { get; set; } = new();
}

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
[Access(typeof(SharedCMSurgerySystem))]
public sealed partial class RMCSurgeryToolBoneSawComponent : RMCSurgeryToolCapabilityComponent
{
    public override EntProtoId<RMCSurgeryToolComponent> RecommendedToolPrototype { get; } = "CMCircularSaw";

    [DataField, AutoNetworkedField]
    public override EntProtoId<RMCSurgeryToolQualityComponent> Quality { get; set; } = "RMCSurgeryToolQualityIdeal";

    [DataField, AutoNetworkedField]
    public override List<RMCSurgeryStepToolOverride> StepOverrides { get; set; } = new();
}

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
[Access(typeof(SharedCMSurgerySystem))]
public sealed partial class RMCSurgeryToolBoneGelComponent : RMCSurgeryToolCapabilityComponent
{
    public override EntProtoId<RMCSurgeryToolComponent> RecommendedToolPrototype { get; } = "CMBoneGel";

    [DataField, AutoNetworkedField]
    public override EntProtoId<RMCSurgeryToolQualityComponent> Quality { get; set; } = "RMCSurgeryToolQualityIdeal";

    [DataField, AutoNetworkedField]
    public override List<RMCSurgeryStepToolOverride> StepOverrides { get; set; } = new();
}

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
[Access(typeof(SharedCMSurgerySystem))]
public sealed partial class RMCSurgeryToolScalpelManagerComponent : RMCSurgeryToolCapabilityComponent
{
    public override EntProtoId<RMCSurgeryToolComponent> RecommendedToolPrototype { get; } = "CMScalpelManager";

    [DataField, AutoNetworkedField]
    public override EntProtoId<RMCSurgeryToolQualityComponent> Quality { get; set; } = "RMCSurgeryToolQualityIdeal";

    [DataField, AutoNetworkedField]
    public override List<RMCSurgeryStepToolOverride> StepOverrides { get; set; } = new();
}

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
[Access(typeof(SharedCMSurgerySystem))]
public sealed partial class RMCSurgeryToolLaserScalpelComponent : RMCSurgeryToolCapabilityComponent
{
    public override EntProtoId<RMCSurgeryToolComponent> RecommendedToolPrototype { get; } = "CMScalpelLaserAdvanced";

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
    public override EntProtoId<RMCSurgeryToolComponent> RecommendedToolPrototype { get; } = "CMScalpelPICT";

    [DataField, AutoNetworkedField]
    public override EntProtoId<RMCSurgeryToolQualityComponent> Quality { get; set; } = "RMCSurgeryToolQualityIdeal";

    [DataField, AutoNetworkedField]
    public override List<RMCSurgeryStepToolOverride> StepOverrides { get; set; } = new();
}

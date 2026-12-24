using System.Numerics;
using Content.Shared._RMC14.Hallucination;
using Content.Shared.Alert;
using Robust.Shared.Audio;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Server._RMC14.Hallucination;

[RegisterComponent]
[Access(typeof(RMCHallucinationSystem))]
public sealed partial class RMCHallucinatingComponent : Component
{
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer))]
    public TimeSpan NextTick;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer))]
    public TimeSpan? NextEvent;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer))]
    public TimeSpan? NextSound;

    [DataField]
    public List<EntProtoId> RecentEvents = new();

    [DataField]
    public Dictionary<string, TimeSpan> Cooldowns = new();

    [DataField]
    public RMCHallucinationFakeHud? FakeHud;

    [DataField]
    public List<RMCHallucinationStep> Steps = new();

    [DataField]
    public List<RMCHallucinationAttacker> Attackers = new();

    [DataField]
    public List<RMCHallucinationBody> FakeBodies = new();

    [DataField]
    public List<RMCHallucinationFakeBlood> FakeBlood = new();

    [DataField]
    public RMCHallucinationParasite? Parasite;

    [DataField]
    public RMCHallucinationQueen? Queen;

    [DataField]
    public RMCHallucinationInfection? Infection;

    [DataField]
    public RMCHallucinationBlips? Blips;

    [DataField]
    public EntityUid? ShadowHand;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer))]
    public TimeSpan? ShadowHandYankUntil;

    [DataField]
    public int NextAttackerId;

    [DataField]
    public int NextBodyId;

    public void Offset(TimeSpan by)
    {
        NextTick += by;
        NextEvent += by;
        NextSound += by;
        ShadowHandYankUntil += by;

        foreach (var key in new List<string>(Cooldowns.Keys))
        {
            Cooldowns[key] += by;
        }

        FakeHud?.Offset(by);
        Parasite?.Offset(by);
        Queen?.Offset(by);
        Infection?.Offset(by);
        Blips?.Offset(by);

        foreach (var step in Steps)
        {
            step.Offset(by);
        }

        foreach (var attacker in Attackers)
        {
            attacker.Offset(by);
        }

        foreach (var body in FakeBodies)
        {
            body.Offset(by);
        }

        foreach (var blood in FakeBlood)
        {
            blood.Offset(by);
        }
    }
}

[DataDefinition]
public sealed partial class RMCHallucinationFakeHud
{
    [DataField]
    public ProtoId<AlertPrototype>? Threshold;

    [DataField]
    public ProtoId<AlertPrototype>? Alert;

    [DataField]
    public bool KeepWhileSuffocating;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer))]
    public TimeSpan End;

    public void Offset(TimeSpan by)
    {
        End += by;
    }
}

[DataDefinition]
public sealed partial class RMCHallucinationAttacker
{
    [DataField]
    public int Id;

    [DataField]
    public EntityUid Event;

    [DataField]
    public EntityUid Clone;

    [DataField]
    public string Name = string.Empty;

    [DataField]
    public string? Weapon;

    [DataField]
    public EntityUid? WeaponEntity;

    [DataField]
    public EntProtoId? Animation;

    [DataField]
    public SoundSpecifier? FootstepSound;

    [DataField]
    public bool HasShoes;

    [DataField]
    public float StepDistance = 1.5f;

    [DataField]
    public float StepProgress;

    [DataField]
    public float FootstepVariation;

    [DataField]
    public EntityUid Grid;

    [DataField]
    public Vector2 Position;

    [DataField]
    public Vector2 Velocity;

    [DataField]
    public Direction Direction = Direction.South;

    [DataField]
    public bool VictimInside;

    [DataField]
    public float Health = 100;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer))]
    public TimeSpan End;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer))]
    public TimeSpan NextProcess;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer))]
    public TimeSpan NextSync;

    [DataField]
    public TimeSpan? BackOffUntil;

    [DataField]
    public bool SkippedLastTurn;

    [DataField]
    public TimeSpan? RemoveAt;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer))]
    public TimeSpan NextSpeak;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer))]
    public TimeSpan NextHitBack;

    public void Offset(TimeSpan by)
    {
        End += by;
        NextProcess += by;
        NextSync += by;
        BackOffUntil += by;
        RemoveAt += by;
        NextSpeak += by;
        NextHitBack += by;
    }
}

[DataDefinition]
public sealed partial class RMCHallucinationBody
{
    [DataField]
    public int Id;

    [DataField]
    public EntityUid Event;

    [DataField]
    public EntityUid Clone;

    [DataField]
    public EntityCoordinates Coordinates;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer))]
    public TimeSpan End;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer))]
    public TimeSpan NextSpeak;

    public void Offset(TimeSpan by)
    {
        End += by;
        NextSpeak += by;
    }
}

[DataDefinition]
public sealed partial class RMCHallucinationStep
{
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer))]
    public TimeSpan At;

    [DataField]
    public EntityCoordinates? Coordinates;

    [DataField]
    public SoundSpecifier? Sound;

    [DataField]
    public LocId? Warning;

    [DataField]
    public LocId? WarningAbove;

    [DataField]
    public bool WarningChat;

    [DataField]
    public string? Message;

    [DataField]
    public List<RMCHallucinationVisual>? Visuals;

    public void Offset(TimeSpan by)
    {
        At += by;
    }
}

[DataDefinition]
public sealed partial class RMCHallucinationFakeBlood
{
    [DataField]
    public EntityUid Grid;

    [DataField]
    public Vector2i Tile;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer))]
    public TimeSpan End;

    public void Offset(TimeSpan by)
    {
        End += by;
    }
}

[DataDefinition]
public sealed partial class RMCHallucinationParasite
{
    [DataField]
    public EntityUid Event;

    [DataField]
    public EntityUid Grid;

    public RMCHallucinationParasiteChase Chase = default!;

    public void Offset(TimeSpan by)
    {
        Chase.Offset(by);
    }
}

[DataDefinition]
public sealed partial class RMCHallucinationQueen
{
    [DataField]
    public EntityUid Event;

    [DataField]
    public EntityUid Grid;

    [DataField]
    public Vector2 Position;

    [DataField]
    public int StepsLeft;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer))]
    public TimeSpan NextStep;

    public void Offset(TimeSpan by)
    {
        NextStep += by;
    }
}

[DataDefinition]
public sealed partial class RMCHallucinationInfection
{
    [DataField]
    public EntityUid Event;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer))]
    public TimeSpan Start;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer))]
    public TimeSpan End;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer))]
    public TimeSpan NextSymptom;

    public void Offset(TimeSpan by)
    {
        Start += by;
        End += by;
        NextSymptom += by;
    }
}

[DataDefinition]
public sealed partial class RMCHallucinationBlips
{
    [DataField]
    public EntityUid Event;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer))]
    public TimeSpan End;

    [DataField]
    public List<Vector2> Offsets = new();

    public void Offset(TimeSpan by)
    {
        End += by;
    }
}

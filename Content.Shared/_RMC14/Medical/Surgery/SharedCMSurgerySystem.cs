using System.Linq;
using Content.Shared._RMC14.Embeds;
using Content.Shared._RMC14.Marines.Skills;
using Content.Shared._RMC14.Medical.Surgery.Conditions;
using Content.Shared._RMC14.Medical.Surgery.Steps;
using Content.Shared._RMC14.Medical.Surgery.Steps.Parts;
using Content.Shared._RMC14.Medical.Surgery.Tools;
using Content.Shared._RMC14.Xenonids.Organs;
using Content.Shared._RMC14.Xenonids.Parasite;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Buckle.Components;
using Content.Shared.DoAfter;
using Content.Shared.GameTicking;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Smoking;
using Content.Shared.Nutrition.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Standing;
using Content.Shared.Stacks;
using Content.Shared.Temperature;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Shared._RMC14.Medical.Surgery;

public abstract partial class SharedCMSurgerySystem : EntitySystem
{
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedBodySystem _body = default!;
    [Dependency] private IComponentFactory _compFactory = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private RotateToFaceSystem _rotateToFace = default!;
    [Dependency] private SkillsSystem _skills = default!;
    [Dependency] private StandingStateSystem _standing = default!;
    [Dependency] private SharedStackSystem _stacks = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private readonly Dictionary<EntProtoId, EntityUid> _surgeries = new();
    private static readonly EntProtoId<SkillDefinitionComponent> SurgerySkill = "RMCSkillSurgery";
    private static readonly EntProtoId<CMSurgeryStepComponent> OpenIncisionScalpelStep = "CMSurgeryStepOpenIncisionScalpel";
    private static readonly EntProtoId<RMCSurgerySurfaceProfileComponent> UnsuitedSurface = "RMCSurgerySurfaceUnsuited";
    private static readonly EntProtoId<RMCSurgerySurfaceProfileComponent> AwfulSurface = "RMCSurgerySurfaceAwful";

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestartCleanup);

        SubscribeLocalEvent<CMSurgeryTargetComponent, CMSurgeryDoAfterEvent>(OnTargetDoAfter);

        SubscribeLocalEvent<CMSurgeryCloseIncisionConditionComponent, CMSurgeryValidEvent>(OnCloseIncisionValid);
        SubscribeLocalEvent<RMCSurgeryForeignObjectConditionComponent, CMSurgeryValidEvent>(OnForeignObjectValid);
        SubscribeLocalEvent<CMSurgeryLarvaConditionComponent, CMSurgeryValidEvent>(OnLarvaValid);
        SubscribeLocalEvent<CMSurgeryPartConditionComponent, CMSurgeryValidEvent>(OnPartConditionValid);
        SubscribeLocalEvent<RMCSurgeryDeadConditionComponent, CMSurgeryValidEvent>(OnIsDead);
        SubscribeLocalEvent<RMCSurgeryXenoHeartConditionComponent, CMSurgeryValidEvent>(OnXenoHeartValid);

        InitializeSteps();
    }

    private void OnRoundRestartCleanup(RoundRestartCleanupEvent ev)
    {
        _surgeries.Clear();
    }

    private void OnTargetDoAfter(Entity<CMSurgeryTargetComponent> ent, ref CMSurgeryDoAfterEvent args)
    {
        var canonicalStep = NormalizeSurgeryStepForValidation(args.Step);

        if (args.Cancelled ||
            args.Handled ||
            args.Target is not { } target ||
            !IsSurgeryValid(ent, target, args.Surgery, args.Step, out var surgery, out var part, out var step) ||
            !PreviousStepsComplete(ent, part, surgery, canonicalStep) ||
            !CanPerformStep(args.User, ent, part.Comp.PartType, step, false, out _, out _, out var validTools))
        {
            Log.Warning($"{ToPrettyString(args.User)} tried to start invalid surgery.");
            return;
        }

        if (_net.IsServer &&
            !_random.Prob(args.SuccessChance))
        {
            var failEvent = new CMSurgeryStepFailedEvent(args.User, ent, part, GetTools(args.User));
            RaiseLocalEvent(step, ref failEvent);

            var selfMessage = Loc.GetString("rmc-surgery-step-failed-self");
            var othersMessage = Loc.GetString("rmc-surgery-step-failed-others", ("user", args.User));
            _popup.PopupEntity(selfMessage, args.User, args.User, PopupType.MediumCaution);
            _popup.PopupEntity(othersMessage, args.User, Filter.PvsExcept(args.User, entityManager: EntityManager), true, PopupType.MediumCaution);
            RefreshUI(ent);
            return;
        }

        var ev = new CMSurgeryStepEvent(args.User, ent, part, GetTools(args.User));
        RaiseLocalEvent(step, ref ev);

        if (_net.IsServer &&
            TryComp(step, out CMSurgeryStepComponent? stepComp) &&
            stepComp.Tool is { } requiredKinds)
        {
            var requiredTypes = new List<Type>(requiredKinds.Count);
            foreach (var requiredName in requiredKinds.Keys)
            {
                if (_compFactory.TryGetRegistration(requiredName, out var registration))
                    requiredTypes.Add(registration.Type);
            }

            foreach (var tool in validTools ?? throw new InvalidOperationException("A valid surgery step did not provide its validated tools."))
            {
                if (!TryGetToolType(tool, args.Step, requiredTypes, out _) ||
                    !TryComp(tool, out RMCSurgeryToolComponent? toolComp) ||
                    !toolComp.Consumable)
                    continue;

                if (toolComp.ConsumeWholeItem)
                {
                    QueueDel(tool);
                }
                else if (TryComp(tool, out StackComponent? stack) &&
                         _stacks.GetCount(tool, stack) >= toolComp.ConsumableAmount)
                {
                    _stacks.Use(tool, toolComp.ConsumableAmount, stack);
                }
                else if (!HasComp<StackComponent>(tool))
                {
                    QueueDel(tool);
                }

                break;
            }
        }

        RefreshUI(ent);
    }

    private void OnCloseIncisionValid(Entity<CMSurgeryCloseIncisionConditionComponent> ent, ref CMSurgeryValidEvent args)
    {
        if (!HasComp<CMIncisionOpenComponent>(args.Part) ||
            !HasComp<CMBleedersClampedComponent>(args.Part) ||
            !HasComp<CMSkinRetractedComponent>(args.Part))
        {
            args.Cancelled = true;
        }
    }

    private void OnForeignObjectValid(Entity<RMCSurgeryForeignObjectConditionComponent> ent, ref CMSurgeryValidEvent args)
    {
        if (!TryComp(args.Body, out ForeignObjectEmbeddedComponent? embedded) ||
            !TryComp(args.Part, out BodyPartComponent? part))
        {
            args.Cancelled = true;
            return;
        }

        if (!embedded.Entries.Any(entry => entry.BodyPart == part.PartType && entry.Symmetry == part.Symmetry))
            args.Cancelled = true;
    }

    private void OnLarvaValid(Entity<CMSurgeryLarvaConditionComponent> ent, ref CMSurgeryValidEvent args)
    {
        if (!TryComp(args.Body, out VictimInfectedComponent? infected))
            args.Cancelled = true;

        // The larva is bursting and surgery is now impossible
        if (infected != null && infected.IsBursting)
            args.Cancelled = true;
    }

    private void OnPartConditionValid(Entity<CMSurgeryPartConditionComponent> ent, ref CMSurgeryValidEvent args)
    {
        if (CompOrNull<BodyPartComponent>(args.Part)?.PartType != ent.Comp.Part)
            args.Cancelled = true;
    }

    private void OnIsDead(Entity<RMCSurgeryDeadConditionComponent> ent, ref CMSurgeryValidEvent args)
    {
        if (!_mobState.IsDead(args.Body))
            args.Cancelled = true;
    }

    private void OnXenoHeartValid(Entity<RMCSurgeryXenoHeartConditionComponent> ent, ref CMSurgeryValidEvent args)
    {
        if (!HasComp<RMCSurgeryXenoHeartComponent>(args.Body) ||
            _body.GetBodyOrganEntityComps<XenoHeartComponent>(args.Body).Count == 0)
            args.Cancelled = true;
    }

    protected bool IsSurgeryValid(EntityUid body, EntityUid targetPart, EntProtoId surgery, EntProtoId stepId, out Entity<CMSurgeryComponent> surgeryEnt, out Entity<BodyPartComponent> part, out EntityUid step)
    {
        surgeryEnt = default;
        part = default;
        step = default;

        var validationStepId = NormalizeSurgeryStepForValidation(stepId);

        if (!HasComp<CMSurgeryTargetComponent>(body) ||
            !IsLyingDown(body) ||
            !TryComp(targetPart, out BodyPartComponent? partComp) ||
            GetSingleton(surgery) is not { } surgeryEntId ||
            !TryComp(surgeryEntId, out CMSurgeryComponent? surgeryComp) ||
            !surgeryComp.Steps.Contains(validationStepId) ||
            GetSingleton(validationStepId) is not { } validationStepEnt ||
            GetSingleton(stepId) is not { } stepEnt)
        {
            return false;
        }

        var ev = new CMSurgeryValidEvent(body, targetPart);
        RaiseLocalEvent(validationStepEnt, ref ev);
        RaiseLocalEvent(surgeryEntId, ref ev);

        if (ev.Cancelled)
            return false;

        surgeryEnt = (surgeryEntId, surgeryComp);
        part = (targetPart, partComp);
        step = stepEnt;
        return true;
    }

    protected EntProtoId NormalizeSurgeryStepForValidation(EntProtoId stepId)
    {
        if (_prototypes.TryIndex<EntityPrototype>(stepId, out var prototype) &&
            prototype.TryComp<CMSurgeryStepComponent>(out var step, _compFactory) &&
            step.ValidationStep is { } validationStep)
        {
            return validationStep;
        }

        return stepId;
    }

    public EntityUid? GetSingleton(EntProtoId surgeryOrStep)
    {
        if (!_prototypes.HasIndex(surgeryOrStep))
            return null;

        // This (for now) assumes that surgery entity data remains unchanged between client
        // and server
        // if it does not you get the bullet
        if (!_surgeries.TryGetValue(surgeryOrStep, out var ent) || TerminatingOrDeleted(ent))
        {
            ent = Spawn(surgeryOrStep, MapCoordinates.Nullspace);
            _surgeries[surgeryOrStep] = ent;
        }

        return ent;
    }

    private List<EntityUid> GetTools(EntityUid surgeon)
    {
        return _hands.EnumerateHeld(surgeon).ToList();
    }

    public bool IsLyingDown(EntityUid entity)
    {
        if (_standing.IsDown(entity))
            return true;

        if (TryComp(entity, out BuckleComponent? buckle) &&
            TryComp(buckle.BuckledTo, out StrapComponent? strap))
        {
            var rotation = strap.Rotation;
            if (rotation.GetCardinalDir() is Direction.West or Direction.East)
                return true;
        }

        return false;
    }

    public CMSurgeryStepModifiers GetStepModifiers(
        EntityUid body,
        EntityUid user,
        List<EntityUid>? tools,
        IReadOnlyCollection<Type> requiredKinds,
        EntProtoId step,
        bool ignoreSurface)
    {
        var surgerySkill = GetSurgerySkillProfile();
        var skillModifier = GetSurgerySkillLevelModifier(surgerySkill, _skills.GetSkill(user, SurgerySkill));
        var successChance = GetStepSuccessChance(
            body,
            tools,
            requiredKinds,
            step,
            ignoreSurface,
            skillModifier.SuccessCompensation);
        var durationMultiplier = GetStepDurationMultiplier(
            body,
            tools,
            requiredKinds,
            step,
            ignoreSurface,
            skillModifier.SpeedMultiplier,
            surgerySkill.DefaultToolSpeedMultiplier);

        return new CMSurgeryStepModifiers(successChance, durationMultiplier);
    }

    private float GetStepSuccessChance(EntityUid body,
        List<EntityUid>? tools,
        IReadOnlyCollection<Type> requiredKinds,
        EntProtoId step,
        bool ignoreSurface,
        int skillCompensation)
    {
        var surfacePenalty = ignoreSurface ? 0 : GetSurfaceSuitabilityScore(body);
        var totalPenalty = GetToolSuitabilityScore(tools, requiredKinds, step) + surfacePenalty + skillCompensation;
        var failureChance = GetFailureChance(totalPenalty);
        return 1f - failureChance;
    }

    private float GetStepDurationMultiplier(EntityUid body,
        List<EntityUid>? tools,
        IReadOnlyCollection<Type> requiredKinds,
        EntProtoId step,
        bool ignoreSurface,
        float skillMultiplier,
        float defaultToolSpeedMultiplier)
    {
        var toolMultiplier = GetToolSpeedMultiplier(tools, requiredKinds, step, defaultToolSpeedMultiplier);
        var surfaceMultiplier = ignoreSurface ? 1f : GetSurfaceSpeedMultiplier(body);
        return toolMultiplier * surfaceMultiplier * skillMultiplier;
    }

    private static float GetFailureChance(int totalPenalty)
    {
        return totalPenalty switch
        {
            >= 0 => 0f,
            -1 => 0.05f,
            -2 => 0.25f,
            _ => 0.5f,
        };
    }

    private CMSurgerySkillComponent GetSurgerySkillProfile()
    {
        if (_prototypes.TryIndex<EntityPrototype>(SurgerySkill, out var prototype) &&
            prototype.TryComp<CMSurgerySkillComponent>(out var skill, _compFactory))
        {
            return skill;
        }

        throw new InvalidOperationException($"Surgery skill prototype {SurgerySkill} is missing {nameof(CMSurgerySkillComponent)}.");
    }

    private static CMSurgerySkillLevelModifier GetSurgerySkillLevelModifier(CMSurgerySkillComponent skill, int level)
    {
        CMSurgerySkillLevelModifier? selected = null;
        foreach (var modifier in skill.Levels)
        {
            if (modifier.Level <= level && (selected == null || modifier.Level > selected.Value.Level))
                selected = modifier;
        }

        return selected ?? throw new InvalidOperationException($"Surgery skill prototype has no modifier for level {level}.");
    }

    private int GetSurfaceSuitabilityScore(EntityUid body)
    {
        if (!TryComp(body, out BuckleComponent? buckle) || !Exists(buckle.BuckledTo))
            return GetSurfaceProfile(AwfulSurface).FailurePenalty;

        if (!TryComp(buckle.BuckledTo, out RMCSurgerySurfaceComponent? surface))
            return GetSurfaceProfile(UnsuitedSurface).FailurePenalty;

        return GetSurfaceProfile(surface.Profile).FailurePenalty;
    }

    private float GetSurfaceSpeedMultiplier(EntityUid body)
    {
        if (!TryComp(body, out BuckleComponent? buckle) || !Exists(buckle.BuckledTo))
            return GetSurfaceProfile(AwfulSurface).SpeedMultiplier;

        if (!TryComp(buckle.BuckledTo, out RMCSurgerySurfaceComponent? surface))
            return GetSurfaceProfile(UnsuitedSurface).SpeedMultiplier;

        return GetSurfaceProfile(surface.Profile).SpeedMultiplier;
    }

    private RMCSurgerySurfaceProfileComponent GetSurfaceProfile(EntProtoId<RMCSurgerySurfaceProfileComponent> profile)
    {
        if (_prototypes.TryIndex<EntityPrototype>(profile, out var prototype) &&
            prototype.TryComp<RMCSurgerySurfaceProfileComponent>(out var profileComponent, _compFactory))
        {
            return profileComponent;
        }

        throw new InvalidOperationException($"Surgery surface profile prototype {profile} is missing {nameof(RMCSurgerySurfaceProfileComponent)}.");
    }

    private int GetToolSuitabilityScore(List<EntityUid>? tools, IReadOnlyCollection<Type> requiredKinds, EntProtoId step)
    {
        if (tools == null)
            return 0;

        foreach (var tool in tools)
        {
            if (TryGetToolSuitability(tool, requiredKinds, step, out var suitability, out _))
                return suitability;
        }

        return 0;
    }

    private float GetToolSpeedMultiplier(
        List<EntityUid>? tools,
        IReadOnlyCollection<Type> requiredKinds,
        EntProtoId step,
        float defaultToolSpeedMultiplier)
    {
        if (tools == null)
            return defaultToolSpeedMultiplier;

        foreach (var tool in tools)
        {
            if (TryGetToolSuitability(tool, requiredKinds, step, out _, out var speedMultiplier))
                return speedMultiplier;
        }

        return defaultToolSpeedMultiplier;
    }

    private bool TryGetToolType(
        EntityUid tool,
        EntProtoId step,
        IReadOnlyCollection<Type> requiredKinds,
        out RMCSurgeryToolCapabilityResolved resolved)
    {
        if (!HasComp<RMCSurgeryToolComponent>(tool))
        {
            resolved = default;
            return false;
        }

        foreach (var requiredKind in requiredKinds)
        {
            if (!TryComp(tool, requiredKind, out var component) ||
                component is not RMCSurgeryToolCapabilityComponent capability)
                continue;

            var quality = GetToolQuality(capability.Quality);
            var speedMultiplier = 1f;

            foreach (var stepOverride in capability.StepOverrides)
            {
                if (stepOverride.Step != step)
                    continue;

                if (stepOverride.Quality is { } overrideQuality)
                    quality = GetToolQuality(overrideQuality);

                speedMultiplier *= stepOverride.SpeedMultiplier;
                break;
            }

            resolved = new RMCSurgeryToolCapabilityResolved(capability, quality, speedMultiplier);
            return true;
        }

        resolved = default;
        return false;
    }

    private bool TryGetToolSuitability(EntityUid tool,
        IReadOnlyCollection<Type> requiredKinds,
        EntProtoId step,
        out int suitability,
        out float speedMultiplier)
    {
        if (!TryGetToolType(tool, step, requiredKinds, out var resolved))
        {
            suitability = default;
            speedMultiplier = default;
            return false;
        }

        if (resolved.Capability is RMCSurgeryToolCauteryComponent { RequiresHot: true } &&
            !IsHot(tool))
        {
            suitability = default;
            speedMultiplier = default;
            return false;
        }

        speedMultiplier = resolved.Quality.SpeedMultiplier * resolved.SpeedMultiplier;
        suitability = resolved.Quality.FailurePenalty;

        return true;
    }

    private readonly record struct RMCSurgeryToolCapabilityResolved(
        RMCSurgeryToolCapabilityComponent Capability,
        RMCSurgeryToolQualityComponent Quality,
        float SpeedMultiplier);

    private RMCSurgeryToolQualityComponent GetToolQuality(EntProtoId<RMCSurgeryToolQualityComponent> quality)
    {
        if (_prototypes.TryIndex<EntityPrototype>(quality, out var prototype) &&
            prototype.TryComp<RMCSurgeryToolQualityComponent>(out var qualityComponent, _compFactory))
        {
            return qualityComponent;
        }

        throw new InvalidOperationException($"Surgery tool quality prototype {quality} is missing {nameof(RMCSurgeryToolQualityComponent)}.");
    }

    private bool IsHot(EntityUid tool)
    {
        if (HasComp<BurningComponent>(tool))
            return true;

        var hot = new IsHotEvent();
        RaiseLocalEvent(tool, hot);
        return hot.IsHot;
    }

    protected virtual void RefreshUI(EntityUid body)
    {
    }
}

public readonly record struct CMSurgeryStepModifiers(float SuccessChance, float DurationMultiplier);

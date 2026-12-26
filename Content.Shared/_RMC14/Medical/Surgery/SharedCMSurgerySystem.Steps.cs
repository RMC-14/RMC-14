using Content.Shared._RMC14.Embeds;
using Content.Shared._RMC14.CCVar;
using Content.Shared._RMC14.Medical.Surgery.Conditions;
using Content.Shared._RMC14.Medical.Surgery.Effects;
using Content.Shared._RMC14.Medical.Surgery.Effects.Step;
using Content.Shared._RMC14.Medical.Surgery.Steps;
using Content.Shared._RMC14.Medical.Surgery.Tools;
using Content.Shared._RMC14.Medical.Wounds;
using Content.Shared._RMC14.Xenonids.Parasite;
using Content.Shared.Body.Part;
using Content.Shared.Buckle.Components;
using Content.Shared.DoAfter;
using Content.Shared.Inventory;
using Content.Shared.Popups;
using Robust.Shared.Prototypes;
using System.Linq;

namespace Content.Shared._RMC14.Medical.Surgery;

public abstract partial class SharedCMSurgerySystem
{
    private static readonly Dictionary<Type, EntProtoId<RMCSurgeryToolComponent>> RecommendedToolPrototypes = new()
    {
        [typeof(RMCSurgeryToolRetractorComponent)] = "CMRetractor",
        [typeof(RMCSurgeryToolHemostatComponent)] = "CMHemostat",
        [typeof(RMCSurgeryToolFixOVeinComponent)] = "CMFixOVein",
        [typeof(RMCSurgeryToolCauteryComponent)] = "CMCautery",
        [typeof(RMCSurgeryToolDrillComponent)] = "CMSurgicalDrill",
        [typeof(RMCSurgeryToolScalpelComponent)] = "CMScalpel",
        [typeof(RMCSurgeryToolBoneSawComponent)] = "CMCircularSaw",
        [typeof(RMCSurgeryToolBoneGelComponent)] = "CMBoneGel",
        [typeof(RMCSurgeryToolScalpelManagerComponent)] = "CMScalpelManager",
        [typeof(RMCSurgeryToolLaserScalpelComponent)] = "CMScalpelLaserAdvanced",
        [typeof(RMCSurgeryToolPictSystemComponent)] = "CMScalpelPICT",
        [typeof(RMCSurgeryToolGraftComponent)] = "CMSynthGraft",
    };

    private void InitializeSteps()
    {
        SubscribeLocalEvent<CMSurgeryStepComponent, CMSurgeryStepEvent>(OnToolStep);
        SubscribeLocalEvent<CMSurgeryStepComponent, CMSurgeryStepCompleteCheckEvent>(OnToolCheck);
        SubscribeLocalEvent<CMSurgeryStepComponent, CMSurgeryCanPerformStepEvent>(OnToolCanPerform);

        SubscribeLocalEvent<RMCSurgeryStepForeignObjectEffectComponent, CMSurgeryStepCompleteCheckEvent>(OnForeignObjectStepCheck);
        SubscribeLocalEvent<RMCSurgeryStepInternalBleedingEffectComponent, CMSurgeryStepCompleteCheckEvent>(OnInternalBleedingStepCheck);
        SubscribeLocalEvent<EscharExposedComponent, CMSurgeryStepCompleteCheckEvent>(OnEscharExposedStepCheck);
        SubscribeLocalEvent<EscharGraftedComponent, CMSurgeryStepCompleteCheckEvent>(OnEscharGraftedStepCheck);

        SubSurgery<CMSurgeryCutLarvaRootsStepComponent>(OnCutLarvaRootsStep, OnCutLarvaRootsCheck);

        Subs.BuiEvents<CMSurgeryTargetComponent>(CMSurgeryUIKey.Key, subs =>
        {
            subs.Event<CMSurgeryStepChosenBuiMsg>(OnSurgeryTargetStepChosen);
        });
    }

    private void SubSurgery<TComp>(EntityEventRefHandler<TComp, CMSurgeryStepEvent> onStep,
        EntityEventRefHandler<TComp, CMSurgeryStepCompleteCheckEvent> onComplete) where TComp : IComponent
    {
        SubscribeLocalEvent(onStep);
        SubscribeLocalEvent(onComplete);
    }

    private void OnToolStep(Entity<CMSurgeryStepComponent> ent, ref CMSurgeryStepEvent args)
    {
        EntityUid? firstValidTool = null;
        if (ent.Comp.Tool != null)
        {
            foreach (var requiredKind in ent.Comp.Tool.Values)
            {
                if (!TryFindToolForCapability(args.Tools, requiredKind.Component.GetType(), out var tool))
                    return;

                firstValidTool ??= tool;
            }
        }

        if (_net.IsServer)
        {
            if (ent.Comp.EndSound != null)
            {
                _audio.PlayPvs(ent.Comp.EndSound, args.Body);
            }
            else if (firstValidTool is { } validTool &&
                     TryComp(validTool, out RMCSurgeryToolComponent? toolComp) &&
                     toolComp.EndSound != null)
            {
                _audio.PlayPvs(toolComp.EndSound, validTool);
            }
        }

        if (ent.Comp.Add != null)
        {
            foreach (var reg in ent.Comp.Add.Values)
            {
                var compType = reg.Component.GetType();
                if (HasComp(args.Part, compType))
                    continue;

                AddComp(args.Part, _compFactory.GetComponent(compType));
            }
        }

        if (ent.Comp.Remove != null)
        {
            foreach (var reg in ent.Comp.Remove.Values)
            {
                RemComp(args.Part, reg.Component.GetType());
            }
        }

        if (ent.Comp.BodyRemove != null)
        {
            foreach (var reg in ent.Comp.BodyRemove.Values)
            {
                RemComp(args.Body, reg.Component.GetType());
            }
        }
    }

    private void OnToolCheck(Entity<CMSurgeryStepComponent> ent, ref CMSurgeryStepCompleteCheckEvent args)
    {
        if (ent.Comp.Add != null)
        {
            foreach (var reg in ent.Comp.Add.Values)
            {
                if (!HasComp(args.Part, reg.Component.GetType()))
                {
                    args.Cancelled = true;
                    return;
                }
            }
        }

        if (ent.Comp.Remove != null)
        {
            foreach (var reg in ent.Comp.Remove.Values)
            {
                if (HasComp(args.Part, reg.Component.GetType()))
                {
                    args.Cancelled = true;
                    return;
                }
            }
        }

        if (ent.Comp.BodyRemove != null)
        {
            foreach (var reg in ent.Comp.BodyRemove.Values)
            {
                if (HasComp(args.Body, reg.Component.GetType()))
                {
                    args.Cancelled = true;
                    return;
                }
            }
        }
    }

    private void OnToolCanPerform(Entity<CMSurgeryStepComponent> ent, ref CMSurgeryCanPerformStepEvent args)
    {
        if (!_skills.HasSkill(args.User, ent.Comp.SkillType, ent.Comp.Skill))
        {
            args.Invalid = StepInvalidReason.MissingSkills;
            return;
        }

        if (HasComp<CMSurgeryOperatingTableConditionComponent>(ent))
        {
            if (!TryComp(args.Body, out BuckleComponent? buckle) ||
                !HasComp<CMOperatingTableComponent>(buckle.BuckledTo))
            {
                args.Invalid = StepInvalidReason.NeedsOperatingTable;
                return;
            }
        }

        RaiseLocalEvent(args.Body, ref args);

        if (args.Invalid != StepInvalidReason.None)
            return;

        if (ent.Comp.Tool != null)
        {
            args.ValidTools ??= new List<EntityUid>();

            foreach (var requiredKind in ent.Comp.Tool.Values)
            {
                var requiredType = requiredKind.Component.GetType();
                if (!TryFindToolForCapability(args.Tools, requiredType, out var withComp))
                {
                    args.Invalid = StepInvalidReason.MissingTool;
                    args.Popup = $"You need {GetToolPopupName(requiredType)} to perform this step!";

                    return;
                }

                if (!args.ValidTools.Contains(withComp))
                    args.ValidTools.Add(withComp);
            }
        }
    }

    private void OnCutLarvaRootsStep(Entity<CMSurgeryCutLarvaRootsStepComponent> ent, ref CMSurgeryStepEvent args)
    {
        if (TryComp(args.Body, out VictimInfectedComponent? infected) && !infected.IsBursting)
        {
            infected.RootsCut = true;
        }
    }

    private void OnCutLarvaRootsCheck(Entity<CMSurgeryCutLarvaRootsStepComponent> ent, ref CMSurgeryStepCompleteCheckEvent args)
    {
        if (!TryComp(args.Body, out VictimInfectedComponent? infected) || !infected.RootsCut)
            args.Cancelled = true;

        // The larva is bursting
        if (infected != null && infected.IsBursting)
            args.Cancelled = true;
    }

    private void OnEscharExposedStepCheck(Entity<EscharExposedComponent> ent, ref CMSurgeryStepCompleteCheckEvent args)
    {
        if (!_config.GetCVar(RMCCVars.RMCEscharSystem))
        {
            args.Cancelled = true;
            return;
        }

        if (!HasComp<EscharExposedComponent>(args.Part))
            args.Cancelled = true;
    }

    private void OnEscharGraftedStepCheck(Entity<EscharGraftedComponent> ent, ref CMSurgeryStepCompleteCheckEvent args)
    {
        if (!_config.GetCVar(RMCCVars.RMCEscharSystem))
        {
            args.Cancelled = true;
            return;
        }

        if (!HasComp<EscharGraftedComponent>(args.Part))
            args.Cancelled = true;
    }

    private void OnForeignObjectStepCheck(Entity<RMCSurgeryStepForeignObjectEffectComponent> ent, ref CMSurgeryStepCompleteCheckEvent args)
    {
        if (!TryComp(args.Body, out ForeignObjectEmbeddedComponent? embedded) ||
            !TryComp(args.Part, out BodyPartComponent? part))
        {
            args.Cancelled = true;
            return;
        }

        if (embedded.StackCount > 0 &&
            embedded.Entries.Any(entry => entry.BodyPart == part.PartType && entry.Symmetry == part.Symmetry))
        {
            args.Cancelled = true;
        }
    }

    private void OnInternalBleedingStepCheck(Entity<RMCSurgeryStepInternalBleedingEffectComponent> ent, ref CMSurgeryStepCompleteCheckEvent args)
    {
        if (!_config.GetCVar(RMCCVars.RMCInternalBleedSystem))
        {
            args.Cancelled = true;
            return;
        }

        if (!TryComp(args.Body, out WoundedComponent? wounded) ||
            !TryComp(args.Part, out BodyPartComponent? part))
        {
            args.Cancelled = true;
            return;
        }

        if (wounded.InternalBleeds.Any(entry =>
                entry.BodyPart == part.PartType && entry.Symmetry == part.Symmetry))
            args.Cancelled = true;
    }

    private void OnSurgeryTargetStepChosen(Entity<CMSurgeryTargetComponent> ent, ref CMSurgeryStepChosenBuiMsg args)
    {
        var user = args.Actor;
        if (GetEntity(args.Entity) is not { Valid: true } body ||
            GetEntity(args.Part) is not { Valid: true } targetPart ||
            !IsSurgeryValid(body, targetPart, args.Surgery, args.Step, out var surgery, out var part, out var step))
        {
            return;
        }

        var canonicalStep = NormalizeSurgeryStepForValidation(args.Step);

        if (!PreviousStepsComplete(body, part, surgery, canonicalStep) ||
            IsStepComplete(body, part, args.Step))
        {
            return;
        }

        if (!CanPerformStep(user, body, part.Comp.PartType, step, true, out _, out _, out var validTools))
            return;

        IReadOnlyCollection<Type> requiredKinds = TryComp(step, out CMSurgeryStepComponent? currentStepComp) &&
            currentStepComp.Tool != null
                ? currentStepComp.Tool.Values.Select(required => required.Component.GetType()).ToArray()
                : Array.Empty<Type>();

        var successChance = GetStepSuccessChance(body, user, validTools, requiredKinds, args.Step);
        var durationMultiplier = GetStepDurationMultiplier(body, user, validTools, requiredKinds, args.Step);

        if (_net.IsServer)
        {
            if (TryComp(step, out CMSurgeryStepComponent? stepComp) &&
                stepComp.StartSound != null)
            {
                _audio.PlayPvs(stepComp.StartSound, body);
            }
            else if (validTools?.Count > 0)
            {
                foreach (var tool in validTools)
                {
                    if (TryComp(tool, out RMCSurgeryToolComponent? toolComp) &&
                        toolComp.StartSound != null)
                    {
                        _audio.PlayPvs(toolComp.StartSound, tool);
                    }
                }
            }
        }

        if (TryComp(body, out TransformComponent? xform))
            _rotateToFace.TryFaceCoordinates(user, _transform.GetMapCoordinates(body, xform).Position);

        var ev = new CMSurgeryDoAfterEvent(args.Surgery, args.Step, successChance);
        var doAfter = new DoAfterArgs(EntityManager, user, 2f * durationMultiplier, ev, body, part)
        {
            BreakOnMove = true,
            TargetEffect = "RMCEffectHealBusy",
            MovementThreshold = 0.5f,
        };
        _doAfter.TryStartDoAfter(doAfter);
    }

    private (Entity<CMSurgeryComponent> Surgery, int Step)? GetNextStep(EntityUid body, EntityUid part, Entity<CMSurgeryComponent?> surgery, List<EntityUid> requirements)
    {
        if (!Resolve(surgery, ref surgery.Comp))
            return null;

        if (requirements.Contains(surgery))
            throw new ArgumentException($"Surgery {surgery} has a requirement loop: {string.Join(", ", requirements)}");

        requirements.Add(surgery);

        if (surgery.Comp.Requirement is { } requirementId &&
            GetSingleton(requirementId) is { } requirement &&
            GetNextStep(body, part, requirement, requirements) is { } requiredNext)
        {
            return requiredNext;
        }

        for (var i = 0; i < surgery.Comp.Steps.Count; i++)
        {
            var surgeryStep = surgery.Comp.Steps[i];
            if (!IsStepComplete(body, part, surgeryStep))
                return ((surgery, surgery.Comp), i);
        }

        return null;
    }

    public (Entity<CMSurgeryComponent> Surgery, int Step)? GetNextStep(EntityUid body, EntityUid part, EntityUid surgery)
    {
        return GetNextStep(body, part, surgery, new List<EntityUid>());
    }

    public bool PreviousStepsComplete(EntityUid body, EntityUid part, Entity<CMSurgeryComponent> surgery, EntProtoId step)
    {
        // TODO RMC14 use index instead of the prototype id
        if (surgery.Comp.Requirement is { } requirement)
        {
            if (GetSingleton(requirement) is not { } requiredEnt ||
                !TryComp(requiredEnt, out CMSurgeryComponent? requiredComp) ||
                !PreviousStepsComplete(body, part, (requiredEnt, requiredComp), step))
            {
                return false;
            }
        }

        foreach (var surgeryStep in surgery.Comp.Steps)
        {
            if (surgeryStep == step)
                break;

            if (!IsStepComplete(body, part, surgeryStep))
                return false;
        }

        return true;
    }

    public bool CanPerformStep(EntityUid user, EntityUid body, BodyPartType part, EntityUid step, bool doPopup, out string? popup, out StepInvalidReason reason, out List<EntityUid>? validTools)
    {
        var slot = part switch
        {
            BodyPartType.Head => SlotFlags.HEAD,
            BodyPartType.Torso => SlotFlags.OUTERCLOTHING | SlotFlags.INNERCLOTHING,
            BodyPartType.Arm => SlotFlags.OUTERCLOTHING | SlotFlags.INNERCLOTHING,
            BodyPartType.Hand => SlotFlags.GLOVES,
            BodyPartType.Leg => SlotFlags.OUTERCLOTHING | SlotFlags.LEGS,
            BodyPartType.Foot => SlotFlags.FEET,
            BodyPartType.Tail => SlotFlags.NONE,
            BodyPartType.Other => SlotFlags.NONE,
            _ => SlotFlags.NONE
        };

        var check = new CMSurgeryCanPerformStepEvent(user, body, GetTools(user), slot);
        RaiseLocalEvent(step, ref check);
        popup = check.Popup;
        validTools = check.ValidTools;

        if (check.Invalid != StepInvalidReason.None)
        {
            if (doPopup && check.Popup != null)
                _popup.PopupEntity(check.Popup, user, PopupType.SmallCaution);

            reason = check.Invalid;
            return false;
        }

        reason = default;
        return true;
    }

    public bool CanPerformStep(EntityUid user, EntityUid body, BodyPartType part, EntityUid step, bool doPopup)
    {
        return CanPerformStep(user, body, part, step, doPopup, out _, out _, out _);
    }

    public bool IsStepComplete(EntityUid body, EntityUid part, EntProtoId step)
    {
        if (GetSingleton(step) is not { } stepEnt)
            return false;

        var ev = new CMSurgeryStepCompleteCheckEvent(body, part);
        RaiseLocalEvent(stepEnt, ref ev);

        return !ev.Cancelled;
    }

    private bool TryFindToolForCapability(List<EntityUid> tools, Type requiredType, out EntityUid withComp)
    {
        foreach (var tool in tools)
        {
            if (HasComp<RMCSurgeryToolComponent>(tool) &&
                EntityManager.TryGetComponent(tool, requiredType, out var capability) &&
                capability is RMCSurgeryToolCapabilityComponent &&
                (capability is not RMCSurgeryToolCauteryComponent { RequiresHot: true } || IsHot(tool)))
            {
                withComp = tool;
                return true;
            }
        }

        withComp = default;
        return false;
    }

    private string GetToolPopupName(Type capabilityType)
    {
        if (RecommendedToolPrototypes.TryGetValue(capabilityType, out var prototypeId) &&
            _prototypes.TryIndex<EntityPrototype>(prototypeId, out var prototype))
        {
            return $"the {prototype.Name}";
        }

        return "an appropriate tool";
    }
}

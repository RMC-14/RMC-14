using Content.Shared.Body.Part;
using Content.Shared.Buckle.Components;
using Content.Shared.Damage;
using Content.Shared.FixedPoint;
using Content.Shared.Popups;
using Content.Shared.Projectiles;
using Content.Shared.Alert;
using Content.Shared._RMC14.Medical.Surgery;
using Content.Shared._RMC14.Medical.Surgery.Tools;
using Content.Shared._RMC14.Xenonids;
using Content.Shared._RMC14.Emote;
using Content.Shared._RMC14.CCVar;
using Content.Shared._RMC14.Pulling;
using Content.Shared.Chat.Prototypes;
using Content.Shared.DoAfter;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction.Events;
using Content.Shared.Mobs.Systems;
using Content.Shared.Rejuvenate;
using Content.Shared.Standing;
using Robust.Shared.Configuration;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Physics.Events;
using Robust.Shared.Random;
using System.Linq;

namespace Content.Shared._RMC14.Embeds;

public abstract partial class SharedForeignObjectEmbeddedSystem : EntitySystem
{
    private static readonly ProtoId<AlertPrototype> EmbeddedObjectAlert = "ForeignObjectEmbedded";
    private static readonly EntProtoId SelfExtractionStep = "RMCSelfStepExtractForeignObject";

    [Dependency] private AlertsSystem _alerts = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedRMCEmoteSystem _emote = default!;
    [Dependency] private SharedCMSurgerySystem _surgery = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private IConfigurationManager _config = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private StandingStateSystem _standing = default!;
    [Dependency] private RMCPullingSystem _rmcPulling = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<ShrapnelChanceProjectileComponent, ProjectileHitEvent>(OnShrapnelChanceProjectileHit);
        SubscribeLocalEvent<EmbeddedMovementDamageComponent, MoveEvent>(OnEmbeddedMovementDamageMove);
        SubscribeLocalEvent<RMCSurgeryToolScalpelComponent, UseInHandEvent>(OnSelfExtractionUseInHand);
        SubscribeLocalEvent<ForeignObjectEmbeddedComponent, ForeignObjectSelfExtractionAlertEvent>(OnSelfExtractionAlert);
        SubscribeLocalEvent<ForeignObjectEmbeddedComponent, ForeignObjectSelfExtractionDoAfterEvent>(OnSelfExtractionDoAfter);
        SubscribeLocalEvent<ForeignObjectEmbeddedComponent, RejuvenateEvent>(OnRejuvenate);
    }

    private void OnRejuvenate(EntityUid uid, ForeignObjectEmbeddedComponent component, RejuvenateEvent args)
    {
        TryRemoveStacks(uid, component.StackCount);
    }

    private void OnSelfExtractionAlert(Entity<ForeignObjectEmbeddedComponent> ent, ref ForeignObjectSelfExtractionAlertEvent args)
    {
        if (ent.Comp.StackCount <= 0 || !_hands.TryGetActiveItem(ent.Owner, out var held) ||
            !TryComp(held, out RMCSurgeryToolComponent? _) ||
            !TryComp(held, out RMCSurgeryToolScalpelComponent? _))
        {
            return;
        }

        var entries = ent.Comp.Entries.Where(entry => entry.Quantity > 0).ToArray();
        if (entries.Length == 0)
            return;

        var requiredKinds = new[] { typeof(RMCSurgeryToolScalpelComponent) };
        var validTools = new List<EntityUid> { held.Value };
        var (_, durationMultiplier) = _surgery.GetStepModifiers(
            ent.Owner,
            ent.Owner,
            validTools,
            requiredKinds,
            SelfExtractionStep,
            false);

        var selected = entries[_random.Next(entries.Length)];
        var doAfter = new DoAfterArgs(
            EntityManager,
            ent,
            2f * durationMultiplier,
            new ForeignObjectSelfExtractionDoAfterEvent(selected.BodyPart, selected.Symmetry),
            ent,
            ent,
            held)
        {
            NeedHand = true,
            BreakOnMove = true,
            TargetEffect = "RMCEffectHealBusy",
            MovementThreshold = 0.5f,
        };

        if (_doAfter.TryStartDoAfter(doAfter))
            args.Handled = true;
    }

    private void OnSelfExtractionUseInHand(Entity<RMCSurgeryToolScalpelComponent> tool, ref UseInHandEvent args)
    {
        if (args.Handled ||
            !TryComp(args.User, out ForeignObjectEmbeddedComponent? _) ||
            !_hands.TryGetActiveItem(args.User, out var held) ||
            held != tool.Owner)
        {
            return;
        }

        var ev = new ForeignObjectSelfExtractionAlertEvent();
        RaiseLocalEvent(args.User, ev);
        args.Handled = ev.Handled;
    }

    private void OnSelfExtractionDoAfter(Entity<ForeignObjectEmbeddedComponent> ent, ref ForeignObjectSelfExtractionDoAfterEvent args)
    {
        if (args.Cancelled || args.Used is not { } used || !TryComp(used, out RMCSurgeryToolComponent? _) ||
            !_hands.TryGetActiveItem(ent.Owner, out var held) || held != used ||
            !TryComp(used, out RMCSurgeryToolScalpelComponent? _))
        {
            return;
        }

        if (_net.IsClient)
            return;

        var damage = new DamageSpecifier();
        if (!_random.Prob(0.75f))
        {
            damage.DamageDict["Blunt"] = FixedPoint2.New(10);
            _damageable.TryChangeDamage(ent, damage, true, origin: ent, tool: held);
            _popup.PopupEntity(
                Loc.GetString("rmc-embedded-self-extraction-failed"),
                ent,
                ent,
                PopupType.SmallCaution);
            _emote.TryEmoteWithChat(ent, "Scream", forceEmote: true);
            return;
        }

        if (!TryRemoveMatchingBodyPart(ent.Comp, args.BodyPart, args.Symmetry, 1))
            return;

        damage.DamageDict["Blunt"] = FixedPoint2.New(5);
        _damageable.TryChangeDamage(ent, damage, true, origin: ent, tool: held);
        _popup.PopupEntity(
            Loc.GetString("rmc-embedded-self-extraction-success"),
            ent,
            ent,
            PopupType.Small);

        if (ent.Comp.StackCount <= 0)
        {
            _alerts.ClearAlert(ent, EmbeddedObjectAlert);
            RemCompDeferred<ForeignObjectEmbeddedComponent>(ent);
            RemCompDeferred<EmbeddedMovementDamageComponent>(ent);
        }

        Dirty(ent, ent.Comp);
    }

    private void OnShrapnelChanceProjectileHit(Entity<ShrapnelChanceProjectileComponent> projectile, ref ProjectileHitEvent args)
    {
        if (!CanBeEmbedded(args.Target))
            return;

        var chance = projectile.Comp.EmbedChance;
        if (chance > 1f)
            chance /= 100f;

        if (_random.Prob(chance))
        {
            var selectedBodyPart = projectile.Comp.RandomizeBodyPart
                ? SelectRandomBodyPartAndSymmetry()
                : (BodyPartType.Torso, BodyPartSymmetry.None);
            //Todo: When body part targeting is implmented, extend this to target specifc parts.
            if (!TryEmbed(args.Target, projectile.Comp.SourceId, projectile.Comp.Count, selectedBodyPart.Item1, selectedBodyPart.Item2))
                return;

            _emote.TryEmoteWithChat(args.Target, "Scream", forceEmote: true);
            _popup.PopupEntity(
                Loc.GetString("rmc-embedded-impact-pain"),
                args.Target,
                args.Target,
                PopupType.SmallCaution);
        }
    }

    public bool CanBeEmbedded(EntityUid uid)
    {
        return _config.GetCVar(RMCCVars.RMCShrapnelEmbededSystem) &&
            HasComp<ForeignObjectEmbeddableComponent>(uid) &&
            !HasComp<XenoComponent>(uid);
    }

    public bool TryEmbed(EntityUid target, string sourceId, int count = 1, BodyPartType? bodyPart = null, BodyPartSymmetry symmetry = BodyPartSymmetry.None)
    {
        if (!CanBeEmbedded(target) || count <= 0)
            return false;

        var embedded = EnsureComp<ForeignObjectEmbeddedComponent>(target);
        var selectedBodyPart = bodyPart is { } specifiedBodyPart
            ? (specifiedBodyPart, symmetry)
            : SelectRandomBodyPartAndSymmetry();
        AddEntry(
            embedded,
            sourceId,
            selectedBodyPart.Item1,
            count,
            selectedBodyPart.Item2
        );
        EnsureMovementDamageState(target);
        _alerts.ShowAlert(target, EmbeddedObjectAlert);
        Dirty(target, embedded);
        return true;
    }

    private int AddEntry(
        ForeignObjectEmbeddedComponent component,
        string sourceId,
        BodyPartType bodyPart,
        int quantity = 1,
        BodyPartSymmetry symmetry = BodyPartSymmetry.None)
    {
        if (quantity <= 0)
            return component.StackCount;

        component.Entries.Add(new ForeignObjectEmbeddedEntry
        {
            SourceId = sourceId,
            BodyPart = bodyPart,
            Symmetry = symmetry,
            Quantity = quantity,
        });

        component.StackCount += quantity;
        return component.StackCount;
    }

    public bool TryRemoveMatchingBodyPart(ForeignObjectEmbeddedComponent component, BodyPartType bodyPart, BodyPartSymmetry symmetry, int quantity = 1)
    {
        if (quantity <= 0)
            return false;

        var remaining = quantity;
        for (var i = component.Entries.Count - 1; i >= 0 && remaining > 0; i--)
        {
            var entry = component.Entries[i];
            if (entry.BodyPart != bodyPart || entry.Symmetry != symmetry)
                continue;

            if (entry.Quantity <= remaining)
            {
                remaining -= entry.Quantity;
                component.Entries.RemoveAt(i);
                continue;
            }

            entry.Quantity -= remaining;
            component.Entries[i] = entry;
            remaining = 0;
        }

        if (remaining > 0)
            return false;

        component.StackCount -= quantity;
        if (component.StackCount <= 0)
            component.StackCount = 0;

        return true;
    }

    private (BodyPartType BodyPart, BodyPartSymmetry Symmetry) SelectRandomBodyPartAndSymmetry()
    {
        // Surgery does not handle tails yet.
        var parts = Enum.GetValues<BodyPartType>()
            .Where(x => x != BodyPartType.Other && x != BodyPartType.Tail)
            .ToArray();

        var bodyPart = parts[_random.Next(parts.Length)];
        var symmetry = bodyPart switch
        {
            BodyPartType.Arm or BodyPartType.Hand or BodyPartType.Leg or BodyPartType.Foot =>
                _random.Prob(0.5f) ? BodyPartSymmetry.Left : BodyPartSymmetry.Right,
            _ => BodyPartSymmetry.None,
        };

        return (bodyPart, symmetry);
    }

    public int GetStackCount(EntityUid target)
    {
        if (!TryComp<ForeignObjectEmbeddedComponent>(target, out var embedded))
            return 0;

        return embedded.StackCount;
    }

    public bool CanApplyMovementDamage(EntityUid uid)
    {
        if (!TryComp<ForeignObjectEmbeddedComponent>(uid, out _) || !TryComp<EmbeddedMovementDamageComponent>(uid, out _))
            return false;

        if (TryComp<BuckleComponent>(uid, out var buckle) && buckle.Buckled)
            return false;

        if (_mobState.IsDead(uid) || _standing.IsDown(uid) || _rmcPulling.IsBeingPulled(uid, out _))
            return false;

        return true;
    }

    public void EnsureMovementDamageState(EntityUid uid)
    {
        if (!TryComp<ForeignObjectEmbeddedComponent>(uid, out _))
            return;

        EnsureComp<EmbeddedMovementDamageComponent>(uid);
    }

    private void OnEmbeddedMovementDamageMove(Entity<EmbeddedMovementDamageComponent> ent, ref MoveEvent args)
    {
        if (_net.IsClient)
            return;

        if (args.OldPosition == args.NewPosition)
            return;

        if (!CanApplyMovementDamage(ent.Owner))
            return;

        var stackCount = GetStackCount(ent.Owner);
        if (stackCount <= 0)
            return;

        if (args.NewPosition.TryDistance(EntityManager, _transform, args.OldPosition, out var distance))
        {
            ent.Comp.DistanceMoved += (float) distance;
        }

        if (ent.Comp.DistanceMoved < ent.Comp.DistanceThreshold)
            return;

        ent.Comp.MovementWarningCounter++;
        if (ent.Comp.MovementWarningCounter >= 5) //The pop ups spam like crazy at 1 per tile, this mitigates to 1 every x tiles.
        {
            _popup.PopupEntity(
                Loc.GetString("rmc-embedded-movement-pain"),
                ent.Owner,
                ent.Owner,
                PopupType.SmallCaution);
            ent.Comp.MovementWarningCounter = 0;
        }

        var damage = new DamageSpecifier();
        damage.DamageDict["Blunt"] = FixedPoint2.New(ent.Comp.DamagePerEmbedded * stackCount);

        _damageable.TryChangeDamage(ent.Owner, damage, true, origin: ent.Owner, tool: ent.Owner);
        ent.Comp.DistanceMoved = 0f;
    }

    public bool TryRemoveStacks(EntityUid target, int count = 1)
    {
        if (!TryComp<ForeignObjectEmbeddedComponent>(target, out var embedded) || count <= 0)
            return false;

        if (count >= embedded.StackCount)
        {
            _alerts.ClearAlert(target, EmbeddedObjectAlert);
            RemCompDeferred<ForeignObjectEmbeddedComponent>(target);
            RemCompDeferred<EmbeddedMovementDamageComponent>(target);
            return true;
        }

        embedded.StackCount -= count;
        while (count > 0 && embedded.Entries.Count > 0)
        {
            var entry = embedded.Entries[^1];
            if (entry.Quantity <= count)
            {
                count -= entry.Quantity;
                embedded.Entries.RemoveAt(embedded.Entries.Count - 1);
                continue;
            }

            entry.Quantity -= count;
            embedded.Entries[^1] = entry;
            count = 0;
        }

        if (embedded.StackCount <= 0)
        {
            _alerts.ClearAlert(target, EmbeddedObjectAlert);
            RemCompDeferred<EmbeddedMovementDamageComponent>(target);
        }

        Dirty(target, embedded);
        return true;
    }
}

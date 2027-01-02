using System.Linq;
using Content.Shared._RMC14.CCVar;
using Content.Shared._RMC14.Chemistry.Buildup;
using Content.Shared._RMC14.Rules;
using Content.Shared._RMC14.Xenonids.Announce;
using Content.Shared._RMC14.Xenonids.Banish;
using Content.Shared._RMC14.Xenonids.Egg;
using Content.Shared._RMC14.Xenonids.Hive;
using Content.Shared._RMC14.Xenonids.IffTag;
using Content.Shared._RMC14.Xenonids.JoinXeno;
using Content.Shared._RMC14.Xenonids.Weeds;
using Content.Shared.ActionBlocker;
using Content.Shared.Actions;
using Content.Shared.Administration.Logs;
using Content.Shared.Climbing.Components;
using Content.Shared.Climbing.Systems;
using Content.Shared.Coordinates.Helpers;
using Content.Shared.Damage;
using Content.Shared.Database;
using Content.Shared.DoAfter;
using Content.Shared.Doors.Components;
using Content.Shared.FixedPoint;
using Content.Shared.Follower;
using Content.Shared.Follower.Components;
using Content.Shared.GameTicking;
using Content.Shared.GameTicking.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Jittering;
using Content.Shared.Mind;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Prototypes;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Configuration;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Network;
using Robust.Shared.Physics.Events;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Shared._RMC14.Xenonids.Evolution;

public sealed partial class XenoEvolutionSystem : EntitySystem
{
    [Dependency] private SharedActionsSystem _action = default!;
    [Dependency] private ActionBlockerSystem _actionBlocker = default!;
    [Dependency] private ISharedAdminLogManager _adminLog = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private ClimbSystem _climb = default!;
    [Dependency] private IComponentFactory _compFactory = default!;
    [Dependency] private IConfigurationManager _config = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private EntityLookupSystem _entityLookup = default!;
    [Dependency] private FollowerSystem _follower = default!;
    [Dependency] private SharedGameTicker _gameTicker = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private RMCXenoIffTagSystem _iffTag = default!;
    [Dependency] private SharedJitteringSystem _jitter = default!;
    [Dependency] private SharedMindSystem _mind = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedUserInterfaceSystem _ui = default!;
    [Dependency] private SharedXenoAnnounceSystem _xenoAnnounce = default!;
    [Dependency] private SharedXenoHiveSystem _xenoHive = default!;
    [Dependency] private SharedXenoWeedsSystem _xenoWeeds = default!;

    private TimeSpan _evolutionPointsRequireOvipositorAfter;
    private TimeSpan _evolutionAccumulatePointsBefore;
    private TimeSpan _evolveSameCasteCooldown;
    private TimeSpan _earlyEvoBoostBefore;
    private TimeSpan _queenRequirementGracePeriod;
    private float _prioritySlotFraction;
    private const string RaffleGraceHealth = "rmc-xeno-evolution-raffle-grace-health";

    private readonly TimeSpan _raffleGracePeriod = TimeSpan.FromSeconds(30);
    private readonly TimeSpan _raffleHealingStall = TimeSpan.FromSeconds(5);
    private readonly TimeSpan _raffleResolveInterval = TimeSpan.FromSeconds(1);
    private TimeSpan _nextRaffleResolve;
    private readonly Dictionary<int, List<EntProtoId>> _prioritySlotCastes = new();

    private readonly HashSet<EntityUid> _climbable = new();
    private readonly HashSet<EntityUid> _doors = new();
    private readonly HashSet<EntityUid> _intersecting = new();

    private EntityQuery<MobStateComponent> _mobStateQuery;

    public override void Initialize()
    {
        _mobStateQuery = GetEntityQuery<MobStateComponent>();

        SubscribeLocalEvent<MarinesLandedChangedEvent>(OnMarinesLandedChanged);
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(OnPrototypesReloaded);
        SubscribeLocalEvent<HiveComponent, XenoHiveQueenChangedEvent>(OnHiveQueenChanged);

        SubscribeLocalEvent<XenoDevolveComponent, XenoOpenDevolveActionEvent>(OnXenoOpenDevolveAction);

        SubscribeLocalEvent<XenoEvolutionComponent, MapInitEvent>(OnXenoEvolveMapInit);
        SubscribeLocalEvent<XenoEvolutionComponent, XenoOpenEvolutionsActionEvent>(OnXenoEvolveAction);
        SubscribeLocalEvent<XenoEvolutionComponent, XenoEvolutionDoAfterEvent>(OnXenoEvolveDoAfter);
        SubscribeLocalEvent<XenoEvolutionComponent, NewXenoEvolvedEvent>(OnXenoEvolutionNewEvolved);
        SubscribeLocalEvent<XenoEvolutionComponent, XenoDevolvedEvent>(OnXenoEvolutionDevolved);

        SubscribeLocalEvent<XenoNewlyEvolvedComponent, PreventCollideEvent>(OnNewlyEvolvedPreventCollide);

        SubscribeLocalEvent<XenoEvolutionGranterComponent, NewXenoEvolvedEvent>(OnGranterEvolved);

        SubscribeLocalEvent<XenoOvipositorChangedEvent>(OnOvipositorChanged);

        SubscribeLocalEvent<XenoRaffleCandidateComponent, MobStateChangedEvent>(OnRaffleCandidateMobStateChanged);

        Subs.BuiEvents<XenoEvolutionComponent>(XenoEvolutionUIKey.Key,
            subs =>
            {
                subs.Event<XenoEvolveBuiMsg>(OnXenoEvolveBui);
                subs.Event<XenoStrainBuiMsg>(OnXenoStrainBui);
                subs.Event<XenoJoinRaffleBuiMsg>(OnXenoJoinRaffleBui);
                subs.Event<XenoLeaveRaffleBuiMsg>(OnXenoLeaveRaffleBui);
            });

        Subs.BuiEvents<XenoDevolveComponent>(XenoDevolveUIKey.Key,
            subs =>
            {
                subs.Event<XenoDevolveBuiMsg>(OnXenoDevolveBui);
            });

        Subs.CVar(_config, RMCCVars.RMCEvolutionPointsRequireOvipositorMinutes, v => _evolutionPointsRequireOvipositorAfter = TimeSpan.FromMinutes(v), true);
        Subs.CVar(_config, RMCCVars.RMCEvolutionPointsAccumulateBeforeMinutes, v => _evolutionAccumulatePointsBefore = TimeSpan.FromMinutes(v), true);
        Subs.CVar(_config, RMCCVars.RMCXenoEvolveSameCasteCooldownSeconds, v => _evolveSameCasteCooldown = TimeSpan.FromSeconds(v), true);
        Subs.CVar(_config, RMCCVars.RMCXenoEarlyEvoPointBoostBeforeMinutes, v => _earlyEvoBoostBefore = TimeSpan.FromMinutes(v), true);
        Subs.CVar(_config, RMCCVars.RMCXenoQueenRequirementGracePeriodMinutes, v => _queenRequirementGracePeriod = TimeSpan.FromMinutes(v), true);
        Subs.CVar(_config, RMCCVars.RMCXenoPrioritySlotFraction, v => _prioritySlotFraction = v, true);
    }

    private void OnXenoOpenDevolveAction(Entity<XenoDevolveComponent> xeno, ref XenoOpenDevolveActionEvent args)
    {
        if (args.Handled)
            return;

        if (!DamagedCheckPopup(xeno))
            return;

        if (!InterferenceCheckPopup(xeno))
            return;

        args.Handled = true;
        _ui.OpenUi(xeno.Owner, XenoDevolveUIKey.Key, xeno);
    }

    private void OnXenoEvolveMapInit(Entity<XenoEvolutionComponent> ent, ref MapInitEvent args)
    {
        _action.AddAction(ent, ref ent.Comp.Action, ent.Comp.ActionId);

        if (_net.IsClient)
            return;

        ent.Comp.MarinesLanded = MarinesHaveLanded();
    }

    private void OnXenoEvolveAction(Entity<XenoEvolutionComponent> xeno, ref XenoOpenEvolutionsActionEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        _ui.OpenUi(xeno.Owner, XenoEvolutionUIKey.Key, xeno);

        _ui.SetUiState(xeno.Owner, XenoEvolutionUIKey.Key, BuildEvolveState(xeno.Owner));
    }

    private void OnXenoEvolveBui(Entity<XenoEvolutionComponent> xeno, ref XenoEvolveBuiMsg args)
    {
        var actor = args.Actor;
        _ui.CloseUi(xeno.Owner, XenoEvolutionUIKey.Key, actor);

        if (_net.IsClient)
            return;

        if (ShouldRaffle(xeno, args.Choice))
        {
            TryEnterRaffle(xeno, args.Choice);
            return;
        }

        if (!CanEvolvePopup(xeno, args.Choice))
        {
            Log.Warning($"{ToPrettyString(actor)} sent an invalid evolution choice: {args.Choice}.");
            return;
        }

        if (!DamagedCheckPopup(xeno, false))
            return;

        if (!InterferenceCheckPopup(xeno, false))
            return;

        var time = _timing.CurTime;
        if (_prototypes.TryIndex(args.Choice, out var choice) &&
            choice.HasComponent<XenoEvolutionGranterComponent>(_compFactory) &&
            _xenoHive.GetHive(xeno.Owner) is { } hive &&
            hive.Comp.LastQueenDeath is { } lastQueenDeath &&
            time < lastQueenDeath + hive.Comp.NewQueenCooldown)
        {
            var left = lastQueenDeath + hive.Comp.NewQueenCooldown - time;
            var msg = Loc.GetString("rmc-xeno-evolution-cant-evolve-recent-queen-death-minutes",
                ("minutes", left.Minutes),
                ("seconds", left.Seconds));
            if (left.Minutes == 0)
            {
                msg = Loc.GetString("rmc-xeno-evolution-cant-evolve-recent-queen-death-seconds",
                    ("seconds", left.Seconds));
            }

            _popup.PopupEntity(msg, xeno, xeno, PopupType.MediumCaution);
            return;
        }

        var ev = new XenoEvolutionDoAfterEvent(args.Choice);
        var doAfter = new DoAfterArgs(EntityManager, xeno, xeno.Comp.EvolutionDelay, ev, xeno)
        {
            BreakOnRest = false,
        };

        if (xeno.Comp.EvolutionDelay > TimeSpan.Zero)
            _popup.PopupClient(Loc.GetString("cm-xeno-evolution-start"), xeno, xeno);

        if (_doAfter.TryStartDoAfter(doAfter))
        {
            _jitter.DoJitter(xeno, xeno.Comp.EvolutionDelay, true, 80, 8, true);

            var popupOthers = Loc.GetString("rmc-xeno-evolution-start-others", ("xeno", xeno));
            _popup.PopupEntity(popupOthers, xeno, Filter.PvsExcept(xeno), true, PopupType.Medium);

            var popupSelf = Loc.GetString("rmc-xeno-evolution-start-self");
            _popup.PopupEntity(popupSelf, xeno, xeno, PopupType.Medium);
        }
    }

    private void OnXenoStrainBui(Entity<XenoEvolutionComponent> xeno, ref XenoStrainBuiMsg args)
    {
        var actor = args.Actor;
        _ui.CloseUi(xeno.Owner, XenoEvolutionUIKey.Key, actor);

        if (_net.IsClient)
            return;

        if (!xeno.Comp.Strains.Contains(args.Choice))
        {
            Log.Warning($"{ToPrettyString(actor)} sent an invalid strain choice: {args.Choice}.");
            return;
        }

        if (!BanishedCheckPopup(xeno, false))
            return;

        if (!ContainedCheckPopup(xeno))
            return;

        if (!DamagedCheckPopup(xeno, false))
            return;

        var newXeno = TransferXeno(xeno, args.Choice);
        var ev = new NewXenoEvolvedEvent(xeno, newXeno, false);
        RaiseLocalEvent(newXeno, ref ev, true);

        _adminLog.Add(LogType.RMCEvolve, $"Xenonid {ToPrettyString(xeno)} chose strain {ToPrettyString(newXeno)}");

        Del(xeno.Owner);

        var afterEv = new AfterNewXenoEvolvedEvent();
        RaiseLocalEvent(newXeno, ref afterEv);
    }

    private void OnXenoDevolveBui(Entity<XenoDevolveComponent> xeno, ref XenoDevolveBuiMsg args)
    {
        _ui.CloseUi(xeno.Owner, XenoEvolutionUIKey.Key, xeno);
        TryDevolve(xeno, args.Choice);
    }

    private void OnXenoEvolveDoAfter(Entity<XenoEvolutionComponent> xeno, ref XenoEvolutionDoAfterEvent args)
    {
        if (_net.IsClient || args.Handled)
            return;

        var valid = !args.Cancelled &&
                    _mind.TryGetMind(xeno, out _, out _) &&
                    CanEvolvePopup(xeno, args.Choice, ignoreEvolvesTo: args.IgnoreEvolvesTo);

        if (!valid)
        {
            if (TryComp(xeno, out XenoRaffleCandidateComponent? interrupted) && interrupted.Evolving)
            {
                if (IsRaffleActive(xeno) && _mind.TryGetMind(xeno, out _, out _))
                    LoseRaffleWin((xeno.Owner, interrupted));
                else
                    ReleaseRaffleWin((xeno.Owner, interrupted));

                if (_xenoHive.GetHive(xeno.Owner) is { } candHive)
                    RefreshRaffleUi(candHive);
            }

            return;
        }

        args.Handled = true;

        var wonRaffle = TryComp(xeno, out XenoRaffleCandidateComponent? won) && won.Target.Id == args.Choice.Id;

        var raffleEvolve = won is { Evolving: true } && won.Target.Id == args.Choice.Id;

        var newXeno = TransferXeno(xeno, args.Choice);
        if (raffleEvolve)
            RemComp<XenoRaffleTicketsComponent>(newXeno);

        var ev = new NewXenoEvolvedEvent(xeno, newXeno, true);
        RaiseLocalEvent(newXeno, ref ev, true);

        _adminLog.Add(LogType.RMCEvolve, $"Xenonid {ToPrettyString(xeno)} evolved into {ToPrettyString(newXeno)}");

        Del(xeno.Owner);

        _popup.PopupEntity(Loc.GetString(wonRaffle ? "rmc-xeno-evolution-raffle-won" : "cm-xeno-evolution-end"), newXeno, newXeno);

        var afterEv = new AfterNewXenoEvolvedEvent();
        RaiseLocalEvent(newXeno, ref afterEv);
    }

    private void OnXenoEvolutionNewEvolved(Entity<XenoEvolutionComponent> xeno, ref NewXenoEvolvedEvent args)
    {
        TransferPoints((args.OldXeno, args.OldXeno), xeno, args.SubtractPoints);
        _jitter.DoJitter(xeno, xeno.Comp.EvolutionJitterDuration, true, 80, 8, true);
    }

    private void OnXenoEvolutionDevolved(Entity<XenoEvolutionComponent> xeno, ref XenoDevolvedEvent args)
    {
        TransferPoints(args.OldXeno, (xeno, xeno), false);
    }

    private void TransferPoints(Entity<XenoEvolutionComponent?> old, Entity<XenoEvolutionComponent> xeno, bool subtract)
    {
        if (!Resolve(old, ref old.Comp, false))
            return;

        xeno.Comp.Points = subtract ? FixedPoint2.Max(0, old.Comp.Points - old.Comp.Max) : old.Comp.Points;

        Dirty(xeno);
    }

    private void OnNewlyEvolvedPreventCollide(Entity<XenoNewlyEvolvedComponent> ent, ref PreventCollideEvent args)
    {
        if (ent.Comp.StopCollide.Contains(args.OtherEntity))
            args.Cancelled = true;
    }

    private void OnGranterEvolved(Entity<XenoEvolutionGranterComponent> ent, ref NewXenoEvolvedEvent args)
    {
        _xenoAnnounce.AnnounceSameHive(ent.Owner, Loc.GetString("rmc-new-queen"));
    }

    private void OnOvipositorChanged(ref XenoOvipositorChangedEvent ev)
    {
        RefreshAllEvolutionUis();
    }

    private void OnMarinesLandedChanged(ref MarinesLandedChangedEvent ev)
    {
        if (_net.IsClient)
            return;

        var xenos = EntityQueryEnumerator<XenoEvolutionComponent>();
        while (xenos.MoveNext(out var uid, out var comp))
        {
            if (comp.MarinesLanded != ev.Landed)
            {
                comp.MarinesLanded = ev.Landed;
                Dirty(uid, comp);
            }
        }

        RefreshAllEvolutionUis();
    }

    private void OnHiveQueenChanged(Entity<HiveComponent> ent, ref XenoHiveQueenChangedEvent ev)
    {
        RefreshRaffleUi(ent);
    }

    private void OnPrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        if (args.WasModified<EntityPrototype>())
            _prioritySlotCastes.Clear();
    }

    public bool ContainedCheckPopup(EntityUid xeno, bool doPopup = true)
    {
        if (!_container.IsEntityInContainer(xeno))
            return true;

        if (doPopup)
            _popup.PopupEntity(Loc.GetString("rmc-xeno-evolution-failed-bad-location"), xeno, xeno, PopupType.MediumCaution);

        return false;
    }

    public bool DamagedCheckPopup(EntityUid xeno, bool predicted = true, bool doPopup = true)
    {
        if (!TryComp(xeno, out DamageableComponent? damageable) ||
            damageable.TotalDamage <= 1)
            return true;

        if (predicted)
            _popup.PopupClient(Loc.GetString("rmc-xeno-evolution-cant-evolve-damaged"), xeno, xeno, PopupType.MediumCaution);
        else
            _popup.PopupEntity(Loc.GetString("rmc-xeno-evolution-cant-evolve-damaged"), xeno, xeno, PopupType.MediumCaution);

        return false;
    }

    private bool InterferenceCheckPopup(EntityUid xeno, bool predicted = true)
    {
        if (!HasComp<RMCHivemindInterferenceComponent>(xeno))
            return true;

        if (predicted)
            _popup.PopupClient("Our link to the hive is being suppressed...we should wait a bit.", xeno, xeno, PopupType.MediumCaution);
        else
            _popup.PopupEntity("Our link to the hive is being suppressed...we should wait a bit.", xeno, xeno, PopupType.MediumCaution);

        return false;
    }

    private bool BanishedCheckPopup(EntityUid xeno, bool predicted = true, bool doPopup = true)
    {
        if (!HasComp<XenoBanishComponent>(xeno))
            return true;

        if (!doPopup)
            return false;

        if (predicted)
            _popup.PopupClient(Loc.GetString("rmc-xeno-evolution-failed-banished"), xeno, xeno, PopupType.MediumCaution);
        else
            _popup.PopupEntity(Loc.GetString("rmc-xeno-evolution-failed-banished"), xeno, xeno, PopupType.MediumCaution);

        return false;
    }

    private bool CanEvolvePopup(Entity<XenoEvolutionComponent> xeno, EntProtoId newXeno, bool doPopup = true, bool ignoreEvolvesTo = false, List<XenoTierReservation>? reserved = null, bool ignoreFixable = false)
    {
        if (!BanishedCheckPopup(xeno, false, doPopup))
            return false;

        if (HasComp<XenoEvolutionLockedComponent>(xeno.Owner) ||
            _xenoHive.GetHive(xeno.Owner) is { Comp.EvolutionLocked: true } &&
            !(TryComp(xeno, out XenoComponent? xenoComp) && xenoComp.Tier == 0))
        {
            if (doPopup)
                _popup.PopupEntity("Our form is fixed. We will never change.", xeno, xeno, PopupType.MediumCaution);

            return false;
        }

        var isEarlyEvo = xeno.Comp.EarlyEvolvesTo.Contains(newXeno);
        if (!ignoreEvolvesTo &&
            !xeno.Comp.EvolvesTo.Contains(newXeno) && !xeno.Comp.EvolvesToWithoutPoints.Contains(newXeno) && !isEarlyEvo)
            return false;

        if (!xeno.Comp.EvolvesToWithoutPoints.Contains(newXeno) && xeno.Comp.Points < xeno.Comp.Max)
        {
            if (doPopup)
                _popup.PopupEntity(Loc.GetString("rmc-xeno-evolution-failed-not-enough-points"), xeno, xeno, PopupType.MediumCaution);
            return false;
        }

        if (isEarlyEvo && xeno.Comp.MarinesLanded)
        {
            if (doPopup)
                _popup.PopupEntity(Loc.GetString("rmc-xeno-evolution-failed-marines-dropped"), xeno, xeno, PopupType.MediumCaution);
            return false;
        }

        if (!_prototypes.TryIndex(newXeno, out var prototype))
            return true;

        if (!ignoreFixable && !ContainedCheckPopup(xeno, doPopup))
            return false;

        if (prototype.HasComponent<XenoEvolutionGranterComponent>(_compFactory))
        {
            if (HiveHasLivingQueen(xeno.Owner))
            {
                if (doPopup)
                    _popup.PopupEntity(Loc.GetString("rmc-xeno-evolution-failed-queen-exists"), xeno, xeno, PopupType.MediumCaution);
                return false;
            }

            var queenEvolvableAt = _xenoHive.GetHive(xeno.Owner) is { } hive
                ? hive.Comp.NewQueenAt ?? _gameTicker.RoundStartTimeSpan
                : _gameTicker.RoundStartTimeSpan;

            var graceLeft = queenEvolvableAt + _queenRequirementGracePeriod - _timing.CurTime;
            if (graceLeft > TimeSpan.Zero)
            {
                var allowedEv = new XenoEvolveQueenAllowedEvent(xeno.Owner);
                RaiseLocalEvent(ref allowedEv);
                if (!allowedEv.Allowed)
                {
                    if (doPopup)
                    {
                        var msg = Loc.GetString("rmc-xeno-evolution-failed-queen-requirement-minutes",
                            ("minutes", graceLeft.Minutes),
                            ("seconds", graceLeft.Seconds));
                        if (graceLeft.Minutes == 0)
                        {
                            msg = Loc.GetString("rmc-xeno-evolution-failed-queen-requirement-seconds",
                                ("seconds", graceLeft.Seconds));
                        }

                        _popup.PopupEntity(msg, xeno, xeno, PopupType.MediumCaution);
                    }

                    return false;
                }
            }
        }

        if (prototype.HasComponent<XenoEvolutionGranterComponent>(_compFactory) &&
            _xenoHive.GetHive(xeno.Owner) is { Comp.AllowQueenEvolution: false })
        {
            if (doPopup)
                _popup.PopupEntity("We have no Queen to answer to anymore. We cannot evolve into one.", xeno, xeno, PopupType.MediumCaution);
            return false;
        }

        // TODO RMC14 revive jelly when added should not bring back dead queens
        if (prototype.TryComp(out XenoEvolutionCappedComponent? capped, _compFactory) &&
            HasLiving<XenoEvolutionCappedComponent>(capped.Max, e => e.Comp.Id == capped.Id && _xenoHive.FromSameHive(xeno.Owner, e.Owner)))
        {
            if (doPopup)
                _popup.PopupEntity(Loc.GetString("cm-xeno-evolution-failed-already-have", ("prototype", prototype.Name)), xeno, xeno, PopupType.MediumCaution);

            return false;
        }

        if (!xeno.Comp.CanEvolveWithoutGranter && !HiveHasGranter(xeno.Owner) && !HiveAllowsNoQueenEvolution(xeno.Owner))
        {
            if (doPopup)
            {
                _popup.PopupEntity(
                    Loc.GetString("cm-xeno-evolution-failed-hive-shaken"),
                    xeno,
                    xeno,
                    PopupType.MediumCaution
                );
            }

            return false;
        }


        if (!ignoreFixable && TryComp<RestrictEvolveOffWeedsComponent>(xeno.Owner, out var comp))
        {
            var coordinates = _transform.GetMoverCoordinates(xeno).SnapToGrid(EntityManager);
            if (_transform.GetGrid(coordinates) is not { } gridUid ||
                !TryComp(gridUid, out MapGridComponent? grid))
            {
                return false;
            }

            if (!_xenoWeeds.IsOnWeeds((gridUid, grid), coordinates) && comp.RestrictTime > _gameTicker.RoundDuration())
            {
                _popup.PopupEntity(
                    Loc.GetString("rmc-xeno-evolution-failed-early-weeds"),
                    xeno,
                    xeno,
                    PopupType.MediumCaution
                );
                return false;
            }
        }

        prototype.TryComp(out XenoComponent? newXenoComp, _compFactory);
        if (newXenoComp != null &&
            newXenoComp.UnlockAt > _gameTicker.RoundDuration())
        {
            if (doPopup)
            {
                _popup.PopupEntity(
                    Loc.GetString("cm-xeno-evolution-failed-cannot-support"),
                    xeno,
                    xeno,
                    PopupType.MediumCaution
                );
            }

            return false;
        }

        if (newXenoComp != null &&
            !newXenoComp.BypassTierCount &&
            _xenoHive.GetHive(xeno.Owner) is { } oldHive &&
            !HasTierRoom(oldHive, newXeno, newXenoComp.Tier, reserved))
        {
            if (doPopup)
            {
                _popup.PopupEntity(
                    Loc.GetString("cm-xeno-evolution-failed-hive-full", ("tier", newXenoComp.Tier)),
                    xeno,
                    xeno,
                    PopupType.MediumCaution
                );
            }

            return false;
        }

        if (TryComp(xeno, out XenoRecentlyDevolvedComponent? recently) &&
            recently.Recent.TryGetValue(newXeno, out var at) &&
            at + _evolveSameCasteCooldown > _timing.CurTime)
        {
            var timeRemaining = at + _evolveSameCasteCooldown - _timing.CurTime;
            var msg = Loc.GetString("rmc-xeno-evolution-cant-evolve-caste-cooldown",
                ("minutes", timeRemaining.Minutes),
                ("seconds", timeRemaining.Seconds));

            if (doPopup)
                _popup.PopupEntity(msg, xeno, xeno, PopupType.MediumCaution);

            return false;
        }

        return true;
    }

    private bool CanEvolveAny(Entity<XenoEvolutionComponent> xeno)
    {
        if (xeno.Comp.Points >= xeno.Comp.Max &&
            (xeno.Comp.EvolvesTo.Count > 0 || (!xeno.Comp.MarinesLanded && xeno.Comp.EarlyEvolvesTo.Count > 0)))
            return true;

        foreach (var evolution in xeno.Comp.EvolvesToWithoutPoints)
        {
            if (CanEvolvePopup(xeno, evolution, false))
                return true;
        }

        return false;
    }

    public bool HasTierRoom(Entity<HiveComponent> hive, EntProtoId newXeno, int tier, List<XenoTierReservation>? reserved = null)
    {
        if (!_xenoHive.TryGetTierLimit((hive, hive.Comp), tier, out var limit))
            return true;

        var slotCount = hive.Comp.FreeSlots.ToDictionary();
        CountTierMembers(hive, tier, slotCount, out var existing, out var total);

        if (reserved != null)
        {
            foreach (var reservation in reserved)
            {
                if (reservation.Tier < tier || reservation.FromTier >= tier)
                    continue;

                if (slotCount.TryGetValue(reservation.Target, out var free) && free > 0)
                    slotCount[reservation.Target] = free - 1;
                else
                    existing++;
            }
        }

        if (total != 0 && existing / (float) total >= limit && (!slotCount.ContainsKey(newXeno) || slotCount[newXeno] <= 0))
            return false;

        return true;
    }

    private void CountTierMembers(Entity<HiveComponent> hive, int tier, Dictionary<EntProtoId, int> slotCount, out int existing, out int total)
    {
        existing = 0;
        total = hive.Comp.BurrowedLarva;

        var current = EntityQueryEnumerator<XenoComponent, HiveMemberComponent>();
        while (current.MoveNext(out var uid, out var existingComp, out var member))
        {
            if (_mobState.IsDead(uid))
                continue;

            if (member.Hive != hive.Owner || !existingComp.CountedInSlots)
                continue;

            total++;

            if (existingComp.Tier < tier)
                continue;

            if (slotCount.ContainsKey(existingComp.Role.Id) && slotCount[existingComp.Role.Id] > 0)
                slotCount[existingComp.Role.Id] -= 1;
            else
                existing++;
        }
    }

    private XenoHiveRaffleComponent EnsureHiveRaffle(EntityUid hive)
    {
        if (_net.IsClient)
            return CompOrNull<XenoHiveRaffleComponent>(hive) ?? new XenoHiveRaffleComponent();

        return EnsureComp<XenoHiveRaffleComponent>(hive);
    }

    private void OnRaffleCandidateMobStateChanged(Entity<XenoRaffleCandidateComponent> ent, ref MobStateChangedEvent args)
    {
        if (_net.IsClient || args.NewMobState != MobState.Dead)
            return;

        LeaveRaffle(ent.Owner);
    }

    private void OnXenoJoinRaffleBui(Entity<XenoEvolutionComponent> xeno, ref XenoJoinRaffleBuiMsg args)
    {
        if (_net.IsClient)
            return;

        TryEnterRaffle(xeno, args.Choice);
    }

    private bool TryEnterRaffle(Entity<XenoEvolutionComponent> xeno, EntProtoId target)
    {
        if (!_prototypes.TryIndex(target, out var proto) ||
            !proto.TryComp(out XenoComponent? targetXeno, _compFactory))
        {
            return false;
        }

        if (_xenoHive.GetHive(xeno.Owner) is not { } hive)
            return false;

        var raffle = EnsureHiveRaffle(hive);
        if (!CanRaffleFor(xeno, raffle, target, targetXeno.Tier, out var leapfrog))
            return false;

        if (TryComp(xeno, out XenoRaffleCandidateComponent? existing))
        {
            if (existing.Evolving)
            {
                _popup.PopupEntity("We are already evolving.", xeno, xeno, PopupType.MediumCaution);
                return false;
            }

            if (existing.Tier != targetXeno.Tier)
            {
                existing.GraceUntil = null;
                existing.Skipped = false;
                existing.Bumped = false;
            }
        }

        var cand = EnsureComp<XenoRaffleCandidateComponent>(xeno);
        cand.Target = target;
        cand.Tier = targetXeno.Tier;
        cand.Leapfrog = leapfrog;

        cand.RaffleCost = leapfrog ? ComputeLeapfrogCost(xeno, target) : FixedPoint2.Zero;
        cand.RaffleProgress = FixedPoint2.Min(xeno.Comp.Points, cand.RaffleCost);

        Dirty(xeno, cand);

        _popup.PopupEntity(Loc.GetString("rmc-xeno-evolution-raffle-entered", ("caste", proto.Name)), xeno, xeno);
        RefreshRaffleUi(hive);
        return true;
    }

    private bool CanRaffleFor(Entity<XenoEvolutionComponent> xeno, XenoHiveRaffleComponent raffle, EntProtoId target, int targetTier, out bool leapfrog, bool held = false)
    {
        leapfrog = false;
        if (!raffle.RaffleTiers.TryGetValue(targetTier, out var phaseAEnabled))
            return false;

        if (IsDirectEvolution(xeno, target))
            return true;

        var phaseAOpen = phaseAEnabled && (held || !raffle.PhaseAClosedTiers.Contains(targetTier));
        var currentTier = CompOrNull<XenoComponent>(xeno)?.Tier ?? 0;
        if (!phaseAOpen || currentTier >= targetTier || !IsInEvolutionLine(xeno, target))
            return false;

        leapfrog = true;
        return true;
    }

    private bool TryCarryRaffleEntry(EntityUid oldXeno, XenoRaffleCandidateComponent old, EntityUid newXeno)
    {
        if (!TryComp(newXeno, out XenoEvolutionComponent? evolution) ||
            _xenoHive.GetHive(newXeno) is not { } hive)
        {
            return false;
        }

        var xeno = new Entity<XenoEvolutionComponent>(newXeno, evolution);
        var held = old.Bumped || old.GraceUntil != null;
        if (!CanRaffleFor(xeno, EnsureHiveRaffle(hive), old.Target, old.Tier, out var leapfrog, held))
            return false;

        var cand = EnsureComp<XenoRaffleCandidateComponent>(newXeno);
        cand.Target = old.Target;
        cand.Tier = old.Tier;
        cand.Leapfrog = leapfrog;
        cand.RaffleCost = leapfrog ? ComputeLeapfrogCost(xeno, old.Target) : FixedPoint2.Zero;
        cand.Bumped = held;

        var progress = old.Leapfrog
            ? old.RaffleProgress - FixedPoint2.Max(FixedPoint2.Zero, old.RaffleCost - cand.RaffleCost)
            : CompOrNull<XenoEvolutionComponent>(oldXeno)?.Points ?? FixedPoint2.Zero;
        cand.RaffleProgress = FixedPoint2.Clamp(progress, FixedPoint2.Zero, cand.RaffleCost);
        Dirty(newXeno, cand);
        return true;
    }

    private bool ShouldRaffle(Entity<XenoEvolutionComponent> xeno, EntProtoId target, RaffleHiveSnapshot? snapshot = null)
    {
        if (!_prototypes.TryIndex(target, out var proto) ||
            !proto.TryComp(out XenoComponent? targetXeno, _compFactory) ||
            _xenoHive.GetHive(xeno.Owner) is not { } hive)
        {
            return false;
        }

        var raffle = snapshot?.Raffle ?? EnsureHiveRaffle(hive);
        if (!raffle.RaffleTiers.TryGetValue(targetXeno.Tier, out var phaseAEnabled))
            return false;

        if (phaseAEnabled && !raffle.PhaseAClosedTiers.Contains(targetXeno.Tier))
            return true;

        if (targetXeno.BypassTierCount)
            return false;

        if (snapshot == null)
            return HasRaffleQueue(hive, targetXeno.Tier, xeno) || !HasTierRoom(hive, target, targetXeno.Tier);

        var queued = snapshot.Queued.GetValueOrDefault(targetXeno.Tier);
        if (TryComp(xeno, out XenoRaffleCandidateComponent? self) &&
            self.Tier == targetXeno.Tier &&
            CountsInQueue(xeno, self))
        {
            queued--;
        }

        if (queued > 0)
            return true;

        if (!snapshot.TierRoom.TryGetValue(target.Id, out var room))
        {
            room = HasTierRoom(hive, target, targetXeno.Tier);
            snapshot.TierRoom[target.Id] = room;
        }

        return !room;
    }

    private bool HasRaffleQueue(EntityUid hive, int tier, EntityUid except)
    {
        var query = EntityQueryEnumerator<XenoRaffleCandidateComponent, HiveMemberComponent>();
        while (query.MoveNext(out var uid, out var cand, out var member))
        {
            if (uid != except && member.Hive == hive && cand.Tier == tier && CountsInQueue(uid, cand))
                return true;
        }

        return false;
    }

    private bool IsRaffleActive(EntityUid xeno)
    {
        return HasComp<ActorComponent>(xeno);
    }

    private bool CountsInQueue(EntityUid uid, XenoRaffleCandidateComponent cand)
    {
        return cand.Evolving || cand.GraceUntil != null || IsRaffleActive(uid);
    }

    private void OnXenoLeaveRaffleBui(Entity<XenoEvolutionComponent> xeno, ref XenoLeaveRaffleBuiMsg args)
    {
        if (_net.IsClient)
            return;

        if (TryComp(xeno, out XenoRaffleCandidateComponent? cand) && cand.Evolving)
        {
            _popup.PopupEntity("We are already evolving.", xeno, xeno, PopupType.MediumCaution);
            return;
        }

        LeaveRaffle(xeno.Owner);
    }

    private void LeaveRaffle(EntityUid xeno)
    {
        if (!RemComp<XenoRaffleCandidateComponent>(xeno))
            return;

        if (_xenoHive.GetHive(xeno) is { } hive)
            RefreshRaffleUi(hive);
    }

    private static bool IsDirectEvolution(Entity<XenoEvolutionComponent> xeno, EntProtoId target)
    {
        return xeno.Comp.EvolvesTo.Contains(target) ||
               xeno.Comp.EvolvesToWithoutPoints.Contains(target) ||
               !xeno.Comp.MarinesLanded && xeno.Comp.EarlyEvolvesTo.Contains(target);
    }

    private bool IsInEvolutionLine(Entity<XenoEvolutionComponent> xeno, EntProtoId target)
    {
        var early = !xeno.Comp.MarinesLanded;
        var visited = new HashSet<string>();
        var pending = new Queue<EntProtoId>();

        void Enqueue(XenoEvolutionComponent evolution)
        {
            foreach (var next in evolution.EvolvesTo)
                pending.Enqueue(next);

            if (!early)
                return;

            foreach (var next in evolution.EarlyEvolvesTo)
                pending.Enqueue(next);
        }

        Enqueue(xeno.Comp);
        while (pending.TryDequeue(out var current))
        {
            if (current.Id == target.Id)
                return true;

            if (!visited.Add(current.Id))
                continue;

            if (_prototypes.TryIndex(current, out var proto) &&
                proto.TryComp(out XenoEvolutionComponent? evolution, _compFactory))
            {
                Enqueue(evolution);
            }
        }

        return false;
    }

    private FixedPoint2 ComputeLeapfrogCost(Entity<XenoEvolutionComponent> xeno, EntProtoId target)
    {
        var cost = xeno.Comp.Max;
        var currentTier = CompOrNull<XenoComponent>(xeno)?.Tier ?? 0;
        var visited = new HashSet<string>();
        var current = target;
        while (visited.Add(current.Id) &&
               _prototypes.TryIndex(current, out var proto) &&
               proto.TryComp(out XenoDevolveComponent? devolve, _compFactory) &&
               devolve.DevolvesTo.Length > 0)
        {
            var next = devolve.DevolvesTo[0];
            if (!_prototypes.TryIndex(next, out var nextProto) ||
                !nextProto.TryComp(out XenoComponent? nextXeno, _compFactory) ||
                nextXeno.Tier <= currentTier)
            {
                break;
            }

            if (nextProto.TryComp(out XenoEvolutionComponent? nextEvo, _compFactory))
                cost += nextEvo.Max;

            current = next;
        }

        return cost;
    }

    private void ResolveRaffles()
    {
        var capHives = EntityQueryEnumerator<HiveComponent>();
        while (capHives.MoveNext(out var capHiveUid, out var capHive))
        {
            UpdatePrioritySlotCap((capHiveUid, capHive));
        }

        var byHive = new Dictionary<EntityUid, List<Entity<XenoRaffleCandidateComponent>>>();

        var query = EntityQueryEnumerator<XenoRaffleCandidateComponent>();
        while (query.MoveNext(out var uid, out var cand))
        {
            if (_mobState.IsDead(uid) ||
                _xenoHive.GetHive(uid) is not { } candHive)
            {
                LeaveRaffle(uid);
                continue;
            }

            byHive.GetOrNew(candHive.Owner).Add((uid, cand));
        }

        var changedHives = new HashSet<EntityUid>();
        var drawKeys = new Dictionary<EntityUid, double>();
        foreach (var (hiveUid, candidates) in byHive)
        {
            if (!HasComp<HiveComponent>(hiveUid))
                continue;

            var raffle = EnsureHiveRaffle(hiveUid);
            var changed = false;

            drawKeys.Clear();
            foreach (var cand in candidates)
            {
                drawKeys[cand.Owner] = Math.Pow(_random.NextDouble(), 1.0 / GetRaffleTickets(cand.Owner));
            }

            candidates.Sort((a, b) =>
            {
                var priority = GetRafflePriority(a.Comp).CompareTo(GetRafflePriority(b.Comp));
                return priority != 0 ? priority : drawKeys[b.Owner].CompareTo(drawKeys[a.Owner]);
            });

            var reserved = new List<XenoTierReservation>();
            var wonTiers = new HashSet<int>();
            var assignedTiers = new HashSet<int>();
            var resolved = new HashSet<EntityUid>();

            foreach (var cand in candidates)
            {
                if (GetRafflePriority(cand.Comp) > 1)
                    continue;

                resolved.Add(cand.Owner);
                changed |= ResolveRaffleCandidate(cand, reserved, wonTiers, assignedTiers);
            }

            var priorityLeft = GetPrioritySlotsLeft(hiveUid, raffle, candidates);
            foreach (var cand in candidates)
            {
                if (resolved.Contains(cand.Owner) ||
                    !priorityLeft.TryGetValue(cand.Comp.Target, out var left) ||
                    left <= 0)
                {
                    continue;
                }

                resolved.Add(cand.Owner);
                changed |= ResolveRaffleCandidate(cand, reserved, wonTiers, assignedTiers);

                if (cand.Comp.Evolving || cand.Comp.GraceUntil != null)
                    priorityLeft[cand.Comp.Target] = left - 1;
            }

            foreach (var cand in candidates)
            {
                if (resolved.Contains(cand.Owner))
                    continue;

                changed |= ResolveRaffleCandidate(cand, reserved, wonTiers, assignedTiers);
            }

            foreach (var tier in assignedTiers)
            {
                if (raffle.RaffleTiers.ContainsKey(tier) && raffle.PhaseAClosedTiers.Add(tier))
                {
                    Dirty(hiveUid, raffle);
                    changed = true;
                }
            }

            foreach (var cand in candidates)
            {
                if (cand.Comp.Evolving || !HasComp<XenoRaffleCandidateComponent>(cand))
                    continue;

                if (cand.Comp.GraceUntil == null &&
                    assignedTiers.Contains(cand.Comp.Tier) &&
                    IsRaffleActive(cand.Owner))
                {
                    AddDrawLost(cand.Owner);
                }

                if (cand.Comp.Leapfrog &&
                    cand.Comp.GraceUntil == null &&
                    !cand.Comp.Bumped &&
                    raffle.PhaseAClosedTiers.Contains(cand.Comp.Tier))
                {
                    _popup.PopupEntity(Loc.GetString("rmc-xeno-evolution-raffle-left-closed"), cand.Owner, cand.Owner, PopupType.MediumCaution);
                    RemComp<XenoRaffleCandidateComponent>(cand);
                    changed = true;
                    continue;
                }

                if (cand.Comp.Skipped && wonTiers.Contains(cand.Comp.Tier))
                {
                    cand.Comp.Skipped = false;
                    Dirty(cand);
                }
            }

            if (changed)
                changedHives.Add(hiveUid);
        }

        var hives = EntityQueryEnumerator<HiveComponent>();
        while (hives.MoveNext(out var hiveUid, out var hiveComp))
        {
            RefreshRaffleUi((hiveUid, hiveComp), onlyIfTiersChanged: !changedHives.Contains(hiveUid));
        }
    }

    private int GetRaffleTickets(EntityUid xeno)
    {
        if (!TryComp(xeno, out XenoRaffleTicketsComponent? tickets) ||
            !_mind.TryGetMind(xeno, out var mindId, out _) ||
            tickets.Mind != mindId)
        {
            return 1;
        }

        return 1 + Math.Max(0, tickets.DrawsLost);
    }

    private void AddDrawLost(EntityUid xeno)
    {
        if (!_mind.TryGetMind(xeno, out var mindId, out _))
            return;

        var tickets = EnsureComp<XenoRaffleTicketsComponent>(xeno);
        if (tickets.Mind != mindId)
        {
            tickets.Mind = mindId;
            tickets.DrawsLost = 0;
        }

        tickets.DrawsLost++;
    }

    private void CarryRaffleTickets(EntityUid oldXeno, EntityUid newXeno)
    {
        if (!TryComp(oldXeno, out XenoRaffleTicketsComponent? old))
            return;

        var tickets = EnsureComp<XenoRaffleTicketsComponent>(newXeno);
        tickets.Mind = old.Mind;
        tickets.DrawsLost = old.DrawsLost;
    }

    private bool ResolveRaffleCandidate(
        Entity<XenoRaffleCandidateComponent> cand,
        List<XenoTierReservation> reserved,
        HashSet<int> wonTiers,
        HashSet<int> assignedTiers)
    {
        var wasEvolving = cand.Comp.Evolving;
        var hadGrace = cand.Comp.GraceUntil != null;
        var changed = TryResolveCandidate(cand, reserved);

        if (!wasEvolving && cand.Comp.Evolving)
        {
            wonTiers.Add(cand.Comp.Tier);
            assignedTiers.Add(cand.Comp.Tier);
        }
        else if (!hadGrace && cand.Comp.GraceUntil != null)
        {
            assignedTiers.Add(cand.Comp.Tier);
        }

        return changed;
    }

    private Dictionary<EntProtoId, int> GetPrioritySlotsLeft(
        EntityUid hive,
        XenoHiveRaffleComponent raffle,
        List<Entity<XenoRaffleCandidateComponent>> candidates)
    {
        var left = new Dictionary<EntProtoId, int>(raffle.PrioritySlots);
        if (left.Count == 0)
            return left;

        var roles = new Dictionary<string, EntProtoId>();
        foreach (var caste in left.Keys)
        {
            if (_prototypes.TryIndex(caste, out var proto) &&
                proto.TryComp(out XenoComponent? casteXeno, _compFactory))
            {
                roles[casteXeno.Role.Id] = caste;
            }
        }

        var xenos = EntityQueryEnumerator<XenoComponent, HiveMemberComponent>();
        while (xenos.MoveNext(out var uid, out var xeno, out var member))
        {
            if (member.Hive != hive || _mobState.IsDead(uid))
                continue;

            if (roles.TryGetValue(xeno.Role.Id, out var caste))
                left[caste]--;
        }

        foreach (var cand in candidates)
        {
            if ((cand.Comp.Evolving || cand.Comp.GraceUntil != null) &&
                left.TryGetValue(cand.Comp.Target, out var count))
            {
                left[cand.Comp.Target] = count - 1;
            }
        }

        return left;
    }

    private XenoHiveRaffleComponent UpdatePrioritySlotCap(Entity<HiveComponent> hive)
    {
        var raffle = EnsureHiveRaffle(hive);
        if (_net.IsClient)
            return raffle;

        var cap = 0;
        if (_xenoHive.TryGetTierLimit((hive, hive.Comp), raffle.PrioritySlotTier, out var limit))
        {
            CountTierMembers(hive, raffle.PrioritySlotTier, hive.Comp.FreeSlots.ToDictionary(), out _, out var total);
            var slots = (int) Math.Ceiling((limit * total).Double());
            cap = (int) Math.Floor(slots * _prioritySlotFraction);
        }

        var used = raffle.PrioritySlots.Values.Sum();
        if (cap == raffle.PrioritySlotCap && used <= cap)
            return raffle;

        raffle.PrioritySlotCap = cap;
        while (used > cap)
        {
            var largest = raffle.PrioritySlots.MaxBy(kv => kv.Value).Key;
            if (--raffle.PrioritySlots[largest] <= 0)
                raffle.PrioritySlots.Remove(largest);

            used--;
        }

        Dirty(hive, raffle);
        return raffle;
    }

    public IReadOnlyList<EntProtoId> GetPrioritySlotCastes(int tier)
    {
        if (_prioritySlotCastes.TryGetValue(tier, out var cached))
            return cached;

        var castes = new HashSet<EntProtoId>();
        foreach (var proto in _prototypes.EnumeratePrototypes<EntityPrototype>())
        {
            if (proto.Abstract || !proto.TryComp(out XenoEvolutionComponent? evolution, _compFactory))
                continue;

            foreach (var target in evolution.EvolvesTo)
            {
                if (_prototypes.TryIndex(target, out var targetProto) &&
                    targetProto.TryComp(out XenoComponent? targetXeno, _compFactory) &&
                    targetXeno.Tier == tier &&
                    !targetXeno.BypassTierCount)
                {
                    castes.Add(target);
                }
            }
        }

        var sorted = castes.OrderBy(c => _prototypes.Index(c).Name).ToList();
        _prioritySlotCastes[tier] = sorted;
        return sorted;
    }

    public bool TryChangePrioritySlots(Entity<HiveComponent> hive, EntProtoId caste, int change)
    {
        if (_net.IsClient)
            return false;

        var raffle = UpdatePrioritySlotCap(hive);
        if (!GetPrioritySlotCastes(raffle.PrioritySlotTier).Contains(caste))
            return false;

        var next = raffle.PrioritySlots.GetValueOrDefault(caste) + change;
        if (next < 0)
            return false;

        if (change > 0 && raffle.PrioritySlots.Values.Sum() + change > raffle.PrioritySlotCap)
            return false;

        if (next == 0)
            raffle.PrioritySlots.Remove(caste);
        else
            raffle.PrioritySlots[caste] = next;

        Dirty(hive, raffle);
        return true;
    }

    public void OpenPrioritySlotsUi(EntityUid user)
    {
        if (_net.IsClient || _xenoHive.GetHive(user) is not { } hive)
            return;

        UpdatePrioritySlotCap(hive);
        _ui.OpenUi(user, XenoPrioritySlotsUIKey.Key, user);
        _ui.SetUiState(user, XenoPrioritySlotsUIKey.Key, new XenoPrioritySlotsBuiState(BuildRaffleSnapshot(hive).Candidates));
    }

    private static int GetRafflePriority(XenoRaffleCandidateComponent cand)
    {
        if (cand.Evolving)
            return 0;

        if (cand.GraceUntil != null)
            return 1;

        if (cand.Bumped)
            return 2;

        return cand.Skipped ? 4 : 3;
    }

    private bool TryResolveCandidate(
        Entity<XenoRaffleCandidateComponent> cand,
        List<XenoTierReservation> reserved)
    {
        if (!TryComp(cand.Owner, out XenoEvolutionComponent? evo))
            return false;

        var tier = cand.Comp.Tier;
        var reservation = new XenoTierReservation(cand.Comp.Target, tier, CompOrNull<XenoComponent>(cand)?.Tier ?? 0);

        if (cand.Comp.Evolving)
        {
            reserved.Add(reservation);
            return false;
        }

        if (!IsRaffleActive(cand.Owner))
        {
            if (cand.Comp.GraceUntil == null)
                return false;

            ReleaseRaffleWin(cand);
            return true;
        }

        var stillValid = cand.Comp.Leapfrog
            ? IsInEvolutionLine((cand.Owner, evo), cand.Comp.Target)
            : IsDirectEvolution((cand.Owner, evo), cand.Comp.Target);

        if (!stillValid)
        {
            _popup.PopupEntity(Loc.GetString("rmc-xeno-evolution-raffle-out-of-line"), cand.Owner, cand.Owner, PopupType.MediumCaution);
            RemComp<XenoRaffleCandidateComponent>(cand);
            return true;
        }

        if (!CanEvolvePopup((cand.Owner, evo), cand.Comp.Target, false, ignoreEvolvesTo: cand.Comp.Leapfrog, reserved: reserved, ignoreFixable: true))
        {
            return LoseGraceIfHeld(cand);
        }

        if (cand.Comp.Leapfrog && cand.Comp.RaffleProgress < cand.Comp.RaffleCost)
            return LoseGraceIfHeld(cand);

        var reason = GetUnmetGraceRequirement((cand.Owner, evo));
        if (reason == null)
        {
            if (_actionBlocker.CanInteract(cand.Owner, null) && StartRaffleEvolve(cand, (cand.Owner, evo)))
            {
                reserved.Add(reservation);
                return true;
            }

            if (cand.Comp.GraceUntil == null)
                return false;
        }

        if (cand.Comp.Skipped)
            return false;

        var now = _timing.CurTime;
        if (cand.Comp.GraceUntil is { } until)
        {
            var healing = reason == RaffleGraceHealth && UpdateGraceHealing(cand, now);
            if (now < until || healing)
            {
                reserved.Add(reservation);
                return false;
            }

            _popup.PopupEntity(Loc.GetString("rmc-xeno-evolution-raffle-missed"), cand.Owner, cand.Owner, PopupType.MediumCaution);
            cand.Comp.GraceUntil = null;
            cand.Comp.Skipped = true;
            Dirty(cand);
            return true;
        }

        if (reason == null)
            return false;

        cand.Comp.GraceUntil = now + _raffleGracePeriod;
        cand.Comp.Bumped = false;
        cand.Comp.GraceDamage = CompOrNull<DamageableComponent>(cand)?.TotalDamage ?? FixedPoint2.Zero;
        cand.Comp.GraceHealedAt = null;
        Dirty(cand);
        reserved.Add(reservation);
        var graceMsg = Loc.GetString(reason, ("seconds", (int)_raffleGracePeriod.TotalSeconds));
        _popup.PopupEntity(graceMsg, cand.Owner, cand.Owner, PopupType.LargeCaution);
        AnnounceRaffleWin(cand, evo, graceMsg);
        return true;
    }

    private bool StartRaffleEvolve(Entity<XenoRaffleCandidateComponent> cand, Entity<XenoEvolutionComponent> evo)
    {
        var ev = new XenoEvolutionDoAfterEvent(cand.Comp.Target)
        {
            IgnoreEvolvesTo = cand.Comp.Leapfrog,
        };
        var doAfter = new DoAfterArgs(EntityManager, cand.Owner, evo.Comp.EvolutionDelay, ev, cand.Owner)
        {
            BreakOnRest = false,
        };

        if (!_doAfter.TryStartDoAfter(doAfter))
            return false;

        var announced = cand.Comp.GraceUntil != null;
        cand.Comp.Evolving = true;
        cand.Comp.GraceUntil = null;
        cand.Comp.Bumped = false;
        Dirty(cand);

        _jitter.DoJitter(cand.Owner, evo.Comp.EvolutionDelay, true, 80, 8, true);
        _popup.PopupEntity(Loc.GetString("rmc-xeno-evolution-start-others", ("xeno", cand.Owner)), cand.Owner, Filter.PvsExcept(cand.Owner), true, PopupType.Medium);
        _popup.PopupEntity(Loc.GetString("rmc-xeno-evolution-start-self"), cand.Owner, cand.Owner, PopupType.Medium);
        if (!announced)
            AnnounceRaffleWin(cand, evo.Comp, "We begin to evolve.");

        return true;
    }

    private void AnnounceRaffleWin(Entity<XenoRaffleCandidateComponent> cand, XenoEvolutionComponent evo, string detail)
    {
        var caste = _prototypes.Index(cand.Comp.Target).Name;
        AnnounceToCandidate(cand, $"The hive has chosen us to become a {caste}! {detail}", evo.RaffleWonSound);
    }

    private void AnnounceToCandidate(EntityUid xeno, string message, SoundSpecifier? sound = null)
    {
        _xenoAnnounce.Announce(default, Filter.Entities(xeno), message, _xenoAnnounce.WrapHive(message), sound, includeGhosts: false);
    }

    private bool LoseGraceIfHeld(Entity<XenoRaffleCandidateComponent> cand)
    {
        if (cand.Comp.GraceUntil == null)
            return false;

        LoseRaffleWin(cand);
        return true;
    }

    private void LoseRaffleWin(Entity<XenoRaffleCandidateComponent> cand)
    {
        cand.Comp.GraceUntil = null;
        cand.Comp.Evolving = false;
        cand.Comp.Skipped = false;
        cand.Comp.Bumped = true;
        Dirty(cand);

        var caste = _prototypes.Index(cand.Comp.Target).Name;
        AnnounceToCandidate(cand, $"We have lost the {caste} slot the hive chose us for. We remain in the raffle & will be first in line when the next one opens.");
    }

    private void ReleaseRaffleWin(Entity<XenoRaffleCandidateComponent> cand)
    {
        cand.Comp.GraceUntil = null;
        cand.Comp.Evolving = false;
        cand.Comp.Skipped = true;
        cand.Comp.Bumped = false;
        Dirty(cand);
    }

    private bool UpdateGraceHealing(Entity<XenoRaffleCandidateComponent> cand, TimeSpan now)
    {
        var damage = CompOrNull<DamageableComponent>(cand)?.TotalDamage ?? FixedPoint2.Zero;
        if (damage < cand.Comp.GraceDamage)
        {
            cand.Comp.GraceDamage = damage;
            cand.Comp.GraceHealedAt = now;
            return true;
        }

        if (damage > cand.Comp.GraceDamage)
        {
            cand.Comp.GraceDamage = damage;
            return false;
        }

        return cand.Comp.GraceHealedAt is { } healedAt && now < healedAt + _raffleHealingStall;
    }

    private string? GetUnmetGraceRequirement(Entity<XenoEvolutionComponent> xeno)
    {
        if (TryComp(xeno, out DamageableComponent? damageable) && damageable.TotalDamage > 1)
            return RaffleGraceHealth;

        if (_container.IsEntityInContainer(xeno))
            return "rmc-xeno-evolution-raffle-grace-location";

        if (TryComp<RestrictEvolveOffWeedsComponent>(xeno.Owner, out var restrict))
        {
            var coordinates = _transform.GetMoverCoordinates(xeno.Owner).SnapToGrid(EntityManager);
            if (_transform.GetGrid(coordinates) is not { } gridUid ||
                !TryComp(gridUid, out MapGridComponent? grid))
            {
                return "rmc-xeno-evolution-raffle-grace-weeds";
            }

            if (!_xenoWeeds.IsOnWeeds((gridUid, grid), coordinates) && restrict.RestrictTime > _gameTicker.RoundDuration())
                return "rmc-xeno-evolution-raffle-grace-weeds";
        }

        return null;
    }

    private XenoEvolveBuiState BuildEvolveState(EntityUid xeno, RaffleHiveSnapshot? snapshot = null)
    {
        var raffleGated = new HashSet<string>();
        var leapfrogTargets = new List<string>();
        var openRaffleTiers = new HashSet<int>();

        if (_xenoHive.GetHive(xeno) is not { } hive ||
            !TryComp(xeno, out XenoEvolutionComponent? evoComp))
        {
            return new XenoEvolveBuiState(LackingOvipositor(xeno), new Dictionary<string, int>(), raffleGated, leapfrogTargets, openRaffleTiers, new Dictionary<int, XenoRaffleTierInfo>());
        }

        snapshot ??= BuildRaffleSnapshot(hive);

        var xenoEnt = new Entity<XenoEvolutionComponent>(xeno, evoComp);
        var raffle = snapshot.Raffle;
        var currentTier = CompOrNull<XenoComponent>(xeno)?.Tier ?? 0;

        foreach (var target in evoComp.EvolvesTo)
        {
            if (ShouldRaffle(xenoEnt, target, snapshot))
                raffleGated.Add(target.Id);
        }

        foreach (var target in evoComp.EarlyEvolvesTo)
        {
            if (ShouldRaffle(xenoEnt, target, snapshot))
                raffleGated.Add(target.Id);
        }

        foreach (var (tier, phaseAEnabled) in raffle.RaffleTiers)
        {
            var phaseAOpen = phaseAEnabled && !raffle.PhaseAClosedTiers.Contains(tier);
            if (!phaseAOpen)
                continue;

            openRaffleTiers.Add(tier);

            if (currentTier < tier &&
                raffle.LeapfrogTargets.TryGetValue(tier, out var targets))
            {
                foreach (var target in targets)
                {
                    if (IsInEvolutionLine(xenoEnt, target))
                        leapfrogTargets.Add(target.Id);
                }
            }
        }

        return new XenoEvolveBuiState(LackingOvipositor(xeno), snapshot.Candidates, raffleGated, leapfrogTargets, openRaffleTiers, snapshot.Tiers);
    }

    private RaffleHiveSnapshot BuildRaffleSnapshot(Entity<HiveComponent> hive)
    {
        var snapshot = new RaffleHiveSnapshot(EnsureHiveRaffle(hive));
        var held = new Dictionary<int, int>();
        var waiting = new Dictionary<int, int>();

        var query = EntityQueryEnumerator<XenoRaffleCandidateComponent, HiveMemberComponent>();
        while (query.MoveNext(out var uid, out var cand, out var member))
        {
            if (member.Hive != hive.Owner || !CountsInQueue(uid, cand))
                continue;

            snapshot.Queued[cand.Tier] = snapshot.Queued.GetValueOrDefault(cand.Tier) + 1;
            snapshot.Candidates[cand.Target.Id] = snapshot.Candidates.GetValueOrDefault(cand.Target.Id) + 1;

            if (cand.Evolving || cand.GraceUntil != null)
            {
                held[cand.Tier] = held.GetValueOrDefault(cand.Tier) + 1;
                continue;
            }

            waiting[cand.Tier] = waiting.GetValueOrDefault(cand.Tier) + 1;
        }

        foreach (var tier in snapshot.Raffle.RaffleTiers.Keys)
        {
            var used = held.GetValueOrDefault(tier);
            var max = -1;
            if (_xenoHive.TryGetTierLimit((hive, hive.Comp), tier, out var limit))
            {
                CountTierMembers(hive, tier, hive.Comp.FreeSlots.ToDictionary(), out var existing, out var total);
                used += existing;
                max = (int) Math.Ceiling((limit * total).Double());
            }

            snapshot.Tiers[tier] = new XenoRaffleTierInfo(used, max, waiting.GetValueOrDefault(tier));
        }

        return snapshot;
    }

    private void RefreshAllEvolutionUis()
    {
        if (_net.IsClient)
            return;

        var snapshots = new Dictionary<EntityUid, RaffleHiveSnapshot>();
        var xenos = EntityQueryEnumerator<ActorComponent, XenoEvolutionComponent>();
        while (xenos.MoveNext(out var uid, out _, out _))
        {
            if (!_ui.IsUiOpen(uid, XenoEvolutionUIKey.Key))
                continue;

            RaffleHiveSnapshot? snapshot = null;
            if (_xenoHive.GetHive(uid) is { } hive && !snapshots.TryGetValue(hive.Owner, out snapshot))
            {
                snapshot = BuildRaffleSnapshot(hive);
                snapshots[hive.Owner] = snapshot;
            }

            _ui.SetUiState(uid, XenoEvolutionUIKey.Key, BuildEvolveState(uid, snapshot));
        }
    }

    private void RefreshRaffleUi(Entity<HiveComponent> hive, bool onlyIfTiersChanged = false)
    {
        if (_net.IsClient)
            return;

        RaffleHiveSnapshot? snapshot = null;
        var xenos = EntityQueryEnumerator<ActorComponent, HiveMemberComponent>();
        while (xenos.MoveNext(out var uid, out _, out var member))
        {
            if (member.Hive != hive.Owner)
                continue;

            var evolutionOpen = HasComp<XenoEvolutionComponent>(uid) && _ui.IsUiOpen(uid, XenoEvolutionUIKey.Key);
            var priorityOpen = _ui.IsUiOpen(uid, XenoPrioritySlotsUIKey.Key);
            if (!evolutionOpen && !priorityOpen)
                continue;

            if (snapshot == null)
            {
                snapshot = BuildRaffleSnapshot(hive);
                var unchanged = TiersEqual(snapshot.Raffle.LastSentTiers, snapshot.Tiers);
                snapshot.Raffle.LastSentTiers = snapshot.Tiers;
                if (onlyIfTiersChanged && unchanged)
                    return;
            }

            if (priorityOpen)
                _ui.SetUiState(uid, XenoPrioritySlotsUIKey.Key, new XenoPrioritySlotsBuiState(snapshot.Candidates));

            if (evolutionOpen)
                _ui.SetUiState(uid, XenoEvolutionUIKey.Key, BuildEvolveState(uid, snapshot));
        }
    }

    private static bool TiersEqual(Dictionary<int, XenoRaffleTierInfo> a, Dictionary<int, XenoRaffleTierInfo> b)
    {
        if (a.Count != b.Count)
            return false;

        foreach (var (tier, info) in a)
        {
            if (!b.TryGetValue(tier, out var other) || other != info)
                return false;
        }

        return true;
    }

    private sealed class RaffleHiveSnapshot(XenoHiveRaffleComponent raffle)
    {
        public readonly XenoHiveRaffleComponent Raffle = raffle;
        public readonly Dictionary<string, int> Candidates = new();
        public readonly Dictionary<int, int> Queued = new();
        public readonly Dictionary<int, XenoRaffleTierInfo> Tiers = new();
        public readonly Dictionary<string, bool> TierRoom = new();
    }

    // TODO RMC14 make this a property of the hive component
    // TODO RMC14 per-hive
    public int GetLiving<T>(Predicate<Entity<T>>? predicate = null) where T : IComponent
    {
        var total = 0;
        var query = EntityQueryEnumerator<T>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (_mobStateQuery.TryComp(uid, out var mobState) &&
                _mobState.IsDead(uid, mobState))
            {
                continue;
            }

            if (predicate != null && !predicate((uid, comp)))
                continue;

            total++;
        }

        return total;
    }

    // TODO RMC14 make this a property of the hive component
    // TODO RMC14 per-hive
    public bool HasLiving<T>(int count, Predicate<Entity<T>>? predicate = null) where T : IComponent
    {
        if (count <= 0)
            return true;

        var total = 0;
        var query = EntityQueryEnumerator<T>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (_mobStateQuery.TryComp(uid, out var mobState) &&
                _mobState.IsDead(uid, mobState))
            {
                continue;
            }

            if (predicate != null && !predicate((uid, comp)))
                continue;

            total++;

            if (total >= count)
                return true;
        }

        return false;
    }

    public FixedPoint2 AddPointsCapped(Entity<XenoEvolutionComponent?> evolution, FixedPoint2 points)
    {
        if (!Resolve(evolution, ref evolution.Comp, false))
            return FixedPoint2.Zero;

        var oldPoints = evolution.Comp.Points;
        evolution.Comp.Points += FixedPoint2.Min(evolution.Comp.Max, points);
        Dirty(evolution);

        return evolution.Comp.Points - oldPoints;
    }

    public void SetPoints(Entity<XenoEvolutionComponent> evolution, FixedPoint2 points)
    {
        evolution.Comp.Points = points;
        Dirty(evolution);
    }

    public bool NeedsOvipositor()
    {
        return _gameTicker.RoundDuration() > _evolutionPointsRequireOvipositorAfter;
    }

    public bool HasOvipositor()
    {
        return HasLiving<XenoEvolutionGranterComponent>(1, e => HasComp<XenoAttachedOvipositorComponent>(e));
    }

    public bool HasOvipositor(EntityUid hive)
    {
        return HasLiving<XenoEvolutionGranterComponent>(1,
            e => HasComp<XenoAttachedOvipositorComponent>(e) && _xenoHive.IsMember(e.Owner, hive));
    }

    public bool LackingOvipositor(EntityUid xeno)
    {
        return NeedsOvipositor() && !HiveAllowsNoQueenEvolution(xeno) && !HiveHasOvipositor(xeno);
    }

    private bool MarinesHaveLanded()
    {
        var query = EntityQueryEnumerator<ActiveGameRuleComponent, CMDistressSignalRuleComponent>();
        while (query.MoveNext(out _, out var distress))
        {
            return distress.MarinesLanded;
        }

        return false;
    }

    private bool HiveHasGranter(EntityUid xeno)
    {
        if (_xenoHive.GetHive(xeno) is not { } hive)
            return false;

        return HasLiving<XenoEvolutionGranterComponent>(1, e => _xenoHive.IsMember(e.Owner, hive.Owner));
    }

    private bool HiveHasOvipositor(EntityUid xeno)
    {
        return _xenoHive.GetHive(xeno) is { } hive && HasOvipositor(hive.Owner);
    }

    private bool HiveAllowsNoQueenEvolution(EntityUid xeno)
    {
        return _xenoHive.GetHive(xeno) is { } hive && hive.Comp.AllowNoQueenEvolution;
    }

    private bool HiveHasLivingQueen(EntityUid xeno)
    {
        if (_xenoHive.GetHive(xeno) is not { } hive)
            return false;

        var queen = hive.Comp.CurrentQueen;
        if (queen == null || TerminatingOrDeleted(queen.Value))
            return false;

        return !_mobState.IsDead(queen.Value);
    }

    private EntityUid TransferXeno(EntityUid xeno, EntProtoId proto)
    {
        var coordinates = _transform.GetMoverCoordinates(xeno);
        var newXeno = SpawnAttachedTo(proto, coordinates);
        _xenoHive.SetSameHive(xeno, newXeno);

        RemComp<CanBeLarvaQueuedComponent>(xeno);

        if (_mind.TryGetMind(xeno, out var mindId, out _))
        {
            _mind.TransferTo(mindId, newXeno);
            _mind.UnVisit(mindId);
        }

        if (TryComp(xeno, out XenoRaffleCandidateComponent? candidate))
        {
            if (candidate.Target.Id != proto.Id && !TryCarryRaffleEntry(xeno, candidate, newXeno))
                _popup.PopupEntity(Loc.GetString("rmc-xeno-evolution-raffle-left-changed"), newXeno, newXeno, PopupType.MediumCaution);

            LeaveRaffle(xeno);
        }

        CarryRaffleTickets(xeno, newXeno);

        foreach (var held in _hands.EnumerateHeld(xeno))
        {
            _hands.TryDrop(xeno, held);
        }

        // TODO RMC14 this is a hack because climbing on a newly created entity does not work properly for the client
        var comp = EnsureComp<XenoNewlyEvolvedComponent>(newXeno);

        _doors.Clear();
        _entityLookup.GetEntitiesIntersecting(xeno, _doors);
        foreach (var id in _doors)
        {
            if (HasComp<DoorComponent>(id) || HasComp<AirlockComponent>(id))
                comp.StopCollide.Add(id);
        }

        var newRecently = EnsureComp<XenoRecentlyDevolvedComponent>(newXeno);
        if (TryComp(xeno, out XenoRecentlyDevolvedComponent? oldRecently))
        {
            foreach (var (id, time) in oldRecently.Recent)
            {
                newRecently.Recent[id] = time;
            }
        }

        if (Prototype(xeno)?.ID is { } oldId)
            newRecently.Recent[oldId] = _timing.CurTime;

        _iffTag.TransferTag(xeno, newXeno);
        var followers = EntityQueryEnumerator<FollowerComponent>();
        while (followers.MoveNext(out var uid, out var follower))
        {
            if (follower.Following == xeno)
            {
                _follower.StartFollowingEntity(uid, newXeno);
            }
        }

        return newXeno;
    }

    private void TryDevolve(Entity<XenoDevolveComponent> xeno, EntProtoId to, bool damagedCheck = true)
    {
        if (!BanishedCheckPopup(xeno))
            return;

        if (HasComp<XenoEvolutionLockedComponent>(xeno) ||
            _xenoHive.GetHive(xeno.Owner) is { Comp.EvolutionLocked: true })
        {
            _popup.PopupClient("Our form is fixed. We will never change.", xeno, xeno, PopupType.MediumCaution);
            return;
        }

        if (damagedCheck && !DamagedCheckPopup(xeno))
            return;

        if (!InterferenceCheckPopup(xeno))
            return;

        if (Devolve(xeno, to) is { } newXeno && _net.IsServer)
            _popup.PopupEntity(Loc.GetString("rmc-xeno-evolution-devolve", ("xeno", newXeno)), newXeno, newXeno, PopupType.LargeCaution);
    }

    public EntityUid? Devolve(Entity<XenoDevolveComponent> xeno, EntProtoId to)
    {
        if (_net.IsClient ||
            !xeno.Comp.DevolvesTo.Contains(to))
        {
            return null;
        }

        return DevolveInto(xeno, to);
    }

    /// Devolves a xeno into any prototype, without checking its <see cref="XenoDevolveComponent.DevolvesTo"/>.
    public EntityUid DevolveInto(EntityUid xeno, EntProtoId to)
    {
        var newXeno = TransferXeno(xeno, to);
        var ev = new XenoDevolvedEvent(xeno, newXeno);
        RaiseLocalEvent(newXeno, ref ev, true);

        _adminLog.Add(LogType.RMCDevolve, $"Xenonid {ToPrettyString(xeno)} devolved into {ToPrettyString(newXeno)}");

        Del(xeno);

        var afterEv = new AfterNewXenoEvolvedEvent();
        RaiseLocalEvent(newXeno, ref afterEv);

        return newXeno;
    }

    public override void Update(float frameTime)
    {
        var newly = EntityQueryEnumerator<XenoNewlyEvolvedComponent>();
        while (newly.MoveNext(out var uid, out var comp))
        {
            if (comp.TriedClimb)
            {
                _intersecting.Clear();
                _entityLookup.GetEntitiesIntersecting(uid, _intersecting);
                for (var i = comp.StopCollide.Count - 1; i >= 0; i--)
                {
                    var colliding = comp.StopCollide[i];
                    if (!_intersecting.Contains(colliding))
                        comp.StopCollide.RemoveAt(i);
                }

                if (comp.StopCollide.Count == 0)
                    RemCompDeferred<XenoNewlyEvolvedComponent>(uid);

                continue;
            }

            comp.TriedClimb = true;
            if (TryComp(uid, out ClimbingComponent? climbing))
            {
                _climbable.Clear();
                _entityLookup.GetEntitiesIntersecting(uid, _climbable);

                foreach (var intersecting in _climbable)
                {
                    if (HasComp<ClimbableComponent>(intersecting))
                    {
                        _climb.ForciblySetClimbing(uid, intersecting);
                        Dirty(uid, climbing);
                        break;
                    }
                }
            }
        }

        if (_net.IsClient)
            return;

        var time = _timing.CurTime;
        var roundDuration = _gameTicker.RoundDuration();
        var needsOvipositor = NeedsOvipositor();
        if (needsOvipositor)
        {
            var granters = EntityQueryEnumerator<XenoEvolutionGranterComponent>();
            while (granters.MoveNext(out var uid, out var granter))
            {
                if (granter.GotOvipositorPopup)
                    continue;

                granter.GotOvipositorPopup = true;
                Dirty(uid, granter);

                _popup.PopupEntity("It is time to settle down and let your children grow.",
                    uid,
                    uid,
                    PopupType.LargeCaution
                );

                _xenoHive.AnnounceNeedsOvipositorToSameHive(uid);
            }
        }

        var evoBonus = FixedPoint2.Zero;
        var bonuses = EntityQueryEnumerator<EvolutionBonusComponent>();
        while (bonuses.MoveNext(out var comp))
        {
            evoBonus += comp.Amount;
        }

        FixedPoint2? evoOverride = null;
        var overrides = EntityQueryEnumerator<EvolutionOverrideComponent>();
        while (overrides.MoveNext(out var comp))
        {
            evoOverride = comp.Amount;
        }

        var evolution = EntityQueryEnumerator<XenoEvolutionComponent>();
        while (evolution.MoveNext(out var uid, out var comp))
        {
            if (comp.Max == FixedPoint2.Zero)
                continue;

            if (time < comp.LastPointsAt + TimeSpan.FromSeconds(1))
                continue;

            comp.LastPointsAt = time;
            Dirty(uid, comp);

            if (!comp.GotPopup && CanEvolveAny((uid, comp)))
            {
                comp.GotPopup = true;
                Dirty(uid, comp);

                _popup.PopupEntity(Loc.GetString("cm-xeno-evolution-ready"), uid, uid, PopupType.Large);
                _audio.PlayEntity(comp.EvolutionReadySound, uid, uid);
                continue;
            }
            var hive = _xenoHive.GetHive(uid);
            var points = hive?.Comp.EvolutionPointsPerSecond ??
                         (_earlyEvoBoostBefore > _gameTicker.RoundDuration() ? comp.EarlyPointsPerSecond : comp.PointsPerSecond);
            var gain = evoOverride ?? points + evoBonus;
            var lacksGranter = needsOvipositor &&
                               comp.RequiresGranter &&
                               hive?.Comp.AllowNoQueenEvolution != true &&
                               !HiveHasOvipositor(uid);

            if (TryComp(uid, out XenoRaffleCandidateComponent? raffleCand) &&
                raffleCand.Leapfrog &&
                raffleCand.RaffleProgress < raffleCand.RaffleCost &&
                !lacksGranter)
            {
                raffleCand.RaffleProgress = FixedPoint2.Min(raffleCand.RaffleCost, raffleCand.RaffleProgress + gain);
                Dirty(uid, raffleCand);
            }

            if (comp.Points < comp.Max || roundDuration < _evolutionAccumulatePointsBefore)
            {
                if (lacksGranter)
                    continue;

                SetPoints((uid, comp), comp.Points + gain);
            }
            else if (comp.Points > comp.Max)
            {
                SetPoints((uid, comp), FixedPoint2.Max(comp.Points - gain, comp.Max));
            }
        }

        if (time < _nextRaffleResolve)
            return;

        _nextRaffleResolve = time + _raffleResolveInterval;
        ResolveRaffles();
    }
}

public readonly record struct XenoTierReservation(EntProtoId Target, int Tier, int FromTier);

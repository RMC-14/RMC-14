using Content.Shared._RMC14.Areas;
using Content.Shared._RMC14.Hands;
using Content.Shared._RMC14.Xenonids.Announce;
using Content.Shared._RMC14.Xenonids.Hive;
using Content.Shared._RMC14.Xenonids.Parasite;
using Content.Shared.DoAfter;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._RMC14.Xenonids.Construction.ResinHole;

public abstract partial class SharedXenoResinHoleSystem : EntitySystem
{
    [Dependency] protected SharedAppearanceSystem _appearanceSystem = default!;
    [Dependency] protected MobStateSystem _mobState = default!;
    [Dependency] protected RMCHandsSystem _rmcHands = default!;
    [Dependency] protected SharedXenoHiveSystem _hive = default!;
    [Dependency] protected INetManager _net = default!;
    [Dependency] protected SharedPopupSystem _popup = default!;
    [Dependency] protected SharedDoAfterSystem _doAfter = default!;
    [Dependency] private AreaSystem _areas = default!;
    [Dependency] private SharedXenoAnnounceSystem _announce = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<XenoResinHoleComponent, InteractUsingEvent>(OnPlaceParasiteInXenoResinHole);
        SubscribeLocalEvent<XenoResinHoleComponent, ActivateInWorldEvent>(OnActivateInWorldResinHole);

        SubscribeLocalEvent<XenoResinHoleComponent, XenoResinHoleActivationEvent>(OnResinHoleActivation);
        SubscribeLocalEvent<XenoResinHoleComponent, GettingAttackedAttemptEvent>(OnXenoResinHoleAttacked);
    }

    private void OnXenoResinHoleAttacked(Entity<XenoResinHoleComponent> resinHole, ref GettingAttackedAttemptEvent args)
    {
        if (_hive.FromSameHive(args.Attacker, resinHole.Owner) && resinHole.Comp.TrapPrototype != null)
            args.Cancelled = true;
    }

    protected bool CanPlaceInHole(EntityUid uid, Entity<XenoResinHoleComponent> resinHole, EntityUid user)
    {
        if (!HasComp<XenoParasiteComponent>(uid) ||
            _mobState.IsDead(uid))
        {
            return false;
        }

        if (resinHole.Comp.TrapPrototype is not null)
        {
            _popup.PopupEntity(Loc.GetString("cm-xeno-construction-resin-hole-full"), resinHole, user);
            return false;
        }

        if (!_rmcHands.IsPickupByAllowed(uid, user) && user != uid)
            return false;

        if (!HasComp<ParasiteAIComponent>(uid) && user != uid)
        {
            _popup.PopupEntity(Loc.GetString("rmc-xeno-egg-awake-child", ("parasite", uid)), user, user, PopupType.SmallCaution);
            return false;
        }

        return true;
    }
    private void OnPlaceParasiteInXenoResinHole(Entity<XenoResinHoleComponent> resinHole, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;

        if (_net.IsClient)
            return;

        if (!CanPlaceInHole(args.Used, resinHole, args.User))
            return;

        var ev = new XenoPlaceParasiteInHoleDoAfterEvent();
        var doAfterArgs = new DoAfterArgs(EntityManager, args.User, resinHole.Comp.AddParasiteDelay, ev, resinHole, resinHole, args.Used)
        {
            BreakOnDropItem = true,
            BreakOnMove = true,
            BreakOnHandChange = true,
        };
        _doAfter.TryStartDoAfter(doAfterArgs);
        _popup.PopupEntity(Loc.GetString("rmc-xeno-construction-resin-hole-filling-parasite"), resinHole, args.User);

    }

    private void OnActivateInWorldResinHole(Entity<XenoResinHoleComponent> resinHole, ref ActivateInWorldEvent args)
    {
        if (!HasComp<XenoParasiteComponent>(args.User))
            return;

        args.Handled = true;

        if (_mobState.IsDead(args.User))
            return;

        if (_net.IsClient)
            return;

        if (resinHole.Comp.TrapPrototype != null)
            return;

        var ev = new XenoPlaceParasiteInHoleDoAfterEvent();
        var doAfterArgs = new DoAfterArgs(EntityManager, args.User, (HasComp<ParasiteAIComponent>(args.User) ? TimeSpan.Zero : resinHole.Comp.AddParasiteDelay), ev, resinHole, resinHole, args.User)
        {
            BreakOnDropItem = true,
            BreakOnMove = true,
            BreakOnHandChange = true,
        };
        _doAfter.TryStartDoAfter(doAfterArgs);
        _popup.PopupEntity(Loc.GetString("rmc-xeno-construction-resin-hole-enter-parasite", ("parasite", args.User)), resinHole);
    }

    private void OnResinHoleActivation(Entity<XenoResinHoleComponent> ent, ref XenoResinHoleActivationEvent args)
    {
        var locationName = "Unknown";

        if (_areas.TryGetArea(ent, out _, out var areaProto))
            locationName = areaProto.Name;

        var msg = Loc.GetString(args.message, ("location", locationName), ("type", GetTrapTypeName(ent)));
        _announce.AnnounceSameHive(ent.Owner, msg, color: ent.Comp.MessageColor, useHiveAsSource: true);
    }

    protected void SetTrapType(Entity<XenoResinHoleComponent> resinHole, string? newTrapPrototype, bool changeDestructionName = true)
    {
        resinHole.Comp.TrapPrototype = newTrapPrototype;
        if (changeDestructionName && TryComp(resinHole.Owner, out XenoAnnounceStructureDestructionComponent? structureDestructionComp))
        {
            structureDestructionComp.StructureName = GetTrapTypeName(resinHole);
        }
        Dirty(resinHole);
    }

    public string GetTrapTypeName(Entity<XenoResinHoleComponent> resinHole)
    {
        switch (resinHole.Comp.TrapPrototype)
        {
            case XenoResinHoleComponent.ParasitePrototype:
                return Loc.GetString("rmc-xeno-construction-resin-hole-parasite-name");
            case XenoResinHoleComponent.AcidGasPrototype:
            case XenoResinHoleComponent.NeuroGasPrototype:
                return Loc.GetString("rmc-xeno-construction-resin-hole-gas-name");
            case XenoResinHoleComponent.WeakAcidPrototype:
            case XenoResinHoleComponent.AcidPrototype:
            case XenoResinHoleComponent.StrongAcidPrototype:
                return Loc.GetString("rmc-xeno-construction-resin-hole-acid-name");
            default:
                return Loc.GetString("rmc-xeno-construction-resin-hole-empty-name");
        }
    }
}

[Serializable, NetSerializable]
public sealed partial class XenoResinHoleActivationEvent : EntityEventArgs
{
    public LocId message;

    public XenoResinHoleActivationEvent(LocId msg)
    {
        message = msg;
    }
}

[Serializable, NetSerializable]
public sealed partial class XenoPlaceParasiteInHoleDoAfterEvent : SimpleDoAfterEvent;

[Serializable, NetSerializable]
public sealed partial class XenoPlaceFluidInHoleDoAfterEvent : SimpleDoAfterEvent;

[Serializable, NetSerializable]
public sealed partial class XenoPlaceResinHoleDestroyWeedSourceDoAfterEvent : SimpleDoAfterEvent
{
    public EntProtoId ResinHolePrototype;
    public int PlasmaCost;

    public XenoPlaceResinHoleDestroyWeedSourceDoAfterEvent(EntProtoId resinHolePrototype, int plasmaCost)
    {
        ResinHolePrototype = resinHolePrototype;
        PlasmaCost = plasmaCost;
    }
}

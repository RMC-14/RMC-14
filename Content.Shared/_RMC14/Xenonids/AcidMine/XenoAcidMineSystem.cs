using System.Numerics;
using Content.Shared._RMC14.Actions;
using Content.Shared._RMC14.Xenonids.Hive;
using Content.Shared._RMC14.Xenonids.Plasma;
using Content.Shared.Actions;
using Content.Shared.Interaction;
using Content.Shared.Physics;
using Content.Shared.Popups;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Utility;

namespace Content.Shared._RMC14.Xenonids.AcidMine;

public sealed partial class XenoAcidMineSystem : EntitySystem
{
    [Dependency] private INetManager _net = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedRMCActionsSystem _rmcActions = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedXenoHiveSystem _hive = default!;
    [Dependency] private XenoPlasmaSystem _xenoPlasma = default!;
    [Dependency] private SharedActionsSystem _actions = default!;

    // Trying a different LOS check to see if it feels better.
    private static readonly Vector2[] LineOfSightOffsets =
    {
        new(0.5f, 0.5f),   // centre
        new(0.2f, 0.2f),   // bottom-left
        new(0.8f, 0.2f),   // bottom-right
        new(0.2f, 0.8f),   // top-left
        new(0.8f, 0.8f),   // top-right
    };

    public static IReadOnlyList<Vector2> TileLineOfSightOffsets => LineOfSightOffsets;

    public override void Initialize()
    {
        SubscribeLocalEvent<XenoAcidMineComponent, XenoAcidMineActionEvent>(OnXenoAcidMineAction);
    }

    private void OnXenoAcidMineAction(Entity<XenoAcidMineComponent> xeno, ref XenoAcidMineActionEvent args)
    {
        if (args.Handled)
            return;

        var targetMap = _transform.ToMapCoordinates(args.Target);
        if (!IsInRange(xeno, targetMap))
        {
            _popup.PopupClient(Loc.GetString("rmc-xeno-acid-mine-range-fail"), xeno, xeno);
            return;
        }

        if (!HasLineOfSight(xeno, targetMap))
        {
            _popup.PopupClient(Loc.GetString("rmc-xeno-acid-mine-see-fail"), xeno, xeno);
            return;
        }

        if (!_xenoPlasma.TryRemovePlasmaPopup(xeno.Owner, xeno.Comp.PlasmaCost))
            return;

        if (!_rmcActions.TryUseAction(args))
            return;

        args.Handled = true;

        var popupSelf = Loc.GetString("rmc-xeno-acid-mine-self");
        var popupOthers = Loc.GetString("rmc-xeno-acid-mine-others");
        _popup.PopupPredicted(popupSelf, popupOthers, xeno, xeno);

        if (_net.IsClient)
            return;

        var protoId = xeno.Comp.Empowered ? xeno.Comp.EmpoweredBlastProto : xeno.Comp.BlastProto;
        var center = args.Target.Position.Floored() + Vector2.One / 2;
        var alreadyHit = new HashSet<EntityUid>();

        for (var x = -1; x <= 1; x++)
        {
            for (var y = -1; y <= 1; y++)
            {
                var blastUid = SpawnAttachedTo(protoId, new EntityCoordinates(args.Target.EntityId, center + new Vector2(x, y)));
                var blast = EnsureComp<XenoAcidBlastComponent>(blastUid);
                if (x != 0 || y != 0)
                    blast.ExplosionSound = null;
                blast.Attached = xeno.Owner;
                blast.AlreadyHit = alreadyHit;
                Dirty(blastUid, blast);
                _hive.SetSameHive(xeno.Owner, blastUid);
            }
        }
        UnEmpowerAcidMine(xeno);
        Dirty(xeno);
    }

    public bool IsInRange(Entity<XenoAcidMineComponent> xeno, MapCoordinates target)
    {
        return IsTileInRange(xeno, target, xeno.Comp.Range);
    }

    public bool IsTileInRange(EntityUid user, MapCoordinates target, float range)
    {
        var origin = _transform.GetMapCoordinates(user);
        var tileCenter = (Vector2) target.Position.Floored() + new Vector2(0.5f, 0.5f);
        return (tileCenter - origin.Position).LengthSquared() <= range * range;
    }

    public bool HasLineOfSight(Entity<XenoAcidMineComponent> xeno, MapCoordinates target)
    {
        var origin = _transform.GetMapCoordinates(xeno.Owner);
        var tileBase = (Vector2) target.Position.Floored();
        foreach (var offset in LineOfSightOffsets)
        {
            var point = new MapCoordinates(tileBase + offset, target.MapId);
            if (_interaction.InRangeUnobstructed(origin, point, xeno.Comp.Range, CollisionGroup.InteractImpassable,
                    e => e == xeno.Owner || !Transform(e).Anchored))
            {
                return true;
            }
        }

        return false;
    }

    public void UnEmpowerAcidMine(Entity<XenoAcidMineComponent> xeno)
    {
        xeno.Comp.Empowered = false;
        Dirty(xeno);
        // Reset action icon
        foreach (var action in _actions.GetActions(xeno.Owner))
        {
            if (_actions.GetEvent(action) is XenoAcidMineActionEvent)
                _actions.SetIcon(action.AsNullable(), xeno.Comp.ActionIcon);
        }
    }

    public void EmpowerAcidMine(Entity<XenoAcidMineComponent> xeno)
    {
        xeno.Comp.Empowered = true;
        Dirty(xeno);

        foreach (var action in _actions.GetActions(xeno.Owner))
        {
            if (_actions.GetEvent(action) is XenoAcidMineActionEvent)
                _actions.SetIcon(action.AsNullable(), xeno.Comp.ActionIconEmpowered);
        }
    }
}

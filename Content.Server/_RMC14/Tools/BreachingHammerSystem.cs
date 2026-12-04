using Content.Server.Damage.Systems;
using Content.Server.Construction.Components;
using Content.Shared._RMC14.Tools;
using Content.Shared.Damage;
using Content.Shared.DoAfter;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Tag;
using Robust.Shared.Prototypes;
using Content.Server.Destructible;
using Content.Shared.Popups;
using Content.Server.Administration.Logs;
using Content.Shared.Database;
using Content.Shared.Whitelist;

namespace Content.Server._RMC14.Tools;

public sealed class BreachingHammerSystem : EntitySystem
{

    [Dependency] private readonly IAdminLogManager _adminLog = default!;
    [Dependency] private readonly SharedDoAfterSystem _doAfter = default!;
    [Dependency] private readonly SharedPopupSystem _popup = default!;
    [Dependency] private readonly EntityWhitelistSystem _whitelist = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<BreachingHammerComponent, AfterInteractEvent>(OnBreachingHammerAfterInteract);
        SubscribeLocalEvent<BreachingHammerComponent, BreachingHammerDoAfterEvent>(OnBreachingHammerDoAfter);
    }

    private void OnBreachingHammerAfterInteract(Entity<BreachingHammerComponent> hammer, ref AfterInteractEvent args)
    {
        if (args.Handled ||
            !args.CanReach ||
            args.Target is not { } target ||
            !_whitelist.IsWhitelistPassOrNull(hammer.Comp.UserWhitelist, args.User) ||
            !TryGetBreachResult(hammer, target, out var delay, out _))
        {
            return;
        }

        args.Handled = true;

        var ev = new BreachingHammerDoAfterEvent();
        var doAfter = new DoAfterArgs(EntityManager, args.User, delay, ev, hammer, target, hammer)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true,
            CancelDuplicate = true,
            DuplicateCondition = DuplicateConditions.SameTool,
        };

        if (_doAfter.TryStartDoAfter(doAfter))
            _popup.PopupEntity(Loc.GetString(hammer.Comp.StartPopup, ("target", target)), target, args.User);

    }

    private void OnBreachingHammerDoAfter(Entity<BreachingHammerComponent> hammer, ref BreachingHammerDoAfterEvent args)
    {
        if (args.Cancelled ||
            args.Handled ||
            args.Target is not { } target ||
            EntityManager.IsQueuedForDeletion(target) ||
            !TryGetBreachResult(hammer, target, out _, out var result))
        {
            return;
        }

        args.Handled = true;

        _adminLog.Add(LogType.Construction,
            LogImpact.Low,
            $"{ToPrettyString(args.User):user} breached {ToPrettyString(target):target} with {ToPrettyString(hammer):hammer}");

        Spawn(result, Transform(target).Coordinates);
        QueueDel(target);
    }

    private bool TryGetBreachResult(
        Entity<BreachingHammerComponent> hammer,
        EntityUid target,
        out TimeSpan delay,
        out EntProtoId result)
    {
        delay = default;
        result = default;

        if (!HasComp<DestructibleComponent>(target) ||
            !TryComp(target, out ConstructionComponent? construction) ||
            construction.Graph != hammer.Comp.Graph.Id)
        {
            return false;
        }

        if (construction.Node == hammer.Comp.GirderNode)
        {
            delay = hammer.Comp.GirderDoAfterTime;
            result = hammer.Comp.GirderResult;
            return true;
        }

        if (construction.Node == hammer.Comp.ReinforcedWallNode)
        {
            delay = hammer.Comp.ReinforcedDoAfterTime;
            result = hammer.Comp.ReinforcedWallResult;
            return true;
        }

        if (construction.Node != hammer.Comp.WallNode)
            return false;

        delay = hammer.Comp.WallDoAfterTime;
        result = hammer.Comp.WallResult;
        return true;
    }
}

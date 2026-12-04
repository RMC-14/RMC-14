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


namespace Content.Server._RMC14.Tools;

public sealed class BreachingHammerSystem : EntitySystem
{
    private static readonly ProtoId<TagPrototype> WallTag = "Wall";

    [Dependency] private readonly IAdminLogManager _adminLog = default!;
    [Dependency] private readonly SharedDoAfterSystem _doAfter = default!;
    [Dependency] private readonly TagSystem _tags = default!;
    [Dependency] private readonly SharedPopupSystem _popup = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<BreachingHammerComponent, AfterInteractEvent>(Breaching);
        SubscribeLocalEvent<BreachingHammerComponent, BreachingHammerDoAfterEvent>(OnBreachingHammerDoAfter);
    }

    private void Breaching(Entity<BreachingHammerComponent> hammer, ref AfterInteractEvent args)
    {
        // Basic null, reach, handled, and indestructible check
        if (args.Target is not { } target ||
            !args.CanReach ||
            args.Handled ||
            !TryComp<DestructibleComponent>(target, out _))
        {
            return;
        }

        // Only these theses can be breached + Walls
        if (MetaData(target).EntityPrototype?.ID == "CMGirder" ||
            MetaData(target).EntityPrototype?.ID == "CMGirderReinforced" ||
            _tags.HasTag(target, WallTag))
        {
            args.Handled = true;

            _popup.PopupEntity(Loc.GetString("breaching-hammer-start", ("target", target)), target);

            // Decider for doAfter time
            var girder = TryComp<ConstructionComponent>(target, out var constructionWallGirder) && constructionWallGirder.Node == "girder";
            var reinforced = TryComp<ConstructionComponent>(target, out var constructionWallReinforced) && constructionWallReinforced.Node == "reinforcedWall";
            var doAfterTime = girder ? hammer.Comp.GirderDoAfterTime : (reinforced ? hammer.Comp.ReinforcedDoAfterTime : hammer.Comp.WallDoAfterTime);
            var doAfter = new DoAfterArgs(EntityManager, args.User, doAfterTime, new BreachingHammerDoAfterEvent(), hammer.Owner, target: target, used: hammer.Owner)
            {
                BreakOnMove = true,
                BreakOnDamage = true,
                NeedHand = true,
                CancelDuplicate = true,
                DuplicateCondition = DuplicateConditions.SameTool,
            };
            _doAfter.TryStartDoAfter(doAfter);
        }
        return;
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

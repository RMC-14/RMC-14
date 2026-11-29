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

namespace Content.Server._RMC14.Tools;

public sealed class BreachingHammerSystem : EntitySystem
{
    private static readonly ProtoId<TagPrototype> WallTag = "Wall";

    [Dependency] private readonly SharedDoAfterSystem _doAfter = default!;
    [Dependency] private readonly TagSystem _tags = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<BreachingHammerComponent, AfterInteractEvent>(Breaching);
        SubscribeLocalEvent<BreachingHammerComponent, BreachingHammerDoAfterEvent>(OnBreachingDoAfter);
    }

    private void Breaching(Entity<BreachingHammerComponent> hammer, ref AfterInteractEvent args)
    {
        if (args.Handled ||
            !args.CanReach ||
            args.Target is not { } target ||
            !HasComp<DestructibleComponent>(target) ||
            !_tags.HasTag(target, WallTag))
        {
            return;
        }
        args.Handled = true;
        var doAfter = new DoAfterArgs(EntityManager, args.User, hammer.Comp.DoAfterTime, new BreachingHammerDoAfterEvent(), hammer.Owner, target: target, used: hammer.Owner)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true,
        };
        _doAfter.TryStartDoAfter(doAfter);
    }

    private void OnBreachingDoAfter(Entity<BreachingHammerComponent> hammer, ref BreachingHammerDoAfterEvent args)
    {
        if (args.Target is not { } target)
        {
            return;
        }

        args.Handled = true;

        var targetTransform = Transform(target);
        var reinforced = TryComp<ConstructionComponent>(target, out var construction) && construction.Node == "reinforcedWall";
        Spawn(reinforced ? "CMGirderReinforced" : "CMGirder", targetTransform.Coordinates);

        QueueDel(target);
    }
}

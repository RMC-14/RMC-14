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
using Robust.Shared.Audio.Systems;
using Robust.Shared.Audio;

namespace Content.Server._RMC14.Tools;

public sealed class BreachingHammerSystem : EntitySystem
{
    private static readonly ProtoId<TagPrototype> WallTag = "Wall";

    [Dependency] private readonly SharedDoAfterSystem _doAfter = default!;
    [Dependency] private readonly TagSystem _tags = default!;
    [Dependency] private readonly SharedPopupSystem _popup = default!;
    [Dependency] private readonly SharedAudioSystem _audio = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<BreachingHammerComponent, AfterInteractEvent>(Breaching);
        SubscribeLocalEvent<BreachingHammerComponent, BreachingHammerDoAfterEvent>(OnBreachingDoAfter);
    }

    private void Breaching(Entity<BreachingHammerComponent> hammer, ref AfterInteractEvent args)
    {
        if (args.Target is not { } target ||
            !args.CanReach ||
            args.Handled)
                return;

        // Checks to make sure wall is not indestructible, reaches wall, and has not been handled yet
        if (MetaData(target).EntityPrototype?.ID == "CMGirder" ||
            MetaData(target).EntityPrototype?.ID == "CMGirderReinforced" ||
            _tags.HasTag(target, WallTag))
        {
            args.Handled = true;

            // Popup for starting to breach wall
            _popup.PopupEntity(Loc.GetString("breaching-hammer-start", ("target", target)), target);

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

    private void OnBreachingDoAfter(Entity<BreachingHammerComponent> hammer, ref BreachingHammerDoAfterEvent args)
    {
        if (args.Target is not { } target ||
            args.Cancelled ||
            args.Handled)
        {
            return;
        }

        args.Handled = true;

        var targetTransform = Transform(target);
        var girder = TryComp<ConstructionComponent>(target, out var constructionWallGirder) && constructionWallGirder.Node == "girder";
        var reinforced = TryComp<ConstructionComponent>(target, out var constructionWallReinforced) && constructionWallReinforced.Node == "reinforcedWall";

        Spawn(girder ? "RMCGirderDamaged" : (reinforced ? "CMGirderReinforced" : "CMGirder"), targetTransform.Coordinates);
        QueueDel(target);

        return;

    }
}

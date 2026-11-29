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
// TODO:
// Sounds?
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
        // Checks to make sure wall is not indestructible, reaches wall, and has not been handled yet
        if (args.Handled ||
            !args.CanReach ||
            args.Target is not { } target ||
            !HasComp<DestructibleComponent>(target))
        {
            return;
        }
        args.Handled = true;

        // If target is a wall, goes with this doAfter
        if (_tags.HasTag(target, WallTag))
        {
            // Popup for starting to breach wall
            _popup.PopupEntity(Loc.GetString("breaching-hammer-start", ("target", target)), target);

            var reinforced = TryComp<ConstructionComponent>(target, out var constructionWall) && constructionWall.Node == "reinforcedWall";
            var doAfterTime = reinforced ? hammer.Comp.ReinforcedDoAfterTime : hammer.Comp.WallDoAfterTime;
            var doAfter = new DoAfterArgs(EntityManager, args.User, doAfterTime, new BreachingHammerDoAfterEvent(), hammer.Owner, target: target, used: hammer.Owner)
            {
                BreakOnMove = true,
                BreakOnDamage = true,
                NeedHand = true,
                CancelDuplicate = true,
                DuplicateCondition = DuplicateConditions.SameTool,
            };
            _audio.PlayPvs(hammer.Comp.DomolishSound, hammer.Owner, AudioParams.Default.WithMaxDistance(5).WithVolume(3f));
            _doAfter.TryStartDoAfter(doAfter);
        }

        // If target is a girder, goes with this doAfter
        if (TryComp<ConstructionComponent>(target, out var construction) && construction.Node == "girder")
        {
            // Popup for starting to breach girder
            _popup.PopupEntity(Loc.GetString("breaching-hammer-start", ("target", target)), target);

            var doAfter = new DoAfterArgs(EntityManager, args.User, hammer.Comp.GrinderDoAfterTime, new BreachingHammerDoAfterEvent(), hammer.Owner, target: target, used: hammer.Owner)
            {
                BreakOnMove = true,
                BreakOnDamage = true,
                NeedHand = true,
                CancelDuplicate = true,
                DuplicateCondition = DuplicateConditions.SameTool,
            };
            _audio.PlayPvs(hammer.Comp.DomolishSound, hammer.Owner, AudioParams.Default.WithMaxDistance(5).WithVolume(3f));
            _doAfter.TryStartDoAfter(doAfter);
        }
    }

    private void OnBreachingDoAfter(Entity<BreachingHammerComponent> hammer, ref BreachingHammerDoAfterEvent args)
    {
        if (args.Target is not { } target)
        {
            return;
        }
        if (args.Cancelled || args.Handled)
            return;

        args.Handled = true;

        // If target it girder, spawn damaged girder and deletes girder.
        if (TryComp<ConstructionComponent>(target, out var constructionGirder) && constructionGirder.Node == "girder")
        {
            var girderTransform = Transform(target);
            Spawn("RMCGirderDamaged", girderTransform.Coordinates);

            QueueDel(target);
            return;
        }

        // If target is wall, spawn girder and deletes wall. If wall is reinforced, spawn reinforced girder instead.
        if (_tags.HasTag(target, WallTag))
        {
            var targetTransform = Transform(target);
            var reinforced = TryComp<ConstructionComponent>(target, out var constructionWall) && constructionWall.Node == "reinforcedWall";
            Spawn(reinforced ? "CMGirderReinforced" : "CMGirder", targetTransform.Coordinates);

            QueueDel(target);
            return;
        }

    }
}

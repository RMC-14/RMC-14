using Content.Shared._RMC14.UserInterface;
using Content.Shared.Access.Components;
using Content.Shared.Access.Systems;
using Content.Shared.Doors.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using static Content.Shared.Access.Components.AccessOverriderComponent;

namespace Content.Shared._RMC14.Access;

public sealed class RMCAccessConfiguratorSystem : EntitySystem
{
    [Dependency] private readonly AccessReaderSystem _accessReader = default!;
    [Dependency] private readonly SharedHandsSystem _hands = default!;
    [Dependency] private readonly SharedInteractionSystem _interaction = default!;
    [Dependency] private readonly RMCUserInterfaceSystem _rmcUi = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<RMCAccessConfiguratorComponent, BoundUserInterfaceMessageAttempt>(OnUiMessageAttempt);
    }

    private void OnUiMessageAttempt(Entity<RMCAccessConfiguratorComponent> ent, ref BoundUserInterfaceMessageAttempt args)
    {
        if (args.UiKey is not AccessOverriderUiKey.Key ||
            args.Target != ent.Owner ||
            !_rmcUi.CanOpenUI((ent.Owner, null), (args.Actor, null), args.UiKey) ||
            !_hands.IsHolding(args.Actor, ent.Owner) ||
            !_interaction.InRangeAndAccessible(args.Actor, ent.Owner))
        {
            args.Cancel();
            return;
        }

        if (args.Message is not WriteToTargetAccessReaderIdMessage message)
            return;

        if (!TryComp<AccessOverriderComponent>(ent, out var overrider) ||
            overrider.PrivilegedIdSlot.Item is not { } card ||
            TerminatingOrDeleted(card) ||
            !_accessReader.IsAllowed(card, ent) ||
            TerminatingOrDeleted(overrider.TargetAccessReaderId) ||
            !HasComp<AirlockComponent>(overrider.TargetAccessReaderId) ||
            !_interaction.InRangeAndAccessible(args.Actor, overrider.TargetAccessReaderId) ||
            message.AccessList is not { } accesses ||
            accesses.Count > overrider.AccessLevels.Count)
        {
            args.Cancel();
        }
    }
}

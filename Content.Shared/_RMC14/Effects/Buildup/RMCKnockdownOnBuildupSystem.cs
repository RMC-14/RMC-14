using Content.Shared.Stunnable;
using Robust.Shared.Network;

namespace Content.Shared._RMC14.Effects.Buildup;

public sealed partial class RMCKnockdownOnBuildupSystem : EntitySystem
{
    [Dependency] private INetManager _net = default!;
    [Dependency] private SharedStunSystem _stun = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<RMCKnockdownOnBuildupComponent, RMCBuildupTriggeredEvent>(OnBuildupTriggered);
    }

    private void OnBuildupTriggered(Entity<RMCKnockdownOnBuildupComponent> ent, ref RMCBuildupTriggeredEvent args)
    {
        if (_net.IsClient)
            return;

        _stun.TryKnockdown(args.Target, ent.Comp.Duration, ent.Comp.Refresh);
    }
}

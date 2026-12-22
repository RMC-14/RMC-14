using Content.Shared._RMC14.Body.Organs;
using Content.Shared._RMC14.Medical.Defibrillator;
using Content.Shared.Atmos.Rotting;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Traits.Assorted;
using Robust.Shared.Timing;

namespace Content.Shared._RMC14.Medical.Unrevivable;

public sealed partial class RMCUnrevivableSystem : EntitySystem
{
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private RMCOrganSystem _rmcOrgans = default!;
    [Dependency] private SharedRottingSystem _rot = default!;
    [Dependency] private IGameTiming _timing = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<RMCRevivableComponent, MobStateChangedEvent>(OnMobstateChanged);
    }

    private void OnMobstateChanged(Entity<RMCRevivableComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.NewMobState == MobState.Dead)
            ent.Comp.UnrevivableAt = _timing.CurTime + ent.Comp.UnrevivableDelay;
        else
            ent.Comp.UnrevivableAt = TimeSpan.Zero;

        Dirty(ent);
    }

    public void AddRevivableTime(EntityUid uid, TimeSpan time)
    {
        if (!TryComp<RMCRevivableComponent>(uid, out var revivable))
            return;

        if (revivable.UnrevivableAt == TimeSpan.Zero)
            return;

        revivable.UnrevivableAt += time;
        Dirty(uid, revivable);
    }

    public bool IsUnrevivable(EntityUid uid)
    {
        return HasComp<UnrevivableComponent>(uid) ||
               (TryComp(uid, out RMCRevivableComponent? revivable) &&
                _rmcOrgans.IsOrganMissing(uid, revivable.HeartSlot));
    }

    // surgery can still fix a broken heart so this isnt part of being unrevivable
    public bool IsHeartBroken(EntityUid uid)
    {
        return _rmcOrgans.TryGetOrgan<RMCHeartComponent>(uid, out var heart) &&
               heart.Value.Comp2.Status == RMCOrganStatus.Broken;
    }

    public void MakeUnrevivable(Entity<RMCRevivableComponent?> ent, bool killLarva = true)
    {
        if (!Resolve(ent.Owner, ref ent.Comp, false))
            return;

        var unrevivable = EnsureComp<UnrevivableComponent>(ent);
        unrevivable.Analyzable = false;
        unrevivable.Cloneable = false;
        unrevivable.ReasonMessage = ent.Comp.UnrevivableReasonMessage;

        ent.Comp.KillLarva = killLarva;
        Dirty(ent);
    }

    public bool DoesKillLarvaOnUnrevivable(Entity<RMCRevivableComponent?> ent)
    {
        if (!Resolve(ent.Owner, ref ent.Comp, false))
            return false;

        return ent.Comp.KillLarva;
    }

    public int GetUnrevivableStage(Entity<RMCRevivableComponent?> ent, int maxStages)
    {
        if (!Resolve(ent.Owner, ref ent.Comp, false))
            return 0;

        if (ent.Comp.UnrevivableAt == TimeSpan.Zero)
            return 0;

        var now = _timing.CurTime;
        var end = ent.Comp.UnrevivableAt;
        var start = ent.Comp.UnrevivableAt - ent.Comp.UnrevivableDelay;

        var progress = (now - start) / (end - start);
        return (int)(maxStages * progress);
    }

    public bool IsPermaDead(EntityUid ent)
    {
        // Is blud ever coming back check
        return _mobState.IsDead(ent) &&
               (
                   _rot.IsRotten(ent) ||
                   IsUnrevivable(ent) ||
                   HasComp<RMCDefibrillatorBlockedComponent>(ent)
               );
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var revivableQuery = EntityQueryEnumerator<RMCRevivableComponent>();
        while (revivableQuery.MoveNext(out var uid, out var revivable))
        {
            if (HasComp<UnrevivableComponent>(uid))
                continue;

            if (revivable.UnrevivableAt == TimeSpan.Zero)
                continue;

            if (_timing.CurTime < revivable.UnrevivableAt)
                continue;

            MakeUnrevivable((uid, revivable));
        }
    }
}

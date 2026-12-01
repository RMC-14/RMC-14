using Content.Shared._RMC14.Actions;
using Content.Shared._RMC14.Aura;
using Content.Shared._RMC14.Xenonids.Despoiler.Hypertension;
using Content.Shared._RMC14.Xenonids.Hive;
using Content.Shared.Popups;
using Robust.Shared.Timing;

namespace Content.Shared._RMC14.Xenonids.Despoiler.Catalyze;

public sealed class XenoDespoilerCatalyzeSystem : EntitySystem
{
    [Dependency] private readonly SharedXenoHiveSystem _hive = default!;
    [Dependency] private readonly XenoDespoilerHypertensionSystem _hyper = default!;
    [Dependency] private readonly SharedAuraSystem _aura = default!;
    [Dependency] private readonly SharedPopupSystem _popup = default!;
    [Dependency] private readonly SharedRMCActionsSystem _rmcActions = default!;
    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly SharedTransformSystem _xform = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<XenoDespoilerComponent, XenoDespoilerCatalyzeActionEvent>(OnCatalyze);
        SubscribeLocalEvent<XenoDespoilerComponent, ComponentShutdown>(OnShutdown);
    }

    private void OnCatalyze(Entity<XenoDespoilerComponent> ent, ref XenoDespoilerCatalyzeActionEvent args)
    {
        if (args.Handled)
            return;

        if (!TryComp(ent, out XenoDespoilerHypertensionComponent? hyper))
            return;

        if (!TryComp(args.Action, out XenoDespoilerCatalyzeActionComponent? action))
            return;

        if (!_hyper.TrySpendStacks((ent, hyper), action.HypertensionCost))
        {
            _popup.PopupClient(Loc.GetString("rmc-despoiler-no-hypertension"), ent, ent);
            return;
        }

        if (!_rmcActions.TryUseAction(args))
            return;

        args.Handled = true;

        Empower(ent.AsNullable(), action.BuffDuration);

        var server = EnsureComp<XenoDespoilerVisualComponent>(ent);
        DespawnVisual((ent, server));

        var burst = PredictedSpawnAtPosition(action.VisualProto, Transform(ent).Coordinates);
        _xform.SetParent(burst, ent);
        _hive.SetSameHive(ent.Owner, burst);
        server.CatalyzeVisual = burst;

        _popup.PopupClient(Loc.GetString("rmc-despoiler-catalyze-active"), ent, ent);
    }

    private void OnShutdown(Entity<XenoDespoilerComponent> ent, ref ComponentShutdown args)
    {
        if (TryComp(ent, out XenoDespoilerVisualComponent? server))
            DespawnVisual((ent, server));
    }

    private void DespawnVisual(Entity<XenoDespoilerVisualComponent> ent)
    {
        if (ent.Comp.CatalyzeVisual is not { } visualEnt)
            return;

        if (Exists(visualEnt) && !TerminatingOrDeleted(visualEnt))
            PredictedQueueDel(visualEnt);

        ent.Comp.CatalyzeVisual = null;
        Dirty(ent);
    }

    public bool IsEmpowered(Entity<XenoDespoilerComponent?> ent)
    {
        return Resolve(ent, ref ent.Comp, false) &&
               ent.Comp.NextAbilityEmpowered &&
               _timing.CurTime <= ent.Comp.EmpowerExpiresAt;
    }

    public bool Empower(Entity<XenoDespoilerComponent?> ent, TimeSpan duration)
    {
        if (!Resolve(ent, ref ent.Comp, false))
            return false;

        if (!TryComp(ent, out XenoDespoilerHypertensionComponent? hyper))
            return false;

        ent.Comp.NextAbilityEmpowered = true;
        ent.Comp.EmpowerExpiresAt = _timing.CurTime + duration;
        _aura.GiveAura(ent, hyper.EmpoweredColor, ent.Comp.EmpowerExpiresAt, 1);
        Dirty(ent);

        var ev = new XenoDespoilerEmpoweredEvent();
        RaiseLocalEvent(ent, ref ev);
        return true;
    }

    public bool TakeEmpowerment(Entity<XenoDespoilerComponent?> ent)
    {
        if (!Resolve(ent, ref ent.Comp, false))
            return false;

        var wasActive = IsEmpowered(ent);

        if (!ent.Comp.NextAbilityEmpowered)
            return wasActive;

        ent.Comp.NextAbilityEmpowered = false;
        Dirty(ent);

        if (HasComp<AuraComponent>(ent))
            RemCompDeferred<AuraComponent>(ent.Owner);

        var ev = new XenoDespoilerUnempoweredEvent();
        RaiseLocalEvent(ent, ref ev);

        return wasActive;
    }

    public override void Update(float frameTime)
    {
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<XenoDespoilerComponent, XenoDespoilerVisualComponent>();
        while (query.MoveNext(out var uid, out var comp, out var server))
        {
            if (comp.NextAbilityEmpowered && now >
                comp.EmpowerExpiresAt)
            {
                TakeEmpowerment((uid, comp));
            }

            if (!comp.NextAbilityEmpowered && server.CatalyzeVisual is not null)
                DespawnVisual((uid, server));
        }
    }
}

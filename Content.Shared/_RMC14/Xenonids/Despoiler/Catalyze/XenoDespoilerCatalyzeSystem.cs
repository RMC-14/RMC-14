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
    [Dependency] private readonly SharedAppearanceSystem _appearance = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<XenoCatalyzeComponent, XenoDespoilerCatalyzeActionEvent>(OnCatalyze);

        SubscribeLocalEvent<XenoCatalyzeComponent, XenoDespoilerUnempoweredEvent>(OnUnempowered);
        SubscribeLocalEvent<XenoCatalyzeComponent, XenoDespoilerEmpoweredEvent>(OnEmpowered);
    }

    private void OnCatalyze(Entity<XenoCatalyzeComponent> ent, ref XenoDespoilerCatalyzeActionEvent args)
    {
        if (args.Handled)
            return;

        if (!TryComp(ent, out XenoDespoilerHypertensionComponent? hyper))
            return;

        if (!_hyper.TrySpendStacks((ent, hyper), args.HypertensionCost))
        {
            _popup.PopupClient(Loc.GetString("rmc-despoiler-no-hypertension"), ent, ent, PopupType.SmallCaution);
            return;
        }

        if (!_rmcActions.TryUseAction(args))
            return;

        args.Handled = true;

        Empower(ent.AsNullable(), args.BuffDuration);

        _popup.PopupClient(Loc.GetString("rmc-despoiler-catalyze-active"), ent, ent);
    }

    private void OnUnempowered(Entity<XenoCatalyzeComponent> ent, ref XenoDespoilerUnempoweredEvent args)
    {
        _appearance.SetData(ent, CatalyzeVisuals.Bubbles, false);
    }

    private void OnEmpowered(Entity<XenoCatalyzeComponent> ent, ref XenoDespoilerEmpoweredEvent args)
    {
        _appearance.SetData(ent, CatalyzeVisuals.Bubbles, true);
    }

    public bool IsEmpowered(Entity<XenoCatalyzeComponent?> ent)
    {
        return Resolve(ent, ref ent.Comp, false) &&
               ent.Comp.NextAbilityEmpowered &&
               _timing.CurTime <= ent.Comp.EmpowerExpiresAt;
    }

    public bool Empower(Entity<XenoCatalyzeComponent?> ent, TimeSpan duration)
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

    public bool TakeEmpowerment(Entity<XenoCatalyzeComponent?> ent)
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
        var time = _timing.CurTime;
        var query = EntityQueryEnumerator<XenoCatalyzeComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (comp.NextAbilityEmpowered && time >
                comp.EmpowerExpiresAt)
            {
                TakeEmpowerment((uid, comp));
            }
        }
    }
}

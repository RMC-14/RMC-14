using Content.Shared._RMC14.MilitaryPolice; // RMC14
using Content.Shared.Overlays;
using Content.Shared.Security.Components;
using Content.Shared.StatusIcon;
using Content.Shared.StatusIcon.Components;
using Robust.Shared.Prototypes;

namespace Content.Client.Overlays;

public sealed class ShowCriminalRecordIconsSystem : EquipmentHudSystem<ShowCriminalRecordIconsComponent>
{
    [Dependency] private readonly IPrototypeManager _prototype = default!;

    // RMC14
    private static readonly ProtoId<SecurityIconPrototype> Arrest = "RMCPoliceIconArrest";
    private static readonly ProtoId<SecurityIconPrototype> Incarcerated = "RMCPoliceIconIncarcerated";
    private static readonly ProtoId<SecurityIconPrototype> Released = "RMCPoliceIconReleased";
    private static readonly ProtoId<SecurityIconPrototype> Suspect = "RMCPoliceIconSuspect";
    private static readonly ProtoId<SecurityIconPrototype> Njp = "RMCPoliceIconNJP";
    // RMC14

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<CriminalRecordComponent, GetStatusIconsEvent>(OnGetStatusIconsEvent);
        SubscribeLocalEvent<RMCPoliceStatusComponent, GetStatusIconsEvent>(OnGetPoliceStatusIcons); // RMC14
    }

    private void OnGetStatusIconsEvent(EntityUid uid, CriminalRecordComponent component, ref GetStatusIconsEvent ev)
    {
        if (!IsActive || HasComp<RMCPoliceStatusComponent>(uid)) // RMC14 - Avoid duplicate vanilla icons.
            return;

        if (_prototype.TryIndex(component.StatusIcon, out var iconPrototype))
            ev.StatusIcons.Add(iconPrototype);
    }

    // RMC14 start - Military police record status icons.
    private void OnGetPoliceStatusIcons(Entity<RMCPoliceStatusComponent> ent, ref GetStatusIconsEvent args)
    {
        if (!IsActive)
            return;

        ProtoId<SecurityIconPrototype>? id = ent.Comp.Status switch
        {
            RMCPoliceStatus.Arrest => Arrest,
            RMCPoliceStatus.Incarcerated => Incarcerated,
            RMCPoliceStatus.Released => Released,
            RMCPoliceStatus.Suspect => Suspect,
            RMCPoliceStatus.NJP => Njp,
            _ => (ProtoId<SecurityIconPrototype>?) null,
        };
        if (id is { } prototype && _prototype.TryIndex(prototype, out var icon))
            args.StatusIcons.Add(icon);
    }
    // RMC14 end
}

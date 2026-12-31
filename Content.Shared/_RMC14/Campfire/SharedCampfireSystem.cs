using Content.Shared.DoAfter;
using Content.Shared.Interaction;
using Content.Shared.Popups;
using Content.Shared.Stacks;
using Content.Shared.Temperature;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Network;
using Robust.Shared.Timing;

namespace Content.Shared._RMC14.Campfire;

public abstract partial class SharedCampfireSystem : EntitySystem
{
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedStackSystem _stack = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<CampfireComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<CampfireComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<CampfireComponent, ActivateInWorldEvent>(OnActivateInWorld);
        SubscribeLocalEvent<CampfireComponent, CampfireExtinguishDoAfterEvent>(OnExtinguishDoAfter);
        SubscribeLocalEvent<CampfireComponent, CampfireWeatherSmotherEvent>(OnWeatherSmother);
    }

    private void OnStartup(Entity<CampfireComponent> ent, ref ComponentStartup args)
    {
        // Start with full fuel if fuel is required
        if (ent.Comp.FuelRequired)
        {
            ent.Comp.Fuel = ent.Comp.MaxFuel;
            Dirty(ent);
        }

        UpdateAppearance(ent);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var query = EntityQueryEnumerator<CampfireComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            UpdateFuel((uid, comp));
        }
    }

    private void OnWeatherSmother(Entity<CampfireComponent> ent, ref CampfireWeatherSmotherEvent args)
    {
        // Weather uses the same fuel consumption path as normal burning, preserving campfire popups and visuals.
        Smother(ent, args.Reduction);
    }

    private void Smother(Entity<CampfireComponent> ent, TimeSpan reduction)
    {
        if (!ent.Comp.Lit ||
            !ent.Comp.FuelRequired ||
            reduction <= TimeSpan.Zero)
        {
            return;
        }

        ent.Comp.LitAt ??= _timing.CurTime;
        // Move the start time backwards so the next UpdateFuel consumes fuel as if the fire had burned longer.
        ent.Comp.LitAt -= reduction;
        Dirty(ent);

        UpdateFuel(ent);
    }

    private void UpdateFuel(Entity<CampfireComponent> ent)
    {
        // Shared burn-out path for natural ticking and weather smothering.
        if (!ent.Comp.Lit || ent.Comp.LitAt == null || !ent.Comp.FuelRequired)
            return;

        if (ent.Comp.BurnDuration <= TimeSpan.Zero)
        {
            ent.Comp.Fuel = 0;
            Dirty(ent);
            SetLit(ent, false);
            if (_net.IsServer)
                _popup.PopupEntity(Loc.GetString("rmc-campfire-goes-out"), ent);

            return;
        }

        var elapsed = _timing.CurTime - ent.Comp.LitAt.Value;
        while (elapsed >= ent.Comp.BurnDuration)
        {
            ent.Comp.Fuel--;
            if (ent.Comp.Fuel <= 0)
            {
                ent.Comp.Fuel = 0;
                Dirty(ent);
                SetLit(ent, false);
                if (_net.IsServer)
                    _popup.PopupEntity(Loc.GetString("rmc-campfire-goes-out"), ent);

                return;
            }

            elapsed -= ent.Comp.BurnDuration;
            ent.Comp.LitAt = _timing.CurTime - elapsed;
            Dirty(ent);
        }
    }

    private void OnActivateInWorld(Entity<CampfireComponent> ent, ref ActivateInWorldEvent args)
    {
        if (args.Handled || !ent.Comp.Lit)
            return;

        args.Handled = true;

        var doAfterArgs = new DoAfterArgs(EntityManager, args.User, ent.Comp.ExtinguishDelay, new CampfireExtinguishDoAfterEvent(), ent, ent)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
        };

        if (_doAfter.TryStartDoAfter(doAfterArgs))
        {
            if (_net.IsServer)
                _popup.PopupEntity(Loc.GetString("rmc-campfire-extinguish-start"), ent, args.User);
        }
    }

    private void OnExtinguishDoAfter(Entity<CampfireComponent> ent, ref CampfireExtinguishDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled)
            return;

        args.Handled = true;
        SetLit(ent, false, args.User);

        if (_net.IsServer)
            _popup.PopupEntity(Loc.GetString("rmc-campfire-extinguish"), ent, args.User);
    }

    private void OnInteractUsing(Entity<CampfireComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        // Check if it's campfire fuel for refueling
        if (TryComp<CampfireFuelComponent>(args.Used, out var fuelComp))
        {
            // Skip refueling if this campfire doesn't use fuel
            if (!ent.Comp.FuelRequired)
                return;

            if (ent.Comp.Fuel >= ent.Comp.MaxFuel)
            {
                if (_net.IsServer)
                    _popup.PopupEntity(Loc.GetString("rmc-campfire-full"), ent, args.User);
                return;
            }

            args.Handled = true;

            var fuelToAdd = Math.Min(fuelComp.FuelAmount, ent.Comp.MaxFuel - ent.Comp.Fuel);
            ent.Comp.Fuel += fuelToAdd;
            Dirty(ent);

            // Try to use from stack if it's a stack, otherwise delete the entity
            if (TryComp<StackComponent>(args.Used, out var stack))
            {
                _stack.Use(args.Used, 1, stack);
            }
            else
            {
                QueueDel(args.Used);
            }

            if (_net.IsServer)
                _popup.PopupEntity(Loc.GetString("rmc-campfire-add-fuel"), ent, args.User);

            return;
        }

        // Check if it's an ignition source
        if (ent.Comp.Lit)
            return;

        var isHotEvent = new IsHotEvent();
        RaiseLocalEvent(args.Used, isHotEvent);

        if (!isHotEvent.IsHot)
            return;

        if (ent.Comp.FuelRequired && ent.Comp.Fuel <= 0)
        {
            if (_net.IsServer)
                _popup.PopupEntity(Loc.GetString("rmc-campfire-needs-fuel"), ent, args.User);
            return;
        }

        args.Handled = true;
        SetLit(ent, true, args.User);
    }

    public void SetLit(Entity<CampfireComponent> ent, bool lit, EntityUid? user = null)
    {
        if (ent.Comp.Lit == lit)
            return;

        ent.Comp.Lit = lit;

        if (lit)
        {
            ent.Comp.LitAt = _timing.CurTime;
        }
        else
        {
            ent.Comp.LitAt = null;
        }

        Dirty(ent);

        if (_net.IsClient)
            return;

        if (lit)
        {
            if (ent.Comp.LitSound != null)
                _audio.PlayPvs(ent.Comp.LitSound, ent);

            if (user != null)
                _popup.PopupEntity(Loc.GetString("rmc-campfire-light"), ent, user.Value);
        }

        UpdateAppearance(ent);
    }

    protected virtual void UpdateAppearance(Entity<CampfireComponent> ent)
    {
    }
}

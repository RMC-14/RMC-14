using Content.Server.Body.Components;
using Content.Shared._RMC14.Hallucination;
using Content.Shared._RMC14.Hallucination.Events;
using Content.Shared.Alert;
using Content.Shared.Mobs.Events;
using Robust.Shared.Random;

namespace Content.Server._RMC14.Hallucination;

public sealed partial class RMCHallucinationSystem
{
    private readonly List<(string Slot, string? Group)> _itemSlots = new();

    private void InitializeHud()
    {
        SubscribeLocalEvent<RMCHallucinatingComponent, BeforeAlertSeverityCheckEvent>(OnAlertSeverityCheck);

        SubscribeLocalEvent<RMCHallucinationFakeHudComponent, RMCHallucinateEvent>(OnFakeHud);
        SubscribeLocalEvent<RMCHallucinationFakeItemComponent, RMCHallucinateEvent>(OnFakeItem);
    }

    private void OnFakeHud(Entity<RMCHallucinationFakeHudComponent> ent, ref RMCHallucinateEvent args)
    {
        args.Handled = ShowFakeHud(args.Victim, ent.Comp);
    }

    private void OnFakeItem(Entity<RMCHallucinationFakeItemComponent> ent, ref RMCHallucinateEvent args)
    {
        args.Handled = ShowFakeItem(ent.Comp, args);
    }

    private void OnAlertSeverityCheck(Entity<RMCHallucinatingComponent> ent, ref BeforeAlertSeverityCheckEvent args)
    {
        if (ent.Comp.FakeHud?.Threshold is not { } threshold)
            return;

        args.CurrentAlert = threshold;
        args.CancelUpdate = true;
    }

    private bool ShowFakeHud(Entity<RMCHallucinatingComponent> ent, RMCHallucinationFakeHudComponent settings)
    {
        if (PickFakeHud(settings) is not { } entry)
            return false;

        if (ent.Comp.FakeHud != null)
            EndFakeHud(ent);

        ent.Comp.FakeHud = new RMCHallucinationFakeHud
        {
            Threshold = entry.Threshold,
            Alert = entry.Alert,
            KeepWhileSuffocating = entry.KeepWhileSuffocating,
            End = _timing.CurTime + RandomTime(settings.DurationMin, settings.DurationMax),
        };

        if (entry.Threshold != null)
            _mobThreshold.VerifyThresholds(ent);

        if (entry.Alert is { } alert)
            _alerts.ShowAlert(ent, alert);

        return true;
    }

    private RMCHallucinationFakeHudEntry? PickFakeHud(RMCHallucinationFakeHudComponent settings)
    {
        var total = 0f;
        foreach (var entry in settings.Huds)
        {
            total += MathF.Max(0, entry.Weight);
        }

        if (total <= 0)
            return null;

        var roll = _random.NextFloat(total);
        foreach (var entry in settings.Huds)
        {
            roll -= MathF.Max(0, entry.Weight);
            if (roll < 0)
                return entry;
        }

        return null;
    }

    private void EndFakeHud(Entity<RMCHallucinatingComponent> ent)
    {
        if (ent.Comp.FakeHud is not { } hud)
            return;

        ent.Comp.FakeHud = null;

        if (hud.Threshold != null)
            _mobThreshold.VerifyThresholds(ent);

        if (hud.Alert is not { } alert)
            return;

        if (hud.KeepWhileSuffocating &&
            TryComp(ent, out RespiratorComponent? respirator) &&
            respirator.SuffocationCycles >= respirator.SuffocationCycleThreshold)
        {
            return;
        }

        _alerts.ClearAlert(ent, alert);
    }

    private bool ShowFakeItem(RMCHallucinationFakeItemComponent settings, in RMCHallucinateEvent args)
    {
        var ent = args.Victim;
        if (OnCooldown(args) || settings.Items.Count == 0)
            return false;

        GetFreeItemSlots(ent, settings.Slots);
        if (_itemSlots.Count == 0)
            return false;

        var (slot, group) = _random.Pick(_itemSlots);
        var duration = RandomTime(settings.DurationMin, settings.DurationMax);
        StartCooldown(args, duration);
        SendToVictim(ent, new RMCHallucinationItemEvent(_random.Pick(settings.Items), slot, group, duration));
        return true;
    }

    private void GetFreeItemSlots(EntityUid uid, List<string> slots)
    {
        _itemSlots.Clear();
        foreach (var hand in _hands.EnumerateHands(uid))
        {
            if (_hands.HandIsEmpty(uid, hand))
                _itemSlots.Add((hand, null));
        }

        foreach (var name in slots)
        {
            if (_inventory.TryGetSlotContainer(uid, name, out var container, out var definition) &&
                container.ContainedEntity == null)
            {
                _itemSlots.Add((name, definition.SlotGroup));
            }
        }
    }
}

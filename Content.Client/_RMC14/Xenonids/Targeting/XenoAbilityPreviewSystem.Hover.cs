using System.Numerics;
using Content.Client.UserInterface.Systems.Actions.Controls;
using Content.Shared._RMC14.Stealth;
using Content.Shared._RMC14.Xenonids;
using Content.Shared._RMC14.Xenonids.Despoiler.OozingWounds;
using Content.Shared._RMC14.Xenonids.Doom;
using Content.Shared._RMC14.Xenonids.Energy;
using Content.Shared._RMC14.Xenonids.Eviscerate;
using Content.Shared._RMC14.Xenonids.Hedgehog;
using Content.Shared._RMC14.Xenonids.Parasite;
using Content.Shared._RMC14.Xenonids.Rage;
using Content.Shared._RMC14.Xenonids.Rend;
using Content.Shared._RMC14.Xenonids.Screech;
using Content.Shared._RMC14.Xenonids.Stomp;
using Content.Shared._RMC14.Xenonids.Sweep;
using Content.Shared.Actions.Components;
using Content.Shared.Examine;
using Robust.Client.UserInterface;
using Robust.Shared.Map;

namespace Content.Client._RMC14.Xenonids.Targeting;

public sealed partial class XenoAbilityPreviewSystem
{
    [Dependency] private ExamineSystemShared _examine = default!;
    [Dependency] private XenoDespoilerOozingWoundsSystem _oozingWounds = default!;
    [Dependency] private XenoRageSystem _rage = default!;

    public readonly List<Vector2i> Area = new();

    private bool UpdateHovered(EntityUid player)
    {
        if (GetHoveredAction() is not { } action ||
            !TryComp(action, out InstantActionComponent? instant) ||
            instant.Event is not { } ev)
        {
            return false;
        }

        switch (ev)
        {
            case XenoStompActionEvent when TryComp(player, out XenoStompComponent? stomp):
                AddArea(player, stomp.Range);
                break;
            case XenoTailSweepActionEvent when TryComp(player, out XenoTailSweepComponent? sweep):
                AddArea(player, sweep.Range, uid => InCenterRange(player, uid, sweep.Range) && _interaction.InRangeUnobstructed(player, uid, sweep.Range));
                break;
            case XenoScreechActionEvent when TryComp(player, out XenoScreechComponent? screech):
                UpdateScreech((player, screech));
                break;
            case XenoEviscerateActionEvent when TryComp(player, out XenoEviscerateComponent? eviscerate):
                UpdateEviscerate((player, eviscerate));
                break;
            case XenoRendActionEvent when TryComp(player, out XenoRendComponent? rend):
                AddArea(player, rend.Range, uid => _interaction.InRangeUnobstructed(player, uid, rend.Range));
                break;
            case XenoDoomActionEvent when TryComp(player, out XenoDoomComponent? doom):
                AddArea(player, doom.Range, uid => _examine.InRangeUnOccluded(player, uid, doom.Range));
                break;
            case ActionXenoSpikeShedEvent when TryComp(player, out XenoSpikeShedComponent? shed):
                UpdateSpikeShed((player, shed));
                break;
            case XenoDespoilerOozingWoundsActionEvent oozing:
                Area.AddRange(_oozingWounds.GetOffsets(_oozingWounds.GetRadius(player, oozing)));
                break;
            default:
                return false;
        }

        Ready = Ready && IsReady(player, action, ev);
        return true;
    }

    private EntityUid? GetHoveredAction()
    {
        for (Control? control = _ui.CurrentlyHovered; control != null; control = control.Parent)
        {
            if (control is ActionButton button)
                return button.Action;
        }

        return null;
    }

    private void UpdateScreech(Entity<XenoScreechComponent> xeno)
    {
        Circles.Add((_transform.GetMapCoordinates(xeno).Position, xeno.Comp.ParalyzeRange));
        AddArea(xeno, xeno.Comp.StunRange, uid => InCenterRange(xeno, uid, xeno.Comp.StunRange) && _examine.InRangeUnOccluded(xeno, uid, xeno.Comp.StunRange));

        _mobs.Clear();
        _lookup.GetEntitiesInRange(Transform(xeno).Coordinates, xeno.Comp.ParasiteStunRange, _mobs);
        foreach (var mob in _mobs)
        {
            if (!HasComp<XenoParasiteComponent>(mob))
                continue;

            if (!_mobState.IsDead(mob) && InCenterRange(xeno, mob, xeno.Comp.ParasiteStunRange))
                _targets.Add(mob);
            else
                _targets.Remove(mob);
        }
    }

    private void UpdateEviscerate(Entity<XenoEviscerateComponent> xeno)
    {
        var rage = _rage.GetRage(xeno);
        if (rage <= 0)
            Ready = false;

        var range = xeno.Comp.RangeAtRageLevels[Math.Max(rage - 1, 0)];
        AddArea(xeno, range, uid => _interaction.InRangeUnobstructed(xeno.Owner, uid, range));
    }

    private void UpdateSpikeShed(Entity<XenoSpikeShedComponent> xeno)
    {
        if (!TryComp(xeno, out XenoEnergyComponent? energy) || !_energy.HasEnergy((xeno, energy), xeno.Comp.MinShards))
            Ready = false;

        _projectiles.GetSpread(
            xeno,
            xeno.Comp.Projectile,
            _transform.GetMapCoordinates(xeno),
            Vector2.UnitX,
            Angle.FromDegrees(360),
            XenoShardSystem.ShedSpeed,
            Spread);
    }

    private void AddArea(EntityUid xeno, float range, Func<EntityUid, bool>? hits = null)
    {
        Circles.Add((_transform.GetMapCoordinates(xeno).Position, range));
        _mobs.Clear();
        _lookup.GetEntitiesInRange(Transform(xeno).Coordinates, range, _mobs);
        foreach (var mob in _mobs)
        {
            if (!HasComp<EntityActiveInvisibleComponent>(mob) &&
                _xeno.CanAbilityAttackTarget(xeno, mob) &&
                (hits == null || hits(mob)))
            {
                _targets.Add(mob);
            }
        }
    }

    private bool InCenterRange(EntityUid xeno, EntityUid target, float range)
    {
        return _transform.InRange(Transform(xeno).Coordinates, Transform(target).Coordinates, range);
    }
}

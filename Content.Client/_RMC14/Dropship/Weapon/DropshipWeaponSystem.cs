using Content.Shared._RMC14.Dropship.FireMission;
using Content.Shared._RMC14.Dropship.Weapon;
using Robust.Client.Timing;

namespace Content.Client._RMC14.Dropship.Weapon;

public sealed partial class DropshipWeaponSystem : SharedDropshipWeaponSystem
{
    [Dependency] private IClientGameTiming _timing = default!;

    public override void Initialize()
    {
        base.Initialize();
        UpdatesAfter.Add(typeof(SharedEyeSystem));

        SubscribeLocalEvent<DropshipTerminalWeaponsComponent, AfterAutoHandleStateEvent>(OnWeaponsState);
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        var query = EntityQueryEnumerator<ActiveFireMissionComponent>();
        while (query.MoveNext(out var mission))
        {
            if (mission.CurrentPhase != FireMissionPhase.Firing || mission.LengthTiles <= 1 ||
                mission.MissionEye is not { } missionEye || !TryComp(missionEye, out EyeComponent? eye))
            {
                continue;
            }

            // Client prediction would put the camera ahead of the shots
            var predictedTicks = (long) _timing.CurTick.Value - _timing.LastProcessedTick.Value;
            var renderTime = _timing.CurTime - _timing.TickPeriod * predictedTicks;
            var firingStart = mission.StartTime + mission.StartDelay + mission.WarningDuration;

            // Split the extra time on shorter runs evenly between the start and end
            var timePerTile = mission.StepDelay * mission.MaxSteps / mission.LengthTiles;
            var panStart = firingStart + (mission.StepDelay + timePerTile) / 2;
            var tilesAhead = Math.Clamp((float) ((renderTime - panStart) / timePerTile), 0f, mission.LengthTiles - 1);

            var offset = mission.Offset + mission.StrikeVector.ToVec() * tilesAhead;
            var coordinates = Transform(missionEye).Coordinates.WithPosition(offset);
            var renderEye = eye.Eye;
            renderEye.Position = TransformSystem.ToMapCoordinates(coordinates);
        }
    }

    private void OnWeaponsState(Entity<DropshipTerminalWeaponsComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        RefreshWeaponsUI(ent);
    }

    protected override void RefreshWeaponsUI(Entity<DropshipTerminalWeaponsComponent> terminal)
    {
        try
        {
            base.RefreshWeaponsUI(terminal);
            if (!TryComp(terminal, out UserInterfaceComponent? ui))
                return;

            foreach (var open in ui.ClientOpenInterfaces.Values)
            {
                if (open is DropshipWeaponsBui bui)
                    bui.Refresh();
            }
        }
        catch (Exception e)
        {
            Log.Error($"Error refreshing {nameof(DropshipWeaponsBui)}:\n{e}");
        }
    }
}

using Content.Shared._RMC14.Xenonids.Evolution;
using Robust.Client.Player;

namespace Content.Client._RMC14.Xenonids.Evolution;

public sealed partial class XenoEvolutionUISystem : EntitySystem
{
    [Dependency] private IPlayerManager _player = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<XenoEvolutionComponent, AfterAutoHandleStateEvent>(OnXenoEvolutionAfterState);
        SubscribeLocalEvent<XenoRaffleCandidateComponent, AfterAutoHandleStateEvent>(OnRaffleCandidateAfterState);
        SubscribeLocalEvent<XenoHiveRaffleComponent, AfterAutoHandleStateEvent>(OnHiveRaffleAfterState);
    }

    private void OnHiveRaffleAfterState(Entity<XenoHiveRaffleComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        try
        {
            if (_player.LocalEntity is not { } player ||
                !TryComp(player, out UserInterfaceComponent? ui))
            {
                return;
            }

            foreach (var bui in ui.ClientOpenInterfaces.Values)
            {
                if (bui is XenoEvolutionBui evolutionBui)
                    evolutionBui.Refresh();
                else if (bui is XenoPrioritySlotsBui prioritySlotsBui)
                    prioritySlotsBui.Refresh();
            }
        }
        catch (Exception e)
        {
            Log.Error($"Error refreshing hive raffle UIs:\n{e}");
        }
    }

    private void OnXenoEvolutionAfterState(Entity<XenoEvolutionComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        RefreshEvolutionUi(ent);
    }

    private void OnRaffleCandidateAfterState(Entity<XenoRaffleCandidateComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        RefreshEvolutionUi(ent);
    }

    private void RefreshEvolutionUi(EntityUid ent)
    {
        if (!TryComp(ent, out UserInterfaceComponent? ui))
            return;

        foreach (var bui in ui.ClientOpenInterfaces.Values)
        {
            if (bui is XenoEvolutionBui evolutionBui)
                evolutionBui.Refresh();
        }
    }
}

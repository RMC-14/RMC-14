using Content.Shared._RMC14.CCVar;
using Content.Shared.Actions;
using Content.Shared.Chat;
using Robust.Shared.Configuration;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Shared._RMC14.Mobs;

public abstract class SharedRMCGhostSystem : EntitySystem
{
    [Dependency] protected readonly SharedActionsSystem Actions = default!;
    [Dependency] protected readonly IConfigurationManager Config = default!;
    [Dependency] protected readonly IGameTiming GameTiming = default!;

    private const ChatChannel PostDeathMutedChannels = ChatChannel.Local | ChatChannel.Whisper | ChatChannel.Radio |
                                                       ChatChannel.Emotes | ChatChannel.Dead;

    protected void SetPostDeathChatMutedUntil(Entity<CMGhostComponent?> ent, TimeSpan? value)
    {
        if (!Resolve(ent, ref ent.Comp) || ent.Comp.PostDeathChatMutedUntil == value)
            return;

        ent.Comp.PostDeathChatMutedUntil = value;
        Dirty(ent);
    }

    public bool ShouldMutePostDeathChat(ICommonSession? player, ChatChannel channel)
    {
        if ((channel & PostDeathMutedChannels) == 0 ||
            !Config.GetCVar(RMCCVars.RMCPostDeathChatMute) ||
            player?.AttachedEntity is not { } localEntity ||
            !TryComp(localEntity, out CMGhostComponent? ghost) ||
            ghost.PostDeathChatMutedUntil is not { } mutedUntil)
        {
            return false;
        }

        return GameTiming.RealTime < mutedUntil;
    }
}

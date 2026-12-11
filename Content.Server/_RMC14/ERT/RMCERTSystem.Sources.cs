using System.Linq;
using System.Numerics;
using System.Text;
using Content.Server._RMC14.Dropship;
using Content.Server._RMC14.Rules.DistressSignal;
using Content.Server._RMC14.Marines;
using Content.Server.Administration;
using Content.Server.Administration.Logs;
using Content.Server.Administration.Managers;
using Content.Server.Chat.Managers;
using Content.Server.GameTicking;
using Content.Server.Ghost;
using Content.Server.Ghost.Roles.Components;
using Content.Server.Humanoid.Components;
using Content.Server.Humanoid.Systems;
using Content.Server.Mind;
using Content.Server.Popups;
using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Events;
using Content.Shared.Access.Components;
using Content.Shared.Access.Systems;
using Content.Shared._RMC14.AlertLevel;
using Content.Shared._RMC14.Areas;
using Content.Shared._RMC14.CCVar;
using Content.Shared._RMC14.Dialog;
using Content.Shared._RMC14.Dropship;
using Content.Shared._RMC14.ERT;
using Content.Shared._RMC14.Evacuation;
using Content.Shared._RMC14.Marines.Announce;
using Content.Shared._RMC14.Marines.GroundsideOperations;
using Content.Shared._RMC14.Rules;
using Content.Shared.Buckle;
using Content.Shared.Database;
using Content.Shared.Doors.Components;
using Content.Shared.Ghost.Roles.Components;
using Content.Shared.GameTicking;
using Content.Shared.Interaction.Events;
using Content.Shared.Mind;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs.Components;
using Content.Shared.Popups;
using Content.Shared.Prototypes;
using Content.Shared.Shuttles.Components;
using Content.Shared.Shuttles.Systems;
using Content.Shared.UserInterface;
using Robust.Server.GameObjects;
using Robust.Server.Player;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Configuration;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._RMC14.ERT;

public sealed partial class RMCERTSystem
{

    private void OnMarineCommunicationsDistressBeacon(Entity<MarineCommunicationsComputerComponent> ent, ref MarineCommunicationsDistressBeaconMsg args)
    {
        if (!CanInteractWithDistressConsole(ent, args.UiKey, args.Actor))
            return;

        if (!CanUseConsoleDistress(ent, out var reason))
        {
            _popup.PopupEntity(reason, ent, args.Actor, PopupType.MediumCaution);
            return;
        }

        var ev = new RMCERTConsoleDistressReasonEvent(GetNetEntity(ent.Owner), args.UiKey);
        _dialog.OpenInput(args.Actor, Loc.GetString("rmc-ert-prompt-console-reason"), ev, true, ent.Comp.DistressReasonLimit);
    }

    private void OnGroundsideOperationsDistressBeacon(
        Entity<GroundsideOperationsConsoleComponent> ent,
        ref MarineCommunicationsDistressBeaconMsg args)
    {
        if (TryComp(ent, out MarineCommunicationsComputerComponent? communications))
            OnMarineCommunicationsDistressBeacon((ent.Owner, communications), ref args);
    }

    private void OnConsoleReason(Entity<ActorComponent> ent, ref RMCERTConsoleDistressReasonEvent args)
    {
        if (!TryGetEntity(args.Console, out var consoleUid) ||
            !TryComp(consoleUid.Value, out MarineCommunicationsComputerComponent? consoleComp) ||
            !CanInteractWithDistressConsole(consoleUid.Value, args.UiKey, ent.Owner))
        {
            return;
        }

        var console = new Entity<MarineCommunicationsComputerComponent>(consoleUid.Value, consoleComp);
        if (!CanUseConsoleDistress(console, out var reason))
        {
            _popup.PopupEntity(reason, console, ent.Owner, PopupType.MediumCaution);
            return;
        }

        CreateConsoleDistressRequest(console, ent.Owner, args.Message);
    }

    private bool CanInteractWithDistressConsole(EntityUid console, Enum uiKey, EntityUid user)
    {
        if (!_ui.IsUiOpen(console, uiKey, user) ||
            !_blocker.CanInteract(user, console) ||
            !_interaction.InRangeUnobstructed(user, console))
        {
            return false;
        }

        var userAttempt = new UserOpenActivatableUIAttemptEvent(user, console);
        RaiseLocalEvent(user, userAttempt);
        var consoleAttempt = new ActivatableUIOpenAttemptEvent(user);
        RaiseLocalEvent(console, consoleAttempt);
        return !userAttempt.Cancelled && !consoleAttempt.Cancelled;
    }

    private bool CanUseConsoleDistress(Entity<MarineCommunicationsComputerComponent> console, out string reason)
    {
        if (!console.Comp.CanTransmitDistress)
        {
            reason = Loc.GetString("rmc-ert-popup-console-unavailable");
            return false;
        }

        if (!_alertLevel.IsRedOrDeltaAlert())
        {
            reason = Loc.GetString("rmc-ert-popup-console-alert-required");
            return false;
        }

        if (!CanCreateRequest(console, out reason))
            return false;

        return true;
    }

    private void OnERTMindAdded(Entity<RMCERTMemberComponent> ent, ref MindAddedMessage args)
    {
        if (!TryComp(ent, out ActorComponent? actor) ||
            !_requests.TryGetValue(ent.Comp.RequestId, out var request) ||
            ent.Comp.Call is not { } callId || !_calls.TryGetValue(callId, out var call))
        {
            return;
        }

        var briefing = BuildMemberBriefing(request, call);
        if (string.IsNullOrWhiteSpace(briefing))
            return;

        _chat.DispatchServerMessage(actor.PlayerSession, briefing, false);
    }

    private void OnHandheldUse(Entity<RMCERTDistressBeaconComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;

        if (ent.Comp.Spent)
        {
            _popup.PopupEntity(Loc.GetString("rmc-ert-popup-beacon-spent"), ent, args.User, PopupType.MediumCaution);
            return;
        }

        if (_timing.CurTime < ent.Comp.LastUsed + ent.Comp.Cooldown)
        {
            _popup.PopupEntity(Loc.GetString("rmc-ert-popup-beacon-cooldown"), ent, args.User, PopupType.MediumCaution);
            return;
        }

        if (TryComp(ent, out AccessReaderComponent? access) &&
            !_access.IsAllowed(args.User, ent, access))
        {
            _popup.PopupEntity(Loc.GetString("rmc-access-denied"), ent, args.User, PopupType.MediumCaution);
            args.Handled = true;
            return;
        }

        if (!CanCreateRequest(ent, out var reason))
        {
            _popup.PopupEntity(reason, ent, args.User, PopupType.MediumCaution);
            args.Handled = true;
            return;
        }

        if (ent.Comp.ReasonRequired)
        {
            var ev = new RMCERTHandheldDistressReasonEvent(GetNetEntity(ent.Owner));
            _dialog.OpenInput(args.User, Loc.GetString("rmc-ert-prompt-handheld-reason", ("title", Name(ent))), ev, true, ent.Comp.ReasonLimit);
        }
        else
        {
            CreateHandheldDistressRequest(ent, args.User, string.Empty);
        }

        args.Handled = true;
    }

    private void OnHandheldReason(Entity<ActorComponent> ent, ref RMCERTHandheldDistressReasonEvent args)
    {
        if (!TryGetEntity(args.Beacon, out var beaconUid) ||
            !TryComp(beaconUid.Value, out RMCERTDistressBeaconComponent? beacon))
            return;

        if (!_hands.IsHolding(ent.Owner, beaconUid.Value) || !_blocker.CanInteract(ent.Owner, beaconUid.Value))
        {
            _popup.PopupEntity(Loc.GetString("rmc-ert-popup-beacon-not-held"), ent, ent, PopupType.MediumCaution);
            return;
        }

        if (TryComp(beaconUid.Value, out AccessReaderComponent? access) &&
            !_access.IsAllowed(ent.Owner, beaconUid.Value, access))
        {
            _popup.PopupEntity(Loc.GetString("rmc-access-denied"), beaconUid.Value, ent, PopupType.MediumCaution);
            return;
        }

        CreateHandheldDistressRequest((beaconUid.Value, beacon), ent.Owner, args.Message);
    }

    private void CreateConsoleDistressRequest(EntityUid console, EntityUid user, string reason)
    {
        var calls = GetCallOptions(new RMCERTCallQueryArgs
        {
            EnabledOnly = true,
            Source = RMCERTRequestSource.Console,
        }).Select(c => c.Id).ToList();
        var autoResolution = GetConsoleAutoResolutionOptions();

        var result = CreateRequest(new RMCERTCreateRequestArgs
        {
            Source = RMCERTRequestSource.Console,
            SourceEntity = console,
            Requester = user,
            Reason = reason,
            AllowedCalls = calls,
            AllowRandomSelection = true,
            AllowSpecificSelection = false,
            AutoResolution = autoResolution,
        });

        if (!result.Success && !string.IsNullOrWhiteSpace(result.Error))
            _popup.PopupEntity(result.Error, console, user, PopupType.MediumCaution);

        _ui.CloseUi(console, MarineCommunicationsComputerUI.Key, user);
    }

    private void CreateHandheldDistressRequest(Entity<RMCERTDistressBeaconComponent> beacon, EntityUid user, string reason)
    {
        reason = reason.Trim();

        if (beacon.Comp.Spent)
        {
            _popup.PopupEntity(Loc.GetString("rmc-ert-popup-beacon-spent"), beacon, user, PopupType.MediumCaution);
            return;
        }

        if (_timing.CurTime < beacon.Comp.LastUsed + beacon.Comp.Cooldown)
        {
            _popup.PopupEntity(Loc.GetString("rmc-ert-popup-beacon-cooldown"), beacon, user, PopupType.MediumCaution);
            return;
        }

        if (beacon.Comp.ReasonRequired && string.IsNullOrWhiteSpace(reason))
        {
            _popup.PopupEntity(Loc.GetString("rmc-ert-popup-beacon-reason-required"), beacon, user, PopupType.MediumCaution);
            return;
        }

        if (!TryGetHandheldAvailableCalls(beacon, user, reason, out var calls, out var error))
        {
            _popup.PopupEntity(error, beacon, user, PopupType.MediumCaution);
            return;
        }

        beacon.Comp.LastUsed = _timing.CurTime;

        var result = CreateRequest(new RMCERTCreateRequestArgs
        {
            Source = RMCERTRequestSource.Handheld,
            SourceEntity = beacon,
            Requester = user,
            Reason = reason,
            AllowedCalls = calls,
            AllowRandomSelection = true,
            AllowSpecificSelection = true,
            AutoResolution = beacon.Comp.AutoResolution,
        });

        if (!result.Success && !string.IsNullOrWhiteSpace(result.Error))
            _popup.PopupEntity(result.Error, beacon, user, PopupType.MediumCaution);
    }

    private bool TryGetHandheldAvailableCalls(
        Entity<RMCERTDistressBeaconComponent> beacon,
        EntityUid user,
        string reason,
        out List<EntProtoId<RMCERTCallComponent>> calls,
        out string error)
    {
        calls = new List<EntProtoId<RMCERTCallComponent>>();
        error = Loc.GetString("rmc-ert-error-beacon-no-teams");

        var configuredCalls = beacon.Comp.AllowedCalls.Count == 0
            ? _calls.Values
                .Where(c => c.Comp.Enabled && c.Comp.AllowedSources.Contains(RMCERTRequestSource.Handheld))
                .Select(c => c.Id)
                .ToList()
            : beacon.Comp.AllowedCalls.ToList();

        if (configuredCalls.Count == 0)
            return false;

        var request = new RMCERTRequest
        {
            Source = RMCERTRequestSource.Handheld,
            SourceEntity = beacon,
            Requester = user,
            SourceName = Name(beacon),
            RequesterName = Name(user),
            Reason = reason,
            CreatedAt = _timing.CurTime,
        };

        foreach (var callId in configuredCalls)
        {
            if (!_calls.TryGetValue(callId, out var call))
                continue;

            if (!call.Comp.Enabled || !call.Comp.AllowedSources.Contains(RMCERTRequestSource.Handheld))
                continue;

            if (!CheckRequirements(request, call, out var requirementError))
            {
                error = requirementError;
                continue;
            }

            calls.Add(callId);
        }

        return calls.Count > 0;
    }

    private void UpdateSourceVisual(RMCERTRequest request, bool active)
    {
        if (request.SourceEntity is { Valid: true } source &&
            HasComp<RMCERTDistressBeaconComponent>(source))
        {
            UpdateBeaconVisual(source, active);
        }
    }

    private void UpdateBeaconVisual(EntityUid uid, bool active)
    {
        if (TryComp<AppearanceComponent>(uid, out var appearance))
            _appearance.SetData(uid, RMCERTDistressBeaconVisuals.Active, active, appearance);
    }
}

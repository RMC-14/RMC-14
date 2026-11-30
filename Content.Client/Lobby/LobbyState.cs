using Content.Client._RMC14.LinkAccount;
using Content.Client._RMC14.Lobby;
using Content.Shared._RMC14.CCVar;
using Content.Client.Audio;
using Content.Client.GameTicking.Managers;
using Content.Client.Lobby.UI;
using Content.Client.Message;
using Content.Client.Playtime;
using Content.Client.UserInterface.Systems.Chat;
using Content.Client.Voting;
using Content.Shared.CCVar;
using Robust.Client;
using Robust.Client.Console;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Configuration;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client.Lobby
{
    public sealed class LobbyState : Robust.Client.State.State // RMC14
    {
        [Dependency] private readonly IBaseClient _baseClient = default!;
        [Dependency] private readonly IConfigurationManager _cfg = default!;
        [Dependency] private readonly IClientConsoleHost _consoleHost = default!;
        [Dependency] private readonly IEntityManager _entityManager = default!;
        [Dependency] private readonly IResourceCache _resourceCache = default!;
        [Dependency] private readonly IUserInterfaceManager _userInterfaceManager = default!;
        [Dependency] private readonly IGameTiming _gameTiming = default!;
        [Dependency] private readonly IVoteManager _voteManager = default!;
        [Dependency] private readonly ClientsidePlaytimeTrackingManager _playtimeTracking = default!;

        // RMC14
        [Dependency] private readonly LinkAccountManager _linkAccount = default!;
        [Dependency] private readonly IClientPreferencesManager _preferences = default!;
        [Dependency] private readonly IPrototypeManager _protoMan = default!;

        private ClientGameTicker _gameTicker = default!;
        private ContentAudioSystem _contentAudioSystem = default!;

        protected override Type? LinkedScreenType { get; } = typeof(LobbyGui);
        public LobbyGui? Lobby;

        private bool _readyPossibleWithCharacters; // RMC14

        protected override void Startup()
        {
            if (_userInterfaceManager.ActiveScreen == null)
            {
                return;
            }

            Lobby = (LobbyGui) _userInterfaceManager.ActiveScreen;

            var chatController = _userInterfaceManager.GetUIController<ChatUIController>();
            _gameTicker = _entityManager.System<ClientGameTicker>();
            _contentAudioSystem = _entityManager.System<ContentAudioSystem>();
            _contentAudioSystem.LobbySoundtrackChanged += UpdateLobbySoundtrackInfo;

            chatController.SetMainChat(true);

            _voteManager.SetPopupContainer(Lobby.VoteContainer);
            LayoutContainer.SetAnchorPreset(Lobby, LayoutContainer.LayoutPreset.Wide);

            var lobbyNameCvar = _cfg.GetCVar(CCVars.ServerLobbyName);
            var serverName = _baseClient.GameInfo?.ServerName ?? string.Empty;

            Lobby.ServerName.Text = string.IsNullOrEmpty(lobbyNameCvar)
                ? Loc.GetString("ui-lobby-title", ("serverName", serverName))
                : lobbyNameCvar;

            var width = _cfg.GetCVar(CCVars.ServerLobbyRightPanelWidth);
            Lobby.RightSide.SetWidth = width;
            Lobby.UpdateLeftColumnWidth(); // RMC14

            UpdateLobbyUi();

            Lobby.CharacterPreview.CharacterSetupButton.OnPressed += OnSetupPressed;
            Lobby.CharacterPreview.PatronPerks.OnPressed += OnPatronPerksPressed;
            Lobby.ReadyButton.OnPressed += OnReadyPressed;
            Lobby.ReadyButton.OnToggled += OnReadyToggled;
            Lobby.ReadyButton.TooltipSupplier = GetReadyButtonTooltip;
            // RMC14
            Lobby.JoinFaxResponderButton.OnPressed += OnJoinFaxResponderPressed;
            Lobby.JoinXenoButton.OnPressed += OnJoinXenoPressed;
            Lobby.JoinXenoButton.AddStyleClass("OpenRight");

            _gameTicker.InfoBlobUpdated += UpdateLobbyUi;
            _gameTicker.LobbyStatusUpdated += LobbyStatusUpdated;
            _gameTicker.LobbyLateJoinStatusUpdated += LobbyLateJoinStatusUpdated;

            _userInterfaceManager.GetUIController<LobbyUIController>().OnAnyCharacterOrJobChange += UpdateReadyAllowed;

            // We need to set the disabled state of the ready button when the preferences are loaded...
            // Check for the case that they're already loaded!
            if(_preferences.ServerDataLoaded)
                UpdateReadyAllowed();
            _preferences.OnServerDataLoaded += UpdateReadyAllowed;
            _preferences.OnPreferencesUpdated += UpdateReadyAllowed; // RMC14
            _cfg.OnValueChanged(RMCCVars.RMCFaxRespondersEnabled, OnFaxRespondersEnabledChanged); // RMC14
        }

        // RMC14
        private string GetReadyButtonTooltipText()
        {
            if (!Lobby!.ReadyButton.ToggleMode)
                return Loc.GetString("rmc-lobby-ready-button-tooltip-join-state");
            if (!_preferences.ServerDataLoaded)
                return Loc.GetString("rmc-lobby-ready-button-tooltip-not-loaded");
            if (!_readyPossibleWithCharacters)
                return Loc.GetString("rmc-lobby-ready-button-tooltip-no-possible-characters");
            if (Lobby!.ReadyButton.Pressed)
                return Loc.GetString("rmc-lobby-ready-button-tooltip-is-ready");
            return Loc.GetString("rmc-lobby-ready-button-tooltip-is-not-ready");
        }

        private Control GetReadyButtonTooltip(Control sender)
        {
            return new Tooltip { Text = GetReadyButtonTooltipText() };
        }
        // RMC14

        protected override void Shutdown()
        {
            var chatController = _userInterfaceManager.GetUIController<ChatUIController>();
            chatController.SetMainChat(false);
            _gameTicker.InfoBlobUpdated -= UpdateLobbyUi;
            _gameTicker.LobbyStatusUpdated -= LobbyStatusUpdated;
            _gameTicker.LobbyLateJoinStatusUpdated -= LobbyLateJoinStatusUpdated;
            _contentAudioSystem.LobbySoundtrackChanged -= UpdateLobbySoundtrackInfo;
            _preferences.OnPreferencesUpdated -= UpdateReadyAllowed; // RMC14
            _cfg.UnsubValueChanged(RMCCVars.RMCFaxRespondersEnabled, OnFaxRespondersEnabledChanged); // RMC14

            _voteManager.ClearPopupContainer();

            Lobby!.CharacterPreview.CharacterSetupButton.OnPressed -= OnSetupPressed;
            Lobby.CharacterPreview.PatronPerks.OnPressed -= OnPatronPerksPressed;
            Lobby!.ReadyButton.OnPressed -= OnReadyPressed;
            Lobby!.ReadyButton.OnToggled -= OnReadyToggled;
            // RMC14
            Lobby.JoinFaxResponderButton.OnPressed -= OnJoinFaxResponderPressed;
            Lobby.JoinXenoButton.OnPressed -= OnJoinXenoPressed;

            Lobby = null;
        }

        public void SwitchState(LobbyGui.LobbyGuiState state)
        {
            // Yeah I hate this but LobbyState contains all the badness for now.
            Lobby?.SwitchState(state);
        }

        private void OnSetupPressed(BaseButton.ButtonEventArgs args)
        {
            SetReady(false);
            Lobby?.SwitchState(LobbyGui.LobbyGuiState.CharacterSetup);
        }
        // RMC14
        private void OnPatronPerksPressed(BaseButton.ButtonEventArgs args)
        {
            _userInterfaceManager.GetUIController<LinkAccountUIController>().TogglePatronPerksWindow();
        }
        // RMC14
        private void OnJoinFaxResponderPressed(BaseButton.ButtonEventArgs args)
        {
            _userInterfaceManager.GetUIController<RMCLobbyUIController>().OpenJoinFaxResponderWindow();
        }
        // RMC14
        private void OnJoinXenoPressed(BaseButton.ButtonEventArgs args)
        {
            _userInterfaceManager.GetUIController<RMCLobbyUIController>().OpenJoinXenoWindow();
        }

        private void OnReadyPressed(BaseButton.ButtonEventArgs args)
        {
            if (!_gameTicker.IsGameStarted)
            {
                return;
            }

            new RMCLateJoinGui().OpenCentered(); // RMC14
        }

        private void OnReadyToggled(BaseButton.ButtonToggledEventArgs args)
        {
            SetReady(args.Pressed);
        }

        public override void FrameUpdate(FrameEventArgs e)
        {
            if (_gameTicker.IsGameStarted)
            {
                Lobby!.StartTime.Text = string.Empty;
                var roundTime = _gameTiming.CurTime.Subtract(_gameTicker.RoundStartTimeSpan);
                Lobby!.StationTime.Text = Loc.GetString("lobby-state-player-status-round-time", ("hours", roundTime.Hours), ("minutes", roundTime.Minutes));
                return;
            }

            Lobby!.StationTime.Text = Loc.GetString("lobby-state-player-status-round-not-started");
            string text;

            if (_gameTicker.Paused)
            {
                text = Loc.GetString("lobby-state-paused");
            }
            else if (_gameTicker.StartTime < _gameTiming.CurTime)
            {
                Lobby!.StartTime.Text = Loc.GetString("lobby-state-soon");
                return;
            }
            else
            {
                var difference = _gameTicker.StartTime - _gameTiming.CurTime;
                var seconds = difference.TotalSeconds;
                if (seconds < 0)
                {
                    text = Loc.GetString(seconds < -5 ? "lobby-state-right-now-question" : "lobby-state-right-now-confirmation");
                }
                else if (difference.TotalHours >= 1)
                {
                    text = $"{Math.Floor(difference.TotalHours)}:{difference.Minutes:D2}:{difference.Seconds:D2}";
                }
                else
                {
                    text = $"{difference.Minutes}:{difference.Seconds:D2}";
                }
            }

            Lobby!.StartTime.Text = Loc.GetString("lobby-state-round-start-countdown-text", ("timeLeft", text));
        }

        private void LobbyStatusUpdated()
        {
            UpdateLobbyBackground();
            UpdateLobbyUi();
        }

        // RMC14
        private void OnFaxRespondersEnabledChanged(bool enabled)
        {
            if (Lobby == null)
                return;

            Lobby.JoinFaxResponderButton.Visible = enabled && _gameTicker.IsGameStarted;
        }

        private void LobbyLateJoinStatusUpdated()
        {
            Lobby!.ReadyButton.Disabled = _gameTicker.DisallowedLateJoin;
        }

        private void UpdateLobbyUi()
        {
            Lobby!.CharacterPreview.PatronPerks.Visible = _linkAccount.CanViewPatronPerks();

            if (_gameTicker.IsGameStarted)
            {
                Lobby!.ReadyButton.Text = Loc.GetString("lobby-state-ready-button-join-state");
                Lobby!.ReadyButton.ToggleMode = false;
                Lobby!.ReadyButton.Pressed = false;
                Lobby!.ReadyButton.Disabled = false;
                Lobby!.ObserveButton.Disabled = false;
                Lobby.ReadyButton.AddStyleClass("OpenLeft");
                Lobby.JoinFaxResponderButton.Visible = _cfg.GetCVar(RMCCVars.RMCFaxRespondersEnabled);
                Lobby.JoinXenoButton.Visible = true;
            }
            else
            {
                Lobby!.StartTime.Text = string.Empty;
                Lobby!.ReadyButton.Text = Loc.GetString(Lobby!.ReadyButton.Pressed ? "lobby-state-player-status-ready": "lobby-state-player-status-not-ready");
                // If there is a tooltip showing, make sure to update the text in it as well!
                if (Lobby!.ReadyButton.SuppliedTooltip is Tooltip tooltip)
                {
                    tooltip.Text = GetReadyButtonTooltipText();
                }
                Lobby!.ReadyButton.ToggleMode = true;
                Lobby!.ReadyButton.Disabled = !_readyPossibleWithCharacters;
                Lobby!.ReadyButton.Pressed = _gameTicker.AreWeReady;
                Lobby!.ObserveButton.Disabled = true;
                Lobby.ReadyButton.RemoveStyleClass("OpenLeft");
                Lobby.JoinFaxResponderButton.Visible = false;
                Lobby.JoinXenoButton.Visible = false;
            }

            if (_gameTicker.ServerInfoBlob != null)
            {
                Lobby!.ServerInfo.SetInfoBlob(_gameTicker.ServerInfoBlob);
            }

            var minutesToday = _playtimeTracking.PlaytimeMinutesToday;
            if (minutesToday > 60)
            {
                Lobby!.PlaytimeComment.Visible = false; // RMC14

                var hoursToday = Math.Round(minutesToday / 60f, 1);

                var chosenString = minutesToday switch
                {
                    < 180 => "lobby-state-playtime-comment-normal",
                    < 360 => "lobby-state-playtime-comment-concerning",
                    < 720 => "lobby-state-playtime-comment-grasstouchless",
                    _ => "lobby-state-playtime-comment-selfdestructive"
                };

                Lobby.PlaytimeComment.SetMarkup(Loc.GetString(chosenString, ("hours", hoursToday)));
            }
            else
                Lobby!.PlaytimeComment.Visible = false;
        }

        private void UpdateLobbySoundtrackInfo(LobbySoundtrackChangedEvent ev)
        {
            if (ev.SoundtrackFilename == null)
            {
                Lobby!.LobbySong.SetMarkup(Loc.GetString("lobby-state-song-no-song-text"));
            }
            else if (
                ev.SoundtrackFilename != null
                && _resourceCache.TryGetResource<AudioResource>(ev.SoundtrackFilename, out var lobbySongResource)
                )
            {
                var lobbyStream = lobbySongResource.AudioStream;

                var title = string.IsNullOrEmpty(lobbyStream.Title)
                    ? Loc.GetString("lobby-state-song-unknown-title")
                    : lobbyStream.Title;

                var artist = string.IsNullOrEmpty(lobbyStream.Artist)
                    ? Loc.GetString("lobby-state-song-unknown-artist")
                    : lobbyStream.Artist;

                var markup = Loc.GetString("lobby-state-song-text",
                    ("songTitle", title),
                    ("songArtist", artist));

                Lobby!.LobbySong.SetMarkup(markup);
            }
        }

        private void UpdateLobbyBackground()
        {
            if (_gameTicker.LobbyBackground != null)
            {
                Lobby!.Background.Texture = _resourceCache.GetResource<TextureResource>(_gameTicker.LobbyBackground );
                Lobby!.LobbyBackground.SetMarkup(string.Empty); // RMC14
            }
            else
            {
                Lobby!.Background.Texture = null;
                Lobby!.LobbyBackground.SetMarkup(Loc.GetString("rmc-lobby-state-no-background")); // RMC14
            }

        }

        private void SetReady(bool newReady)
        {
            if (_gameTicker.IsGameStarted)
            {
                return;
            }

            _consoleHost.ExecuteCommand($"toggleready {newReady}");
        }

        /// <summary>
        /// Check the client preferences to make sure that it's possible to be considered for any round start jobs
        /// given the player's character selections and job priorities.
        /// Save and cache this result, and set the disable status and unready if appropriate.
        /// </summary>
        private void UpdateReadyAllowed()
        {
            if (!_preferences.ServerDataLoaded)
                return;

            _readyPossibleWithCharacters = (_preferences.Preferences?.GetPlayableJobPriorities(_protoMan).Count ?? 0) != 0; // RMC14

            if (Lobby is null)
                return;

            // If the button is not in "Toggle Mode", the button is being used as a late join button instead, so bail.
            if (!Lobby.ReadyButton.ToggleMode)
                return;

            Lobby.ReadyButton.Disabled = !_readyPossibleWithCharacters;

            var sendNotReady = false;
            if (!_readyPossibleWithCharacters)
            {
                sendNotReady = true;
                Lobby.ReadyButton.Pressed = false;
            }

            if (sendNotReady && !_gameTicker.IsGameStarted)
                SetReady(Lobby.ReadyButton.Pressed);
        }
    }
}

using System.Linq;
using Content.Client._RMC14.LinkAccount;
using Content.Client._RMC14.Lobby;
using Content.Client.Guidebook;
using Content.Client.Humanoid;
using Content.Client.Inventory;
using Content.Client.Lobby.UI;
using Content.Client.Players.PlayTimeTracking;
using Content.Client.Station;
using Content.Shared._RMC14.Armor;
using Content.Shared.CCVar;
using Content.Shared.Clothing;
using Content.Shared.GameTicking;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Preferences;
using Content.Shared.Preferences.Loadouts;
using Content.Shared.Roles;
using Content.Shared.Traits;
using Robust.Client.Player;
using Robust.Client.ResourceManagement;
using Robust.Client.State;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controllers;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Client.Lobby;

public sealed class LobbyUIController : UIController, IOnStateEntered<LobbyState>, IOnStateExited<LobbyState>
{
    [Dependency] private readonly IClientPreferencesManager _preferencesManager = default!;
    [Dependency] private readonly IConfigurationManager _configurationManager = default!;
    [Dependency] private readonly IFileDialogManager _dialogManager = default!;
    [Dependency] private readonly IPlayerManager _playerManager = default!;
    [Dependency] private readonly IPrototypeManager _prototypeManager = default!;
    [Dependency] private readonly IResourceCache _resourceCache = default!;
    [Dependency] private readonly IStateManager _stateManager = default!;
    [Dependency] private readonly JobRequirementsManager _requirements = default!;
    [Dependency] private readonly MarkingManager _markings = default!;
    [Dependency] private readonly LinkAccountManager _linkAccount = default!;
    [UISystemDependency] private readonly HumanoidAppearanceSystem _humanoid = default!;
    [UISystemDependency] private readonly ClientInventorySystem _inventory = default!;
    [UISystemDependency] private readonly StationSpawningSystem _spawn = default!;
    [UISystemDependency] private readonly GuidebookSystem _guide = default!;
    [UISystemDependency] private readonly CMArmorSystem _armorSystem = default!;

    private CharacterSetupGui? _characterSetup;
    private HumanoidProfileEditor? _profileEditor;
    private RMCJobPrioritiesWindow? _jobPrioritiesWindow; // RMC14
    private CharacterSetupGuiSavePanel? _savePanel;

    // RMC14
    /// <summary>
    /// Event invoked when any character or job selection or job priority is changed.
    /// Basically anything that might change round start character/job selection.
    /// </summary>
    public event Action? OnAnyCharacterOrJobChange;
    // RMC14

    /// <summary>
    /// This is the characher preview panel in the chat. This should only update if their character updates.
    /// </summary>
    private LobbyCharacterPreviewPanel? PreviewPanel => GetLobbyPreview();

    /// <summary>
    /// This is the modified profile currently being edited.
    /// </summary>
    private HumanoidCharacterProfile? EditedProfile => _profileEditor?.Profile;

    private int? EditedSlot => _profileEditor?.CharacterSlot;

    public override void Initialize()
    {
        base.Initialize();
        _prototypeManager.PrototypesReloaded += OnProtoReload;
        _preferencesManager.OnServerDataLoaded += PreferencesDataLoaded;
        _preferencesManager.OnPreferencesUpdated += PreferencesUpdated; // RMC14
        _requirements.Updated += OnRequirementsUpdated;
        OnAnyCharacterOrJobChange += RefreshLobbyPreview; // RMC14

        _configurationManager.OnValueChanged(CCVars.FlavorText, args =>
        {
            _profileEditor?.RefreshFlavorText();
        });

        _configurationManager.OnValueChanged(CCVars.GameRoleTimers, _ => RefreshProfileEditor());

        _configurationManager.OnValueChanged(CCVars.GameRoleWhitelist, _ => RefreshProfileEditor());

        _linkAccount.Updated += RefreshProfileEditor;
    }

    private LobbyCharacterPreviewPanel? GetLobbyPreview()
    {
        if (_stateManager.CurrentState is LobbyState lobby)
        {
            return lobby.Lobby?.CharacterPreview;
        }

        return null;
    }

    private void OnRequirementsUpdated()
    {
        if (_profileEditor != null)
        {
            _profileEditor.RefreshAntags();
            _profileEditor.RefreshJobs();
        }

        _jobPrioritiesWindow?.Refresh(); // RMC14
    }

    private void OnProtoReload(PrototypesReloadedEventArgs obj)
    {
        if (_profileEditor != null)
        {
            if (obj.WasModified<AntagPrototype>())
            {
                _profileEditor.RefreshAntags();
            }

            if (obj.WasModified<JobPrototype>() ||
                obj.WasModified<DepartmentPrototype>())
            {
                _profileEditor.RefreshJobs();
            }

            if (obj.WasModified<LoadoutPrototype>() ||
                obj.WasModified<LoadoutGroupPrototype>() ||
                obj.WasModified<RoleLoadoutPrototype>())
            {
                _profileEditor.RefreshLoadouts();
            }

            if (obj.WasModified<SpeciesPrototype>())
            {
                _profileEditor.RefreshSpecies();
            }

            if (obj.WasModified<TraitPrototype>())
            {
                _profileEditor.RefreshTraits();
            }
        }
        OnAnyCharacterOrJobChange?.Invoke(); // RMC14
    }

    // RMC14
    private void PreferencesUpdated()
    {
        if (_stateManager.CurrentState is not LobbyState)
            return;

        RefreshLobbyPreview();
        _characterSetup?.ReloadCharacterPickers();
    }
    // RMC14

    private void PreferencesDataLoaded()
    {
        PreviewPanel?.SetLoaded(true);

        if (_stateManager.CurrentState is not LobbyState)
            return;

        // RMC14
        if (_characterSetup != null)
            _characterSetup.SelectedCharacterSlot = null;
        // RMC14
        ReloadCharacterSetup();
    }

    public void OnStateEntered(LobbyState state)
    {
        // RMC14
        var previewPanel = state.Lobby?.CharacterPreview;
        if (previewPanel != null)
        {
            previewPanel.JobPrioritiesButton.OnPressed -= OnJobPrioritiesPressed;
            previewPanel.JobPrioritiesButton.OnPressed += OnJobPrioritiesPressed;
            previewPanel.SetLoaded(_preferencesManager.ServerDataLoaded);
        }

        if (_characterSetup != null)
            _characterSetup.SelectedCharacterSlot = null;
        // RMC14
        ReloadCharacterSetup();
    }

    public void OnStateExited(LobbyState state)
    {
        // RMC14
        var previewPanel = state.Lobby?.CharacterPreview;
        if (previewPanel != null)
        {
            previewPanel.JobPrioritiesButton.OnPressed -= OnJobPrioritiesPressed;
            previewPanel.SetLoaded(false);
        }

        _jobPrioritiesWindow?.Close();

        if (_stateManager.CurrentState is LobbyState lobby)
        {
            lobby.Lobby?.CharacterSetupState.RemoveAllChildren();
        }
        // RMC14
    }

    /// <summary>
    /// Reloads every single character setup control.
    /// </summary>
    public void ReloadCharacterSetup()
    {
        RefreshLobbyPreview();
        var (characterGui, profileEditor) = EnsureGui();
        characterGui.ReloadCharacterPickers();
        profileEditor.ResetToDefault(); // RMC14
    }

    /// <summary>
    /// Refreshes the character preview in the lobby chat.
    /// </summary>
    private void RefreshLobbyPreview()
    {
        // RMC14
        PreviewPanel?.Refresh();
        _jobPrioritiesWindow?.Refresh();
        // RMC14
    }

    private void RefreshProfileEditor()
    {
        _profileEditor?.RefreshAntags();
        _profileEditor?.RefreshJobs();
        _profileEditor?.RefreshLoadouts();
        _profileEditor?.RefreshRMC(_linkAccount.Tier);
        _jobPrioritiesWindow?.Refresh(); // RMC14
    }

    // RMC14 start
    public void SetJobPriorities(Dictionary<ProtoId<JobPrototype>, JobPriority> priorities)
    {
        _preferencesManager.UpdateJobPriorities(priorities);
        _profileEditor?.RefreshPreviewForPriorityUpdate();
        _characterSetup?.ReloadCharacterPickers();
        OnAnyCharacterOrJobChange?.Invoke();
    }

    public void OpenJobPrioritiesWindow()
    {
        if (_jobPrioritiesWindow != null)
        {
            _jobPrioritiesWindow.MoveToFront();
            return;
        }

        _jobPrioritiesWindow = new RMCJobPrioritiesWindow();
        _jobPrioritiesWindow.PrioritiesChanged += SetJobPriorities;
        _jobPrioritiesWindow.SettingsChanged += _preferencesManager.UpdatePlayerSettings;
        _jobPrioritiesWindow.OnClose += () => _jobPrioritiesWindow = null;
        _jobPrioritiesWindow.OpenCentered();
    }

    private void OnJobPrioritiesPressed(BaseButton.ButtonEventArgs args)
    {
        OpenJobPrioritiesWindow();
    }
    // RMC14 end

    private void SaveProfile()
    {
        DebugTools.Assert(EditedProfile != null);

        if (EditedProfile == null || EditedSlot == null)
            return;

        // RMC14
        var fixedProfile = EditedProfile.Clone();
        if (_preferencesManager.Preferences!.TryGetHumanoidInSlot(EditedSlot.Value, out var humanoid))
            fixedProfile = EditedProfile.WithEnabled(humanoid?.Enabled ?? true);

        _preferencesManager.UpdateCharacter(fixedProfile, EditedSlot.Value);
        OnAnyCharacterOrJobChange?.Invoke();
        _profileEditor?.SetProfile(EditedSlot.Value);
        // RMC14
        ReloadCharacterSetup();
    }

    private void CloseProfileEditor()
    {
        if (_profileEditor == null)
            return;

        _profileEditor.SetProfile(null, null);
        _profileEditor.Visible = false;

        if (_stateManager.CurrentState is LobbyState lobbyGui)
        {
            lobbyGui.SwitchState(LobbyGui.LobbyGuiState.Default);
        }
        RefreshLobbyPreview(); // RMC14
    }

    private void OpenSavePanel(Action saveAction) // RMC14
    {
        if (_savePanel is { IsOpen: true })
            return;

        _savePanel = new CharacterSetupGuiSavePanel();

        _savePanel.SaveButton.OnPressed += _ =>
        {
            saveAction?.Invoke(); // RMC14

            _savePanel.Close();

            CloseProfileEditor();
        };

        _savePanel.NoSaveButton.OnPressed += _ =>
        {
            _savePanel.Close();

            CloseProfileEditor();
        };

        _savePanel.OpenCentered();
    }

    private (CharacterSetupGui, HumanoidProfileEditor) EnsureGui()
    {
        if (_characterSetup != null && _profileEditor != null)
        {
            _characterSetup.Visible = true;
            _profileEditor.Visible = true;
            return (_characterSetup, _profileEditor);
        }

        _profileEditor = new HumanoidProfileEditor(
            _preferencesManager,
            _configurationManager,
            EntityManager,
            _dialogManager,
            LogManager,
            _playerManager,
            _prototypeManager,
            _resourceCache,
            _requirements,
            _markings);

        _profileEditor.OnOpenGuidebook += _guide.OpenHelp;

        _characterSetup = new CharacterSetupGui(_profileEditor);

        _characterSetup.CloseButton.OnPressed += _ =>
        {
            // Open the save panel if we have unsaved changes.
            if (_profileEditor.Visible && _profileEditor.Profile != null && _profileEditor.IsDirty) // RMC14
            {
                OpenSavePanel(SaveProfile); // RMC14

                return;
            }

            // Reset sliders etc.
            CloseProfileEditor();
        };

        _profileEditor.Save += SaveProfile;

        _characterSetup.SelectCharacter += args =>
        {
            _preferencesManager.SelectCharacter(args);
            // RMC14
            _profileEditor.SetProfile(args);
            if (_characterSetup != null)
                _characterSetup.SelectedCharacterSlot = args;
            // RMC14
            ReloadCharacterSetup();
        };

        _characterSetup.DeleteCharacter += args =>
        {
            _preferencesManager.DeleteCharacter(args);

            // Reload everything
            if (EditedSlot == args)
            {
                ReloadCharacterSetup();
            }
            else
            {
                // Only need to reload character pickers
                _characterSetup?.ReloadCharacterPickers();
            }

            OnAnyCharacterOrJobChange?.Invoke(); // RMC14
        };

        // RMC14
        _characterSetup.SetCharacterEnable += args =>
        {
            _preferencesManager.SetCharacterEnable(args.Item1, args.Item2);
            OnAnyCharacterOrJobChange?.Invoke();
            _characterSetup?.ReloadCharacterPickers();
        };
        // RMC14

        if (_stateManager.CurrentState is LobbyState lobby)
        {
            lobby.Lobby?.CharacterSetupState.AddChild(_characterSetup);
        }

        return (_characterSetup, _profileEditor);
    }

    #region Helpers

    /// <summary>
    /// Applies the highest priority job's clothes to the dummy.
    /// </summary>
    public void GiveDummyJobClothesLoadout(EntityUid dummy, JobPrototype? jobProto, HumanoidCharacterProfile profile)
    {
        var job = jobProto ?? GetPreferredJob(profile);
        // RMC14
        if (job == null)
            return;
        // RMC14

        GiveDummyJobClothes(dummy, profile, job);

        var loadoutRoleId = ResolveLoadoutRoleId(job); // RMC14
        if (_prototypeManager.HasIndex<RoleLoadoutPrototype>(loadoutRoleId))
        {
            var loadout = profile.GetLoadoutOrDefault(loadoutRoleId, _playerManager.LocalSession, profile.Species, EntityManager, _prototypeManager);
            GiveDummyLoadout(dummy, loadout);
        }
    }

    /// <summary>
    /// Gets the highest priority job for the profile.
    /// </summary>
    public JobPrototype? GetPreferredJob(HumanoidCharacterProfile profile)
    {
        // RMC14
        IReadOnlyDictionary<ProtoId<JobPrototype>, JobPriority> globalPriorities = _preferencesManager.Preferences?.JobPriorities ?? new Dictionary<ProtoId<JobPrototype>, JobPriority>();
        var candidates = profile.JobPreferences
            .Where(jobId => _prototypeManager.HasIndex<JobPrototype>(jobId))
            .Where(jobId => !PlayerPreferences.IsCharacterlessJob(jobId, _prototypeManager))
            .Select(jobId => _prototypeManager.Index<JobPrototype>(jobId))
            .ToList();

        if (candidates.Count == 0)
            return null;

        JobPriority GetEffectivePriority(JobPrototype job)
        {
            return globalPriorities.GetValueOrDefault(job.ID, JobPriority.Never);
        }

        candidates.Sort((a, b) =>
        {
            var priorityCompare = GetEffectivePriority(b).CompareTo(GetEffectivePriority(a));
            if (priorityCompare != 0)
                return priorityCompare;

            return string.CompareOrdinal(a.ID, b.ID);
        });

        return candidates[0];
        // RMC14
    }

    // RMC14
    private string ResolveLoadoutRoleId(JobPrototype job)
    {
        var sourceJob = ResolveLoadoutSourceJob(job) ?? job;
        return LoadoutSystem.GetJobPrototype(sourceJob.ID);
    }

    private JobPrototype? ResolveLoadoutSourceJob(JobPrototype job)
    {
        var visited = new HashSet<string>();
        var current = job;

        while (visited.Add(current.ID))
        {
            if (_prototypeManager.HasIndex<RoleLoadoutPrototype>(LoadoutSystem.GetJobPrototype(current.ID)))
                return current;

            if (current.UseLoadoutOfJob is not { } parentId ||
                !_prototypeManager.TryIndex(parentId, out current))
            {
                break;
            }
        }

        return null;
    }
    // RMC14

    public void GiveDummyLoadout(EntityUid uid, RoleLoadout? roleLoadout)
    {
        if (roleLoadout == null)
            return;

        foreach (var group in roleLoadout.SelectedLoadouts.Values)
        {
            foreach (var loadout in group)
            {
                if (!_prototypeManager.TryIndex(loadout.Prototype, out var loadoutProto))
                    continue;

                _spawn.EquipStartingGear(uid, loadoutProto);
            }
        }
    }

    /// <summary>
    /// Applies the specified job's clothes to the dummy.
    /// </summary>
    public void GiveDummyJobClothes(EntityUid dummy, HumanoidCharacterProfile profile, JobPrototype job)
    {
        if (!_inventory.TryGetSlots(dummy, out var slots))
            return;

        // Apply loadout
        // RMC14
        if (profile.Loadouts.TryGetValue(ResolveLoadoutRoleId(job), out var jobLoadout) ||
            profile.Loadouts.TryGetValue(LoadoutSystem.GetJobPrototype(job.ID), out jobLoadout) ||
            profile.Loadouts.TryGetValue(job.ID, out jobLoadout))
        // RMC14
        {
            foreach (var loadouts in jobLoadout.SelectedLoadouts.Values)
            {
                foreach (var loadout in loadouts)
                {
                    if (!_prototypeManager.TryIndex(loadout.Prototype, out var loadoutProto))
                        continue;

                    // TODO: Need some way to apply starting gear to an entity and replace existing stuff coz holy fucking shit dude.
                    foreach (var slot in slots)
                    {
                        // Try startinggear first
                        if (_prototypeManager.TryIndex(loadoutProto.StartingGear, out var loadoutGear))
                        {
                            var itemType = ((IEquipmentLoadout) loadoutGear).GetGear(slot.Name);

                            if (_inventory.TryUnequip(dummy, slot.Name, out var unequippedItem, silent: true, force: true, reparent: false))
                            {
                                EntityManager.DeleteEntity(unequippedItem.Value);
                            }

                            if (itemType != string.Empty)
                            {
                                var item = EntityManager.SpawnEntity(itemType, MapCoordinates.Nullspace);
                                _inventory.TryEquip(dummy, item, slot.Name, true, true);
                            }
                        }
                        else
                        {
                            var itemType = ((IEquipmentLoadout) loadoutProto).GetGear(slot.Name);

                            if (_inventory.TryUnequip(dummy, slot.Name, out var unequippedItem, silent: true, force: true, reparent: false))
                            {
                                EntityManager.DeleteEntity(unequippedItem.Value);
                            }

                            if (itemType != string.Empty)
                            {
                                var item = EntityManager.SpawnEntity(itemType, MapCoordinates.Nullspace);
                                _inventory.TryEquip(dummy, item, slot.Name, true, true);
                            }
                        }
                    }
                }
            }
        }

        if (!_prototypeManager.TryIndex(job.StartingGear, out var gear))
            return;

        _prototypeManager.TryIndex(job.DummyStartingGear, out var dummyGear);

        foreach (var slot in slots)
        {
            var itemType = ((IEquipmentLoadout) gear).GetGear(slot.Name);

            if (itemType == string.Empty && dummyGear != null)
                itemType = ((IEquipmentLoadout) dummyGear).GetGear(slot.Name);

            if (_inventory.TryUnequip(dummy, slot.Name, out var unequippedItem, silent: true, force: true, reparent: false))
            {
                EntityManager.DeleteEntity(unequippedItem.Value);
            }

            if (itemType != string.Empty)
            {
                var item = EntityManager.SpawnEntity(itemType, MapCoordinates.Nullspace);

                if (EntityManager.TryGetComponent<RMCArmorVariantComponent>(item, out var variantComponent))
                {
                    var variantItemProtoId = _armorSystem.GetArmorVariant((item, variantComponent), profile.ArmorPreference);
                    var variantItem = EntityManager.SpawnEntity(variantItemProtoId, MapCoordinates.Nullspace);
                    _inventory.TryEquip(dummy, variantItem, slot.Name, true, true);
                    EntityManager.QueueDeleteEntity(item);

                    continue;
                }

                _inventory.TryEquip(dummy, item, slot.Name, true, true);
            }
        }
    }

    /// <summary>
    /// Loads the profile onto a dummy entity.
    /// </summary>
    public EntityUid LoadProfileEntity(HumanoidCharacterProfile? humanoid, JobPrototype? job, bool jobClothes)
    {
        EntityUid dummyEnt;

        EntProtoId? previewEntity = null;
        if (humanoid != null && jobClothes)
        {
            job ??= GetPreferredJob(humanoid);

            previewEntity = job?.JobPreviewEntity ?? (EntProtoId?)job?.JobEntity; // RMC14
        }

        if (previewEntity != null)
        {
            // Special type like borg or AI, do not spawn a human just spawn the entity.
            dummyEnt = EntityManager.SpawnEntity(previewEntity, MapCoordinates.Nullspace);
            return dummyEnt;
        }
        else if (humanoid is not null)
        {
            var dummy = _prototypeManager.Index<SpeciesPrototype>(humanoid.Species).DollPrototype;
            dummyEnt = EntityManager.SpawnEntity(dummy, MapCoordinates.Nullspace);
        }
        else
        {
            dummyEnt = EntityManager.SpawnEntity(_prototypeManager.Index<SpeciesPrototype>(SharedHumanoidAppearanceSystem.DefaultSpecies).DollPrototype, MapCoordinates.Nullspace);
        }

        _humanoid.LoadProfile(dummyEnt, humanoid);

        if (humanoid != null && jobClothes)
        {
            GiveDummyJobClothesLoadout(dummyEnt, job, humanoid); // RMC14
        }

        return dummyEnt;
    }

    #endregion
}
